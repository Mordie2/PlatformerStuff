using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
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
        [SerializeField] Sprite springPowerupSprite;
        [SerializeField] Sprite freezePowerupSprite;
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
        [SerializeField] Sprite normalPlatformSprite;
        [SerializeField] Sprite movingPlatformSprite;
        [SerializeField] Sprite weakPlatformSprite;
        [SerializeField] Sprite brokenPlatformSprite;
        [Range(0.2f, 0.9f)] public float jumpHeightSafety = 0.88f;
        [Range(0.2f, 0.9f), Tooltip("Preferred minimum spacing as a fraction of normal jump height; safety checks can reduce it.")]
        public float minimumJumpHeightFraction = 0.72f;
        [Range(0.2f, 0.9f)] public float horizontalReachSafety = 0.85f;
        [Min(0.05f), Tooltip("Minimum empty vertical space between platform travel envelopes.")]
        public float minimumPlatformClearance = 0.2f;

        public readonly List<Transform> Platforms = new List<Transform>();
        public int TotalSpawned { get; private set; }
        public int TotalRemoved { get; private set; }
        enum PlatformKind { Static, Moving, Breakable }
        Vector2 lastPosition;
        Vector2 pendingPosition;
        bool hasPendingPosition;
        float lastHorizontalTravel;
        float lastVerticalTravel;
        int horizontalDirection = 1;
        public int CurrentRunScore => gameManager != null ? gameManager.Score : 0;
        System.Random random, contentRandom, enemyRandom;

        public bool IsRunning { get; private set; }
        Transform templates;
        bool initialized;

        public void Initialize()
        {
            if (initialized) return;
            initialized = true;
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
                Platforms.Add(branch.transform);
                if (branch.transform.position.y >= lastPosition.y) lastPosition = branch.transform.position;
            }
            if (Platforms.Count == 0) lastPosition = new Vector2(0f, player.transform.position.y - 0.8f);
            hasPendingPosition = false;
            lastHorizontalTravel = lastVerticalTravel = 0f;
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
            EndFreeze();
            IsRunning = false;
            foreach (var branch in Platforms)
            {
                if (branch == null) continue;
                branch.gameObject.SetActive(false);
                Destroy(branch.gameObject);
            }
            Platforms.Clear();
            OverlapRejections = PlacementAdjustments = MovingFallbacks = 0;
            TotalSpawned = TotalRemoved = 0;
            highestEnemyProgressionScore = 0; lastLethalPlatformIndex = -1;
            lastEnemyIndex = lastPowerupIndex = -2;
            ProceduralPlatformsGenerated = EnemyPlatformsEvaluated = EnemyChancePasses = StaticEnemiesGenerated = MovingEnemiesGenerated = ShootingEnemiesGenerated = 0;
            EnemyPlacementSkips = EnemySafetySkips = EnemyWeightSkips = 0;
        }

        void Update()
        {
            if (!IsRunning || !player.IsAlive) return;
            GenerateAhead();
            float cutoff = player.HighestY - platformCleanupDistance;
            for (int i = Platforms.Count - 1; i >= 0; i--)
            {
                var branch = Platforms[i];
                // Broken branches are removed from the list without reusing their slots.
                // A mover stays until even its highest possible top is below cutoff.
                if (branch != null)
                {
                    var mover = branch.GetComponent<PlatformerMovingPlatform>();
                    float upperY = mover != null ? mover.UpperY : branch.position.y;
                    if (upperY >= cutoff) continue;
                    branch.gameObject.SetActive(false);
                    Destroy(branch.gameObject);
                }
                Platforms.RemoveAt(i);
                TotalRemoved++;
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
            if (Profile != null && (!Profile.platforms.generate || Profile.platforms.enabledTypes == PlatformTypes.None)) return;
            float maxGap = MaximumGenerationGap;
            float targetHeight = Mathf.Max(player.transform.position.y + Mathf.Max(generationDistanceAhead, platformsAhead * maxGap),
                viewCamera.transform.position.y + viewCamera.orthographicSize + maxGap);
            targetHeight = Mathf.Max(targetHeight, minimumHeight);
            var prefabShape = platformPrefab.GetComponent<BoxCollider2D>();
            float halfWidth = prefabShape.size.x * Mathf.Abs(platformPrefab.transform.lossyScale.x) * 0.5f;
            float range = Mathf.Max(0f, Mathf.Min(horizontalSpawnRange, player.horizontalLimit - halfWidth));
            for (int batch = 0; lastPosition.y < targetHeight && batch < 128; batch++)
            {
                // Positions are type-independent. One lookahead position reserves room
                // for the next branch's sweep without inserting or moving any rows.
                if (!hasPendingPosition) pendingPosition = CalculateNextPosition(lastPosition, range);
                var position = pendingPosition;
                if (!(position.y > lastPosition.y)) return;
                var nextPosition = CalculateNextPosition(position, range);
                hasPendingPosition = true;
                pendingPosition = nextPosition;
                var kind = ChoosePlatformKind();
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
                        nextPosition = PositionAtGap(position, range, nextY - position.y);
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
                    if (!Blocked(swept) && !swept.Intersects(next))
                    {
                        next.Expand(2f * clearance);
                        if (!Blocked(next))
                        {
                            if (attempt > 0 && !fallback) PlacementAdjustments++;
                            break;
                        }
                    }
                    OverlapRejections++;
                    if (fallback)
                    {
                        // Retry this uncommitted row on the next generation tick.
                        pendingPosition = firstPosition;
                        return;
                    }
                }
                pendingPosition = nextPosition;
                var branch = Instantiate(platformPrefab, position, Quaternion.identity, transform);
                if (environment != null)
                {
                    var surface = branch.GetComponent<BoxCollider2D>();
                    surface.size = new Vector2(width / Mathf.Abs(branch.transform.lossyScale.x), surface.size.y);
                }
                int index = TotalSpawned++;
                branch.name = kind + " Branch " + index;
                if (kind == PlatformKind.Moving)
                {
                    float distance = axis == PlatformerMovementAxis.Horizontal ? horizontalTravel : verticalTravel;
                    var mover = branch.AddComponent<PlatformerMovingPlatform>();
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
                    var visual = ApplyPlatformSprite(branch, weakPlatformSprite);
                    var breakable = branch.AddComponent<PlatformerBreakablePlatform>();
                    breakable.breakDelay = platformBreakDelay;
                    breakable.SetBrokenVisual(visual, brokenPlatformSprite);
                }
                else ApplyPlatformSprite(branch, normalPlatformSprite);
                Platforms.Add(branch.transform);
                SpawnExtras(branch);
                if (showGenerationDebug)
                    Debug.Log($"[TreeClimb Generation] index={index} rejected={OverlapRejections} adjusted={PlacementAdjustments} fallback={MovingFallbacks} type={kind} spawn=({position.x:F3}, {position.y:F3}) deltaY={position.y - lastPosition.y:F3}", branch);
                lastPosition = position;
                lastHorizontalTravel = horizontalTravel;
                lastVerticalTravel = verticalTravel;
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
            foreach (var branch in Platforms)
            {
                if (branch == null) continue;
                var shape = branch.GetComponent<BoxCollider2D>();
                if (!shape.isActiveAndEnabled) continue;
                Vector3 center = branch.TransformPoint(shape.offset);
                Vector3 horizontal = branch.TransformVector(Vector3.right * shape.size.x);
                Vector3 vertical = branch.TransformVector(Vector3.up * shape.size.y);
                Vector2 size = new Vector2(Mathf.Abs(horizontal.x) + Mathf.Abs(vertical.x), Mathf.Abs(horizontal.y) + Mathf.Abs(vertical.y));
                if (branch.TryGetComponent<PlatformerMovingPlatform>(out var mover))
                {
                    center += (Vector3)mover.PathCenter - branch.position;
                    size += (mover.axis == PlatformerMovementAxis.Horizontal ? Vector2.right : Vector2.up) * mover.ActualTravelRange;
                }
                center.z = 0f;
                if (candidate.Intersects(new Bounds(center, size))) return true;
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
            if (Profile != null)
            {
                var stage = Profile.AtScore(EnemyProgressionScore);
                if (stage == null || !Profile.enemies.spawn || chance >= Mathf.Clamp01(stage.enemyChance)) return;
                weights = stage.Enemies(Profile);
            }
            else
            {
                var stage = CurrentEnemyStage;
                if (stage == null || chance >= Mathf.Clamp01(stage.enemyChance)) return;
                weights = new Vector3(stage.staticWeight, stage.movingWeight, stage.shootingWeight);
            }
            EnemyChancePasses++;
            SpawnEnemy(branch, weights);
#if UNITY_EDITOR
            if (showEnemyDifficultyDebug)
                Debug.Log($"[Enemy Difficulty] slot={TotalSpawned - 1} score={EnemyProgressionScore} weights={weights} generated={StaticEnemiesGenerated}/{MovingEnemiesGenerated}/{ShootingEnemiesGenerated} skipped placement={EnemyPlacementSkips} safety={EnemySafetySkips} weights={EnemyWeightSkips}", branch);
#endif
        }

        void SpawnEnemy(GameObject branch, Vector3 weights)
        {
            // Validate the common supporting space before choosing among eligible stage weights.
            var platform = branch.GetComponent<BoxCollider2D>();
            if (platform == null || platform.size.x <= 0f || platform.size.y <= 0f || branch.GetComponentInChildren<PlatformEnemy>() != null)
            { EnemyPlacementSkips++; return; }
            float staticWeight = staticEnemyPrefab != null ? Mathf.Max(0f, weights.x) : 0f;
            float movingWeight = movingEnemyPrefab != null ? Mathf.Max(0f, weights.y) : 0f;
            float shootingWeight = shootingEnemyPrefab != null && enemyProjectilePrefab != null ? Mathf.Max(0f, weights.z) : 0f;
            float total = staticWeight + movingWeight + shootingWeight;
            if (total <= 0f) { EnemyWeightSkips++; return; }
            double choice = enemyRandom.NextDouble() * total;
            var type = choice < staticWeight ? PlatformEnemyType.Static : choice < staticWeight + movingWeight ? PlatformEnemyType.Moving : PlatformEnemyType.Shooting;
            int index = TotalSpawned - 1;
            if (type != PlatformEnemyType.Static && lastLethalPlatformIndex >= 0 &&
                index - lastLethalPlatformIndex <= Mathf.Max(0, minimumSafePlatformsBetweenLethalEnemies))
            { EnemySafetySkips++; return; }
            if (!TryPlaceEnemy(branch, type, lastPosition, lastHorizontalTravel, lastVerticalTravel, pendingPosition.y))
            { EnemyPlacementSkips++; return; }
            lastEnemyIndex = index;
            if (type != PlatformEnemyType.Static) lastLethalPlatformIndex = index;
            if (type == PlatformEnemyType.Static) StaticEnemiesGenerated++;
            else if (type == PlatformEnemyType.Moving) MovingEnemiesGenerated++;
            else ShootingEnemiesGenerated++;
        }

        bool TryPlaceEnemy(GameObject branch, PlatformEnemyType type, Vector2 arrivalPosition,
            float arrivalTravelX, float arrivalTravelY, float nextY)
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

            // Randomly select a valid side and position.
            float x;

            if (canPlaceLeft &&
                (!canPlaceRight || enemyRandom.NextDouble() < 0.5))
            {
                x = Mathf.Lerp(
                    minX,
                    leftEnemyMax,
                    (float)enemyRandom.NextDouble()
                );
            }
            else
            {
                x = Mathf.Lerp(
                    rightEnemyMin,
                    maxX,
                    (float)enemyRandom.NextDouble()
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
            return true;
        }

        SpriteRenderer ApplyPlatformSprite(GameObject branch, Sprite sprite, bool moving = false)
        {
            var renderer = branch.GetComponentInChildren<SpriteRenderer>(true);
            if (renderer == null || sprite == null || renderer.transform == branch.transform) return null;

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
            if (environment == null || !environment.showGenerationGizmos) return;
            foreach (var branch in Platforms)
            {
                if (branch == null) continue;
                var surface = branch.GetComponent<BoxCollider2D>();
                var art = branch.GetComponentInChildren<SpriteRenderer>();
                var mover = branch.GetComponent<PlatformerMovingPlatform>();
                if (art == null) continue;
                Gizmos.color = Color.yellow;
                Gizmos.DrawSphere(MovingBranchSocket.ArtRoot(art, mover != null ? movingRoot : branchRoot), 0.06f);
                Gizmos.color = Color.green;
                var bounds = surface.bounds;
                Gizmos.DrawLine(new Vector3(bounds.min.x, bounds.max.y), new Vector3(bounds.max.x, bounds.max.y));
                if (mover == null) continue;
                Gizmos.color = Color.cyan;
                Vector3 sweep = mover.axis == PlatformerMovementAxis.Horizontal ? Vector3.right : Vector3.up;
                Gizmos.DrawWireCube(mover.PathCenter, bounds.size + sweep * mover.ActualTravelRange);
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
            pickup.AddComponent<LeafPowerup>().Configure(kind, this, sprite);
            return true;
        }

        internal void ActivateFreeze(Sprite sprite)
        {
            FreezeRemaining = Mathf.Max(0.1f, freezeDuration);
            player.ShowFreeze(sprite);
            player.Feedback?.FreezeStart(freezeRadius);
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
            if (FreezeRemaining <= 0f || !IsRunning) return;
            FreezeRemaining = Mathf.Max(0f, FreezeRemaining - Time.fixedDeltaTime);
            if (FreezeRemaining <= 0f) EndFreeze();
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

        void EndFreeze()
        {
            FreezeRemaining = 0f;
            foreach (var enemy in frozenEnemies)
                if (enemy != null) enemy.SetFrozen(false);
            frozenEnemies.Clear();
            if (player != null) player.HideFreeze();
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
            EndFreeze();
            IsRunning = false;
            foreach (var shot in GetComponentsInChildren<EnemyProjectile>()) shot.Despawn();
            foreach (var enemy in GetComponentsInChildren<PlatformEnemy>())
            {
                enemy.gameObject.SetActive(false);
                Destroy(enemy.gameObject);
            }
            foreach (var pickup in GetComponentsInChildren<LeafPowerup>())
            {
                pickup.gameObject.SetActive(false);
                Destroy(pickup.gameObject);
            }
        }

        float RandomRange(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
    }
}
