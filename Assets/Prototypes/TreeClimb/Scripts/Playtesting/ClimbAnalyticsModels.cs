using System;
using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    public enum DeathCauseCategory
    {
        Unknown = 0,
        MissedLanding = 1,
        InsufficientHorizontalMovement = 2,
        HorizontalOvershoot = 3,
        IncorrectReversal = 4,
        IncorrectWrapDecision = 5,
        IncorrectMovingPlatformPrediction = 6,
        PlatformBrokeBeforeSafeTraversal = 7,
        StaticEnemyCollision = 8,
        MovingEnemyCollision = 9,
        ProjectileCollision = 10,
        FailedStomp = 11,
        FailedSpringRecovery = 12,
        FailedRocketRecovery = 13,
        HazardDuringFreezeExpiration = 14,
        NoSuitableCandidateIdentified = 15,
        AgentPredictionDivergence = 16,
        PotentialGenerationIssue = 17,
        SimulationTimeout = 18,
        TestCancellation = 19,
        BreakableInsufficientContinuation = 20,
        BreakableMissedContinuation = 21,
        BreakableNoRecoveryBranch = 22,
        BreakableBlockedByEnemy = 23,
        BreakableMovingTimingConflict = 24,
        BreakableConsecutiveFailure = 25,
        BreakableSteeringError = 26,
        BreakableAmbiguousAssociation = 27,
        KnockbackAssociatedFall = 28
    }

    public enum FailureConfidence
    {
        Unknown = 0,
        ConfirmedGameplayCause = 1,
        LikelyAgentControlCause = 2,
        PotentialGeometryIssue = 3
    }

    public enum RunTerminationReason
    {
        Death = 0,
        MaxScoreReached = 1,
        MaxDurationReached = 2,
        MaxTicksReached = 3,
        NoProgressWatchdog = 4,
        Cancelled = 5,
        SingleStepComplete = 6,
        Error = 7
    }

    public enum PatternTraversalOutcome
    {
        Interrupted = 0,
        Completed = 1,
        Failed = 2,
        BypassedByRocket = 3
    }

    public enum RecordingDetailMode
    {
        SummaryOnly = 0,
        FailureRecording = 1,
        FullRunRecording = 2,
        DiagnosticRecording = 3
    }

    [Serializable]
    public struct FailureContextFrame
    {
        public int tick;
        public float simTime;
        public Vector2 playerPos;
        public Vector2 playerVel;
        public float horizontalInput;
        public ClimbAgentState agentState;
        public int targetBranchId;
        public Vector2 targetPos;
        public float intendedLandX;
        public float hazardRisk;
        public int candidateCount;
        public bool hasNearestEnemy;
        public Vector2 nearestEnemyPos;
        public bool hasNearestProjectile;
        public Vector2 nearestProjectilePos;
    }

    [Serializable]
    public struct PlaytestSessionMetadata
    {
        public string sessionId;
        public string timestampIso;
        public string unityVersion;
        public string buildTarget;
        public string executionEnvironment;
        public string gitRevision;
        public string gameplayProfileName;
        public string gameplayProfileFingerprint;
        public string patternConfigFingerprint;
        public string breakableFairnessFingerprint;
        public int generationRulesVersion;
        public int biomeContractVersion;
        public string agentProfileName;
        public string agentProfileFingerprint;
        public AgentPerceptionMode perceptionMode;
        public string scenarioId;
        public bool isDiagnosticScenario;
        public bool isInitializedDifficultyScenario;
        public int proceduralSeed;
        public int agentSeed;
        public float requestedSpeed;
    }

    [Serializable]
    public struct ClimbRunSummary
    {
        public string runId;
        public string sessionId;
        public string agentName;
        public AgentPresetKind agentPreset;
        public AgentPerceptionMode perceptionMode;
        public string gameplayProfileName;
        public string scenarioId;
        public bool isDiagnosticScenario;
        public bool isInitializedDifficultyScenario;
        public bool isMixedControl;
        public bool isDynamicallyConfigured;
        public bool incomplete;
        public int proceduralSeed;
        public int agentSeed;
        public float requestedSpeed;
        public float achievedSpeed;
        public RunTerminationReason terminationReason;
        public int finalScore;
        public float maximumAltitude;
        public bool reachedCanopy;
        public bool reachedSky;
        public float simulatedDuration;
        public float realDuration;
        public int physicsTickCount;
        public int successfulLandings;
        public int attemptedLandings;
        public int missedIntendedTargets;
        public int recoveredMistakes;
        public int enemyEncounters;
        public int enemyStomps;
        public int plannedStomps;
        public int incidentalStomps;
        public int projectileEncounters;
        public int powerupEncounters;
        public int powerupsCollected;
        public int patternsEntered;
        public int patternsCompleted;
        public int patternsBypassed;
        public int highestStageScore;
        public float meanLandingXError;
        public float maxLandingXError;
        public float meanLandingTimeError;
        public ClimbDeathOrigin deathOrigin;
        public DeathCauseCategory deathCause;
        public FailureConfidence deathConfidence;
        public string directCauseNote;
        public string contributingFactors;
        public Vector2 deathPosition;
        public string deathPatternId;
        public float avgDecisionMs;
        public bool hasRecording;

        // Breakable fairness & biome enemy telemetry
        public int breakablesGenerated;
        public int breakablesLanded;
        public int breakablesBypassed;
        public int postBreakContinuationsSucceeded;
        public int postBreakContinuationsFailed;
        public int breakableRecoveriesAttempted;
        public int breakableRecoveriesSucceeded;
        public int breakableAssociatedDeaths;
        public int breakableFairnessCorrections;
        public int breakableAlternativeBranchesAdded;
        public int lowerForestEnemies;
        public int upperForestEnemies;
        public int canopyEnemies;
        public int skyEnemies;
        public int firstShooterScore;
        public float firstShooterAltitude;
        public ClimbBiome firstShooterBiome;
        public int earlyShooterViolations;
        public int shootersBlockedByBiome;
    }

    [Serializable]
    public struct JumpAttemptRecord
    {
        public string runId;
        public int jumpIndex;
        public int fromBranchId;
        public int intendedBranchId;
        public int actualBranchId;
        public Vector2 startPos;
        public Vector2 startVel;
        public float intendedLandX;
        public float actualLandX;
        public float dx;
        public float dy;
        public float flightDuration;
        public PlannedPlatformKind targetKind;
        public float movingSpeed;
        public float predictedFeasibility;
        public float hazardExposure;
        public bool landedOnIntended;
        public bool succeeded;
        public bool isMoving;
        public bool usedWrap;
        public float normalizedBranchError; // -1..+1 relative to branch half-width
        public string patternId;
        public int stageMinimumScore;
    }

    [Serializable]
    public struct PatternEncounterRecord
    {
        public string runId;
        public string agentName;
        public string gameplayProfileName;
        public string patternId;
        public PatternArchetype archetype;
        public int patternInstanceId;
        public int startScore;
        public float startAltitude;
        public int endScore;
        public float endAltitude;
        public int patternLength;
        public float difficultyIntensity;
        public float entryTime;
        public float exitTime;
        public int landingsInside;
        public int hazardEncountersInside;
        public int targetSwitchesInside;
        public bool usedRocketBypass;
        public PatternTraversalOutcome outcome;
    }

    [Serializable]
    public struct EnemyEncounterRecord
    {
        public string runId;
        public PlatformEnemyType enemyType;
        public int stageMinimumScore;
        public float branchWidth;
        public PlannedPlatformKind branchKind;
        public string patternId;
        public bool approached;
        public bool avoided;
        public bool stomped;
        public bool causedDamageOrDeath;
        public bool frozenDuringEncounter;
        public float proximityDuration;
    }

    [Serializable]
    public struct PowerupEventRecord
    {
        public string runId;
        public ClimbPowerup kind;
        public int scoreAtEvent;
        public float altitudeAtSpawn;
        public float altitudeGainedAfter;
        public bool consideredReachable;
        public bool collected;
        public float activeDuration;
        public int hazardsBypassed;
        public int patternsBypassed;
        public bool diedShortlyAfterExpiry;
    }

    [Serializable]
    public struct SpatialSampleRecord
    {
        public string runId;
        public string agentName;
        public string patternId;
        public int stageScore;
        public bool isDeathSample;
        public Vector2 screenNormalizedPos;   // x: -1..+1 relative to horizontalLimit, y: height above camera
        public Vector2 platformRelativeOffset; // x: normalized [-1..+1], y: relative vertical gap
        public PlatformEnemyType enemyType;
        public bool wrapped;
    }

    [Serializable]
    public sealed class StageSummaryBucket
    {
        public int stageMinimumScore;
        public string stageName;
        public int runsReaching;
        public int runsSurviving;
        public int deathsInStage;
        public int landingsAttempted;
        public int landingsSucceeded;
        public int enemyEncounters;
        public int enemyDeaths;
        public int projectileDeaths;
        public int powerupsAvailable;
        public int powerupsCollected;
        public int patternsEntered;
        public int patternsCompleted;
        public float totalSimSeconds;
        public float totalScoreGain;
        public float totalHorizontalInputAbs;
        public int inputSampleCount;
        public int breakableLandings;
        public int postBreakSuccesses;
        public int postBreakFailures;
        public int breakableAssociatedDeaths;
        public int lowerForestEnemies;
        public int upperForestEnemies;
        public int canopyEnemies;
        public int skyEnemies;

        public float ConditionalSurvivalRate => runsReaching > 0 ? runsSurviving / (float)runsReaching : 0f;
        public float LandingSuccessRate => landingsAttempted > 0 ? landingsSucceeded / (float)landingsAttempted : 0f;
        public float DeathsPerMinute => totalSimSeconds > 0.1f ? deathsInStage / (totalSimSeconds / 60f) : 0f;
        public float DeathsPerLanding => landingsAttempted > 0 ? deathsInStage / (float)landingsAttempted : 0f;
    }

    [Serializable]
    public sealed class PlaytestSessionData
    {
        public PlaytestSessionMetadata metadata;
        public List<ClimbRunSummary> runs = new List<ClimbRunSummary>(64);
        public List<JumpAttemptRecord> jumps = new List<JumpAttemptRecord>(512);
        public List<PatternEncounterRecord> patterns = new List<PatternEncounterRecord>(256);
        public List<EnemyEncounterRecord> enemies = new List<EnemyEncounterRecord>(256);
        public List<PowerupEventRecord> powerups = new List<PowerupEventRecord>(128);
        public List<SpatialSampleRecord> spatialSamples = new List<SpatialSampleRecord>(512);
        public List<StageSummaryBucket> stageBuckets = new List<StageSummaryBucket>(16);

        public void Clear()
        {
            runs.Clear();
            jumps.Clear();
            patterns.Clear();
            enemies.Clear();
            powerups.Clear();
            spatialSamples.Clear();
            stageBuckets.Clear();
        }
    }
}
