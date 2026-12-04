using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TreeClimb
{
    [Serializable]
    public sealed class DefectCandidateReport
    {
        public int proceduralSeed;
        public string gameplayProfileName;
        public string patternId;
        public int targetBranchId;
        public string evidenceStrength;
        public int strongAgentFailures;
        public int oracleFailures;
        public string summary;
        public string reproductionSteps;
    }

    public static class ClimbDefectDiscovery
    {
        public static List<DefectCandidateReport> AnalyzeSession(PlaytestSessionData session)
        {
            var reports = new List<DefectCandidateReport>();
            if (session == null || session.runs.Count == 0) return reports;

            // Group deaths by (seed, patternId) across strong agents (Expert/Advanced/Oracle)
            var bySeedPattern = new Dictionary<string, List<ClimbRunSummary>>(StringComparer.Ordinal);
            for (int i = 0; i < session.runs.Count; i++)
            {
                var r = session.runs[i];
                if (r.terminationReason != RunTerminationReason.Death) continue;
                bool isStrong = r.agentPreset == AgentPresetKind.Expert ||
                    r.agentPreset == AgentPresetKind.Advanced ||
                    r.agentPreset == AgentPresetKind.Oracle;
                if (!isStrong) continue;

                string key = r.proceduralSeed + "|" + (string.IsNullOrEmpty(r.deathPatternId) ? "Ordinary" : r.deathPatternId);
                if (!bySeedPattern.TryGetValue(key, out var list))
                {
                    list = new List<ClimbRunSummary>();
                    bySeedPattern[key] = list;
                }
                list.Add(r);
            }

            foreach (var kv in bySeedPattern)
            {
                int expertCount = 0;
                int oracleCount = 0;
                bool potentialGeom = false;
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    var r = kv.Value[i];
                    if (r.agentPreset == AgentPresetKind.Oracle) oracleCount++;
                    else expertCount++;
                    if (r.deathConfidence == FailureConfidence.PotentialGeometryIssue ||
                        r.deathCause == DeathCauseCategory.NoSuitableCandidateIdentified)
                    {
                        potentialGeom = true;
                    }
                }

                if ((oracleCount > 0 && expertCount > 0) || kv.Value.Count >= 2 || potentialGeom)
                {
                    var first = kv.Value[0];
                    string strength = (oracleCount > 0 && expertCount > 0 && potentialGeom) ? "High (Expert + Oracle + No-Candidate)" :
                        (oracleCount > 0 && expertCount > 0) ? "Moderate (Repeated across Expert + Oracle)" : "Low (Needs Oracle verification)";

                    reports.Add(new DefectCandidateReport
                    {
                        proceduralSeed = first.proceduralSeed,
                        gameplayProfileName = first.gameplayProfileName,
                        patternId = string.IsNullOrEmpty(first.deathPatternId) ? "Ordinary" : first.deathPatternId,
                        evidenceStrength = strength,
                        strongAgentFailures = expertCount,
                        oracleFailures = oracleCount,
                        summary = $"Observed {kv.Value.Count} strong-agent failures on seed {first.proceduralSeed} in pattern '{first.deathPatternId}' ({first.deathCause}).",
                        reproductionSteps = $"Open Balance Lab -> Spectator -> Profile='{first.gameplayProfileName}', Seed={first.proceduralSeed}, Agent=Oracle."
                    });
                }
            }
            return reports;
        }

        public static string ExportDefectMarkdown(IReadOnlyList<DefectCandidateReport> reports, string outputDir)
        {
            Directory.CreateDirectory(outputDir);
            string path = Path.Combine(outputDir, "defect_candidates.md");
            var sb = new StringBuilder(1024);
            sb.AppendLine("# TreeClimb Defect Candidate Report");
            sb.AppendLine();
            if (reports == null || reports.Count == 0)
            {
                sb.AppendLine("No recurring multi-agent failure clusters flagged in this session.");
            }
            else
            {
                for (int i = 0; i < reports.Count; i++)
                {
                    var r = reports[i];
                    sb.AppendLine($"## Candidate #{i + 1} — Seed `{r.proceduralSeed}` (`{r.patternId}`)");
                    sb.AppendLine($"- **Evidence Strength**: {r.evidenceStrength}");
                    sb.AppendLine($"- **Strong Agent Fails**: {r.strongAgentFailures} | **Oracle Fails**: {r.oracleFailures}");
                    sb.AppendLine($"- **Summary**: {r.summary}");
                    sb.AppendLine($"- **Repro**: {r.reproductionSteps}");
                    sb.AppendLine();
                }
            }
            File.WriteAllText(path, sb.ToString());
            return path;
        }
    }
}
