using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TreeClimb.Editor
{
    public sealed class BalanceLabAnalyticsTab
    {
        public enum AnalyticsSubView
        {
            RunHistory = 0,
            DifficultyStages = 1,
            Patterns = 2,
            Enemies = 3,
            Powerups = 4,
            ProfileCompare = 5,
            SpatialHeatmaps = 6
        }

        AnalyticsSubView subView = AnalyticsSubView.DifficultyStages;
        Vector2 listScroll;
        int compareProfileA;
        int compareProfileB = 1;
        readonly List<BarChartEntry> chartScratch = new List<BarChartEntry>(16);
        readonly List<float> xCurve = new List<float>(16);
        readonly List<float> yCurve = new List<float>(16);
        readonly List<Vector2> heatPoints = new List<Vector2>(256);

        public void Draw(ClimbBalanceLabWindow window, IReadOnlyList<ClimbRunSummary> filteredRuns, PlaytestSessionData session)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Analytics & Profile Comparison", EditorStyles.boldLabel);
            if (GUILayout.Button("Export CSV / JSON / MD", GUILayout.Width(175)) && session != null && session.runs.Count > 0)
            {
                var recs = ClimbBalanceRecommender.GenerateRecommendations(session);
                string dir = ClimbDataExporter.ExportSession(session, recs);
                EditorUtility.DisplayDialog("Export Complete", "Saved playtest analytics to:\n" + dir, "OK");
            }
            if (GUILayout.Button("Open Output Folder", GUILayout.Width(145)))
            {
                string root = ClimbDataExporter.GetDefaultOutputRoot();
                Directory.CreateDirectory(root);
                EditorUtility.RevealInFinder(root);
            }
            EditorGUILayout.EndHorizontal();

            subView = (AnalyticsSubView)GUILayout.Toolbar((int)subView, new[]
            {
                "Run History", "Difficulty", "Patterns", "Enemies", "Powerups", "Profile Diff", "Heatmaps"
            });
            EditorGUILayout.Space(4);

            if (session == null || filteredRuns == null || filteredRuns.Count == 0)
            {
                BalanceLabCharts.DrawEmptyState("No Recorded Data", "Run a Live Spectator session or Experiment batch to populate analytics.");
                return;
            }

            switch (subView)
            {
                case AnalyticsSubView.RunHistory: DrawRunHistory(window, filteredRuns); break;
                case AnalyticsSubView.DifficultyStages: DrawDifficultyAnalytics(session); break;
                case AnalyticsSubView.Patterns: DrawPatternAnalytics(session); break;
                case AnalyticsSubView.Enemies: DrawEnemyAnalytics(session); break;
                case AnalyticsSubView.Powerups: DrawPowerupAnalytics(session); break;
                case AnalyticsSubView.ProfileCompare: DrawProfileComparison(window, filteredRuns); break;
                case AnalyticsSubView.SpatialHeatmaps: DrawHeatmaps(session); break;
            }
        }

        void DrawRunHistory(ClimbBalanceLabWindow window, IReadOnlyList<ClimbRunSummary> runs)
        {
            listScroll = EditorGUILayout.BeginScrollView(listScroll, GUILayout.Height(360));
            for (int i = runs.Count - 1; i >= 0; i--)
            {
                var r = runs[i];
                EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
                string flags = (r.isMixedControl ? "[MIXED] " : "") + (r.isDiagnosticScenario ? "[DIAG] " : "");
                EditorGUILayout.LabelField($"{flags}{r.runId} | {r.agentName} | {r.gameplayProfileName} | Score={r.finalScore} | {r.simulatedDuration:F1}s | {r.deathCause}", EditorStyles.miniLabel);
                if (r.terminationReason == RunTerminationReason.Death && GUILayout.Button("Inspect", GUILayout.Width(65)))
                    window.InspectRunFailure(r.runId);
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();
        }

        void DrawDifficultyAnalytics(PlaytestSessionData session)
        {
            EditorGUILayout.LabelField("Stage-by-Stage Progression (Conditional denominators shown explicitly)", EditorStyles.boldLabel);
            xCurve.Clear();
            yCurve.Clear();
            for (int i = 0; i < session.stageBuckets.Count; i++)
            {
                var s = session.stageBuckets[i];
                xCurve.Add(s.stageMinimumScore);
                yCurve.Add(s.ConditionalSurvivalRate);
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.LabelField(
                    $"Stage {s.stageMinimumScore,6}+ ({s.stageName}): Reaching N={s.runsReaching} | Survived={s.runsSurviving} ({s.ConditionalSurvivalRate * 100f:F1}%) | Deaths={s.deathsInStage} | Landing={s.LandingSuccessRate * 100f:F1}% ({s.landingsSucceeded}/{s.landingsAttempted}) | Deaths/min={s.DeathsPerMinute:F2}",
                    EditorStyles.miniLabel);
                if (s.breakableLandings > 0 || s.postBreakFailures > 0)
                    EditorGUILayout.LabelField(
                        $"    Breakables: Landed={s.breakableLandings}, PostBreakOk={s.postBreakSuccesses}, PostBreakFail={s.postBreakFailures}, BrkDeaths={s.breakableAssociatedDeaths} | Biomes Enemy LF/UF/Can/Sky={s.lowerForestEnemies}/{s.upperForestEnemies}/{s.canopyEnemies}/{s.skyEnemies}",
                        EditorStyles.miniLabel);
                EditorGUILayout.EndVertical();
            }
            BalanceLabCharts.DrawSurvivalCurve("Conditional Survival by Stage Score", xCurve, yCurve);
        }

        void DrawPatternAnalytics(PlaytestSessionData session)
        {
            var stats = new Dictionary<string, (int entered, int completed, int failed, int bypassed)>(StringComparer.Ordinal);
            for (int i = 0; i < session.patterns.Count; i++)
            {
                var p = session.patterns[i];
                stats.TryGetValue(p.patternId, out var cur);
                cur.entered++;
                if (p.outcome == PatternTraversalOutcome.Completed) cur.completed++;
                else if (p.outcome == PatternTraversalOutcome.Failed) cur.failed++;
                else if (p.outcome == PatternTraversalOutcome.BypassedByRocket) cur.bypassed++;
                stats[p.patternId] = cur;
            }

            chartScratch.Clear();
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Pattern Completion (Bypassed-by-Rocket separated from true completion)", EditorStyles.boldLabel);
            foreach (var kv in stats)
            {
                var v = kv.Value;
                int nonBypassed = Mathf.Max(0, v.entered - v.bypassed);
                float rate = nonBypassed > 0 ? v.completed * 100f / nonBypassed : 0f;
                string lowSample = nonBypassed < 5 ? " [LOW N]" : "";
                EditorGUILayout.LabelField($"{kv.Key,-22} | Ent={v.entered,3} Comp={v.completed,3} Fail={v.failed,3} RocketBypass={v.bypassed,2} | CompRate={rate,5:F1}%{lowSample}", EditorStyles.miniLabel);
                chartScratch.Add(new BarChartEntry
                {
                    label = kv.Key,
                    value = rate,
                    valueText = $"{rate:F0}% (n={nonBypassed})",
                    color = rate < 50f ? new Color(0.92f, 0.38f, 0.25f) : new Color(0.32f, 0.82f, 0.45f)
                });
            }
            EditorGUILayout.EndVertical();
            BalanceLabCharts.DrawHorizontalBarChart("Pattern Completion Rates", "%", chartScratch);
        }

        void DrawEnemyAnalytics(PlaytestSessionData session)
        {
            var counts = new Dictionary<PlatformEnemyType, (int total, int stomps, int hits)>();
            for (int i = 0; i < session.enemies.Count; i++)
            {
                var e = session.enemies[i];
                counts.TryGetValue(e.enemyType, out var c);
                c.total++;
                if (e.stomped) c.stomps++;
                if (e.causedDamageOrDeath) c.hits++;
                counts[e.enemyType] = c;
            }
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField($"Recorded Enemy Interactions: {session.enemies.Count}", EditorStyles.boldLabel);
            foreach (var kv in counts)
                EditorGUILayout.LabelField($"{kv.Key,-10} | Encounters={kv.Value.total,4} | Stomps={kv.Value.stomps,4} | Hits/Deaths={kv.Value.hits,4}", EditorStyles.miniLabel);

            int lf = 0, uf = 0, can = 0, sky = 0, shViol = 0, brkGen = 0, brkLand = 0, postOk = 0, postFail = 0, brkCorr = 0;
            for (int i = 0; i < session.runs.Count; i++)
            {
                var r = session.runs[i];
                lf += r.lowerForestEnemies; uf += r.upperForestEnemies; can += r.canopyEnemies; sky += r.skyEnemies;
                shViol += r.earlyShooterViolations;
                brkGen += r.breakablesGenerated; brkLand += r.breakablesLanded;
                postOk += r.postBreakContinuationsSucceeded; postFail += r.postBreakContinuationsFailed;
                brkCorr += r.breakableFairnessCorrections;
            }
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField($"Biome Enemy Totals: LowerForest={lf} | UpperForest={uf} | Canopy={can} | Sky={sky} | EarlyShooterViolations={shViol}", EditorStyles.miniLabel);
            EditorGUILayout.LabelField($"Breakable Fairness: Gen={brkGen} | Landed={brkLand} | PostBreakOk={postOk} | PostBreakFail={postFail} | Corrections={brkCorr}", EditorStyles.miniLabel);
            EditorGUILayout.EndVertical();
        }

        void DrawPowerupAnalytics(PlaytestSessionData session)
        {
            var counts = new Dictionary<ClimbPowerup, (int avail, int coll, int postDeaths, float gainSum)>();
            for (int i = 0; i < session.powerups.Count; i++)
            {
                var p = session.powerups[i];
                counts.TryGetValue(p.kind, out var c);
                c.avail++;
                if (p.collected) { c.coll++; c.gainSum += p.altitudeGainedAfter; }
                if (p.diedShortlyAfterExpiry) c.postDeaths++;
                counts[p.kind] = c;
            }
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Powerup Usage & Post-Expiry Outcomes", EditorStyles.boldLabel);
            foreach (var kv in counts)
            {
                float avgGain = kv.Value.coll > 0 ? kv.Value.gainSum / kv.Value.coll : 0f;
                EditorGUILayout.LabelField($"{kv.Key,-8} | Events={kv.Value.avail,4} | Collected={kv.Value.coll,4} | AvgGain={avgGain:F1}m | DiedSoonAfter={kv.Value.postDeaths}", EditorStyles.miniLabel);
            }
            EditorGUILayout.EndVertical();
        }

        void DrawProfileComparison(ClimbBalanceLabWindow window, IReadOnlyList<ClimbRunSummary> runs)
        {
            var gps = window.GameplayProfiles;
            if (gps.Count < 2)
            {
                EditorGUILayout.HelpBox("Need at least two GameplayProfile assets to run side-by-side comparison.", MessageType.Info);
                return;
            }

            string[] gpNames = new string[gps.Count];
            for (int i = 0; i < gps.Count; i++) gpNames[i] = gps[i].name;
            compareProfileA = EditorGUILayout.Popup("Profile A", Mathf.Clamp(compareProfileA, 0, gps.Count - 1), gpNames);
            compareProfileB = EditorGUILayout.Popup("Profile B", Mathf.Clamp(compareProfileB, 0, gps.Count - 1), gpNames);
            var a = gps[compareProfileA];
            var b = gps[compareProfileB];

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField($"Field Diff: {a.name} vs {b.name}", EditorStyles.boldLabel);
            CompareField("Bounce Speed", a.player.bounceSpeed, b.player.bounceSpeed);
            CompareField("Move Speed", a.player.moveSpeed, b.player.moveSpeed);
            CompareField("Min Vertical Spacing", a.platforms.minimumVerticalSpacing, b.platforms.minimumVerticalSpacing);
            CompareField("Max Vertical Spacing", a.platforms.maximumVerticalSpacing, b.platforms.maximumVerticalSpacing);
            CompareField("Moving Speed", a.platforms.platformMovementSpeed, b.platforms.platformMovementSpeed);
            CompareField("Pattern Frequency", a.patterns != null ? a.patterns.frequencyMultiplier : 0f, b.patterns != null ? b.patterns.frequencyMultiplier : 0f);
            CompareField("Stages Count", a.stages.Count, b.stages.Count);

            if (GUILayout.Button($"Clone '{a.name}' as Experimental Variant Asset"))
            {
                string src = AssetDatabase.GetAssetPath(a);
                string dst = AssetDatabase.GenerateUniqueAssetPath(src.Replace(".asset", "_Experimental.asset"));
                AssetDatabase.CopyAsset(src, dst);
                AssetDatabase.SaveAssets();
                window.RefreshAssets();
            }
            EditorGUILayout.EndVertical();
        }

        static void CompareField(string label, float a, float b)
        {
            if (Mathf.Approximately(a, b)) return;
            EditorGUILayout.LabelField($"• {label}: {a:F2}  vs  {b:F2}", EditorStyles.miniLabel);
        }

        void DrawHeatmaps(PlaytestSessionData session)
        {
            heatPoints.Clear();
            for (int i = 0; i < session.spatialSamples.Count; i++)
            {
                if (!session.spatialSamples[i].isDeathSample)
                    heatPoints.Add(session.spatialSamples[i].platformRelativeOffset);
            }
            BalanceLabCharts.DrawSpatialHeatmap("Landing Error Heatmap (Normalized Branch X vs Jump Height Gap)",
                "Normalized Branch X", "Jump dY (m)", heatPoints, new Vector2(-1.2f, -2f), new Vector2(1.2f, 4f), 12, 8, new Color(0.25f, 0.85f, 0.45f));

            heatPoints.Clear();
            for (int i = 0; i < session.spatialSamples.Count; i++)
            {
                if (session.spatialSamples[i].isDeathSample)
                    heatPoints.Add(session.spatialSamples[i].screenNormalizedPos);
            }
            BalanceLabCharts.DrawSpatialHeatmap("Death Screen-Relative Position Heatmap",
                "Screen X [-1..+1]", "Camera Relative Y (m)", heatPoints, new Vector2(-1f, -8f), new Vector2(1f, 8f), 12, 8, new Color(0.95f, 0.3f, 0.25f));
        }
    }
}
