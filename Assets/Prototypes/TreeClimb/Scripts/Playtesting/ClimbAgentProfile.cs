using System;
using UnityEngine;

namespace TreeClimb
{
    public enum AgentPerceptionMode
    {
        HumanLike = 0,
        Analytical = 1,
        Oracle = 2
    }

    public enum AgentPresetKind
    {
        Beginner = 0,
        Intermediate = 1,
        Advanced = 2,
        Expert = 3,
        Oracle = 4,
        Cautious = 5,
        Speedrunner = 6,
        EnemyHunter = 7,
        PowerupCollector = 8,
        RiskTaker = 9,
        RandomizedNovice = 10,
        EliteHumanLike = 11,
        EliteAnalytical = 12
    }

    /// <summary>
    /// Configurable approximation profile for automated playtest agents.
    /// These parameters simulate skill variance in movement, perception, and risk weights;
    /// they do NOT claim to be a scientifically validated model of specific human demographics.
    /// </summary>
    [CreateAssetMenu(menuName = "Tree Climb/Agent Profile", fileName = "NewAgentProfile")]
    public sealed class ClimbAgentProfile : ScriptableObject
    {
        [Header("Identity")]
        public string displayName = "Expert";
        public AgentPresetKind presetKind = AgentPresetKind.Expert;
        [Tooltip("HumanLike limits to camera visibility & inferred motion; Analytical uses exact local math; Oracle inspects planned lookahead.")]
        public AgentPerceptionMode perceptionMode = AgentPerceptionMode.HumanLike;

        [Header("Planner & Control")]
        [Tooltip("Preserve pre-upgrade single-step evaluator/controller for direct before/after benchmarking.")]
        public bool useLegacyPlanner;
        [Tooltip("Use discrete Model-Predictive Control (MPC) trajectory rollouts for steering and hazard evasion.")]
        public bool enableMpcSteering = true;
        [Range(2, 10), Tooltip("Beam search width per depth step when planning multi-step routes.")]
        public int beamWidth = 7;

        [Header("Reaction & Perception")]
        [Range(0f, 0.8f), Tooltip("Input reaction delay in seconds.")]
        public float reactionDelay = 0.02f;
        [Range(0f, 0.3f), Tooltip("Random jitter added to reaction delay.")]
        public float reactionDelayVariance = 0.005f;
        [Range(4f, 32f), Tooltip("Maximum upward/downward perception range in world units.")]
        public float perceptionDistance = 15f;
        [Range(0.02f, 0.5f), Tooltip("Minimum seconds between ordinary target re-evaluations.")]
        public float decisionInterval = 0.02f;
        [Range(1, 5), Tooltip("Multi-step strategic planning horizon depth.")]
        public int planningHorizon = 4;

        [Header("Steering & Prediction")]
        [Range(0.1f, 1f), Tooltip("Overall horizontal steering gain and braking precision.")]
        public float steeringAccuracy = 0.99f;
        [Range(0f, 0.8f), Tooltip("Bounded low-frequency steering wobble added to horizontal input.")]
        public float steeringNoise = 0.005f;
        [Range(0f, 0.8f), Tooltip("Prediction error bias applied to landing point estimates.")]
        public float predictionError = 0.01f;
        [Range(0f, 1f), Tooltip("Awareness of shorter screen-wrap paths across horizontal borders.")]
        public float wrapAwareness = 1f;
        [Range(0f, 1f), Tooltip("Accuracy when leading horizontal and vertical moving platforms.")]
        public float movingPredictionAccuracy = 0.96f;
        [Range(0f, 2f), Tooltip("Weight for aligning landing horizontal velocity toward the planned Step 2 anchor.")]
        public float exitVelocityWeight = 0.75f;

        [Header("Target Commitment & Anti-Looping")]
        [Range(0f, 1f), Tooltip("Commitment strength to avoid oscillating between near-tie platforms.")]
        public float targetCommitment = 0.75f;
        [Min(0f), Tooltip("Minimum score margin required to switch away from a still-safe committed target.")]
        public float targetSwitchThreshold = 0.45f;
        [Range(0f, 0.6f), Tooltip("Minimum time before switching to a marginally better target unless hazard overrides.")]
        public float minCommitmentSeconds = 0.12f;
        [Range(0f, 3f), Tooltip("Penalty weight applied to recently bounced platforms to prevent repetitive loops.")]
        public float revisitPenaltyWeight = 1.5f;
        [Range(1.5f, 12f), Tooltip("Seconds without altitude/score progress before triggering StallEscape escalation.")]
        public float stagnationEscapeSeconds = 3.0f;

