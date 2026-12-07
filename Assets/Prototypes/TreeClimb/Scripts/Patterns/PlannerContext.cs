using System;
using UnityEngine;

namespace TreeClimb
{
    public sealed class PlannerContext
    {
        public GameplayProfile profile;
        public TrunkProfile trunk;
        public bool hasEnvironment;

        // Player metrics
        public float moveSpeed = 7.2f;
        public float acceleration = 57.6f;
        public float deceleration = 69.12f;
        public float bounceSpeed = 18.6f;
        public float gravity = 42.3792f;
        public float horizontalLimit = 4.7f;
        public bool screenWrapping = true;
        public float windStrength;
        public float playerWidth = 0.65f;
        public float playerHeight = 0.65f;

        // Platform metrics
        public Vector2 branchLength = new Vector2(2.4f, 2.85f);
        public float branchThickness = 0.83f;
        public Vector2 attachmentOverlap = new Vector2(0.16f, 0.85f);
        public float rightBranchChance = 0.5f;
        public Vector2 branchRoot = new Vector2(0.49f, -0.10f);
        public Vector2 movingRoot = new Vector2(-0.49f, -0.035f);
        public float prefabBranchWidth = 2.1f;
        public float branchHeight = 0.25f;
        public Vector2 colliderOffset = Vector2.zero;

        public float minimumVerticalSpacing = 3.0f;
        public float maximumVerticalSpacing = 3.55f;
        public float horizontalSpawnRange = 3.65f;
        public float minimumHorizontalOffset = 2.0f;
        public float maximumHorizontalStep = 3.1f;
        public float horizontalDirectionPersistence = 0.55f;
        public float horizontalMovementChance = 0.5f;
        public float platformMovementSpeed = 2f;
        public float horizontalTravelRange = 9.32f;
        public float verticalTravelRange = 6.2f;
        public bool preventPlatformOverlap = true;
        public float minimumMovementClearance = 0.1f;
        public MovingReachability defaultMovementMode = MovingReachability.TimingBased;
        public float jumpHeightSafety = 0.9f;
        public float minimumJumpHeightFraction = 0.74f;
        public float horizontalReachSafety = 0.85f;
        public float minimumPlatformClearance = 0.2f;
        public float firstEncounterHeight = 1.5f;

        // Enemy & Pickup metrics
        public bool enemiesEnabled = true;
        public EnemyTypes enabledEnemyTypes = EnemyTypes.All;
        public int clearBranchesBetweenEnemies = 1;
        public int minSafePlatformsBetweenLethalEnemies = 1;
        public bool hasStaticEnemyPrefab = true;
        public bool hasMovingEnemyPrefab = true;
        public bool hasShootingEnemyPrefab = true;
        public float staticEnemyHalfWidth = 0.225f;
        public float staticEnemyHalfHeight = 0.175f;
        public float movingEnemyHalfWidth = 0.225f;
        public float movingEnemyHalfHeight = 0.175f;
        public float shootingEnemyHalfWidth = 0.225f;
        public float shootingEnemyHalfHeight = 0.175f;
        public float enemyHorizontalTravelRange = 0.6f;
        public float enemyVerticalTravelRange = 0.6f;
        public float enemyHorizontalMovementChance = 0.5f;

        public bool powerupsEnabled = true;
        public PickupTypes enabledPickupTypes = PickupTypes.All;
        public int clearBranchesBetweenPickups = 1;
        public bool hasSpringSprite = true;
        public bool hasFreezeSprite = true;
        public bool hasRocketSprite = true;

        public float platformCleanupDistance = 18f;
        public float deathFallDistance = 10f;

        // Biome & Breakable Fairness contracts
        public ClimbBiomeSnapshot biome;
        public bool allowDiagnosticShooterOverride;
        public BreakableFairnessSettings breakableFairness = new BreakableFairnessSettings();

        public int layoutSeed;

        public bool IsShooterEligibleAt(float worldY, out float rampScale)
        {
            if (allowDiagnosticShooterOverride)
            {
                rampScale = 1f;
                return true;
            }
            return biome.IsShooterNaturallyEligible(worldY, out rampScale);
        }

