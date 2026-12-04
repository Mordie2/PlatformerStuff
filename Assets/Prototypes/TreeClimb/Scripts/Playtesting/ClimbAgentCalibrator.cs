using System;
using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    [Serializable]
    public struct AgentCalibrationCandidate
    {
        public float steeringAccuracy;
        public float targetCommitment;
        public float hazardAvoidanceWeight;
        public float verticalProgressionWeight;
        public float evalMeanScore;
        public float evalLandingRate;
    }

    public static class ClimbAgentCalibrator
    {
        public static List<AgentCalibrationCandidate> BuildBoundedSearchGrid(ClimbAgentProfile baseline, int maxCandidates = 6)
        {
            var list = new List<AgentCalibrationCandidate>(maxCandidates);
            if (baseline == null) return list;

            list.Add(new AgentCalibrationCandidate
            {
                steeringAccuracy = baseline.steeringAccuracy,
                targetCommitment = baseline.targetCommitment,
                hazardAvoidanceWeight = baseline.hazardAvoidanceWeight,
                verticalProgressionWeight = baseline.verticalProgressionWeight
            });

            float[] deltas = { 0.85f, 1.15f };
            for (int i = 0; i < deltas.Length && list.Count < maxCandidates; i++)
            {
                list.Add(new AgentCalibrationCandidate
                {
                    steeringAccuracy = Mathf.Clamp01(baseline.steeringAccuracy),
                    targetCommitment = Mathf.Clamp01(baseline.targetCommitment * deltas[i]),
                    hazardAvoidanceWeight = Mathf.Clamp(baseline.hazardAvoidanceWeight * deltas[i], 0.1f, 3f),
                    verticalProgressionWeight = Mathf.Clamp(baseline.verticalProgressionWeight, 0.2f, 3f)
                });
            }

            if (list.Count < maxCandidates)
            {
                list.Add(new AgentCalibrationCandidate
                {
                    steeringAccuracy = Mathf.Clamp01(baseline.steeringAccuracy),
                    targetCommitment = baseline.targetCommitment,
                    hazardAvoidanceWeight = Mathf.Clamp(baseline.hazardAvoidanceWeight * 1.25f, 0.1f, 3f),
                    verticalProgressionWeight = Mathf.Clamp(baseline.verticalProgressionWeight * 0.9f, 0.2f, 3f)
                });
            }
            return list;
        }

        public static void ApplyCandidateToProfile(ClimbAgentProfile target, in AgentCalibrationCandidate c)
        {
            if (target == null) return;
            target.steeringAccuracy = c.steeringAccuracy;
            target.targetCommitment = c.targetCommitment;
            target.hazardAvoidanceWeight = c.hazardAvoidanceWeight;
            target.verticalProgressionWeight = c.verticalProgressionWeight;
        }
    }
}
