
using UnityEngine;

namespace TreeClimb
{
    [CreateAssetMenu(
        fileName = "NewSceneryProfile",
        menuName = "Tree Climb/Scenery Profile"
    )]
    public class SceneryProfile : ScriptableObject
    {
        public SceneryAtmosphere atmosphere = new SceneryAtmosphere();

        [Header("Bark")]
        [Tooltip("Vertically tiling trunk bark texture (Art/Environment/Forest/Bark.png).")]
        public Texture2D barkTexture;
        [Tooltip("Controls whether the bark uses artwork, procedural shader detail, or a blend.")]
        public SceneryTextureMode barkMode;

        [Tooltip("Shadow tint applied to darker bark crevices.")]
        public Color barkShadow =
            new Color(0.20f, 0.13f, 0.12f);

        [Tooltip("Highlight tint applied to lit bark surfaces.")]
        public Color barkLight =
            new Color(0.59f, 0.42f, 0.28f);

        [Tooltip("Overall color multiplier for the bark artwork.")]
        public Color barkTint = Color.white;

        [Min(2f), Tooltip("Vertical world-unit height before the bark texture repeats.")]
        public float barkRepeatHeight = 16f;

        [Range(0f, 1f), Tooltip("Strength of fine bark detail shading.")]
        public float barkDetail = 0.85f;

        [Range(0f, 1f), Tooltip("Strength of cylindrical lighting/shading across the trunk.")]
        public float barkShadeStrength = 0.5f;

        public BarkVariation barkVariation = new BarkVariation();

#if UNITY_EDITOR
        [System.NonSerialized] internal int revision;
        void OnValidate() => revision++;
#endif

        [Header("Forest Artwork")]
        [Tooltip("Farthest parallax forest layer texture (slowest scrolling).")]
        public Texture2D farForest;
        [Tooltip("Middle parallax forest trunks texture.")]
        public Texture2D middleForest;
        [Tooltip("Nearest parallax foliage/canopy fronds texture (fastest scrolling).")]
        public Texture2D nearForest;

        public SceneryTextureMode farMode;
        public SceneryTextureMode middleMode;
        public SceneryTextureMode nearMode;

        [Header("Forest Palette")]
        [Tooltip("Tint color for the far forest layer in the lower forest biome.")]
        public Color farColor =
            new Color(0.43f, 0.59f, 0.56f);

        [Tooltip("Tint color for the middle forest layer in the lower forest biome.")]
        public Color middleColor =
            new Color(0.28f, 0.46f, 0.43f);

        [Tooltip("Tint color for the near forest layer in the lower forest biome.")]
        public Color nearColor =
            new Color(0.16f, 0.33f, 0.32f);

        [Header("Forest Settings")]
        [Tooltip("Vertical parallax speeds for (Far, Middle, Near) forest layers. Higher values scroll faster.")]
        public Vector3 parallax =
            new Vector3(0.12f, 0.33f, 0.58f);

        [Tooltip("Vertical tiling height in world units for (Far, Middle, Near) forest layers.")]
        public Vector3 layerRepeatHeight =
            new Vector3(27f, 37f, 22f);

        [Range(0f, 1f), Tooltip("Overall visual fullness of the background forest foliage.")]
        public float vegetationDensity = 0.86f;

        [Range(0f, 1f), Tooltip("How strongly forest palette colors tint the source textures (0 = original texture colors).")]
        public float forestTintStrength = 0f;

        [Range(0f, 0.5f), Tooltip("Subtle organic distortion/sway applied to forest background layers.")]
        public float forestDistortion = 0.10f;

        [Tooltip("Horizontal fade range (inner, outer) for the near foliage layer near screen edges.")]
        public Vector2 nearLayerFade =
            new Vector2(2.4f, 5.2f);

        [Header("Sky")]
        [Tooltip("Sky backdrop color near the lower forest floor.")]
        public Color lowerSky =
            new Color(0.44f, 0.61f, 0.55f);

        [Tooltip("Sky backdrop color as the climb enters the canopy.")]
        public Color canopySky =
            new Color(0.71f, 0.86f, 0.93f);

        [Tooltip("Directional sunlight tint used across trunk and foliage highlights.")]
        public Color sunlight =
            new Color(0.98f, 0.89f, 0.68f);

        [Header("Lighting")]
        [Range(0f, 3f), Tooltip("Overall brightness multiplier for directional sunlight.")]
        public float sunlightIntensity = 1f;

        [Range(0f, 1f), Tooltip("Strength of top-down ambient shading.")]
        public float topShading = 0.65f;

        [Range(0f, 1f), Tooltip("Vertical contrast of the background sky gradient.")]
        public float skyGradientStrength = 0.14f;

        [Header("Height Progression")]
        [Tooltip("World-unit altitudes (Canopy Start, Sky Entry). Also drives gameplay Sky-biome shooter unlock — coordinate changes with a developer.")]
        public Vector2 canopyHeights =
            new Vector2(30f, 190f);

        [Tooltip("Opacity of (Far, Middle, Near) forest layers below the canopy.")]
        public Vector3 lowerLayerOpacity =
            new Vector3(0.80f, 0.86f, 0.84f);

        [Tooltip("Opacity of (Far, Middle, Near) forest layers once inside the canopy.")]
        public Vector3 canopyLayerOpacity =
            new Vector3(0.33f, 0.30f, 0.34f);

        [Header("Canopy Palette")]
        [Tooltip("Blend forest layer tints toward the canopy palette colors as altitude increases.")]
        public bool useCanopyPalette;

        public Color canopyFarColor =
            new Color(0.65f, 0.76f, 0.82f);

        public Color canopyMiddleColor =
            new Color(0.42f, 0.60f, 0.66f);

        public Color canopyNearColor =
            new Color(0.30f, 0.48f, 0.49f);
    }
}
