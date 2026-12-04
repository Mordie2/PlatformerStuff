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
        RandomizedNovice = 10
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

        [Header("Reaction & Perception")]
        [Range(0f, 0.8f), Tooltip("Input reaction delay in seconds.")]
        public float reactionDelay = 0.04f;
        [Range(0f, 0.3f), Tooltip("Random jitter added to reaction delay.")]
        public float reactionDelayVariance = 0.01f;
        [Range(4f, 32f), Tooltip("Maximum upward/downward perception range in world units.")]
        public float perceptionDistance = 14f;
        [Range(0.02f, 0.5f), Tooltip("Minimum seconds between ordinary target re-evaluations.")]
        public float decisionInterval = 0.02f;
        [Range(1, 2), Tooltip("Lookahead steps when ranking candidate targets (1 = immediate, 2 = checks follow-up reachability).")]
        public int planningHorizon = 2;

        [Header("Steering & Prediction")]
        [Range(0.1f, 1f), Tooltip("Overall horizontal steering gain and braking precision.")]
        public float steeringAccuracy = 0.99f;
        [Range(0f, 0.8f), Tooltip("Bounded low-frequency steering wobble added to horizontal input.")]
        public float steeringNoise = 0.01f;
        [Range(0f, 0.8f), Tooltip("Prediction error bias applied to landing point estimates.")]
        public float predictionError = 0.02f;
        [Range(0f, 1f), Tooltip("Awareness of shorter screen-wrap paths across horizontal borders.")]
        public float wrapAwareness = 1f;
        [Range(0f, 1f), Tooltip("Accuracy when leading horizontal and vertical moving platforms.")]
        public float movingPredictionAccuracy = 0.95f;

        [Header("Target Commitment & Switching")]
        [Range(0f, 1f), Tooltip("Commitment strength to avoid oscillating between near-tie platforms.")]
        public float targetCommitment = 0.72f;
        [Min(0f), Tooltip("Minimum score margin required to switch away from a still-safe committed target.")]
        public float targetSwitchThreshold = 0.45f;
        [Range(0f, 0.6f), Tooltip("Minimum time before switching to a marginally better target unless hazard overrides.")]
        public float minCommitmentSeconds = 0.14f;

        [Header("Strategy & Risk Weights")]
        [Range(0f, 3f)] public float verticalProgressionWeight = 1.15f;
        [Range(0f, 3f)] public float widthSafetyWeight = 0.85f;
        [Range(0f, 3f)] public float recoveryWeight = 0.75f;
        [Range(0f, 3f)] public float hazardAvoidanceWeight = 1.25f;
        [Range(0f, 2f)] public float enemyStompPreference = 0.60f;
        [Range(0f, 2f)] public float powerupPreference = 1.10f;
        [Range(0f, 1f)] public float riskTolerance = 0.45f;
        [Range(0f, 2f)] public float breakableCaution = 0.35f;
        [Range(0f, 2f)] public float recoveryAggressiveness = 1.0f;

        public static ClimbAgentProfile CreateRuntimePreset(AgentPresetKind kind)
        {
            var profile = CreateInstance<ClimbAgentProfile>();
            profile.hideFlags = HideFlags.HideAndDontSave;
            profile.ApplyPreset(kind);
            return profile;
        }

        public void ApplyPreset(AgentPresetKind kind)
        {
            presetKind = kind;
            switch (kind)
            {
                case AgentPresetKind.Beginner:
                    displayName = "Beginner";
                    perceptionMode = AgentPerceptionMode.HumanLike;
                    reactionDelay = 0.26f;
                    reactionDelayVariance = 0.08f;
                    perceptionDistance = 8.5f;
                    decisionInterval = 0.20f;
                    planningHorizon = 1;
                    steeringAccuracy = 0.70f;
                    steeringNoise = 0.24f;
                    predictionError = 0.32f;
                    wrapAwareness = 0.12f;
                    movingPredictionAccuracy = 0.30f;
                    targetCommitment = 0.50f;
                    targetSwitchThreshold = 0.25f;
                    minCommitmentSeconds = 0.08f;
                    verticalProgressionWeight = 0.85f;
                    widthSafetyWeight = 1.65f;
                    recoveryWeight = 0.90f;
                    hazardAvoidanceWeight = 0.55f;
                    enemyStompPreference = 0.10f;
                    powerupPreference = 0.45f;
                    riskTolerance = 0.25f;
                    breakableCaution = 0.55f;
                    recoveryAggressiveness = 0.65f;
                    break;

                case AgentPresetKind.Intermediate:
                    displayName = "Intermediate";
                    perceptionMode = AgentPerceptionMode.HumanLike;
                    reactionDelay = 0.15f;
                    reactionDelayVariance = 0.04f;
                    perceptionDistance = 11f;
                    decisionInterval = 0.11f;
                    planningHorizon = 1;
                    steeringAccuracy = 0.85f;
                    steeringNoise = 0.12f;
                    predictionError = 0.16f;
                    wrapAwareness = 0.50f;
                    movingPredictionAccuracy = 0.62f;
                    targetCommitment = 0.65f;
                    targetSwitchThreshold = 0.35f;
                    minCommitmentSeconds = 0.12f;
                    verticalProgressionWeight = 1.0f;
                    widthSafetyWeight = 1.15f;
                    recoveryWeight = 0.80f;
                    hazardAvoidanceWeight = 0.85f;
                    enemyStompPreference = 0.30f;
                    powerupPreference = 0.75f;
                    riskTolerance = 0.40f;
                    breakableCaution = 0.45f;
                    recoveryAggressiveness = 0.85f;
                    break;

                case AgentPresetKind.Advanced:
                    displayName = "Advanced";
                    perceptionMode = AgentPerceptionMode.HumanLike;
                    reactionDelay = 0.07f;
                    reactionDelayVariance = 0.02f;
                    perceptionDistance = 13.5f;
                    decisionInterval = 0.05f;
                    planningHorizon = 2;
                    steeringAccuracy = 0.94f;
                    steeringNoise = 0.04f;
                    predictionError = 0.06f;
                    wrapAwareness = 0.88f;
                    movingPredictionAccuracy = 0.84f;
                    targetCommitment = 0.72f;
                    targetSwitchThreshold = 0.40f;
                    minCommitmentSeconds = 0.14f;
                    verticalProgressionWeight = 1.10f;
                    widthSafetyWeight = 0.90f;
                    recoveryWeight = 0.80f;
                    hazardAvoidanceWeight = 1.10f;
                    enemyStompPreference = 0.50f;
                    powerupPreference = 0.95f;
                    riskTolerance = 0.48f;
                    breakableCaution = 0.35f;
                    recoveryAggressiveness = 0.95f;
                    break;

                case AgentPresetKind.Expert:
                    displayName = "Expert";
                    perceptionMode = AgentPerceptionMode.HumanLike;
                    reactionDelay = 0.02f;
                    reactionDelayVariance = 0.005f;
                    perceptionDistance = 15f;
                    decisionInterval = 0.02f;
                    planningHorizon = 2;
                    steeringAccuracy = 0.99f;
                    steeringNoise = 0.008f;
                    predictionError = 0.015f;
                    wrapAwareness = 1.0f;
                    movingPredictionAccuracy = 0.96f;
                    targetCommitment = 0.75f;
                    targetSwitchThreshold = 0.45f;
                    minCommitmentSeconds = 0.12f;
                    verticalProgressionWeight = 1.18f;
                    widthSafetyWeight = 0.85f;
                    recoveryWeight = 0.85f;
                    hazardAvoidanceWeight = 1.35f;
                    enemyStompPreference = 0.65f;
                    powerupPreference = 1.15f;
                    riskTolerance = 0.45f;
                    breakableCaution = 0.30f;
                    recoveryAggressiveness = 1.05f;
                    break;

                case AgentPresetKind.Oracle:
                    displayName = "Oracle (Diagnostic)";
                    perceptionMode = AgentPerceptionMode.Oracle;
                    reactionDelay = 0f;
                    reactionDelayVariance = 0f;
                    perceptionDistance = 28f;
                    decisionInterval = 0.02f;
                    planningHorizon = 2;
                    steeringAccuracy = 1.0f;
                    steeringNoise = 0f;
                    predictionError = 0f;
                    wrapAwareness = 1.0f;
                    movingPredictionAccuracy = 1.0f;
                    targetCommitment = 0.78f;
                    targetSwitchThreshold = 0.40f;
                    minCommitmentSeconds = 0.10f;
                    verticalProgressionWeight = 1.15f;
                    widthSafetyWeight = 0.85f;
                    recoveryWeight = 1.0f;
                    hazardAvoidanceWeight = 1.45f;
                    enemyStompPreference = 0.55f;
                    powerupPreference = 1.20f;
                    riskTolerance = 0.40f;
                    breakableCaution = 0.30f;
                    recoveryAggressiveness = 1.15f;
                    break;

                case AgentPresetKind.Cautious:
                    ApplyPreset(AgentPresetKind.Advanced);
                    presetKind = AgentPresetKind.Cautious;
                    displayName = "Cautious";
                    verticalProgressionWeight = 0.75f;
                    widthSafetyWeight = 1.65f;
                    hazardAvoidanceWeight = 2.0f;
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
                    hazardAvoidanceWeight = 0.85f;
                    powerupPreference = 1.45f;
                    riskTolerance = 0.80f;
                    breakableCaution = 0.10f;
                    break;

                case AgentPresetKind.EnemyHunter:
                    ApplyPreset(AgentPresetKind.Expert);
                    presetKind = AgentPresetKind.EnemyHunter;
                    displayName = "Enemy Hunter";
                    enemyStompPreference = 1.75f;
                    hazardAvoidanceWeight = 0.70f;
                    riskTolerance = 0.75f;
                    break;

                case AgentPresetKind.PowerupCollector:
                    ApplyPreset(AgentPresetKind.Advanced);
                    presetKind = AgentPresetKind.PowerupCollector;
                    displayName = "Powerup Collector";
                    powerupPreference = 2.0f;
                    verticalProgressionWeight = 0.95f;
                    riskTolerance = 0.60f;
                    break;

                case AgentPresetKind.RiskTaker:
                    ApplyPreset(AgentPresetKind.Advanced);
                    presetKind = AgentPresetKind.RiskTaker;
                    displayName = "Risk Taker";
                    verticalProgressionWeight = 1.65f;
                    hazardAvoidanceWeight = 0.55f;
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
                MixFloat(targetCommitment);
                MixFloat(targetSwitchThreshold);
                MixFloat(minCommitmentSeconds);
                MixFloat(verticalProgressionWeight);
                MixFloat(widthSafetyWeight);
                MixFloat(recoveryWeight);
                MixFloat(hazardAvoidanceWeight);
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