        [Header("Strategy & Risk Weights")]
        [Range(0f, 3f)] public float verticalProgressionWeight = 1.20f;
        [Range(0f, 3f)] public float widthSafetyWeight = 0.85f;
        [Range(0f, 3f)] public float recoveryWeight = 0.90f;
        [Range(0f, 3f)] public float hazardAvoidanceWeight = 1.55f;
        [Range(0f, 1.5f)] public float projectileSafetyMargin = 0.55f;
        [Range(0f, 2f)] public float enemyStompPreference = 0.65f;
        [Range(0f, 2f)] public float powerupPreference = 1.20f;
        [Range(0f, 1f)] public float riskTolerance = 0.42f;
        [Range(0f, 2f)] public float breakableCaution = 0.30f;
        [Range(0f, 2f)] public float recoveryAggressiveness = 1.15f;

        public static ClimbAgentProfile CreateRuntimePreset(AgentPresetKind kind)
        {
            var profile = CreateInstance<ClimbAgentProfile>();
            profile.hideFlags = HideFlags.HideAndDontSave;
            profile.ApplyPreset(kind);
            return profile;
        }

        public static ClimbAgentProfile CreateOriginalBaseline(AgentPresetKind kind)
        {
            var profile = CreateInstance<ClimbAgentProfile>();
            profile.hideFlags = HideFlags.HideAndDontSave;
            profile.ApplyPreset(kind);
            profile.useLegacyPlanner = true;
            profile.enableMpcSteering = false;
            profile.revisitPenaltyWeight = 0f;
            profile.exitVelocityWeight = 0f;
            profile.projectileSafetyMargin = 0.35f;
            profile.stagnationEscapeSeconds = 999f;
            profile.beamWidth = 4;

            if (kind == AgentPresetKind.Advanced)
            {
                profile.displayName = "Original Advanced (Baseline)";
                profile.perceptionMode = AgentPerceptionMode.HumanLike;
                profile.reactionDelay = 0.07f;
                profile.reactionDelayVariance = 0.02f;
                profile.perceptionDistance = 13.5f;
                profile.decisionInterval = 0.05f;
                profile.planningHorizon = 2;
                profile.steeringAccuracy = 0.94f;
                profile.steeringNoise = 0.04f;
                profile.predictionError = 0.06f;
                profile.wrapAwareness = 0.88f;
                profile.movingPredictionAccuracy = 0.84f;
                profile.targetCommitment = 0.72f;
                profile.targetSwitchThreshold = 0.40f;
                profile.minCommitmentSeconds = 0.14f;
                profile.verticalProgressionWeight = 1.10f;
                profile.widthSafetyWeight = 0.90f;
                profile.recoveryWeight = 0.80f;
                profile.hazardAvoidanceWeight = 1.10f;
                profile.enemyStompPreference = 0.50f;
                profile.powerupPreference = 0.95f;
                profile.riskTolerance = 0.48f;
                profile.breakableCaution = 0.35f;
                profile.recoveryAggressiveness = 0.95f;
            }
            else if (kind == AgentPresetKind.Expert)
            {
                profile.displayName = "Original Expert (Baseline)";
                profile.perceptionMode = AgentPerceptionMode.HumanLike;
                profile.reactionDelay = 0.02f;
                profile.reactionDelayVariance = 0.005f;
                profile.perceptionDistance = 15f;
                profile.decisionInterval = 0.02f;
                profile.planningHorizon = 2;
                profile.steeringAccuracy = 0.99f;
                profile.steeringNoise = 0.008f;
                profile.predictionError = 0.015f;
                profile.wrapAwareness = 1.0f;
                profile.movingPredictionAccuracy = 0.96f;
                profile.targetCommitment = 0.75f;
                profile.targetSwitchThreshold = 0.45f;
                profile.minCommitmentSeconds = 0.12f;
                profile.verticalProgressionWeight = 1.18f;
                profile.widthSafetyWeight = 0.85f;
                profile.recoveryWeight = 0.85f;
                profile.hazardAvoidanceWeight = 1.35f;
                profile.enemyStompPreference = 0.65f;
                profile.powerupPreference = 1.15f;
                profile.riskTolerance = 0.45f;
                profile.breakableCaution = 0.30f;
                profile.recoveryAggressiveness = 1.05f;
            }
            else if (kind == AgentPresetKind.Oracle)
            {
                profile.displayName = "Original Oracle (Baseline)";
                profile.perceptionMode = AgentPerceptionMode.Oracle;
                profile.reactionDelay = 0f;
                profile.reactionDelayVariance = 0f;
                profile.perceptionDistance = 28f;
                profile.decisionInterval = 0.02f;
                profile.planningHorizon = 2;
                profile.steeringAccuracy = 1.0f;
                profile.steeringNoise = 0f;
                profile.predictionError = 0f;
                profile.wrapAwareness = 1.0f;
                profile.movingPredictionAccuracy = 1.0f;
                profile.targetCommitment = 0.78f;
                profile.targetSwitchThreshold = 0.40f;
                profile.minCommitmentSeconds = 0.10f;
                profile.verticalProgressionWeight = 1.15f;
                profile.widthSafetyWeight = 0.85f;
                profile.recoveryWeight = 1.0f;
                profile.hazardAvoidanceWeight = 1.45f;
                profile.enemyStompPreference = 0.55f;
                profile.powerupPreference = 1.20f;
                profile.riskTolerance = 0.40f;
                profile.breakableCaution = 0.30f;
                profile.recoveryAggressiveness = 1.15f;
            }
            else
            {
                profile.displayName = "Original " + profile.displayName + " (Baseline)";
            }
            return profile;
        }

