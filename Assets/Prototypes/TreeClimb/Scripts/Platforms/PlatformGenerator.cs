using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    /// <summary>
    /// Streams procedural vertical branches, moving/breakable variants, enemies, pickups,
    /// and EncounterDirector/PatternPlanner sequences ahead of the player and camera.
    /// Owns EnemyProjectilePool, active Freeze state, LiveBranchEntry overlap caches,
    /// and deterministic PRNG streams isolated from preview tools.
    /// </summary>
    public class PlatformGenerator : MonoBehaviour
    {
        public PlayerController player;
        public Camera viewCamera;
        public GameObject platformPrefab;
        public GameManager gameManager;
        GameplayProfile Profile => gameManager != null ? gameManager.RunProfile : null;
        public ClimbEnvironment environment;
        [Tooltip("World-space landing width for generated branches.")]
        public Vector2 branchLength = new Vector2(2.7f, 3.2f);
        [Range(0.35f, 1.5f)] public float branchThickness = 0.83f;
        [Tooltip("Preferred wood insertion depth in world units. Tight routes can use deeper sockets.")]
        public Vector2 attachmentOverlap = new Vector2(0.16f, 0.85f);
        [Range(0f, 1f)] public float rightBranchChance = 0.5f;
        [Tooltip("Wood end relative to the contact pivot, as a fraction of visible sprite width.")]
        public Vector2 branchRoot = new Vector2(0.49f, -0.10f);
        public Vector2 movingRoot = new Vector2(-0.49f, -0.035f);
        int layoutSeed;

        float MinimumBranchWidth => Mathf.Min(player.horizontalLimit * 2f, Mathf.Max(0.5f, Mathf.Min(branchLength.x, branchLength.y)));
        float WidthAt(float y)
        {
            if (environment == null) return platformPrefab.GetComponent<BoxCollider2D>().size.x * Mathf.Abs(platformPrefab.transform.lossyScale.x);
            uint hash = unchecked((uint)(Mathf.RoundToInt(y * 64f) ^ layoutSeed));
            hash ^= hash >> 16;
            hash = unchecked(hash * 0x7feb352du);
            hash ^= hash >> 15;
            float max = Mathf.Clamp(Mathf.Max(branchLength.x, branchLength.y), MinimumBranchWidth, player.horizontalLimit * 2f);
            return Mathf.Lerp(MinimumBranchWidth, max, (hash & 0xffffu) / 65535f);
        }

        [Tooltip("Requested world-space spacing, clamped to the normal jump and movement envelopes.")]
        [Min(0.1f)] public float minimumVerticalSpacing = 1.8f;
        [Min(0.1f)] public float maximumVerticalSpacing = 2.15f;
        [Min(0f)] public float horizontalSpawnRange = 3.8f;
        [Min(0f), Tooltip("Preferred minimum center offset; relaxed only when no safe landing interval exists.")]
        public float minimumHorizontalOffset = 1.45f;
        [InspectorName("Maximum Horizontal Offset"), Min(0f)] public float maximumHorizontalStep = 2.2f;
        [Range(0f, 1f), Tooltip("Chance to continue across the tree rather than zigzag straight back.")]
        public float horizontalDirectionPersistence = 0.75f;
        [Min(4)] public int platformsAhead = 4;
        [Min(0f), Tooltip("World units generated ahead; the visible camera top is always covered too.")]
        public float generationDistanceAhead = 6f;
        [Tooltip("Distance below the highest player Y. Keep this larger than Death Fall Distance to allow recovery.")]
        [Min(1f)] public float platformCleanupDistance = 13f;
        [Range(0f, 1f), Tooltip("Maximum combined pickup chance per eligible branch. Individual chances scale together above this cap.")]
        public float powerupSpawnChance = 0.18f;
        [Range(0f, 1f)] public float springChance = 0.12f;
        [Range(0f, 1f)] public float freezeChance = 0.05f;
        [Range(0f, 1f)] public float rocketChance = 0.01f;
        [Min(0.1f)] public float freezeRadius = 5f;
        [Min(0.1f)] public float freezeDuration = 5f;
        public float FreezeRemaining { get; private set; }
        internal int FrozenEnemyCount => frozenEnemies.Count;
        readonly HashSet<PlatformEnemy> frozenEnemies = new HashSet<PlatformEnemy>();
        readonly List<PlatformEnemy> freezeTargets = new List<PlatformEnemy>();
        readonly List<EnemyProjectile> freezeShots = new List<EnemyProjectile>();
        [Header("Powerup Sprites (Art/Powerups/)")]
        [Tooltip("Sprite used for spawned Spring powerups. Preserve sprite bounds.size & pivot when replacing.")]
        [SerializeField] Sprite springPowerupSprite;
        [Tooltip("Sprite used for spawned Freeze powerups. Preserve sprite bounds.size & pivot when replacing.")]
        [SerializeField] Sprite freezePowerupSprite;
        [Tooltip("Sprite used for spawned Rocket powerups and active flight visual. Preserve sprite bounds.size & pivot when replacing.")]
        [SerializeField] Sprite rocketPowerupSprite;
        [Tooltip("Primary enemy generation configuration. Positive weights make a type eligible in that stage; zero excludes it.")]
        public List<EnemyDifficultyStage> enemyDifficultyStages = EnemyDifficultyStage.Defaults();
        [Min(0), Tooltip("Minimum generated platforms without a moving/shooting enemy between lethal encounters. Static enemies count as non-lethal. Rejects enemies, never adds platforms.")]
        public int minimumSafePlatformsBetweenLethalEnemies = 1;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public bool overrideEnemyDifficultyScore;
        [Min(0)] public int enemyDebugDifficultyScore;
        public bool showEnemyDifficultyDebug;
#endif
        int highestEnemyProgressionScore, lastLethalPlatformIndex = -1;
        int lastEnemyIndex = -2, lastPowerupIndex = -2;
        public int ProceduralPlatformsGenerated { get; private set; }
        public int EnemyPlatformsEvaluated { get; private set; }
        public int EnemyChancePasses { get; private set; }
        public int StaticEnemiesGenerated { get; private set; }
        public int MovingEnemiesGenerated { get; private set; }
        public int ShootingEnemiesGenerated { get; private set; }
        public int EnemyPlacementSkips { get; private set; }
        public int EnemySafetySkips { get; private set; }
        public int EnemyWeightSkips { get; private set; }
        public int BreakablesGenerated { get; private set; }
        public int BreakableFairnessCorrections { get; private set; }
        public int BreakableDowngradedToStatic { get; private set; }
        public int BreakableStableAlternativesAdded { get; private set; }
        public int NaturalShootersGenerated { get; private set; }
        public int ShootersBlockedByBiome { get; private set; }
        public int FirstNaturalShooterScore { get; private set; } = -1;
        public float FirstNaturalShooterAltitude { get; private set; } = -1f;
        public ClimbBiome FirstNaturalShooterBiome { get; private set; }
        public int EarlyShooterViolations { get; private set; }
        public int EarlyBreakableFairnessViolations { get; private set; }

        public bool AllowDiagnosticShooterOverride
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                return overrideEnemyDifficultyScore;
#else
                return false;
#endif
            }
        }

        public ClimbBiomeSnapshot CurrentBiomeSnapshot =>
            ClimbBiomeSnapshot.FromEnvironment(environment, Profile != null ? Profile.enemies.biomeProgression : null);

        public ClimbBiome GetBiomeAtY(float worldY) => CurrentBiomeSnapshot.GetBiome(worldY);
        public int EnemyProgressionScore
        {
            get
            {
                highestEnemyProgressionScore = Mathf.Max(highestEnemyProgressionScore, CurrentRunScore);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (overrideEnemyDifficultyScore)
                {
                    if (IsRunning && gameManager != null) gameManager.MarkPractice();
                    return Mathf.Max(0, enemyDebugDifficultyScore);
                }
#endif
                return highestEnemyProgressionScore;
            }
        }
        public EnemyDifficultyStage CurrentEnemyStage => SelectEnemyStage(EnemyProgressionScore);
        public EnemyDifficultyStage SelectEnemyStage(int score)
        {
            EnemyDifficultyStage chosen = null;
            if (enemyDifficultyStages == null) return null;
            foreach (var stage in enemyDifficultyStages)
                if (stage != null && Mathf.Max(0, stage.minimumScore) <= score &&
                    (chosen == null || Mathf.Max(0, stage.minimumScore) >= Mathf.Max(0, chosen.minimumScore))) chosen = stage;
            return chosen;
        }
        // The existing integration setting edits the primary stage data. It is not a second override.
        public void SetEnemySpawnChance(float chance)
        {
            if (Profile != null)
                foreach (var stage in Profile.stages)
                    if (stage != null && GameplayStage.Total(stage.Enemies(Profile)) > 0)
                        stage.enemyChance = Mathf.Clamp01(chance);
            if (enemyDifficultyStages == null) return;
            foreach (var stage in enemyDifficultyStages)
                if (stage != null && (stage.staticWeight > 0f || stage.movingWeight > 0f || stage.shootingWeight > 0f))
                    stage.enemyChance = Mathf.Clamp01(chance);
        }
        [Tooltip("Trigger-only static obstacle prefab. Its world size must fit the supporting branch.")]
        public PlatformEnemy staticEnemyPrefab;
        public PlatformEnemy movingEnemyPrefab;
        public PlatformEnemy shootingEnemyPrefab;
        public EnemyProjectile enemyProjectilePrefab;
        [Min(0.1f)] public float enemyFireInterval = 5f;
        [Min(0f)] public float enemyShootingRange = 7f;
        [Min(0.1f)] public float enemyProjectileSpeed = 3f;
        [Min(0.1f)] public float enemyProjectileLifetime = 6f;
        [Min(0.05f)] public float enemyProjectileSize = 0.18f;
        [Min(0.1f)] public float shootingEnemyStompBounce = 12f;
        [Min(0)] public int shootingEnemyKillScore = 100;
        [Range(0f, 1f)] public float enemyHorizontalMovementChance = 0.5f;
        [Min(0f)] public float enemyMovementSpeed = 0.6f;
        [Min(0f)] public float enemyHorizontalTravelRange = 0.6f;
        [Min(0f)] public float enemyVerticalTravelRange = 0.6f;
        [Min(0.1f)] public float enemyStompBounceStrength = 12f;
        [Min(0)] public int movingEnemyKillScore = 50;
        [Min(0)] public int staticEnemyKillScore = 25;
        [Min(0f)] public float horizontalKnockback = 6f;
        [Min(0f)] public float verticalKnockback = 4f;
        [Min(0f)] public float enemySteeringSuppression = 0.2f;
        [Min(0f)] public float enemyKnockbackCooldown = 0.8f;
        [Tooltip("0 gives a different layout each run; use another value to repeat a layout.")]
        public int seed;
        [Tooltip("Log each procedural spawn index, type, initial position and gap. Off by default.")]
        public bool showGenerationDebug;

        [Min(0), Tooltip("Minimum score for weighted selection. All-zero eligible weights fall back to static.")]
        public int staticPlatformMinimumScore;
        [Min(0)] public int breakablePlatformMinimumScore = 500;
        [Min(0)] public int movingPlatformMinimumScore = 2000;
        [Header("Platform weights") ]
        [Min(0f), Tooltip("Relative spawn weight. All-zero eligible weights use static. All types share the same spawn positions.")]
        public float staticPlatformWeight = 55f;
        [Min(0f), Tooltip("Relative moving-platform weight. Travel is fitted to the shared spawn positions.")]
        public float movingPlatformWeight = 20f;
        [Min(0f), Tooltip("Relative breakable-platform weight, normalized with other unlocked types.")]
        public float breakablePlatformWeight = 25f;
        [Range(0f, 1f), Tooltip("Moving platforms: 0 is all vertical, 1 is all horizontal.")]
        public float horizontalMovementChance = 0.5f;
        [Min(0f), Tooltip("Generated speed is capped at 20% of normal bounce velocity.")]
        public float platformMovementSpeed = 0.7f;
        [HideInInspector, Min(0f), Tooltip("Legacy half-range, retained unchanged for serialized scenes and existing callers. Inspector shows twice this value.")]
        public float platformMovementDistance = 0.35f;
        [HideInInspector, SerializeField] float verticalTravelRange = -1f;
        public float HorizontalTravelRange { get => Mathf.Max(0f, platformMovementDistance) * 2f; set => platformMovementDistance = Mathf.Max(0f, value) * 0.5f; }
        public float VerticalTravelRange { get => verticalTravelRange < 0f ? HorizontalTravelRange : verticalTravelRange; set => verticalTravelRange = Mathf.Max(0f, value); }
        float MinimumGenerationGap => platformPrefab == null ? 0f :
            platformPrefab.GetComponent<BoxCollider2D>().size.y * Mathf.Abs(platformPrefab.transform.lossyScale.y) + minimumPlatformClearance;
        float MaximumGenerationGap => Mathf.Max(0.05f, Mathf.Min(maximumVerticalSpacing, player.JumpHeight * jumpHeightSafety));
        float BaseGapLimit => Mathf.Max(MinimumGenerationGap, Mathf.Min(MaximumGenerationGap,
            GapForHorizontalOffset(Mathf.Min(minimumHorizontalOffset, maximumHorizontalStep))));
        float MinimumBaseGap => Mathf.Clamp(Mathf.Max(minimumVerticalSpacing, player.JumpHeight * minimumJumpHeightFraction),
            Mathf.Min(MinimumGenerationGap, BaseGapLimit), BaseGapLimit);
        // A landing can use the destination's safe top surface, with the player's
        // entire width supported and a small edge inset. No origin-edge credit.
        float LandingReachAllowance
        {
            get
            {
                if (player == null || platformPrefab == null) return 0f;
                var shape = platformPrefab.GetComponent<BoxCollider2D>();
                var playerShape = player.GetComponent<BoxCollider2D>();
                float width = shape.size.x * Mathf.Abs(platformPrefab.transform.lossyScale.x);
                if (environment != null) width = Mathf.Min(width, MinimumBranchWidth);
                return Mathf.Max(0f, width * 0.5f -
                    playerShape.size.x * Mathf.Abs(player.transform.lossyScale.x) * 0.5f - 0.05f);
            }
        }
        // Upper bounds only: each branch is further constrained by both neighbors.
        public float HorizontalTravelLimit
        {
            get
            {
                if (player == null || platformPrefab == null) return 0f;
                float halfWidth = platformPrefab.GetComponent<BoxCollider2D>().size.x * Mathf.Abs(platformPrefab.transform.lossyScale.x) * 0.5f;
                float range = Mathf.Max(0f, Mathf.Min(horizontalSpawnRange, player.horizontalLimit - halfWidth));
                float reach = HorizontalReach(MinimumBaseGap);
                return Mathf.Min(range * 2f, Mathf.Max(0f, reach + LandingReachAllowance - Mathf.Min(minimumHorizontalOffset, maximumHorizontalStep, reach)));
            }
        }
        public float VerticalTravelLimit => player == null || platformPrefab == null ? 0f : Mathf.Max(0f,
            Mathf.Min(MaximumGenerationGap - MinimumBaseGap, MinimumBaseGap - MinimumGenerationGap));

        void OnValidate()
        {
            // Preserve the old shared half-range when introducing a separate total Y range.
            if (verticalTravelRange < 0f) verticalTravelRange = Mathf.Max(0f, platformMovementDistance) * 2f;
        }
        [Min(0f)] public float platformBreakDelay = 0.12f;
        [Header("Branch Sprites (Art/Platforms/)")]
        [Tooltip("Sprite for standard static branches. Keep wood-socket pivot aligned with branchRoot and preserve sprite bounds ratio.")]
        [SerializeField] Sprite normalPlatformSprite;
        [Tooltip("Sprite for moving branches. Keep socket pivot aligned with movingRoot.")]
        [SerializeField] Sprite movingPlatformSprite;
        [Tooltip("Sprite for intact breakable branches before the player bounces on them.")]
        [SerializeField] Sprite weakPlatformSprite;
        [Tooltip("Sprite shown briefly as a breakable branch snaps.")]
        [SerializeField] Sprite brokenPlatformSprite;
        [Range(0.2f, 0.9f)] public float jumpHeightSafety = 0.88f;
        [Range(0.2f, 0.9f), Tooltip("Preferred minimum spacing as a fraction of normal jump height; safety checks can reduce it.")]
        public float minimumJumpHeightFraction = 0.72f;
        [Range(0.2f, 0.9f)] public float horizontalReachSafety = 0.85f;
        [Min(0.05f), Tooltip("Minimum empty vertical space between platform travel envelopes.")]
        public float minimumPlatformClearance = 0.2f;

        public struct LiveBranchInfo
        {
            public Transform transform;
            public BoxCollider2D shape;
            public PlatformerMovingPlatform mover;
            public PlatformerBreakablePlatform breakable;
            public PlatformEnemy enemy;
            public LeafPowerup pickup;
            public Bounds sweptBounds;
            public float upperY;
            public float worldWidth;
            public int spawnIndex;
            public string patternId;
            public PatternArchetype patternArchetype;
            public int patternInstanceId;
            public int indexInPattern;
            public int patternLength;
            public bool isOptionalBranch;
        }

        struct LiveBranchEntry
        {
            public Transform transform;
            public BoxCollider2D shape;
            public PlatformerMovingPlatform mover;
            public PlatformerBreakablePlatform breakable;
            public PlatformEnemy enemy;
            public LeafPowerup pickup;
            public Bounds sweptBounds;
            public float upperY;
            public float worldWidth;
            public int spawnIndex;
            public string patternId;
            public PatternArchetype patternArchetype;
            public int patternInstanceId;
            public int indexInPattern;
            public int patternLength;
            public bool isOptionalBranch;
        }

        struct PatternProgressSpan
        {
            public int instanceId;
            public string patternId;
            public PatternArchetype archetype;
            public float intensity;
            public float startY;
            public float endY;
            public bool hasFinalSlot;
            public bool entered;
            public bool completed;
        }

        public readonly List<Transform> Platforms = new List<Transform>();
        readonly List<LiveBranchEntry> liveBranches = new List<LiveBranchEntry>(48);
        readonly List<PatternProgressSpan> activePatternSpans = new List<PatternProgressSpan>(8);
        readonly Dictionary<Collider2D, int> branchIndexByCollider = new Dictionary<Collider2D, int>(48);
        readonly EnemyProjectilePool projectilePool = new EnemyProjectilePool(EnemyProjectilePool.DefaultMaxCapacity);
        readonly List<LeafPowerup> cleanupPickups = new List<LeafPowerup>(8);
        public EnemyProjectilePool ProjectilePool => projectilePool;
        public int CurrentLayoutSeed => layoutSeed;
        public int LiveBranchCount => liveBranches.Count;
        public event System.Action<PlatformEnemy> EnemySpawned;
        public event System.Action<LeafPowerup> PowerupSpawned;
        public event System.Action<ClimbPowerup, Vector2> FreezeActivated;
        public bool SuspendProceduralGeneration { get; set; }
        public int TotalSpawned { get; private set; }
        public int TotalRemoved { get; private set; }
        enum PlatformKind { Static, Moving, Breakable }
        Vector2 lastPosition;
        Vector2 pendingPosition;
        bool hasPendingPosition;
        float lastHorizontalTravel;
        float lastVerticalTravel;
        int horizontalDirection = 1;
        bool lastSpawnedWasBreakable;
        bool prevAnchorIsStable = true;
        Vector2 prevAnchorPosition;
        float prevAnchorWidth = 2.4f;
        int consecutiveOrdinaryBreakables;
        public int CurrentRunScore => gameManager != null ? gameManager.Score : 0;
        System.Random random, contentRandom, enemyRandom;
        System.Random patternSelectRandom, patternGeometryRandom, patternRetryRandom;

        readonly EncounterDirector encounterDirector = new EncounterDirector();
        readonly PatternPlanner patternPlanner = new PatternPlanner();
        readonly PatternTelemetry patternTelemetry = new PatternTelemetry();
        readonly PlannerContext plannerContext = new PlannerContext();
        readonly PlannedSequence plannedSequence = new PlannedSequence();
        readonly Queue<PlannedPlatformSlot> plannedQueue = new Queue<PlannedPlatformSlot>(12);
        readonly List<PlannedPlatformSlot> pendingOptionalBranches = new List<PlannedPlatformSlot>(4);
        readonly List<Bounds> existingEnvelopeCache = new List<Bounds>(32);
        readonly List<ActiveSlotRecord> activeSlotRecords = new List<ActiveSlotRecord>(48);

        public EncounterDirector Director => encounterDirector;
        public PatternTelemetry PatternStats => patternTelemetry;
        public bool PatternsActive => Profile != null && Profile.patterns != null && Profile.patterns.enabled && !encounterDirector.DisablePatternsOverride;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public bool showPatternGizmos;
        public bool showPatternDiagnosticsOverlay;
        internal bool HasPatternDebugOverrides => encounterDirector.HasAnyDebugOverride;

        public void ForceNextPattern(string patternId, bool repeat = false)
        {
            encounterDirector.ForcedPatternId = patternId ?? string.Empty;
            encounterDirector.RepeatForcedPattern = repeat;
            encounterDirector.ForceOrdinaryOverride = false;
            encounterDirector.ForceRecoveryNext = false;
            if (gameManager != null) gameManager.MarkPractice();
        }

        public void ForceRecoveryNextPattern()
        {
            encounterDirector.ForceRecoveryNext = true;
            encounterDirector.ForceOrdinaryOverride = false;
            encounterDirector.ForcedPatternId = string.Empty;
            if (gameManager != null) gameManager.MarkPractice();
        }

        public void SetForceOrdinaryGeneration(bool active)
        {
            encounterDirector.ForceOrdinaryOverride = active;
            if (active)
            {
                encounterDirector.ForcedPatternId = string.Empty;
                encounterDirector.RepeatForcedPattern = false;
                plannedQueue.Clear();
                pendingOptionalBranches.Clear();
            }
            if (active && gameManager != null) gameManager.MarkPractice();
        }

        public void SetPatternsDisabledOverride(bool disabled)
        {
            encounterDirector.DisablePatternsOverride = disabled;
            if (disabled)
            {
                plannedQueue.Clear();
                pendingOptionalBranches.Clear();
            }
            if (disabled && gameManager != null) gameManager.MarkPractice();
        }

        public void ClearPatternDebugOverrides() => encounterDirector.ClearDebugOverrides();
