using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TreeClimb
{
    public enum SceneryTextureMode
    {
        Grayscale = 0,
        FullColor = 1
    }

    [ExecuteAlways, DefaultExecutionOrder(100)]
    public class ClimbEnvironment : MonoBehaviour
    {
        public Camera viewCamera;
        public TrunkProfile trunk = new TrunkProfile();
        [Header("Bark")]
        public Shader sceneryShader;
        public Texture2D barkTexture;
        public Color barkShadow = new Color(0.20f, 0.13f, 0.12f);
        public Color barkLight = new Color(0.59f, 0.42f, 0.28f);
        [Min(2)] public float barkRepeatHeight = 16f;
        [Range(0, 1)] public float barkDetail = 0.85f;

        public SceneryTextureMode barkMode;

        public Color barkTint = Color.white;

        [Range(0, 1)]
        public float barkShadeStrength = 0.5f;

        [Header("Forest layers (far, middle, near)")]
        public Texture2D farForest, middleForest, nearForest;
        public Color farColor = new Color(0.43f, 0.59f, 0.56f);
        public Color middleColor = new Color(0.28f, 0.46f, 0.43f);
        public Color nearColor = new Color(0.16f, 0.33f, 0.32f);
        public Vector3 parallax = new Vector3(0.12f, 0.33f, 0.58f);
        public Vector3 layerRepeatHeight = new Vector3(27f, 37f, 22f);
        [Range(0, 1)] public float vegetationDensity = 0.86f;

        public SceneryTextureMode farMode;
        public SceneryTextureMode middleMode;
        public SceneryTextureMode nearMode;

        [Range(0, 1)]
        public float forestTintStrength = 0f;

        [Header("Height progression")]
        public Color lowerSky = new Color(0.44f, 0.61f, 0.55f);
        public Color canopySky = new Color(0.71f, 0.86f, 0.93f);
        public Color sunlight = new Color(0.98f, 0.89f, 0.68f);
        public Vector2 canopyHeights = new Vector2(30, 190);


        [Header("Layer Opacity")]
        public Vector3 lowerLayerOpacity =
            new Vector3(0.80f, 0.86f, 0.84f);

        public Vector3 canopyLayerOpacity =
            new Vector3(0.33f, 0.30f, 0.34f);

        [Header("Canopy Palette")]
        public bool useCanopyPalette = false;

        public Color canopyFarColor =
            new Color(0.65f, 0.76f, 0.82f);

        public Color canopyMiddleColor =
            new Color(0.42f, 0.60f, 0.66f);

        public Color canopyNearColor =
            new Color(0.30f, 0.48f, 0.49f);

        [Header("Atmospheric Effects")]
        [Range(0f, 3f)]
        public float sunlightIntensity = 1f;

        [Range(0f, 1f)]
        public float topShading = 0.65f;

        [Range(0f, 1f)]
        public float skyGradientStrength = 0.14f;

        [Range(0f, 0.5f)]
        public float forestDistortion = 0.10f;

        public Vector2 nearLayerFade =
            new Vector2(2.4f, 5.2f);


        [Header("Editor preview")]
        public bool showGenerationGizmos;

        [Header("Scenery Profile")]
        public SceneryProfile sceneryProfile;

        private SceneryProfile renderedProfile;
        private float renderedBarkRepeatHeight = -1f;

        public Vector2 EffectiveCanopyHeights =>
            sceneryProfile != null
                ? sceneryProfile.canopyHeights
                : canopyHeights;

        public float EffectiveBarkRepeatHeight =>
            sceneryProfile != null
                ? sceneryProfile.barkRepeatHeight
                : barkRepeatHeight;

        class Strip
        {
            public Mesh mesh;
            public int index = int.MinValue;
        }
        readonly List<Strip> strips = new List<Strip>();
        Material bark, forest;
        Transform sky;
        Mesh quad;
        GameObject generated;
        bool dirty = true;
        int renderedSeed;
        readonly Vector3[] vertices = new Vector3[(TrunkProfile.Subdivisions + 1) * 2];
        readonly Vector2[] uvs = new Vector2[(TrunkProfile.Subdivisions + 1) * 2];
        public int ActiveSegmentCount => strips.Count;

        void OnValidate() => dirty = true;
        void OnEnable() => dirty = true;
        void LateUpdate() => Refresh();
        public void Refresh()
        {
            if (viewCamera == null || sceneryShader == null) return;
            if (generated == null)
            {
                generated = new GameObject("Generated forest");
                generated.hideFlags = HideFlags.HideAndDontSave;
                generated.transform.SetParent(transform, false);
                bark = new Material(sceneryShader) { hideFlags = HideFlags.HideAndDontSave };
                forest = new Material(sceneryShader) { hideFlags = HideFlags.HideAndDontSave };
                quad = new Mesh { name = "Forest viewport", hideFlags = HideFlags.HideAndDontSave };
                quad.vertices = new[] { new Vector3(-1,-1), new Vector3(1,-1), new Vector3(-1,1), new Vector3(1,1) };
                quad.triangles = new[] { 0,2,1,1,2,3 };
                sky = CreateRenderer("Forest layers", quad, forest, -30);
                dirty = true;
            }
            dirty |= renderedSeed != trunk.seed;
            dirty |= renderedProfile != sceneryProfile;

            dirty |= !Mathf.Approximately(
                renderedBarkRepeatHeight,
                EffectiveBarkRepeatHeight
            );

            if (dirty || !Application.isPlaying)
            {
                renderedSeed = trunk.seed;
                renderedProfile = sceneryProfile;

                renderedBarkRepeatHeight =
                    EffectiveBarkRepeatHeight;

                ApplyVisualSettings();
            }
            Vector3 eye = viewCamera.transform.position;
            float half = viewCamera.orthographicSize;
            sky.position = new Vector3(eye.x, eye.y, 2);
            sky.localScale = new Vector3(half * viewCamera.aspect + 0.02f, half + 0.02f, 1);
            float previewOffset = 0f;

#if UNITY_EDITOR
            if (!Application.isPlaying && previewHeightEnabled)
            {
                previewOffset = previewHeight - eye.y;
            }
#endif

            forest.SetFloat("_PreviewHeightOffset", previewOffset);

            forest.SetFloat("_EyeY", eye.y + previewOffset);
            forest.SetFloat("_HalfView", half);
            SceneryAtmosphere.ApplyAltitude(forest, sceneryProfile ? sceneryProfile.atmosphere : null,
                eye.y + previewOffset - EffectiveCanopyHeights.x);
            float height = trunk.RowHeight * TrunkProfile.Subdivisions;
            int first = Mathf.FloorToInt((eye.y - half) / height) - 1;
            int count = Mathf.CeilToInt(2f * half / height) + 4;
            while (strips.Count < count)
            {
                var mesh = new Mesh { name = "Bark strip", hideFlags = HideFlags.HideAndDontSave };
                mesh.MarkDynamic();
                CreateRenderer("Bark strip", mesh, bark, -10).localPosition = Vector3.forward;
                strips.Add(new Strip { mesh = mesh });
            }
            // Keep the high-water camera capacity and reuse its slots in either direction.
            for (int i = first; i < first + strips.Count; i++)
            {
                int slot = (i % strips.Count + strips.Count) % strips.Count;
                var strip = strips[slot];
                if (!dirty && strip.index == i) continue;
                strip.index = i;
                BuildStrip(strip.mesh, i);
            }
            dirty = false;
        }


        private void ApplyVisualSettings()
        {
            SceneryProfile p = sceneryProfile;
            if (p != null) p.atmosphere?.ApplyStyle(forest);

            // Bark
            bark.SetTexture("_MainTex",
                p != null ? p.barkTexture : barkTexture);

            bark.SetColor("_BarkDark",
                p != null ? p.barkShadow : barkShadow);

            bark.SetColor("_BarkLight",
                p != null ? p.barkLight : barkLight);

            bark.SetColor("_BarkTint",
                p != null ? p.barkTint : barkTint);

            bark.SetFloat("_Detail",
                p != null ? p.barkDetail : barkDetail);

            bark.SetFloat("_BarkShadeStrength",
                p != null ? p.barkShadeStrength : barkShadeStrength);

            bark.SetFloat("_BarkMode", (float)
                (p != null ? p.barkMode : barkMode));

            // Forest textures
            forest.EnableKeyword("CLIMB_FOREST");

            forest.SetTexture("_Far",
                p != null ? p.farForest : farForest);

            forest.SetTexture("_Middle",
                p != null ? p.middleForest : middleForest);

            forest.SetTexture("_Near",
                p != null ? p.nearForest : nearForest);

            // Texture modes
            forest.SetFloat("_FarMode", (float)
                (p != null ? p.farMode : farMode));

            forest.SetFloat("_MiddleMode", (float)
                (p != null ? p.middleMode : middleMode));

            forest.SetFloat("_NearMode", (float)
                (p != null ? p.nearMode : nearMode));

            // Forest palette
            SetForestColor("_FarColor",
                p != null ? p.farColor : farColor);

            SetForestColor("_MidColor",
                p != null ? p.middleColor : middleColor);

            SetForestColor("_NearColor",
                p != null ? p.nearColor : nearColor);

            // Sky and sunlight
            SetForestColor("_LowSky",
                p != null ? p.lowerSky : lowerSky);

            SetForestColor("_HighSky",
                p != null ? p.canopySky : canopySky);

            SetForestColor("_Sun",
                p != null ? p.sunlight : sunlight);

            // Layer transformations
            forest.SetVector("_Parallax",
                p != null ? p.parallax : parallax);

            forest.SetVector("_Repeats",
                p != null ? p.layerRepeatHeight : layerRepeatHeight);

            forest.SetFloat("_Density",
                p != null ? p.vegetationDensity : vegetationDensity);

            forest.SetFloat("_ForestTintStrength",
                p != null ? p.forestTintStrength : forestTintStrength);

            forest.SetFloat("_UVBend",
                p != null ? p.forestDistortion : forestDistortion);

            // Height progression
            Vector2 heights = EffectiveCanopyHeights;

            forest.SetVector("_Canopy", new Vector4(
                heights.x,
                Mathf.Max(heights.x + 1f, heights.y),
                0f,
                0f
            ));

            forest.SetVector("_LowerLayerOpacity",
                p != null ? p.lowerLayerOpacity : lowerLayerOpacity);

            forest.SetVector("_CanopyLayerOpacity",
                p != null ? p.canopyLayerOpacity : canopyLayerOpacity);

            bool usePalette =
                p != null ? p.useCanopyPalette : useCanopyPalette;

            forest.SetFloat("_CanopyPaletteEnabled",
                usePalette ? 1f : 0f);

            SetForestColor("_CanopyFarColor",
                p != null ? p.canopyFarColor : canopyFarColor);

            SetForestColor("_CanopyMiddleColor",
                p != null ? p.canopyMiddleColor : canopyMiddleColor);

            SetForestColor("_CanopyNearColor",
                p != null ? p.canopyNearColor : canopyNearColor);

            // Lighting
            forest.SetFloat("_SunStrength",
                p != null ? p.sunlightIntensity : sunlightIntensity);

            forest.SetFloat("_TopShade",
                p != null ? p.topShading : topShading);

            forest.SetFloat("_SkyGradientStrength",
                p != null ? p.skyGradientStrength : skyGradientStrength);

            // Near vegetation exclusion zone
            Vector2 fade =
                p != null ? p.nearLayerFade : nearLayerFade;

            float fadeStart = Mathf.Max(0f, fade.x);

            forest.SetVector("_NearFade", new Vector4(
                fadeStart,
                Mathf.Max(fadeStart + 0.01f, fade.y),
                0f,
                0f
            ));

            // Procedural sampling seed
            float seedOffset =
                (uint)trunk.seed % 1021 * 0.371f;

            forest.SetFloat("_Seed", seedOffset);
            bark.SetFloat("_Seed", seedOffset);
        }


        // The palette is authored in sRGB. These shader uniforms are vectors, so
        // supply working-space values explicitly on both linear and gamma projects.
        void SetForestColor(string property, Color color)
        {
            forest.SetVector(property, QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color);
        }

        static readonly int[] stripTriangles = BuildIndices();
        static int[] BuildIndices()
        {
            var indices = new int[6 * TrunkProfile.Subdivisions];
            for (int i = 0; i < TrunkProfile.Subdivisions; i++)
            {
                int v = 2 * i, t = 6 * i;
                indices[t] = v; indices[t+1] = v+2; indices[t+2] = v+1;
                indices[t+3] = v+1; indices[t+4] = v+2; indices[t+5] = v+3;
            }
            return indices;
        }
        void BuildStrip(Mesh mesh, int index)
        {
            for (int i = 0; i <= TrunkProfile.Subdivisions; i++)
            {
                int row = index * TrunkProfile.Subdivisions + i;
                var edges = trunk.Row(row);
                float y = row * trunk.RowHeight;
                vertices[2*i] = new Vector3(edges.x, y, 0);
                vertices[2*i+1] = new Vector3(edges.y, y, 0);
                float v = y / Mathf.Max(
                    2f,
                    EffectiveBarkRepeatHeight
                );
                uvs[i*2] = new Vector2(0, v);
                uvs[i*2+1] = new Vector2(1, v);
            }
            bool fresh = mesh.vertexCount == 0;
            mesh.vertices = vertices;
            mesh.uv = uvs;
            if (fresh) mesh.triangles = stripTriangles;
            mesh.RecalculateBounds();
        }
        Transform CreateRenderer(string label, Mesh mesh, Material material, int order)
        {
            var node = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            node.hideFlags = HideFlags.HideAndDontSave;
            node.transform.SetParent(generated.transform, false);
            node.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = order;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return node.transform;
        }
        void OnDisable()
        {
            foreach (var strip in strips) Release(strip.mesh);
            strips.Clear();
            Release(quad); Release(bark); Release(forest); Release(generated);
            generated = null;
        }
        static void Release(Object item)
        {
            if (item == null) return;
            if (Application.isPlaying) Destroy(item); else DestroyImmediate(item);
        }
#if UNITY_EDITOR
        [ContextMenu("Preview Next Forest Seed")]
        void NextSeed()
        {
            UnityEditor.Undo.RecordObject(this, "Preview forest seed");
            trunk.seed++;
            dirty = true;
            UnityEditor.EditorUtility.SetDirty(this);
            UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
            UnityEditor.SceneView.RepaintAll();
        }
        void OnDrawGizmos()
        {
            if (!showGenerationGizmos || viewCamera == null) return;
            float half = viewCamera.orthographicSize + 2;
            int start = Mathf.FloorToInt((viewCamera.transform.position.y-half)/trunk.RowHeight);
            int end = Mathf.CeilToInt((viewCamera.transform.position.y+half)/trunk.RowHeight);
            for (int i=start; i<end; i++)
            {
                var a = trunk.Row(i); var b = trunk.Row(i+1);
                float y=i*trunk.RowHeight, next=y+trunk.RowHeight;
                Gizmos.color=Color.green;
                Gizmos.DrawLine(new Vector3(a.x,y),new Vector3(b.x,next));
                Gizmos.DrawLine(new Vector3(a.y,y),new Vector3(b.y,next));
                Gizmos.color=Color.cyan;
                Gizmos.DrawLine(new Vector3((a.x+a.y)/2,y),new Vector3((b.x+b.y)/2,next));
                if (i % TrunkProfile.Subdivisions == 0) Gizmos.DrawLine(new Vector3(a.x,y),new Vector3(a.y,y));
            }
        }

        [System.NonSerialized]
        public bool previewHeightEnabled;

        [System.NonSerialized]
        public float previewHeight;
#endif

        public void InvalidateScenery()
        {
            dirty = true;
        }
    }
}
