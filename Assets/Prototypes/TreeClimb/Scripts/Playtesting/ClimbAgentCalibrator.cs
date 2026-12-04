using System;
using System.Collections.Generic;
using System.Text;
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

    [Serializable]
    public struct CalibrationParameterSet
    {
        public float verticalProgressionWeight;
        public float widthSafetyWeight;
        public float hazardAvoidanceWeight;
        public float powerupPreference;
        public float enemyStompPreference;
        public float breakableCaution;
        public float recoveryAggressiveness;
        public float targetCommitment;
        public float targetSwitchThreshold;
        public float revisitPenaltyWeight;
        public float exitVelocityWeight;
        public float riskTolerance;
        public float projectileSafetyMargin;

        public static CalibrationParameterSet FromProfile(ClimbAgentProfile p)
        {
            if (p == null) return default;
            return new CalibrationParameterSet
            {
                verticalProgressionWeight = p.verticalProgressionWeight,
                widthSafetyWeight = p.widthSafetyWeight,
                hazardAvoidanceWeight = p.hazardAvoidanceWeight,
                powerupPreference = p.powerupPreference,
                enemyStompPreference = p.enemyStompPreference,
                breakableCaution = p.breakableCaution,
                recoveryAggressiveness = p.recoveryAggressiveness,
                targetCommitment = p.targetCommitment,
                targetSwitchThreshold = p.targetSwitchThreshold,
                revisitPenaltyWeight = p.revisitPenaltyWeight,
                exitVelocityWeight = p.exitVelocityWeight,
                riskTolerance = p.riskTolerance,
                projectileSafetyMargin = p.projectileSafetyMargin
            };
        }

        public void ApplyToProfile(ClimbAgentProfile p)
        {
            if (p == null) return;
            p.verticalProgressionWeight = Mathf.Clamp(verticalProgressionWeight, 0.2f, 3f);
            p.widthSafetyWeight = Mathf.Clamp(widthSafetyWeight, 0.1f, 3f);
            p.hazardAvoidanceWeight = Mathf.Clamp(hazardAvoidanceWeight, 0.2f, 3f);
            p.powerupPreference = Mathf.Clamp(powerupPreference, 0.1f, 2f);
            p.enemyStompPreference = Mathf.Clamp(enemyStompPreference, 0f, 2f);
            p.breakableCaution = Mathf.Clamp(breakableCaution, 0f, 2f);
            p.recoveryAggressiveness = Mathf.Clamp(recoveryAggressiveness, 0.2f, 2f);
            p.targetCommitment = Mathf.Clamp01(targetCommitment);
            p.targetSwitchThreshold = Mathf.Clamp(targetSwitchThreshold, 0.05f, 1.5f);
            p.revisitPenaltyWeight = Mathf.Clamp(revisitPenaltyWeight, 0f, 3f);
            p.exitVelocityWeight = Mathf.Clamp(exitVelocityWeight, 0f, 2f);
            p.riskTolerance = Mathf.Clamp01(riskTolerance);
            p.projectileSafetyMargin = Mathf.Clamp(projectileSafetyMargin, 0.15f, 1.5f);
        }
    }

    [Serializable]
    public struct CalibrationFitnessBreakdown
    {
        public int runCount;
        public float medianScore;
        public float meanScore;
        public float trimmedMeanScore;
        public float p25Score;
        public float bestScore;
        public float meanDuration;
        public float landingSuccessRate;
        public float emergencyRecoveryRate;
        public float watchdogRate;
        public float meanDecisionMs;
        public float compositeFitness;
    }

    [Serializable]
    public sealed class CalibrationReport
    {
        public string baseProfileName;
        public int[] calibrationSeeds;
        public int[] validationSeeds;
        public int[] unseenEvalSeeds;
        public CalibrationParameterSet baselineParams;
        public CalibrationParameterSet bestParams;
        public CalibrationFitnessBreakdown baselineCalib;
        public CalibrationFitnessBreakdown bestCalib;
        public CalibrationFitnessBreakdown baselineValid;
        public CalibrationFitnessBreakdown bestValid;
        public CalibrationFitnessBreakdown baselineUnseen;
        public CalibrationFitnessBreakdown bestUnseen;
        public int totalEvaluatedRuns;
        public double wallClockSeconds;
        public bool acceptedImprovement;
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

        public static CalibrationFitnessBreakdown ComputeCompositeFitness(IReadOnlyList<ClimbRunSummary> runs, int startIndex, int count)
        {
            var res = new CalibrationFitnessBreakdown();
            if (runs == null || count <= 0 || startIndex < 0 || startIndex + count > runs.Count)
                return res;

            var scores = new List<float>(count);
            double durSum = 0.0;
            double msSum = 0.0;
            int landOk = 0, landTry = 0;
            int recoveries = 0, missed = 0;
            int watchdogs = 0;

            for (int i = startIndex; i < startIndex + count; i++)
            {
                var r = runs[i];
                scores.Add(r.finalScore);
                durSum += r.simulatedDuration;
                msSum += r.avgDecisionMs;
                landOk += r.successfulLandings;
                landTry += r.attemptedLandings;
                recoveries += r.recoveredMistakes;
                missed += r.missedIntendedTargets;
                if (r.terminationReason == RunTerminationReason.NoProgressWatchdog) watchdogs++;
            }

            var st = ClimbStatistics.ComputeDescriptive(scores);
            scores.Sort();

            // Trimmed mean drops single highest & single lowest outlier when N >= 4
            float trimmedMean = st.mean;
            if (scores.Count >= 4)
            {
                double tSum = 0.0;
                for (int i = 1; i < scores.Count - 1; i++) tSum += scores[i];
                trimmedMean = (float)(tSum / (scores.Count - 2));
            }

            float landRate = landTry > 0 ? Mathf.Clamp01(landOk / (float)landTry) : 0f;
            float recRate = missed > 0 ? Mathf.Clamp01(recoveries / (float)missed) : 1f;
            float wdRate = watchdogs / (float)count;
            float meanDur = (float)(durSum / count);
            float meanMs = (float)(msSum / count);

            // Multi-seed composite fitness: explicitly rewards median, lower-quartile consistency, survival & landing accuracy,
            // while strongly penalizing stagnation watchdogs and heavy CPU cost; single-seed max score has zero direct weight.
            float fitness =
                0.40f * st.median +
                0.25f * trimmedMean +
                0.20f * st.p25 +
                120f * meanDur +
                1500f * landRate +
                400f * recRate -
                6000f * wdRate -
                500f * Mathf.Max(0f, meanMs - 1.0f);

            return new CalibrationFitnessBreakdown
            {
                runCount = count,
                medianScore = st.median,
                meanScore = st.mean,
                trimmedMeanScore = trimmedMean,
                p25Score = st.p25,
                bestScore = st.max,
                meanDuration = meanDur,
                landingSuccessRate = landRate,
                emergencyRecoveryRate = recRate,
                watchdogRate = wdRate,
                meanDecisionMs = meanMs,
                compositeFitness = fitness
            };
        }

        public static List<CalibrationParameterSet> GenerateSearchCandidates(
            in CalibrationParameterSet center,
            float stepScale,
            int count,
            System.Random rng)
        {
            var list = new List<CalibrationParameterSet>(count);
            list.Add(center);
            for (int i = 1; i < count; i++)
            {
                var c = center;
                if (i == 1)
                {
                    // More cautious hazard & projectile evasion
                    c.hazardAvoidanceWeight *= 1f + 0.25f * stepScale;
                    c.projectileSafetyMargin *= 1f + 0.20f * stepScale;
                    c.riskTolerance = Mathf.Clamp01(c.riskTolerance - 0.08f * stepScale);
                }
                else if (i == 2)
                {
                    // Faster upward & powerup pursuit
                    c.verticalProgressionWeight *= 1f + 0.22f * stepScale;
                    c.powerupPreference *= 1f + 0.20f * stepScale;
                    c.exitVelocityWeight *= 1f + 0.25f * stepScale;
                }
                else if (i == 3)
                {
                    // Higher safety & anti-loop responsiveness
                    c.widthSafetyWeight *= 1f + 0.22f * stepScale;
                    c.revisitPenaltyWeight *= 1f + 0.25f * stepScale;
                    c.recoveryAggressiveness *= 1f + 0.18f * stepScale;
                }
                else
                {
                    // Bounded random perturbation across multiple axes
                    float Jitter(float scale) => 1f + ((float)rng.NextDouble() * 2f - 1f) * scale * stepScale;
                    c.verticalProgressionWeight *= Jitter(0.22f);
                    c.widthSafetyWeight *= Jitter(0.22f);
                    c.hazardAvoidanceWeight *= Jitter(0.25f);
                    c.powerupPreference *= Jitter(0.20f);
                    c.enemyStompPreference *= Jitter(0.25f);
                    c.breakableCaution *= Jitter(0.25f);
                    c.recoveryAggressiveness *= Jitter(0.20f);
                    c.targetCommitment = Mathf.Clamp01(c.targetCommitment + ((float)rng.NextDouble() * 2f - 1f) * 0.12f * stepScale);
                    c.targetSwitchThreshold *= Jitter(0.25f);
                    c.revisitPenaltyWeight *= Jitter(0.25f);
                    c.exitVelocityWeight *= Jitter(0.25f);
                    c.riskTolerance = Mathf.Clamp01(c.riskTolerance + ((float)rng.NextDouble() * 2f - 1f) * 0.12f * stepScale);
                    c.projectileSafetyMargin *= Jitter(0.22f);
                }
                ClampParams(ref c);
                list.Add(c);
            }
            return list;
        }

        public static bool AreSeedSetsDisjoint(int[] a, int[] b, int[] c)
        {
            var set = new HashSet<int>();
            if (a != null) for (int i = 0; i < a.Length; i++) if (!set.Add(a[i])) return false;
            if (b != null) for (int i = 0; i < b.Length; i++) if (!set.Add(b[i])) return false;
            if (c != null) for (int i = 0; i < c.Length; i++) if (!set.Add(c[i])) return false;
            return true;
        }

        public static ClimbAgentProfile CreateClonedProfile(ClimbAgentProfile baseProfile, in CalibrationParameterSet parameters, string displayName)
        {
            var clone = ScriptableObject.Instantiate(baseProfile);
            clone.hideFlags = HideFlags.HideAndDontSave;
            clone.displayName = displayName;
            parameters.ApplyToProfile(clone);
            return clone;
        }

        public static string FormatReport(CalibrationReport rep)
        {
            if (rep == null) return "No calibration report.";
            var sb = new StringBuilder(1024);
            sb.AppendLine($"=== Automated Agent Calibration Report ({rep.baseProfileName}) ===");
            sb.AppendLine($"Total Runs: {rep.totalEvaluatedRuns} | WallTime: {rep.wallClockSeconds:F1}s | ValidationAccepted: {rep.acceptedImprovement}");
            sb.AppendLine($"Calibration Split (N={rep.calibrationSeeds?.Length ?? 0}): Baseline Fit={rep.baselineCalib.compositeFitness:F0} (Med={rep.baselineCalib.medianScore:F0}) -> Best Fit={rep.bestCalib.compositeFitness:F0} (Med={rep.bestCalib.medianScore:F0})");
            sb.AppendLine($"Validation Split  (N={rep.validationSeeds?.Length ?? 0}): Baseline Fit={rep.baselineValid.compositeFitness:F0} (Med={rep.baselineValid.medianScore:F0}) -> Best Fit={rep.bestValid.compositeFitness:F0} (Med={rep.bestValid.medianScore:F0})");
            sb.AppendLine($"Unseen Eval Split (N={rep.unseenEvalSeeds?.Length ?? 0}): Baseline Med={rep.baselineUnseen.medianScore:F0} Mean={rep.baselineUnseen.meanScore:F0} Land={rep.baselineUnseen.landingSuccessRate * 100f:F1}% -> Calibrated Med={rep.bestUnseen.medianScore:F0} Mean={rep.bestUnseen.meanScore:F0} Land={rep.bestUnseen.landingSuccessRate * 100f:F1}%");
            sb.AppendLine("Parameters (Baseline -> Calibrated):");
            sb.AppendLine($"  vertical={rep.baselineParams.verticalProgressionWeight:F2}->{rep.bestParams.verticalProgressionWeight:F2}, width={rep.baselineParams.widthSafetyWeight:F2}->{rep.bestParams.widthSafetyWeight:F2}, hazard={rep.baselineParams.hazardAvoidanceWeight:F2}->{rep.bestParams.hazardAvoidanceWeight:F2}");
            sb.AppendLine($"  projMargin={rep.baselineParams.projectileSafetyMargin:F2}->{rep.bestParams.projectileSafetyMargin:F2}, powerup={rep.baselineParams.powerupPreference:F2}->{rep.bestParams.powerupPreference:F2}, exitVx={rep.baselineParams.exitVelocityWeight:F2}->{rep.bestParams.exitVelocityWeight:F2}");
            sb.AppendLine($"  stomp={rep.baselineParams.enemyStompPreference:F2}->{rep.bestParams.enemyStompPreference:F2}, revisit={rep.baselineParams.revisitPenaltyWeight:F2}->{rep.bestParams.revisitPenaltyWeight:F2}, riskTol={rep.baselineParams.riskTolerance:F2}->{rep.bestParams.riskTolerance:F2}");
            return sb.ToString();
        }

        static void ClampParams(ref CalibrationParameterSet p)
        {
            p.verticalProgressionWeight = Mathf.Clamp(p.verticalProgressionWeight, 0.35f, 2.5f);
            p.widthSafetyWeight = Mathf.Clamp(p.widthSafetyWeight, 0.25f, 2.5f);
            p.hazardAvoidanceWeight = Mathf.Clamp(p.hazardAvoidanceWeight, 0.45f, 2.8f);
            p.powerupPreference = Mathf.Clamp(p.powerupPreference, 0.25f, 2.0f);
            p.enemyStompPreference = Mathf.Clamp(p.enemyStompPreference, 0f, 1.8f);
            p.breakableCaution = Mathf.Clamp(p.breakableCaution, 0f, 1.6f);
            p.recoveryAggressiveness = Mathf.Clamp(p.recoveryAggressiveness, 0.4f, 2.0f);
            p.targetCommitment = Mathf.Clamp(p.targetCommitment, 0.2f, 0.95f);
            p.targetSwitchThreshold = Mathf.Clamp(p.targetSwitchThreshold, 0.1f, 1.2f);
            p.revisitPenaltyWeight = Mathf.Clamp(p.revisitPenaltyWeight, 0.2f, 2.8f);
            p.exitVelocityWeight = Mathf.Clamp(p.exitVelocityWeight, 0f, 1.8f);
            p.riskTolerance = Mathf.Clamp(p.riskTolerance, 0.1f, 0.9f);
            p.projectileSafetyMargin = Mathf.Clamp(p.projectileSafetyMargin, 0.25f, 1.25f);
        }
    }
}