        public void ApplyPreset(AgentPresetKind kind)
        {
            presetKind = kind;
            useLegacyPlanner = false;
            switch (kind)
            {
                case AgentPresetKind.Beginner:
                    displayName = "Beginner";
                    perceptionMode = AgentPerceptionMode.HumanLike;
                    enableMpcSteering = false;
                    beamWidth = 2;
                    reactionDelay = 0.25f;
                    reactionDelayVariance = 0.08f;
                    perceptionDistance = 8.5f;
                    decisionInterval = 0.20f;
                    planningHorizon = 1;
                    steeringAccuracy = 0.70f;
                    steeringNoise = 0.24f;
                    predictionError = 0.30f;
                    wrapAwareness = 0.12f;
                    movingPredictionAccuracy = 0.30f;
                    exitVelocityWeight = 0f;
                    targetCommitment = 0.50f;
                    targetSwitchThreshold = 0.25f;
                    minCommitmentSeconds = 0.08f;
                    revisitPenaltyWeight = 0.4f;
                    stagnationEscapeSeconds = 6.0f;
                    verticalProgressionWeight = 0.85f;
                    widthSafetyWeight = 1.65f;
                    recoveryWeight = 0.90f;
                    hazardAvoidanceWeight = 0.55f;
                    projectileSafetyMargin = 0.20f;
                    enemyStompPreference = 0.10f;
                    powerupPreference = 0.45f;
                    riskTolerance = 0.25f;
                    breakableCaution = 0.55f;
                    recoveryAggressiveness = 0.65f;
                    break;

                case AgentPresetKind.Intermediate:
                    displayName = "Intermediate";
                    perceptionMode = AgentPerceptionMode.HumanLike;
                    enableMpcSteering = true;
                    beamWidth = 4;
                    reactionDelay = 0.14f;
                    reactionDelayVariance = 0.04f;
                    perceptionDistance = 11f;
                    decisionInterval = 0.10f;
                    planningHorizon = 2;
                    steeringAccuracy = 0.86f;
                    steeringNoise = 0.11f;
                    predictionError = 0.14f;
                    wrapAwareness = 0.55f;
                    movingPredictionAccuracy = 0.65f;
                    exitVelocityWeight = 0.25f;
                    targetCommitment = 0.65f;
                    targetSwitchThreshold = 0.35f;
                    minCommitmentSeconds = 0.12f;
                    revisitPenaltyWeight = 0.9f;
                    stagnationEscapeSeconds = 4.5f;
                    verticalProgressionWeight = 1.0f;
                    widthSafetyWeight = 1.15f;
                    recoveryWeight = 0.85f;
                    hazardAvoidanceWeight = 0.95f;
                    projectileSafetyMargin = 0.32f;
                    enemyStompPreference = 0.30f;
                    powerupPreference = 0.80f;
                    riskTolerance = 0.40f;
                    breakableCaution = 0.45f;
                    recoveryAggressiveness = 0.85f;
                    break;

                case AgentPresetKind.Advanced:
                    displayName = "Advanced";
                    perceptionMode = AgentPerceptionMode.HumanLike;
                    enableMpcSteering = true;
                    beamWidth = 5;
                    reactionDelay = 0.06f;
                    reactionDelayVariance = 0.015f;
                    perceptionDistance = 13.5f;
                    decisionInterval = 0.04f;
                    planningHorizon = 3;
                    steeringAccuracy = 0.95f;
                    steeringNoise = 0.035f;
                    predictionError = 0.05f;
                    wrapAwareness = 0.90f;
                    movingPredictionAccuracy = 0.86f;
                    exitVelocityWeight = 0.50f;
                    targetCommitment = 0.72f;
                    targetSwitchThreshold = 0.40f;
                    minCommitmentSeconds = 0.13f;
                    revisitPenaltyWeight = 1.25f;
                    stagnationEscapeSeconds = 3.5f;
                    verticalProgressionWeight = 1.12f;
                    widthSafetyWeight = 0.90f;
                    recoveryWeight = 0.85f;
                    hazardAvoidanceWeight = 1.25f;
                    projectileSafetyMargin = 0.45f;
                    enemyStompPreference = 0.50f;
                    powerupPreference = 1.0f;
                    riskTolerance = 0.45f;
                    breakableCaution = 0.35f;
                    recoveryAggressiveness = 1.0f;
                    break;

                case AgentPresetKind.Expert:
                    displayName = "Expert";
                    perceptionMode = AgentPerceptionMode.HumanLike;
                    enableMpcSteering = true;
                    beamWidth = 7;
                    reactionDelay = 0.02f;
                    reactionDelayVariance = 0.005f;
                    perceptionDistance = 15f;
                    decisionInterval = 0.02f;
                    planningHorizon = 4;
                    steeringAccuracy = 0.99f;
                    steeringNoise = 0.005f;
                    predictionError = 0.01f;
                    wrapAwareness = 1.0f;
                    movingPredictionAccuracy = 0.96f;
                    exitVelocityWeight = 0.75f;
                    targetCommitment = 0.75f;
                    targetSwitchThreshold = 0.45f;
                    minCommitmentSeconds = 0.12f;
                    revisitPenaltyWeight = 1.50f;
                    stagnationEscapeSeconds = 3.0f;
                    verticalProgressionWeight = 1.20f;
                    widthSafetyWeight = 0.85f;
                    recoveryWeight = 0.95f;
                    hazardAvoidanceWeight = 1.60f;
                    projectileSafetyMargin = 0.55f;
                    enemyStompPreference = 0.65f;
                    powerupPreference = 1.20f;
                    riskTolerance = 0.40f;
                    breakableCaution = 0.30f;
                    recoveryAggressiveness = 1.20f;
                    break;

                case AgentPresetKind.EliteHumanLike:
                    displayName = "Elite Human-Like";
                    perceptionMode = AgentPerceptionMode.HumanLike;
                    enableMpcSteering = true;
                    beamWidth = 8;
                    reactionDelay = 0.01f;
                    reactionDelayVariance = 0.002f;
                    perceptionDistance = 16.5f;
                    decisionInterval = 0.02f;
                    planningHorizon = 4;
                    steeringAccuracy = 1.0f;
                    steeringNoise = 0f;
                    predictionError = 0f;
                    wrapAwareness = 1.0f;
                    movingPredictionAccuracy = 0.99f;
                    exitVelocityWeight = 0.90f;
                    targetCommitment = 0.78f;
                    targetSwitchThreshold = 0.45f;
                    minCommitmentSeconds = 0.10f;
                    revisitPenaltyWeight = 1.65f;
                    stagnationEscapeSeconds = 2.6f;
                    verticalProgressionWeight = 1.25f;
                    widthSafetyWeight = 0.85f;
                    recoveryWeight = 1.05f;
                    hazardAvoidanceWeight = 1.80f;
                    projectileSafetyMargin = 0.65f;
                    enemyStompPreference = 0.70f;
                    powerupPreference = 1.30f;
                    riskTolerance = 0.35f;
                    breakableCaution = 0.30f;
                    recoveryAggressiveness = 1.35f;
                    break;

                case AgentPresetKind.EliteAnalytical:
                    ApplyPreset(AgentPresetKind.EliteHumanLike);
                    presetKind = AgentPresetKind.EliteAnalytical;
                    displayName = "Elite Analytical";
                    perceptionMode = AgentPerceptionMode.Analytical;
                    reactionDelay = 0f;
                    reactionDelayVariance = 0f;
                    perceptionDistance = 24f;
                    planningHorizon = 5;
                    movingPredictionAccuracy = 1.0f;
                    exitVelocityWeight = 0.95f;
                    hazardAvoidanceWeight = 1.90f;
                    projectileSafetyMargin = 0.70f;
                    stagnationEscapeSeconds = 2.4f;
                    recoveryAggressiveness = 1.45f;
                    break;

                case AgentPresetKind.Oracle:
                    ApplyPreset(AgentPresetKind.EliteAnalytical);
                    presetKind = AgentPresetKind.Oracle;
                    displayName = "Oracle (Diagnostic)";
                    perceptionMode = AgentPerceptionMode.Oracle;
                    perceptionDistance = 28f;
                    planningHorizon = 5;
                    beamWidth = 8;
                    break;

                case AgentPresetKind.Cautious:
                    ApplyPreset(AgentPresetKind.Advanced);
                    presetKind = AgentPresetKind.Cautious;
                    displayName = "Cautious";
                    verticalProgressionWeight = 0.75f;
                    widthSafetyWeight = 1.65f;
                    hazardAvoidanceWeight = 2.15f;
                    projectileSafetyMargin = 0.75f;
                    enemyStompPreference = 0.05f;
                    riskTolerance = 0.15f;
                    breakableCaution = 0.95f;
                    break;

                case AgentPresetKind.Speedrunner:
                    ApplyPreset(AgentPresetKind.Expert);
                    presetKind = AgentPresetKind.Speedrunner;
                    displayName = "Speedrunner";
                    verticalProgressionWeight = 2.15f;
                    widthSafetyWeight = 0.45f;
                    hazardAvoidanceWeight = 0.95f;
                    powerupPreference = 1.45f;
                    riskTolerance = 0.78f;
                    breakableCaution = 0.10f;
                    break;

                case AgentPresetKind.EnemyHunter:
                    ApplyPreset(AgentPresetKind.Expert);
                    presetKind = AgentPresetKind.EnemyHunter;
                    displayName = "Enemy Hunter";
                    enemyStompPreference = 1.80f;
                    hazardAvoidanceWeight = 0.85f;
                    riskTolerance = 0.72f;
                    break;

                case AgentPresetKind.PowerupCollector:
                    ApplyPreset(AgentPresetKind.Advanced);
                    presetKind = AgentPresetKind.PowerupCollector;
                    displayName = "Powerup Collector";
                    powerupPreference = 2.0f;
                    verticalProgressionWeight = 0.95f;
                    riskTolerance = 0.58f;
                    break;

                case AgentPresetKind.RiskTaker:
                    ApplyPreset(AgentPresetKind.Advanced);
                    presetKind = AgentPresetKind.RiskTaker;
                    displayName = "Risk Taker";
                    verticalProgressionWeight = 1.65f;
                    hazardAvoidanceWeight = 0.60f;
                    enemyStompPreference = 1.15f;
                    riskTolerance = 0.92f;
                    breakableCaution = 0.08f;
                    break;

                case AgentPresetKind.RandomizedNovice:
                    ApplyPreset(AgentPresetKind.Beginner);
                    presetKind = AgentPresetKind.RandomizedNovice;
                    displayName = "Randomized Novice";
                    reactionDelay = 0.22f;
                    reactionDelayVariance = 0.14f;
                    steeringNoise = 0.36f;
                    predictionError = 0.42f;
                    targetCommitment = 0.25f;
                    minCommitmentSeconds = 0.04f;
                    break;
            }
        }

