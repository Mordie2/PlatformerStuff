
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
        public Texture2D barkTexture;
        public SceneryTextureMode barkMode;

        public Color barkShadow =
            new Color(0.20f, 0.13f, 0.12f);

        public Color barkLight =
            new Color(0.59f, 0.42f, 0.28f);

        public Color barkTint = Color.white;

        [Min(2f)]
        public float barkRepeatHeight = 16f;

        [Range(0f, 1f)]
        public float barkDetail = 0.85f;

        [Range(0f, 1f)]
        public float barkShadeStrength = 0.5f;

        [Header("Forest Artwork")]
        public Texture2D farForest;
        public Texture2D middleForest;
        public Texture2D nearForest;

        public SceneryTextureMode farMode;
        public SceneryTextureMode middleMode;
        public SceneryTextureMode nearMode;

        [Header("Forest Palette")]
        public Color farColor =
            new Color(0.43f, 0.59f, 0.56f);

        public Color middleColor =
            new Color(0.28f, 0.46f, 0.43f);

        public Color nearColor =
            new Color(0.16f, 0.33f, 0.32f);

        [Header("Forest Settings")]
        public Vector3 parallax =
            new Vector3(0.12f, 0.33f, 0.58f);

        public Vector3 layerRepeatHeight =
            new Vector3(27f, 37f, 22f);

        [Range(0f, 1f)]
        public float vegetationDensity = 0.86f;

        [Range(0f, 1f)]
        public float forestTintStrength = 0f;

        [Range(0f, 0.5f)]
        public float forestDistortion = 0.10f;

        public Vector2 nearLayerFade =
            new Vector2(2.4f, 5.2f);

        [Header("Sky")]
        public Color lowerSky =
            new Color(0.44f, 0.61f, 0.55f);

        public Color canopySky =
            new Color(0.71f, 0.86f, 0.93f);

        public Color sunlight =
            new Color(0.98f, 0.89f, 0.68f);

        [Header("Lighting")]
        [Range(0f, 3f)]
        public float sunlightIntensity = 1f;

        [Range(0f, 1f)]
        public float topShading = 0.65f;

        [Range(0f, 1f)]
        public float skyGradientStrength = 0.14f;

        [Header("Height Progression")]
        public Vector2 canopyHeights =
            new Vector2(30f, 190f);

        public Vector3 lowerLayerOpacity =
            new Vector3(0.80f, 0.86f, 0.84f);

        public Vector3 canopyLayerOpacity =
            new Vector3(0.33f, 0.30f, 0.34f);

        [Header("Canopy Palette")]
        public bool useCanopyPalette;

        public Color canopyFarColor =
            new Color(0.65f, 0.76f, 0.82f);

        public Color canopyMiddleColor =
            new Color(0.42f, 0.60f, 0.66f);

        public Color canopyNearColor =
            new Color(0.30f, 0.48f, 0.49f);
    }
}
