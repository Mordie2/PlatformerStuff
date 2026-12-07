using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TreeClimb.Editor
{
    public sealed class BalanceLabFailureReplayTab
    {
        int selectedFailureIdx;
        int timelineIndex;
        Vector2 scroll;

        public void SelectRunById(string runId, IReadOnlyList<ClimbRunSummary> runs)
        {
            int fIdx = 0;
            for (int i = 0; i < runs.Count; i++)
            {
                if (runs[i].terminationReason != RunTerminationReason.Death) continue;
                if (runs[i].runId == runId)
                {
                    selectedFailureIdx = fIdx;
                    timelineIndex = int.MaxValue;
                    return;
                }
                fIdx++;
            }
        }

        public void Draw(ClimbBalanceLabWindow window, IReadOnlyList<ClimbRunSummary> runs, PlaytestSessionData session)
        {
            EditorGUILayout.LabelField("Failure Investigation, Replay & Verification", EditorStyles.boldLabel);

            // Verification quick triggers
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Automated Verification Suites", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Verify Patterns (Unit)")) PlatformerPatternVerification.RunMenuVerification();
            if (GUILayout.Button("Verify Playtesting")) ClimbPlaytestVerification.RunInteractiveMenu();
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();

            var failures = new List<ClimbRunSummary>();
            if (runs != null)
            {
                for (int i = 0; i < runs.Count; i++)
                    if (runs[i].terminationReason == RunTerminationReason.Death) failures.Add(runs[i]);
            }

            if (failures.Count == 0)
            {
                BalanceLabCharts.DrawEmptyState("No Failures Recorded", "Select or run an experiment that produces recorded deaths to inspect pre-death context & replay.");
                return;
            }

            selectedFailureIdx = Mathf.Clamp(selectedFailureIdx, 0, failures.Count - 1);
            string[] names = new string[failures.Count];
            for (int i = 0; i < failures.Count; i++)
                names[i] = $"{failures[i].runId} ({failures[i].agentName}, Score {failures[i].finalScore}, {failures[i].deathCause})";

            selectedFailureIdx = EditorGUILayout.Popup("Failed Run", selectedFailureIdx, names);
            var f = failures[selectedFailureIdx];

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField($"Run: {f.runId} | Seed: {f.proceduralSeed} | Agent: {f.agentName} | Profile: {f.gameplayProfileName}", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"Death Cause: {f.deathCause} | Confidence: {f.deathConfidence} | Origin: {f.deathOrigin} | Pattern: {(string.IsNullOrEmpty(f.deathPatternId) ? "Ordinary" : f.deathPatternId)}");
            EditorGUILayout.LabelField($"Score: {f.finalScore} | MaxAlt: {f.maximumAltitude:F1}m | Direct: {f.directCauseNote}", EditorStyles.wordWrappedLabel);
            EditorGUILayout.LabelField($"Factors: {f.contributingFactors}", EditorStyles.wordWrappedMiniLabel);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Re-run Same Seed in Spectator"))
                window.StartSeedInSpectator(f.proceduralSeed, f.agentPreset);
            if (GUILayout.Button("Test Same Seed w/ Oracle"))
                window.StartSeedInSpectator(f.proceduralSeed, AgentPresetKind.Oracle);
            if (GUILayout.Button("Copy Concise Failure Report"))
            {
                EditorGUIUtility.systemCopyBuffer = $"Run {f.runId} | Seed={f.proceduralSeed} | Agent={f.agentName} | Score={f.finalScore} | Cause={f.deathCause} ({f.deathConfidence}) | Pattern={f.deathPatternId} | {f.directCauseNote}";
            }
            if (GUILayout.Button("Analyze Defect Candidates"))
            {
                var defects = ClimbDefectDiscovery.AnalyzeSession(session);
                string outPath = ClimbDefectDiscovery.ExportDefectMarkdown(defects, ClimbDataExporter.GetDefaultOutputRoot());
                EditorUtility.DisplayDialog("Defect Analysis", $"Found {defects.Count} defect candidates.\nExported: {outPath}", "OK");
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();

            // Recording / Timeline scrubber if recording retained in runner
            ClimbRunRecording matchedRec = null;
            if (window.Runner != null)
            {
                var recs = window.Runner.RetainedRecordings;
                for (int i = 0; i < recs.Count; i++)
                {
                    if (recs[i].summary.runId == f.runId) { matchedRec = recs[i]; break; }
                }
            }

            if (matchedRec == null)
            {
                EditorGUILayout.HelpBox("Detailed pre-death recording was not retained for this run (or detail mode was SummaryOnly).", MessageType.Info);
                return;
            }

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField($"Recording Detail: {matchedRec.detailMode} | History Frames: {matchedRec.failureHistory.Count} | Input Ticks: {matchedRec.recordedTickCount} | Rules v{matchedRec.generationRulesVersion} / Biome v{matchedRec.biomeContractVersion}", EditorStyles.boldLabel);
            if (!matchedRec.IsCompatibleWithCurrentRules(out string compatWarn))
                EditorGUILayout.HelpBox(compatWarn, MessageType.Warning);
            if (f.breakablesLanded > 0 || f.breakableAssociatedDeaths > 0)
                EditorGUILayout.LabelField($"Breakable Context: Landed={f.breakablesLanded}, PostBreakOK={f.postBreakContinuationsSucceeded}, PostBreakFail={f.postBreakContinuationsFailed}, FairnessCorrections={f.breakableFairnessCorrections}, AltBranches={f.breakableAlternativeBranchesAdded}", EditorStyles.miniLabel);

            if (Application.isPlaying && matchedRec.inputTimeline != null && matchedRec.inputTimeline.Length > 0)
            {
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Launch Live Input Replay"))
                    window.Runner.StartInputReplayRun(window.SceneGameManager, matchedRec);
                if (window.Runner.Replay.IsInputReplayActive)
                {
                    var div = window.Runner.Replay.Divergence;
                    EditorGUILayout.LabelField(div.diverged ? div.reason : "Replay synced cleanly.", EditorStyles.miniLabel);
                }
                EditorGUILayout.EndHorizontal();
            }

            if (matchedRec.failureHistory.Count > 0)
            {
                timelineIndex = Mathf.Clamp(timelineIndex, 0, matchedRec.failureHistory.Count - 1);
                timelineIndex = EditorGUILayout.IntSlider("Pre-Death Tick Frame", timelineIndex, 0, matchedRec.failureHistory.Count - 1);
                var frame = matchedRec.failureHistory[timelineIndex];
                EditorGUILayout.LabelField($"Tick={frame.tick} t={frame.simTime:F2}s | Pos=({frame.playerPos.x:F2},{frame.playerPos.y:F2}) Vel=({frame.playerVel.x:F1},{frame.playerVel.y:F1}) | State={frame.agentState} | Target=#{frame.targetBranchId} (Risk {frame.hazardRisk:F2}) | In={frame.horizontalInput:F2}");

                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Jump: Target Switch")) JumpToNextStateOrTargetChange(matchedRec.failureHistory);
                if (GUILayout.Button("Jump: Apex")) JumpToApex(matchedRec.failureHistory);
                if (GUILayout.Button("Jump: Death Frame")) timelineIndex = matchedRec.failureHistory.Count - 1;
                EditorGUILayout.EndHorizontal();
            }

            if (matchedRec.failureCandidates.Count > 0)
            {
                EditorGUILayout.LabelField("Last Evaluated Candidates Snapshot:", EditorStyles.boldLabel);
                scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.Height(110));
                for (int i = 0; i < matchedRec.failureCandidates.Count; i++)
                    EditorGUILayout.LabelField(ClimbTargetEvaluator.FormatCandidateExplanation(matchedRec.failureCandidates[i]), EditorStyles.miniLabel);
                EditorGUILayout.EndScrollView();
            }
            EditorGUILayout.EndVertical();
        }

        void JumpToApex(List<FailureContextFrame> hist)
        {
            for (int i = hist.Count - 2; i >= 0; i--)
            {
                if (hist[i].playerVel.y >= 0f && hist[i + 1].playerVel.y < 0f)
                {
                    timelineIndex = i;
                    return;
                }
            }
        }

        void JumpToNextStateOrTargetChange(List<FailureContextFrame> hist)
        {
            if (hist.Count == 0) return;
            int curTarget = hist[timelineIndex].targetBranchId;
            for (int i = timelineIndex - 1; i >= 0; i--)
            {
                if (hist[i].targetBranchId != curTarget)
                {
                    timelineIndex = i;
                    return;
                }
            }
        }
    }
}
