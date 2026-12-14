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

        void RefreshBark(float logicalCenterY, float halfViewHeight, float previewOffset)
        {
            int quality = SceneryQuality;
            BarkVariation config = sceneryProfile && quality > 0 ? sceneryProfile.barkVariation : null;


            // Synchronize shader keywords and blend parameters when profile/quality changed

            if (dirty)
            {
                foreach (Strip strip in strips)
                {
                    strip.index = int.MinValue;
                }

                bool hasHeightRegions =
                    config != null &&
                    config.heightVariation &&
                    config.regions != null &&
                    config.regions.Length > 0;

                varying = config != null && (config.HasTiles || hasHeightRegions);

                if (varying)
                {
                    bark.EnableKeyword("CLIMB_BARK_BLEND");

                    Texture2D baseTexture =
                        sceneryProfile && sceneryProfile.barkTexture
                            ? sceneryProfile.barkTexture
                            : Texture2D.grayTexture;

                    bark.SetTexture(BaseBarkTex, baseTexture);
                    bark.SetVector(BlendParamsId, config.BlendParameters());
                }
                else
                {
                    bark.DisableKeyword("CLIMB_BARK_BLEND");
                }
            }


            // Rebuild visible trunk strips (banded variation or legacy single-texture mode)

            if (varying)
            {
                block ??= new MaterialPropertyBlock();

                float rowHeight = trunk.RowHeight;
                int firstBand = config.Band(logicalCenterY - halfViewHeight, rowHeight);
                int lastBand = config.Band(logicalCenterY + halfViewHeight, rowHeight);

                EnsureStrips(lastBand - firstBand + 1);

                for (int bandIndex = firstBand; bandIndex <= lastBand; bandIndex++)
                {
                    int slotIndex = (bandIndex % strips.Count + strips.Count) % strips.Count;
                    Strip slot = strips[slotIndex];

                    if (dirty || slot.index != bandIndex)
                    {
                        BuildBand(slot, config, bandIndex, rowHeight);
                        slot.index = bandIndex;
                    }

                    if (dirty || lastOffset != previewOffset || !slot.renderer.enabled)
                    {
                        slot.renderer.transform.localPosition = new Vector3(0, -previewOffset, 1);
                    }
                }

                foreach (Strip strip in strips)
                {
                    bool shouldShow = strip.index >= firstBand && strip.index <= lastBand;

                    if (strip.renderer.enabled != shouldShow)
                    {
                        strip.renderer.enabled = shouldShow;
                    }
                }
            }
            else
            {
                // In the legacy Inspector preview only the forest used to follow the offset.
                // Details need the exact same logical rows as the bark underneath them.
                float barkOffset = config != null && config.details ? previewOffset : 0;
                RefreshOriginal(logicalCenterY - previewOffset + barkOffset, halfViewHeight, barkOffset);
            }

            RefreshDetails(config, quality, logicalCenterY, halfViewHeight, previewOffset);
            lastOffset = previewOffset;
        }

        void BuildBand(Strip strip, BarkVariation config, int bandIndex, float rowHeight)
        {
            int firstRow = config.StartRow(bandIndex, rowHeight);
            int lastRow = config.StartRow(bandIndex + 1, rowHeight);

            bandVertices.Clear();
            bandUV.Clear();
            bandColours.Clear();
            bandIndices.Clear();


            // Build trunk strip geometry and per-vertex height-region tint/grain

            float repeatHeight = Mathf.Max(2, EffectiveBarkRepeatHeight);

            for (int row = firstRow; row <= lastRow; row++)
            {
                float worldY = row * rowHeight;
                Vector2 edges = trunk.Row(row);
                int vertexStart = bandVertices.Count;

                bandVertices.Add(new Vector3(edges.x, worldY));
                bandVertices.Add(new Vector3(edges.y, worldY));

                bandUV.Add(new Vector2(0, worldY / repeatHeight));
                bandUV.Add(new Vector2(1, worldY / repeatHeight));

                BarkVariation.RegionMix region = config.Region(worldY);
                Color vertexColour = region.Tint;
                vertexColour.a = Mathf.Clamp(region.Grain, 0, 2);

                bandColours.Add(vertexColour);
                bandColours.Add(vertexColour);

                if (row == lastRow)
                {
                    continue;
                }

                bandIndices.Add(vertexStart);
                bandIndices.Add(vertexStart + 2);
                bandIndices.Add(vertexStart + 1);
                bandIndices.Add(vertexStart + 1);
                bandIndices.Add(vertexStart + 2);
                bandIndices.Add(vertexStart + 3);
            }

            Mesh mesh = strip.mesh;
            mesh.Clear();
            mesh.SetVertices(bandVertices);
            mesh.SetUVs(0, bandUV);
            mesh.SetColors(bandColours);
            mesh.SetTriangles(bandIndices, 0);


            // Bind adjacent band textures and blend parameters via MaterialPropertyBlock
            // Band N transitions from previous band (N - 1) into current band (N) over BlendLength.

            BarkVariation.Sample previousSample = config.Evaluate(bandIndex - 1, rowHeight);
            BarkVariation.Sample currentSample = config.Evaluate(bandIndex, rowHeight);

            previousSample.uv.w = config.BandMidpoint(bandIndex - 1, rowHeight) / repeatHeight;
            currentSample.uv.w = config.BandMidpoint(bandIndex, rowHeight) / repeatHeight;

            block.Clear();

            Texture2D fallbackTexture =
                sceneryProfile.barkTexture
                    ? sceneryProfile.barkTexture
                    : Texture2D.grayTexture;

            block.SetTexture(MainTexId, previousSample.tile?.texture ?? fallbackTexture);
            block.SetTexture(NextTex, currentSample.tile?.texture ?? fallbackTexture);
            block.SetVector(UvA, previousSample.uv);
            block.SetVector(UvB, currentSample.uv);
            block.SetVector(TintA, previousSample.tint);
            block.SetVector(TintB, currentSample.tint);
            block.SetVector(FadeId, new Vector4(firstRow * rowHeight, 1 / config.BlendLength(bandIndex, rowHeight), 0, 0));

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

        void RefreshDetails(BarkVariation config, int quality, float logicalCenterY, float halfViewHeight, float previewOffset)
        {
            if (!dirty && lastDetailY == logicalCenterY && lastHalf == halfViewHeight && lastOffset == previewOffset) return;
            lastDetailY = logicalCenterY;
            lastHalf = halfViewHeight;
            bool showDetails = config != null && config.details && config.overlays != null && config.overlays.Length > 0;
#if UNITY_EDITOR
            if (!Application.isPlaying && hidePreviewDetails) showDetails = false;
#endif
            ActiveBarkDetails = 0;
            int capacity = showDetails ? Mathf.Clamp(config.maxVisible, 1, quality == 1 ? 8 : 48) : 0;
            // Keep a world-anchored subset even when zoomed out beyond the budget.
            if (showDetails)
            {
                float pitch = config.Pitch;
                int stride = Mathf.Max(1, Mathf.CeilToInt((2 * halfViewHeight / pitch + 1) / capacity));
                float span = pitch * stride;
                int firstSlot = Mathf.FloorToInt((logicalCenterY - halfViewHeight) / span);
                int lastSlot = Mathf.FloorToInt((logicalCenterY + halfViewHeight) / span);
                firstSlot = Mathf.Max(firstSlot, lastSlot - capacity + 1);
                int visibleCount = lastSlot - firstSlot + 1;
                EnsureDetails(visibleCount);
                for (int i = firstSlot; i < firstSlot + visibleCount; i++)
                {
                    var slot = detailPool[(i % visibleCount + visibleCount) % visibleCount];
                    int worldSlotIndex = i * stride;
                    bool needsRebuild = dirty || slot.index != worldSlotIndex || lastOffset != previewOffset;
                    if (needsRebuild)
                    {
                        slot.index = worldSlotIndex;
                        slot.valid = config.Place(worldSlotIndex, trunk, out slot.placement);
                        if (slot.valid)
                        {
                            var placed = slot.placement;
                            slot.node.localPosition = new Vector3(placed.position.x, placed.position.y - previewOffset, .99f);
                            slot.node.localRotation = Quaternion.Euler(0, 0, placed.angle);
                            slot.node.localScale = new Vector3(placed.size.x, placed.size.y, 1);
                        }
                    }
                    var placement = slot.placement;
                    float marginInsideView = halfViewHeight - Mathf.Abs(logicalCenterY - placement.position.y);
                    bool isVisible = slot.valid && marginInsideView > -placement.radiusY;
                    if (slot.renderer.enabled != isVisible) slot.renderer.enabled = isVisible;
                    if (isVisible) ActiveBarkDetails++;
                    if (!slot.valid || (!isVisible && !needsRebuild)) continue;
                    if (!needsRebuild && config.fadeDistance <= 0 && slot.renderer.HasPropertyBlock()) continue;
                    Color tint = placement.colour;
                    if (config.fadeDistance > 0)
                        tint.a *= Mathf.SmoothStep(0, 1, (marginInsideView + placement.radiusY) / config.fadeDistance);
                    block.Clear();
                    block.SetTexture(MainTexId, placement.art.texture);
                    block.SetVector(TintA, tint);
                    slot.renderer.SetPropertyBlock(block);
                }
                capacity = visibleCount;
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
