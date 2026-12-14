using System;
using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    public enum PatternArchetype
    {
        Recovery = 0,
        Staircase = 1,
        Zigzag = 2,
        VerticalLadder = 3,
        PrecisionClimb = 4,
        BreakableRush = 5,
        HorizontalMovingChallenge = 6,
        VerticalMovingChallenge = 7,
        EnemyGauntlet = 8,
        ShootingCorridor = 9,
        PowerupAssisted = 10,
        MixedChallenge = 11,
        BranchingRiskReward = 12,
        Custom = 13
    }

    [Flags]
    public enum PatternCategory
    {
        None = 0,
        Recovery = 1 << 0,
        Navigation = 1 << 1,
        Precision = 1 << 2,
        Platforming = 1 << 3,
        Moving = 1 << 4,
        Combat = 1 << 5,
        Powerup = 1 << 6,
        Mixed = 1 << 7,
        Branching = 1 << 8,
        Custom = 1 << 9,
        All = ~0
    }

    public enum PatternDirectionPreference
    {
        Auto = 0,
        Right = 1,
        Left = 2,
        Alternate = 3,
        AwayFromCenter = 4,
        TowardCenter = 5
    }

    public enum PatternAxisPreference
    {
        StageDefault = 0,
        Horizontal = 1,
        Vertical = 2,
        Alternating = 3
    }

    public enum PatternFallbackMode
    {
        RelaxThenOrdinary = 0,
        ShortenIfValid = 1,
        AbortToOrdinary = 2
    }

    public enum PatternSlotRequirement
    {
        Any = 0,
        Static = 1,
        Moving = 2,
        Breakable = 3,
        SafeStatic = 4
    }

    public enum PatternEncounterPreference
    {
        Default = 0,
        None = 1,
        AnyEnemy = 2,
        StaticEnemy = 3,
        MovingEnemy = 4,
        ShootingEnemy = 5,
        AnyPickup = 6,
        Spring = 7,
        Freeze = 8,
        Rocket = 9
    }

    public enum StageTransitionPolicy
    {
        FinishActivePattern = 0,
        AdaptToNewStage = 1
    }

    public enum PatternPresetKind
    {
        PatternsDisabled = 0,
        Beginner = 1,
        Balanced = 2,
        Challenging = 3,
        StressTest = 4
    }

    [Serializable]
    public sealed class CustomPatternStep
    {
        [Tooltip("Requested horizontal offset relative to previous platform center (world units). Mirrored when pattern mirrors.")]
        public float relativeHorizontalOffset = 1.6f;

        [Tooltip("Requested vertical gap above previous platform (world units). Clamped to safe jump reachability.")]
        [Min(0.4f)] public float relativeVerticalOffset = 1.8f;

        [Tooltip("Branch width multiplier applied to stage/profile baseline.")]
        [Range(0.5f, 1.8f)] public float widthMultiplier = 1f;

        [Tooltip("Random horizontal variation around the requested offset (world units).")]
        [Min(0f)] public float horizontalJitter = 0.25f;

        [Tooltip("Random vertical variation around the requested offset (world units).")]
        [Min(0f)] public float verticalJitter = 0.15f;

        public PatternSlotRequirement platformRequirement = PatternSlotRequirement.Any;
        public PatternAxisPreference movementAxis = PatternAxisPreference.StageDefault;
        public PatternEncounterPreference encounterPreference = PatternEncounterPreference.Default;
    }

    [Serializable]
    public sealed class PatternWeightOverride
    {
        public string patternId;
        [Min(0f)] public float weightMultiplier = 1f;
    }

    [Serializable]
    public sealed class StagePatternSettings
    {
        [Tooltip("When enabled, this stage overrides the global pacing curve for pattern start rate, recovery rate, and constraints.")]
        public bool overridePatternSettings;

        [Range(0f, 1f), Tooltip("Base chance to start an eligible pattern when ordinary cooldown has elapsed.")]
        public float patternStartChance = 0.15f;

        [Range(0f, 1f), Tooltip("Relative bias toward choosing a Recovery pattern when scheduling.")]
        public float recoveryPreference = 0.5f;

        [Tooltip("Allowed pattern categories in this difficulty stage.")]
        public PatternCategory allowedCategories = PatternCategory.All;

        [Range(0f, 1f), Tooltip("Maximum pattern challenge intensity allowed in this stage.")]
        public float maxChallengeIntensity = 1f;

        [Range(0.5f, 2f), Tooltip("Scales pattern sequence lengths within their min/max bounds.")]
        public float lengthScale = 1f;

        [Range(0.5f, 1.5f), Tooltip("Scales geometric displacement/spacing modifiers in this stage.")]
        public float geometryScale = 1f;

        public List<PatternWeightOverride> patternWeightOverrides = new List<PatternWeightOverride>();

        public float GetWeightMultiplier(string patternId)
        {
            if (patternWeightOverrides == null || string.IsNullOrEmpty(patternId)) return 1f;
            for (int i = 0; i < patternWeightOverrides.Count; i++)
            {
                var item = patternWeightOverrides[i];
                if (item != null && string.Equals(item.patternId, patternId, StringComparison.Ordinal))
                    return Mathf.Max(0f, item.weightMultiplier);
            }
            return 1f;
        }
    }

    [Serializable]
    public sealed class PatternDefinition
    {
        [Header("General")]
        public string id = "pattern";
        public string displayName = "New Pattern";
        [TextArea(2, 4)] public string description = "";
        public PatternArchetype archetype = PatternArchetype.Custom;
        public PatternCategory category = PatternCategory.Custom;
        public bool enabled = true;
        [Min(0)] public int minimumScore;
        [Min(0), Tooltip("0 means no upper score limit.")] public int maximumScore;
        [Min(0f), Tooltip("Relative selection weight among eligible patterns.")] public float weight = 10f;
        [Range(2, 12)] public int minLength = 3;
        [Range(2, 12)] public int maxLength = 6;
        [Range(0f, 1f), Tooltip("0 = gentle recovery, 1 = peak challenge.")] public float challengeIntensity = 0.4f;
        [Min(0), Tooltip("Minimum number of other patterns before this pattern can repeat.")] public int cooldownPatterns = 2;
        [Tooltip("If true, the Encounter Director schedules a recovery or ordinary breather afterward.")]
        public bool requiresRecoveryAfter;
        [Tooltip("Experimental patterns require explicit global opt-in.")]
        public bool experimental;

        [Header("Geometry")]
        [Tooltip("Min/max multiplier applied to the active stage vertical spacing.")]
        public Vector2 verticalSpacingMultiplier = new Vector2(0.95f, 1.05f);
        public bool useVerticalSpacingOverride;
        public Vector2 verticalSpacingOverride = new Vector2(1.8f, 2.2f);

        [Tooltip("Min/max multiplier applied to horizontal step displacement.")]
        public Vector2 horizontalOffsetMultiplier = new Vector2(0.9f, 1.15f);
        public bool useHorizontalOffsetOverride;
        public Vector2 horizontalOffsetOverride = new Vector2(1.4f, 2.4f);

        [Tooltip("Min/max multiplier applied to base branch width.")]
        public Vector2 branchWidthMultiplier = new Vector2(1f, 1f);
        public bool useBranchWidthOverride;
        public Vector2 branchWidthOverride = new Vector2(2.4f, 2.85f);

        public PatternDirectionPreference directionPreference = PatternDirectionPreference.Auto;
        [Range(0f, 1f)] public float directionPersistence = 0.7f;
        public bool alternateDirection;
        [Range(0f, 1f)] public float geometricJitter = 0.25f;
        [Min(0.8f)] public float minBranchWidth = 1.25f;
        [Min(1f)] public float maxBranchWidth = 4.2f;

        [Header("Platform")]
        public PlatformTypes allowedPlatforms = PlatformTypes.All;
        [Tooltip("Relative preference multiplier for (Static, Moving, Breakable).")]
        public Vector3 platformWeightBias = Vector3.one;
        public bool safeEntrance = true;
        public bool safeExit = true;
        public PatternAxisPreference movementAxisPreference = PatternAxisPreference.StageDefault;
        [Range(0.4f, 2f)] public float movementSpeedMultiplier = 1f;
        [Range(0.4f, 2f)] public float movementTravelMultiplier = 1f;
        [Min(0)] public int minMovingPlatforms;
        [Range(1, 6)] public int maxConsecutiveBreakables = 3;

        [Header("Encounter")]
        [Range(0f, 3f)] public float enemyChanceMultiplier = 1f;
        [Tooltip("Relative preference multiplier for (Static, Moving, Shooting).")]
        public Vector3 enemyTypeBias = Vector3.one;
        [Range(0f, 3f)] public float powerupChanceMultiplier = 1f;
        [Tooltip("Relative preference multiplier for (Spring, Freeze, Rocket).")]
        public Vector3 powerupTypeBias = Vector3.one;
        [Tooltip("-1 uses the profile's default clearBranchesBetweenEnemies.")]
        public int encounterSpacingOverride = -1;
        public bool enemyFreeEntrance = true;
        public bool enemyFreeExit;
        public bool guaranteeEncounter;
        public PatternEncounterPreference guaranteedEncounter = PatternEncounterPreference.Default;
        [Range(0, 6)] public int maxConsecutiveHazardous = 2;

        [Header("Advanced")]
        public bool allowMirroring = true;
        public bool randomizeOrientation = true;
        [Range(0f, 1f), Tooltip("How strongly high scores tighten/intensify this pattern within safe limits.")]
        public float difficultyScaling = 0.35f;
        [Tooltip("Optional list of pattern IDs allowed immediately before this pattern (empty = any).")]
        public List<string> allowedPredecessorIds = new List<string>();
        [Tooltip("Optional list of pattern IDs allowed immediately after this pattern (empty = any).")]
        public List<string> allowedSuccessorIds = new List<string>();
        [Range(1, 16)] public int retryBudget = 6;
        public PatternFallbackMode fallbackMode = PatternFallbackMode.RelaxThenOrdinary;

        [Header("Custom Sequence & Experimental Branching")]
        public List<CustomPatternStep> customSteps = new List<CustomPatternStep>();
        [Range(1, 4)] public int branchingOptionalSlots = 2;
        public PatternEncounterPreference branchingRewardPreference = PatternEncounterPreference.AnyPickup;

        public PatternDefinition Clone(string newId)
        {
            var copy = JsonUtility.FromJson<PatternDefinition>(JsonUtility.ToJson(this));
            copy.id = newId;
            return copy;
        }

        public bool AllowsPredecessor(string previousPatternId)
        {
            if (allowedPredecessorIds == null || allowedPredecessorIds.Count == 0 || string.IsNullOrEmpty(previousPatternId))
                return true;
            for (int i = 0; i < allowedPredecessorIds.Count; i++)
                if (string.Equals(allowedPredecessorIds[i], previousPatternId, StringComparison.Ordinal))
                    return true;
            return false;
        }

        public bool AllowsSuccessor(string nextPatternId)
        {
            if (allowedSuccessorIds == null || allowedSuccessorIds.Count == 0 || string.IsNullOrEmpty(nextPatternId))
                return true;
            for (int i = 0; i < allowedSuccessorIds.Count; i++)
                if (string.Equals(allowedSuccessorIds[i], nextPatternId, StringComparison.Ordinal))
                    return true;
            return false;
        }
    }

    [Serializable]
    public sealed class PatternsTuning
    {
        [Tooltip("Master enable for procedural pattern sequences. When off, TreeClimb uses pure ordinary generation.")]
        public bool enabled;

        [HideInInspector] public bool initialized;

        [Range(0f, 2f), Tooltip("Global multiplier applied to stage pattern start probabilities.")]
        public float frequencyMultiplier = 1f;

        [Min(0), Tooltip("Minimum number of ordinary platforms generated between consecutive patterns.")]
        public int minimumOrdinaryInterval = 2;

        [Range(1, 12), Tooltip("Recent pattern history size tracked to prevent immediate repetition.")]
        public int repetitionHistorySize = 4;

        [Range(1, 8), Tooltip("Maximum consecutive high-intensity patterns before scheduling recovery or ordinary pacing.")]
        public int maxConsecutiveChallengingPatterns = 2;

        [Range(0.1f, 1f), Tooltip("Challenge intensity threshold above which a pattern counts as challenging.")]
        public float challengingIntensityThreshold = 0.6f;

        [Range(0f, 3f), Tooltip("Global multiplier for recovery pattern selection weighting.")]
        public float recoveryFrequencyMultiplier = 1f;

        [Range(1, 16), Tooltip("Fallback retry budget when a pattern does not override it.")]
        public int defaultRetryBudget = 6;

        [Range(0.25f, 10f), Tooltip("Soft per-frame planning time budget (ms). Exceeding it falls back to ordinary generation.")]
        public float planningBudgetMs = 2.5f;

        [Min(0), Tooltip("Score threshold above which patterns can receive extra length to keep 50k-200k+ runs engaging.")]
        public int highScoreLengthBonusStart = 50000;

        [Range(0, 4)] public int highScoreMaxExtraLength = 2;

        [Tooltip("How active patterns behave if the player crosses a difficulty-stage boundary mid-sequence.")]
        public StageTransitionPolicy stageTransitionPolicy = StageTransitionPolicy.FinishActivePattern;

        [Tooltip("Experimental: enables occasional branching risk/reward side routes.")]
        public bool enableExperimentalBranching;

        [Tooltip("Experimental (Practice only): gently biases recovery after close calls. Disabled by default to keep ranked high scores fair.")]
        public bool enableExperimentalSkillAssist;

        public List<PatternDefinition> definitions = new List<PatternDefinition>();

        public void EnsureInitialized()
        {
            if (initialized && definitions != null && definitions.Count > 0) return;
            definitions = PatternPresets.CreateDefaultLibrary();
            initialized = true;
        }

        public PatternDefinition FindById(string id)
        {
            if (definitions == null || string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < definitions.Count; i++)
            {
                var d = definitions[i];
                if (d != null && string.Equals(d.id, id, StringComparison.Ordinal))
                    return d;
            }
            return null;
        }
    }

    public static class PatternPresets
    {
        public static List<PatternDefinition> CreateDefaultLibrary()
        {
            return new List<PatternDefinition>
            {
                CreateDefaultDefinition(PatternArchetype.Recovery),
                CreateDefaultDefinition(PatternArchetype.Staircase),
                CreateDefaultDefinition(PatternArchetype.VerticalLadder),
                CreateDefaultDefinition(PatternArchetype.Zigzag),
                CreateDefaultDefinition(PatternArchetype.BreakableRush),
                CreateDefaultDefinition(PatternArchetype.PrecisionClimb),
                CreateDefaultDefinition(PatternArchetype.HorizontalMovingChallenge),
                CreateDefaultDefinition(PatternArchetype.VerticalMovingChallenge),
                CreateDefaultDefinition(PatternArchetype.EnemyGauntlet),
                CreateDefaultDefinition(PatternArchetype.ShootingCorridor),
                CreateDefaultDefinition(PatternArchetype.PowerupAssisted),
                CreateDefaultDefinition(PatternArchetype.MixedChallenge),
                CreateDefaultDefinition(PatternArchetype.BranchingRiskReward)
            };
        }

        public static PatternDefinition CreateDefaultDefinition(PatternArchetype archetype)
        {
            switch (archetype)
            {
                case PatternArchetype.Recovery:
                    return new PatternDefinition
                    {
                        id = "recovery",
                        displayName = "Recovery Section",
                        description = "Forgiving breather with denser vertical spacing, wider static branches, low enemy pressure, and a modest pickup boost.",
                        archetype = PatternArchetype.Recovery,
                        category = PatternCategory.Recovery,
                        enabled = true,
                        minimumScore = 0,
                        weight = 18f,
                        minLength = 3,
                        maxLength = 6,
                        challengeIntensity = 0.1f,
                        cooldownPatterns = 1,
                        verticalSpacingMultiplier = new Vector2(0.80f, 0.90f),
                        horizontalOffsetMultiplier = new Vector2(0.65f, 0.90f),
                        branchWidthMultiplier = new Vector2(1.10f, 1.20f),
                        directionPersistence = 0.55f,
                        geometricJitter = 0.25f,
                        allowedPlatforms = PlatformTypes.Static,
                        platformWeightBias = new Vector3(1f, 0f, 0f),
                        enemyChanceMultiplier = 0.25f,
                        powerupChanceMultiplier = 1.15f,
                        powerupTypeBias = new Vector3(1.25f, 0.9f, 0.7f),
                        enemyFreeEntrance = true,
                        enemyFreeExit = true,
                        maxConsecutiveHazardous = 0,
                        difficultyScaling = 0.35f,
                        retryBudget = 6
                    };

                case PatternArchetype.Staircase:
                    return new PatternDefinition
                    {
                        id = "staircase",
                        displayName = "Staircase",
                        description = "Sustained lateral progression in one direction with randomized step amplitude and clean wrap/edge reversals.",
                        archetype = PatternArchetype.Staircase,
                        category = PatternCategory.Navigation,
                        enabled = true,
                        minimumScore = 1000,
                        weight = 20f,
                        minLength = 3,
                        maxLength = 6,
                        challengeIntensity = 0.35f,
                        cooldownPatterns = 2,
                        verticalSpacingMultiplier = new Vector2(0.92f, 1.04f),
                        horizontalOffsetMultiplier = new Vector2(0.95f, 1.20f),
                        branchWidthMultiplier = new Vector2(0.95f, 1.05f),
                        directionPreference = PatternDirectionPreference.Auto,
                        directionPersistence = 0.95f,
                        alternateDirection = false,
                        geometricJitter = 0.30f,
                        allowedPlatforms = PlatformTypes.Static | PlatformTypes.Breakable,
                        platformWeightBias = new Vector3(1.2f, 0f, 0.6f),
                        enemyChanceMultiplier = 0.75f,
                        powerupChanceMultiplier = 0.9f,
                        enemyFreeEntrance = true,
                        maxConsecutiveHazardous = 1,
                        difficultyScaling = 0.3f,
                        retryBudget = 6
                    };

                case PatternArchetype.VerticalLadder:
                    return new PatternDefinition
                    {
                        id = "vertical_ladder",
                        displayName = "Vertical Ladder",
                        description = "Compact trunk-attached column focusing on crisp vertical rhythm with subtle alternating horizontal offsets.",
                        archetype = PatternArchetype.VerticalLadder,
                        category = PatternCategory.Navigation,
                        enabled = true,
                        minimumScore = 1000,
                        weight = 15f,
                        minLength = 3,
                        maxLength = 6,
                        challengeIntensity = 0.30f,
                        cooldownPatterns = 2,
                        verticalSpacingMultiplier = new Vector2(0.90f, 1.05f),
                        horizontalOffsetMultiplier = new Vector2(0.30f, 0.55f),
                        branchWidthMultiplier = new Vector2(0.95f, 1.05f),
                        directionPreference = PatternDirectionPreference.Alternate,
                        directionPersistence = 0.15f,
                        alternateDirection = true,
                        geometricJitter = 0.25f,
                        allowedPlatforms = PlatformTypes.Static | PlatformTypes.Breakable,
                        platformWeightBias = new Vector3(1.3f, 0f, 0.5f),
                        enemyChanceMultiplier = 0.55f,
                        powerupChanceMultiplier = 0.85f,
                        enemyFreeEntrance = true,
                        maxConsecutiveHazardous = 1,
                        difficultyScaling = 0.4f,
                        retryBudget = 6
                    };

                case PatternArchetype.Zigzag:
                    return new PatternDefinition
                    {
                        id = "zigzag",
                        displayName = "Zigzag",
                        description = "Deliberate alternating horizontal steering reversals scaled to airtime and acceleration reachability.",
                        archetype = PatternArchetype.Zigzag,
                        category = PatternCategory.Navigation,
                        enabled = true,
                        minimumScore = 2500,
                        weight = 22f,
                        minLength = 4,
                        maxLength = 7,
                        challengeIntensity = 0.45f,
                        cooldownPatterns = 2,
                        verticalSpacingMultiplier = new Vector2(0.90f, 1.02f),
                        horizontalOffsetMultiplier = new Vector2(1.05f, 1.35f),
                        branchWidthMultiplier = new Vector2(0.95f, 1.05f),
                        directionPreference = PatternDirectionPreference.Alternate,
                        directionPersistence = 0.05f,
                        alternateDirection = true,
                        geometricJitter = 0.25f,
                        allowedPlatforms = PlatformTypes.Static | PlatformTypes.Breakable,
                        platformWeightBias = new Vector3(1.2f, 0f, 0.7f),
                        enemyChanceMultiplier = 0.65f,
                        powerupChanceMultiplier = 0.9f,
                        enemyFreeEntrance = true,
                        maxConsecutiveHazardous = 1,
                        difficultyScaling = 0.45f,
                        retryBudget = 6
                    };

                case PatternArchetype.BreakableRush:
                    return new PatternDefinition
                    {
                        id = "breakable_rush",
                        displayName = "Breakable Rush",
                        description = "High-momentum chain of breakable branches anchored by safe static entry, midpoint recovery, and exit.",
                        archetype = PatternArchetype.BreakableRush,
                        category = PatternCategory.Platforming,
                        enabled = true,
                        minimumScore = 5000,
                        weight = 15f,
                        minLength = 4,
                        maxLength = 7,
                        challengeIntensity = 0.55f,
                        cooldownPatterns = 2,
                        verticalSpacingMultiplier = new Vector2(0.88f, 1.00f),
                        horizontalOffsetMultiplier = new Vector2(0.85f, 1.12f),
                        branchWidthMultiplier = new Vector2(0.95f, 1.05f),
                        directionPersistence = 0.65f,
                        geometricJitter = 0.28f,
                        allowedPlatforms = PlatformTypes.Static | PlatformTypes.Breakable,
                        platformWeightBias = new Vector3(0.35f, 0f, 2.5f),
                        maxConsecutiveBreakables = 3,
                        enemyChanceMultiplier = 0.50f,
                        powerupChanceMultiplier = 1.05f,
                        enemyFreeEntrance = true,
                        enemyFreeExit = true,
                        maxConsecutiveHazardous = 1,
                        difficultyScaling = 0.35f,
                        retryBudget = 6
                    };

                case PatternArchetype.PrecisionClimb:
                    return new PatternDefinition
                    {
                        id = "precision_climb",
                        displayName = "Precision Climb",
                        description = "Narrower branches demanding accurate landings while preserving full normal-jump reachability and light hazard pressure.",
                        archetype = PatternArchetype.PrecisionClimb,
                        category = PatternCategory.Precision,
                        enabled = true,
                        minimumScore = 10000,
                        weight = 12f,
                        minLength = 3,
                        maxLength = 5,
                        challengeIntensity = 0.65f,
                        cooldownPatterns = 3,
                        requiresRecoveryAfter = true,
                        verticalSpacingMultiplier = new Vector2(0.95f, 1.05f),
                        horizontalOffsetMultiplier = new Vector2(1.00f, 1.25f),
                        branchWidthMultiplier = new Vector2(0.65f, 0.85f),
                        minBranchWidth = 1.35f,
                        directionPersistence = 0.50f,
                        geometricJitter = 0.22f,
                        allowedPlatforms = PlatformTypes.Static | PlatformTypes.Breakable,
                        platformWeightBias = new Vector3(1.5f, 0f, 0.4f),
                        enemyChanceMultiplier = 0.35f,
                        powerupChanceMultiplier = 0.85f,
                        enemyFreeEntrance = true,
                        enemyFreeExit = true,
                        maxConsecutiveHazardous = 1,
                        difficultyScaling = 0.30f,
                        retryBudget = 6
                    };

                case PatternArchetype.HorizontalMovingChallenge:
                    return new PatternDefinition
                    {
                        id = "horizontal_moving",
                        displayName = "Horizontal Moving Challenge",
                        description = "Coordinated horizontally moving platforms framed by safe entrance and exit anchors with preserved travel ranges.",
                        archetype = PatternArchetype.HorizontalMovingChallenge,
                        category = PatternCategory.Moving,
                        enabled = true,
                        minimumScore = 10000,
                        weight = 10f,
                        minLength = 3,
                        maxLength = 6,
                        challengeIntensity = 0.65f,
                        cooldownPatterns = 3,
                        verticalSpacingMultiplier = new Vector2(0.92f, 1.02f),
                        horizontalOffsetMultiplier = new Vector2(0.65f, 0.95f),
                        branchWidthMultiplier = new Vector2(0.95f, 1.08f),
                        directionPersistence = 0.5f,
                        geometricJitter = 0.2f,
                        allowedPlatforms = PlatformTypes.Static | PlatformTypes.Moving,
                        platformWeightBias = new Vector3(0.3f, 2.5f, 0f),
                        movementAxisPreference = PatternAxisPreference.Horizontal,
                        movementSpeedMultiplier = 1f,
                        movementTravelMultiplier = 1.15f,
                        minMovingPlatforms = 2,
                        enemyChanceMultiplier = 0.40f,
                        powerupChanceMultiplier = 0.85f,
                        enemyFreeEntrance = true,
                        enemyFreeExit = true,
                        maxConsecutiveHazardous = 1,
                        difficultyScaling = 0.35f,
                        retryBudget = 8
                    };

                case PatternArchetype.VerticalMovingChallenge:
                    return new PatternDefinition
                    {
                        id = "vertical_moving",
                        displayName = "Vertical Moving Challenge",
                        description = "Coordinated vertically moving branches with generous vertical headroom so travel sweeps stay meaningful and separated.",
                        archetype = PatternArchetype.VerticalMovingChallenge,
                        category = PatternCategory.Moving,
                        enabled = true,
                        minimumScore = 15000,
                        weight = 10f,
                        minLength = 3,
                        maxLength = 6,
                        challengeIntensity = 0.70f,
                        cooldownPatterns = 3,
                        verticalSpacingMultiplier = new Vector2(0.92f, 1.02f),
                        horizontalOffsetMultiplier = new Vector2(0.75f, 1.05f),
                        branchWidthMultiplier = new Vector2(0.95f, 1.08f),
                        directionPersistence = 0.55f,
                        geometricJitter = 0.2f,
                        allowedPlatforms = PlatformTypes.Static | PlatformTypes.Moving,
                        platformWeightBias = new Vector3(0.3f, 2.5f, 0f),
                        movementAxisPreference = PatternAxisPreference.Vertical,
                        movementSpeedMultiplier = 1f,
                        movementTravelMultiplier = 1.15f,
                        minMovingPlatforms = 2,
                        enemyChanceMultiplier = 0.35f,
                        powerupChanceMultiplier = 0.85f,
                        enemyFreeEntrance = true,
                        enemyFreeExit = true,
                        maxConsecutiveHazardous = 1,
                        difficultyScaling = 0.35f,
                        retryBudget = 8
                    };

                case PatternArchetype.EnemyGauntlet:
                    return new PatternDefinition
                    {
                        id = "enemy_gauntlet",
                        displayName = "Enemy Gauntlet",
                        description = "Wider combat branches with heightened enemy frequency, varied surface positions, and safe landing intervals.",
                        archetype = PatternArchetype.EnemyGauntlet,
                        category = PatternCategory.Combat,
                        enabled = true,
                        minimumScore = 20000,
                        weight = 12f,
                        minLength = 4,
                        maxLength = 8,
                        challengeIntensity = 0.78f,
                        cooldownPatterns = 3,
                        requiresRecoveryAfter = true,
                        verticalSpacingMultiplier = new Vector2(0.92f, 1.00f),
                        horizontalOffsetMultiplier = new Vector2(0.85f, 1.10f),
                        branchWidthMultiplier = new Vector2(1.08f, 1.18f),
                        directionPersistence = 0.6f,
                        geometricJitter = 0.25f,
                        allowedPlatforms = PlatformTypes.Static | PlatformTypes.Moving,
                        platformWeightBias = new Vector3(1.6f, 0.35f, 0f),
                        enemyChanceMultiplier = 1.65f,
                        enemyTypeBias = new Vector3(0.9f, 1.25f, 0.85f),
                        powerupChanceMultiplier = 1.0f,
                        enemyFreeEntrance = true,
                        enemyFreeExit = true,
                        maxConsecutiveHazardous = 2,
                        difficultyScaling = 0.45f,
                        retryBudget = 6
                    };

                case PatternArchetype.ShootingCorridor:
                    return new PatternDefinition
                    {
                        id = "shooting_corridor",
                        displayName = "Shooting Corridor",
                        description = "Spaced shooting enemies interleaved with safe breather landings for readable projectile anticipation and dodging.",
                        archetype = PatternArchetype.ShootingCorridor,
                        category = PatternCategory.Combat,
                        enabled = true,
                        minimumScore = 25000,
                        weight = 8f,
                        minLength = 4,
                        maxLength = 7,
                        challengeIntensity = 0.82f,
                        cooldownPatterns = 3,
                        requiresRecoveryAfter = true,
                        verticalSpacingMultiplier = new Vector2(0.94f, 1.04f),
                        horizontalOffsetMultiplier = new Vector2(0.90f, 1.18f),
                        branchWidthMultiplier = new Vector2(1.05f, 1.15f),
                        directionPersistence = 0.45f,
                        geometricJitter = 0.25f,
                        allowedPlatforms = PlatformTypes.Static,
                        platformWeightBias = new Vector3(1f, 0f, 0f),
                        enemyChanceMultiplier = 1.50f,
                        enemyTypeBias = new Vector3(0.4f, 0.5f, 2.4f),
                        powerupChanceMultiplier = 0.9f,
                        enemyFreeEntrance = true,
                        enemyFreeExit = true,
                        maxConsecutiveHazardous = 1,
                        difficultyScaling = 0.35f,
                        retryBudget = 6
                    };

                case PatternArchetype.PowerupAssisted:
                    return new PatternDefinition
                    {
                        id = "powerup_assisted",
                        displayName = "Powerup-Assisted Section",
                        description = "Places an eligible stage powerup ahead of a rewarding sequence while keeping the ordinary jump route 100% viable.",
                        archetype = PatternArchetype.PowerupAssisted,
                        category = PatternCategory.Powerup,
                        enabled = true,
                        minimumScore = 0,
                        weight = 10f,
                        minLength = 3,
                        maxLength = 6,
                        challengeIntensity = 0.40f,
                        cooldownPatterns = 3,
                        verticalSpacingMultiplier = new Vector2(0.92f, 1.02f),
                        horizontalOffsetMultiplier = new Vector2(0.85f, 1.10f),
                        branchWidthMultiplier = new Vector2(1.00f, 1.12f),
                        directionPersistence = 0.6f,
                        geometricJitter = 0.25f,
                        allowedPlatforms = PlatformTypes.Static | PlatformTypes.Breakable,
                        platformWeightBias = new Vector3(1.4f, 0f, 0.5f),
                        enemyChanceMultiplier = 1.10f,
                        powerupChanceMultiplier = 1.6f,
                        enemyFreeEntrance = true,
                        guaranteeEncounter = true,
                        guaranteedEncounter = PatternEncounterPreference.AnyPickup,
                        maxConsecutiveHazardous = 2,
                        difficultyScaling = 0.25f,
                        retryBudget = 6
                    };

                case PatternArchetype.MixedChallenge:
                    return new PatternDefinition
                    {
                        id = "mixed_challenge",
                        displayName = "Mixed Challenge",
                        description = "High-altitude medley combining precision, breakables, movers, and combat across distinct slots without hazard stacking.",
                        archetype = PatternArchetype.MixedChallenge,
                        category = PatternCategory.Mixed,
                        enabled = true,
                        minimumScore = 35000,
                        weight = 10f,
                        minLength = 5,
                        maxLength = 9,
                        challengeIntensity = 0.88f,
                        cooldownPatterns = 3,
                        requiresRecoveryAfter = true,
                        verticalSpacingMultiplier = new Vector2(0.92f, 1.02f),
                        horizontalOffsetMultiplier = new Vector2(0.90f, 1.18f),
                        branchWidthMultiplier = new Vector2(0.90f, 1.05f),
                        directionPersistence = 0.55f,
                        geometricJitter = 0.30f,
                        allowedPlatforms = PlatformTypes.All,
                        platformWeightBias = Vector3.one,
                        movementTravelMultiplier = 1.05f,
                        maxConsecutiveBreakables = 2,
                        enemyChanceMultiplier = 1.25f,
                        powerupChanceMultiplier = 1.1f,
                        enemyFreeEntrance = true,
                        enemyFreeExit = true,
                        maxConsecutiveHazardous = 2,
                        difficultyScaling = 0.45f,
                        retryBudget = 8
                    };

                case PatternArchetype.BranchingRiskReward:
                    return new PatternDefinition
                    {
                        id = "branching_risk_reward",
                        displayName = "Branching Risk & Reward (Experimental)",
                        description = "Creates a safe primary climb alongside a narrower optional risk route holding a pickup or bonus enemy.",
                        archetype = PatternArchetype.BranchingRiskReward,
                        category = PatternCategory.Branching,
                        enabled = false,
                        experimental = true,
                        minimumScore = 10000,
                        weight = 0f,
                        minLength = 4,
                        maxLength = 8,
                        challengeIntensity = 0.68f,
                        cooldownPatterns = 4,
                        verticalSpacingMultiplier = new Vector2(0.90f, 1.00f),
                        horizontalOffsetMultiplier = new Vector2(0.85f, 1.05f),
                        branchWidthMultiplier = new Vector2(0.95f, 1.05f),
                        directionPersistence = 0.7f,
                        geometricJitter = 0.2f,
                        allowedPlatforms = PlatformTypes.Static | PlatformTypes.Breakable,
                        platformWeightBias = new Vector3(1.5f, 0f, 0.4f),
                        enemyChanceMultiplier = 0.7f,
                        powerupChanceMultiplier = 1.2f,
                        enemyFreeEntrance = true,
                        enemyFreeExit = true,
                        branchingOptionalSlots = 2,
                        branchingRewardPreference = PatternEncounterPreference.AnyPickup,
                        retryBudget = 8
                    };

                default:
                    return new PatternDefinition
                    {
                        id = "custom_pattern",
                        displayName = "Custom Pattern",
                        description = "Designer-authored step sequence validated by procedural reachability and envelope safety checks.",
                        archetype = PatternArchetype.Custom,
                        category = PatternCategory.Custom,
                        enabled = true,
                        minimumScore = 0,
                        weight = 10f,
                        minLength = 3,
                        maxLength = 5,
                        challengeIntensity = 0.5f,
                        cooldownPatterns = 2,
                        customSteps = new List<CustomPatternStep>
                        {
                            new CustomPatternStep { relativeHorizontalOffset = 1.5f, relativeVerticalOffset = 1.6f, platformRequirement = PatternSlotRequirement.SafeStatic },
                            new CustomPatternStep { relativeHorizontalOffset = -1.7f, relativeVerticalOffset = 1.7f, platformRequirement = PatternSlotRequirement.Any },
                            new CustomPatternStep { relativeHorizontalOffset = 1.4f, relativeVerticalOffset = 1.6f, platformRequirement = PatternSlotRequirement.SafeStatic }
                        }
                    };
            }
        }

        public static void ApplyDefaultStagePacing(GameplayProfile profile)
        {
            if (profile == null || profile.stages == null) return;
            for (int i = 0; i < profile.stages.Count; i++)
            {
                var stage = profile.stages[i];
                if (stage == null) continue;
                if (stage.patternSettings == null) stage.patternSettings = new StagePatternSettings();
                var s = stage.patternSettings;
                int score = stage.minimumScore;
                s.overridePatternSettings = true;
                if (score < 1000)
                {
                    s.patternStartChance = 0.05f;
                    s.recoveryPreference = 0.90f;
                    s.allowedCategories = PatternCategory.Recovery | PatternCategory.Navigation | PatternCategory.Powerup | PatternCategory.Custom;
                    s.maxChallengeIntensity = 0.35f;
                    s.lengthScale = 0.85f;
                    s.geometryScale = 0.90f;
                }
                else if (score < 2500)
                {
                    s.patternStartChance = 0.10f;
                    s.recoveryPreference = 0.75f;
                    s.allowedCategories = PatternCategory.Recovery | PatternCategory.Navigation | PatternCategory.Powerup | PatternCategory.Custom;
                    s.maxChallengeIntensity = 0.45f;
                    s.lengthScale = 0.90f;
                    s.geometryScale = 0.95f;
                }
                else if (score < 5000)
                {
                    s.patternStartChance = 0.15f;
                    s.recoveryPreference = 0.70f;
                    s.allowedCategories = PatternCategory.Recovery | PatternCategory.Navigation | PatternCategory.Powerup | PatternCategory.Custom;
                    s.maxChallengeIntensity = 0.55f;
                    s.lengthScale = 0.95f;
                    s.geometryScale = 1.0f;
                }
                else if (score < 10000)
                {
                    s.patternStartChance = 0.20f;
                    s.recoveryPreference = 0.55f;
                    s.allowedCategories = PatternCategory.All;
                    s.maxChallengeIntensity = 0.65f;
                    s.lengthScale = 1.0f;
                    s.geometryScale = 1.0f;
                }
                else if (score < 15000)
                {
                    s.patternStartChance = 0.25f;
                    s.recoveryPreference = 0.50f;
                    s.allowedCategories = PatternCategory.All;
                    s.maxChallengeIntensity = 0.72f;
                    s.lengthScale = 1.0f;
                    s.geometryScale = 1.0f;
                }
                else if (score < 20000)
                {
                    s.patternStartChance = 0.30f;
                    s.recoveryPreference = 0.45f;
                    s.allowedCategories = PatternCategory.All;
                    s.maxChallengeIntensity = 0.78f;
                    s.lengthScale = 1.05f;
                    s.geometryScale = 1.0f;
                }
                else if (score < 25000)
                {
                    s.patternStartChance = 0.35f;
                    s.recoveryPreference = 0.38f;
                    s.allowedCategories = PatternCategory.All;
                    s.maxChallengeIntensity = 0.85f;
                    s.lengthScale = 1.05f;
                    s.geometryScale = 1.05f;
                }
                else if (score < 35000)
                {
                    s.patternStartChance = 0.40f;
                    s.recoveryPreference = 0.34f;
                    s.allowedCategories = PatternCategory.All;
                    s.maxChallengeIntensity = 0.90f;
                    s.lengthScale = 1.10f;
                    s.geometryScale = 1.05f;
                }
                else if (score < 50000)
                {
                    s.patternStartChance = 0.45f;
                    s.recoveryPreference = 0.26f;
                    s.allowedCategories = PatternCategory.All;
                    s.maxChallengeIntensity = 1.0f;
                    s.lengthScale = 1.15f;
                    s.geometryScale = 1.08f;
                }
                else
                {
                    s.patternStartChance = 0.50f;
                    s.recoveryPreference = 0.22f;
                    s.allowedCategories = PatternCategory.All;
                    s.maxChallengeIntensity = 1.0f;
                    s.lengthScale = 1.25f;
                    s.geometryScale = 1.10f;
                }
            }
        }

        public static void ApplyPreset(GameplayProfile profile, PatternPresetKind preset)
        {
            if (profile == null) return;
            if (profile.patterns == null) profile.patterns = new PatternsTuning();
            var pt = profile.patterns;
            pt.definitions = CreateDefaultLibrary();
            pt.initialized = true;
            pt.enableExperimentalBranching = false;
            pt.enableExperimentalSkillAssist = false;
            pt.stageTransitionPolicy = StageTransitionPolicy.FinishActivePattern;
            pt.planningBudgetMs = 2.5f;
            pt.highScoreLengthBonusStart = 50000;
            pt.highScoreMaxExtraLength = 2;

            switch (preset)
            {
                case PatternPresetKind.PatternsDisabled:
                    pt.enabled = false;
                    pt.frequencyMultiplier = 1f;
                    pt.minimumOrdinaryInterval = 2;
                    pt.repetitionHistorySize = 4;
                    pt.maxConsecutiveChallengingPatterns = 2;
                    pt.challengingIntensityThreshold = 0.6f;
                    pt.recoveryFrequencyMultiplier = 1f;
                    pt.defaultRetryBudget = 6;
                    if (profile.stages != null)
                        foreach (var st in profile.stages)
                            if (st != null && st.patternSettings != null) st.patternSettings.overridePatternSettings = false;
                    break;

                case PatternPresetKind.Beginner:
                    pt.enabled = true;
                    pt.frequencyMultiplier = 0.75f;
                    pt.minimumOrdinaryInterval = 3;
                    pt.repetitionHistorySize = 4;
                    pt.maxConsecutiveChallengingPatterns = 1;
                    pt.challengingIntensityThreshold = 0.55f;
                    pt.recoveryFrequencyMultiplier = 1.45f;
                    pt.defaultRetryBudget = 6;
                    ApplyDefaultStagePacing(profile);
                    foreach (var def in pt.definitions)
                    {
                        if (def.archetype == PatternArchetype.PrecisionClimb ||
                            def.archetype == PatternArchetype.ShootingCorridor ||
                            def.archetype == PatternArchetype.MixedChallenge)
                            def.weight *= 0.6f;
                        def.enemyChanceMultiplier *= 0.8f;
                        def.powerupChanceMultiplier *= 1.15f;
                    }
                    break;

                case PatternPresetKind.Balanced:
                    pt.enabled = true;
                    pt.frequencyMultiplier = 1f;
                    pt.minimumOrdinaryInterval = 2;
                    pt.repetitionHistorySize = 4;
                    pt.maxConsecutiveChallengingPatterns = 2;
                    pt.challengingIntensityThreshold = 0.6f;
                    pt.recoveryFrequencyMultiplier = 1f;
                    pt.defaultRetryBudget = 6;
                    ApplyDefaultStagePacing(profile);
                    break;

                case PatternPresetKind.Challenging:
                    pt.enabled = true;
                    pt.frequencyMultiplier = 1.25f;
                    pt.minimumOrdinaryInterval = 1;
                    pt.repetitionHistorySize = 3;
                    pt.maxConsecutiveChallengingPatterns = 3;
                    pt.challengingIntensityThreshold = 0.65f;
                    pt.recoveryFrequencyMultiplier = 0.7f;
                    pt.defaultRetryBudget = 8;
                    ApplyDefaultStagePacing(profile);
                    foreach (var def in pt.definitions)
                    {
                        if (def.challengeIntensity >= 0.6f) def.weight *= 1.35f;
                        if (def.archetype == PatternArchetype.Recovery) def.weight = 12f;
                    }
                    break;

                case PatternPresetKind.StressTest:
                    pt.enabled = true;
                    pt.frequencyMultiplier = 2f;
                    pt.minimumOrdinaryInterval = 0;
                    pt.repetitionHistorySize = 2;
                    pt.maxConsecutiveChallengingPatterns = 6;
                    pt.challengingIntensityThreshold = 0.75f;
                    pt.recoveryFrequencyMultiplier = 0.5f;
                    pt.defaultRetryBudget = 8;
                    pt.enableExperimentalBranching = true;
                    ApplyDefaultStagePacing(profile);
                    if (profile.stages != null)
                        foreach (var st in profile.stages)
                            if (st != null && st.patternSettings != null)
                            {
                                st.patternSettings.overridePatternSettings = true;
                                st.patternSettings.patternStartChance = 0.9f;
                                st.patternSettings.maxChallengeIntensity = 1f;
                            }
                    foreach (var def in pt.definitions)
                    {
                        if (def.archetype == PatternArchetype.BranchingRiskReward)
                        {
                            def.enabled = true;
                            def.weight = 8f;
                        }
                    }
                    break;
            }
        }
    }
}
