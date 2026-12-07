using System;
using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    [Flags] public enum PlatformTypes { None = 0, Static = 1, Moving = 2, Breakable = 4, All = 7 }
    [Flags] public enum EnemyTypes { None = 0, Static = 1, Moving = 2, Shooting = 4, All = 7 }
    [Flags] public enum PickupTypes { None = 0, Spring = 1, Freeze = 2, Rocket = 4, All = 7 }

    [Serializable]
    public sealed class XpTier
    {
        [Min(0)] public int minimumScore;
        [Min(0)] public int xp;
        public XpTier(int score, int reward) { minimumScore = score; xp = reward; }
        public static XpTier[] Defaults() => new[] { new XpTier(0, 5), new XpTier(500, 10),
            new XpTier(1000, 15), new XpTier(2000, 20), new XpTier(3000, 30) };
    }

    [Serializable]
    public sealed class GameplayStage
    {
        public string displayName = "New stage";
        [Min(0)] public int minimumScore;
        public PlatformTypes platforms = PlatformTypes.Static;
        public Vector3 platformWeights = new Vector3(1, 0, 0);
        [Header("Platform Density")]

        [Tooltip("Override global vertical spacing for this difficulty stage.")]
        public bool overrideVerticalSpacing;
        public bool overrideMovementMode;
        public MovingReachability movementMode;
        public bool overrideMovementTuning;
        [Min(0f)] public float movementSpeed = 2f;
        [Min(0f)] public float horizontalTravel = 6f;
        [Min(0f)] public float verticalTravel = 4f;

        [Min(0.1f)]
        public float minimumVerticalSpacing = 1.8f;

        [Min(0.1f)]
        public float maximumVerticalSpacing = 2.2f;
        public EnemyTypes enemies;
        [Range(0, 1)] public float enemyChance;
        public Vector3 enemyWeights;
        public PickupTypes pickups;
        [Range(0, 1)] public float pickupChance;
        public Vector3 pickupWeights;
        public StagePatternSettings patternSettings = new StagePatternSettings();

        public Vector3 Platforms(GameplayProfile p) => MaskWeights(platformWeights, (int)(platforms & p.platforms.enabledTypes));
        public Vector3 Enemies(GameplayProfile p) => p.enemies.spawn ?
            MaskWeights(enemyWeights, (int)(enemies & p.enemies.enabledTypes)) : Vector3.zero;
        public Vector3 Pickups(GameplayProfile p) => p.powerups.spawn ?
            MaskWeights(pickupWeights, (int)(pickups & p.powerups.enabledTypes)) : Vector3.zero;

        static Vector3 MaskWeights(Vector3 w, int mask) => new Vector3(
            (mask & 1) != 0 ? Mathf.Max(0, w.x) : 0,
            (mask & 2) != 0 ? Mathf.Max(0, w.y) : 0,
            (mask & 4) != 0 ? Mathf.Max(0, w.z) : 0);
        public static float Total(Vector3 weights) => weights.x + weights.y + weights.z;
        public float PickupRate(Vector3 enabled, bool movingBranch, out Vector3 eligible)
        {
            eligible = enabled;
            if (movingBranch) eligible.x = 0;
            float total = Total(enabled);
            return total > 0 ? Mathf.Clamp01(pickupChance) * Total(eligible) / total : 0f;
        }
        public static int Pick(Vector3 weights, System.Random random)
        {
            double roll = random.NextDouble() * Total(weights);
            return roll < weights.x ? 0 : roll < weights.x + weights.y ? 1 : 2;
        }
    }

    [Serializable]
    public sealed class PlayerTuning
    {
        [Tooltip("Keep the current input selection, including the Android tilt default.")] public bool keepCurrentControls = true;
        public PlatformerControlMode controlMode;
        [Min(0.1f)] public float moveSpeed = 6f;
        [Min(0.1f)] public float acceleration = 40f;
        [Min(0.1f)] public float deceleration = 48f;
        [Min(0.1f)] public float bounceSpeed = 12f;
        [Min(0.1f)] public float boostedBounceSpeed = 18f;
        [Min(0.1f)] public float gravityScale = 3f;
        [Min(0.5f)] public float horizontalLimit = 4.7f;
        public bool screenWrapping = true;
        public float windStrength = 0f;
        [Min(0.1f)] public float tiltSensitivity = 3f;
        [Range(0f, 0.9f)] public float tiltDeadZone = 0.08f;
        public bool invertTilt = false;
        [Min(0f)] public float tiltSmoothing = 10f;
    }

    [Serializable]
    public sealed class PlatformsTuning
    {
        [Tooltip("Generate new branches above the authored starting layout.")] public bool generate = true;
        [Tooltip("Include the scene's hand-placed starting branches.")] public bool useStartingLayout = true;
        public bool preventPlatformOverlap = true;
        [Min(0f)] public float minimumMovementClearance = 0.1f;
        [Range(1, 64)] public int maximumPlacementAttempts = 12;
        public MovingReachability movementMode;
        public PlatformTypes enabledTypes = PlatformTypes.All;
        public Vector2 branchLength = new Vector2(2.7f, 3.2f);
        [Range(0.35f, 1.5f)] public float branchThickness = 0.83f;
        public Vector2 attachmentOverlap = new Vector2(0.16f, 0.85f);
        [Range(0f, 1f)] public float rightBranchChance = 0.5f;
        [Min(0.1f)] public float minimumVerticalSpacing = 1.8f;
        [Min(0.1f)] public float maximumVerticalSpacing = 2.15f;
        [Min(0f)] public float horizontalSpawnRange = 3.65f;
        [Min(0f)] public float minimumHorizontalOffset = 1.45f;
        [Min(0f)] public float maximumHorizontalStep = 2.2f;
        [Range(0f, 1f)] public float horizontalDirectionPersistence = 0.75f;
        [Range(0f, 1f)] public float horizontalMovementChance = 0.5f;
        [Min(0f)] public float platformMovementSpeed = 0.25f;
        [Min(0f)] public float horizontalTravelRange = 9.32f;
        [Min(0f)] public float verticalTravelRange = 6.2f;
        [Min(0f)] public float platformBreakDelay = 0.12f;
        public BreakableFairnessSettings breakableFairness = new BreakableFairnessSettings();
    }

    [Serializable]
    public sealed class EnemiesTuning
    {
        public bool spawn = true;
        public EnemyTypes enabledTypes = EnemyTypes.All;
        [Min(0)] public int clearBranchesBetweenEnemies = 1;
        [Min(0f), Tooltip("Seconds of warning before an eligible shot.")] public float anticipation = 0.65f;
        [Min(0)] public int minimumSafePlatformsBetweenLethalEnemies = 1;
        [Min(0f)] public float horizontalKnockback = 6f;
        [Min(0f)] public float verticalKnockback = 4f;
        [Min(0f)] public float enemyKnockbackCooldown = 0.8f;
        [Min(0f)] public float enemySteeringSuppression = 0.2f;
        [Range(0f, 1f)] public float enemyHorizontalMovementChance = 0.5f;
        [Min(0f)] public float enemyMovementSpeed = 0.6f;
        [Min(0f)] public float enemyHorizontalTravelRange = 0.6f;
        [Min(0f)] public float enemyVerticalTravelRange = 0.6f;
        [Min(0.1f)] public float enemyStompBounceStrength = 12f;
        [Min(0.1f)] public float enemyFireInterval = 5f;
        [Min(0f)] public float enemyShootingRange = 7f;
        [Min(0.1f)] public float enemyProjectileSpeed = 3f;
        [Min(0.1f)] public float enemyProjectileLifetime = 6f;
        [Min(0.05f)] public float enemyProjectileSize = 0.18f;
        [Min(0.1f)] public float shootingEnemyStompBounce = 12f;
        public BiomeEnemyProgressionSettings biomeProgression = new BiomeEnemyProgressionSettings();
    }

    [Serializable]
    public sealed class PowerupsTuning
    {
        public bool spawn = true;
        public PickupTypes enabledTypes = PickupTypes.All;
        [Min(0)] public int clearBranchesBetweenPickups = 1;
        [Min(1f)] public float springSpeedMultiplier = 1.35f;
        [Min(0.1f)] public float rocketSpeed = 12f;
        [Min(0.1f)] public float rocketDuration = 1.65f;
        [Range(0f, 2f)] public float rocketSteeringMultiplier = 1f;
        [Min(0f)] public float rocketExitProtection = 0.4f;
        [Min(0.1f)] public float freezeRadius = 5f;
        [Min(0.1f)] public float freezeDuration = 5f;
    }

    [Serializable]
    public sealed class RewardsTuning
    {
        [Tooltip("Practice runs display results locally and skip persistent rewards and host reward events.")] public bool practice;
        public XpTier[] xp = XpTier.Defaults();
        public PlatformerCollectibleRewards collectibles = new PlatformerCollectibleRewards();
        [Min(0.01f)] public float scoreScale = 100f;
        [Min(0)] public int staticEnemyKillScore = 25;
        [Min(0)] public int movingEnemyKillScore = 50;
        [Min(0)] public int shootingEnemyKillScore = 100;
    }

    [Serializable]
    public sealed class AdvancedTuning
    {
        [Tooltip("Minimum world height for procedural enemies and pickups.")] public float firstEncounterHeight = 4f;
        public int seed = 0;
        [Min(4)] public int platformsAhead = 4;
        [Min(0f)] public float generationDistanceAhead = 6f;
        [Min(1f)] public float platformCleanupDistance = 13f;
        [Range(0.2f, 0.9f)] public float jumpHeightSafety = 0.88f;
        [Range(0.2f, 0.9f)] public float minimumJumpHeightFraction = 0.72f;
        [Range(0.2f, 0.9f)] public float horizontalReachSafety = 0.85f;
        [Min(0.05f)] public float minimumPlatformClearance = 0.2f;
        [Min(1f)] public float deathFallDistance = 10f;
        [Min(0f)] public float lookAhead = 2f;
        [Min(0.01f)] public float smoothTime = 0.2f;
        [Min(0.01f)] public float downwardSmoothTime = 0.28f;
        [Min(0f)] public float verticalDeadZone = 0.6f;
        [Min(1f)] public float minimumHalfHeight = 7f;
        [Min(1f)] public float minimumHalfWidth = 5.5f;
    }

    [CreateAssetMenu(menuName = "Tree Climb/Gameplay Profile")]
    public sealed class GameplayProfile : ScriptableObject
    {
        public PlayerTuning player = new PlayerTuning();
        public PlatformsTuning platforms = new PlatformsTuning();
        public EnemiesTuning enemies = new EnemiesTuning();
        public PowerupsTuning powerups = new PowerupsTuning();
        public RewardsTuning rewards = new RewardsTuning();
        public AdvancedTuning advanced = new AdvancedTuning();
        public PatternsTuning patterns = new PatternsTuning();
        public List<GameplayStage> stages = new List<GameplayStage> { new GameplayStage { displayName = "Starting branches" } };

        void OnEnable()
        {
            platforms.breakableFairness.EnsureDefaults();
            enemies.biomeProgression.EnsureDefaults();
        }

        public GameplayStage AtScore(int score)
        {
            GameplayStage best = null;
            foreach (var stage in stages)
                if (stage != null && stage.minimumScore <= score && (best == null || stage.minimumScore >= best.minimumScore)) best = stage;
            return best;
        }

        public int XpAtScore(int score)
        {
            int best = -1, result = 0;
            foreach (var tier in rewards.xp)
                if (tier != null && tier.minimumScore <= score && tier.minimumScore >= best)
                { best = tier.minimumScore; result = Mathf.Max(0, tier.xp); }
            return result;
        }

        public int FallbackPlatform(GameplayStage stage)
        {
            var allowed = platforms.enabledTypes & (stage?.platforms ?? PlatformTypes.None);
            if (allowed == PlatformTypes.None) allowed = platforms.enabledTypes;
            return (allowed & PlatformTypes.Static) != 0 ? 0 : (allowed & PlatformTypes.Moving) != 0 ? 1 : 2;
        }

        internal void Apply(GameManager m, CameraController c)
        {
            platforms.breakableFairness.EnsureDefaults();
            enemies.biomeProgression.EnsureDefaults();
            var p = m.player;
            var g = m.platformGenerator;
            p.moveSpeed = player.moveSpeed;
            p.acceleration = player.acceleration;
            p.deceleration = player.deceleration;
            p.bounceSpeed = player.bounceSpeed;
            p.boostedBounceSpeed = player.boostedBounceSpeed;
            p.gravityScale = player.gravityScale;
            p.horizontalLimit = player.horizontalLimit;
            p.screenWrapping = player.screenWrapping;
            p.windStrength = player.windStrength;
            p.tiltSensitivity = player.tiltSensitivity;
            p.tiltDeadZone = player.tiltDeadZone;
            p.invertTilt = player.invertTilt;
            p.tiltSmoothing = player.tiltSmoothing;
            g.branchLength = platforms.branchLength;
            g.branchThickness = platforms.branchThickness;
            g.attachmentOverlap = platforms.attachmentOverlap;
            g.rightBranchChance = platforms.rightBranchChance;
            g.minimumVerticalSpacing = platforms.minimumVerticalSpacing;
            g.maximumVerticalSpacing = platforms.maximumVerticalSpacing;
            g.horizontalSpawnRange = platforms.horizontalSpawnRange;
            g.minimumHorizontalOffset = platforms.minimumHorizontalOffset;
            g.maximumHorizontalStep = platforms.maximumHorizontalStep;
            g.horizontalDirectionPersistence = platforms.horizontalDirectionPersistence;
            g.horizontalMovementChance = platforms.horizontalMovementChance;
            g.platformMovementSpeed = platforms.platformMovementSpeed;
            g.HorizontalTravelRange = platforms.horizontalTravelRange;
            g.VerticalTravelRange = platforms.verticalTravelRange;
            g.platformBreakDelay = platforms.platformBreakDelay;
            g.minimumSafePlatformsBetweenLethalEnemies = enemies.minimumSafePlatformsBetweenLethalEnemies;
            g.horizontalKnockback = enemies.horizontalKnockback;
            g.verticalKnockback = enemies.verticalKnockback;
            g.enemyKnockbackCooldown = enemies.enemyKnockbackCooldown;
            g.enemySteeringSuppression = enemies.enemySteeringSuppression;
            g.enemyHorizontalMovementChance = enemies.enemyHorizontalMovementChance;
            g.enemyMovementSpeed = enemies.enemyMovementSpeed;
            g.enemyHorizontalTravelRange = enemies.enemyHorizontalTravelRange;
            g.enemyVerticalTravelRange = enemies.enemyVerticalTravelRange;
            g.enemyStompBounceStrength = enemies.enemyStompBounceStrength;
            g.enemyFireInterval = enemies.enemyFireInterval;
            g.enemyShootingRange = enemies.enemyShootingRange;
            g.enemyProjectileSpeed = enemies.enemyProjectileSpeed;
            g.enemyProjectileLifetime = enemies.enemyProjectileLifetime;
            g.enemyProjectileSize = enemies.enemyProjectileSize;
            g.shootingEnemyStompBounce = enemies.shootingEnemyStompBounce;
            p.springSpeedMultiplier = powerups.springSpeedMultiplier;
            p.rocketSpeed = powerups.rocketSpeed;
            p.rocketDuration = powerups.rocketDuration;
            p.rocketSteeringMultiplier = powerups.rocketSteeringMultiplier;
            p.rocketExitProtection = powerups.rocketExitProtection;
            g.freezeRadius = powerups.freezeRadius;
            g.freezeDuration = powerups.freezeDuration;
            m.scoreScale = rewards.scoreScale;
            g.staticEnemyKillScore = rewards.staticEnemyKillScore;
            g.movingEnemyKillScore = rewards.movingEnemyKillScore;
            g.shootingEnemyKillScore = rewards.shootingEnemyKillScore;
            g.seed = advanced.seed;
            g.platformsAhead = advanced.platformsAhead;
            g.generationDistanceAhead = advanced.generationDistanceAhead;
            g.platformCleanupDistance = advanced.platformCleanupDistance;
            g.jumpHeightSafety = advanced.jumpHeightSafety;
            g.minimumJumpHeightFraction = advanced.minimumJumpHeightFraction;
            g.horizontalReachSafety = advanced.horizontalReachSafety;
            g.minimumPlatformClearance = advanced.minimumPlatformClearance;
            m.deathFallDistance = advanced.deathFallDistance;
            c.lookAhead = advanced.lookAhead;
            c.smoothTime = advanced.smoothTime;
            c.downwardSmoothTime = advanced.downwardSmoothTime;
            c.verticalDeadZone = advanced.verticalDeadZone;
            c.minimumHalfHeight = advanced.minimumHalfHeight;
            c.minimumHalfWidth = advanced.minimumHalfWidth;
            m.collectibleRewards = rewards.collectibles;
            // Existing diagnostics and host overrides consume this run-local enemy table.
            g.enemyDifficultyStages = new List<EnemyDifficultyStage>();
            foreach (var stage in stages)
            {
                if (stage == null) continue;
                var w = stage.Enemies(this);
                g.enemyDifficultyStages.Add(new EnemyDifficultyStage(stage.minimumScore, stage.enemyChance, w.x, w.y, w.z));
            }
        }

        public void CaptureComponents(GameManager m, bool migrateLegacyStages)
        {
            var p = m.player;
            var g = m.platformGenerator;
            var c = m.viewCamera.GetComponent<CameraController>();
            player.moveSpeed = p.moveSpeed;
            player.acceleration = p.acceleration;
            player.deceleration = p.deceleration;
            player.bounceSpeed = p.bounceSpeed;
            player.boostedBounceSpeed = p.boostedBounceSpeed;
            player.gravityScale = p.gravityScale;
            player.horizontalLimit = p.horizontalLimit;
            player.screenWrapping = p.screenWrapping;
            player.windStrength = p.windStrength;
            player.tiltSensitivity = p.tiltSensitivity;
            player.tiltDeadZone = p.tiltDeadZone;
            player.invertTilt = p.invertTilt;
            player.tiltSmoothing = p.tiltSmoothing;
            platforms.branchLength = g.branchLength;
            platforms.branchThickness = g.branchThickness;
            platforms.attachmentOverlap = g.attachmentOverlap;
            platforms.rightBranchChance = g.rightBranchChance;
            platforms.minimumVerticalSpacing = g.minimumVerticalSpacing;
            platforms.maximumVerticalSpacing = g.maximumVerticalSpacing;
            platforms.horizontalSpawnRange = g.horizontalSpawnRange;
            platforms.minimumHorizontalOffset = g.minimumHorizontalOffset;
            platforms.maximumHorizontalStep = g.maximumHorizontalStep;
            platforms.horizontalDirectionPersistence = g.horizontalDirectionPersistence;
            platforms.horizontalMovementChance = g.horizontalMovementChance;
            platforms.platformMovementSpeed = g.platformMovementSpeed;
            platforms.horizontalTravelRange = g.HorizontalTravelRange;
            platforms.verticalTravelRange = g.VerticalTravelRange;
            platforms.platformBreakDelay = g.platformBreakDelay;
            enemies.minimumSafePlatformsBetweenLethalEnemies = g.minimumSafePlatformsBetweenLethalEnemies;
            enemies.horizontalKnockback = g.horizontalKnockback;
            enemies.verticalKnockback = g.verticalKnockback;
            enemies.enemyKnockbackCooldown = g.enemyKnockbackCooldown;
            enemies.enemySteeringSuppression = g.enemySteeringSuppression;
            enemies.enemyHorizontalMovementChance = g.enemyHorizontalMovementChance;
            enemies.enemyMovementSpeed = g.enemyMovementSpeed;
            enemies.enemyHorizontalTravelRange = g.enemyHorizontalTravelRange;
            enemies.enemyVerticalTravelRange = g.enemyVerticalTravelRange;
            enemies.enemyStompBounceStrength = g.enemyStompBounceStrength;
            enemies.enemyFireInterval = g.enemyFireInterval;
            enemies.enemyShootingRange = g.enemyShootingRange;
            enemies.enemyProjectileSpeed = g.enemyProjectileSpeed;
            enemies.enemyProjectileLifetime = g.enemyProjectileLifetime;
            enemies.enemyProjectileSize = g.enemyProjectileSize;
            enemies.shootingEnemyStompBounce = g.shootingEnemyStompBounce;
            powerups.springSpeedMultiplier = p.springSpeedMultiplier;
            powerups.rocketSpeed = p.rocketSpeed;
            powerups.rocketDuration = p.rocketDuration;
            powerups.rocketSteeringMultiplier = p.rocketSteeringMultiplier;
            powerups.rocketExitProtection = p.rocketExitProtection;
            powerups.freezeRadius = g.freezeRadius;
            powerups.freezeDuration = g.freezeDuration;
            rewards.scoreScale = m.scoreScale;
            rewards.staticEnemyKillScore = g.staticEnemyKillScore;
            rewards.movingEnemyKillScore = g.movingEnemyKillScore;
            rewards.shootingEnemyKillScore = g.shootingEnemyKillScore;
            advanced.seed = g.seed;
            advanced.platformsAhead = g.platformsAhead;
            advanced.generationDistanceAhead = g.generationDistanceAhead;
            advanced.platformCleanupDistance = g.platformCleanupDistance;
            advanced.jumpHeightSafety = g.jumpHeightSafety;
            advanced.minimumJumpHeightFraction = g.minimumJumpHeightFraction;
            advanced.horizontalReachSafety = g.horizontalReachSafety;
            advanced.minimumPlatformClearance = g.minimumPlatformClearance;
            advanced.deathFallDistance = m.deathFallDistance;
            advanced.lookAhead = c.lookAhead;
            advanced.smoothTime = c.smoothTime;
            advanced.downwardSmoothTime = c.downwardSmoothTime;
            advanced.verticalDeadZone = c.verticalDeadZone;
            advanced.minimumHalfHeight = c.minimumHalfHeight;
            advanced.minimumHalfWidth = c.minimumHalfWidth;
            rewards.collectibles = JsonUtility.FromJson<PlatformerCollectibleRewards>(JsonUtility.ToJson(m.collectibleRewards));
            if (!migrateLegacyStages) return;
            var thresholds = new SortedSet<int> { 0, 500, 1000, 3000, g.staticPlatformMinimumScore,
                g.movingPlatformMinimumScore, g.breakablePlatformMinimumScore };
            foreach (var enemy in g.enemyDifficultyStages)
                if (enemy != null) thresholds.Add(enemy.minimumScore);
            stages.Clear();
            foreach (int score in thresholds)
            {
                var old = g.SelectEnemyStage(score);
                var pickups = new Vector3(score >= 500 ? g.springChance : 0, score >= 1000 ? g.freezeChance : 0,
                    score >= 3000 ? g.rocketChance : 0);
                var weights = old == null ? Vector3.zero : new Vector3(old.staticWeight, old.movingWeight, old.shootingWeight);
                stages.Add(new GameplayStage {
                    displayName = "Score " + score, minimumScore = score,
                    platforms = (score >= g.staticPlatformMinimumScore ? PlatformTypes.Static : 0) |
                        (score >= g.movingPlatformMinimumScore ? PlatformTypes.Moving : 0) |
                        (score >= g.breakablePlatformMinimumScore ? PlatformTypes.Breakable : 0),
                    platformWeights = new Vector3(g.staticPlatformWeight, g.movingPlatformWeight, g.breakablePlatformWeight),
                    enemies = (EnemyTypes)PositiveMask(weights), enemyWeights = weights, enemyChance = old?.enemyChance ?? 0,
                    pickups = (PickupTypes)PositiveMask(pickups), pickupWeights = pickups,
                    pickupChance = Mathf.Min(g.powerupSpawnChance, GameplayStage.Total(pickups))
                });
            }
        }

        static int PositiveMask(Vector3 v) => (v.x > 0 ? 1 : 0) | (v.y > 0 ? 2 : 0) | (v.z > 0 ? 4 : 0);
    }
}