        public bool IsShootingCorridorEligibleAt(float worldY)
        {
            if (allowDiagnosticShooterOverride || !biome.requireSkyForShooters || !biome.enforceShootingCorridorSkyOnly)
                return true;
            return biome.IsShooterNaturallyEligible(worldY, out _);
        }

        public float JumpHeight => bounceSpeed * bounceSpeed / (2f * Mathf.Max(0.1f, gravity));

        public float MinimumBranchWidth =>
            Mathf.Min(horizontalLimit * 2f, Mathf.Max(0.5f, Mathf.Min(branchLength.x, branchLength.y)));

        public float MaximumBranchWidth =>
            Mathf.Clamp(Mathf.Max(branchLength.x, branchLength.y), MinimumBranchWidth, horizontalLimit * 2f);

        public float MinimumGenerationGap => branchHeight + minimumPlatformClearance;

        public float MaximumGenerationGap => Mathf.Max(0.05f, Mathf.Min(maximumVerticalSpacing, JumpHeight * jumpHeightSafety));

        public float BaseGapLimit => Mathf.Max(MinimumGenerationGap, Mathf.Min(MaximumGenerationGap,
            GapForHorizontalOffset(Mathf.Min(minimumHorizontalOffset, maximumHorizontalStep))));

        public float MinimumBaseGap => Mathf.Clamp(
            Mathf.Max(minimumVerticalSpacing, JumpHeight * minimumJumpHeightFraction),
            Mathf.Min(MinimumGenerationGap, BaseGapLimit),
            BaseGapLimit);

        public float LandingReachAllowance(float width) =>
            Mathf.Max(0f, width * 0.5f - playerWidth * 0.5f - 0.05f);

        public float BaseLandingReachAllowance
        {
            get
            {
                float width = hasEnvironment ? Mathf.Min(prefabBranchWidth, MinimumBranchWidth) : prefabBranchWidth;
                return LandingReachAllowance(width);
            }
        }

        public float HorizontalTravelLimit
        {
            get
            {
                float halfWidth = prefabBranchWidth * 0.5f;
                float range = Mathf.Max(0f, Mathf.Min(horizontalSpawnRange, horizontalLimit - halfWidth));
                float reach = HorizontalReach(MinimumBaseGap);
                return Mathf.Min(range * 2f, Mathf.Max(0f, reach + BaseLandingReachAllowance -
                    Mathf.Min(minimumHorizontalOffset, maximumHorizontalStep, reach)));
            }
        }

        public float VerticalTravelLimit => Mathf.Max(0f,
            Mathf.Min(MaximumGenerationGap - MinimumBaseGap, MinimumBaseGap - MinimumGenerationGap));

        public float WidthAt(float y)
        {
            if (!hasEnvironment) return prefabBranchWidth;
            uint hash = unchecked((uint)(Mathf.RoundToInt(y * 64f) ^ layoutSeed));
            hash ^= hash >> 16;
            hash = unchecked(hash * 0x7feb352du);
            hash ^= hash >> 15;
            return Mathf.Lerp(MinimumBranchWidth, MaximumBranchWidth, (hash & 0xffffu) / 65535f);
        }

        public float GapForHorizontalOffset(float offset)
        {
            float speed = Mathf.Max(0f, moveSpeed - Mathf.Abs(windStrength));
            if (speed <= 0f) return JumpHeight * jumpHeightSafety;
            float airtime = 2f * moveSpeed / Mathf.Max(0.1f, acceleration) +
                offset / Mathf.Max(0.01f, speed * horizontalReachSafety);
            airtime = Mathf.Max(bounceSpeed / Mathf.Max(0.1f, gravity), airtime);
            return Mathf.Max(0.05f, bounceSpeed * airtime - 0.5f * gravity * airtime * airtime);
        }

