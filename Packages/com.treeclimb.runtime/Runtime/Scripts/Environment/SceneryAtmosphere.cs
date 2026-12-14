using System;
using UnityEngine;

namespace TreeClimb
{
    // All bands share the existing canopy start as their altitude origin.
    [Serializable]
    public class SceneryBand
    {
        public bool enabled;
        [Tooltip("Start and end of fade-in, in world units above the canopy start height.")]
        public Vector2 fadeIn = new Vector2(0, 60);
        [Tooltip("Start and end of fade-out above the canopy start. Leave both at zero to remain visible.")]
        public Vector2 fadeOut;

        public float Weight(float height)
        {
            if (!enabled || height <= fadeIn.x) return 0f;
            float weight = Ramp(height, fadeIn);
            return fadeOut.y > fadeOut.x ? weight * (1f - Ramp(height, fadeOut)) : weight;
        }

        public static float Ramp(float height, Vector2 range)
        {
            float t = Mathf.InverseLerp(range.x, Mathf.Max(range.x + 0.01f, range.y), height);
            return t * t * (3f - 2f * t);
        }
    }

    [Serializable]
    public class AltitudeSky : SceneryBand
    {
        [Tooltip("Start and end of the deep-blue transition, in world units above canopy start.")]
        public Vector2 deepTransition = new Vector2(250, 500);
        public Color openHorizon = new Color(.83f, .9f, .9f);
        public Color openZenith = new Color(.48f, .75f, .86f);
        public Color highHorizon = new Color(.65f, .83f, .89f);
        public Color highZenith = new Color(.30f, .56f, .77f);
    }

    [Serializable]
    public class CloudBank : SceneryBand
    {
        [Tooltip("Single cloud on transparent background. Its aspect ratio is preserved.")]
        public Texture2D texture;
        [Tooltip("Tint applied to cloud textures in this layer.")]
        public Color tint = Color.white;
        [Range(0,1), Tooltip("Maximum opacity of this cloud bank when fully faded in.")] public float opacity = .52f;
        [Range(0,1), Tooltip("Light/dark shading contrast within each cloud.")] public float contrast = .42f;
        [Min(.1f), Tooltip("Horizontal size of each cloud in world units.")] public float width = 8f;
        [Range(.05f,1f), Tooltip("How densely clouds populate the sky band.")] public float density = .8f;
        [Tooltip("Horizontal wind in world units per second.")]
        public float horizontalSpeed = .22f;
        [Range(0,1), Tooltip("Vertical scroll speed relative to camera climb (lower = more distant).")] public float verticalParallax = .12f;
        [Tooltip("Manual horizontal/vertical offset in world units.")]
        public Vector2 offset;
    }

    [Serializable]
    public class AtmosphericHaze : SceneryBand
    {
        [Tooltip("Color tint of the drifting canopy mist/haze layer.")]
        public Color tint = new Color(.78f, .86f, .80f);
        [Range(0,1), Tooltip("Maximum opacity of the atmospheric haze.")] public float opacity = .25f;
        [Range(0,1), Tooltip("Visual thickness/coverage of the haze.")] public float density = .58f;
        [Range(.01f,1), Tooltip("Edge softness of haze wisps.")] public float softness = .8f;
        [Min(.1f), Tooltip("World-unit pattern scale of the haze.")] public float scale = 8f;
        [Tooltip("Drift speed (X, Y) in world units per second.")]
        public Vector2 wind = new Vector2(.12f, .035f);
    }

    [Serializable]
    public class DistantCanopy : SceneryBand
    {
        [Tooltip("Optional repeating treetop strip. Use transparent artwork. Scale sets its width in world units.")]
        public Texture2D texture;
        [Tooltip("Color tint multiplied over the distant canopy strip.")]
        public Color tint = new Color(.38f, .55f, .53f);
        [Range(0,1), Tooltip("Maximum opacity of the distant treetop horizon.")] public float opacity = .55f;
        [Min(.1f), Tooltip("Horizontal width of one canopy strip tile in world units.")] public float scale = 10f;
        [Range(0,1), Tooltip("Vertical scroll speed relative to camera climb.")] public float verticalParallax = .045f;
        [Tooltip("Horizontal and vertical position in world units relative to the centre of the view at canopy start.")]
        public Vector2 offset = new Vector2(0, 1.5f);
    }

