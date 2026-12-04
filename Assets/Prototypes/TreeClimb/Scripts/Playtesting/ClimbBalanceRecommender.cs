using System;
using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    [Serializable]
    public sealed class BalanceRecommendation
    {
        public string title;
        public string observation;
        public int sampleSize;
        public string metricSummary;
        public string comparisonBaseline;
        public string confidenceLabel;
        public string possibleExplanation;
        public string suggestedInvestigation;
        public string relatedConfigFields;
    }

    public static class ClimbBalanceRecommender
    {
        public static List<BalanceRecommendation> GenerateRecommendations(PlaytestSessionData data)
        {
            var list = new List<BalanceRecommendation>();
            if (data == null || data.runs.Count == 0) return list;

            // Only evaluate non-diagnostic, non-mixed natural runs for general recommendations unless exclusively scenario runs exist
            var naturalRuns = new List<ClimbRunSummary>();
            for (int i = 0; i < data.runs.Count; i++)
            {
                var r = data.runs[i];
                if (!r.isMixedControl && !r.isDiagnosticScenario && !r.isInitializedDifficultyScenario)
                    naturalRuns.Add(r);
            }
            if (naturalRuns.Count == 0) naturalRuns.AddRange(data.runs);

            // 1. Beginner opening stage mortality check
            int beginnerRuns = 0, beginnerEarlyDeaths = 0;
            int advancedRuns = 0, advancedScoresOver5k = 0;
            for (int i = 0; i < naturalRuns.Count; i++)
            {
                var r = naturalRuns[i];
                if (r.agentPreset == AgentPresetKind.Beginner)
                {
                    beginnerRuns++;
                    if (r.finalScore < 1000 && r.terminationReason == RunTerminationReason.Death)
                        beginnerEarlyDeaths++;
                }
                else if (r.agentPreset == AgentPresetKind.Advanced || r.agentPreset == AgentPresetKind.Expert)
                {
                    advancedRuns++;
                    if (r.finalScore >= 5000) advancedScoresOver5k++;
                }
            }

            if (beginnerRuns >= 5 && (beginnerEarlyDeaths / (float)beginnerRuns) > 0.70f)
            {
                list.Add(new BalanceRecommendation
                {
                    title = "High Early Mortality on Beginner Profile",
                    observation = $"{beginnerEarlyDeaths}/{beginnerRuns} Beginner runs ended below score 1,000.",
                    sampleSize = beginnerRuns,
                    metricSummary = $"{beginnerEarlyDeaths * 100f / beginnerRuns:F1}% death rate < 1,000 score",
                    comparisonBaseline = "Expected smooth early ramp in opening stage (< 50%)",
                    confidenceLabel = beginnerRuns >= 15 ? "Moderate" : "Preliminary (Low N)",
                    possibleExplanation = "Early platform gaps, branch width, or breakable/enemy intro may punish slow steering corrections.",
                    suggestedInvestigation = "Inspect Beginner jump failures below score 1,000 in Failure Investigation tab.",
                    relatedConfigFields = "GameplayProfile.stages[0].minimumVerticalSpacing / GameplayProfile.platforms.branchLength"
                });
            }

            if (advancedRuns >= 5 && advancedScoresOver5k == advancedRuns)
            {
                list.Add(new BalanceRecommendation
                {
                    title = "High Survival Ceiling for Advanced/Expert Agents",
                    observation = $"All {advancedRuns} Advanced/Expert runs cleared score 5,000.",
                    sampleSize = advancedRuns,
                    metricSummary = "100% pass rate above score 5,000",
                    comparisonBaseline = "Typical challenge transition near 2,500–10,000",
                    confidenceLabel = advancedRuns >= 15 ? "Moderate" : "Preliminary",
                    possibleExplanation = "Early/mid stages have low hazard density or abundant recovery paths for fast steering.",
                    suggestedInvestigation = "Evaluate high-difficulty stages (25,000+) and moving-platform ratios.",
                    relatedConfigFields = "GameplayProfile.patterns.frequencyMultiplier / GameplayStage.enemyChance"
                });
            }

            // 2. Stage conditional mortality outliers
            for (int i = 0; i < data.stageBuckets.Count; i++)
            {
                var st = data.stageBuckets[i];
                if (st.runsReaching < 5) continue;
                float deathRate = 1f - st.ConditionalSurvivalRate;
                if (deathRate > 0.65f)
                {
                    list.Add(new BalanceRecommendation
                    {
                        title = $"Elevated Conditional Mortality in Stage {st.stageName} ({st.stageMinimumScore}+)",
                        observation = $"{st.stageName} recorded {st.deathsInStage} deaths across {st.runsReaching} runs reaching the stage.",
                        sampleSize = st.runsReaching,
                        metricSummary = $"{deathRate * 100f:F1}% stage mortality ({st.DeathsPerMinute:F2} deaths/sim-min)",
                        comparisonBaseline = "Other adequately sampled stages",
                        confidenceLabel = st.runsReaching >= 15 ? "Moderate-High" : "Preliminary (Small Stage Sample)",
                        possibleExplanation = "Jump spacing, enemy chance, or shooter pressure spikes sharply at this threshold.",
                        suggestedInvestigation = $"Filter Death Events & Patterns at stage score >= {st.stageMinimumScore}.",
                        relatedConfigFields = $"GameplayStage (minimumScore={st.stageMinimumScore}).enemyChance / patternSettings"
                    });
                }
            }

            // 3. Pattern completion outlier analysis (weighted by encounter sample size)
            var patTotal = new Dictionary<string, int>(StringComparer.Ordinal);
            var patFail = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var p in data.patterns)
            {
                if (p.usedRocketBypass || p.outcome == PatternTraversalOutcome.Interrupted) continue;
                patTotal.TryGetValue(p.patternId, out int t);
                patTotal[p.patternId] = t + 1;
                if (p.outcome == PatternTraversalOutcome.Failed)
                {
                    patFail.TryGetValue(p.patternId, out int f);
                    patFail[p.patternId] = f + 1;
                }
            }

            foreach (var kv in patTotal)
            {
                if (kv.Value < 5) continue;
                patFail.TryGetValue(kv.Key, out int fCount);
                float failRate = fCount / (float)kv.Value;
                if (failRate >= 0.45f)
                {
                    list.Add(new BalanceRecommendation
                    {
                        title = $"High Failure Rate in Pattern '{kv.Key}'",
                        observation = $"{kv.Key} ended in failure on {fCount}/{kv.Value} non-bypassed traversals.",
                        sampleSize = kv.Value,
                        metricSummary = $"{(1f - failRate) * 100f:F1}% completion rate",
                        comparisonBaseline = "Peer patterns with adequate samples",
                        confidenceLabel = kv.Value >= 15 ? "Moderate" : "Preliminary",
                        possibleExplanation = "Transition geometry, moving timing, or hazard combination produces tight margins.",
                        suggestedInvestigation = $"Inspect '{kv.Key}' with Oracle agent and review Pattern Analytics breakdown.",
                        relatedConfigFields = $"GameplayProfile.patterns.definitions['{kv.Key}']"
                    });
                }
            }

            // 4. Rocket exit death spike
            int rocketActivations = 0, rocketExitDeaths = 0;
            for (int i = 0; i < data.powerups.Count; i++)
            {
                if (data.powerups[i].kind != ClimbPowerup.Rocket || !data.powerups[i].collected) continue;
                rocketActivations++;
                if (data.powerups[i].diedShortlyAfterExpiry) rocketExitDeaths++;
            }
            if (rocketActivations >= 5 && (rocketExitDeaths / (float)rocketActivations) > 0.35f)
            {
                list.Add(new BalanceRecommendation
                {
                    title = "Frequent Deaths Shortly After Rocket Exit",
                    observation = $"{rocketExitDeaths}/{rocketActivations} collected Rockets were followed by a death shortly after expiry.",
                    sampleSize = rocketActivations,
                    metricSummary = $"{rocketExitDeaths * 100f / rocketActivations:F1}% post-rocket mortality",
                    comparisonBaseline = "Expected < 20% post-powerup failure",
                    confidenceLabel = rocketActivations >= 12 ? "Moderate" : "Preliminary",
                    possibleExplanation = "Player exit velocity, landing coverage, or post-rocket enemies leave small recovery margin.",
                    suggestedInvestigation = "Run 'Powerup: Rocket Recovery' scenario with Expert and inspect trajectories.",
                    relatedConfigFields = "PowerupsTuning.rocketExitProtection / rocketSteeringMultiplier"
                });
            }

            return list;
        }
    }
}