        public float HorizontalReach(float verticalGap)
        {
            float g = Mathf.Max(0.1f, gravity);
            float landingTime = (bounceSpeed + Mathf.Sqrt(Mathf.Max(0f,
                bounceSpeed * bounceSpeed - 2f * g * verticalGap))) / g;
            float controllableSpeed = Mathf.Max(0f, moveSpeed - Mathf.Abs(windStrength));
            float travel = controllableSpeed * Mathf.Max(0f,
                landingTime - 2f * moveSpeed / Mathf.Max(0.1f, acceleration)) * horizontalReachSafety;
            return Mathf.Max(0f, travel);
        }

        public float GetHorizontalDelta(float from, float to)
        {
            float delta = to - from;
            return screenWrapping ? Mathf.Repeat(delta + horizontalLimit, horizontalLimit * 2f) - horizontalLimit : delta;
        }

        public Vector2 GetStageGapRange(GameplayStage stage)
        {
            if (stage == null || !stage.overrideVerticalSpacing)
                return new Vector2(MinimumBaseGap, BaseGapLimit);

            float upperLimit = BaseGapLimit;
            float lowerLimit = Mathf.Min(MinimumGenerationGap, upperLimit);
            float maxGap = Mathf.Clamp(Mathf.Max(0.1f, stage.maximumVerticalSpacing), lowerLimit, upperLimit);
            float minGap = Mathf.Clamp(Mathf.Max(0.1f, stage.minimumVerticalSpacing), lowerLimit, maxGap);
            return new Vector2(minGap, maxGap);
        }

        public Vector2 SocketEdges(float y, float width)
        {
            if (!hasEnvironment || trunk == null) return new Vector2(-horizontalLimit, horizontalLimit);
            float top = y + branchHeight * 0.5f;
            var wood = trunk.Edges(top + branchRoot.y * width * branchThickness);
            var moving = trunk.Edges(top + movingRoot.y * width * branchThickness);
            return new Vector2(Mathf.Max(wood.x, moving.x), Mathf.Min(wood.y, moving.y));
        }

        public Vector2 GetValidHorizontalBounds(float y, float width, bool enforceTrunkAttachment)
        {
            float limit = Mathf.Max(0f, Mathf.Min(horizontalSpawnRange, horizontalLimit - width * 0.5f));
            if (!hasEnvironment || trunk == null || !enforceTrunkAttachment)
                return new Vector2(-limit, limit);

            var edges = SocketEdges(y, width);
            float arm = Mathf.Min(Mathf.Abs(branchRoot.x), Mathf.Abs(movingRoot.x)) * width;
            float overlap = Mathf.Clamp(Mathf.Min(attachmentOverlap.x, attachmentOverlap.y), 0.02f, Mathf.Max(0.04f, (edges.y - edges.x) * 0.4f));
            float lower = Mathf.Clamp(edges.x + overlap - arm, -limit, limit);
            float upper = Mathf.Clamp(edges.y - overlap + arm, lower, limit);
            return new Vector2(lower, upper);
        }

        public EnemyTypes EffectiveAllowedEnemies(GameplayStage stage)
        {
            if (profile != null)
            {
                if (!profile.enemies.spawn) return EnemyTypes.None;
                var mask = profile.enemies.enabledTypes;
                if (stage != null) mask &= stage.enemies;
                if (!hasStaticEnemyPrefab) mask &= ~EnemyTypes.Static;
                if (!hasMovingEnemyPrefab) mask &= ~EnemyTypes.Moving;
                if (!hasShootingEnemyPrefab) mask &= ~EnemyTypes.Shooting;
                if (stage != null)
                {
                    if (stage.enemyWeights.x <= 0f) mask &= ~EnemyTypes.Static;
                    if (stage.enemyWeights.y <= 0f) mask &= ~EnemyTypes.Moving;
                    if (stage.enemyWeights.z <= 0f) mask &= ~EnemyTypes.Shooting;
                }
                return mask;
            }
            return enemiesEnabled ? enabledEnemyTypes : EnemyTypes.None;
        }