    [Serializable]
    public class SkySunlight : SceneryBand
    {
        [Tooltip("Viewport coordinates. Bottom-left is (0,0), top-right is (1,1).")]
        public Vector2 position = new Vector2(.72f, .79f);
        public Color tint = new Color(1f, .91f, .72f);
        [Range(0,1)] public float glowIntensity = .18f;
        [Min(.01f)] public float glowSize = .32f;
        [Range(.01f,1)] public float glowSoftness = .9f;
        [Tooltip("Direction of shafts in screen space.")]
        public Vector2 shaftDirection = new Vector2(-.43f, -1);
        [Range(0,1)] public float shaftIntensity = .045f;
        [Range(.01f,.9f)] public float shaftWidth = .23f;
        [Range(.01f,1)] public float shaftSoftness = .85f;
    }

    [Serializable]
    public class SkyMotes : SceneryBand
    {
        public Color tint = new Color(.96f, .89f, .70f);
        [Range(0,1)] public float opacity = .28f;
        [Range(0,1)] public float density = .3f;
        [Range(.005f, .16f)] public float size = .034f;
        [Min(0)] public float speed = .24f;
        public Vector2 windDirection = new Vector2(.8f, .45f);
    }

    [Serializable]
    public class SceneryAtmosphere
    {
        public AltitudeSky gradients = new AltitudeSky { fadeIn = new Vector2(0, 100) };
        public CloudBank farClouds = new CloudBank
        {
            fadeIn = new Vector2(85, 180), width = 12f, opacity = .37f,
            contrast = .17f, horizontalSpeed = .08f, verticalParallax = .035f
        };
        public CloudBank nearClouds = new CloudBank { fadeIn = new Vector2(110, 265) };
        public AtmosphericHaze haze = new AtmosphericHaze { fadeOut = new Vector2(100, 245) };
        public DistantCanopy distantCanopy = new DistantCanopy { fadeOut = new Vector2(65, 135) };
        public SkySunlight sunlight = new SkySunlight();
        public SkyMotes ambientParticles = new SkyMotes { fadeOut = new Vector2(100, 240) };

        static readonly int SkyWeights = Shader.PropertyToID("_SkyWeights");
        static readonly int AirWeights = Shader.PropertyToID("_AirWeights");
        static readonly int OpenHorizonId = Shader.PropertyToID("_OpenHorizon");
        static readonly int OpenZenithId = Shader.PropertyToID("_OpenZenith");
        static readonly int HighHorizonId = Shader.PropertyToID("_HighHorizon");
        static readonly int HighZenithId = Shader.PropertyToID("_HighZenith");
        static readonly int HazeTintId = Shader.PropertyToID("_HazeTint");
        static readonly int HazeShapeId = Shader.PropertyToID("_HazeShape");
        static readonly int HazeWindId = Shader.PropertyToID("_HazeWind");
        static readonly int CrownTexId = Shader.PropertyToID("_CrownTex");
        static readonly int CrownTintId = Shader.PropertyToID("_CrownTint");
        static readonly int CrownShapeId = Shader.PropertyToID("_CrownShape");
        static readonly int CrownOffsetId = Shader.PropertyToID("_CrownOffset");
        static readonly int GlowTintId = Shader.PropertyToID("_GlowTint");
        static readonly int GlowId = Shader.PropertyToID("_Glow");
        static readonly int ShaftId = Shader.PropertyToID("_Shaft");
        static readonly int LightStrengthId = Shader.PropertyToID("_LightStrength");
        static readonly int MoteTintId = Shader.PropertyToID("_MoteTint");
        static readonly int MotesId = Shader.PropertyToID("_Motes");
        static readonly int FarCloudTexId = Shader.PropertyToID("_FarCloudTex");
        static readonly int FarCloudTintId = Shader.PropertyToID("_FarCloudTint");
        static readonly int FarCloudShapeId = Shader.PropertyToID("_FarCloudShape");
        static readonly int FarCloudMotionId = Shader.PropertyToID("_FarCloudMotion");
        static readonly int NearCloudTexId = Shader.PropertyToID("_NearCloudTex");
        static readonly int NearCloudTintId = Shader.PropertyToID("_NearCloudTint");
        static readonly int NearCloudShapeId = Shader.PropertyToID("_NearCloudShape");
        static readonly int NearCloudMotionId = Shader.PropertyToID("_NearCloudMotion");

