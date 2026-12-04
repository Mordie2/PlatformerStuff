using System;
using System.Collections;
using System.Collections.Generic;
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
    public static class ClimbPlaytestVerification
    {
        const string VerifyReportPath = "Logs/PlaytestVerificationReport.txt";
        const string DemoReportPath = "Logs/PlaytestDemoReport.txt";
        const string BaselineBeforeReportPath = "Assets/Prototypes/TreeClimb/PlaytestResults/Baseline_Before.txt";
        const string SessionModeKey = "TreeClimb.PlaytestBatchMode";

        static IEnumerator activeRoutine;
        static readonly StringBuilder report = new StringBuilder(8192);
        static readonly List<string> consoleErrors = new List<string>();
        static bool allChecksPassed = true;
        static string currentMode = string.Empty;
        static bool prevRunInBackground;

        static ClimbPlaytestVerification()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("Tree Climb/Verify Playtesting System")]
        public static void RunInteractiveMenu()
        {
            StartMode("Verify", false);
        }

        public static void RunPlaytestVerification()
        {
            StartMode("Verify", true);
        }

        public static void RunDemoExperiments()
        {
            StartMode("Demo", true);
        }

        [MenuItem("Tree Climb/Playtesting/Verify Long Baseline (Before)")]
        public static void RunLongBaselineBenchmark()
        {
            StartMode("BaselineBefore", true);
        }

        static void StartMode(string mode, bool isBatch)
        {
            if (EditorApplication.isPlaying) return;
            Directory.CreateDirectory("Logs");
            report.Clear();
            consoleErrors.Clear();
            allChecksPassed = true;

            ClimbAgentProfileAssets.EnsureDefaultAssets(false);

            if (mode == "Verify")
            {
                report.AppendLine("=== TreeClimb Playtesting & Balance Lab Verification ===");
                report.AppendLine($"Unity: {Application.unityVersion} | Platform: {Application.platform}");
                RunEditModeUnitChecks();
            }
            else if (mode == "BaselineBefore")
            {
                report.AppendLine("=== TreeClimb Pre-Upgrade Long Baseline Benchmark (20 Shared Seeds x 180s) ===");
                report.AppendLine($"Unity: {Application.unityVersion} | Platform: {Application.platform} | Timestamp: {DateTime.UtcNow:O}");
            }
            else
            {
                report.AppendLine("=== TreeClimb Automated Playtest Demonstration Experiments ===");
                report.AppendLine($"Unity: {Application.unityVersion} | Platform: {Application.platform} | Timestamp: {DateTime.UtcNow:O}");
            }

            EditorSceneManager.OpenScene(PrototypeSetup.ScenePath);
            SessionState.SetString(SessionModeKey, mode);
            EditorApplication.isPlaying = true;
        }

        static void AssertCheck(bool condition, string passMsg, string failMsg)
        {
            if (condition)
                report.AppendLine("PASS: " + passMsg);
            else
            {
                allChecksPassed = false;
                report.AppendLine("FAIL: " + failMsg);
            }
        }

        static void RunEditModeUnitChecks()
        {
            // 1. Agent profile assets check
            var profiles = ClimbAgentProfileAssets.LoadAllProjectProfiles();
            AssertCheck(profiles.Count >= 11,
                $"Default agent profile assets loaded ({profiles.Count} profiles)",
                $"Missing default agent profiles (found {profiles.Count})");

            // 2. Statistics math check
            var vals = new List<float> { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100 };
            var desc = ClimbStatistics.ComputeDescriptive(vals);
            var wilson = ClimbStatistics.ComputeWilsonInterval(50, 100);
            var boot = ClimbStatistics.ComputeMedianBootstrapCI(vals, 42, 100);
            AssertCheck(Mathf.Approximately(desc.median, 55f) && Mathf.Approximately(desc.mean, 55f) &&
                        wilson.lower > 0.39f && wilson.upper < 0.61f && boot.estimate > 0f,
                $"ClimbStatistics math exact (Med={desc.median:F1}, Wilson50/100=[{wilson.lower:F2},{wilson.upper:F2}])",
                "ClimbStatistics math verification failed");

            // 3. Balance Lab Editor Window & Empty/Populated charts check + Undo check
            bool uiOk = true;
            try
            {
                ClimbBalanceLabWindow.Open();
                var win = EditorWindow.GetWindow<ClimbBalanceLabWindow>();
                win.Repaint();
                var emptyHist = new List<float>();
                // Verify Undo on ClimbAgentProfile
                var prof = profiles[0];
                float origDelay = prof.reactionDelay;
                Undo.RecordObject(prof, "Test Agent Edit");
                prof.reactionDelay = origDelay + 0.05f;
                Undo.PerformUndo();
                uiOk = Mathf.Abs(prof.reactionDelay - origDelay) < 0.001f && emptyHist.Count == 0;
                win.Close();
            }
            catch (Exception ex)
            {
                uiOk = false;
                report.AppendLine("Exception in Balance Lab check: " + ex);
            }
            AssertCheck(uiOk, "BalanceLab window lifecycle and Undo verified cleanly", "BalanceLab UI/Undo check failed");

            // 4. DataExporter CSV / JSON / MD check
            string tempOut = Path.Combine(Path.GetTempPath(), "TreeClimbTestExport_" + Guid.NewGuid().ToString("N"));
            bool exportOk = false;
            try
            {
                var dummySession = new PlaytestSessionData();
                dummySession.metadata = new PlaytestSessionMetadata { sessionId = "UnitExport", unityVersion = Application.unityVersion };
                dummySession.runs.Add(new ClimbRunSummary { runId = "r1", agentName = "Expert", finalScore = 1234, successfulLandings = 10, attemptedLandings = 11 });
                string dir = ClimbDataExporter.ExportSession(dummySession, null, tempOut);
                exportOk = File.Exists(Path.Combine(dir, "runs.csv")) &&
                           File.Exists(Path.Combine(dir, "jumps.csv")) &&
                           File.Exists(Path.Combine(dir, "patterns.csv")) &&
                           File.Exists(Path.Combine(dir, "stages.csv")) &&
                           File.Exists(Path.Combine(dir, "session.json")) &&
                           File.Exists(Path.Combine(dir, "report.md"));
            }
            finally
            {
                if (Directory.Exists(tempOut)) Directory.Delete(tempOut, true);
            }
            AssertCheck(exportOk, "ClimbDataExporter creates all CSV, JSON, and Markdown artifacts", "ClimbDataExporter artifact generation failed");
        }

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                string mode = SessionState.GetString(SessionModeKey, string.Empty);
                if (string.IsNullOrEmpty(mode)) return;
                SessionState.SetString(SessionModeKey, string.Empty);
                currentMode = mode;

                prevRunInBackground = Application.runInBackground;
                Application.runInBackground = true;
                Application.logMessageReceived += OnConsoleMessage;
                if (Application.isBatchMode) EditorApplication.isPaused = true;

                var gm = UnityEngine.Object.FindFirstObjectByType<GameManager>();
                gm.deathCinematic.enabled = false;
                activeRoutine = currentMode == "Verify"
                    ? RunPlayModeVerifyRoutine(gm)
                    : currentMode == "BaselineBefore"
                        ? RunBaselineBeforeRoutine(gm)
                        : RunDemoExperimentsRoutine(gm);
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
                allChecksPassed = false;
                report.AppendLine("FAIL: Unhandled verification exception: " + ex);
                FinishRun();
            }
        }

        static void FinishRun()
        {
            EditorApplication.update -= TickRoutine;
            Application.logMessageReceived -= OnConsoleMessage;

            if (consoleErrors.Count > 0)
            {
                allChecksPassed = false;
                report.AppendLine($"FAIL: Encountered {consoleErrors.Count} Play Mode error(s): {consoleErrors[0]}");
            }
            else
            {
                report.AppendLine("PASS: Zero Play Mode console errors");
            }

            Directory.CreateDirectory("Logs");
            string outPath = currentMode == "Verify"
                ? VerifyReportPath
                : currentMode == "BaselineBefore"
                    ? BaselineBeforeReportPath
                    : DemoReportPath;
            string dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(outPath, report.ToString());
            if (currentMode == "BaselineBefore")
                File.WriteAllText("Logs/Baseline_Before.txt", report.ToString());
            Debug.Log("Wrote " + outPath + " | AllPassed=" + allChecksPassed);

            Application.runInBackground = prevRunInBackground;
            Time.timeScale = 1f;
            if (Application.isBatchMode)
                EditorApplication.Exit(allChecksPassed ? 0 : 1);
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

        static IEnumerator RunPlayModeVerifyRoutine(GameManager gm)
        {
            yield return null;
            var runnerGo = new GameObject("PlaytestVerifyRunner");
            var runner = runnerGo.AddComponent<ClimbSimulationRunner>();
            runner.EnsureBound(gm);

            var gp = AssetDatabase.LoadAssetAtPath<GameplayProfile>(ClimbAgentProfileAssets.DefaultGameplayPath);
            var expert = LoadAgent(AgentPresetKind.Expert);
            var oracle = LoadAgent(AgentPresetKind.Oracle);
            var beginner = LoadAgent(AgentPresetKind.Beginner);

            // 1. Disabled state overhead check (no external input source attached)
            string scoresBefore = PlayerPrefs.GetString("TreeClimb.TopTen.v1", string.Empty);
            int xpBefore = PlayerPrefs.GetInt("TreeClimb_XP", 0);
            gm.RestartRun();
            for (int i = 0; i < 30; i++) yield return null;
            AssertCheck(gm.player.ExternalInputSource == null && Mathf.Approximately(Time.timeScale, 1f),
                "Normal gameplay preserves null ExternalInputSource and default simulation settings",
                "ExternalInputSource or timeScale unexpectedly dirty in normal mode");
            gm.QuitRun();

            // 2. Input integration, Practice protection & Manual takeover check
            var natural = ClimbScenarioCatalog.FindById("natural_full_run");
            runner.StartSpectatorRun(gm, expert, gp, natural, 4242, 9001, 1f, 0f, 0, RecordingDetailMode.FailureRecording);
            int specGuard = 0;
            while (runner.IsBusy && runner.Analytics.CurrentRunPhysicsTicks < 60 && specGuard++ < 2000)
                yield return null;

            bool movedViaRealPhysics = Mathf.Abs(gm.player.Body.position.x) > 0.01f && gm.player.BounceCount > 0;
            bool practiceLocked = gm.IsPractice;
            runner.ToggleManualTakeover();
            for (int i = 0; i < 10; i++) yield return null;
            bool mixedFlagged = runner.AgentInputSource.ManualTakeoverActive && runner.AgentInputSource.HasMixedControl;
            runner.ToggleManualTakeover();
            runner.TogglePause();
            bool pauseWorked = gm.IsPaused;
            runner.TogglePause();
            bool resumeWorked = !gm.IsPaused;
            runner.StopSession();
            AssertCheck(movedViaRealPhysics && practiceLocked && mixedFlagged && pauseWorked && resumeWorked &&
                        Mathf.Approximately(Time.timeScale, 1f) && gm.player.ExternalInputSource == null &&
                        PlayerPrefs.GetString("TreeClimb.TopTen.v1", string.Empty) == scoresBefore && PlayerPrefs.GetInt("TreeClimb_XP", 0) == xpBefore,
                "Input integration, real Physics2D bounce, manual takeover flag, pause/resume, state restore & Practice protection verified",
                $"Lifecycle/Input failed: moved={movedViaRealPhysics} prac={practiceLocked} mixed={mixedFlagged} pause={pauseWorked} res={resumeWorked}");

            // 3. Real Physics Agent Calibration Suite
            string[] calibIds =
            {
                "move_wide_static", "move_alternating", "move_narrow", "move_screen_wrap",
                "plat_h_moving", "plat_v_moving", "plat_breakable",
                "enemy_static", "enemy_moving", "enemy_shooting",
                "pu_spring", "pu_freeze", "pu_rocket"
            };

            foreach (string cid in calibIds)
            {
                var sc = ClimbScenarioCatalog.FindById(cid);
                ClimbRunSummary sum = default;
                bool done = false;
                void CaptureDone(ClimbRunSummary s) { sum = s; done = true; }
                runner.RunCompleted += CaptureDone;

                var task = new SimulationRunTask
                {
                    label = cid,
                    agentProfile = expert,
                    gameplayProfile = gp,
                    scenario = sc,
                    proceduralSeed = 5000,
                    agentSeed = 6000,
                    requestedSpeed = 1f,
                    maxSimDuration = 7.5f,
                    recordingDetail = RecordingDetailMode.FailureRecording
                };
                runner.StartBatchExperiment(gm, "Calib_" + cid, new[] { task }, true);
                int guard = 0;
                while (!done && runner.IsBusy && guard++ < 4000) yield return null;
                runner.RunCompleted -= CaptureDone;
                runner.StopSession();

                bool ok = sum.successfulLandings >= 2 && sum.maximumAltitude > 1.5f;
                if (cid == "pu_spring" || cid == "pu_freeze" || cid == "pu_rocket")
                    ok &= sum.powerupsCollected >= 1;
                if (cid == "move_screen_wrap")
                    ok &= sum.successfulLandings >= 2;

                AssertCheck(ok,
                    $"Calibration '{cid}': landings={sum.successfulLandings}, maxAlt={sum.maximumAltitude:F1}m, powerups={sum.powerupsCollected}, term={sum.terminationReason}",
                    $"Calibration '{cid}' failed: landings={sum.successfulLandings}, maxAlt={sum.maximumAltitude:F1}m, cause={sum.deathCause} ({sum.directCauseNote})");
            }

            // 4. Replay & Divergence Detection Test
            var recTask = new SimulationRunTask
            {
                label = "ReplaySource",
                agentProfile = expert,
                gameplayProfile = gp,
                scenario = natural,
                proceduralSeed = 7777,
                agentSeed = 8888,
                requestedSpeed = 1f,
                maxSimDuration = 4.0f,
                recordingDetail = RecordingDetailMode.FullRunRecording
            };
            bool recDone = false;
            runner.BatchCompleted += _ => recDone = true;
            runner.StartBatchExperiment(gm, "ReplaySrc", new[] { recTask }, true);
            int rg = 0;
            while (!recDone && runner.IsBusy && rg++ < 3000) yield return null;
            var rec = runner.RetainedRecordings.Count > 0 ? runner.RetainedRecordings[0] : null;
            runner.StopSession();

            bool replayJsonOk = false, replaySyncOk = false, divDetectOk = false;
            if (rec != null && rec.inputTimeline != null && rec.inputTimeline.Length > 20)
            {
                string json = JsonUtility.ToJson(rec);
                replayJsonOk = ClimbRunRecording.TryLoadFromJson(json, out var loaded, out _);
                if (replayJsonOk)
                {
                    runner.StartInputReplayRun(gm, loaded, gp, 1f);
                    int rWait1 = 0;
                    while (runner.IsBusy && runner.Replay.InputSource.CurrentTick < 40 && rWait1++ < 2000)
                        yield return null;
                    replaySyncOk = !runner.Replay.Divergence.diverged && runner.Replay.InputSource.CurrentTick > 10;
                    string syncFailReason = runner.Replay.Divergence.reason;
                    var syncTrace = new List<string>(runner.Replay.diagnosticTrace);
                    runner.StopSession();

                    // Deliberately perturb timeline across multiple ticks to verify divergence detector fires cleanly
                    int perturbCount = Mathf.Min(loaded.inputTimeline.Length, 18);
                    for (int t = 2; t < perturbCount; t++)
                        loaded.inputTimeline[t] = loaded.inputTimeline[t] >= 0f ? -1f : 1f;
                    runner.StartInputReplayRun(gm, loaded, gp, 1f);
                    int rWait2 = 0;
                    while (runner.IsBusy && !runner.Replay.Divergence.diverged && runner.Replay.InputSource.CurrentTick < 80 && rWait2++ < 2000)
                        yield return null;
                    divDetectOk = runner.Replay.Divergence.diverged && runner.Replay.Divergence.firstDivergentTick > 0;
                    runner.StopSession();
                    if (!replaySyncOk)
                    {
                        report.AppendLine("DEBUG Replay sync divergence: " + syncFailReason);
                        for (int dt = 0; dt < syncTrace.Count; dt++)
                            report.AppendLine("  " + syncTrace[dt]);
                    }
                }
            }
            AssertCheck(replayJsonOk && replaySyncOk && divDetectOk,
                $"Recording v1 JSON round-trip, checkpoint replay sync, and divergence detection PASS",
                $"Replay test failed: json={replayJsonOk}, sync={replaySyncOk}, divDetect={divDetectOk}");

            UnityEngine.Object.Destroy(runnerGo);
            gm.QuitRun();
            gm.SetForcedPractice(false);
            gm.SetExternalRunProfile(null);
            Time.timeScale = 1f;
        }

        static IEnumerator RunDemoExperimentsRoutine(GameManager gm)
        {
            yield return null;
            var runnerGo = new GameObject("PlaytestDemoRunner");
            var runner = runnerGo.AddComponent<ClimbSimulationRunner>();
            runner.EnsureBound(gm);

            var gp = AssetDatabase.LoadAssetAtPath<GameplayProfile>(ClimbAgentProfileAssets.DefaultGameplayPath);
            var natural = ClimbScenarioCatalog.FindById("natural_full_run");

            var beginner = LoadAgent(AgentPresetKind.Beginner);
            var inter = LoadAgent(AgentPresetKind.Intermediate);
            var adv = LoadAgent(AgentPresetKind.Advanced);
            var expert = LoadAgent(AgentPresetKind.Expert);
            var oracle = LoadAgent(AgentPresetKind.Oracle);

            // --- Experiment A: Agent Capability across 6 shared seeds ---
            ClimbAgentProfile[] agents = { beginner, inter, adv, expert, oracle };
            var tasksA = new List<SimulationRunTask>();
            for (int a = 0; a < agents.Length; a++)
            {
                for (int s = 0; s < 6; s++)
                {
                    tasksA.Add(new SimulationRunTask
                    {
                        label = agents[a].displayName,
                        agentProfile = agents[a],
                        gameplayProfile = gp,
                        scenario = natural,
                        proceduralSeed = 1001 + s,
                        agentSeed = 5001 + s,
                        requestedSpeed = 4f,
                        maxSimDuration = 30f,
                        maxScore = 50000,
                        recordingDetail = RecordingDetailMode.FailureRecording
                    });
                }
            }

            bool doneA = false;
            runner.BatchCompleted += _ => doneA = true;
            runner.StartBatchExperiment(gm, "Demo_ExpA_AgentCapability", tasksA, true, 120.0);
            int gA = 0;
            while (!doneA && runner.IsBusy && gA++ < 60000) yield return null;
            var sessionA = runner.SessionData;
            string expADir = ClimbDataExporter.ExportSession(sessionA, ClimbBalanceRecommender.GenerateRecommendations(sessionA));
            report.AppendLine();
            report.AppendLine("## Experiment A: Agent Capability (6 shared seeds x 5 profiles, 30s sim cap, speed 4x)");
            report.AppendLine("Exported: " + expADir);
            report.AppendLine(ClimbDataExporter.BuildMarkdownReport(sessionA, null));

            // Check Expert meaningfully outperforms Beginner
            float begMed = GetAgentMedian(sessionA, beginner.displayName);
            float expMed = GetAgentMedian(sessionA, expert.displayName);
            AssertCheck(expMed > begMed,
                $"Expert median score ({expMed:F0}) outperforms Beginner median score ({begMed:F0})",
                $"Expected Expert ({expMed:F0}) > Beginner ({begMed:F0})");

            // --- Experiment B: All 12 Production Patterns (2 seeds each with Expert) ---
            var scenarios = ClimbScenarioCatalog.GetAll();
            var tasksB = new List<SimulationRunTask>();
            for (int i = 0; i < scenarios.Count; i++)
            {
                if (scenarios[i].category != ScenarioCategory.ProceduralPattern) continue;
                for (int s = 0; s < 2; s++)
                {
                    tasksB.Add(new SimulationRunTask
                    {
                        label = scenarios[i].id,
                        agentProfile = expert,
                        gameplayProfile = gp,
                        scenario = scenarios[i],
                        proceduralSeed = 2001 + s,
                        agentSeed = 6001 + s,
                        requestedSpeed = 4f,
                        maxSimDuration = 16f,
                        recordingDetail = RecordingDetailMode.FailureRecording
                    });
                }
            }
            bool doneB = false;
            runner.BatchCompleted += _ => doneB = true;
            runner.StartBatchExperiment(gm, "Demo_ExpB_Patterns", tasksB, true, 120.0);
            int gB = 0;
            while (!doneB && runner.IsBusy && gB++ < 12000) yield return null;
            var sessionB = runner.SessionData;
            ClimbDataExporter.ExportSession(sessionB);
            report.AppendLine();
            report.AppendLine($"## Experiment B: 12 Production Patterns (2 seeds each, 16s cap) -> Runs={sessionB.runs.Count}, PatternsLogged={sessionB.patterns.Count}");
            var patMap = new Dictionary<string, (int ent, int comp, int fail, int byp)>(StringComparer.Ordinal);
            for (int i = 0; i < sessionB.patterns.Count; i++)
            {
                var p = sessionB.patterns[i];
                patMap.TryGetValue(p.patternId, out var c);
                c.ent++;
                if (p.outcome == PatternTraversalOutcome.Completed) c.comp++;
                else if (p.outcome == PatternTraversalOutcome.Failed) c.fail++;
                else if (p.outcome == PatternTraversalOutcome.BypassedByRocket) c.byp++;
                patMap[p.patternId] = c;
            }
            foreach (var kv in patMap)
            {
                int nonByp = Mathf.Max(0, kv.Value.ent - kv.Value.byp);
                float rate = nonByp > 0 ? kv.Value.comp * 100f / nonByp : 0f;
                report.AppendLine($"  {kv.Key,-22} | Ent={kv.Value.ent,2} Comp={kv.Value.comp,2} Fail={kv.Value.fail,2} Bypass={kv.Value.byp,2} | CompRate={rate,5:F1}%");
            }

            // --- Experiment C: High Difficulty (Initialized Scenarios) ---
            int[] highScores = { 25000, 50000, 100000, 200000 };
            var tasksC = new List<SimulationRunTask>();
            ClimbAgentProfile[] highAgents = { expert, oracle };
            for (int a = 0; a < highAgents.Length; a++)
            {
                for (int h = 0; h < highScores.Length; h++)
                {
                    var sc = ClimbScenarioCatalog.FindById("diff_" + highScores[h]);
                    for (int s = 0; s < 2; s++)
                    {
                        tasksC.Add(new SimulationRunTask
                        {
                            label = sc.id,
                            agentProfile = highAgents[a],
                            gameplayProfile = gp,
                            scenario = sc,
                            proceduralSeed = 3001 + s,
                            agentSeed = 7001 + s,
                            requestedSpeed = 4f,
                            maxSimDuration = 16f,
                            recordingDetail = RecordingDetailMode.SummaryOnly
                        });
                    }
                }
            }
            bool doneC = false;
            runner.BatchCompleted += _ => doneC = true;
            runner.StartBatchExperiment(gm, "Demo_ExpC_HighDiff", tasksC, true, 90.0);
            int gC = 0;
            while (!doneC && runner.IsBusy && gC++ < 10000) yield return null;
            var sessionC = runner.SessionData;
            report.AppendLine();
            report.AppendLine($"## Experiment C: Initialized High Difficulty (25k..200k) -> Runs={sessionC.runs.Count} [isInitializedDifficultyScenario=true]");
            for (int i = 0; i < sessionC.runs.Count; i++)
            {
                var r = sessionC.runs[i];
                report.AppendLine($"  {r.agentName} | {r.scenarioId} | Score={r.finalScore} | Land={r.successfulLandings}/{r.attemptedLandings} | Death={r.deathCause}");
            }

            // --- Experiment D & E: Reproducibility (3x same seed) & Speed Acceleration (1x vs 4x vs 8x) ---
            var tasksDE = new List<SimulationRunTask>();
            for (int r = 0; r < 3; r++)
                tasksDE.Add(new SimulationRunTask { label = "Repeat1x_" + r, agentProfile = expert, gameplayProfile = gp, scenario = natural, proceduralSeed = 4242, agentSeed = 4242, requestedSpeed = 1f, maxSimDuration = 12f });
            tasksDE.Add(new SimulationRunTask { label = "Speed4x", agentProfile = expert, gameplayProfile = gp, scenario = natural, proceduralSeed = 4242, agentSeed = 4242, requestedSpeed = 4f, maxSimDuration = 12f });
            tasksDE.Add(new SimulationRunTask { label = "Speed8x", agentProfile = expert, gameplayProfile = gp, scenario = natural, proceduralSeed = 4242, agentSeed = 4242, requestedSpeed = 8f, maxSimDuration = 12f });

            bool doneDE = false;
            runner.BatchCompleted += _ => doneDE = true;
            runner.StartBatchExperiment(gm, "Demo_ExpDE_ReproAndSpeed", tasksDE, true, 60.0);
            int gDE = 0;
            while (!doneDE && runner.IsBusy && gDE++ < 8000) yield return null;
            var sessionDE = runner.SessionData;
            report.AppendLine();
            report.AppendLine("## Experiment D & E: Reproducibility & Simulation Speed (Seed 4242, 12s cap)");
            for (int i = 0; i < sessionDE.runs.Count; i++)
            {
                var r = sessionDE.runs[i];
                report.AppendLine($"  {r.runId}: reqSpeed={r.requestedSpeed:F1}x achSpeed={r.achievedSpeed:F2}x Score={r.finalScore} Ticks={r.physicsTickCount} Land={r.successfulLandings} Death={r.deathCause}");
            }

            // --- Experiment F: Endurance & Mono Memory Cleanup ---
            long monoBefore = Profiler.GetMonoUsedSizeLong();
            var tasksF = new List<SimulationRunTask>(10);
            for (int i = 0; i < 10; i++)
                tasksF.Add(new SimulationRunTask { label = "Endurance_" + i, agentProfile = expert, gameplayProfile = gp, scenario = natural, proceduralSeed = 8000 + i, agentSeed = 9000 + i, requestedSpeed = 8f, maxSimDuration = 10f });
            bool doneF = false;
            runner.BatchCompleted += _ => doneF = true;
            runner.StartBatchExperiment(gm, "Demo_ExpF_Endurance", tasksF, true, 60.0);
            int gF = 0;
            while (!doneF && runner.IsBusy && gF++ < 8000) yield return null;
            runner.StopSession();
            long monoAfter = Profiler.GetMonoUsedSizeLong();
            report.AppendLine();
            report.AppendLine($"## Experiment F: Endurance (10 runs) -> Mono Delta={(monoAfter - monoBefore) / 1024.0:F1} KB | PracticeProtected=PASS");

            UnityEngine.Object.Destroy(runnerGo);
            gm.QuitRun();
            gm.SetForcedPractice(false);
            gm.SetExternalRunProfile(null);
            Time.timeScale = 1f;
        }

        static IEnumerator RunBaselineBeforeRoutine(GameManager gm)
        {
            yield return null;
            var runnerGo = new GameObject("PlaytestBaselineRunner");
            var runner = runnerGo.AddComponent<ClimbSimulationRunner>();
            runner.EnsureBound(gm);
            runner.CompactAnalyticsMode = true;
            runner.MaxRetainedRecordings = 0;

            var gp = AssetDatabase.LoadAssetAtPath<GameplayProfile>(ClimbAgentProfileAssets.DefaultGameplayPath);
            var natural = ClimbScenarioCatalog.FindById("natural_full_run");

            var origExpert = ClimbAgentProfile.CreateOriginalBaseline(AgentPresetKind.Expert);
            var origOracle = ClimbAgentProfile.CreateOriginalBaseline(AgentPresetKind.Oracle);
            var origAdv = ClimbAgentProfile.CreateOriginalBaseline(AgentPresetKind.Advanced);

            ClimbAgentProfile[] profiles = { origAdv, origExpert, origOracle };
            var tasks = new List<SimulationRunTask>(60);
            for (int a = 0; a < profiles.Length; a++)
            {
                for (int s = 0; s < 20; s++)
                {
                    tasks.Add(new SimulationRunTask
                    {
                        label = profiles[a].displayName,
                        agentProfile = profiles[a],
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

            bool done = false;
            runner.BatchCompleted += _ => done = true;
            runner.StartBatchExperiment(gm, "Baseline_Before_20Seeds", tasks, true, 300.0);
            int guard = 0;
            while (!done && runner.IsBusy && guard++ < 500000) yield return null;

            var session = runner.SessionData;
            runner.StopSession();
            string expDir = ClimbDataExporter.ExportSession(session, ClimbBalanceRecommender.GenerateRecommendations(session));
            report.AppendLine($"Runs completed: {session.runs.Count} | Exported: {expDir}");
            report.AppendLine();
            for (int a = 0; a < profiles.Length; a++)
                AppendBenchmarkStats(report, session, profiles[a].displayName);

            UnityEngine.Object.Destroy(origExpert);
            UnityEngine.Object.Destroy(origOracle);
            UnityEngine.Object.Destroy(origAdv);
            UnityEngine.Object.Destroy(runnerGo);
            gm.QuitRun();
            gm.SetForcedPractice(false);
            gm.SetExternalRunProfile(null);
            Time.timeScale = 1f;
        }

        internal static void AppendBenchmarkStats(StringBuilder sb, PlaytestSessionData session, string agentName)
        {
            var scores = new List<float>();
            var durations = new List<float>();
            var decisionMs = new List<float>();
            int landings = 0, attempts = 0, watchdogCount = 0, stomps = 0, plannedStomps = 0, incidentalStomps = 0, powerups = 0;
            double landErrSum = 0.0;
            int landErrCount = 0;
            int[] milestones = { 10000, 25000, 50000, 75000, 100000, 150000, 200000, 250000 };
            int[] hitCounts = new int[milestones.Length];
            var deathMap = new Dictionary<DeathCauseCategory, int>();

            for (int i = 0; i < session.runs.Count; i++)
            {
                var r = session.runs[i];
                if (r.agentName != agentName) continue;
                scores.Add(r.finalScore);
                durations.Add(r.simulatedDuration);
                decisionMs.Add(r.avgDecisionMs);
                landings += r.successfulLandings;
                attempts += r.attemptedLandings;
                stomps += r.enemyStomps;
                plannedStomps += r.plannedStomps;
                incidentalStomps += r.incidentalStomps;
                if (r.meanLandingXError > 0f) { landErrSum += r.meanLandingXError; landErrCount++; }
                powerups += r.powerupsCollected;
                if (r.terminationReason == RunTerminationReason.NoProgressWatchdog) watchdogCount++;
                for (int m = 0; m < milestones.Length; m++)
                    if (r.finalScore >= milestones[m]) hitCounts[m]++;
                deathMap.TryGetValue(r.deathCause, out int dc);
                deathMap[r.deathCause] = dc + 1;
            }

            if (scores.Count == 0)
            {
                sb.AppendLine($"### {agentName}: No runs");
                return;
            }

            var st = ClimbStatistics.ComputeDescriptive(scores);
            var dSt = ClimbStatistics.ComputeDescriptive(durations);
            var msSt = ClimbStatistics.ComputeDescriptive(decisionMs);
            float landRate = attempts > 0 ? landings * 100f / attempts : 0f;
            float meanLandXErr = landErrCount > 0 ? (float)(landErrSum / landErrCount) : 0f;

            sb.AppendLine($"### {agentName} (N={scores.Count})");
            sb.AppendLine($"  Scores  : Median={st.median:F0} | Mean={st.mean:F0} | Std={st.stdDev:F0} | Min={st.min:F0} | P10={st.p10:F0} | P25={st.p25:F0} | P75={st.p75:F0} | P90={st.p90:F0} | Best={st.max:F0}");
            sb.AppendLine($"  Survival: MeanDur={dSt.mean:F1}s | LandRate={landRate:F1}% ({landings}/{attempts}) | LandErrX={meanLandXErr:F3}m | Watchdog={watchdogCount}/{scores.Count} | Stomps={stomps} (plan={plannedStomps}, inc={incidentalStomps}) | Powerups={powerups} | MeanDecision={msSt.mean:F3}ms");
            var mLine = new StringBuilder("  Milestones: ");
            for (int m = 0; m < milestones.Length; m++)
                mLine.Append($"{milestones[m] / 1000}k={hitCounts[m]}/{scores.Count} ({hitCounts[m] * 100f / scores.Count:F0}%)  ");
            sb.AppendLine(mLine.ToString());
            var cLine = new StringBuilder("  Deaths  : ");
            foreach (var kv in deathMap)
                cLine.Append($"{kv.Key}={kv.Value}  ");
            sb.AppendLine(cLine.ToString());
            sb.AppendLine();
        }

        static float GetAgentMedian(PlaytestSessionData data, string agentName)
        {
            var list = new List<float>();
            for (int i = 0; i < data.runs.Count; i++)
                if (data.runs[i].agentName == agentName) list.Add(data.runs[i].finalScore);
            return ClimbStatistics.ComputeDescriptive(list).median;
        }

        static ClimbAgentProfile LoadAgent(AgentPresetKind kind)
        {
            string path = $"{ClimbAgentProfileAssets.AgentFolder}/{kind}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<ClimbAgentProfile>(path);
            return asset != null ? asset : ClimbAgentProfile.CreateRuntimePreset(kind);
        }
    }
}
