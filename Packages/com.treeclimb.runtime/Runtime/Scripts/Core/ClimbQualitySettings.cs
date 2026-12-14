using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TreeClimb
{
    public enum ClimbQualityLevel
    {
        Low = 0,
        Medium = 1,
        High = 2
    }

    public struct ClimbQualityConfig
    {
        public float particleMultiplier;
        public bool allowBranchBend;
        public int sceneryQuality; // 0 = Low, 1 = Medium, 2 = High
        public float renderScale;
        public int targetFrameRate;
    }

    /// <summary>
    /// Central visual-quality profile manager (Low, Medium, High). Scales particle density,
    /// branch bend VFX, scenery shader detail, and mobile URP renderScale without ever
    /// altering physics, jump trajectories, or procedural generation.
    /// </summary>
    public static class ClimbQualitySettings
    {
        const string PrefKey = "TreeClimb.QualityLevel";
        static bool initialized;
        internal static bool ManageFrameRate = true;
        internal static bool PersistPreference = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            EndScope();
            QualityChanged = null;
        }

        internal static void EndScope()
        {
            RestorePipelineSettings();
            initialized = false;
            ManageFrameRate = true;
            PersistPreference = true;
        }
        static ClimbQualityLevel currentLevel = ClimbQualityLevel.High;
        static bool hasCapturedRenderScale;
        static float savedRenderScale = 1f;
        static UniversalRenderPipelineAsset capturedUrp;

        public static event Action<ClimbQualityLevel> QualityChanged;

        public static ClimbQualityLevel CurrentLevel
        {
            get
            {
                EnsureInitialized();
                return currentLevel;
            }
        }

        public static ClimbQualityConfig CurrentConfig => GetConfig(CurrentLevel);

        public static ClimbQualityConfig GetConfig(ClimbQualityLevel level)
        {
            switch (level)
            {
                case ClimbQualityLevel.Low:
                    return new ClimbQualityConfig
                    {
                        particleMultiplier = 0.45f,
                        allowBranchBend = false,
                        sceneryQuality = 0,
                        renderScale = 0.75f,
                        targetFrameRate = 60
                    };
                case ClimbQualityLevel.Medium:
                    return new ClimbQualityConfig
                    {
                        particleMultiplier = 0.80f,
                        allowBranchBend = true,
                        sceneryQuality = 1,
                        renderScale = 0.85f,
                        targetFrameRate = 60
                    };
                default:
                    return new ClimbQualityConfig
                    {
                        particleMultiplier = 1f,
                        allowBranchBend = true,
                        sceneryQuality = 2,
                        renderScale = 1f,
                        targetFrameRate = 60
                    };
            }
        }

        public static void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;
            if (PlayerPrefs.HasKey(PrefKey))
            {
                int saved = Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, 1), 0, 2);
                currentLevel = (ClimbQualityLevel)saved;
            }
            else
            {
                currentLevel = Application.isMobilePlatform ? ClimbQualityLevel.Medium : ClimbQualityLevel.High;
            }
        }

        public static void SetLevel(ClimbQualityLevel level, bool persist = true)
        {
            initialized = true;
            bool changed = currentLevel != level;
            currentLevel = level;
            if (persist && PersistPreference)
            {
                PlayerPrefs.SetInt(PrefKey, (int)level);
                PlayerPrefs.Save();
            }
            if (changed)
            {
                ApplyActivePipelineSettings();
                QualityChanged?.Invoke(level);
            }
        }

        public static void ApplyActivePipelineSettings()
        {
            EnsureInitialized();
            var cfg = GetConfig(currentLevel);
#if UNITY_ANDROID || UNITY_IOS
            if (ManageFrameRate)
            {
                Application.targetFrameRate = cfg.targetFrameRate;
            }
#endif
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                if (!hasCapturedRenderScale)
                {
                    capturedUrp = urp;
                    savedRenderScale = urp.renderScale;
                    hasCapturedRenderScale = true;
                }
                if (Application.isPlaying && Application.isMobilePlatform)
                    urp.renderScale = cfg.renderScale;
            }
        }

        public static void RestorePipelineSettings()
        {
            if (hasCapturedRenderScale && capturedUrp != null)
            {
                capturedUrp.renderScale = savedRenderScale;
            }
            hasCapturedRenderScale = false;
            capturedUrp = null;
        }
    }
}
