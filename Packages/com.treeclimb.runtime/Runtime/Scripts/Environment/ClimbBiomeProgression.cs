using System;
using UnityEngine;

namespace TreeClimb
{
    public enum ClimbBiome
    {
        LowerForest = 0,
        UpperForest = 1,
        CanopyTransition = 2,
        Sky = 3
    }

    [Serializable]
    public sealed class BiomeEnemyProgressionSettings
    {
        [HideInInspector] public bool initialized;

        [Tooltip("Enforce sky-biome restriction for all natural shooting enemies and Shooting Corridor patterns.")]
        public bool requireSkyBiomeForShooters = true;

        [Range(0f, 1f), Tooltip("Normalized point across CanopyHeights [x..y] considered open Sky entry (1.0 = CanopyHeights.y).")]
        public float skyEntryThresholdFraction = 1f;

        [Min(0f), Tooltip("Grace altitude buffer above Sky entry before the first natural shooter can spawn.")]
        public float shooterGraceAltitude = 25f;

        [Min(0f), Tooltip("Altitude span over which sky shooter selection weight ramps from Initial Scale to 100%.")]
        public float shooterRampAltitude = 100f;

        [Range(0.05f, 1f), Tooltip("Initial relative shooting enemy weight multiplier at first sky unlock.")]
        public float initialSkyShooterScale = 0.35f;

        [Tooltip("Prevent Shooting Corridor from being selected naturally below the Sky threshold.")]
        public bool enforceShootingCorridorSkyOnly = true;

        [Tooltip("Scale enemy spawn probability below Sky when shooting weight is masked out so forest Bee/Caterpillar density stays unchanged.")]
        public bool preserveLowerBiomeEnemyDensity = true;

        [Tooltip("Fallback canopy [start, end] world Y when no ClimbEnvironment exists in the scene.")]
        public Vector2 fallbackCanopyHeights = new Vector2(500f, 600f);

        public void EnsureDefaults()
        {
            if (initialized) return;
            requireSkyBiomeForShooters = true;
            skyEntryThresholdFraction = 1f;
            shooterGraceAltitude = 25f;
            shooterRampAltitude = 100f;
            initialSkyShooterScale = 0.35f;
            enforceShootingCorridorSkyOnly = true;
            preserveLowerBiomeEnemyDensity = true;
            fallbackCanopyHeights = new Vector2(500f, 600f);
            initialized = true;
        }
    }

    public struct ClimbBiomeSnapshot
    {
        public float canopyStartY;
        public float canopyEndY;
        public float skyEntryY;
        public float shooterUnlockY;
        public bool requireSkyForShooters;
        public bool enforceShootingCorridorSkyOnly;
        public bool preserveLowerBiomeDensity;
        public float shooterRampAltitude;
        public float initialSkyShooterScale;

        public static ClimbBiomeSnapshot FromEnvironment(ClimbEnvironment environment, BiomeEnemyProgressionSettings settings)
        {
            settings?.EnsureDefaults();
            Vector2 heights = environment != null
                ? environment.EffectiveCanopyHeights
                : (settings != null ? settings.fallbackCanopyHeights : new Vector2(500f, 600f));

            float startY = heights.x;
            float endY = Mathf.Max(startY + 1f, heights.y);
            float skyEntryFraction = settings != null ? Mathf.Clamp01(settings.skyEntryThresholdFraction) : 1f;
            float skyY = Mathf.Lerp(startY, endY, skyEntryFraction);
            float graceAltitude = settings != null ? Mathf.Max(0f, settings.shooterGraceAltitude) : 25f;

            return new ClimbBiomeSnapshot
            {
                canopyStartY = startY,
                canopyEndY = endY,
                skyEntryY = skyY,
                shooterUnlockY = skyY + graceAltitude,
                requireSkyForShooters = settings == null || settings.requireSkyBiomeForShooters,
                enforceShootingCorridorSkyOnly = settings == null || settings.enforceShootingCorridorSkyOnly,
                preserveLowerBiomeDensity = settings == null || settings.preserveLowerBiomeEnemyDensity,
                shooterRampAltitude = settings != null ? Mathf.Max(0f, settings.shooterRampAltitude) : 100f,
                initialSkyShooterScale = settings != null ? Mathf.Clamp(settings.initialSkyShooterScale, 0.05f, 1f) : 0.35f
            };
        }

        public ClimbBiome GetBiome(float worldY)
        {
            if (worldY >= skyEntryY) return ClimbBiome.Sky;
            if (worldY >= canopyStartY) return ClimbBiome.CanopyTransition;
            if (worldY >= canopyStartY * 0.45f) return ClimbBiome.UpperForest;
            return ClimbBiome.LowerForest;
        }

        public float GetCanopyProgress01(float worldY)
        {
            return Mathf.InverseLerp(canopyStartY, canopyEndY, worldY);
        }

        public bool IsInSky(float worldY) => worldY >= skyEntryY;

        public bool IsShooterNaturallyEligible(float branchWorldY, out float rampScale)
        {
            if (!requireSkyForShooters)
            {
                rampScale = 1f;
                return true;
            }
            if (branchWorldY < shooterUnlockY)
            {
                rampScale = 0f;
                return false;
            }
            if (shooterRampAltitude <= 0.01f)
            {
                rampScale = 1f;
                return true;
            }
            float rampProgress = Mathf.Clamp01((branchWorldY - shooterUnlockY) / shooterRampAltitude);
            rampScale = Mathf.Lerp(initialSkyShooterScale, 1f, rampProgress);
            return true;
        }

        public void ApplyNaturalShooterFilter(
            float branchWorldY,
            Vector3 rawWeights,
            float rawChance,
            out Vector3 filteredWeights,
            out float filteredChance)
        {
            float staticWeight = Mathf.Max(0f, rawWeights.x);
            float movingWeight = Mathf.Max(0f, rawWeights.y);
            float shootingWeight = Mathf.Max(0f, rawWeights.z);

            if (IsShooterNaturallyEligible(branchWorldY, out float rampScale))
            {
                filteredWeights = new Vector3(staticWeight, movingWeight, shootingWeight * rampScale);
                filteredChance = Mathf.Clamp01(rawChance);
                return;
            }

            float rawTotal = staticWeight + movingWeight + shootingWeight;
            float nonShooterWeight = staticWeight + movingWeight;
            filteredWeights = new Vector3(staticWeight, movingWeight, 0f);
            if (preserveLowerBiomeDensity && rawTotal > 0.0001f && shootingWeight > 0f)
                filteredChance = Mathf.Clamp01(rawChance) * (nonShooterWeight / rawTotal);
            else
                filteredChance = Mathf.Clamp01(rawChance);
        }

        public static string FormatBiomeName(ClimbBiome biome)
        {
            switch (biome)
            {
                case ClimbBiome.LowerForest: return "Lower Forest";
                case ClimbBiome.UpperForest: return "Upper Forest";
                case ClimbBiome.CanopyTransition: return "Canopy Transition";
                default: return "Open Sky";
            }
        }
    }
}
