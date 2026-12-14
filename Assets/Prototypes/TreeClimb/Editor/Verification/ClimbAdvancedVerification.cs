using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using Debug = UnityEngine.Debug;

namespace TreeClimb.Editor
{
    [InitializeOnLoad]
    public static class ClimbAdvancedVerification
    {
        const string CompReportPath = "Logs/ComprehensiveVerificationReport.txt";
        const string BenchReportPath = "Logs/BeforeAfterBenchmarkReport.txt";
        const string HighScoreReportPath = "Logs/HighScoreChallengeReport.txt";
        const string AdvModeKey = "TreeClimb.AdvVerifyMode";

        static IEnumerator activeRoutine;
        static readonly StringBuilder report = new StringBuilder(16384);
        static readonly List<string> consoleErrors = new List<string>();
        static bool allPassed = true;
        static string currentMode = string.Empty;
        static bool prevRunInBackground;

        static ClimbAdvancedVerification()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("Tree Climb/Playtesting/Run Ghost + Scenarios + Speed & Memory Verify", false, 140)]
        public static void RunComprehensiveVerification() => StartAdvMode("Comprehensive");

        [MenuItem("Tree Climb/Playtesting/Benchmarks/Run Calibration + Before & After Benchmark", false, 200)]
        public static void RunCalibrationAndBeforeAfter() => StartAdvMode("CalibAndBench");

        [MenuItem("Tree Climb/Playtesting/Benchmarks/Run High-Score Endurance Challenge (200k+)", false, 210)]
        public static void RunHighScoreChallenge() => StartAdvMode("HighScore");

        [MenuItem("Tree Climb/Setup & Migration/Refresh Default Agent Assets", false, 270)]
        public static void RefreshAgentAssetsOnly()
        {
            if (!Application.isBatchMode && !EditorUtility.DisplayDialog(
                "Refresh Default Agent Assets",
                "Overwrites all default ClimbAgentProfile assets under Playtesting/Agents/ with built-in preset values.\n\nCustom edits to default agent profiles will be overwritten. Continue?",
                "Overwrite Defaults", "Cancel"))
                return;
            ClimbAgentProfileAssets.EnsureDefaultAssets(true);
            AssetDatabase.Refresh();
            Debug.Log("Refreshed all TreeClimb Agent Profile assets including EliteHumanLike and EliteAnalytical.");
        }

        static void StartAdvMode(string mode)
        {
            if (EditorApplication.isPlaying) return;
            Directory.CreateDirectory("Logs");
            report.Clear();
            consoleErrors.Clear();
            allPassed = true;

            ClimbAgentProfileAssets.EnsureDefaultAssets(true);
            EditorSceneManager.OpenScene(PrototypeSetup.ScenePath);
            SessionState.SetString(AdvModeKey, mode);
            EditorApplication.isPlaying = true;
        }

        static void AssertCheck(bool condition, string passMsg, string failMsg)
        {
            if (condition) report.AppendLine("PASS: " + passMsg);
            else
            {
                allPassed = false;
                report.AppendLine("FAIL: " + failMsg);
            }
        }

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                string mode = SessionState.GetString(AdvModeKey, string.Empty);
                if (string.IsNullOrEmpty(mode)) return;
                SessionState.SetString(AdvModeKey, string.Empty);
                currentMode = mode;

                prevRunInBackground = Application.runInBackground;
                Application.runInBackground = true;
                Application.logMessageReceived += OnConsoleMessage;
                if (Application.isBatchMode) EditorApplication.isPaused = true;

