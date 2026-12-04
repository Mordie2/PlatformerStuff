using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace TreeClimb
{
    public static class ClimbDataExporter
    {
        public static string GetDefaultOutputRoot()
        {
            string projectRoot = Directory.GetParent(Application.dataPath)?.FullName ?? Environment.CurrentDirectory;
            return Path.Combine(projectRoot, "PlaytestResults");
        }

        public static string ExportSession(
            PlaytestSessionData session,
            IReadOnlyList<BalanceRecommendation> recommendations = null,
            string customOutputDir = null)
        {
            if (session == null) return string.Empty;
            string root = string.IsNullOrEmpty(customOutputDir) ? GetDefaultOutputRoot() : customOutputDir;
            string dir = Path.Combine(root, string.IsNullOrEmpty(session.metadata.sessionId)
                ? DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)
                : session.metadata.sessionId);
            Directory.CreateDirectory(dir);

            WriteRunsCsv(session, Path.Combine(dir, "runs.csv"));
            WriteJumpsCsv(session, Path.Combine(dir, "jumps.csv"));
            WritePatternsCsv(session, Path.Combine(dir, "patterns.csv"));
            WriteEnemiesCsv(session, Path.Combine(dir, "enemies.csv"));
            WritePowerupsCsv(session, Path.Combine(dir, "powerups.csv"));
            WriteStagesCsv(session, Path.Combine(dir, "stages.csv"));
            WriteDeathsCsv(session, Path.Combine(dir, "deaths.csv"));
            WriteComparisonsCsv(session, Path.Combine(dir, "comparisons.csv"));
            File.WriteAllText(Path.Combine(dir, "session.json"), JsonUtility.ToJson(session, true));
            File.WriteAllText(Path.Combine(dir, "report.md"), BuildMarkdownReport(session, recommendations));
            return dir;
        }

        static string Inv(float v) => v.ToString("0.####", CultureInfo.InvariantCulture);
        static string Inv2(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        static string Esc(string s) => string.IsNullOrEmpty(s) ? "\"\"" : "\"" + s.Replace("\"", "\"\"") + "\"";

        static void WriteRunsCsv(PlaytestSessionData session, string path)
        {
            var sb = new StringBuilder(4096);
            sb.AppendLine("runId,sessionId,agentName,agentPreset,perceptionMode,gameplayProfile,scenarioId,diagnostic,initDifficulty,mixedControl,dynamicProfile,incomplete,seed,agentSeed,reqSpeed,achSpeed,termination,finalScore,maxAlt,reachedCanopy,reachedSky,simDuration,realDuration,ticks,landingsOk,landingsTry,missedTargets,recoveries,enemyEnc,stomps,projEnc,puEnc,puCollected,patEntered,patCompleted,patBypassed,highStage,deathOrigin,deathCause,deathConfidence,deathPatternId,avgDecisionMs");
            for (int i = 0; i < session.runs.Count; i++)
            {
                var r = session.runs[i];
                sb.Append(Esc(r.runId)).Append(',')
                  .Append(Esc(r.sessionId)).Append(',')
                  .Append(Esc(r.agentName)).Append(',')
                  .Append(r.agentPreset).Append(',')
                  .Append(r.perceptionMode).Append(',')
                  .Append(Esc(r.gameplayProfileName)).Append(',')
                  .Append(Esc(r.scenarioId)).Append(',')
                  .Append(r.isDiagnosticScenario).Append(',')
                  .Append(r.isInitializedDifficultyScenario).Append(',')
                  .Append(r.isMixedControl).Append(',')
                  .Append(r.isDynamicallyConfigured).Append(',')
                  .Append(r.incomplete).Append(',')
                  .Append(r.proceduralSeed).Append(',')
                  .Append(r.agentSeed).Append(',')
                  .Append(Inv2(r.requestedSpeed)).Append(',')
                  .Append(Inv2(r.achievedSpeed)).Append(',')
                  .Append(r.terminationReason).Append(',')
                  .Append(r.finalScore).Append(',')
                  .Append(Inv2(r.maximumAltitude)).Append(',')
                  .Append(r.reachedCanopy).Append(',')
                  .Append(r.reachedSky).Append(',')
                  .Append(Inv(r.simulatedDuration)).Append(',')
                  .Append(Inv(r.realDuration)).Append(',')
                  .Append(r.physicsTickCount).Append(',')
                  .Append(r.successfulLandings).Append(',')
                  .Append(r.attemptedLandings).Append(',')
                  .Append(r.missedIntendedTargets).Append(',')
                  .Append(r.recoveredMistakes).Append(',')
                  .Append(r.enemyEncounters).Append(',')
                  .Append(r.enemyStomps).Append(',')
                  .Append(r.projectileEncounters).Append(',')
                  .Append(r.powerupEncounters).Append(',')
                  .Append(r.powerupsCollected).Append(',')
                  .Append(r.patternsEntered).Append(',')
                  .Append(r.patternsCompleted).Append(',')
                  .Append(r.patternsBypassed).Append(',')
                  .Append(r.highestStageScore).Append(',')
                  .Append(r.deathOrigin).Append(',')
                  .Append(r.deathCause).Append(',')
                  .Append(r.deathConfidence).Append(',')
                  .Append(Esc(r.deathPatternId)).Append(',')
                  .AppendLine(Inv(r.avgDecisionMs));
            }
            File.WriteAllText(path, sb.ToString());
        }

        static void WriteJumpsCsv(PlaytestSessionData session, string path)
        {
            var sb = new StringBuilder(4096);
            sb.AppendLine("runId,jumpIndex,fromId,intendedId,actualId,dx,dy,flightDuration,targetKind,movingSpeed,hazardExposure,landedIntended,succeeded,isMoving,usedWrap,normError,patternId,stageMinScore");
            for (int i = 0; i < session.jumps.Count; i++)
            {
                var j = session.jumps[i];
                sb.Append(Esc(j.runId)).Append(',').Append(j.jumpIndex).Append(',')
                  .Append(j.fromBranchId).Append(',').Append(j.intendedBranchId).Append(',').Append(j.actualBranchId).Append(',')
                  .Append(Inv(j.dx)).Append(',').Append(Inv(j.dy)).Append(',').Append(Inv(j.flightDuration)).Append(',')
                  .Append(j.targetKind).Append(',').Append(Inv(j.movingSpeed)).Append(',').Append(Inv(j.hazardExposure)).Append(',')
                  .Append(j.landedOnIntended).Append(',').Append(j.succeeded).Append(',').Append(j.isMoving).Append(',').Append(j.usedWrap).Append(',')
                  .Append(Inv(j.normalizedBranchError)).Append(',').Append(Esc(j.patternId)).Append(',').Append(j.stageMinimumScore).AppendLine();
            }
            File.WriteAllText(path, sb.ToString());
        }

        static void WritePatternsCsv(PlaytestSessionData session, string path)
        {
            var sb = new StringBuilder(2048);
            sb.AppendLine("runId,agentName,gameplayProfile,patternId,archetype,instanceId,startScore,startAlt,endScore,endAlt,length,entryTime,exitTime,landingsInside,targetSwitches,usedRocketBypass,outcome");
            for (int i = 0; i < session.patterns.Count; i++)
            {
                var p = session.patterns[i];
                sb.Append(Esc(p.runId)).Append(',').Append(Esc(p.agentName)).Append(',').Append(Esc(p.gameplayProfileName)).Append(',')
                  .Append(Esc(p.patternId)).Append(',').Append(p.archetype).Append(',').Append(p.patternInstanceId).Append(',')
                  .Append(p.startScore).Append(',').Append(Inv2(p.startAltitude)).Append(',').Append(p.endScore).Append(',').Append(Inv2(p.endAltitude)).Append(',')
                  .Append(p.patternLength).Append(',').Append(Inv(p.entryTime)).Append(',').Append(Inv(p.exitTime)).Append(',')
                  .Append(p.landingsInside).Append(',').Append(p.targetSwitchesInside).Append(',').Append(p.usedRocketBypass).Append(',').Append(p.outcome).AppendLine();
            }
            File.WriteAllText(path, sb.ToString());
        }

        static void WriteEnemiesCsv(PlaytestSessionData session, string path)
        {
            var sb = new StringBuilder(2048);
            sb.AppendLine("runId,enemyType,stageMinScore,approached,avoided,stomped,causedDamageOrDeath,patternId");
            for (int i = 0; i < session.enemies.Count; i++)
            {
                var e = session.enemies[i];
                sb.Append(Esc(e.runId)).Append(',').Append(e.enemyType).Append(',').Append(e.stageMinimumScore).Append(',')
                  .Append(e.approached).Append(',').Append(e.avoided).Append(',').Append(e.stomped).Append(',')
                  .Append(e.causedDamageOrDeath).Append(',').Append(Esc(e.patternId)).AppendLine();
            }
            File.WriteAllText(path, sb.ToString());
        }

        static void WritePowerupsCsv(PlaytestSessionData session, string path)
        {
            var sb = new StringBuilder(2048);
            sb.AppendLine("runId,kind,scoreAtEvent,altAtSpawn,altGainedAfter,reachable,collected,activeDuration,diedShortlyAfterExpiry");
            for (int i = 0; i < session.powerups.Count; i++)
            {
                var p = session.powerups[i];
                sb.Append(Esc(p.runId)).Append(',').Append(p.kind).Append(',').Append(p.scoreAtEvent).Append(',')
                  .Append(Inv2(p.altitudeAtSpawn)).Append(',').Append(Inv2(p.altitudeGainedAfter)).Append(',')
                  .Append(p.consideredReachable).Append(',').Append(p.collected).Append(',').Append(Inv(p.activeDuration)).Append(',')
                  .Append(p.diedShortlyAfterExpiry).AppendLine();
            }
            File.WriteAllText(path, sb.ToString());
        }

        static void WriteStagesCsv(PlaytestSessionData session, string path)
        {
            var sb = new StringBuilder(1024);
            sb.AppendLine("stageMinimumScore,stageName,runsReaching,runsSurviving,conditionalSurvivalRate,deathsInStage,landingsAttempted,landingsSucceeded,landingRate,enemyEncounters,enemyDeaths,projectileDeaths,powerupsAvail,powerupsCollected,patternsEntered,patternsCompleted,simSeconds,deathsPerMin");
            for (int i = 0; i < session.stageBuckets.Count; i++)
            {
                var s = session.stageBuckets[i];
                sb.Append(s.stageMinimumScore).Append(',').Append(Esc(s.stageName)).Append(',')
                  .Append(s.runsReaching).Append(',').Append(s.runsSurviving).Append(',').Append(Inv(s.ConditionalSurvivalRate)).Append(',')
                  .Append(s.deathsInStage).Append(',').Append(s.landingsAttempted).Append(',').Append(s.landingsSucceeded).Append(',').Append(Inv(s.LandingSuccessRate)).Append(',')
                  .Append(s.enemyEncounters).Append(',').Append(s.enemyDeaths).Append(',').Append(s.projectileDeaths).Append(',')
                  .Append(s.powerupsAvailable).Append(',').Append(s.powerupsCollected).Append(',')
                  .Append(s.patternsEntered).Append(',').Append(s.patternsCompleted).Append(',')
                  .Append(Inv(s.totalSimSeconds)).Append(',').AppendLine(Inv(s.DeathsPerMinute));
            }
            File.WriteAllText(path, sb.ToString());
        }

        static void WriteDeathsCsv(PlaytestSessionData session, string path)
        {
            var sb = new StringBuilder(2048);
            sb.AppendLine("runId,agentName,score,altitude,deathOrigin,deathCause,confidence,patternId,directCause,contributingFactors");
            for (int i = 0; i < session.runs.Count; i++)
            {
                var r = session.runs[i];
                if (r.terminationReason != RunTerminationReason.Death) continue;
                sb.Append(Esc(r.runId)).Append(',').Append(Esc(r.agentName)).Append(',').Append(r.finalScore).Append(',')
                  .Append(Inv2(r.maximumAltitude)).Append(',').Append(r.deathOrigin).Append(',').Append(r.deathCause).Append(',')
                  .Append(r.deathConfidence).Append(',').Append(Esc(r.deathPatternId)).Append(',')
                  .Append(Esc(r.directCauseNote)).Append(',').AppendLine(Esc(r.contributingFactors));
            }
            File.WriteAllText(path, sb.ToString());
        }

        static void WriteComparisonsCsv(PlaytestSessionData session, string path)
        {
            var groups = new Dictionary<string, List<float>>(StringComparer.Ordinal);
            var landSucc = new Dictionary<string, int>(StringComparer.Ordinal);
            var landTry = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < session.runs.Count; i++)
            {
                var r = session.runs[i];
                string key = r.agentName + "|" + r.gameplayProfileName + "|" + r.scenarioId;
                if (!groups.TryGetValue(key, out var list))
                {
                    list = new List<float>();
                    groups[key] = list;
                    landSucc[key] = 0;
                    landTry[key] = 0;
                }
                list.Add(r.finalScore);
                landSucc[key] += r.successfulLandings;
                landTry[key] += r.attemptedLandings;
            }

            var sb = new StringBuilder(1024);
            sb.AppendLine("groupKey,runs,meanScore,medianScore,stdDev,p10,p25,p75,p90,minScore,maxScore,landingSuccessRate");
            foreach (var kv in groups)
            {
                var st = ClimbStatistics.ComputeDescriptive(kv.Value);
                float ls = landTry[kv.Key] > 0 ? landSucc[kv.Key] / (float)landTry[kv.Key] : 0f;
                sb.Append(Esc(kv.Key)).Append(',').Append(st.count).Append(',')
                  .Append(Inv2(st.mean)).Append(',').Append(Inv2(st.median)).Append(',').Append(Inv2(st.stdDev)).Append(',')
                  .Append(Inv2(st.p10)).Append(',').Append(Inv2(st.p25)).Append(',').Append(Inv2(st.p75)).Append(',').Append(Inv2(st.p90)).Append(',')
                  .Append(Inv2(st.min)).Append(',').Append(Inv2(st.max)).Append(',').AppendLine(Inv(ls));
            }
            File.WriteAllText(path, sb.ToString());
        }

        public static string BuildMarkdownReport(PlaytestSessionData session, IReadOnlyList<BalanceRecommendation> recs)
        {
            var sb = new StringBuilder(4096);
            sb.AppendLine($"# TreeClimb Playtest Report — {session.metadata.sessionId}");
            sb.AppendLine();
            sb.AppendLine($"- **Timestamp**: {session.metadata.timestampIso}");
            sb.AppendLine($"- **Unity**: `{session.metadata.unityVersion}` | **Target**: `{session.metadata.buildTarget}` | **Env**: `{session.metadata.executionEnvironment}`");
            sb.AppendLine($"- **Runs**: {session.runs.Count} | **Scenario**: `{session.metadata.scenarioId}`");
            sb.AppendLine();

            var byAgent = new Dictionary<string, List<ClimbRunSummary>>(StringComparer.Ordinal);
            for (int i = 0; i < session.runs.Count; i++)
            {
                var r = session.runs[i];
                if (!byAgent.TryGetValue(r.agentName, out var list))
                {
                    list = new List<ClimbRunSummary>();
                    byAgent[r.agentName] = list;
                }
                list.Add(r);
            }

            sb.AppendLine("## Summary by Agent");
            sb.AppendLine("| Agent | Runs | Median Score | Mean Score | Best Score | Landing Success | Median Sim Duration |");
            sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|");
            foreach (var kv in byAgent)
            {
                var scores = new List<float>(kv.Value.Count);
                var durs = new List<float>(kv.Value.Count);
                int succ = 0, att = 0;
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    scores.Add(kv.Value[i].finalScore);
                    durs.Add(kv.Value[i].simulatedDuration);
                    succ += kv.Value[i].successfulLandings;
                    att += kv.Value[i].attemptedLandings;
                }
                var ss = ClimbStatistics.ComputeDescriptive(scores);
                var ds = ClimbStatistics.ComputeDescriptive(durs);
                float lr = att > 0 ? succ * 100f / att : 0f;
                sb.AppendLine($"| {kv.Key} | {kv.Value.Count} | {ss.median:F0} | {ss.mean:F0} | {ss.max:F0} | {lr:F1}% | {ds.median:F2}s |");
            }

            sb.AppendLine();
            sb.AppendLine("## Statistical Note");
            sb.AppendLine("Simulated agent runs measure physics-grounded bot traversal under configurable skill profiles and do not directly establish human player performance.");

            if (recs != null && recs.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("## Rule-Based Recommendations");
                for (int i = 0; i < recs.Count; i++)
                    sb.AppendLine($"- **{recs[i].title}** (N={recs[i].sampleSize}, {recs[i].confidenceLabel}): {recs[i].observation} -> {recs[i].suggestedInvestigation}");
            }

            return sb.ToString();
        }
    }
}
