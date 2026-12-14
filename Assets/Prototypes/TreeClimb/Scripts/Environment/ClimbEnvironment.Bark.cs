using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TreeClimb
{
    public partial class ClimbEnvironment
    {
#if UNITY_EDITOR
        int lastRevision;
        [System.NonSerialized] public int previewQuality = 2;
        [System.NonSerialized] public bool hidePreviewDetails;
#endif
        int SceneryQuality
        {
            get
            {
#if UNITY_EDITOR
                if (!Application.isPlaying) return previewQuality;
#endif
                return ClimbQualitySettings.CurrentConfig.sceneryQuality;
            }
        }

        static readonly int NextTex = Shader.PropertyToID("_NextBark");
        static readonly int BaseBarkTex = Shader.PropertyToID("_BaseBark");
        static readonly int UvA = Shader.PropertyToID("_BarkUV0"), UvB = Shader.PropertyToID("_BarkUV1");
        static readonly int TintA = Shader.PropertyToID("_BarkTint0"), TintB = Shader.PropertyToID("_BarkTint1");
        static readonly int FadeId = Shader.PropertyToID("_BarkFade");
        static readonly int BlendParamsId = Shader.PropertyToID("_BarkBlendParams");
        readonly List<Vector3> bandVertices = new List<Vector3>(384);
        readonly List<Vector2> bandUV = new List<Vector2>(384);
        readonly List<Color> bandColours = new List<Color>(384);
        readonly List<int> bandIndices = new List<int>(1152);
        MaterialPropertyBlock block;
        bool varying;
        float lastOffset;
        public int ActiveBarkDetails { get; private set; }

        void EnsureStrips(int count)
        {
            // Changing the modulo divisor invalidates every cached band index.
            if (count > strips.Count)
                foreach (var old in strips) old.index = int.MinValue;
            while (strips.Count < count)
            {
                var mesh = new Mesh { name = "Bark strip", hideFlags = HideFlags.HideAndDontSave };
                mesh.MarkDynamic();
                var node = CreateRenderer("Bark strip", mesh, bark, -10);
                node.localPosition = Vector3.forward;
                strips.Add(new Strip { mesh = mesh, renderer = node.GetComponent<MeshRenderer>() });
            }
        }

        void RefreshBark(float y, float half, float offset)
        {
            int quality = SceneryQuality;
            var config = sceneryProfile && quality > 0 ? sceneryProfile.barkVariation : null;
            if (dirty)
            {
                foreach (var strip in strips) strip.index = int.MinValue;
                varying = config != null && (config.HasTiles ||
                    (config.heightVariation && config.regions != null && config.regions.Length > 0));
                if (varying)
                {
                    bark.EnableKeyword("CLIMB_BARK_BLEND");
                    var baseTex = sceneryProfile && sceneryProfile.barkTexture ? sceneryProfile.barkTexture : Texture2D.grayTexture;
                    bark.SetTexture(BaseBarkTex, baseTex);
                    bark.SetVector(BlendParamsId, config.BlendParameters());
                }
                else bark.DisableKeyword("CLIMB_BARK_BLEND");
            }
            if (varying)
            {
                block ??= new MaterialPropertyBlock();
                float step = trunk.RowHeight;
                int first = config.Band(y - half, step), last = config.Band(y + half, step);
                EnsureStrips(last - first + 1);
                for (int i = first; i <= last; i++)
                {
                    var slot = strips[(i % strips.Count + strips.Count) % strips.Count];
                    if (dirty || slot.index != i)
                    {
                        BuildBand(slot, config, i, step);
                        slot.index = i;
                    }
                    if (dirty || lastOffset != offset || !slot.renderer.enabled)
                        slot.renderer.transform.localPosition = new Vector3(0, -offset, 1);
                }
                foreach (var strip in strips)
                {
                    bool show = strip.index >= first && strip.index <= last;
                    if (strip.renderer.enabled != show) strip.renderer.enabled = show;
                }
            }
            else
            {
                // In the legacy Inspector preview only the forest used to follow the offset.
                // Details need the exact same logical rows as the bark underneath them.
                float shift = config != null && config.details ? offset : 0;
                RefreshOriginal(y - offset + shift, half, shift);
            }
            RefreshDetails(config, quality, y, half, offset);
            lastOffset = offset;
        }

        void BuildBand(Strip strip, BarkVariation config, int n, float step)
        {
            int first = config.StartRow(n, step), last = config.StartRow(n + 1, step);
            bandVertices.Clear();
            bandUV.Clear();
            bandColours.Clear();
            bandIndices.Clear();
            float repeat = Mathf.Max(2, EffectiveBarkRepeatHeight);
            for (int row = first; row <= last; row++)
            {
                float y = row * step;
                Vector2 edges = trunk.Row(row);
                int v = bandVertices.Count;
                bandVertices.Add(new Vector3(edges.x, y));
                bandVertices.Add(new Vector3(edges.y, y));
                bandUV.Add(new Vector2(0, y / repeat));
                bandUV.Add(new Vector2(1, y / repeat));
                var region = config.Region(y);
                Color colour = region.Tint;
                colour.a = Mathf.Clamp(region.Grain, 0, 2);
                bandColours.Add(colour);
                bandColours.Add(colour);
                if (row == last) continue;
                bandIndices.Add(v); bandIndices.Add(v+2); bandIndices.Add(v+1);
                bandIndices.Add(v+1); bandIndices.Add(v+2); bandIndices.Add(v+3);
            }
            Mesh mesh = strip.mesh;
            mesh.Clear();
            mesh.SetVertices(bandVertices);
            mesh.SetUVs(0, bandUV);
            mesh.SetColors(bandColours);
            mesh.SetTriangles(bandIndices, 0);

            var a = config.Evaluate(n - 1, step);
            var b = config.Evaluate(n, step);
            a.uv.w = config.BandMidpoint(n - 1, step) / repeat;
            b.uv.w = config.BandMidpoint(n, step) / repeat;
            block.Clear();
            var fallback = sceneryProfile.barkTexture ? sceneryProfile.barkTexture : Texture2D.grayTexture;
            block.SetTexture(MainTexId, a.tile?.texture ?? fallback);
            block.SetTexture(NextTex, b.tile?.texture ?? fallback);
            block.SetVector(UvA, a.uv);
            block.SetVector(UvB, b.uv);
            block.SetVector(TintA, a.tint);
            block.SetVector(TintB, b.tint);
            block.SetVector(FadeId, new Vector4(first * step, 1 / config.BlendLength(n, step), 0, 0));
            strip.renderer.SetPropertyBlock(block);
        }

        sealed class DetailSlot
        {
            public MeshRenderer renderer;
            public Transform node;
            public int index = int.MinValue;
            public BarkVariation.Placement placement;
            public bool valid;
        }

        readonly List<DetailSlot> detailPool = new List<DetailSlot>();
        Mesh detailQuad;
        Material detailMaterial;
        float lastDetailY = float.NaN, lastHalf;

        void EnsureDetails(int count)
        {
            if (!detailMaterial)
            {
                block ??= new MaterialPropertyBlock();
                detailMaterial = new Material(sceneryShader) { hideFlags = HideFlags.HideAndDontSave };
                detailMaterial.EnableKeyword("CLIMB_BARK_DETAIL");
                detailMaterial.SetInt("_BarkDst", (int)BlendMode.OneMinusSrcAlpha);
                detailMaterial.SetInt("_BarkZWrite", 0);
                detailQuad = new Mesh { name = "Bark detail", hideFlags = HideFlags.HideAndDontSave };
                detailQuad.vertices = new[] { new Vector3(-.5f,-.5f), new Vector3(.5f,-.5f),
                    new Vector3(-.5f,.5f), new Vector3(.5f,.5f) };
                detailQuad.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
                detailQuad.triangles = new[] { 0,2,1,1,2,3 };
            }
            if (dirty)
            {
                detailMaterial.SetColor(BarkDarkId, sceneryProfile.barkShadow);
                detailMaterial.SetColor(BarkLightId, sceneryProfile.barkLight);
                detailMaterial.SetFloat(BarkModeId, (float)sceneryProfile.barkMode);
            }
            while (detailPool.Count < count)
            {
                var node = CreateRenderer("Bark detail", detailQuad, detailMaterial, -9);
                detailPool.Add(new DetailSlot { node = node, renderer = node.GetComponent<MeshRenderer>() });
            }
        }

        void RefreshDetails(BarkVariation config, int quality, float y, float half, float offset)
        {
            if (!dirty && lastDetailY == y && lastHalf == half && lastOffset == offset) return;
            lastDetailY = y;
            lastHalf = half;
            bool show = config != null && config.details && config.overlays != null && config.overlays.Length > 0;
#if UNITY_EDITOR
            if (!Application.isPlaying && hidePreviewDetails) show = false;
#endif
            ActiveBarkDetails = 0;
            int capacity = show ? Mathf.Clamp(config.maxVisible, 1, quality == 1 ? 8 : 48) : 0;
            // Keep a world-anchored subset even when zoomed out beyond the budget.
            if (show)
            {
                float pitch = config.Pitch;
                int stride = Mathf.Max(1, Mathf.CeilToInt((2 * half / pitch + 1) / capacity));
                float span = pitch * stride;
                int first = Mathf.FloorToInt((y - half) / span);
                int last = Mathf.FloorToInt((y + half) / span);
                first = Mathf.Max(first, last - capacity + 1);
                int count = last - first + 1;
                EnsureDetails(count);
                for (int i = first; i < first + count; i++)
                {
                    var slot = detailPool[(i % count + count) % count];
                    int index = i * stride;
                    bool moved = dirty || slot.index != index || lastOffset != offset;
                    if (moved)
                    {
                        slot.index = index;
                        slot.valid = config.Place(index, trunk, out slot.placement);
                        if (slot.valid)
                        {
                            var p = slot.placement;
                            slot.node.localPosition = new Vector3(p.position.x, p.position.y - offset, .99f);
                            slot.node.localRotation = Quaternion.Euler(0, 0, p.angle);
                            slot.node.localScale = new Vector3(p.size.x, p.size.y, 1);
                        }
                    }
                    var placement = slot.placement;
                    float inside = half - Mathf.Abs(y - placement.position.y);
                    bool visible = slot.valid && inside > -placement.radiusY;
                    if (slot.renderer.enabled != visible) slot.renderer.enabled = visible;
                    if (visible) ActiveBarkDetails++;
                    if (!slot.valid || (!visible && !moved)) continue;
                    if (!moved && config.fadeDistance <= 0 && slot.renderer.HasPropertyBlock()) continue;
                    Color tint = placement.colour;
                    if (config.fadeDistance > 0)
                        tint.a *= Mathf.SmoothStep(0, 1, (inside + placement.radiusY) / config.fadeDistance);
                    block.Clear();
                    block.SetTexture(MainTexId, placement.art.texture);
                    block.SetVector(TintA, tint);
                    slot.renderer.SetPropertyBlock(block);
                }
                capacity = count;
            }
            for (int i = capacity; i < detailPool.Count; i++)
            {
                var slot = detailPool[i];
                slot.index = int.MinValue;
                if (slot.renderer.enabled) slot.renderer.enabled = false;
            }
        }

        void ReleaseDetails()
        {
            detailPool.Clear();
            Release(detailMaterial);
            Release(detailQuad);
            ActiveBarkDetails = 0;
        }
    }
}