        internal void ApplyStyle(Material m)
        {
            SetTint(m, OpenHorizonId, gradients.openHorizon);
            SetTint(m, OpenZenithId, gradients.openZenith);
            SetTint(m, HighHorizonId, gradients.highHorizon);
            SetTint(m, HighZenithId, gradients.highZenith);
            ApplyCloud(m, FarCloudTexId, FarCloudTintId, FarCloudShapeId, FarCloudMotionId, farClouds);
            ApplyCloud(m, NearCloudTexId, NearCloudTintId, NearCloudShapeId, NearCloudMotionId, nearClouds);
            SetTint(m, HazeTintId, haze.tint);
            m.SetVector(HazeShapeId, new Vector4(haze.density, haze.softness, Mathf.Max(.1f, haze.scale), 0));
            m.SetVector(HazeWindId, haze.wind);
            m.SetTexture(CrownTexId, distantCanopy.texture);
            SetTint(m, CrownTintId, distantCanopy.tint);
            m.SetVector(CrownShapeId, new Vector4(Mathf.Max(.1f, distantCanopy.scale), distantCanopy.verticalParallax,
                distantCanopy.texture ? 1f : 0f, distantCanopy.texture ? (float)distantCanopy.texture.width / distantCanopy.texture.height : 1f));
            m.SetVector(CrownOffsetId, distantCanopy.offset);
            SetTint(m, GlowTintId, sunlight.tint);
            m.SetVector(GlowId, new Vector4(sunlight.position.x, sunlight.position.y, sunlight.glowSize, sunlight.glowSoftness));
            Vector2 direction = sunlight.shaftDirection.normalized;
            m.SetVector(ShaftId, new Vector4(-direction.y, direction.x, sunlight.shaftWidth, sunlight.shaftSoftness));
            m.SetVector(LightStrengthId, new Vector4(sunlight.glowIntensity, sunlight.shaftIntensity, 0, 0));
            SetTint(m, MoteTintId, ambientParticles.tint);
            Vector2 wind = ambientParticles.windDirection.normalized * ambientParticles.speed;
            m.SetVector(MotesId, new Vector4(ambientParticles.size, ambientParticles.density, wind.x, wind.y));
        }

        static void SetTint(Material m, int id, Color color)
        {
            m.SetVector(id, QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color);
        }

        static void ApplyCloud(Material m, int texId, int tintId, int shapeId, int motionId, CloudBank bank)
        {
            m.SetTexture(texId, bank.texture);
            SetTint(m, tintId, bank.tint);
            float aspect = bank.texture ? (float)bank.texture.width / bank.texture.height : 1f;
            m.SetVector(shapeId, new Vector4(Mathf.Max(.1f, bank.width), aspect, bank.density, bank.contrast));
            m.SetVector(motionId, new Vector4(bank.horizontalSpeed, bank.verticalParallax, bank.offset.x, bank.offset.y));
        }

        internal static void ApplyAltitude(Material m, SceneryAtmosphere a, float height)
        {
            Vector4 sky = Vector4.zero, air = Vector4.zero;
            if (a != null && height > 0f)
            {
                sky.x = a.gradients.Weight(height);
                sky.y = SceneryBand.Ramp(height, a.gradients.deepTransition);
                sky.z = a.farClouds.texture ? a.farClouds.Weight(height) * a.farClouds.opacity : 0;
                sky.w = a.nearClouds.texture ? a.nearClouds.Weight(height) * a.nearClouds.opacity : 0;
                air.x = a.haze.Weight(height) * a.haze.opacity;
                air.y = a.distantCanopy.Weight(height) * a.distantCanopy.opacity;
                air.z = a.sunlight.Weight(height);
                air.w = a.ambientParticles.Weight(height) * a.ambientParticles.opacity;
            }
            m.SetVector(SkyWeights, sky);
            m.SetVector(AirWeights, air);
        }
    }

}