        public string ComputeFingerprint()
        {
            unchecked
            {
                ulong h = 14695981039346656037UL;
                const ulong p = 1099511628211UL;
                void MixFloat(float v) { h ^= (ulong)Mathf.RoundToInt(v * 10000f); h *= p; }
                void MixInt(int v) { h ^= (ulong)v; h *= p; }
                MixInt((int)presetKind);
                MixInt((int)perceptionMode);
                MixInt(useLegacyPlanner ? 1 : 0);
                MixInt(enableMpcSteering ? 1 : 0);
                MixInt(beamWidth);
                MixFloat(reactionDelay);
                MixFloat(reactionDelayVariance);
                MixFloat(perceptionDistance);
                MixFloat(decisionInterval);
                MixInt(planningHorizon);
                MixFloat(steeringAccuracy);
                MixFloat(steeringNoise);
                MixFloat(predictionError);
                MixFloat(wrapAwareness);
                MixFloat(movingPredictionAccuracy);
                MixFloat(exitVelocityWeight);
                MixFloat(targetCommitment);
                MixFloat(targetSwitchThreshold);
                MixFloat(minCommitmentSeconds);
                MixFloat(revisitPenaltyWeight);
                MixFloat(stagnationEscapeSeconds);
                MixFloat(verticalProgressionWeight);
                MixFloat(widthSafetyWeight);
                MixFloat(recoveryWeight);
                MixFloat(hazardAvoidanceWeight);
                MixFloat(projectileSafetyMargin);
                MixFloat(enemyStompPreference);
                MixFloat(powerupPreference);
                MixFloat(riskTolerance);
                MixFloat(breakableCaution);
                MixFloat(recoveryAggressiveness);
                return h.ToString("X16");
            }
        }
    }
}