        public PickupTypes EffectiveAllowedPickups(GameplayStage stage)
        {
            if (profile != null)
            {
                if (!profile.powerups.spawn) return PickupTypes.None;
                var mask = profile.powerups.enabledTypes;
                if (stage != null) mask &= stage.pickups;
                if (!hasSpringSprite) mask &= ~PickupTypes.Spring;
                if (!hasFreezeSprite) mask &= ~PickupTypes.Freeze;
                if (!hasRocketSprite) mask &= ~PickupTypes.Rocket;
                if (stage != null)
                {
                    if (stage.pickupWeights.x <= 0f) mask &= ~PickupTypes.Spring;
                    if (stage.pickupWeights.y <= 0f) mask &= ~PickupTypes.Freeze;
                    if (stage.pickupWeights.z <= 0f) mask &= ~PickupTypes.Rocket;
                }
                return mask;
            }
            return powerupsEnabled ? enabledPickupTypes : PickupTypes.None;
        }

        public PlatformTypes EffectiveAllowedPlatforms(GameplayStage stage)
        {
            if (profile != null)
            {
                var mask = profile.platforms.enabledTypes;
                if (stage != null) mask &= stage.platforms;
                if (stage != null)
                {
                    if (stage.platformWeights.x <= 0f) mask &= ~PlatformTypes.Static;
                    if (stage.platformWeights.y <= 0f) mask &= ~PlatformTypes.Moving;
                    if (stage.platformWeights.z <= 0f) mask &= ~PlatformTypes.Breakable;
                }
                return mask;
            }
            return PlatformTypes.All;
        }

        public static PlannerContext FromGenerator(PlatformGenerator g, GameplayProfile activeProfile, int seed)
        {
            var ctx = new PlannerContext();
            ctx.SyncFromGenerator(g, activeProfile, seed);
            return ctx;
        }

