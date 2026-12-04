using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TreeClimb.Editor
{
    public sealed class BalanceLabOverviewTab
    {
        readonly List<float> scoreScratch = new List<float>(128);
        readonly List<float> durScratch = new List<float>(128);
        readonly List<BarChartEntry> barScratch = new List<BarChartEntry>(16);

        public void Draw(ClimbBalanceLabWindow window, IReadOnlyList<ClimbRunSummary> filteredRuns, PlaytestSessionData session)
        {
            EditorGUILayout.LabelField("Balance Lab Overview", EditorStyles.boldLabel);

            DrawQuickStartBar(window);
            EditorGUILayout.Space(6);

            if (filteredRuns == null || filteredRuns.Count == 0)
            {
                BalanceLabCharts.DrawEmptyState(
                    "No Playtest Runs Recorded Yet",
                    "Use one of the quick-start buttons above, start a Live Spectator session, or launch a multi-seed experiment in the Experiments tab.");
                return;
            }

            scoreScratch.Clear();
            durScratch.Clear();
            int succ = 0, att = 0, canopy = 0, sky = 0, failedExp = 0;
            float totalSim = 0f, totalReal = 0f;
            var deathCounts = new Dictionary<DeathCauseCategory, int>();
            var agents = new HashSet<string>();
            var gpProfiles = new HashSet<string>();

            for (int i = 0; i < filteredRuns.Count; i++)
            {
                var r = filteredRuns[i];
                scoreScratch.Add(r.finalScore);
                durScratch.Add(r.simulatedDuration);
                succ += r.successfulLandings;
                att += r.attemptedLandings;
                if (r.reachedCanopy) canopy++;
                if (r.reachedSky) sky++;
                if (r.incomplete || r.terminationReason == RunTerminationReason.Error) failedExp++;
                totalSim += r.simulatedDuration;
                totalReal += r.realDuration;
                agents.Add(r.agentName);
                gpProfiles.Add(r.gameplayProfileName);
                if (r.terminationReason == RunTerminationReason.Death)
                {
                    deathCounts.TryGetValue(r.deathCause, out int dc);
                    deathCounts[r.deathCause] = dc + 1;
                }
            }

            var ss = ClimbStatistics.ComputeDescriptive(scoreScratch);
            var ds = ClimbStatistics.ComputeDescriptive(durScratch);
            float landRate = att > 0 ? succ * 100f / att : 0f;

            DeathCauseCategory topDeath = DeathCauseCategory.Unknown;
            int topDeathCount = 0;
            foreach (var kv in deathCounts)
            {
                if (kv.Value > topDeathCount) { topDeath = kv.Key; topDeathCount = kv.Value; }
            }

            // KPI Summary Card
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField($"Runs: {filteredRuns.Count} (Incomplete/Err: {failedExp}) | Agents: {string.Join(", ", agents)} | Profiles: {string.Join(", ", gpProfiles)}", EditorStyles.miniLabel);
            EditorGUILayout.LabelField($"Score -> Median: {ss.median:F0} | Mean: {ss.mean:F0} | Max: {ss.max:F0} | P10/P25/P75/P90: {ss.p10:F0} / {ss.p25:F0} / {ss.p75:F0} / {ss.p90:F0}");
            EditorGUILayout.LabelField($"Median Duration: {ds.median:F2}s | Landing Success: {landRate:F1}% ({succ}/{att}) | Canopy Reach: {canopy * 100f / filteredRuns.Count:F1}% | Sky Reach: {sky * 100f / filteredRuns.Count:F1}%");
            EditorGUILayout.LabelField($"Top Death Cause: {topDeath} ({topDeathCount}) | Total Sim Time: {totalSim:F1}s | Real Exec Time: {totalReal:F1}s");
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(4);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            BalanceLabCharts.DrawHistogram("Score Distribution", "pts", scoreScratch, 10, new Color(0.28f, 0.72f, 0.95f));
            EditorGUILayout.EndVertical();

            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            barScratch.Clear();
            foreach (var kv in deathCounts)
            {
                barScratch.Add(new BarChartEntry
                {
                    label = kv.Key.ToString(),
                    value = kv.Value,
                    valueText = kv.Value.ToString(),
                    color = new Color(0.92f, 0.35f, 0.30f)
                });
            }
            barScratch.Sort((a, b) => b.value.CompareTo(a.value));
            BalanceLabCharts.DrawHorizontalBarChart("Death Causes", "count", barScratch);
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();

            DrawTournamentLeaderboard(filteredRuns);
            DrawRecommendations(session);
        }

        void DrawQuickStartBar(ClimbBalanceLabWindow window)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Quick Start Workflows", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Start Live Expert Demo")) window.QuickStartSpectator(AgentPresetKind.Expert);
            if (GUILayout.Button("Run Beginner Batch (10x)")) window.QuickRunPresetBatch(AgentPresetKind.Beginner, 10);
            if (GUILayout.Button("Compare Default Agents (5x)")) window.QuickCompareDefaultAgents(5);
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Test All 12 Patterns (3x)")) window.QuickTestAllPatterns(3);
            if (GUILayout.Button("Run High-Difficulty Scenarios")) window.QuickRunHighDifficulty(3);
            if (GUILayout.Button("Open Latest Failure")) window.OpenLatestFailure();
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        void DrawTournamentLeaderboard(IReadOnlyList<ClimbRunSummary> runs)
        {
            var groups = new Dictionary<string, List<ClimbRunSummary>>(StringComparer.Ordinal);
            for (int i = 0; i < runs.Count; i++)
            {
                string key = runs[i].agentName + (runs[i].perceptionMode == AgentPerceptionMode.Oracle ? " [ORACLE - Privileged]" : "");
                if (!groups.TryGetValue(key, out var list))
                {
                    list = new List<ClimbRunSummary>();
                    groups[key] = list;
                }
                list.Add(runs[i]);
            }

            EditorGUILayout.Space(4);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Agent Leaderboard (HumanLike vs Oracle Privilege Separated)", EditorStyles.boldLabel);
            foreach (var kv in groups)
            {
                var sc = new List<float>(kv.Value.Count);
                int ok = 0, tot = 0, pC = 0, pE = 0;
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    sc.Add(kv.Value[i].finalScore);
                    ok += kv.Value[i].successfulLandings;
                    tot += kv.Value[i].attemptedLandings;
                    pC += kv.Value[i].patternsCompleted;
                    pE += kv.Value[i].patternsEntered;
                }
                var st = ClimbStatistics.ComputeDescriptive(sc);
                float lr = tot > 0 ? ok * 100f / tot : 0f;
                float pr = pE > 0 ? pC * 100f / pE : 0f;
                EditorGUILayout.LabelField($"{kv.Key,-34} | Runs={kv.Value.Count,3} | Med={st.median,6:F0} | Mean={st.mean,6:F0} | Max={st.max,6:F0} | Land={lr,5:F1}% | PatComp={pr,5:F1}%", EditorStyles.miniLabel);
            }
            EditorGUILayout.EndVertical();
        }

        void DrawRecommendations(PlaytestSessionData session)
        {
            var recs = ClimbBalanceRecommender.GenerateRecommendations(session);
            EditorGUILayout.Space(4);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField($"Investigative Balance Recommendations ({recs.Count})", EditorStyles.boldLabel);
            if (recs.Count == 0)
            {
                EditorGUILayout.LabelField("No balance anomalies flagged in the current sample (more runs may be needed).", EditorStyles.miniLabel);
            }
            else
            {
                for (int i = 0; i < recs.Count; i++)
                {
                    var r = recs[i];
                    EditorGUILayout.LabelField($"• {r.title} [N={r.sampleSize}, {r.confidenceLabel}]", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField($"   {r.observation} ({r.metricSummary}) -> {r.suggestedInvestigation}", EditorStyles.wordWrappedMiniLabel);
                    EditorGUILayout.LabelField($"   Config: {r.relatedConfigFields}", EditorStyles.miniLabel);
                }
            }
            EditorGUILayout.EndVertical();
        }
    }
}