#endif

        public bool TryGetTraversedPattern(float playerY, out ActiveSlotRecord record)
        {
            record = default;
            float bestDist = float.PositiveInfinity;
            bool found = false;
            for (int i = 0; i < activeSlotRecords.Count; i++)
            {
                var r = activeSlotRecords[i];
                if (r.isOptionalBranch) continue;
                float center = (r.minY + r.maxY) * 0.5f;
                float d = Mathf.Abs(center - playerY);
                if (d < bestDist && playerY >= r.minY - 1.5f && playerY <= r.maxY + 1.5f)
                {
                    bestDist = d;
                    record = r;
                    found = true;
                }
            }
            return found;
        }

        internal bool HasPowerupSprite(ClimbPowerup kind) => kind == ClimbPowerup.Spring
            ? springPowerupSprite != null
            : kind == ClimbPowerup.Freeze ? freezePowerupSprite != null : rocketPowerupSprite != null;

        public bool IsRunning { get; private set; }
        Transform templates;
        bool initialized;

        public void Initialize()
        {
            if (initialized) return;
            initialized = true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (GetComponent<PatternDebugOverlay>() == null)
                gameObject.AddComponent<PatternDebugOverlay>();
#endif
            // Preserve the authored starting layout and its serialized prefab overrides.
            var originals = new List<Transform>();
            foreach (Transform child in transform) originals.Add(child);
            templates = new GameObject("Starting layout (runtime templates)").transform;
            templates.SetParent(transform, false);
            templates.gameObject.SetActive(false);
            foreach (var child in originals) child.SetParent(templates, true);
        }

        public void ResetRun()
        {
            Initialize();
            ClearRun();
            int runSeed = seed == 0 ? new System.Random().Next() : seed;
            layoutSeed = runSeed;
            random = new System.Random(runSeed);
            contentRandom = new System.Random(unchecked(runSeed ^ 0x5f3759df));
            enemyRandom = new System.Random(unchecked(runSeed ^ 0x3942a1b7));
            patternSelectRandom = new System.Random(unchecked(runSeed ^ 0x6a09e667));
            patternGeometryRandom = new System.Random(unchecked(runSeed ^ 0x4b12c389));
            patternRetryRandom = new System.Random(unchecked(runSeed ^ 0x2c9e8d15));
            if (Profile != null && Profile.patterns != null && Profile.patterns.enabled)
                Profile.patterns.EnsureInitialized();
            plannerContext.SyncFromGenerator(this, Profile, runSeed);
            lastPosition = new Vector2(0f, float.NegativeInfinity);
            Transform launchBranch = null;
            if (Profile != null && !Profile.platforms.useStartingLayout)
                foreach (Transform template in templates)
                    if (launchBranch == null || template.position.y < launchBranch.position.y) launchBranch = template;
            foreach (Transform template in templates)
            {
                if (launchBranch != null && template != launchBranch) continue;
                var branch = Instantiate(template.gameObject, template.position, template.rotation, transform);
                branch.transform.localScale = template.localScale;
                ApplyPlatformSprite(branch, normalPlatformSprite);
                branch.SetActive(true);
                RegisterLiveBranch(branch.transform, null);
                if (branch.transform.position.y >= lastPosition.y) lastPosition = branch.transform.position;
            }
            if (Platforms.Count == 0) lastPosition = new Vector2(0f, player.transform.position.y - 0.8f);
            hasPendingPosition = false;
            lastHorizontalTravel = lastVerticalTravel = 0f;
            lastSpawnedWasBreakable = false;
            prevAnchorIsStable = true;
            prevAnchorPosition = lastPosition;
            prevAnchorWidth = Platforms.Count > 0 ? GetLastBranchWidth() : plannerContext.MinimumBranchWidth;
            consecutiveOrdinaryBreakables = 0;
            horizontalDirection = random.NextDouble() < 0.5 ? -1 : 1;
            TotalSpawned = Platforms.Count;
            IsRunning = true;
            GenerateAhead();
        }

        // The player is unsimulated while the start screen shows the authored branches.
        internal void ShowStartLayout(bool visible) => templates.gameObject.SetActive(visible);

        public void SetRunning(bool running) => IsRunning = running;
        public void ClearRun()
        {
            EndFreeze(false);
            IsRunning = false;
            projectilePool.ClearAll();
            projectilePool.ResetStats();
            foreach (var branch in Platforms)
            {
                if (branch == null) continue;
                branch.gameObject.SetActive(false);
                Destroy(branch.gameObject);
            }
            Platforms.Clear();
            liveBranches.Clear();
            branchIndexByCollider.Clear();
            OverlapRejections = PlacementAdjustments = MovingFallbacks = 0;
            TotalSpawned = TotalRemoved = 0;
            highestEnemyProgressionScore = 0; lastLethalPlatformIndex = -1;
            lastEnemyIndex = lastPowerupIndex = -2;
            ProceduralPlatformsGenerated = EnemyPlatformsEvaluated = EnemyChancePasses = StaticEnemiesGenerated = MovingEnemiesGenerated = ShootingEnemiesGenerated = 0;
            EnemyPlacementSkips = EnemySafetySkips = EnemyWeightSkips = 0;
            BreakablesGenerated = BreakableFairnessCorrections = BreakableDowngradedToStatic = BreakableStableAlternativesAdded = 0;
            NaturalShootersGenerated = ShootersBlockedByBiome = EarlyShooterViolations = EarlyBreakableFairnessViolations = 0;
            FirstNaturalShooterScore = -1;
            FirstNaturalShooterAltitude = -1f;
            FirstNaturalShooterBiome = ClimbBiome.LowerForest;
            lastSpawnedWasBreakable = false;
            prevAnchorIsStable = true;
            prevAnchorPosition = Vector2.zero;
            prevAnchorWidth = 2.4f;
            consecutiveOrdinaryBreakables = 0;
            encounterDirector.Reset();
            patternTelemetry.Reset();
            plannedSequence.Clear();
            plannedQueue.Clear();
            pendingOptionalBranches.Clear();
            existingEnvelopeCache.Clear();
            activeSlotRecords.Clear();
            activePatternSpans.Clear();
        }

        void OnDestroy() => projectilePool.ClearAll();

        internal EnemyProjectile AcquireProjectile(EnemyProjectile prefab, Vector3 worldPos) =>
            projectilePool.Acquire(prefab, worldPos, transform);

        void RegisterLiveBranch(
            Transform branch,
            PlatformerMovingPlatform mover,
            PlatformerBreakablePlatform breakable = null,
            int spawnIndex = -1,
            string patternId = "",
            PatternArchetype patternArchetype = PatternArchetype.Recovery,
            int patternInstanceId = 0,
            int indexInPattern = 0,
            int patternLength = 0,
            bool isOptionalBranch = false)
        {
            Platforms.Add(branch);
            var shape = branch.GetComponent<BoxCollider2D>();
            Bounds swept = default;
            float width = 0f;
            float upperY = branch.position.y;
            if (shape != null)
            {
                Vector3 center = branch.TransformPoint(shape.offset);
                Vector3 horizontal = branch.TransformVector(Vector3.right * shape.size.x);
                Vector3 vertical = branch.TransformVector(Vector3.up * shape.size.y);
                Vector2 size = new Vector2(Mathf.Abs(horizontal.x) + Mathf.Abs(vertical.x), Mathf.Abs(horizontal.y) + Mathf.Abs(vertical.y));
                width = size.x;
                if (mover != null)
                {
                    center += (Vector3)mover.PathCenter - branch.position;
                    size += (mover.axis == PlatformerMovementAxis.Horizontal ? Vector2.right : Vector2.up) * mover.ActualTravelRange;
                    upperY = mover.UpperY;
                }
                center.z = 0f;
                swept = new Bounds(center, size);
                branchIndexByCollider[shape] = liveBranches.Count;
            }
            liveBranches.Add(new LiveBranchEntry
            {
                transform = branch,
                shape = shape,
                mover = mover,
                breakable = breakable,
                sweptBounds = swept,
                upperY = upperY,
                worldWidth = width,
                spawnIndex = spawnIndex,
                patternId = patternId ?? string.Empty,
                patternArchetype = patternArchetype,
                patternInstanceId = patternInstanceId,
                indexInPattern = indexInPattern,
                patternLength = patternLength,
                isOptionalBranch = isOptionalBranch
            });
        }

        public bool TryGetLiveBranch(int index, out LiveBranchInfo info)
        {
            if (index < 0 || index >= liveBranches.Count)
            {
                info = default;
                return false;
            }
            info = ToLiveInfo(liveBranches[index]);
            return info.transform != null;
        }

        public bool TryFindLiveBranchByCollider(Collider2D col, out LiveBranchInfo info)
        {
            if (col != null && branchIndexByCollider.TryGetValue(col, out int idx) && idx >= 0 && idx < liveBranches.Count)
            {
                var entry = liveBranches[idx];
                if (entry.shape == col && entry.transform != null)
                {
                    info = ToLiveInfo(entry);
                    return true;
                }
            }
            for (int i = 0; i < liveBranches.Count; i++)
            {
                var entry = liveBranches[i];
                if (entry.shape == col && entry.transform != null)
                {
                    info = ToLiveInfo(entry);
                    return true;
                }
            }
            info = default;
            return false;
        }

        public void CopyPlannedQueueForOracle(List<PlannedPlatformSlot> destination)
        {
            if (destination == null) return;
            destination.Clear();
            foreach (var slot in plannedQueue)
                destination.Add(slot);
        }

        static LiveBranchInfo ToLiveInfo(in LiveBranchEntry e)
        {
            return new LiveBranchInfo
            {
                transform = e.transform,
                shape = e.shape,
                mover = e.mover,
                breakable = e.breakable,
                enemy = e.enemy,
                pickup = e.pickup,
                sweptBounds = e.sweptBounds,
                upperY = e.upperY,
                worldWidth = e.worldWidth,
                spawnIndex = e.spawnIndex,
                patternId = e.patternId,
                patternArchetype = e.patternArchetype,
                patternInstanceId = e.patternInstanceId,
                indexInPattern = e.indexInPattern,
                patternLength = e.patternLength,
                isOptionalBranch = e.isOptionalBranch
            };
        }

        void AttachBranchExtra(Transform branch, PlatformEnemy enemy, LeafPowerup pickup)
        {
            for (int i = liveBranches.Count - 1; i >= 0; i--)
            {
                if (liveBranches[i].transform != branch) continue;
                var entry = liveBranches[i];
                if (enemy != null) entry.enemy = enemy;
                if (pickup != null) entry.pickup = pickup;
                liveBranches[i] = entry;
                return;
            }
        }

        void Update()
        {
            if (gameManager != null) return;
            StepGenerationAndCleanup();
        }

        internal void StepGenerationAndCleanup()
        {
            if (!IsRunning || !player.IsAlive) return;
            GenerateAhead();
            using (ClimbProfilerMarkers.PlatformCleanup.Auto())
            {
                float cutoff = player.HighestY - platformCleanupDistance;
                for (int i = Platforms.Count - 1; i >= 0; i--)
                {
                    var branch = Platforms[i];
                    // Broken branches are removed from the list without reusing their slots.
                    // A mover stays until even its highest possible top is below cutoff.
                    if (branch != null)
                    {
                        float upperY = i < liveBranches.Count && liveBranches[i].transform == branch
                            ? liveBranches[i].upperY
                            : branch.position.y;
                        if (upperY >= cutoff) continue;
                        branch.gameObject.SetActive(false);
                        Destroy(branch.gameObject);
                    }
                    Platforms.RemoveAt(i);
                    if (i < liveBranches.Count)
                    {
                        var removedShape = liveBranches[i].shape;
                        if (removedShape != null) branchIndexByCollider.Remove(removedShape);
                        liveBranches.RemoveAt(i);
                    }
                    TotalRemoved++;
                }
                for (int i = 0; i < liveBranches.Count; i++)
                {
                    var s = liveBranches[i].shape;
                    if (s != null) branchIndexByCollider[s] = i;
                }
                for (int i = activeSlotRecords.Count - 1; i >= 0; i--)
                    if (activeSlotRecords[i].maxY < cutoff) activeSlotRecords.RemoveAt(i);
            }

            UpdatePlayerPatternProgress(player.HighestY - platformCleanupDistance);
        }

        void RecordPatternProgressSlot(in PlannedPlatformSlot slot)
        {
            if (slot.isOptionalBranch || slot.patternInstanceId <= 0 || string.IsNullOrEmpty(slot.patternId))
            {
                return;
            }

            bool isFinalSlot = slot.indexInPattern >= slot.patternLength - 1;

            for (int i = 0; i < activePatternSpans.Count; i++)
            {
                PatternProgressSpan span = activePatternSpans[i];

                if (span.instanceId != slot.patternInstanceId)
                {
                    continue;
                }

                span.startY = Mathf.Min(span.startY, slot.position.y);
                span.endY = Mathf.Max(span.endY, slot.position.y);
                span.hasFinalSlot = span.hasFinalSlot || isFinalSlot;
                activePatternSpans[i] = span;
                return;
            }

            activePatternSpans.Add(new PatternProgressSpan
            {
                instanceId = slot.patternInstanceId,
                patternId = slot.patternId,
                archetype = slot.patternArchetype,
                intensity = slot.challengeIntensity,
                startY = slot.position.y,
                endY = slot.position.y,
                hasFinalSlot = isFinalSlot,
                entered = false,
                completed = false
            });
        }

        void UpdatePlayerPatternProgress(float cleanupCutoffY)
        {
            if (activePatternSpans.Count == 0 || player == null)
            {
                return;
            }

            float playerPeakY = player.HighestY;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (player.DebugFlying)
            {
                // Suppress audio spam when debug rocket skipping rapidly traverses multiple patterns.
                for (int i = activePatternSpans.Count - 1; i >= 0; i--)
                {
                    if (activePatternSpans[i].endY <= playerPeakY + 0.1f)
                    {
                        activePatternSpans.RemoveAt(i);
                    }
                }

                return;
            }
#endif

            for (int i = activePatternSpans.Count - 1; i >= 0; i--)
            {
                PatternProgressSpan span = activePatternSpans[i];

                if (!span.entered && playerPeakY >= span.startY - 0.1f)
                {
                    span.entered = true;
                    activePatternSpans[i] = span;
                    ClimbAudioEvents.RaisePatternEntered(span.patternId, span.archetype, span.intensity);
                }

                if (span.entered && !span.completed && span.hasFinalSlot && playerPeakY >= span.endY + 0.1f)
                {
                    span.completed = true;
                    activePatternSpans.RemoveAt(i);
                    ClimbAudioEvents.RaisePatternCompleted(span.patternId);
                    continue;
                }

                if (span.endY < cleanupCutoffY)
                {
                    activePatternSpans.RemoveAt(i);
                }
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal Sprite DebugRocketSprite => rocketPowerupSprite;
#endif
        internal void EnsureFlightCoverage(float nextY)
        {
            if (nextY + MaximumGenerationGap > lastPosition.y)
                GenerateAhead(nextY + generationDistanceAhead);
        }

        void GenerateAhead(float minimumHeight = float.NegativeInfinity)
        {
            if (SuspendProceduralGeneration) return;
            if (Profile != null && (!Profile.platforms.generate || Profile.platforms.enabledTypes == PlatformTypes.None)) return;
            using (ClimbProfilerMarkers.GenerateAhead.Auto())
            {
                float maxGap = MaximumGenerationGap;
                float playerY = player.Body != null ? player.Body.position.y : player.transform.position.y;
                float targetHeight = Mathf.Max(playerY + Mathf.Max(generationDistanceAhead, platformsAhead * maxGap),
                    viewCamera.transform.position.y + viewCamera.orthographicSize + maxGap);
                targetHeight = Mathf.Max(targetHeight, minimumHeight);
                float halfWidth = plannerContext.prefabBranchWidth * 0.5f;
                float range = Mathf.Max(0f, Mathf.Min(horizontalSpawnRange, player.horizontalLimit - halfWidth));
                if (PatternsActive)
                {
                    GenerateAheadWithPatterns(targetHeight, range, maxGap);
                    return;
                }
                for (int batch = 0; lastPosition.y < targetHeight && batch < 128; batch++)
                {
                    if (!GenerateSingleOrdinarySlot(range, maxGap, false)) return;
                }
            }
        }

        bool GenerateSingleOrdinarySlot(float range, float maxGap, bool trackPatternStats, bool forceStaticBridge = false)
        {
            // Positions are type-independent. One lookahead position reserves room
            // for the next branch's sweep without inserting or moving any rows.
            if (!hasPendingPosition) pendingPosition = CalculateNextPosition(lastPosition, range);
            var position = pendingPosition;
            if (!(position.y > lastPosition.y)) return false;
            var nextPosition = CalculateNextPosition(position, range);
            hasPendingPosition = true;
            pendingPosition = nextPosition;
            var kind = forceStaticBridge ? PlatformKind.Static : ChoosePlatformKind();
            var fairness = Profile != null ? Profile.platforms.breakableFairness : plannerContext.breakableFairness;
            fairness.EnsureDefaults();
            bool fairnessOn = fairness.enabled && !SuspendProceduralGeneration;
            var fairnessTier = fairnessOn ? fairness.GetTierForScore(EnemyProgressionScore) : BreakableFairnessTier.Advanced;
            if (fairnessOn && lastSpawnedWasBreakable)
            {
                if ((fairnessTier == BreakableFairnessTier.StrictEarly && fairness.requireEarlyStableContinuation) ||
                    consecutiveOrdinaryBreakables >= fairness.GetMaxConsecutiveForTier(fairnessTier))
                {
                    if (kind == PlatformKind.Breakable)
                    {
                        BreakableDowngradedToStatic++;
                        BreakableFairnessCorrections++;
                    }
                    if (kind != PlatformKind.Static && (fairnessTier == BreakableFairnessTier.StrictEarly && (!fairness.allowEarlyBreakableToMoving || fairness.requireEarlyStableContinuation)))
                    {
                        kind = PlatformKind.Static;
                        BreakableFairnessCorrections++;
                    }
                    else if (kind == PlatformKind.Breakable)
                    {
                        kind = PlatformKind.Static;
                    }
                }
            }
            var axis = contentRandom.NextDouble() < horizontalMovementChance ?
                PlatformerMovementAxis.Horizontal : PlatformerMovementAxis.Vertical;
            float horizontalTravel = 0f, verticalTravel = 0f;
            float width = WidthAt(position.y);
            float screenRange = Mathf.Max(0f, player.horizontalLimit - width * 0.5f);
            var stage = kind == PlatformKind.Moving && Profile != null ? Profile.AtScore(EnemyProgressionScore) : null;
            var mode = stage != null && stage.overrideMovementMode ? stage.movementMode :
                Profile != null ? Profile.platforms.movementMode : MovingReachability.Strict;
            bool tune = stage != null && stage.overrideMovementTuning;
            float requestedSpeed = tune ? stage.movementSpeed : platformMovementSpeed;
            float requestedRange;
            var firstPosition = position;
            var firstAxis = axis;
            float nextY = nextPosition.y;
            var tuning = Profile?.platforms;
            int attempts = Mathf.Clamp(tuning?.maximumPlacementAttempts ?? 12, 1, 64);
            int maxBrkRetries = fairnessOn ? Mathf.Max(1, fairness.maxFairnessRetries) : 0;
            bool needNaturalAlternative = false;
            for (int attempt = 0; ; attempt++)
            {
                bool fallback = attempt >= attempts;
                if (fallback && kind == PlatformKind.Moving)
                {
                    kind = PlatformKind.Static;
                    MovingFallbacks++;
                }
                if (attempt > 0)
                {
                    position = fallback ? firstPosition : PositionAtGap(lastPosition, range, firstPosition.y - lastPosition.y);
                    float tryNextGap = nextY - position.y;
                    if (kind == PlatformKind.Breakable && fairnessOn)
                    {
                        float vRes = fairnessTier == BreakableFairnessTier.StrictEarly ? fairness.earlyVerticalReachReserve
                            : fairnessTier == BreakableFairnessTier.Development ? fairness.earlyVerticalReachReserve * 0.55f : 0f;
                        tryNextGap = Mathf.Clamp(tryNextGap, MinimumGenerationGap, MaximumGenerationGap * (1f - vRes));
                    }
                    nextPosition = PositionAtGap(position, range, tryNextGap);
                    if (kind == PlatformKind.Breakable && fairnessOn && attempt <= maxBrkRetries)
                    {
                        // Nudge breakable continuation within practical horizontal reserve & bypass corridor.
                        float maxDirDx = HorizontalReach(tryNextGap) * (1f - (fairnessTier == BreakableFairnessTier.StrictEarly ? fairness.earlyHorizontalReachReserve : 0.12f));
                        if (Mathf.Abs(nextPosition.x - position.x) > maxDirDx)
                        {
                            float minB = -screenRange, maxB = screenRange;
                            if (environment != null)
                            {
                                var bnds = plannerContext.GetValidHorizontalBounds(nextPosition.y, WidthAt(nextPosition.y), true);
                                minB = bnds.x; maxB = bnds.y;
                            }
                            float nudgedX = Mathf.Clamp(position.x + Mathf.Sign(nextPosition.x - position.x) * maxDirDx * 0.72f, minB, maxB);
                            nextPosition.x = nudgedX;
                        }
                    }
                    if (!fallback && attempt >= Mathf.Max(1, attempts / 2))
                        axis = firstAxis == PlatformerMovementAxis.Vertical ? PlatformerMovementAxis.Horizontal : PlatformerMovementAxis.Vertical;
                }
                horizontalTravel = verticalTravel = 0f;
                requestedRange = axis == PlatformerMovementAxis.Horizontal ?
                    (tune ? stage.horizontalTravel : HorizontalTravelRange) : (tune ? stage.verticalTravel : VerticalTravelRange);
                if (kind == PlatformKind.Moving && mode == MovingReachability.Strict)
                {
                    float incomingGap = position.y - lastPosition.y;
                    float outgoingGap = nextPosition.y - position.y;
                    float incomingX = Mathf.Abs(GetHorizontalDelta(lastPosition.x, position.x));
                    float outgoingX = Mathf.Abs(GetHorizontalDelta(position.x, nextPosition.x));
                    if (axis == PlatformerMovementAxis.Horizontal)
                    {
                        float incomingBudget = HorizontalReach(incomingGap + lastVerticalTravel) + LandingReachAllowance - incomingX - lastHorizontalTravel;
                        float outgoingBudget = (HorizontalReach(outgoingGap) + LandingReachAllowance - outgoingX) * 0.5f;
                        horizontalTravel = Mathf.Max(0f, Mathf.Min(Mathf.Min(requestedRange, HorizontalTravelLimit) * 0.5f, incomingBudget, outgoingBudget,
                            Mathf.Min(range, screenRange) - Mathf.Abs(position.x)));
                    }
                    else
                    {
                        float incomingBudget = Mathf.Min(incomingGap - MinimumGenerationGap - lastVerticalTravel,
                            maxGap - incomingGap - lastVerticalTravel,
                            GapForHorizontalOffset(Mathf.Max(0f, incomingX + lastHorizontalTravel - LandingReachAllowance)) - incomingGap - lastVerticalTravel);
                        float outgoingBudget = Mathf.Min(outgoingGap - MinimumGenerationGap, maxGap - outgoingGap,
                            GapForHorizontalOffset(Mathf.Max(0f, outgoingX - LandingReachAllowance)) - outgoingGap) * 0.5f;
                        verticalTravel = Mathf.Max(0f, Mathf.Min(Mathf.Min(requestedRange, VerticalTravelLimit) * 0.5f, incomingBudget, outgoingBudget));
                    }
                }
                if (tuning?.preventPlatformOverlap == false) break;
                float halfTravel = kind != PlatformKind.Moving ? 0f : mode != MovingReachability.Strict ?
                    requestedRange * 0.5f : axis == PlatformerMovementAxis.Horizontal ? horizontalTravel : verticalTravel;
                var swept = CandidateEnvelope(position, axis, mode, halfTravel);
                var next = CandidateEnvelope(nextPosition, axis, mode, 0f);
                float clearance = tuning?.minimumMovementClearance ?? 0.1f;
                swept.Expand(2f * clearance);
                bool overlapFree = !Blocked(swept) && !swept.Intersects(next);
                if (overlapFree)
                {
                    next.Expand(2f * clearance);
                    overlapFree = !Blocked(next);
                }
                if (overlapFree)
                {
                    bool fairnessOk = true;
                    needNaturalAlternative = false;
                    if (fairnessOn && kind == PlatformKind.Breakable)
                    {
                        float dFall = gameManager != null ? gameManager.deathFallDistance : 10f;
                        var brkRes = BreakableFairnessValidator.ValidateBreakableTransition(
                            plannerContext, fairness, fairnessTier, dFall, platformCleanupDistance,
                            !lastSpawnedWasBreakable, lastPosition, GetLastBranchWidth(),
                            position, width, consecutiveOrdinaryBreakables + 1,
                            PlannedPlatformKind.Static, nextPosition, WidthAt(nextPosition.y), 0f, 0f, default);
                        fairnessOk = brkRes.isFair;
                        if (!fairnessOk && brkRes.hasSafeContinuation && brkRes.requiresAlternative &&
                            fairness.allowNaturalStableAlternative && attempt >= maxBrkRetries)
                        {
                            fairnessOk = true;
                            needNaturalAlternative = true;
                        }
                        if (!fairnessOk && (attempt >= maxBrkRetries || fallback))
                        {
                            kind = PlatformKind.Static;
                            BreakableDowngradedToStatic++;
                            BreakableFairnessCorrections++;
                            fairnessOk = true;
                        }
                        else if (fairnessOk && attempt > 0)
                        {
                            BreakableFairnessCorrections++;
                        }
                    }
                    if (fairnessOn && lastSpawnedWasBreakable)
                    {
                        float dFall = gameManager != null ? gameManager.deathFallDistance : 10f;
                        var prevRes = BreakableFairnessValidator.ValidateBreakableTransition(
                            plannerContext, fairness, fairnessTier, dFall, platformCleanupDistance,
                            prevAnchorIsStable, prevAnchorPosition, prevAnchorWidth,
                            lastPosition, GetLastBranchWidth(), consecutiveOrdinaryBreakables,
                            (PlannedPlatformKind)(int)kind, position, width,
                            axis == PlatformerMovementAxis.Horizontal ? horizontalTravel : 0f,
                            axis == PlatformerMovementAxis.Vertical ? verticalTravel : 0f,
                            mode);
                        if (!prevRes.isFair && attempt < attempts)
                            fairnessOk = false;
                    }
                    if (fairnessOk)
                    {
                        if (attempt > 0 && !fallback) PlacementAdjustments++;
                        break;
                    }
                }
                OverlapRejections++;
                if (fallback)
                {
                    if (kind == PlatformKind.Breakable && fairnessOn)
                    {
                        kind = PlatformKind.Static;
                        BreakableDowngradedToStatic++;
                        BreakableFairnessCorrections++;
                        break;
                    }
                    // Retry this uncommitted row on the next generation tick.
                    pendingPosition = firstPosition;
                    return false;
                }
            }
            if (forceStaticBridge) hasPendingPosition = false;
            else pendingPosition = nextPosition;
            var branch = Instantiate(platformPrefab, position, Quaternion.identity, transform);
            if (environment != null)
            {
                var surface = branch.GetComponent<BoxCollider2D>();
                surface.size = new Vector2(width / Mathf.Abs(branch.transform.lossyScale.x), surface.size.y);
            }
            int index = TotalSpawned++;
            branch.name = kind + " Branch " + index;
            PlatformerMovingPlatform registeredMover = null;
            PlatformerBreakablePlatform registeredBreakable = null;
            if (kind == PlatformKind.Moving)
            {
                float distance = axis == PlatformerMovementAxis.Horizontal ? horizontalTravel : verticalTravel;
                var mover = branch.AddComponent<PlatformerMovingPlatform>();
                registeredMover = mover;
                bool strict = mode == MovingReachability.Strict;
                mover.Configure(axis, strict ? Mathf.Min(requestedSpeed, player.bounceSpeed * 0.2f) : requestedSpeed,
                    strict ? distance : requestedRange * 0.5f, player.horizontalLimit, mode,
                    2f * player.bounceSpeed / player.Gravity, requestedRange, requestedSpeed);
                if (showGenerationDebug)
                {
                    Debug.Log($"[Moving platform] score={EnemyProgressionScore} {axis} {mode}: range {requestedRange:F2} -> {mover.ActualTravelRange:F2} u ({mover.RangeConstraint}), speed {requestedSpeed:F2} -> {mover.ActualSpeed:F2} u/s, cycle {mover.CycleSeconds:F2} s", branch);
                }
                ApplyPlatformSprite(branch, movingPlatformSprite, true);
            }
            else if (kind == PlatformKind.Breakable)
            {
                var visual = ApplyPlatformSprite(branch, weakPlatformSprite, false, true);
                var breakable = branch.AddComponent<PlatformerBreakablePlatform>();
                registeredBreakable = breakable;
                breakable.breakDelay = platformBreakDelay;
                breakable.SetBrokenVisual(visual, brokenPlatformSprite);
                BreakablesGenerated++;
            }
            else ApplyPlatformSprite(branch, normalPlatformSprite);
            RegisterLiveBranch(branch.transform, registeredMover, registeredBreakable, index);
            SpawnExtras(branch);
            if (needNaturalAlternative && kind == PlatformKind.Breakable)
                TrySpawnNaturalStableAlternative(lastPosition, position, nextPosition, width, range, tuning?.minimumMovementClearance ?? 0.1f);
            if (showGenerationDebug)
                Debug.Log($"[TreeClimb Generation] index={index} rejected={OverlapRejections} adjusted={PlacementAdjustments} fallback={MovingFallbacks} type={kind} spawn=({position.x:F3}, {position.y:F3}) deltaY={position.y - lastPosition.y:F3}", branch);
            prevAnchorIsStable = !lastSpawnedWasBreakable;
            prevAnchorPosition = lastPosition;
            prevAnchorWidth = GetLastBranchWidth();
            lastPosition = position;
            lastHorizontalTravel = horizontalTravel;
            lastVerticalTravel = verticalTravel;
            if (kind == PlatformKind.Breakable)
            {
                lastSpawnedWasBreakable = true;
                consecutiveOrdinaryBreakables++;
            }
            else
            {
                lastSpawnedWasBreakable = false;
                consecutiveOrdinaryBreakables = 0;
            }
            if (trackPatternStats)
            {
                patternTelemetry.ordinaryPlatformsGenerated++;
                patternTelemetry.currentGeneratedPatternId = string.Empty;
                patternTelemetry.currentGeneratedPatternName = "Ordinary";
                patternTelemetry.currentGeneratedStep = 0;
                patternTelemetry.currentGeneratedLength = 0;
                patternTelemetry.currentChallengeIntensity = 0f;
                encounterDirector.OnOrdinaryGenerated();
                float h = plannerContext.branchHeight * 0.5f;
                activeSlotRecords.Add(new ActiveSlotRecord
                {
                    minY = position.y - h - verticalTravel,
                    maxY = position.y + h + verticalTravel,
                    patternId = string.Empty,
                    patternDisplayName = "Ordinary"
                });
                patternTelemetry.HashSlot(new PlannedPlatformSlot
                {
                    slotIndex = index,
                    position = position,
                    branchWidth = width,
                    kind = (PlannedPlatformKind)(int)kind,
                    movement = new MovementSpec { actualHalfTravel = kind == PlatformKind.Moving ? (axis == PlatformerMovementAxis.Horizontal ? horizontalTravel : verticalTravel) : 0f }
                });
            }
            return true;
        }

        void GenerateAheadWithPatterns(float targetHeight, float range, float maxGap)
        {
            if (plannerContext.profile != Profile || plannerContext.layoutSeed != layoutSeed)
                plannerContext.SyncFromGenerator(this, Profile, layoutSeed);
            bool deterministicNoBudget = Application.isBatchMode ||
                (gameManager != null && gameManager.SimulationRunner != null && gameManager.SimulationRunner.Mode != SimulationRunMode.Idle);
            double frameBudgetStart = deterministicNoBudget ? 0.0 : Time.realtimeSinceStartupAsDouble;
            float maxBudgetMs = deterministicNoBudget
                ? float.PositiveInfinity
                : (Profile != null && Profile.patterns != null ? Profile.patterns.planningBudgetMs : 2.5f);

            for (int batch = 0; lastPosition.y < targetHeight && batch < 128; batch++)
            {
                if (plannedQueue.Count > 0)
                {
                    var slot = plannedQueue.Peek();
                    var activeStage = Profile.AtScore(EnemyProgressionScore);
                    if (Profile.patterns.stageTransitionPolicy == StageTransitionPolicy.AdaptToNewStage &&
                        activeStage != null && activeStage.minimumScore != slot.stageMinimumScore)
                    {
                        plannedQueue.Clear();
                        pendingOptionalBranches.Clear();
                        patternTelemetry.patternsCompleted++;
                        continue;
                    }

                    plannedQueue.Dequeue();
                    float clearance = Profile.platforms.minimumMovementClearance;
                    Bounds testBounds = slot.sweptEnvelope;
                    testBounds.Expand(2f * clearance);
                    if (Profile.platforms.preventPlatformOverlap && Blocked(testBounds))
                    {
                        patternTelemetry.envelopeRejections++;
                        patternTelemetry.ordinaryFallbacks++;
                        plannedQueue.Clear();
                        pendingOptionalBranches.Clear();
                        patternTelemetry.patternsAborted++;
                        patternTelemetry.IncrementAbortCount(slot.patternId);
                        patternTelemetry.lastAbortReason = "Live overlap detected before committing queued slot";
                        if (!GenerateSingleOrdinarySlot(range, maxGap, true)) return;
                        continue;
                    }

                    InstantiatePlannedSlot(slot);
                    lastPosition = slot.position;
                    lastHorizontalTravel = slot.HorizontalHalfTravel;
                    lastVerticalTravel = slot.VerticalHalfTravel;
                    hasPendingPosition = false;

                    // Spawn any optional branch platforms whose vertical position is ready.
                    for (int k = pendingOptionalBranches.Count - 1; k >= 0; k--)
                    {
                        var opt = pendingOptionalBranches[k];
                        if (opt.position.y > slot.position.y + 0.05f) continue;
                        pendingOptionalBranches.RemoveAt(k);
                        Bounds optEnv = opt.sweptEnvelope;
                        optEnv.Expand(2f * clearance);
                        if (!Profile.platforms.preventPlatformOverlap || !Blocked(optEnv))
                            InstantiatePlannedSlot(opt);
                    }

                    if (slot.indexInPattern >= slot.patternLength - 1)
                    {
                        patternTelemetry.patternsCompleted++;
                        patternTelemetry.currentGeneratedPatternId = string.Empty;
                        patternTelemetry.currentGeneratedPatternName = "Ordinary";
                        patternTelemetry.currentGeneratedStep = 0;
                        patternTelemetry.currentGeneratedLength = 0;
                        patternTelemetry.currentChallengeIntensity = 0f;
                    }
                    continue;
                }

                int score = EnemyProgressionScore;
                var stage = Profile.AtScore(score);
                double elapsedMs = deterministicNoBudget ? 0.0 : (Time.realtimeSinceStartupAsDouble - frameBudgetStart) * 1000.0;
                float remainingBudget = Mathf.Max(0f, maxBudgetMs - (float)elapsedMs);
                bool skillAssistActive = Profile.patterns.enableExperimentalSkillAssist && player != null && gameManager != null &&
                    (player.HighestY - player.Body.position.y) > gameManager.deathFallDistance * 0.45f;

                if (remainingBudget > 0.1f &&
                    encounterDirector.TrySelectNextPattern(
                        plannerContext, Profile.patterns, stage, score, lastPosition.y,
                        patternTelemetry, patternSelectRandom, out var selectedDef, out int targetLen, skillAssistActive))
                {
                    if (hasPendingPosition)
                    {
                        if (!GenerateSingleOrdinarySlot(range, maxGap, true, true)) return;
                        if (lastPosition.y >= targetHeight) return;
                    }
                    BuildExistingEnvelopeCache();
                    float entranceWidth = lastPosition.y > float.NegativeInfinity && Platforms.Count > 0
                        ? GetLastBranchWidth() : plannerContext.MinimumBranchWidth;
                    plannerContext.biome = CurrentBiomeSnapshot;
                    plannerContext.allowDiagnosticShooterOverride = AllowDiagnosticShooterOverride;

                    if (patternPlanner.PlanSequence(
                        plannerContext, selectedDef, stage, score,
                        lastSpawnedWasBreakable, prevAnchorIsStable, prevAnchorPosition, prevAnchorWidth,
                        lastPosition, entranceWidth,
                        lastHorizontalTravel, lastVerticalTravel, TotalSpawned, horizontalDirection,
                        targetLen, existingEnvelopeCache, patternGeometryRandom, patternRetryRandom,
                        remainingBudget, plannedSequence))
                    {
                        patternTelemetry.patternsStarted++;
                        patternTelemetry.placementRetries += plannedSequence.retriesUsed;
                        if (plannedSequence.isRelaxed) patternTelemetry.patternsRelaxed++;
                        if (plannedSequence.fallbackSlotsCount > 0)
                        {
                            patternTelemetry.ordinaryFallbacks += plannedSequence.fallbackSlotsCount;
                            patternTelemetry.IncrementFallbackCount(selectedDef.id);
                        }
                        patternTelemetry.IncrementPatternCount(selectedDef.id);
                        encounterDirector.OnPatternCommitted(selectedDef, Profile.patterns, patternTelemetry);

                        for (int s = 0; s < plannedSequence.slots.Count; s++)
                            plannedQueue.Enqueue(plannedSequence.slots[s]);
                        pendingOptionalBranches.Clear();
                        for (int o = 0; o < plannedSequence.optionalBranchSlots.Count; o++)
                            pendingOptionalBranches.Add(plannedSequence.optionalBranchSlots[o]);
                        continue;
                    }
                    else
                    {
                        patternTelemetry.patternsAborted++;
                        patternTelemetry.placementRetries += plannedSequence.retriesUsed;
                        patternTelemetry.ordinaryFallbacks++;
                        patternTelemetry.IncrementAbortCount(selectedDef.id);
                        patternTelemetry.IncrementFallbackCount(selectedDef.id);
                        patternTelemetry.lastAbortReason = plannedSequence.diagnosticReason;
                    }
                }
                else if (remainingBudget <= 0.1f)
                {
                    patternTelemetry.budgetExceededFallbacks++;
                }

                if (!GenerateSingleOrdinarySlot(range, maxGap, true)) return;
            }
        }

        float GetLastBranchWidth()
        {
            if (liveBranches.Count > 0)
            {
                var last = liveBranches[liveBranches.Count - 1];
                if (last.transform != null && last.worldWidth > 0f) return last.worldWidth;
            }
            return plannerContext.MinimumBranchWidth;
        }

        void BuildExistingEnvelopeCache()
        {
            existingEnvelopeCache.Clear();
            float minRelevantY = lastPosition.y - 12f;
            for (int i = 0; i < liveBranches.Count; i++)
            {
                var entry = liveBranches[i];
                if (entry.transform == null || entry.shape == null || !entry.shape.isActiveAndEnabled) continue;
                if (entry.sweptBounds.max.y < minRelevantY) continue;
                existingEnvelopeCache.Add(entry.sweptBounds);
            }
        }

        void InstantiatePlannedSlot(in PlannedPlatformSlot slot)
        {
            using (ClimbProfilerMarkers.InstantiateSlot.Auto())
            {
                var branch = Instantiate(platformPrefab, slot.position, Quaternion.identity, transform);
                var surface = branch.GetComponent<BoxCollider2D>();
                if (surface != null)
                    surface.size = new Vector2(slot.branchWidth / Mathf.Abs(branch.transform.lossyScale.x), surface.size.y);

                int index = TotalSpawned++;
                branch.name = $"{slot.kind} Branch {index} [{slot.patternId}:{slot.indexInPattern + 1}/{slot.patternLength}]";

                PlatformerMovingPlatform registeredMover = null;
                PlatformerBreakablePlatform registeredBreakable = null;
                if (slot.kind == PlannedPlatformKind.Moving)
                {
                    var mover = branch.AddComponent<PlatformerMovingPlatform>();
                    registeredMover = mover;
                    mover.Configure(
                        slot.movement.axis,
                        slot.movement.actualSpeed,
                        slot.movement.actualHalfTravel,
                        player.horizontalLimit,
                        slot.movement.mode,
                        2f * player.bounceSpeed / player.Gravity,
                        slot.movement.requestedRange,
                        slot.movement.requestedSpeed);
                    ApplyPlatformSprite(branch, movingPlatformSprite, true);
                }
                else if (slot.kind == PlannedPlatformKind.Breakable)
                {
                    var visual = ApplyPlatformSprite(branch, weakPlatformSprite, false, true);
                    var breakable = branch.AddComponent<PlatformerBreakablePlatform>();
                    registeredBreakable = breakable;
                    breakable.breakDelay = platformBreakDelay;
                    breakable.SetBrokenVisual(visual, brokenPlatformSprite);
                    BreakablesGenerated++;
                }
                else
                {
                    ApplyPlatformSprite(branch, normalPlatformSprite);
                }

                if (!slot.isOptionalBranch)
                {
                    prevAnchorIsStable = !lastSpawnedWasBreakable;
                    prevAnchorPosition = lastPosition;
                    prevAnchorWidth = GetLastBranchWidth();
                    if (slot.kind == PlannedPlatformKind.Breakable)
                    {
                        lastSpawnedWasBreakable = true;
                        consecutiveOrdinaryBreakables++;
                    }
                    else
                    {
                        lastSpawnedWasBreakable = false;
                        consecutiveOrdinaryBreakables = 0;
                    }
                }

                RegisterLiveBranch(
                    branch.transform,
                    registeredMover,
                    registeredBreakable,
                    index,
                    slot.patternId,
                    slot.patternArchetype,
                    slot.patternInstanceId,
                    slot.indexInPattern,
                    slot.patternLength,
                    slot.isOptionalBranch);
            SpawnExtrasForSlot(branch, index, slot);

            if (slot.isOptionalBranch) patternTelemetry.optionalBranchPlatformsGenerated++;
            else
            {
                patternTelemetry.patternPlatformsGenerated++;
                patternTelemetry.currentGeneratedPatternId = slot.patternId;
                patternTelemetry.currentGeneratedPatternName = slot.patternDisplayName;
                patternTelemetry.currentGeneratedStep = slot.indexInPattern + 1;
                patternTelemetry.currentGeneratedLength = slot.patternLength;
                patternTelemetry.currentChallengeIntensity = slot.challengeIntensity;
            }
            if (!slot.movement.timingReachabilityVerified && slot.kind == PlannedPlatformKind.Moving && slot.movement.mode != MovingReachability.Strict)
                patternTelemetry.timingWarnings++;

            activeSlotRecords.Add(new ActiveSlotRecord
            {
                minY = slot.position.y - slot.HalfHeight - slot.VerticalHalfTravel,
                maxY = slot.position.y + slot.HalfHeight + slot.VerticalHalfTravel,
                patternId = slot.patternId,
                patternDisplayName = slot.patternDisplayName,
                patternInstanceId = slot.patternInstanceId,
                indexInPattern = slot.indexInPattern,
                patternLength = slot.patternLength,
                challengeIntensity = slot.challengeIntensity,
                isOptionalBranch = slot.isOptionalBranch
            });
            RecordPatternProgressSlot(in slot);
            patternTelemetry.HashSlot(slot);

                if (showGenerationDebug)
                    Debug.Log($"[TreeClimb Pattern] slot={index} pattern={slot.patternId} ({slot.indexInPattern + 1}/{slot.patternLength}) type={slot.kind} width={slot.branchWidth:F2} pos=({slot.position.x:F2},{slot.position.y:F2})", branch);
            }
        }


        public int OverlapRejections { get; private set; }
        public int PlacementAdjustments { get; private set; }
        public int MovingFallbacks { get; private set; }

        Bounds CandidateEnvelope(Vector2 position, PlatformerMovementAxis axis, MovingReachability mode, float halfTravel)
        {
            var shape = platformPrefab.GetComponent<BoxCollider2D>();
            Vector2 scale = platformPrefab.transform.localScale;
            Vector2 size = Vector2.Scale(shape.size, new Vector2(Mathf.Abs(scale.x), Mathf.Abs(scale.y)));
            if (environment != null) size.x = WidthAt(position.y);
            if (axis == PlatformerMovementAxis.Horizontal && halfTravel > 0f)
            {
                float room = Mathf.Max(0f, player.horizontalLimit - size.x * 0.5f);
                halfTravel = Mathf.Min(halfTravel, mode == MovingReachability.Strict ? Mathf.Max(0f, room - Mathf.Abs(position.x)) : room);
                position.x = Mathf.Clamp(position.x, -room + halfTravel, room - halfTravel);
                size.x += halfTravel * 2f;
            }
            else if (axis == PlatformerMovementAxis.Vertical) size.y += halfTravel * 2f;
            return new Bounds(position + Vector2.Scale(shape.offset, scale), size);
        }

        bool Blocked(Bounds candidate)
        {
            float cMinY = candidate.min.y;
            float cMaxY = candidate.max.y;
            for (int i = liveBranches.Count - 1; i >= 0; i--)
            {
                var entry = liveBranches[i];
                if (entry.transform == null || entry.shape == null || !entry.shape.isActiveAndEnabled) continue;
                Bounds b = entry.sweptBounds;
                if (b.max.y < cMinY || b.min.y > cMaxY) continue;
                if (candidate.Intersects(b)) return true;
            }
            return false;
        }

        Vector2 GetStageGapRange()
        {
            var stage = Profile != null
                ? Profile.AtScore(EnemyProgressionScore)
                : null;

            // Preserve the existing generation behaviour
            // when no stage override is configured.
            if (stage == null || !stage.overrideVerticalSpacing)
            {
                return new Vector2(
                    MinimumBaseGap,
                    BaseGapLimit
                );
            }

            // Existing physical and horizontal reach constraints.
            float upperLimit = BaseGapLimit;

            float lowerLimit = Mathf.Min(
                MinimumGenerationGap,
                upperLimit
            );

            float maxGap = Mathf.Clamp(
                Mathf.Max(0.1f, stage.maximumVerticalSpacing),
                lowerLimit,
                upperLimit
            );

            float minGap = Mathf.Clamp(
                Mathf.Max(0.1f, stage.minimumVerticalSpacing),
                lowerLimit,
                maxGap
            );

            return new Vector2(minGap, maxGap);
        }


        Vector2 CalculateNextPosition(Vector2 previous, float range)
        {
            Vector2 gaps = GetStageGapRange();

            return PositionAtGap(previous, range, RandomRange(gaps.x, gaps.y));
        }

        Vector2 PositionAtGap(Vector2 previous, float range, float gap)
        {
            float step = Mathf.Min(maximumHorizontalStep, HorizontalReach(gap));
            float y = previous.y + gap;
            if (environment == null) return new Vector2(ChooseHorizontalPosition(previous, -range, range, step), y);
            float width = WidthAt(y);
            float limit = Mathf.Max(0f, Mathf.Min(horizontalSpawnRange, player.horizontalLimit - width * 0.5f));
            var edges = SocketEdges(y, width);
            float arm = Mathf.Min(Mathf.Abs(branchRoot.x), Mathf.Abs(movingRoot.x)) * width;
            float overlap = Mathf.Clamp(Mathf.Min(attachmentOverlap.x, attachmentOverlap.y), 0.02f, (edges.y - edges.x) * 0.4f);
            float lower = Mathf.Clamp(edges.x + overlap - arm, -limit, limit);
            float upper = Mathf.Clamp(edges.y - overlap + arm, lower, limit);
            return new Vector2(ChooseHorizontalPosition(previous, lower, upper, step), y);
        }

        Vector2 SocketEdges(float y, float width)
        {
            var prefabShape = platformPrefab.GetComponent<BoxCollider2D>();
            float top = y + prefabShape.size.y * Mathf.Abs(platformPrefab.transform.lossyScale.y) * 0.5f;
            var wood = environment.trunk.Edges(top + branchRoot.y * width * branchThickness);
            var moving = environment.trunk.Edges(top + movingRoot.y * width * branchThickness);
            return new Vector2(Mathf.Max(wood.x, moving.x), Mathf.Min(wood.y, moving.y));
        }

        public float GetHorizontalDelta(float from, float to)
        {
            float delta = to - from;
            return player.screenWrapping ? Mathf.Repeat(delta + player.horizontalLimit, player.horizontalLimit * 2f) - player.horizontalLimit : delta;
        }

        float ChooseHorizontalPosition(Vector2 previous, float minX, float maxX, float reach)
        {
            int preferred = random.NextDouble() < horizontalDirectionPersistence ? horizontalDirection : -horizontalDirection;
            if (environment != null && random.NextDouble() > horizontalDirectionPersistence)
                preferred = random.NextDouble() < rightBranchChance ? 1 : -1;
            // Intersect reachable intervals, including neighboring copies of the wrap
            // domain. Fall back to a smaller offset only if the requested one cannot fit.
            for (int relaxed = 0; relaxed < 2; relaxed++)
            {
                float minimum = relaxed == 0 ? Mathf.Min(minimumHorizontalOffset, reach) : 0f;
                for (int side = 0; side < 2; side++)
                {
                    int direction = side == 0 ? preferred : -preferred;
                    float a = previous.x + direction * minimum;
                    float b = previous.x + direction * reach;
                    float lower = Mathf.Min(a, b), upper = Mathf.Max(a, b);
                    float period = player.horizontalLimit * 2f;
                    int copies = player.screenWrapping ? 1 : 0;
                    float total = 0f, selected = 0f;
                    bool found = false;
                    for (int image = -copies; image <= copies; image++)
                    {
                        float lo = Mathf.Max(lower, minX + image * period);
                        float hi = Mathf.Min(upper, maxX + image * period);
                        if (lo > hi) continue;
                        float weight = Mathf.Max(0.00001f, hi - lo);
                        total += weight;
                        if (!found || random.NextDouble() < weight / total)
                        {
                            selected = RandomRange(lo, hi);
                            if (environment != null)
                            {
                                // Prefer shallow sockets where the reachable interval meets the outer bark.
                                float depth = RandomRange(0f, Mathf.Abs(attachmentOverlap.y - attachmentOverlap.x));
                                float target = direction > 0 ? maxX - depth : minX + depth;
                                selected = Mathf.Lerp(selected, Mathf.Clamp(target + image * period, lo, hi), 0.65f);
                            }
                            selected -= image * period;
                        }
                        found = true;
                    }
                    if (!found) continue;
                    horizontalDirection = direction;
                    return selected;
                }
            }
            // Zero steering capacity or contradictory settings: preserve a landing point.
            return Mathf.Clamp(previous.x, minX, maxX);
        }

        PlatformKind ChoosePlatformKind()
        {
            if (Profile != null)
            {
                var stage = Profile.AtScore(EnemyProgressionScore);
                var weights = stage?.Platforms(Profile) ?? Vector3.zero;
                if (GameplayStage.Total(weights) > 0) return (PlatformKind)GameplayStage.Pick(weights, contentRandom);
                return (PlatformKind)Profile.FallbackPlatform(stage);
            }
            int score = EnemyProgressionScore;
            float staticWeight = score >= staticPlatformMinimumScore ? Mathf.Max(0f, staticPlatformWeight) : 0f;
            float movingWeight = score >= movingPlatformMinimumScore ? Mathf.Max(0f, movingPlatformWeight) : 0f;
            float breakableWeight = score >= breakablePlatformMinimumScore ? Mathf.Max(0f, breakablePlatformWeight) : 0f;
            float total = staticWeight + movingWeight + breakableWeight;
            if (total <= 0f) return PlatformKind.Static;
            float choice = (float)contentRandom.NextDouble() * total;
            if (choice < staticWeight) return PlatformKind.Static;
            return choice < staticWeight + movingWeight ? PlatformKind.Moving : PlatformKind.Breakable;
        }

        float GapForHorizontalOffset(float offset)
        {
            float speed = Mathf.Max(0f, player.moveSpeed - Mathf.Abs(player.windStrength));
            if (speed <= 0f) return player.JumpHeight * jumpHeightSafety;
            float airtime = 2f * player.moveSpeed / Mathf.Max(0.1f, player.acceleration) +
                offset / Mathf.Max(0.01f, speed * horizontalReachSafety);
            airtime = Mathf.Max(player.bounceSpeed / player.Gravity, airtime);
            return Mathf.Max(0.05f, player.bounceSpeed * airtime - 0.5f * player.Gravity * airtime * airtime);
        }

        float HorizontalReach(float verticalGap)
        {
            float landingTime = (player.bounceSpeed + Mathf.Sqrt(Mathf.Max(0f,
                player.bounceSpeed * player.bounceSpeed - 2f * player.Gravity * verticalGap))) / player.Gravity;
            float controllableSpeed = Mathf.Max(0f, player.moveSpeed - Mathf.Abs(player.windStrength));
            float travel = controllableSpeed * Mathf.Max(0f,
                landingTime - 2f * player.moveSpeed / Mathf.Max(0.1f, player.acceleration)) * horizontalReachSafety;
            return Mathf.Max(0f, travel);
        }

        void SpawnExtras(GameObject branch)
        {
            ProceduralPlatformsGenerated++;
            // Leave the first few jumps safe. Extras share the branch's lifetime.
            if (branch.transform.position.y < (Profile != null ? Profile.advanced.firstEncounterHeight : 4f)) return;
            int index = TotalSpawned - 1;
            if ((lastPowerupIndex < 0 || index - lastPowerupIndex > (Profile != null ? Profile.powerups.clearBranchesBetweenPickups : 1)) &&
                TrySpawnPowerup(branch, EnemyProgressionScore))
            {
                lastPowerupIndex = index;
                return;
            }
            EnemyPlatformsEvaluated++;
            double chance = contentRandom.NextDouble();
            if (lastEnemyIndex >= 0 && index - lastEnemyIndex <= (Profile != null ? Profile.enemies.clearBranchesBetweenEnemies : 1)) return;
            Vector3 weights;
            float enemyProb;
            if (Profile != null)
            {
                var stage = Profile.AtScore(EnemyProgressionScore);
                if (stage == null || !Profile.enemies.spawn) return;
                weights = stage.Enemies(Profile);
                enemyProb = Mathf.Clamp01(stage.enemyChance);
            }
            else
            {
                var stage = CurrentEnemyStage;
                if (stage == null) return;
                weights = new Vector3(stage.staticWeight, stage.movingWeight, stage.shootingWeight);
                enemyProb = Mathf.Clamp01(stage.enemyChance);
            }
            if (!AllowDiagnosticShooterOverride)
                CurrentBiomeSnapshot.ApplyNaturalShooterFilter(branch.transform.position.y, weights, enemyProb, out weights, out enemyProb);
            if (chance >= enemyProb) return;
            EnemyChancePasses++;
            SpawnEnemy(branch, weights);
#if UNITY_EDITOR
            if (showEnemyDifficultyDebug)
                Debug.Log($"[Enemy Difficulty] slot={TotalSpawned - 1} score={EnemyProgressionScore} weights={weights} generated={StaticEnemiesGenerated}/{MovingEnemiesGenerated}/{ShootingEnemiesGenerated} skipped placement={EnemyPlacementSkips} safety={EnemySafetySkips} weights={EnemyWeightSkips}", branch);
#endif
        }

        void SpawnExtrasForSlot(GameObject branch, int index, in PlannedPlatformSlot slot)
        {
            ProceduralPlatformsGenerated++;
            if (branch.transform.position.y < (Profile != null ? Profile.advanced.firstEncounterHeight : 4f)) return;
            if (slot.requestedEncounter == PatternEncounterPreference.None) return;

            var stage = Profile != null ? Profile.AtScore(EnemyProgressionScore) : null;
            bool isMovingBranch = slot.kind == PlannedPlatformKind.Moving;

            if (slot.allowPowerup &&
                (lastPowerupIndex < 0 || index - lastPowerupIndex > (Profile != null ? Profile.powerups.clearBranchesBetweenPickups : 1)))
            {
                bool spawnedPickup = false;
                if (slot.requestedEncounter == PatternEncounterPreference.Spring ||
                    slot.requestedEncounter == PatternEncounterPreference.Freeze ||
                    slot.requestedEncounter == PatternEncounterPreference.Rocket ||
                    slot.requestedEncounter == PatternEncounterPreference.AnyPickup)
                {
                    spawnedPickup = TrySpawnRequestedPowerup(branch, stage, slot.requestedEncounter, isMovingBranch);
                }
                else if (stage != null)
                {
                    Vector3 weights = slot.powerupWeightsOverride.sqrMagnitude > 0f
                        ? slot.powerupWeightsOverride : stage.Pickups(Profile);
                    float rate = stage.PickupRate(weights, isMovingBranch, out var eligible);
                    if (slot.powerupChanceOverride >= 0f && stage.pickupChance > 0f)
                        rate = Mathf.Clamp01(rate * (slot.powerupChanceOverride / stage.pickupChance));
                    if (springPowerupSprite == null) eligible.x = 0;
                    if (freezePowerupSprite == null) eligible.y = 0;
                    if (rocketPowerupSprite == null) eligible.z = 0;
                    if (GameplayStage.Total(eligible) > 0 && contentRandom.NextDouble() < rate)
                        spawnedPickup = SpawnPowerup(branch, (ClimbPowerup)GameplayStage.Pick(eligible, contentRandom));
                }

                if (spawnedPickup)
                {
                    lastPowerupIndex = index;
                    return;
                }
            }

            if (!slot.allowEnemy || slot.enemyFreeLandingRequired) return;
            EnemyPlatformsEvaluated++;
            double chance = contentRandom.NextDouble();
            int enemySpacing = slot.encounterSpacingOverride >= 0
                ? slot.encounterSpacingOverride
                : (Profile != null ? Profile.enemies.clearBranchesBetweenEnemies : 1);
            if (lastEnemyIndex >= 0 && index - lastEnemyIndex <= enemySpacing) return;
            if (stage == null || !Profile.enemies.spawn) return;

            float enemyProb = slot.enemyChanceOverride >= 0f ? slot.enemyChanceOverride : Mathf.Clamp01(stage.enemyChance);
            Vector3 eWeights = slot.enemyWeightsOverride.sqrMagnitude > 0f ? slot.enemyWeightsOverride : stage.Enemies(Profile);
            if (slot.requestedEncounter == PatternEncounterPreference.StaticEnemy)
                eWeights = new Vector3(eWeights.x, 0f, 0f);
            else if (slot.requestedEncounter == PatternEncounterPreference.MovingEnemy)
                eWeights = new Vector3(0f, eWeights.y, 0f);
            else if (slot.requestedEncounter == PatternEncounterPreference.ShootingEnemy)
                eWeights = new Vector3(0f, 0f, eWeights.z);

            if (!AllowDiagnosticShooterOverride)
                CurrentBiomeSnapshot.ApplyNaturalShooterFilter(branch.transform.position.y, eWeights, enemyProb, out eWeights, out enemyProb);

            if (chance >= enemyProb) return;

            EnemyChancePasses++;
            SpawnEnemy(branch, eWeights, slot.preferredEnemyNormalizedX);
        }

        bool TrySpawnRequestedPowerup(GameObject branch, GameplayStage stage, PatternEncounterPreference pref, bool movingBranch)
        {
            if (Profile == null || !Profile.powerups.spawn || stage == null) return false;
            Vector3 eligible = stage.Pickups(Profile);
            if (movingBranch) eligible.x = 0f;
            if (springPowerupSprite == null) eligible.x = 0f;
            if (freezePowerupSprite == null) eligible.y = 0f;
            if (rocketPowerupSprite == null) eligible.z = 0f;
            if (GameplayStage.Total(eligible) <= 0f) return false;

            if (pref == PatternEncounterPreference.Spring && eligible.x > 0f) return SpawnPowerup(branch, ClimbPowerup.Spring);
            if (pref == PatternEncounterPreference.Freeze && eligible.y > 0f) return SpawnPowerup(branch, ClimbPowerup.Freeze);
            if (pref == PatternEncounterPreference.Rocket && eligible.z > 0f) return SpawnPowerup(branch, ClimbPowerup.Rocket);
            return SpawnPowerup(branch, (ClimbPowerup)GameplayStage.Pick(eligible, contentRandom));
        }

        void SpawnEnemy(GameObject branch, Vector3 weights, float preferredNormalizedX = -1f)
        {
            // Validate the common supporting space before choosing among eligible stage weights.
            var platform = branch.GetComponent<BoxCollider2D>();
            if (platform == null || platform.size.x <= 0f || platform.size.y <= 0f || branch.GetComponentInChildren<PlatformEnemy>() != null)
            { EnemyPlacementSkips++; return; }

            var fairness = Profile != null ? Profile.platforms.breakableFairness : plannerContext.breakableFairness;
            if (fairness != null && fairness.enabled && !AllowDiagnosticShooterOverride &&
                fairness.GetTierForScore(EnemyProgressionScore) == BreakableFairnessTier.StrictEarly &&
                !fairness.allowEarlyBreakableEnemies &&
                branch.GetComponent<PlatformerBreakablePlatform>() != null)
            {
                EnemySafetySkips++;
                return;
            }

            float branchY = branch.transform.position.y;
            bool diagnosticOverride = AllowDiagnosticShooterOverride;
            var biomeSnap = CurrentBiomeSnapshot;
            bool shooterEligible = diagnosticOverride || biomeSnap.IsShooterNaturallyEligible(branchY, out _);

            float staticWeight = staticEnemyPrefab != null ? Mathf.Max(0f, weights.x) : 0f;
            float movingWeight = movingEnemyPrefab != null ? Mathf.Max(0f, weights.y) : 0f;
            float requestedShooting = shootingEnemyPrefab != null && enemyProjectilePrefab != null ? Mathf.Max(0f, weights.z) : 0f;
            float shootingWeight = shooterEligible ? requestedShooting : 0f;
            if (!shooterEligible && requestedShooting > 0f)
                ShootersBlockedByBiome++;

            float total = staticWeight + movingWeight + shootingWeight;
            if (total <= 0f) { EnemyWeightSkips++; return; }
            double choice = enemyRandom.NextDouble() * total;
            var type = choice < staticWeight ? PlatformEnemyType.Static : choice < staticWeight + movingWeight ? PlatformEnemyType.Moving : PlatformEnemyType.Shooting;
            if (type == PlatformEnemyType.Shooting && !diagnosticOverride && FirstNaturalShooterScore < 0 &&
                branch.GetComponent<PlatformerBreakablePlatform>() != null)
            {
                EnemySafetySkips++;
                return;
            }
            int index = TotalSpawned - 1;
            if (type != PlatformEnemyType.Static && lastLethalPlatformIndex >= 0 &&
                index - lastLethalPlatformIndex <= Mathf.Max(0, minimumSafePlatformsBetweenLethalEnemies))
            { EnemySafetySkips++; return; }
            float nextEstimateY = hasPendingPosition ? pendingPosition.y : branch.transform.position.y + MaximumGenerationGap;
            if (!TryPlaceEnemy(branch, type, lastPosition, lastHorizontalTravel, lastVerticalTravel, nextEstimateY, preferredNormalizedX))
            { EnemyPlacementSkips++; return; }
            lastEnemyIndex = index;
            if (type != PlatformEnemyType.Static) lastLethalPlatformIndex = index;
            if (type == PlatformEnemyType.Static) StaticEnemiesGenerated++;
            else if (type == PlatformEnemyType.Moving) MovingEnemiesGenerated++;
            else
            {
                ShootingEnemiesGenerated++;
                if (!diagnosticOverride)
                {
                    NaturalShootersGenerated++;
                    if (biomeSnap.requireSkyForShooters && branchY < biomeSnap.shooterUnlockY)
                        EarlyShooterViolations++;
                    if (FirstNaturalShooterScore < 0)
                    {
                        FirstNaturalShooterScore = CurrentRunScore;
                        float startY = gameManager != null ? gameManager.StartingPosition.y : 0f;
                        FirstNaturalShooterAltitude = branchY - startY;
                        FirstNaturalShooterBiome = biomeSnap.GetBiome(branchY);
                    }
                }
            }
        }

        bool TryPlaceEnemy(GameObject branch, PlatformEnemyType type, Vector2 arrivalPosition,
            float arrivalTravelX, float arrivalTravelY, float nextY, float preferredNormalizedX = -1f)
        {
            var platform = branch.GetComponent<BoxCollider2D>();
            bool moving = type == PlatformEnemyType.Moving;
            var prefab = moving ? movingEnemyPrefab : type == PlatformEnemyType.Shooting ? shootingEnemyPrefab : staticEnemyPrefab;
            if (prefab == null || (type == PlatformEnemyType.Shooting &&
                (enemyProjectilePrefab == null || prefab.GetComponent<PlatformEnemyShooter>() == null))) return false;
            var enemyShape = prefab.GetComponent<BoxCollider2D>();
            float halfWidth = enemyShape.size.x * Mathf.Abs(prefab.transform.lossyScale.x) * 0.5f;
            float halfHeight = enemyShape.size.y * Mathf.Abs(prefab.transform.lossyScale.y) * 0.5f;
            Vector2 center = branch.transform.TransformPoint(platform.offset);
            float platformHalfWidth = platform.size.x * Mathf.Abs(branch.transform.lossyScale.x) * 0.5f;
            float platformHalfHeight = platform.size.y * Mathf.Abs(branch.transform.lossyScale.y) * 0.5f;
            if (halfWidth > platformHalfWidth || halfWidth > player.horizontalLimit) return false;
            float left = Mathf.Max(center.x - platformHalfWidth + halfWidth, -player.horizontalLimit + halfWidth);
            float right = Mathf.Min(center.x + platformHalfWidth - halfWidth, player.horizontalLimit - halfWidth);
            if (left > right) return false;
            var axis = enemyRandom.NextDouble() < enemyHorizontalMovementChance ? PlatformerMovementAxis.Horizontal : PlatformerMovementAxis.Vertical;
            // Preserve a full player-width landing strip throughout the entire sweep.
            // Put the obstacle on the far side of the arrival, leaving the near side free.
            float playerWidth = player.GetComponent<BoxCollider2D>().size.x * Mathf.Abs(player.transform.lossyScale.x);
            float available = platformHalfWidth * 2f - halfWidth * 2f - playerWidth - 0.15f;
            if (available < 0f) return false;
            float horizontal = moving && axis == PlatformerMovementAxis.Horizontal ? Mathf.Min(enemyHorizontalTravelRange, available) : 0f;
            var mover = branch.GetComponent<PlatformerMovingPlatform>();
            float sweepY = mover != null && mover.axis == PlatformerMovementAxis.Vertical ? mover.TravelDistance : 0f;
            float sweepX = mover != null && mover.axis == PlatformerMovementAxis.Horizontal ? mover.TravelDistance : 0f;
            float verticalRoom = nextY - center.y - sweepY - VerticalTravelLimit * 0.5f - platformHalfHeight * 2f - halfHeight * 2f - minimumPlatformClearance;
            float vertical = moving && axis == PlatformerMovementAxis.Vertical ? Mathf.Min(enemyVerticalTravelRange, Mathf.Max(0f, verticalRoom)) : 0f;
            if (moving && (axis == PlatformerMovementAxis.Horizontal ? horizontal : vertical) <= 0.01f) return false;
            // Calculate the valid spawn interval, including enemy movement.
            float halfSweep = horizontal * 0.5f;
            float minX = left + halfSweep;
            float maxX = right - halfSweep;

            if (minX > maxX) return false;

            // Preserve a reachable landing area on either side.
            float playerHalfWidth = playerWidth * 0.5f;

            float leftLandingX = center.x - platformHalfWidth
                + playerHalfWidth + 0.05f;

            float rightLandingX = center.x + platformHalfWidth
                - playerHalfWidth - 0.05f;

            float separation = halfWidth + halfSweep
                + playerHalfWidth + 0.1f;

            // Valid enemy placement ranges.
            float leftEnemyMax = Mathf.Min(
                maxX, rightLandingX - separation
            );

            float rightEnemyMin = Mathf.Max(
                minX, leftLandingX + separation
            );

            // Check whether the player can reach the remaining landing area.
            float dy = center.y - arrivalPosition.y
                + arrivalTravelY + sweepY;

            float reach = HorizontalReach(dy)
                - arrivalTravelX - sweepX;

            bool canPlaceLeft =
                minX <= leftEnemyMax &&
                Mathf.Abs(GetHorizontalDelta(
                    arrivalPosition.x, rightLandingX
                )) <= reach;

            bool canPlaceRight =
                rightEnemyMin <= maxX &&
                Mathf.Abs(GetHorizontalDelta(
                    arrivalPosition.x, leftLandingX
                )) <= reach;

            if (!canPlaceLeft && !canPlaceRight)
                return false;

            // Randomly select a valid side and position (or honor pattern's varied normalized X).
            float x;
            float tX = preferredNormalizedX >= 0f ? Mathf.Clamp01(preferredNormalizedX) : (float)enemyRandom.NextDouble();

            if (canPlaceLeft &&
                (!canPlaceRight || (preferredNormalizedX >= 0f ? preferredNormalizedX < 0.5f : enemyRandom.NextDouble() < 0.5)))
            {
                x = Mathf.Lerp(
                    minX,
                    leftEnemyMax,
                    tX
                );
            }
            else
            {
                x = Mathf.Lerp(
                    rightEnemyMin,
                    maxX,
                    tX
                );
            }
            var enemy = Instantiate(prefab);
            enemy.transform.position = new Vector3(x, center.y + platformHalfHeight + halfHeight, 0f);
            enemy.transform.SetParent(branch.transform, true);
            enemy.name = type + " enemy";
            if (moving) enemy.ConfigureMoving(axis, enemyMovementSpeed, horizontal, vertical, enemyStompBounceStrength, movingEnemyKillScore);
            else if (type == PlatformEnemyType.Shooting)
            {
                enemy.ConfigureShooting(
                    shootingEnemyStompBounce,
                    shootingEnemyKillScore
                );

                var shooter = enemy.GetComponent<PlatformEnemyShooter>();

                if (Profile != null)
                    shooter.anticipation = Profile.enemies.anticipation;

                shooter.Configure(
                    enemyProjectilePrefab,
                    enemyFireInterval,
                    enemyProjectileSpeed,
                    enemyProjectileLifetime,
                    enemyProjectileSize,
                    enemyShootingRange
                ); 
            }
            else
            {
                enemy.Configure(horizontalKnockback, verticalKnockback, enemyKnockbackCooldown, enemySteeringSuppression);
                enemy.killScoreReward = staticEnemyKillScore;
                enemy.stompBounceStrength = enemyStompBounceStrength;
            }
            AttachBranchExtra(branch.transform, enemy, null);
            EnemySpawned?.Invoke(enemy);
            return true;
        }

        bool TrySpawnNaturalStableAlternative(
            Vector2 prevAnchor,
            Vector2 breakablePos,
            Vector2 nextPos,
            float width,
            float range,
            float clearance)
        {
            float altY = breakablePos.y + 0.15f;
            float sideSign = breakablePos.x >= prevAnchor.x ? -1f : 1f;
            float altWidth = Mathf.Max(plannerContext.MinimumBranchWidth, width * 0.92f);
            float candX = Mathf.Clamp(prevAnchor.x + sideSign * Mathf.Min(1.9f, range * 0.65f), -range, range);
            if (Mathf.Abs(candX - breakablePos.x) < altWidth * 0.95f) return false;
            float dyDown = altY - prevAnchor.y;
            float dyUp = nextPos.y - altY;
            if (dyDown < MinimumGenerationGap || dyDown > MaximumGenerationGap * 0.94f) return false;
            if (dyUp < MinimumGenerationGap || dyUp > MaximumGenerationGap * 0.94f) return false;

            var altPos = new Vector2(candX, altY);
            var env = PatternReachability.ComputeSweptEnvelope(plannerContext, altPos, altWidth, PlannedPlatformKind.Static, default, default, 0f);
            env.Expand(2f * clearance + 0.15f);
            if (Blocked(env)) return false;

            var altBranch = Instantiate(platformPrefab, altPos, Quaternion.identity, transform);
            if (environment != null)
            {
                var s = altBranch.GetComponent<BoxCollider2D>();
                s.size = new Vector2(altWidth / Mathf.Abs(altBranch.transform.lossyScale.x), s.size.y);
            }
            int idx = TotalSpawned++;
            altBranch.name = "Static Alternative Branch " + idx;
            ApplyPlatformSprite(altBranch, normalPlatformSprite);
            RegisterLiveBranch(altBranch.transform, null, null, idx, string.Empty, PatternArchetype.Recovery, 0, 0, 0, true);
            BreakableStableAlternativesAdded++;
            BreakableFairnessCorrections++;
            return true;
        }

        SpriteRenderer ApplyPlatformSprite(GameObject branch, Sprite sprite, bool moving = false, bool isBreakable = false)
        {
            var renderer = branch.GetComponentInChildren<SpriteRenderer>(true);
            if (renderer == null || sprite == null || renderer.transform == branch.transform) return null;

            renderer.color = isBreakable ? new Color(0.95f, 0.85f, 0.70f, 1f) : Color.white;
            var collider = branch.GetComponent<BoxCollider2D>();
            var scale = branch.transform.lossyScale;
            bool sliding = moving && branch.GetComponent<PlatformerMovingPlatform>().axis == PlatformerMovementAxis.Horizontal;
            // The import pivot marks the landing line and the visible art spans one sprite unit.
            // Counter the thin collider transform so the art retains its proportions.
            renderer.transform.localPosition = collider.offset + Vector2.up * collider.size.y * 0.5f;
            renderer.transform.localScale = new Vector3(collider.size.x,
                collider.size.x * Mathf.Abs(scale.x / scale.y) * (environment != null && !sliding ? branchThickness : 1f), 1f);
            renderer.sprite = sprite;
            if (environment != null)
            {
                var socket = moving ? movingRoot : branchRoot;
                var edges = SocketEdges(branch.transform.position.y, collider.size.x * Mathf.Abs(scale.x));
                bool extendsRight = branch.transform.position.x >= (edges.x + edges.y) * 0.5f;
                renderer.flipX = extendsRight == (socket.x > 0);
                Vector3 root = MovingBranchSocket.ArtRoot(renderer, socket);
                var actualEdges = environment.trunk.Edges(root.y);
                // A horizontal slider can cross the trunk. A socket tied to its spawn-side
                // root would run through the landing art on the opposite side.
                if (!sliding && (moving || root.x < actualEdges.x || root.x > actualEdges.y))
                    branch.AddComponent<MovingBranchSocket>().Initialize(environment, renderer, socket);
            }
            return renderer;
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            bool drawEnv = environment != null && environment.showGenerationGizmos;
            if (!drawEnv && !showPatternGizmos) return;
            foreach (var branch in Platforms)
            {
                if (branch == null) continue;
                var surface = branch.GetComponent<BoxCollider2D>();
                var art = branch.GetComponentInChildren<SpriteRenderer>();
                var mover = branch.GetComponent<PlatformerMovingPlatform>();
                if (art == null) continue;
                if (drawEnv)
                {
                    Gizmos.color = Color.yellow;
                    Gizmos.DrawSphere(MovingBranchSocket.ArtRoot(art, mover != null ? movingRoot : branchRoot), 0.06f);
                }
                Gizmos.color = branch.name.Contains("[") ? new Color(0.4f, 0.95f, 0.6f) : Color.green;
                var bounds = surface.bounds;
                Gizmos.DrawLine(new Vector3(bounds.min.x, bounds.max.y), new Vector3(bounds.max.x, bounds.max.y));
                if (mover == null) continue;
                Gizmos.color = Color.cyan;
                Vector3 sweep = mover.axis == PlatformerMovementAxis.Horizontal ? Vector3.right : Vector3.up;
                Gizmos.DrawWireCube(mover.PathCenter, bounds.size + sweep * mover.ActualTravelRange);
            }
            if (showPatternGizmos && plannedQueue.Count > 0)
            {
                Gizmos.color = new Color(1f, 0.8f, 0.25f, 0.85f);
                foreach (var q in plannedQueue)
                    Gizmos.DrawWireCube(q.sweptEnvelope.center, q.sweptEnvelope.size);
            }
        }
#endif

        bool TrySpawnPowerup(GameObject branch, int score)
        {
            if (Profile != null)
            {
                var stage = Profile.AtScore(EnemyProgressionScore);
                if (stage == null) return false;
                var weights = stage.Pickups(Profile);
                float rate = stage.PickupRate(weights, branch.GetComponent<PlatformerMovingPlatform>() != null, out var eligible);
                if (springPowerupSprite == null) eligible.x = 0;
                if (freezePowerupSprite == null) eligible.y = 0;
                if (rocketPowerupSprite == null) eligible.z = 0;
                if (GameplayStage.Total(eligible) <= 0 || contentRandom.NextDouble() >= rate) return false;
                return SpawnPowerup(branch, (ClimbPowerup)GameplayStage.Pick(eligible, contentRandom));
            }
            if (score < 500) return false;
            float spring = branch.GetComponent<PlatformerMovingPlatform>() == null ? springChance : 0f;
            float freeze = score >= 1000 ? freezeChance : 0f;
            float rocket = score >= 3000 ? rocketChance : 0f;
            float total = spring + freeze + rocket;
            if (contentRandom.NextDouble() >= Mathf.Min(powerupSpawnChance, total)) return false;
            double pick = contentRandom.NextDouble() * total;
            return SpawnPowerup(branch, pick < spring ? ClimbPowerup.Spring :
                pick < spring + freeze ? ClimbPowerup.Freeze : ClimbPowerup.Rocket);
        }

        bool SpawnPowerup(GameObject branch, ClimbPowerup kind)
        {
            bool spring = kind == ClimbPowerup.Spring;
            Sprite sprite = spring ? springPowerupSprite : kind == ClimbPowerup.Freeze ? freezePowerupSprite : rocketPowerupSprite;
            if (sprite == null || (spring && branch.GetComponent<PlatformerMovingPlatform>() != null)) return false;
            var surface = branch.GetComponent<BoxCollider2D>();
            Vector3 top = branch.transform.TransformPoint(surface.offset + Vector2.up * surface.size.y * 0.5f);
            // The opaque artwork spans one world unit inside a padded, 1.4-unit sprite.
            const float size = 0.64f;
            var pickup = new GameObject(kind.ToString());
            pickup.transform.position = top + Vector3.up * (spring ? size * 0.5f : 0.7f);
            pickup.transform.localScale = Vector3.one * size;
            pickup.transform.SetParent(branch.transform, true);
            var art = pickup.AddComponent<SpriteRenderer>();
            var branchArt = branch.GetComponentInChildren<SpriteRenderer>();
            art.sharedMaterial = branchArt.sharedMaterial;
            art.sortingLayerID = branchArt.sortingLayerID;
            art.sortingOrder = branchArt.sortingOrder + 3;
            art.sprite = sprite;
            pickup.AddComponent<BoxCollider2D>().size = new Vector2(0.94f, 0.98f);
            var leafPickup = pickup.AddComponent<LeafPowerup>();
            leafPickup.Configure(kind, this, sprite);
            AttachBranchExtra(branch.transform, null, leafPickup);
            PowerupSpawned?.Invoke(leafPickup);
            return true;
        }

        internal void ActivateFreeze(Sprite sprite)
        {
            FreezeRemaining = Mathf.Max(0.1f, freezeDuration);
            Vector2 freezePosition = player.Body != null ? player.Body.position : (Vector2)player.transform.position;
            player.ShowFreeze(sprite);
            ClimbAudioEvents.RaiseFreezeStart(freezePosition, freezeRadius);
            player.Feedback?.FreezeStart(freezeRadius);
            player.NotifyFreezeActivated(freezePosition);
            FreezeActivated?.Invoke(ClimbPowerup.Freeze, freezePosition);
            // Resolve existing threats in the pickup callback. Later arrivals check the
            // same aura during their own physics steps, including newly spawned threats.
            GetComponentsInChildren(false, freezeTargets);
            foreach (var enemy in freezeTargets) TryFreezeEnemy(enemy);
            freezeTargets.Clear();
            GetComponentsInChildren(false, freezeShots);
            foreach (var shot in freezeShots)
                if (FreezeIntercepts(shot.Body.position, Vector2.zero)) shot.Despawn();
            freezeShots.Clear();
        }

        internal void TickFreeze()
        {
            if (FreezeRemaining <= 0f || !IsRunning)
            {
                return;
            }

            FreezeRemaining = Mathf.Max(0f, FreezeRemaining - Time.fixedDeltaTime);

            if (FreezeRemaining <= 0f)
            {
                EndFreeze(true);
            }
        }

        internal void TryFreezeEnemy(PlatformEnemy enemy)
        {
            if (FreezeRemaining <= 0f || enemy.IsFrozen || !enemy.IsAlive) return;
            Vector2 nearest = enemy.CurrentPhysicsBounds.ClosestPoint(player.Body.position);
            if ((nearest - player.Body.position).sqrMagnitude > freezeRadius * freezeRadius) return;
            frozenEnemies.Add(enemy);
            enemy.SetFrozen(true);
        }

        internal bool FreezeIntercepts(Vector2 shotPosition, Vector2 travel)
        {
            if (FreezeRemaining <= 0f) return false;
            Vector2 toPlayer = player.Body.position - shotPosition;
            float t = travel.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(toPlayer, travel) / travel.sqrMagnitude) : 0f;
            return (toPlayer - travel * t).sqrMagnitude <= freezeRadius * freezeRadius;
        }

        internal void ForgetFrozenEnemy(PlatformEnemy enemy) => frozenEnemies.Remove(enemy);

        void EndFreeze(bool notifyExpiration)
        {
            FreezeRemaining = 0f;

            foreach (PlatformEnemy enemy in frozenEnemies)
            {
                if (enemy != null)
                {
                    enemy.SetFrozen(false);
                }
            }

            frozenEnemies.Clear();

            if (player != null)
            {
                player.HideFreeze();
            }

            if (notifyExpiration)
            {
                ClimbAudioEvents.RaiseFreezeEnd();
            }
        }

        // Use the ordinary spawn and fit paths while paused, bypassing only the encounter rolls.
        internal bool DebugSpawn(ClimbPowerup? pickup, PlatformEnemyType enemyType)
        {
            if (gameManager == null || !gameManager.IsPaused || !gameManager.DebugControlsAvailable) return false;
            if (Profile != null && (pickup.HasValue
                ? !Profile.powerups.spawn || ((int)Profile.powerups.enabledTypes & (1 << (int)pickup.Value)) == 0
                : !Profile.enemies.spawn || ((int)Profile.enemies.enabledTypes & (1 << (int)enemyType)) == 0)) return false;
            var candidates = new List<Transform>();
            Vector2 origin = player.Body.position;
            foreach (var branch in Platforms)
            {
                if (branch == null || !branch.GetComponent<BoxCollider2D>().isActiveAndEnabled ||
                    branch.GetComponentInChildren<LeafPowerup>() != null || branch.GetComponentInChildren<PlatformEnemy>() != null) continue;
                float above = branch.position.y - origin.y;
                if (above >= 0.1f && above < viewCamera.orthographicSize) candidates.Add(branch);
            }
            candidates.Sort((a, b) => a.position.y.CompareTo(b.position.y));
            foreach (var branch in candidates)
            {
                if (pickup.HasValue)
                {
                    if (SpawnPowerup(branch.gameObject, pickup.Value)) return true;
                    continue;
                }
                float nextY = branch.position.y + MaximumGenerationGap;
                foreach (var other in Platforms)
                    if (other != null && other.position.y > branch.position.y)
                        nextY = Mathf.Min(other.position.y, nextY);
                if (TryPlaceEnemy(branch.gameObject, enemyType, origin, 0f, 0f, nextY)) return true;
            }
            return false;
        }

        internal void EndEncounters()
        {
            EndFreeze(false);
            IsRunning = false;
            GetComponentsInChildren(false, freezeShots);
            for (int i = 0; i < freezeShots.Count; i++)
                if (freezeShots[i] != null) freezeShots[i].Despawn();
            freezeShots.Clear();
            GetComponentsInChildren(false, freezeTargets);
            for (int i = 0; i < freezeTargets.Count; i++)
            {
                var enemy = freezeTargets[i];
                if (enemy == null) continue;
                enemy.gameObject.SetActive(false);
                Destroy(enemy.gameObject);
            }
            freezeTargets.Clear();
            GetComponentsInChildren(false, cleanupPickups);
            for (int i = 0; i < cleanupPickups.Count; i++)
            {
                var pickup = cleanupPickups[i];
                if (pickup == null) continue;
                pickup.gameObject.SetActive(false);
                Destroy(pickup.gameObject);
            }
            cleanupPickups.Clear();
        }

        internal GameObject SpawnDiagnosticBranch(
            Vector2 position,
            float width,
            PlannedPlatformKind kind,
            PlatformerMovementAxis axis = PlatformerMovementAxis.Horizontal,
            float moveSpeed = 0f,
            float halfTravel = 0f,
            MovingReachability mode = MovingReachability.TimingBased)
        {
            var branch = Instantiate(platformPrefab, position, Quaternion.identity, transform);
            var surface = branch.GetComponent<BoxCollider2D>();
            if (surface != null)
                surface.size = new Vector2(width / Mathf.Abs(branch.transform.lossyScale.x), surface.size.y);
            int index = TotalSpawned++;
            branch.name = $"Diagnostic {kind} Branch {index}";
            PlatformerMovingPlatform mover = null;
            PlatformerBreakablePlatform breakable = null;
            if (kind == PlannedPlatformKind.Moving)
            {
                mover = branch.AddComponent<PlatformerMovingPlatform>();
                mover.Configure(axis, moveSpeed, halfTravel, player.horizontalLimit, mode,
                    2f * player.bounceSpeed / player.Gravity, halfTravel * 2f, moveSpeed);
                ApplyPlatformSprite(branch, movingPlatformSprite, true);
            }
            else if (kind == PlannedPlatformKind.Breakable)
            {
                var visual = ApplyPlatformSprite(branch, weakPlatformSprite);
                breakable = branch.AddComponent<PlatformerBreakablePlatform>();
                breakable.breakDelay = platformBreakDelay;
                breakable.SetBrokenVisual(visual, brokenPlatformSprite);
            }
            else
            {
                ApplyPlatformSprite(branch, normalPlatformSprite);
            }
            RegisterLiveBranch(branch.transform, mover, breakable, index);
            lastPosition = position;
            return branch;
        }

        internal PlatformEnemy SpawnDiagnosticEnemy(GameObject branch, PlatformEnemyType type, float normalizedX = 0.5f, PlatformerMovementAxis axis = PlatformerMovementAxis.Horizontal, float range = 0.6f, float speed = 0.6f, float fireInterval = 2f)
        {
            if (branch == null) return null;
            var prefab = type == PlatformEnemyType.Moving ? movingEnemyPrefab : type == PlatformEnemyType.Shooting ? shootingEnemyPrefab : staticEnemyPrefab;
            if (prefab == null) return null;
            var platform = branch.GetComponent<BoxCollider2D>();
            var enemyShape = prefab.GetComponent<BoxCollider2D>();
            float halfW = enemyShape.size.x * Mathf.Abs(prefab.transform.lossyScale.x) * 0.5f;
            float halfH = enemyShape.size.y * Mathf.Abs(prefab.transform.lossyScale.y) * 0.5f;
            float platHalfW = platform.size.x * Mathf.Abs(branch.transform.lossyScale.x) * 0.5f;
            float platHalfH = platform.size.y * Mathf.Abs(branch.transform.lossyScale.y) * 0.5f;
            Vector2 center = branch.transform.TransformPoint(platform.offset);
            float x = Mathf.Lerp(center.x - platHalfW + halfW + 0.05f, center.x + platHalfW - halfW - 0.05f, Mathf.Clamp01(normalizedX));
            var enemy = Instantiate(prefab);
            enemy.transform.position = new Vector3(x, center.y + platHalfH + halfH, 0f);
            enemy.transform.SetParent(branch.transform, true);
            if (type == PlatformEnemyType.Moving)
                enemy.ConfigureMoving(axis, speed, axis == PlatformerMovementAxis.Horizontal ? range : 0f, axis == PlatformerMovementAxis.Vertical ? range : 0f, enemyStompBounceStrength, movingEnemyKillScore);
            else if (type == PlatformEnemyType.Shooting)
            {
                enemy.ConfigureShooting(shootingEnemyStompBounce, shootingEnemyKillScore);
                var shooter = enemy.GetComponent<PlatformEnemyShooter>();
                if (shooter != null)
                {
                    shooter.anticipation = 0.45f;
                    shooter.Configure(enemyProjectilePrefab, fireInterval, enemyProjectileSpeed, enemyProjectileLifetime, enemyProjectileSize, enemyShootingRange);
                }
            }
            else
            {
                enemy.Configure(horizontalKnockback, verticalKnockback, enemyKnockbackCooldown, enemySteeringSuppression);
                enemy.killScoreReward = staticEnemyKillScore;
                enemy.stompBounceStrength = enemyStompBounceStrength;
            }
            AttachBranchExtra(branch.transform, enemy, null);
            EnemySpawned?.Invoke(enemy);
            return enemy;
        }

        internal bool SpawnDiagnosticPowerup(GameObject branch, ClimbPowerup kind)
        {
            if (branch == null) return false;
            return SpawnPowerup(branch, kind);
        }

        float RandomRange(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
    }
}