        public void SyncFromGenerator(PlatformGenerator g, GameplayProfile activeProfile, int seed)
        {
            profile = activeProfile;
            layoutSeed = seed;
            hasEnvironment = g.environment != null;
            trunk = g.environment != null ? g.environment.trunk : null;

            if (g.player != null)
            {
                moveSpeed = g.player.moveSpeed;
                acceleration = g.player.acceleration;
                deceleration = g.player.deceleration;
                bounceSpeed = g.player.bounceSpeed;
                gravity = g.player.Gravity;
                horizontalLimit = g.player.horizontalLimit;
                screenWrapping = g.player.screenWrapping;
                windStrength = g.player.windStrength;
                var ps = g.player.GetComponent<BoxCollider2D>();
                if (ps != null)
                {
                    playerWidth = ps.size.x * Mathf.Abs(g.player.transform.lossyScale.x);
                    playerHeight = ps.size.y * Mathf.Abs(g.player.transform.lossyScale.y);
                }
            }

            if (g.platformPrefab != null)
            {
                var shape = g.platformPrefab.GetComponent<BoxCollider2D>();
                if (shape != null)
                {
                    Vector3 sc = g.platformPrefab.transform.lossyScale;
                    prefabBranchWidth = shape.size.x * Mathf.Abs(sc.x);
                    branchHeight = shape.size.y * Mathf.Abs(sc.y);
                    colliderOffset = Vector2.Scale(shape.offset, new Vector2(sc.x, sc.y));
                }
            }

            branchLength = g.branchLength;
            branchThickness = g.branchThickness;
            attachmentOverlap = g.attachmentOverlap;
            rightBranchChance = g.rightBranchChance;
            branchRoot = g.branchRoot;
            movingRoot = g.movingRoot;

            minimumVerticalSpacing = g.minimumVerticalSpacing;
            maximumVerticalSpacing = g.maximumVerticalSpacing;
            horizontalSpawnRange = g.horizontalSpawnRange;
            minimumHorizontalOffset = g.minimumHorizontalOffset;
            maximumHorizontalStep = g.maximumHorizontalStep;
            horizontalDirectionPersistence = g.horizontalDirectionPersistence;
            horizontalMovementChance = g.horizontalMovementChance;
            platformMovementSpeed = g.platformMovementSpeed;
            horizontalTravelRange = g.HorizontalTravelRange;
            verticalTravelRange = g.VerticalTravelRange;
            jumpHeightSafety = g.jumpHeightSafety;
            minimumJumpHeightFraction = g.minimumJumpHeightFraction;
            horizontalReachSafety = g.horizontalReachSafety;
            minimumPlatformClearance = g.minimumPlatformClearance;
            platformCleanupDistance = g.platformCleanupDistance;
            deathFallDistance = g.gameManager != null ? g.gameManager.deathFallDistance : 10f;
            biome = g.CurrentBiomeSnapshot;
            allowDiagnosticShooterOverride = g.AllowDiagnosticShooterOverride;

            if (activeProfile != null)
            {
                activeProfile.platforms.breakableFairness.EnsureDefaults();
                activeProfile.enemies.biomeProgression.EnsureDefaults();
                breakableFairness = activeProfile.platforms.breakableFairness;
                preventPlatformOverlap = activeProfile.platforms.preventPlatformOverlap;
                minimumMovementClearance = activeProfile.platforms.minimumMovementClearance;
                defaultMovementMode = activeProfile.platforms.movementMode;
                firstEncounterHeight = activeProfile.advanced.firstEncounterHeight;
                enemiesEnabled = activeProfile.enemies.spawn;
                enabledEnemyTypes = activeProfile.enemies.enabledTypes;
                clearBranchesBetweenEnemies = activeProfile.enemies.clearBranchesBetweenEnemies;
                minSafePlatformsBetweenLethalEnemies = activeProfile.enemies.minimumSafePlatformsBetweenLethalEnemies;
                powerupsEnabled = activeProfile.powerups.spawn;
                enabledPickupTypes = activeProfile.powerups.enabledTypes;
                clearBranchesBetweenPickups = activeProfile.powerups.clearBranchesBetweenPickups;
            }
            else
            {
                breakableFairness.EnsureDefaults();
                preventPlatformOverlap = true;
                minimumMovementClearance = 0.1f;
                defaultMovementMode = MovingReachability.Strict;
                firstEncounterHeight = 4f;
                enemiesEnabled = true;
                enabledEnemyTypes = EnemyTypes.All;
                clearBranchesBetweenEnemies = 1;
                minSafePlatformsBetweenLethalEnemies = g.minimumSafePlatformsBetweenLethalEnemies;
                powerupsEnabled = true;
                enabledPickupTypes = PickupTypes.All;
                clearBranchesBetweenPickups = 1;
            }

            hasStaticEnemyPrefab = g.staticEnemyPrefab != null;
            hasMovingEnemyPrefab = g.movingEnemyPrefab != null;
            hasShootingEnemyPrefab = g.shootingEnemyPrefab != null && g.enemyProjectilePrefab != null;
            ReadEnemyHalfExtents(g.staticEnemyPrefab, ref staticEnemyHalfWidth, ref staticEnemyHalfHeight);
            ReadEnemyHalfExtents(g.movingEnemyPrefab, ref movingEnemyHalfWidth, ref movingEnemyHalfHeight);
            ReadEnemyHalfExtents(g.shootingEnemyPrefab, ref shootingEnemyHalfWidth, ref shootingEnemyHalfHeight);
            enemyHorizontalTravelRange = g.enemyHorizontalTravelRange;
            enemyVerticalTravelRange = g.enemyVerticalTravelRange;
            enemyHorizontalMovementChance = g.enemyHorizontalMovementChance;

            hasSpringSprite = g.HasPowerupSprite(ClimbPowerup.Spring);
            hasFreezeSprite = g.HasPowerupSprite(ClimbPowerup.Freeze);
            hasRocketSprite = g.HasPowerupSprite(ClimbPowerup.Rocket);
        }

        static void ReadEnemyHalfExtents(PlatformEnemy prefab, ref float halfW, ref float halfH)
        {
            if (prefab == null) return;
            var col = prefab.GetComponent<BoxCollider2D>();
            if (col == null) return;
            halfW = col.size.x * Mathf.Abs(prefab.transform.lossyScale.x) * 0.5f;
            halfH = col.size.y * Mathf.Abs(prefab.transform.lossyScale.y) * 0.5f;
        }

