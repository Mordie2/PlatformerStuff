using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TreeClimb.Editor
{
    public sealed class BalanceLabSpectatorTab
    {
        int selectedAgentIdx;
        int selectedGameplayIdx;
        int selectedScenarioIdx;
        int fixedSeed = 12345;
        bool randomizeSeedEachRun;
        bool autoRestart = true;
        float speed = 1f;
        float maxDuration = 0f;
        int maxScore = 0;
        RecordingDetailMode recMode = RecordingDetailMode.FailureRecording;
        Vector2 candidateScroll;
        int inspectedCandidateId;

        public void Draw(ClimbBalanceLabWindow window)
        {
            EditorGUILayout.LabelField("Live Spectator & Decision Inspector", EditorStyles.boldLabel);

            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("Enter Unity Play Mode on TreeClimb.unity to watch automated agents play in real time.", MessageType.Info);
                if (GUILayout.Button("Enter Play Mode"))
                    EditorApplication.isPlaying = true;
                return;
            }

            var gm = window.SceneGameManager;
            var runner = window.Runner;
            if (gm == null || runner == null)
            {
                EditorGUILayout.HelpBox("GameManager not found in active scene.", MessageType.Warning);
                return;
            }

            var agents = window.AgentProfiles;
            var gps = window.GameplayProfiles;
            var scenarios = ClimbScenarioCatalog.GetAll();

            // Setup configuration
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            selectedAgentIdx = Popup("Agent", selectedAgentIdx, agents, p => p.displayName);
            selectedGameplayIdx = Popup("GameplayProfile", selectedGameplayIdx, gps, p => p.name);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            selectedScenarioIdx = Popup("Scenario", selectedScenarioIdx, scenarios, s => s.displayName);
            recMode = (RecordingDetailMode)EditorGUILayout.EnumPopup("Recording Detail", recMode);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            randomizeSeedEachRun = EditorGUILayout.ToggleLeft("Randomize Seed", randomizeSeedEachRun, GUILayout.Width(120));
            using (new EditorGUI.DisabledScope(randomizeSeedEachRun))
                fixedSeed = EditorGUILayout.IntField("Seed", fixedSeed);
            autoRestart = EditorGUILayout.ToggleLeft("Auto-Restart", autoRestart, GUILayout.Width(105));
            runner.AutoRestartSpectator = autoRestart;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            maxDuration = EditorGUILayout.FloatField("Max Duration (0=∞)", maxDuration);
            maxScore = EditorGUILayout.IntField("Max Score (0=∞)", maxScore);
            EditorGUILayout.EndHorizontal();

            // Previous-run ghost comparison controls
            EditorGUILayout.BeginHorizontal();
            bool ghostOn = EditorGUILayout.ToggleLeft("Show Previous Ghost", ClimbGhostSettings.Enabled, GUILayout.Width(145));
            if (ghostOn != ClimbGhostSettings.Enabled)
            {
                ClimbGhostSettings.Enabled = ghostOn;
                ClimbGhostController.Instance?.RefreshPlaybackSource();
            }
            var ghostSrc = (ClimbGhostSourceKind)EditorGUILayout.EnumPopup(ClimbGhostSettings.SourceKind, GUILayout.Width(135));
            if (ghostSrc != ClimbGhostSettings.SourceKind)
            {
                ClimbGhostSettings.SourceKind = ghostSrc;
                ClimbGhostController.Instance?.RefreshPlaybackSource();
            }
            ClimbGhostSettings.Opacity = EditorGUILayout.Slider(ClimbGhostSettings.Opacity, 0.15f, 0.85f);
            if (GUILayout.Button("Load...", GUILayout.Width(60)))
            {
                string path = EditorUtility.OpenFilePanel("Load Ghost or ClimbRunRecording", "PlaytestResults", "json");
                if (!string.IsNullOrEmpty(path) && ClimbGhostStorage.LoadSavedRecordingFromPath(path, out _))
                {
                    ClimbGhostSettings.SourceKind = ClimbGhostSourceKind.SavedRecording;
                    ClimbGhostSettings.Enabled = true;
                    ClimbGhostController.Instance?.RefreshPlaybackSource();
                }
            }
            var previewGhost = ClimbGhostStorage.GetGhostForSource(ClimbGhostSettings.SourceKind);
            using (new EditorGUI.DisabledScope(previewGhost == null || !previewGhost.IsValid || previewGhost.seed == 0))
            {
                if (GUILayout.Button("Ghost Seed", GUILayout.Width(82)))
                {
                    fixedSeed = previewGhost.seed;
                    randomizeSeedEachRun = false;
                }
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();

            // Transport & Speed controls
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            if (GUILayout.Button("Start Spectator Run", GUILayout.Height(26)))
            {
                var ap = agents.Count > 0 ? agents[Mathf.Clamp(selectedAgentIdx, 0, agents.Count - 1)] : null;
                var gp = gps.Count > 0 ? gps[Mathf.Clamp(selectedGameplayIdx, 0, gps.Count - 1)] : null;
                var sc = scenarios[Mathf.Clamp(selectedScenarioIdx, 0, scenarios.Count - 1)];
                int runSeed = randomizeSeedEachRun ? Random.Range(1000, 999999) : fixedSeed;
                runner.StartSpectatorRun(gm, ap, gp, sc, runSeed, runSeed ^ 0x1357, speed, maxDuration, maxScore, recMode, interactivePreview: true);
            }
            if (GUILayout.Button(gm.IsPaused ? "Resume" : "Pause", GUILayout.Height(26)))
                runner.TogglePause();
            if (GUILayout.Button("Stop", GUILayout.Height(26)))
                runner.StopSession();
            if (GUILayout.Button("Same Seed", GUILayout.Height(26)))
                runner.RestartCurrentSeed();
            if (GUILayout.Button("New Seed", GUILayout.Height(26)))
                runner.RestartNewSeed();
            EditorGUILayout.EndHorizontal();

            // Manual Takeover & Speed bar
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Speed:", GUILayout.Width(45));
            float[] speeds = { 0.25f, 0.5f, 1f, 2f, 4f, 8f };
            for (int i = 0; i < speeds.Length; i++)
            {
                bool active = Mathf.Abs(speed - speeds[i]) < 0.05f;
                if (GUILayout.Toggle(active, speeds[i] + "x", "Button"))
                {
                    if (!active)
                    {
                        speed = speeds[i];
                        if (runner.IsBusy) runner.SetSimulationSpeed(speed);
                    }
                }
            }
            if (runner.AgentInputSource != null)
            {
                bool takeover = runner.AgentInputSource.ManualTakeoverActive;
                if (GUILayout.Button(takeover ? "Return to Agent" : "Manual Takeover", GUILayout.Width(130)))
                    runner.ToggleManualTakeover();
            }
            EditorGUILayout.EndHorizontal();

            // Single-step debug controls
            if (runner.HasActiveRun)
            {
                EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
                EditorGUILayout.LabelField("Step:", GUILayout.Width(38));
                if (GUILayout.Button("1 Physics Tick")) runner.ExecuteSingleStep(StepDebugCommand.PhysicsTicks, 1);
                if (GUILayout.Button("1 Frame")) runner.ExecuteSingleStep(StepDebugCommand.Frames, 1);
                if (GUILayout.Button("1 Decision")) runner.ExecuteSingleStep(StepDebugCommand.Decisions, 1);
                if (GUILayout.Button("Until Landing")) runner.ExecuteSingleStep(StepDebugCommand.UntilLanding);
                if (GUILayout.Button("Until Pattern")) runner.ExecuteSingleStep(StepDebugCommand.UntilPatternTransition);
                if (GUILayout.Button("Until Powerup")) runner.ExecuteSingleStep(StepDebugCommand.UntilPowerup);
                if (GUILayout.Button("Until Death")) runner.ExecuteSingleStep(StepDebugCommand.UntilDeath);
                EditorGUILayout.EndHorizontal();
            }

            // Debug visualization toggles
            var vis = runner.Visualizer;
            if (vis != null)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                bool nextEnabled = EditorGUILayout.Toggle("Enable Agent Visualization", vis.enabledVisualization);
                if (nextEnabled != vis.enabledVisualization) vis.SetEnabled(nextEnabled);
                if (vis.enabledVisualization)
                {
                    EditorGUILayout.BeginHorizontal();
                    vis.showSelectedTarget = EditorGUILayout.ToggleLeft("Selected", vis.showSelectedTarget, GUILayout.Width(80));
                    vis.showCandidates = EditorGUILayout.ToggleLeft("Candidates", vis.showCandidates, GUILayout.Width(95));
                    vis.showRejected = EditorGUILayout.ToggleLeft("Rejected", vis.showRejected, GUILayout.Width(85));
                    vis.showPredictedTrajectory = EditorGUILayout.ToggleLeft("Pred Arc", vis.showPredictedTrajectory, GUILayout.Width(80));
                    vis.showActualTrail = EditorGUILayout.ToggleLeft("Trail", vis.showActualTrail, GUILayout.Width(60));
                    vis.showLandingInterval = EditorGUILayout.ToggleLeft("Safe Interval", vis.showLandingInterval, GUILayout.Width(100));
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.BeginHorizontal();
                    vis.showHazards = EditorGUILayout.ToggleLeft("Hazards", vis.showHazards, GUILayout.Width(80));
                    vis.showProjectiles = EditorGUILayout.ToggleLeft("Projectiles", vis.showProjectiles, GUILayout.Width(95));
                    vis.showMovingPrediction = EditorGUILayout.ToggleLeft("Moving Pred", vis.showMovingPrediction, GUILayout.Width(100));
                    vis.showWrapPath = EditorGUILayout.ToggleLeft("Wrap", vis.showWrapPath, GUILayout.Width(65));
                    vis.showPerceptionBounds = EditorGUILayout.ToggleLeft("Bounds", vis.showPerceptionBounds, GUILayout.Width(75));
                    EditorGUILayout.EndHorizontal();
                }
                EditorGUILayout.EndVertical();
            }

            // Telemetry & Decision Inspector
            if (runner.Agent != null && runner.HasActiveRun)
            {
                DrawLiveTelemetryAndDecisionInspector(gm, runner);
            }
        }

        void DrawLiveTelemetryAndDecisionInspector(GameManager gm, ClimbSimulationRunner runner)
        {
            var agent = runner.Agent;
            var eval = agent.Evaluator;
            var p = agent.Snapshot.player;
            var analytics = runner.Analytics;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Live Run & Performance Telemetry", EditorStyles.boldLabel);
            string patName = gm.platformGenerator != null ? gm.platformGenerator.PatternStats.currentGeneratedPatternName : "-";
            string biomeLabel = "-";
            string tierLabel = "-";
            if (gm.platformGenerator != null && gm.player != null && gm.player.Body != null)
            {
                float py = gm.player.Body.position.y;
                var bSnap = gm.platformGenerator.CurrentBiomeSnapshot;
                bool shElig = bSnap.IsShooterNaturallyEligible(py, out _);
                biomeLabel = $"{ClimbBiomeSnapshot.FormatBiomeName(bSnap.GetBiome(py))} (Shooters: {(shElig ? "ELIGIBLE" : $"locked <{bSnap.shooterUnlockY:F0}m")})";
                if (gm.RunProfile != null)
                    tierLabel = gm.RunProfile.platforms.breakableFairness.GetTierForScore(gm.Score).ToString();
            }
            EditorGUILayout.LabelField($"Score: {gm.Score} | MaxAlt: {gm.MaximumHeight:F1}m | SimTime: {analytics.CurrentRunSimTime:F2}s | Speed: {runner.AchievedSpeed:F2}x / {runner.RequestedSpeed:F1}x{(runner.AchievedSpeed < runner.RequestedSpeed * 0.7f ? " [CPU CAP]" : "")}");
            EditorGUILayout.LabelField($"Biome: {biomeLabel} | Breakable Tier: {tierLabel}");
            EditorGUILayout.LabelField($"Pattern: {patName} | State: {agent.State} ({agent.StateEntryReason}) | Input: {p.currentInput:F2}");
            EditorGUILayout.LabelField($"Timing -> Decision: {agent.LastDecisionMs:F3}ms (Perception: {agent.LastPerceptionMs:F3}ms, Eval: {agent.LastTrajectoryMs:F3}ms) | Ticks: {analytics.CurrentRunPhysicsTicks}");
            EditorGUILayout.LabelField($"Reason: {eval.LastDecisionReason}");
            EditorGUILayout.EndVertical();

            // Candidate Decision Inspector Table
            var list = eval.LastEvaluations;
            var sel = eval.SelectedCandidate;
            bool hasSel = eval.HasSelectedCandidate;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"Agent Decision Inspector ({list.Count} candidates evaluated)", EditorStyles.boldLabel);
            if (GUILayout.Button("Pause Here to Inspect", GUILayout.Width(160)) && !gm.IsPaused)
                runner.TogglePause();
            EditorGUILayout.EndHorizontal();

            candidateScroll = EditorGUILayout.BeginScrollView(candidateScroll, GUILayout.Height(185));
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                bool isSelected = hasSel && c.branchId == sel.branchId;
                Color oldBg = GUI.backgroundColor;
                if (isSelected) GUI.backgroundColor = new Color(0.45f, 0.78f, 1f);
                else if (!c.isReachable) GUI.backgroundColor = new Color(0.65f, 0.65f, 0.65f);

                EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
                string tag = isSelected ? "[SEL] " : c.isReachable ? "[OK]  " : "[REJ] ";
                string rowText = $"{tag}#{c.branchId} {c.kind,-9} y={c.topY,6:F1} w={c.width,4:F2} t={c.landingTime,4:F2}s err={c.horizontalError,4:F2} haz={c.hazardRisk,4:F2} score={c.totalScore,6:F2}";
                if (!c.isReachable || c.rejectionReason != CandidateRejectionReason.None)
                    rowText += $" ({c.rejectionReason})";

                if (GUILayout.Button(rowText, EditorStyles.miniLabel))
                    inspectedCandidateId = c.branchId;
                EditorGUILayout.EndHorizontal();
                GUI.backgroundColor = oldBg;

                if (inspectedCandidateId == c.branchId || (inspectedCandidateId == 0 && isSelected))
                {
                    EditorGUILayout.LabelField("   " + ClimbTargetEvaluator.FormatCandidateExplanation(c), EditorStyles.wordWrappedMiniLabel);
                }
            }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        static int Popup<T>(string label, int index, IReadOnlyList<T> items, System.Func<T, string> getName)
        {
            if (items == null || items.Count == 0)
            {
                EditorGUILayout.LabelField(label, "None");
                return 0;
            }
            string[] names = new string[items.Count];
            for (int i = 0; i < items.Count; i++) names[i] = getName(items[i]);
            return EditorGUILayout.Popup(label, Mathf.Clamp(index, 0, items.Count - 1), names);
        }
    }
}