                var gm = UnityEngine.Object.FindFirstObjectByType<GameManager>();
                gm.deathCinematic.enabled = false;
                activeRoutine = mode == "Comprehensive"
                    ? ComprehensiveRoutine(gm)
                    : mode == "CalibAndBench"
                        ? CalibAndBenchRoutine(gm)
                        : HighScoreRoutine(gm);
                EditorApplication.update += TickRoutine;
            }
            else if (state == PlayModeStateChange.ExitingPlayMode)
            {
                Cleanup();
            }
        }

        static void OnConsoleMessage(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            if (!string.IsNullOrEmpty(stackTrace) && stackTrace.Contains("UnityEditor.Search.")) return;
            consoleErrors.Add($"{type}: {condition}");
        }

        static void TickRoutine()
        {
            if (Application.isBatchMode)
                EditorApplication.Step();

            try
            {
                if (activeRoutine == null || !activeRoutine.MoveNext())
                    FinishRun();
            }
            catch (Exception ex)
            {
                allPassed = false;
                report.AppendLine("FAIL: Unhandled exception: " + ex);
                FinishRun();
            }
        }

        static void FinishRun()
        {
            EditorApplication.update -= TickRoutine;
            Application.logMessageReceived -= OnConsoleMessage;

            if (consoleErrors.Count > 0)
            {
                allPassed = false;
                report.AppendLine($"FAIL: Encountered {consoleErrors.Count} Play Mode error(s): {consoleErrors[0]}");
            }
            else
            {
                report.AppendLine("PASS: Zero Play Mode console errors");
            }

            Directory.CreateDirectory("Logs");
            string path = currentMode == "Comprehensive"
                ? CompReportPath
                : currentMode == "CalibAndBench"
                    ? BenchReportPath
                    : HighScoreReportPath;
            File.WriteAllText(path, report.ToString());
            Debug.Log("Wrote " + path + " | AllPassed=" + allPassed);

            Application.runInBackground = prevRunInBackground;
            Time.timeScale = 1f;
            if (Application.isBatchMode)
                EditorApplication.Exit(allPassed ? 0 : 1);
            else
                EditorApplication.isPlaying = false;
        }

        static void Cleanup()
        {
            EditorApplication.update -= TickRoutine;
            Application.logMessageReceived -= OnConsoleMessage;
            activeRoutine = null;
            Time.timeScale = 1f;
        }

        // =====================================================================
        // 1. GHOST + EXTENDED SCENARIOS + SPEED CONSISTENCY + MEMORY STABILITY
        // =====================================================================
        static IEnumerator ComprehensiveRoutine(GameManager gm)
        {
            yield return null;
            var runnerGo = new GameObject("CompVerifyRunner");
            var runner = runnerGo.AddComponent<ClimbSimulationRunner>();
            runner.EnsureBound(gm);
            var gp = AssetDatabase.LoadAssetAtPath<GameplayProfile>(ClimbAgentProfileAssets.DefaultGameplayPath);
            var expert = LoadAgent(AgentPresetKind.Expert);
            var oracle = LoadAgent(AgentPresetKind.Oracle);
            var natural = ClimbScenarioCatalog.FindById("natural_full_run");

            // --- Part 1: Ghost Verification ---
            report.AppendLine("=== PART 1: Previous-Run Ghost System Verification ===");
            bool prevDisk = ClimbGhostStorage.PersistToDiskEnabled;
            bool prevGhostEnabled = ClimbGhostSettings.Enabled;
            var prevSrc = ClimbGhostSettings.SourceKind;
            ClimbGhostStorage.PersistToDiskEnabled = false;
            ClimbGhostStorage.ClearInMemoryOnly();

            // 1a. Bounded long-run decimation check (>12,000 samples stays <= 12,000)
            var longGhost = new ClimbGhostRecording();
            longGhost.ResetForCapture(ClimbGhostRunOrigin.Human, 4242, "Human", "Default");
            for (int i = 0; i < 15000; i++)
                longGhost.AddSampleBounded(new ClimbGhostSample { simTime = i * 0.04f, posX = Mathf.Sin(i * 0.05f) * 3f, posY = i * 0.2f, score = i * 20, facingSign = 1, squashY = 1f });
            AssertCheck(longGhost.samples.Count <= ClimbGhostRecording.MaxSamples && longGhost.samples[0].simTime == 0f && longGhost.samples[longGhost.samples.Count - 1].simTime > 590f,
                $"Ghost bounded decimation verified (15,000 pushed -> {longGhost.samples.Count} <= {ClimbGhostRecording.MaxSamples}, interval={longGhost.EffectiveSampleInterval:F3}s)",
                $"Ghost decimation failed: count={longGhost.samples.Count}");

            // 1b. Wrap-boundary interpolation & slot separation check
            var wrapGhost = new ClimbGhostRecording();
            wrapGhost.ResetForCapture(ClimbGhostRunOrigin.Human, 9001, "Human", "Default");
            wrapGhost.AddSampleBounded(new ClimbGhostSample { simTime = 0.0f, posX = 4.5f, posY = 2f, score = 100, facingSign = 1, squashY = 1f });
            wrapGhost.AddSampleBounded(new ClimbGhostSample { simTime = 0.04f, posX = -4.5f, posY = 2.4f, score = 140, facingSign = 1, squashY = 1f });
            wrapGhost.FinalizeCapture(140, 2.4f, 0.04f, "Fall", new ClimbGhostSample { simTime = 0.04f, posX = -4.5f, posY = 2.4f, score = 140, facingSign = 1, squashY = 1f });
            wrapGhost.EvaluateAt(0.02f, 4.7f, true, out var wrapMid, out _);
            bool wrapCorrect = Mathf.Abs(wrapMid.posX) >= 4.4f; // Interpolated across +-4.7 seam, NOT through 0!
            ClimbGhostStorage.StoreCompletedRun(wrapGhost, false);

            var botGhost = new ClimbGhostRecording();
            botGhost.ResetForCapture(ClimbGhostRunOrigin.Automated, 9002, "Expert", "Default");
            botGhost.AddSampleBounded(new ClimbGhostSample { simTime = 0f, posX = 0f, posY = 0f, score = 0, facingSign = 1, squashY = 1f });
            botGhost.FinalizeCapture(5200, 52f, 6f, "MaxDur", new ClimbGhostSample { simTime = 6f, posX = 1f, posY = 52f, score = 5200, facingSign = 1, squashY = 1f });
            ClimbGhostStorage.StoreCompletedRun(botGhost, false);

            var hSlot = ClimbGhostStorage.GetGhostForSource(ClimbGhostSourceKind.LastHuman);
            var aSlot = ClimbGhostStorage.GetGhostForSource(ClimbGhostSourceKind.LastAutomated);
            var bSlot = ClimbGhostStorage.GetGhostForSource(ClimbGhostSourceKind.BestRecorded);
            AssertCheck(wrapCorrect && hSlot.runOrigin == ClimbGhostRunOrigin.Human && aSlot.runOrigin == ClimbGhostRunOrigin.Automated && bSlot.finalScore == 5200,
                $"Ghost wrap interpolation (midX={wrapMid.posX:F2}) & separate Human/Automated/Best slots verified",
                $"Ghost slot/wrap error: midX={wrapMid.posX:F2}, h={hSlot?.runOrigin}, a={aSlot?.runOrigin}, best={bSlot?.finalScore}");

            // 1c. Strict gameplay non-interference (identical replay result with Ghost OFF vs Ghost ON) + live visual & pause & end fade checks
            var baseRecTask = new SimulationRunTask
            {
                label = "GhostBaselineSrc",
                agentProfile = expert,
                gameplayProfile = gp,
                scenario = natural,
                proceduralSeed = 4242,
                agentSeed = 1111,
                requestedSpeed = 2f,
                maxSimDuration = 2.6f,
                recordingDetail = RecordingDetailMode.FullRunRecording
            };
            runner.CompactAnalyticsMode = false;
            runner.MaxRetainedRecordings = 2;
            bool recDone = false;
            void CaptureRecDone(PlaytestSessionData _) => recDone = true;
            runner.BatchCompleted += CaptureRecDone;
            runner.StartBatchExperiment(gm, "GhostRecSrc", new[] { baseRecTask }, false);
            int gg = 0;
            while (!recDone && runner.IsBusy && gg++ < 4000) yield return null;
            runner.BatchCompleted -= CaptureRecDone;
            var replayRec = runner.RetainedRecordings.Count > 0 ? runner.RetainedRecordings[0] : null;
            runner.StopSession();

            int scoreGhostOff = -1, scoreGhostOn = -2;
            Vector2 posOff = Vector2.zero, posOn = Vector2.zero;
            bool ghostVisualSafe = false, ghostPausedSafe = false, ghostFinishedFaded = false;

            string ghostDiag = string.Empty;
            if (replayRec != null)
            {
                int exactTicks = Mathf.Clamp(replayRec.recordedTickCount, 40, 120);
                ClimbGhostSettings.Enabled = false;
                runner.StartInputReplayRun(gm, replayRec, gp, 2f, exactTicks);
                int gOff = 0;
                while (runner.IsBusy && gOff++ < 1000) yield return null;
                scoreGhostOff = runner.LastCompletedEndScore;
                posOff = runner.LastCompletedEndPosition;
                runner.StopSession();

                var replayGhost = ClimbGhostRecording.FromRunRecording(replayRec);
                ClimbGhostStorage.StoreCompletedRun(replayGhost, false);
                ClimbGhostSettings.SourceKind = ClimbGhostSourceKind.BestRecorded;
                ClimbGhostSettings.Enabled = true;

                runner.StartInputReplayRun(gm, replayRec, gp, 2f, exactTicks);
                var startCtrl = ClimbGhostController.Instance;
                var startVr = startCtrl != null ? startCtrl.VisualRoot : null;
                ghostVisualSafe = startVr != null && startVr.GetComponent<Collider2D>() == null && startVr.GetComponent<Rigidbody2D>() == null;
                int gOn = 0;
                while (runner.IsBusy && gOn++ < 1000)
                {
                    yield return null;
                }
                scoreGhostOn = runner.LastCompletedEndScore;
                posOn = runner.LastCompletedEndPosition;
                runner.StopSession();

                // Dedicated Pause Freeze verification (kept separate from deterministic pos comparison)
                runner.StartSpectatorRun(gm, expert, gp, natural, 4242, 1111, 2f, 0f, 0, RecordingDetailMode.SummaryOnly);
                for (int i = 0; i < 15; i++) yield return null;
                var pCtrl = ClimbGhostController.Instance;
                runner.TogglePause();
                bool isPausedNow = gm.IsPaused;
                float elBefore = pCtrl != null ? pCtrl.PlaybackElapsed : -1f;
                for (int i = 0; i < 4; i++) yield return null;
                float elAfter = pCtrl != null ? pCtrl.PlaybackElapsed : -2f;
                ghostPausedSafe = isPausedNow && elBefore > 0f && Mathf.Approximately(elBefore, elAfter);
                ghostDiag += $"pauseNow={isPausedNow},elB={elBefore:F3},elA={elAfter:F3}; ";
                runner.TogglePause();
                runner.StopSession();
            }

            // End-of-recording fade check while alive in active climb
            var shortGhost = new ClimbGhostRecording();
            shortGhost.ResetForCapture(ClimbGhostRunOrigin.Human, 4242, "Human", "Default");
            shortGhost.AddSampleBounded(new ClimbGhostSample { simTime = 0f, posX = 0f, posY = 0f, score = 10, facingSign = 1, squashY = 1f });
            shortGhost.FinalizeCapture(50, 2f, 0.25f, "Fall", new ClimbGhostSample { simTime = 0.25f, posX = 0.5f, posY = 2f, score = 50, facingSign = 1, squashY = 1f });
            ClimbGhostStorage.ClearInMemoryOnly();
            ClimbGhostStorage.StoreCompletedRun(shortGhost, false);
            ClimbGhostSettings.Enabled = true;
            ClimbGhostSettings.SourceKind = ClimbGhostSourceKind.LastHuman;
            runner.StartSpectatorRun(gm, expert, gp, natural, 4242, 1111, 4f, 0f, 0, RecordingDetailMode.SummaryOnly);
            int fg = 0;
            while (fg++ < 600)
            {
                yield return null;
                var gc = ClimbGhostController.Instance;
                if (gc != null && gc.PlaybackElapsed >= 2.2f) break;
            }
            var gcEnd = ClimbGhostController.Instance;
            bool visActive = gcEnd != null && gcEnd.VisualRoot != null && gcEnd.VisualRoot.activeSelf;
            float pbEl = gcEnd != null ? gcEnd.PlaybackElapsed : -1f;
            ghostFinishedFaded = gcEnd != null && gcEnd.IsPlaybackFinished && !visActive;
            ghostDiag += $"fg={fg},pbEl={pbEl:F3},fin={gcEnd?.IsPlaybackFinished},visAct={visActive}";
            runner.StopSession();

            AssertCheck(scoreGhostOff >= 0 && scoreGhostOff == scoreGhostOn && Vector2.Distance(posOff, posOn) < 0.001f && ghostVisualSafe && ghostPausedSafe && ghostFinishedFaded,
                $"Ghost strict zero-interference (scoreOff={scoreGhostOff} == scoreOn={scoreGhostOn}, dPos={Vector2.Distance(posOff, posOn):F5}), zero colliders/RB2D, pause lock & end fade verified",
                $"Ghost runtime check failed: off={scoreGhostOff}, on={scoreGhostOn}, dPos={Vector2.Distance(posOff, posOn):F4}, vis={ghostVisualSafe}, pause={ghostPausedSafe}, fade={ghostFinishedFaded} [{ghostDiag}]");

            ClimbGhostSettings.Enabled = prevGhostEnabled;
            ClimbGhostSettings.SourceKind = prevSrc;
            ClimbGhostStorage.ClearInMemoryOnly();
            ClimbGhostStorage.PersistToDiskEnabled = prevDisk;

            // --- Part 2: Extended Scenarios + Seed 1003 Loop Escape Regression ---
            report.AppendLine();
            report.AppendLine("=== PART 2: Extended Scenarios (22 Controlled + Seed 1003 Regression) ===");
            string[] scenIds =
            {
                "move_wide_static", "move_alternating", "move_narrow", "move_screen_wrap",
                "plat_h_moving", "plat_v_moving", "plat_breakable",
                "enemy_static", "enemy_moving", "enemy_shooting",
                "pu_spring", "pu_freeze", "pu_rocket",
                "narrow_ledge_precision", "late_direction_reversal", "multistep_branch_route",
                "moving_phase_reversal", "projectile_descent_evasion", "planned_enemy_stomp",
                "emergency_lower_recovery", "rocket_exit_hazards"
            };

            runner.CompactAnalyticsMode = true;
            runner.MaxRetainedRecordings = 0;
            for (int i = 0; i < scenIds.Length; i++)
            {
                var sc = ClimbScenarioCatalog.FindById(scenIds[i]);
                ClimbRunSummary sum = default;
                bool sDone = false;
                void CapDone(ClimbRunSummary s) { sum = s; sDone = true; }
                runner.RunCompleted += CapDone;
                runner.StartBatchExperiment(gm, "ExtScen_" + scenIds[i], new[]
                {
                    new SimulationRunTask
                    {
                        label = scenIds[i],
                        agentProfile = expert,
                        gameplayProfile = gp,
                        scenario = sc,
                        proceduralSeed = 5000,
                        agentSeed = 6000,
                        requestedSpeed = 4f,
                        maxSimDuration = 8.5f,
                        recordingDetail = RecordingDetailMode.SummaryOnly
                    }
                }, true);
                int sg = 0;
                while (!sDone && runner.IsBusy && sg++ < 2000) yield return null;
                runner.RunCompleted -= CapDone;
                runner.StopSession();

                bool ok = sum.successfulLandings >= 2 && sum.maximumAltitude > 1.5f;
                if (scenIds[i].StartsWith("pu_")) ok &= sum.powerupsCollected >= 1;
                if (scenIds[i] == "planned_enemy_stomp") ok &= sum.plannedStomps >= 1 || sum.enemyStomps >= 1;
                AssertCheck(ok,
                    $"Scenario '{scenIds[i]}': land={sum.successfulLandings}, alt={sum.maximumAltitude:F1}m, stomps={sum.enemyStomps} (plan={sum.plannedStomps}), pu={sum.powerupsCollected}, errX={sum.meanLandingXError:F3}m",
                    $"Scenario '{scenIds[i]}' FAILED: land={sum.successfulLandings}, alt={sum.maximumAltitude:F1}m, cause={sum.deathCause}");
            }

            // Explicit Seed 1003 regression check for BOTH Expert and Oracle (previously stalled at ~5,159!)
            var regSc = ClimbScenarioCatalog.FindById("seed_1003_stall_regression");
            var regTasks = new[]
            {
                new SimulationRunTask { label = "Reg1003_Expert", agentProfile = expert, gameplayProfile = gp, scenario = regSc, proceduralSeed = 1003, agentSeed = 5003, requestedSpeed = 4f, maxSimDuration = 45f, recordingDetail = RecordingDetailMode.SummaryOnly },
                new SimulationRunTask { label = "Reg1003_Oracle", agentProfile = oracle, gameplayProfile = gp, scenario = regSc, proceduralSeed = 1003, agentSeed = 5003, requestedSpeed = 4f, maxSimDuration = 45f, recordingDetail = RecordingDetailMode.SummaryOnly }
            };
            bool regDone = false;
            void OnRegDone(PlaytestSessionData _) => regDone = true;
            runner.BatchCompleted += OnRegDone;
            runner.StartBatchExperiment(gm, "Seed1003_Reg", regTasks, true, 60.0);
            int rg = 0;
            while (!regDone && runner.IsBusy && rg++ < 20000) yield return null;
            runner.BatchCompleted -= OnRegDone;
            var regSession = runner.SessionData;
            runner.StopSession();
            for (int r = 0; r < regSession.runs.Count; r++)
            {
                var rr = regSession.runs[r];
                AssertCheck(rr.finalScore > 5500 && rr.terminationReason != RunTerminationReason.NoProgressWatchdog,
                    $"Seed 1003 loop escape PASS ({rr.agentName}): Score={rr.finalScore} (>5159), Term={rr.terminationReason}, Land={rr.successfulLandings}/{rr.attemptedLandings}",
                    $"Seed 1003 stalled ({rr.agentName}): Score={rr.finalScore}, Term={rr.terminationReason}");
            }

            // --- Part 3: Simulation Speed Consistency (1x vs 2x vs 4x vs 8x, 600 ticks, Seed 4242) ---
            report.AppendLine();
            report.AppendLine("=== PART 3: Simulation Speed Consistency (Seed 4242, 600 ticks) ===");
            float[] speeds = { 2f, 4f, 8f, 1f };
            var speedTasks = new List<SimulationRunTask>();
            for (int s = 0; s < speeds.Length; s++)
            {
                speedTasks.Add(new SimulationRunTask
                {
                    label = $"Speed_{speeds[s]:F0}x",
                    agentProfile = expert,
                    gameplayProfile = gp,
                    scenario = natural,
                    proceduralSeed = 4242,
                    agentSeed = 4242,
                    requestedSpeed = speeds[s],
                    maxPhysicsTicks = 600,
                    maxSimDuration = 0f,
                    recordingDetail = RecordingDetailMode.SummaryOnly
                });
            }
            bool spDone = false;
            void OnSpDone(PlaytestSessionData _) => spDone = true;
            runner.BatchCompleted += OnSpDone;
            runner.StartBatchExperiment(gm, "SpeedParity600", speedTasks, true, 90.0);
            int spg = 0;
            while (!spDone && runner.IsBusy && spg++ < 20000) yield return null;
            runner.BatchCompleted -= OnSpDone;
            var spSession = runner.SessionData;
            runner.StopSession();

            int baseScore = spSession.runs.Count > 0 ? spSession.runs[0].finalScore : 0;
            int maxScoreDrift = 0;
            float maxAltDrift = 0f;
            float baseAlt = spSession.runs.Count > 0 ? spSession.runs[0].maximumAltitude : 0f;
            for (int i = 0; i < spSession.runs.Count; i++)
            {
                var r = spSession.runs[i];
                int dScore = Mathf.Abs(r.finalScore - baseScore);
                float dAlt = Mathf.Abs(r.maximumAltitude - baseAlt);
                if (dScore > maxScoreDrift) maxScoreDrift = dScore;
                if (dAlt > maxAltDrift) maxAltDrift = dAlt;
                report.AppendLine($"  {r.requestedSpeed:F0}x -> Ticks={r.physicsTickCount}, Score={r.finalScore}, Alt={r.maximumAltitude:F2}m, Land={r.successfulLandings}, AchSpeed={r.achievedSpeed:F2}x, ErrX={r.meanLandingXError:F3}m");
            }
            AssertCheck(spSession.runs.Count == 4 && maxScoreDrift <= 50,
                $"Cross-speed parity 1x..8x within tight bound (maxScoreDrift={maxScoreDrift}, maxAltDrift={maxAltDrift:F2}m)",
                $"Excessive speed drift across 1x..8x: maxScoreDrift={maxScoreDrift}, maxAltDrift={maxAltDrift:F2}m");

            // --- Part 4: Endurance Mono Memory Stability (12 consecutive high-speed runs) ---
            report.AppendLine();
            report.AppendLine("=== PART 4: Endurance Memory Stability (12 consecutive runs @ 8x) ===");
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long monoStart = Profiler.GetMonoUsedSizeLong();
            var memTasks = new List<SimulationRunTask>(12);
            for (int i = 0; i < 12; i++)
            {
                memTasks.Add(new SimulationRunTask
                {
                    label = "MemRun_" + i,
                    agentProfile = expert,
                    gameplayProfile = gp,
                    scenario = natural,
                    proceduralSeed = 8000 + i,
                    agentSeed = 9000 + i,
                    requestedSpeed = 8f,
                    maxSimDuration = 12f,
                    recordingDetail = RecordingDetailMode.SummaryOnly
                });
            }
            bool mDone = false;
            void OnMDone(PlaytestSessionData _) => mDone = true;
            runner.BatchCompleted += OnMDone;
            runner.StartBatchExperiment(gm, "EnduranceMem12", memTasks, true, 90.0);
            int mg = 0;
            while (!mDone && runner.IsBusy && mg++ < 20000) yield return null;
            runner.BatchCompleted -= OnMDone;
            runner.StopSession();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long monoEnd = Profiler.GetMonoUsedSizeLong();
            double deltaKb = (monoEnd - monoStart) / 1024.0;
            report.AppendLine($"  Mono Start={monoStart / 1024.0:F1} KB -> End={monoEnd / 1024.0:F1} KB | Net Delta={deltaKb:F1} KB");
            AssertCheck(deltaKb < 512.0,
                $"12-run endurance Mono heap bounded (Net Delta={deltaKb:F1} KB < 512 KB)",
                $"Mono heap grew unexpectedly over 12 runs: {deltaKb:F1} KB");

            UnityEngine.Object.Destroy(runnerGo);
            gm.QuitRun();
            gm.SetForcedPractice(false);
            gm.SetExternalRunProfile(null);
        }

        // =====================================================================
        // 2. AUTOMATED MULTI-SEED CALIBRATION + BEFORE/AFTER 20-SEED BENCHMARK
        // =====================================================================
        static IEnumerator CalibAndBenchRoutine(GameManager gm)
        {
            yield return null;
            var runnerGo = new GameObject("CalibBenchRunner");
            var runner = runnerGo.AddComponent<ClimbSimulationRunner>();
            runner.EnsureBound(gm);
            runner.CompactAnalyticsMode = true;
            runner.MaxRetainedRecordings = 0;

            var gp = AssetDatabase.LoadAssetAtPath<GameplayProfile>(ClimbAgentProfileAssets.DefaultGameplayPath);
            var natural = ClimbScenarioCatalog.FindById("natural_full_run");

            var expert = LoadAgent(AgentPresetKind.Expert);
            var eliteHuman = LoadAgent(AgentPresetKind.EliteHumanLike);
            var eliteAnalyt = LoadAgent(AgentPresetKind.EliteAnalytical);
            var oracle = LoadAgent(AgentPresetKind.Oracle);
            var beginner = LoadAgent(AgentPresetKind.Beginner);
            var inter = LoadAgent(AgentPresetKind.Intermediate);
            var adv = LoadAgent(AgentPresetKind.Advanced);

            // --- Part A: Automated Calibration (Disjoint Train / Validate / Unseen Split) ---
            report.AppendLine("=== PART A: Automated Multi-Seed Calibration (Expert) ===");
            int[] calSeeds = { 3001, 3002, 3003, 3004, 3005, 3006 };
            int[] valSeeds = { 3101, 3102, 3103, 3104, 3105, 3106 };
            int[] unseenSeeds = { 3201, 3202, 3203, 3204, 3205, 3206, 3207, 3208, 3209, 3210, 3211, 3212 };
            bool disjoint = ClimbAgentCalibrator.AreSeedSetsDisjoint(calSeeds, valSeeds, unseenSeeds);
            AssertCheck(disjoint, "Calibration / Validation / Unseen seed sets are strictly disjoint", "Seed split overlap!");

            var sw = Stopwatch.StartNew();
            var baseParams = CalibrationParameterSet.FromProfile(expert);
            var rng = new System.Random(12345);
            var candidates = ClimbAgentCalibrator.GenerateSearchCandidates(baseParams, 1.0f, 5, rng);

            // 1. Evaluate all candidates on Calibration seeds
            var calTasks = new List<SimulationRunTask>();
            for (int c = 0; c < candidates.Count; c++)
            {
                var clone = ClimbAgentCalibrator.CreateClonedProfile(expert, candidates[c], $"Cal_{c}");
                for (int s = 0; s < calSeeds.Length; s++)
                    calTasks.Add(new SimulationRunTask { label = $"Cal_{c}", agentProfile = clone, gameplayProfile = gp, scenario = natural, proceduralSeed = calSeeds[s], agentSeed = calSeeds[s] ^ 0x1357, requestedSpeed = 4f, maxSimDuration = 90f, maxScore = 250000, recordingDetail = RecordingDetailMode.SummaryOnly });
            }
            bool calDone = false;
            void OnCalDone(PlaytestSessionData _) => calDone = true;
            runner.BatchCompleted += OnCalDone;
            runner.StartBatchExperiment(gm, "AutoCalib_Train", calTasks, true, 180.0);
            int cg = 0;
            while (!calDone && runner.IsBusy && cg++ < 200000) yield return null;
            runner.BatchCompleted -= OnCalDone;
            var calSess = runner.SessionData;
            runner.StopSession();

            var calBreakdowns = new CalibrationFitnessBreakdown[candidates.Count];
            int bestCalIdx = 0, secondCalIdx = 0;
            for (int c = 0; c < candidates.Count; c++)
            {
                calBreakdowns[c] = ClimbAgentCalibrator.ComputeCompositeFitness(calSess.runs, c * calSeeds.Length, calSeeds.Length);
                if (calBreakdowns[c].compositeFitness > calBreakdowns[bestCalIdx].compositeFitness)
                {
                    secondCalIdx = bestCalIdx;
                    bestCalIdx = c;
                }
                else if (c != bestCalIdx && (secondCalIdx == bestCalIdx || calBreakdowns[c].compositeFitness > calBreakdowns[secondCalIdx].compositeFitness))
                {
                    secondCalIdx = c;
                }
            }

            // 2. Validate baseline (0) + top candidates on disjoint Validation seeds
            var valPoolIdx = new List<int> { 0 };
            if (!valPoolIdx.Contains(bestCalIdx)) valPoolIdx.Add(bestCalIdx);
            if (!valPoolIdx.Contains(secondCalIdx)) valPoolIdx.Add(secondCalIdx);

            var valTasks = new List<SimulationRunTask>();
            for (int i = 0; i < valPoolIdx.Count; i++)
            {
                int cid = valPoolIdx[i];
                var clone = ClimbAgentCalibrator.CreateClonedProfile(expert, candidates[cid], $"Val_{cid}");
                for (int s = 0; s < valSeeds.Length; s++)
                    valTasks.Add(new SimulationRunTask { label = $"Val_{cid}", agentProfile = clone, gameplayProfile = gp, scenario = natural, proceduralSeed = valSeeds[s], agentSeed = valSeeds[s] ^ 0x1357, requestedSpeed = 4f, maxSimDuration = 90f, maxScore = 250000, recordingDetail = RecordingDetailMode.SummaryOnly });
            }
            bool valDone = false;
            void OnValDone(PlaytestSessionData _) => valDone = true;
            runner.BatchCompleted += OnValDone;
            runner.StartBatchExperiment(gm, "AutoCalib_Val", valTasks, true, 120.0);
            int vg = 0;
            while (!valDone && runner.IsBusy && vg++ < 200000) yield return null;
            runner.BatchCompleted -= OnValDone;
            var valSess = runner.SessionData;
            runner.StopSession();

            CalibrationFitnessBreakdown baseValBreak = default, bestValBreak = default;
            int valWinnerCid = 0;
            for (int i = 0; i < valPoolIdx.Count; i++)
            {
                var fb = ClimbAgentCalibrator.ComputeCompositeFitness(valSess.runs, i * valSeeds.Length, valSeeds.Length);
                if (i == 0) { baseValBreak = fb; bestValBreak = fb; valWinnerCid = valPoolIdx[0]; }
                else if (fb.compositeFitness > bestValBreak.compositeFitness)
                {
                    bestValBreak = fb;
                    valWinnerCid = valPoolIdx[i];
                }
            }

            // 3. Final Unseen Evaluation on 12 unseen seeds
            var unseenTasks = new List<SimulationRunTask>();
            var baseUnseenClone = ClimbAgentCalibrator.CreateClonedProfile(expert, baseParams, "BaseUnseen");
            var bestUnseenClone = ClimbAgentCalibrator.CreateClonedProfile(expert, candidates[valWinnerCid], "CalibratedUnseen");
            for (int s = 0; s < unseenSeeds.Length; s++)
                unseenTasks.Add(new SimulationRunTask { label = "BaseUnseen", agentProfile = baseUnseenClone, gameplayProfile = gp, scenario = natural, proceduralSeed = unseenSeeds[s], agentSeed = unseenSeeds[s] ^ 0x1357, requestedSpeed = 4f, maxSimDuration = 120f, maxScore = 300000, recordingDetail = RecordingDetailMode.SummaryOnly });
            for (int s = 0; s < unseenSeeds.Length; s++)
                unseenTasks.Add(new SimulationRunTask { label = "BestUnseen", agentProfile = bestUnseenClone, gameplayProfile = gp, scenario = natural, proceduralSeed = unseenSeeds[s], agentSeed = unseenSeeds[s] ^ 0x1357, requestedSpeed = 4f, maxSimDuration = 120f, maxScore = 300000, recordingDetail = RecordingDetailMode.SummaryOnly });

            bool unDone = false;
            void OnUnDone(PlaytestSessionData _) => unDone = true;
            runner.BatchCompleted += OnUnDone;
            runner.StartBatchExperiment(gm, "AutoCalib_Unseen", unseenTasks, true, 180.0);
            int ug = 0;
            while (!unDone && runner.IsBusy && ug++ < 250000) yield return null;
            runner.BatchCompleted -= OnUnDone;
            var unSess = runner.SessionData;
            runner.StopSession();
            sw.Stop();

            var baseUnBreak = ClimbAgentCalibrator.ComputeCompositeFitness(unSess.runs, 0, unseenSeeds.Length);
            var bestUnBreak = ClimbAgentCalibrator.ComputeCompositeFitness(unSess.runs, unseenSeeds.Length, unseenSeeds.Length);

            var calReport = new CalibrationReport
            {
                baseProfileName = expert.displayName,
                calibrationSeeds = calSeeds,
                validationSeeds = valSeeds,
                unseenEvalSeeds = unseenSeeds,
                baselineParams = baseParams,
                bestParams = candidates[valWinnerCid],
                baselineCalib = calBreakdowns[0],
                bestCalib = calBreakdowns[valWinnerCid],
                baselineValid = baseValBreak,
                bestValid = bestValBreak,
                baselineUnseen = baseUnBreak,
                bestUnseen = bestUnBreak,
                totalEvaluatedRuns = calSess.runs.Count + valSess.runs.Count + unSess.runs.Count,
                wallClockSeconds = sw.Elapsed.TotalSeconds,
                acceptedImprovement = valWinnerCid != 0 && bestValBreak.compositeFitness > baseValBreak.compositeFitness
            };
            report.AppendLine(ClimbAgentCalibrator.FormatReport(calReport));

            // Always save calibrated winner as new asset (never overwrite Expert.asset!)
            string calAssetPath = $"{ClimbAgentProfileAssets.AgentFolder}/Calibrated_Expert.asset";
            var existingCal = AssetDatabase.LoadAssetAtPath<ClimbAgentProfile>(calAssetPath);
            if (existingCal == null)
            {
                var newAsset = UnityEngine.Object.Instantiate(expert);
                newAsset.displayName = "Expert (Calibrated)";
                calReport.bestParams.ApplyToProfile(newAsset);
                AssetDatabase.CreateAsset(newAsset, calAssetPath);
            }
            else
            {
                existingCal.displayName = "Expert (Calibrated)";
                calReport.bestParams.ApplyToProfile(existingCal);
                EditorUtility.SetDirty(existingCal);
            }
            AssetDatabase.SaveAssets();

            // --- Part B: Before vs After Benchmark (20 shared seeds 2001..2020, 180s, 300k cap, 4x) ---
            report.AppendLine("=== PART B: Direct Before/After Benchmark (20 Shared Seeds 2001..2020, 180s, 300k cap) ===");
            var origExpert = ClimbAgentProfile.CreateOriginalBaseline(AgentPresetKind.Expert);
            var origOracle = ClimbAgentProfile.CreateOriginalBaseline(AgentPresetKind.Oracle);
            ClimbAgentProfile[] benchAgents = { origExpert, expert, eliteHuman, eliteAnalyt, origOracle, oracle };

            var benchTasks = new List<SimulationRunTask>(120);
            for (int a = 0; a < benchAgents.Length; a++)
            {
                for (int s = 0; s < 20; s++)
                {
                    benchTasks.Add(new SimulationRunTask
                    {
                        label = benchAgents[a].displayName,
                        agentProfile = benchAgents[a],
                        gameplayProfile = gp,
                        scenario = natural,
                        proceduralSeed = 2001 + s,
                        agentSeed = 7001 + s,
                        requestedSpeed = 4f,
                        maxSimDuration = 180f,
                        maxScore = 300000,
                        recordingDetail = RecordingDetailMode.SummaryOnly
                    });
                }
            }

            bool bDone = false;
            void OnBDone(PlaytestSessionData _) => bDone = true;
            runner.BatchCompleted += OnBDone;
            runner.StartBatchExperiment(gm, "Benchmark_BeforeAfter_20Seeds", benchTasks, true, 360.0);
            int bg = 0;
            while (!bDone && runner.IsBusy && bg++ < 600000) yield return null;
            runner.BatchCompleted -= OnBDone;
            var bSession = runner.SessionData;
            runner.StopSession();

            for (int a = 0; a < benchAgents.Length; a++)
                ClimbPlaytestVerification.AppendBenchmarkStats(report, bSession, benchAgents[a].displayName);

            // Part C: Skill Ladder Check (Beginner -> Intermediate -> Advanced -> Expert on 2001..2008)
            report.AppendLine("=== PART C: Skill Tier Differentiation (Seeds 2001..2008, 120s, 300k) ===");
            ClimbAgentProfile[] tierAgents = { beginner, inter, adv, expert };
            var tierTasks = new List<SimulationRunTask>(32);
            for (int a = 0; a < tierAgents.Length; a++)
                for (int s = 0; s < 8; s++)
                    tierTasks.Add(new SimulationRunTask { label = tierAgents[a].displayName, agentProfile = tierAgents[a], gameplayProfile = gp, scenario = natural, proceduralSeed = 2001 + s, agentSeed = 7001 + s, requestedSpeed = 4f, maxSimDuration = 120f, maxScore = 300000, recordingDetail = RecordingDetailMode.SummaryOnly });
            bool tDone = false;
            void OnTDone(PlaytestSessionData _) => tDone = true;
            runner.BatchCompleted += OnTDone;
            runner.StartBatchExperiment(gm, "SkillTier_8Seeds", tierTasks, true, 180.0);
            int tg = 0;
            while (!tDone && runner.IsBusy && tg++ < 300000) yield return null;
            runner.BatchCompleted -= OnTDone;
            var tSession = runner.SessionData;
            runner.StopSession();
            for (int a = 0; a < tierAgents.Length; a++)
                ClimbPlaytestVerification.AppendBenchmarkStats(report, tSession, tierAgents[a].displayName);

            UnityEngine.Object.Destroy(origExpert);
            UnityEngine.Object.Destroy(origOracle);
            UnityEngine.Object.Destroy(runnerGo);
            gm.QuitRun();
            gm.SetForcedPractice(false);
            gm.SetExternalRunProfile(null);
        }

        // =====================================================================
        // 3. ORGANIC HIGH-SCORE ENDURANCE CHALLENGE (UNSEEN SEEDS 5001..5008)
        // =====================================================================
        static IEnumerator HighScoreRoutine(GameManager gm)
        {
            yield return null;
            var runnerGo = new GameObject("HighScoreRunner");
            var runner = runnerGo.AddComponent<ClimbSimulationRunner>();
            runner.EnsureBound(gm);
            runner.CompactAnalyticsMode = true;
            runner.MaxRetainedRecordings = 0;

            var gp = AssetDatabase.LoadAssetAtPath<GameplayProfile>(ClimbAgentProfileAssets.DefaultGameplayPath);
            var natural = ClimbScenarioCatalog.FindById("natural_full_run");

            var expert = LoadAgent(AgentPresetKind.Expert);
            var eliteHuman = LoadAgent(AgentPresetKind.EliteHumanLike);
            var eliteAnalyt = LoadAgent(AgentPresetKind.EliteAnalytical);
            var oracle = LoadAgent(AgentPresetKind.Oracle);

            report.AppendLine("=== Organic High-Score Endurance Challenge (8 Unseen Seeds 5001..5008, Natural Score 0, 360s cap, 350k cap) ===");
            ClimbAgentProfile[] challengeAgents = { expert, eliteHuman, eliteAnalyt, oracle };
            var tasks = new List<SimulationRunTask>(32);
            for (int a = 0; a < challengeAgents.Length; a++)
            {
                for (int s = 0; s < 8; s++)
                {
                    tasks.Add(new SimulationRunTask
                    {
                        label = challengeAgents[a].displayName,
                        agentProfile = challengeAgents[a],
                        gameplayProfile = gp,
                        scenario = natural,
                        proceduralSeed = 5001 + s,
                        agentSeed = 9101 + s,
                        requestedSpeed = 8f,
                        maxSimDuration = 360f,
                        maxScore = 350000,
                        recordingDetail = RecordingDetailMode.SummaryOnly
                    });
                }
            }

            bool done = false;
            void OnDone(PlaytestSessionData _) => done = true;
            runner.BatchCompleted += OnDone;
            runner.StartBatchExperiment(gm, "HighScoreChallenge_8Unseen", tasks, true, 360.0);
            int guard = 0;
            while (!done && runner.IsBusy && guard++ < 800000) yield return null;
            runner.BatchCompleted -= OnDone;
            var session = runner.SessionData;
            runner.StopSession();

            for (int a = 0; a < challengeAgents.Length; a++)
                ClimbPlaytestVerification.AppendBenchmarkStats(report, session, challengeAgents[a].displayName);

            report.AppendLine("Individual Top Scores:");
            for (int i = 0; i < session.runs.Count; i++)
            {
                var r = session.runs[i];
                if (r.finalScore >= 100000)
                    report.AppendLine($"  {r.agentName,-22} | Seed={r.proceduralSeed} | Score={r.finalScore,7:N0} | Alt={r.maximumAltitude,6:F1}m | Dur={r.simulatedDuration,5:F1}s | Term={r.terminationReason} ({r.deathCause})");
            }

            UnityEngine.Object.Destroy(runnerGo);
            gm.QuitRun();
            gm.SetForcedPractice(false);
            gm.SetExternalRunProfile(null);
        }

        static ClimbAgentProfile LoadAgent(AgentPresetKind kind)
        {
            string path = $"{ClimbAgentProfileAssets.AgentFolder}/{kind}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<ClimbAgentProfile>(path);
            return asset != null ? asset : ClimbAgentProfile.CreateRuntimePreset(kind);
        }
    }
}