        public static PlannerContext FromProfile(GameplayProfile p, TrunkProfile trunkOverride = null, int seed = 12345)
        {
            var ctx = new PlannerContext();
            ctx.profile = p;
            ctx.layoutSeed = seed;
            ctx.trunk = trunkOverride ?? new TrunkProfile();
            ctx.hasEnvironment = ctx.trunk != null;
            if (p == null) return ctx;

            ctx.moveSpeed = p.player.moveSpeed;
            ctx.acceleration = p.player.acceleration;
            ctx.deceleration = p.player.deceleration;
            ctx.bounceSpeed = p.player.bounceSpeed;
            ctx.gravity = Mathf.Max(0.1f, Mathf.Abs(Physics2D.gravity.y) * p.player.gravityScale);
            ctx.horizontalLimit = p.player.horizontalLimit;
            ctx.screenWrapping = p.player.screenWrapping;
            ctx.windStrength = p.player.windStrength;

            ctx.branchLength = p.platforms.branchLength;
            ctx.branchThickness = p.platforms.branchThickness;
            ctx.attachmentOverlap = p.platforms.attachmentOverlap;
            ctx.rightBranchChance = p.platforms.rightBranchChance;
            ctx.minimumVerticalSpacing = p.platforms.minimumVerticalSpacing;
            ctx.maximumVerticalSpacing = p.platforms.maximumVerticalSpacing;
            ctx.horizontalSpawnRange = p.platforms.horizontalSpawnRange;
            ctx.minimumHorizontalOffset = p.platforms.minimumHorizontalOffset;
            ctx.maximumHorizontalStep = p.platforms.maximumHorizontalStep;
            ctx.horizontalDirectionPersistence = p.platforms.horizontalDirectionPersistence;
            ctx.horizontalMovementChance = p.platforms.horizontalMovementChance;
            ctx.platformMovementSpeed = p.platforms.platformMovementSpeed;
            ctx.horizontalTravelRange = p.platforms.horizontalTravelRange;
            ctx.verticalTravelRange = p.platforms.verticalTravelRange;
            ctx.preventPlatformOverlap = p.platforms.preventPlatformOverlap;
            ctx.minimumMovementClearance = p.platforms.minimumMovementClearance;
            ctx.defaultMovementMode = p.platforms.movementMode;

            ctx.jumpHeightSafety = p.advanced.jumpHeightSafety;
            ctx.minimumJumpHeightFraction = p.advanced.minimumJumpHeightFraction;
            ctx.horizontalReachSafety = p.advanced.horizontalReachSafety;
            ctx.minimumPlatformClearance = p.advanced.minimumPlatformClearance;
            ctx.firstEncounterHeight = p.advanced.firstEncounterHeight;
            ctx.platformCleanupDistance = p.advanced.platformCleanupDistance;
            ctx.deathFallDistance = p.advanced.deathFallDistance;
            p.platforms.breakableFairness.EnsureDefaults();
            p.enemies.biomeProgression.EnsureDefaults();
            ctx.breakableFairness = p.platforms.breakableFairness;
            ctx.biome = ClimbBiomeSnapshot.FromEnvironment(null, p.enemies.biomeProgression);
            ctx.allowDiagnosticShooterOverride = false;

            ctx.enemiesEnabled = p.enemies.spawn;
            ctx.enabledEnemyTypes = p.enemies.enabledTypes;
            ctx.clearBranchesBetweenEnemies = p.enemies.clearBranchesBetweenEnemies;
            ctx.minSafePlatformsBetweenLethalEnemies = p.enemies.minimumSafePlatformsBetweenLethalEnemies;
            ctx.enemyHorizontalTravelRange = p.enemies.enemyHorizontalTravelRange;
            ctx.enemyVerticalTravelRange = p.enemies.enemyVerticalTravelRange;
            ctx.enemyHorizontalMovementChance = p.enemies.enemyHorizontalMovementChance;

            ctx.powerupsEnabled = p.powerups.spawn;
            ctx.enabledPickupTypes = p.powerups.enabledTypes;
            ctx.clearBranchesBetweenPickups = p.powerups.clearBranchesBetweenPickups;
            return ctx;
        }
    }
}
