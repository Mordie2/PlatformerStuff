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

    /// <summary>
    /// Renders the parallax forest/canopy/sky backdrop and pooled procedural tree-trunk strips.
    /// Executes in both Edit Mode and Play Mode so Scenery View and Artist Tools preview the
    /// exact runtime shaders, height progression, and bark variation bands.
    /// </summary>
    [ExecuteAlways, DefaultExecutionOrder(100)]
    public partial class ClimbEnvironment : MonoBehaviour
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
            public MeshRenderer renderer;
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

        static readonly int PreviewHeightOffsetId = Shader.PropertyToID("_PreviewHeightOffset");
        static readonly int EyeYId = Shader.PropertyToID("_EyeY");
        static readonly int HalfViewId = Shader.PropertyToID("_HalfView");
        static readonly int SceneryQualityId = Shader.PropertyToID("_SceneryQuality");
        static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        static readonly int BarkDarkId = Shader.PropertyToID("_BarkDark");
        static readonly int BarkLightId = Shader.PropertyToID("_BarkLight");
        static readonly int BarkTintId = Shader.PropertyToID("_BarkTint");
        static readonly int DetailId = Shader.PropertyToID("_Detail");
        static readonly int BarkShadeStrengthId = Shader.PropertyToID("_BarkShadeStrength");
        static readonly int BarkModeId = Shader.PropertyToID("_BarkMode");
        static readonly int FarId = Shader.PropertyToID("_Far");
        static readonly int MiddleId = Shader.PropertyToID("_Middle");
        static readonly int NearId = Shader.PropertyToID("_Near");
        static readonly int FarModeId = Shader.PropertyToID("_FarMode");
        static readonly int MiddleModeId = Shader.PropertyToID("_MiddleMode");
        static readonly int NearModeId = Shader.PropertyToID("_NearMode");
        static readonly int FarColorId = Shader.PropertyToID("_FarColor");
        static readonly int MidColorId = Shader.PropertyToID("_MidColor");
        static readonly int NearColorId = Shader.PropertyToID("_NearColor");
        static readonly int LowSkyId = Shader.PropertyToID("_LowSky");
        static readonly int HighSkyId = Shader.PropertyToID("_HighSky");
        static readonly int SunId = Shader.PropertyToID("_Sun");
        static readonly int ParallaxId = Shader.PropertyToID("_Parallax");
        static readonly int RepeatsId = Shader.PropertyToID("_Repeats");
        static readonly int DensityId = Shader.PropertyToID("_Density");
        static readonly int ForestTintStrengthId = Shader.PropertyToID("_ForestTintStrength");
        static readonly int UVBendId = Shader.PropertyToID("_UVBend");
        static readonly int CanopyId = Shader.PropertyToID("_Canopy");
        static readonly int LowerLayerOpacityId = Shader.PropertyToID("_LowerLayerOpacity");
        static readonly int CanopyLayerOpacityId = Shader.PropertyToID("_CanopyLayerOpacity");
        static readonly int CanopyPaletteEnabledId = Shader.PropertyToID("_CanopyPaletteEnabled");
        static readonly int CanopyFarColorId = Shader.PropertyToID("_CanopyFarColor");
        static readonly int CanopyMiddleColorId = Shader.PropertyToID("_CanopyMiddleColor");
        static readonly int CanopyNearColorId = Shader.PropertyToID("_CanopyNearColor");
        static readonly int SunStrengthId = Shader.PropertyToID("_SunStrength");
        static readonly int TopShadeId = Shader.PropertyToID("_TopShade");
        static readonly int SkyGradientStrengthId = Shader.PropertyToID("_SkyGradientStrength");
        static readonly int NearFadeId = Shader.PropertyToID("_NearFade");
        static readonly int SeedId = Shader.PropertyToID("_Seed");

        [System.NonSerialized] public bool sceneryRenderingEnabled = true;

        void OnValidate() => dirty = true;
        void OnEnable()
        {
            dirty = true;
            ClimbQualitySettings.QualityChanged += OnQualityChanged;
        }
        void OnQualityChanged(ClimbQualityLevel _) => dirty = true;
        public void ApplyProfile(SceneryProfile profile)
        {
            sceneryProfile = profile;
            InvalidateScenery();
        }

        void LateUpdate() => Refresh();
        public void Refresh()
        {
            if (viewCamera == null || sceneryShader == null)
            {
                return;
            }

            using (ClimbProfilerMarkers.SceneryRefresh.Auto())
            {
                // Lazily build runtime scenery container, shared materials, and viewport quad

                if (generated == null)
                {
                    generated = new GameObject("Generated forest");
                    generated.hideFlags = HideFlags.HideAndDontSave;
                    generated.transform.SetParent(transform, false);

                    bark = new Material(sceneryShader) { hideFlags = HideFlags.HideAndDontSave };
                    forest = new Material(sceneryShader) { hideFlags = HideFlags.HideAndDontSave };

                    quad = new Mesh { name = "Forest viewport", hideFlags = HideFlags.HideAndDontSave };
                    quad.vertices = new[]
                    {
                        new Vector3(-1, -1),
                        new Vector3(1, -1),
                        new Vector3(-1, 1),
                        new Vector3(1, 1)
                    };
                    quad.triangles = new[] { 0, 2, 1, 1, 2, 3 };

                    sky = CreateRenderer("Forest layers", quad, forest, -30);
                    dirty = true;
                }

                if (generated.activeSelf != sceneryRenderingEnabled)
                {
                    generated.SetActive(sceneryRenderingEnabled);
                }

                if (!sceneryRenderingEnabled)
                {
                    return;
                }


                // Detect profile, seed, or repeat-height changes and push material properties

                dirty |= renderedSeed != trunk.seed;
                dirty |= renderedProfile != sceneryProfile;
                dirty |= !Mathf.Approximately(renderedBarkRepeatHeight, EffectiveBarkRepeatHeight);

#if UNITY_EDITOR
                if (sceneryProfile && lastRevision != sceneryProfile.revision)
                {
                    dirty = true;
                    lastRevision = sceneryProfile.revision;
                }
#endif

                if (dirty || !Application.isPlaying)
                {
                    renderedSeed = trunk.seed;
                    renderedProfile = sceneryProfile;
                    renderedBarkRepeatHeight = EffectiveBarkRepeatHeight;
                    ApplyVisualSettings();
                }


                // Position viewport backdrop quad and update per-frame altitude uniforms

                Vector3 eye = viewCamera.transform.position;
                float halfViewHeight = viewCamera.orthographicSize;

                sky.position = new Vector3(eye.x, eye.y, 2);
                sky.localScale = new Vector3(halfViewHeight * viewCamera.aspect + 0.02f, halfViewHeight + 0.02f, 1);

                float previewOffset = 0f;

#if UNITY_EDITOR
                if (!Application.isPlaying && previewHeightEnabled)
                {
                    previewOffset = previewHeight - eye.y;
                }
#endif

                float logicalEyeY = eye.y + previewOffset;

                forest.SetFloat(PreviewHeightOffsetId, previewOffset);
                forest.SetFloat(EyeYId, logicalEyeY);
                forest.SetFloat(HalfViewId, halfViewHeight);

                SceneryAtmosphere.ApplyAltitude(
                    forest,
                    sceneryProfile ? sceneryProfile.atmosphere : null,
                    logicalEyeY - EffectiveCanopyHeights.x
                );

                RefreshBark(logicalEyeY, halfViewHeight, previewOffset);
                dirty = false;
            }
        }

        void RefreshOriginal(float logicalCenterY, float halfViewHeight, float verticalShift)
        {
            float stripHeight = trunk.RowHeight * TrunkProfile.Subdivisions;
            int firstStrip = Mathf.FloorToInt((logicalCenterY - halfViewHeight) / stripHeight) - 1;
            int neededStrips = Mathf.CeilToInt(2f * halfViewHeight / stripHeight) + 4;

            EnsureStrips(neededStrips);

            // Keep the high-water camera capacity and reuse its slots in either direction.
            for (int stripIndex = firstStrip; stripIndex < firstStrip + strips.Count; stripIndex++)
            {
                int slotIndex = (stripIndex % strips.Count + strips.Count) % strips.Count;
                Strip strip = strips[slotIndex];

                bool needsPositionUpdate =
                    dirty ||
                    lastOffset != verticalShift ||
                    (verticalShift != 0 && strip.index == int.MinValue);

                if (needsPositionUpdate)
                {
                    strip.renderer.transform.localPosition = new Vector3(0, -verticalShift, 1);
                }

                if (!dirty && strip.index == stripIndex)
                {
                    continue;
                }

                strip.index = stripIndex;

                if (dirty)
                {
                    strip.renderer.enabled = true;
                    strip.renderer.SetPropertyBlock(null);
                    strip.mesh.Clear(false);
                }

                BuildStrip(strip.mesh, stripIndex);
            }
        }


        private void ApplyVisualSettings()
        {
            SceneryProfile profile = sceneryProfile;
            if (profile != null) profile.atmosphere?.ApplyStyle(forest);
            float quality = SceneryQuality;
            forest.SetFloat(SceneryQualityId, quality);
            bark.SetFloat(SceneryQualityId, quality);

            // Bark
            bark.SetTexture(MainTexId, profile != null ? profile.barkTexture : barkTexture);
            bark.SetColor(BarkDarkId, profile != null ? profile.barkShadow : barkShadow);
            bark.SetColor(BarkLightId, profile != null ? profile.barkLight : barkLight);
            bark.SetColor(BarkTintId, profile != null ? profile.barkTint : barkTint);
            bark.SetFloat(DetailId, profile != null ? profile.barkDetail : barkDetail);
            bark.SetFloat(BarkShadeStrengthId, profile != null ? profile.barkShadeStrength : barkShadeStrength);
            bark.SetFloat(BarkModeId, (float)(profile != null ? profile.barkMode : barkMode));

            // Forest textures
            forest.EnableKeyword("CLIMB_FOREST");
            forest.SetTexture(FarId, profile != null ? profile.farForest : farForest);
            forest.SetTexture(MiddleId, profile != null ? profile.middleForest : middleForest);
            forest.SetTexture(NearId, profile != null ? profile.nearForest : nearForest);

            // Texture modes
            forest.SetFloat(FarModeId, (float)(profile != null ? profile.farMode : farMode));
            forest.SetFloat(MiddleModeId, (float)(profile != null ? profile.middleMode : middleMode));
            forest.SetFloat(NearModeId, (float)(profile != null ? profile.nearMode : nearMode));

            // Forest palette
            SetForestColor(FarColorId, profile != null ? profile.farColor : farColor);
            SetForestColor(MidColorId, profile != null ? profile.middleColor : middleColor);
            SetForestColor(NearColorId, profile != null ? profile.nearColor : nearColor);

            // Sky and sunlight
            SetForestColor(LowSkyId, profile != null ? profile.lowerSky : lowerSky);
            SetForestColor(HighSkyId, profile != null ? profile.canopySky : canopySky);
            SetForestColor(SunId, profile != null ? profile.sunlight : sunlight);

            // Layer transformations
            forest.SetVector(ParallaxId, profile != null ? profile.parallax : parallax);
            forest.SetVector(RepeatsId, profile != null ? profile.layerRepeatHeight : layerRepeatHeight);
            forest.SetFloat(DensityId, profile != null ? profile.vegetationDensity : vegetationDensity);
            forest.SetFloat(ForestTintStrengthId, profile != null ? profile.forestTintStrength : forestTintStrength);
            forest.SetFloat(UVBendId, profile != null ? profile.forestDistortion : forestDistortion);

            // Height progression
            Vector2 heights = EffectiveCanopyHeights;
            forest.SetVector(CanopyId, new Vector4(heights.x, Mathf.Max(heights.x + 1f, heights.y), 0f, 0f));
            forest.SetVector(LowerLayerOpacityId, profile != null ? profile.lowerLayerOpacity : lowerLayerOpacity);
            forest.SetVector(CanopyLayerOpacityId, profile != null ? profile.canopyLayerOpacity : canopyLayerOpacity);

            bool usePalette = profile != null ? profile.useCanopyPalette : useCanopyPalette;
            forest.SetFloat(CanopyPaletteEnabledId, usePalette ? 1f : 0f);
            SetForestColor(CanopyFarColorId, profile != null ? profile.canopyFarColor : canopyFarColor);
            SetForestColor(CanopyMiddleColorId, profile != null ? profile.canopyMiddleColor : canopyMiddleColor);
            SetForestColor(CanopyNearColorId, profile != null ? profile.canopyNearColor : canopyNearColor);

            // Lighting
            forest.SetFloat(SunStrengthId, profile != null ? profile.sunlightIntensity : sunlightIntensity);
            forest.SetFloat(TopShadeId, profile != null ? profile.topShading : topShading);
            forest.SetFloat(SkyGradientStrengthId, profile != null ? profile.skyGradientStrength : skyGradientStrength);

            // Near vegetation exclusion zone
            Vector2 fade = profile != null ? profile.nearLayerFade : nearLayerFade;
            float fadeStart = Mathf.Max(0f, fade.x);
            forest.SetVector(NearFadeId, new Vector4(fadeStart, Mathf.Max(fadeStart + 0.01f, fade.y), 0f, 0f));

            // Procedural sampling seed
            float seedOffset = (uint)trunk.seed % 1021 * 0.371f;
            forest.SetFloat(SeedId, seedOffset);
            bark.SetFloat(SeedId, seedOffset);
        }

        void SetForestColor(int propertyId, Color color)
        {
            forest.SetVector(propertyId, QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color);
        }

        static readonly int[] stripTriangles = BuildIndices();

        static int[] BuildIndices()
        {
            var indices = new int[6 * TrunkProfile.Subdivisions];
            for (int i = 0; i < TrunkProfile.Subdivisions; i++)
            {
                int vertexBase = 2 * i;
                int indexBase = 6 * i;
                indices[indexBase] = vertexBase;
                indices[indexBase + 1] = vertexBase + 2;
                indices[indexBase + 2] = vertexBase + 1;
                indices[indexBase + 3] = vertexBase + 1;
                indices[indexBase + 4] = vertexBase + 2;
                indices[indexBase + 5] = vertexBase + 3;
            }
            return indices;
        }

        void BuildStrip(Mesh mesh, int stripIndex)
        {
            float repeatHeight = Mathf.Max(2f, EffectiveBarkRepeatHeight);
            for (int i = 0; i <= TrunkProfile.Subdivisions; i++)
            {
                int row = stripIndex * TrunkProfile.Subdivisions + i;
                var edges = trunk.Row(row);
                float worldY = row * trunk.RowHeight;
                vertices[2 * i] = new Vector3(edges.x, worldY, 0);
                vertices[2 * i + 1] = new Vector3(edges.y, worldY, 0);
                float vCoord = worldY / repeatHeight;
                uvs[2 * i] = new Vector2(0, vCoord);
                uvs[2 * i + 1] = new Vector2(1, vCoord);
            }
            bool isFreshMesh = mesh.vertexCount == 0;
            mesh.vertices = vertices;
            mesh.uv = uvs;
            if (isFreshMesh) mesh.triangles = stripTriangles;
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
            ClimbQualitySettings.QualityChanged -= OnQualityChanged;
            foreach (var strip in strips) Release(strip.mesh);
            strips.Clear();
            ReleaseDetails();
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
            float halfViewHeight = viewCamera.orthographicSize + 2f;
            int startRow = Mathf.FloorToInt((viewCamera.transform.position.y - halfViewHeight) / trunk.RowHeight);
            int endRow = Mathf.CeilToInt((viewCamera.transform.position.y + halfViewHeight) / trunk.RowHeight);
            for (int row = startRow; row < endRow; row++)
            {
                var currentEdges = trunk.Row(row);
                var nextEdges = trunk.Row(row + 1);
                float y = row * trunk.RowHeight;
                float nextY = y + trunk.RowHeight;
                Gizmos.color = Color.green;
                Gizmos.DrawLine(new Vector3(currentEdges.x, y), new Vector3(nextEdges.x, nextY));
                Gizmos.DrawLine(new Vector3(currentEdges.y, y), new Vector3(nextEdges.y, nextY));
                Gizmos.color = Color.cyan;
                Gizmos.DrawLine(new Vector3((currentEdges.x + currentEdges.y) * 0.5f, y), new Vector3((nextEdges.x + nextEdges.y) * 0.5f, nextY));
                if (row % TrunkProfile.Subdivisions == 0)
                    Gizmos.DrawLine(new Vector3(currentEdges.x, y), new Vector3(currentEdges.y, y));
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
