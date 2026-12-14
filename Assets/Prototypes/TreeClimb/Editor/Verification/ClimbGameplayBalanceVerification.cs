using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TreeClimb.Editor
{
    [InitializeOnLoad]
    public static class ClimbGameplayBalanceVerification
    {
        const string ModeKey = "TreeClimb.BalanceVerifyMode";
        const string BaselineOutDir = "PlaytestResults/BalancePass/Baseline";
        const string CandidatesOutDir = "PlaytestResults/BalancePass/Candidates";
        const string ValidationOutDir = "PlaytestResults/BalancePass/FinalValidation";
        const string BaselineReportPath = "Logs/GameplayBalance_Baseline.txt";
        const string CandidatesReportPath = "Logs/GameplayBalance_Candidates.txt";
        const string ValidationReportPath = "Logs/GameplayBalanceBeforeAfter.txt";
        const string VerifySummaryPath = "Logs/GameplayBalanceVerificationSummary.txt";

        static IEnumerator activeRoutine;
        static readonly StringBuilder report = new StringBuilder(16384);
        static readonly List<string> consoleErrors = new List<string>();
        static bool allPassed = true;
        static string currentMode = string.Empty;
        static bool prevRunInBackground;

        static readonly int[] SharedSeeds20 =
        {
            1001, 1002, 1003, 1004, 1005, 1006, 1007, 1008, 1009, 1010,
            1011, 1012, 1013, 1014, 1015, 1016, 1017, 1018, 1019, 1020
        };

        static readonly int[] SharedSeeds10 =
        {
            1001, 1002, 1003, 1004, 1005, 1006, 1007, 1008, 1009, 1010
        };

        static readonly int[] UnseenSeeds30 =
        {
            2001, 2002, 2003, 2004, 2005, 2006, 2007, 2008, 2009, 2010,
            2011, 2012, 2013, 2014, 2015, 2016, 2017, 2018, 2019, 2020,
            2021, 2022, 2023, 2024, 2025, 2026, 2027, 2028, 2029, 2030
        };

        static readonly int[] UnseenSeeds10 =
        {
            2001, 2002, 2003, 2004, 2005, 2006, 2007, 2008, 2009, 2010
        };

        static ClimbGameplayBalanceVerification()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("Tree Climb/Playtesting/Run Balance & Presentation Verification (Fast)", false, 120)]
        public static void RunBalanceVerification() => StartMode("Verify");

        [MenuItem("Tree Climb/Playtesting/Benchmarks/Run True Original Baseline (20 Seeds)", false, 160)]
        public static void RunBaselineExperiment() => StartMode("Baseline");

        [MenuItem("Tree Climb/Playtesting/Benchmarks/Run Candidate Balance Comparison", false, 170)]
        public static void RunCandidateExperiments() => StartMode("Candidates");

        [MenuItem("Tree Climb/Playtesting/Benchmarks/Run Final Unseen-Seed Validation (30 Seeds)", false, 180)]
        public static void RunFinalValidation() => StartMode("FinalValidation");

        static void StartMode(string mode)
        {
            if (EditorApplication.isPlaying) return;
            Directory.CreateDirectory("Logs");
            report.Clear();
            consoleErrors.Clear();
            allPassed = true;
            ClimbAgentProfileAssets.EnsureDefaultAssets(false);
            EditorSceneManager.OpenScene(PrototypeSetup.ScenePath);
            SessionState.SetString(ModeKey, mode);
            EditorApplication.isPlaying = true;
        }

        static void AssertCheck(bool condition, string msg)
        {
            if (condition) report.AppendLine("PASS: " + msg);
            else
            {
                allPassed = false;
                report.AppendLine("FAIL: " + msg);
            }
        }

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                string mode = SessionState.GetString(ModeKey, string.Empty);
                if (string.IsNullOrEmpty(mode)) return;
                SessionState.SetString(ModeKey, string.Empty);
                currentMode = mode;

                prevRunInBackground = Application.runInBackground;
                Application.runInBackground = true;
                Application.logMessageReceived += OnConsoleMessage;
                if (Application.isBatchMode) EditorApplication.isPaused = true;

                var gm = UnityEngine.Object.FindFirstObjectByType<GameManager>();
                if (gm != null && gm.deathCinematic != null)
                    gm.deathCinematic.enabled = false;

                if (mode == "Baseline") activeRoutine = RunBaselineRoutine(gm);
                else if (mode == "Verify") activeRoutine = RunFastVerifyRoutine(gm);
                else if (mode == "Candidates") activeRoutine = RunCandidatesRoutine(gm);
                else if (mode == "FinalValidation") activeRoutine = RunFinalValidationRoutine(gm);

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
            if (Application.isBatchMode && EditorApplication.isPaused) EditorApplication.Step();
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
            string path = currentMode == "Baseline" ? BaselineReportPath
                : currentMode == "Candidates" ? CandidatesReportPath
                : currentMode == "FinalValidation" ? ValidationReportPath
                : VerifySummaryPath;
            File.WriteAllText(path, report.ToString());
            Debug.Log("Wrote " + path + " | AllPassed=" + allPassed);

            Application.runInBackground = prevRunInBackground;
            Time.timeScale = 1f;
            if (Application.isBatchMode) EditorApplication.Exit(allPassed ? 0 : 1);
            else EditorApplication.isPlaying = false;
        }

        static void Cleanup()
        {
            EditorApplication.update -= TickRoutine;
            Application.logMessageReceived -= OnConsoleMessage;
            activeRoutine = null;
            Time.timeScale = 1f;
        }

        // =====================================================================
        // FAST VERIFICATION SUITE (28 Death + 12 Shooter + 20 Brk + 25k Stress + Speed + Perf)
        // =====================================================================
        static IEnumerator RunFastVerifyRoutine(GameManager gm)
        {
            yield return null;
            var gp = AssetDatabase.LoadAssetAtPath<GameplayProfile>(ClimbAgentProfileAssets.DefaultGameplayPath);
            report.AppendLine("=== TreeClimb Fast Balance, Presentation, Biome & Fairness Verification ===");
            report.AppendLine($"TimestampUTC: {DateTime.UtcNow:O} | Unity: {Application.unityVersion}");

            var d = ClimbBalanceScenariosVerification.RunDeathPresentationSuite(gm, AssertCheck);
            while (d.MoveNext()) yield return d.Current;

            var sh = ClimbBalanceScenariosVerification.RunShooterBiomeSuite(gm, gp, AssertCheck);
            while (sh.MoveNext()) yield return sh.Current;

            var brk = ClimbBalanceScenariosVerification.RunBreakableFairnessSuite(gm, gp, AssertCheck);
            while (brk.MoveNext()) yield return brk.Current;

            ClimbBalanceScenariosVerification.RunProceduralStressSuite(gm, gp, AssertCheck);

            var xs = ClimbBalanceScenariosVerification.RunCrossSpeedAndPerformanceSuite(gm, gp, AssertCheck);
            while (xs.MoveNext()) yield return xs.Current;
        }

        // =====================================================================
        // STAGED CANDIDATE COMPARISON (SCREENING + DETAILED COMPARISON)
        // =====================================================================
        static IEnumerator RunCandidatesRoutine(GameManager gm)
        {
            yield return null;
            var runnerGo = new GameObject("CandidatesRunner");
            var runner = runnerGo.AddComponent<ClimbSimulationRunner>();
            runner.EnsureBound(gm);
            runner.CompactAnalyticsMode = true;
            runner.MaxRetainedRecordings = 0;

            var baseGp = AssetDatabase.LoadAssetAtPath<GameplayProfile>("Assets/Prototypes/TreeClimb/Configuration/Gameplay/BaselineOriginalGameplay.asset");
            var candB = AssetDatabase.LoadAssetAtPath<GameplayProfile>("Assets/Prototypes/TreeClimb/Configuration/Gameplay/Candidates/CandidateB_StrictEarlyFairness.asset");
            var candC = AssetDatabase.LoadAssetAtPath<GameplayProfile>("Assets/Prototypes/TreeClimb/Configuration/Gameplay/Candidates/CandidateC_GradualFairness.asset");
            var candD = AssetDatabase.LoadAssetAtPath<GameplayProfile>("Assets/Prototypes/TreeClimb/Configuration/Gameplay/Candidates/CandidateD_ConservativeBreakables.asset");
            var profiles = new[] { candB, candC, candD };

            var natScenario = ClimbScenarioCatalog.FindById("natural_full_run");
            var agentKinds = new[]
            {
                AgentPresetKind.Beginner,
                AgentPresetKind.Intermediate,
                AgentPresetKind.Advanced,
                AgentPresetKind.Expert,
                AgentPresetKind.EliteHumanLike
            };

            // Stage 1: Screening (10 shared seeds x 5 natural agents x 3 candidates = 150 runs at 8x)
            var screenTasks = new List<SimulationRunTask>(160);
            for (int p = 0; p < profiles.Length; p++)
            {
                if (profiles[p] == null) continue;
                for (int a = 0; a < agentKinds.Length; a++)
                {
                    var ap = LoadAgent(agentKinds[a]);
                    for (int s = 0; s < SharedSeeds10.Length; s++)
                    {
                        int seed = SharedSeeds10[s];
                        screenTasks.Add(new SimulationRunTask
                        {
                            label = $"{profiles[p].name}|{agentKinds[a]}|{seed}",
                            agentProfile = ap,
                            gameplayProfile = profiles[p],
                            scenario = natScenario,
                            proceduralSeed = seed,
                            agentSeed = seed,
                            requestedSpeed = 8f,
                            maxSimDuration = 360f,
                            maxScore = 300000,
                            recordingDetail = RecordingDetailMode.SummaryOnly
                        });
                    }
                }
            }

            runner.StartBatchExperiment(gm, "Candidates_Screening_10Seeds", screenTasks, true, 1200.0);
            while (runner.IsBusy) yield return null;

            var screenRuns = new List<ClimbRunSummary>(runner.SessionData.runs);

            // Stage 2: Detailed 20-seed comparison for Candidate B and Candidate C (our top structural variants)
            var detailProfiles = new[] { candB, candC };
            var detailTasks = new List<SimulationRunTask>(210);
            for (int p = 0; p < detailProfiles.Length; p++)
            {
                if (detailProfiles[p] == null) continue;
                for (int a = 0; a < agentKinds.Length; a++)
                {
                    var ap = LoadAgent(agentKinds[a]);
                    for (int s = 0; s < SharedSeeds20.Length; s++)
                    {
                        int seed = SharedSeeds20[s];
                        detailTasks.Add(new SimulationRunTask
                        {
                            label = $"{detailProfiles[p].name}|{agentKinds[a]}|{seed}",
                            agentProfile = ap,
                            gameplayProfile = detailProfiles[p],
                            scenario = natScenario,
                            proceduralSeed = seed,
                            agentSeed = seed,
                            requestedSpeed = 8f,
                            maxSimDuration = 360f,
                            maxScore = 300000,
                            recordingDetail = RecordingDetailMode.SummaryOnly
                        });
                    }
                }
            }

            runner.StartBatchExperiment(gm, "Candidates_Detailed_20Seeds", detailTasks, true, 1400.0);
            while (runner.IsBusy) yield return null;
            var detailRuns = new List<ClimbRunSummary>(runner.SessionData.runs);

            Directory.CreateDirectory(CandidatesOutDir);
            var csv = new StringBuilder(16384);
            csv.AppendLine("phase,profile,agent,seed,termination,score,max_alt,sim_s,landings,death_origin,death_cause,brk_gen,brk_land,post_brk_ok,post_brk_fail,brk_deaths,brk_corr,early_shooter_viol,first_sh_score,first_sh_alt");
            AppendRunCsv(csv, "screen10", screenRuns);
            AppendRunCsv(csv, "detail20", detailRuns);
            File.WriteAllText(Path.Combine(CandidatesOutDir, "candidate_comparison.csv"), csv.ToString());

            report.AppendLine("=== TreeClimb Staged Candidate Gameplay Balancing Report ===");
            report.AppendLine($"TimestampUTC: {DateTime.UtcNow:O} | Speed=8x | Cap=360s / 300,000");
            report.AppendLine("\n--- STAGE 1: SCREENING (10 Shared Seeds 1001..1010) ---");
            SummarizeByProfile(report, screenRuns);
            report.AppendLine("\n--- STAGE 2: DETAILED COMPARISON (20 Shared Seeds 1001..1020) ---");
            SummarizeByProfile(report, detailRuns);

            int earlyViolTotal = 0;
            foreach (var r in detailRuns) earlyViolTotal += r.earlyShooterViolations;
            AssertCheck(earlyViolTotal == 0, $"Zero early shooter violations across all detailed candidate runs (viol={earlyViolTotal})");

            runner.StopSession();
            UnityEngine.Object.Destroy(runnerGo);
        }

        // =====================================================================
        // FINAL UNSEEN-SEED VALIDATION (30 UNSEEN SEEDS 2001..2030)
        // =====================================================================
        static IEnumerator RunFinalValidationRoutine(GameManager gm)
        {
            yield return null;
            var runnerGo = new GameObject("FinalValidationRunner");
            var runner = runnerGo.AddComponent<ClimbSimulationRunner>();
            runner.EnsureBound(gm);
            runner.CompactAnalyticsMode = true;
            runner.MaxRetainedRecordings = 12;

            var chosenGp = AssetDatabase.LoadAssetAtPath<GameplayProfile>(ClimbAgentProfileAssets.DefaultGameplayPath);
            var natScenario = ClimbScenarioCatalog.FindById("natural_full_run");
            var naturalKinds = new[]
            {
                AgentPresetKind.Beginner,
                AgentPresetKind.Intermediate,
                AgentPresetKind.Advanced,
                AgentPresetKind.Expert,
                AgentPresetKind.EliteHumanLike
            };
            var diagKinds = new[] { AgentPresetKind.EliteAnalytical, AgentPresetKind.Oracle };

            var tasks = new List<SimulationRunTask>(180);
            for (int a = 0; a < naturalKinds.Length; a++)
            {
                var ap = LoadAgent(naturalKinds[a]);
                for (int s = 0; s < UnseenSeeds30.Length; s++)
                {
                    int seed = UnseenSeeds30[s];
                    tasks.Add(new SimulationRunTask
                    {
                        label = $"Unseen_{naturalKinds[a]}_{seed}",
                        agentProfile = ap,
                        gameplayProfile = chosenGp,
                        scenario = natScenario,
                        proceduralSeed = seed,
                        agentSeed = seed,
                        requestedSpeed = 8f,
                        maxSimDuration = 360f,
                        maxScore = 300000,
                        recordingDetail = RecordingDetailMode.FailureRecording
                    });
                }
            }
            for (int a = 0; a < diagKinds.Length; a++)
            {
                var ap = LoadAgent(diagKinds[a]);
                for (int s = 0; s < UnseenSeeds10.Length; s++)
                {
                    int seed = UnseenSeeds10[s];
                    tasks.Add(new SimulationRunTask
                    {
                        label = $"UnseenDiag_{diagKinds[a]}_{seed}",
                        agentProfile = ap,
                        gameplayProfile = chosenGp,
                        scenario = natScenario,
                        proceduralSeed = seed,
                        agentSeed = seed,
                        requestedSpeed = 8f,
                        maxSimDuration = 360f,
                        maxScore = 300000,
                        recordingDetail = RecordingDetailMode.SummaryOnly
                    });
                }
            }

            runner.StartBatchExperiment(gm, "FinalValidation_Unseen30", tasks, true, 1600.0);
            while (runner.IsBusy) yield return null;

            var session = runner.SessionData;
            Directory.CreateDirectory(ValidationOutDir);
            var csv = new StringBuilder(16384);
            csv.AppendLine("phase,profile,agent,seed,termination,score,max_alt,sim_s,landings,death_origin,death_cause,brk_gen,brk_land,post_brk_ok,post_brk_fail,brk_deaths,brk_corr,early_shooter_viol,first_sh_score,first_sh_alt");
            AppendRunCsv(csv, "unseen", session.runs);
            File.WriteAllText(Path.Combine(ValidationOutDir, "unseen_validation_runs.csv"), csv.ToString());
            File.WriteAllText(Path.Combine(ValidationOutDir, "unseen_validation_summary.json"), JsonUtility.ToJson(session, true));

            report.AppendLine("=== TreeClimb Final Unseen-Seed Validation & Before/After Summary ===");
            report.AppendLine($"TimestampUTC: {DateTime.UtcNow:O} | ChosenProfile: {chosenGp.name}");
            report.AppendLine($"Natural Unseen Seeds: 30 (2001..2030) | Diagnostic Unseen Seeds: 10 (2001..2010) | Total Runs: {session.runs.Count}");
            SummarizeByProfile(report, session.runs);

            report.AppendLine("\n=== STAGE REACH & CONDITIONAL SURVIVAL (Unseen Validation) ===");
            foreach (var b in session.stageBuckets)
                report.AppendLine($"  Stage {b.stageMinimumScore,6:N0} ({b.stageName}): reached={b.runsReaching}, survived={b.runsSurviving} ({b.ConditionalSurvivalRate * 100f:F1}%), deaths={b.deathsInStage}, brkLand={b.breakableLandings}, brkOk={b.postBreakSuccesses}, brkFail={b.postBreakFailures}, simS={b.totalSimSeconds:F1}s");

            int viol = 0;
            foreach (var r in session.runs) viol += r.earlyShooterViolations;
            AssertCheck(viol == 0, $"Zero early shooter violations across {session.runs.Count} unseen validation runs");

            File.WriteAllText("PlaytestResults/BalancePass/Summary.md", report.ToString());

            runner.StopSession();
            UnityEngine.Object.Destroy(runnerGo);
        }

        static void AppendRunCsv(StringBuilder csv, string phase, List<ClimbRunSummary> runs)
        {
            for (int i = 0; i < runs.Count; i++)
            {
                var r = runs[i];
                csv.AppendLine($"{phase},{r.gameplayProfileName},{r.agentName},{r.proceduralSeed},{r.terminationReason},{r.finalScore},{r.maximumAltitude:F2},{r.simulatedDuration:F2},{r.successfulLandings},{r.deathOrigin},{r.deathCause},{r.breakablesGenerated},{r.breakablesLanded},{r.postBreakContinuationsSucceeded},{r.postBreakContinuationsFailed},{r.breakableAssociatedDeaths},{r.breakableFairnessCorrections},{r.earlyShooterViolations},{r.firstShooterScore},{r.firstShooterAltitude:F2}");
            }
        }

        static void SummarizeByProfile(StringBuilder sb, List<ClimbRunSummary> runs)
        {
            var groups = new Dictionary<string, List<ClimbRunSummary>>(16);
            for (int i = 0; i < runs.Count; i++)
            {
                string key = $"{runs[i].gameplayProfileName} | {runs[i].agentName}";
                if (!groups.TryGetValue(key, out var list))
                {
                    list = new List<ClimbRunSummary>(32);
                    groups[key] = list;
                }
                list.Add(runs[i]);
            }

            foreach (var kv in groups)
            {
                var list = kv.Value;
                var scores = new List<float>(list.Count);
                var simS = new List<float>(list.Count);
                var shAlts = new List<float>(list.Count);
                var shScores = new List<float>(list.Count);
                int brkGen = 0, brkLand = 0, brkOk = 0, brkFail = 0, brkDeaths = 0, brkCorr = 0, earlySh = 0;
                int lf = 0, uf = 0, can = 0, sky = 0, timedOut = 0, capped = 0, deaths = 0;
                foreach (var r in list)
                {
                    scores.Add(r.finalScore);
                    simS.Add(r.simulatedDuration);
                    brkGen += r.breakablesGenerated;
                    brkLand += r.breakablesLanded;
                    brkOk += r.postBreakContinuationsSucceeded;
                    brkFail += r.postBreakContinuationsFailed;
                    brkDeaths += r.breakableAssociatedDeaths;
                    brkCorr += r.breakableFairnessCorrections;
                    earlySh += r.earlyShooterViolations;
                    lf += r.lowerForestEnemies; uf += r.upperForestEnemies; can += r.canopyEnemies; sky += r.skyEnemies;
                    if (r.firstShooterScore >= 0) { shScores.Add(r.firstShooterScore); shAlts.Add(r.firstShooterAltitude); }
                    if (r.terminationReason == RunTerminationReason.MaxScoreReached) capped++;
                    else if (r.terminationReason == RunTerminationReason.Death) deaths++;
                    else timedOut++;
                }
                var ds = ClimbStatistics.ComputeDescriptive(scores, 5);
                var dt = ClimbStatistics.ComputeDescriptive(simS, 5);
                float brkContPct = (brkOk + brkFail) > 0 ? brkOk * 100f / (brkOk + brkFail) : 100f;
                string shLine = shScores.Count > 0
                    ? $"1stShScoreMed={ClimbStatistics.ComputeDescriptive(shScores, 1).median:N0}, 1stShAltMed={ClimbStatistics.ComputeDescriptive(shAlts, 1).median:F1}m, earlyViol={earlySh}"
                    : $"0 shooters, earlyViol={earlySh}";
                sb.AppendLine($"  {kv.Key,-48} | N={list.Count} (d={deaths}/cap={capped}/to={timedOut}) | Med={ds.median,7:N0} Mean={ds.mean,7:N0} P10={ds.p10,6:N0} P90={ds.p90,7:N0} Max={ds.max,7:N0} SimMed={dt.median:F1}s");
                sb.AppendLine($"      Brk: gen={brkGen} land={brkLand} contOk={brkOk} contFail={brkFail} ({brkContPct:F1}%) brkDeaths={brkDeaths} corr={brkCorr} | EnBiome LF/UF/Can/Sky={lf}/{uf}/{can}/{sky} | {shLine}");
            }
        }

        // =====================================================================
        // KEPT INTACT FOR BASELINE REPRODUCIBILITY
        // =====================================================================
        struct RunExtraObs
        {
            public string agentName;
            public int seed;
            public bool isDiagnosticAgent;
            public int breakableLandings;
            public int firstShooterScore;
            public float firstShooterAltitude;
            public int staticSpawned;
            public int movingSpawned;
            public int shootingSpawned;
            public int breakablesAfterLastBounceDeaths;
            public int lastBounceWasBreakableDeaths;
        }

        static IEnumerator RunBaselineRoutine(GameManager gm)
        {
            yield return null;
            var runnerGo = new GameObject("BaselineExperimentRunner");
            var runner = runnerGo.AddComponent<ClimbSimulationRunner>();
            runner.EnsureBound(gm);
            runner.CompactAnalyticsMode = true;
            runner.MaxRetainedRecordings = 16;

            var baselineGp = AssetDatabase.LoadAssetAtPath<GameplayProfile>("Assets/Prototypes/TreeClimb/Configuration/Gameplay/BaselineOriginalGameplay.asset");
            if (baselineGp == null)
                baselineGp = AssetDatabase.LoadAssetAtPath<GameplayProfile>(ClimbAgentProfileAssets.DefaultGameplayPath);
            var naturalScenario = ClimbScenarioCatalog.FindById("natural_full_run");

            var naturalKinds = new[]
            {
                AgentPresetKind.Beginner,
                AgentPresetKind.Intermediate,
                AgentPresetKind.Advanced,
                AgentPresetKind.Expert,
                AgentPresetKind.EliteHumanLike
            };
            var diagnosticKinds = new[]
            {
                AgentPresetKind.EliteAnalytical,
                AgentPresetKind.Oracle
            };

            var tasks = new List<SimulationRunTask>(128);
            for (int a = 0; a < naturalKinds.Length; a++)
            {
                var prof = LoadAgent(naturalKinds[a]);
                for (int s = 0; s < SharedSeeds20.Length; s++)
                {
                    int seed = SharedSeeds20[s];
                    tasks.Add(new SimulationRunTask
                    {
                        label = $"Base_{naturalKinds[a]}_{seed}",
                        agentProfile = prof,
                        gameplayProfile = baselineGp,
                        scenario = naturalScenario,
                        proceduralSeed = seed,
                        agentSeed = seed,
                        requestedSpeed = 8f,
                        maxSimDuration = 360f,
                        maxScore = 300000,
                        recordingDetail = RecordingDetailMode.FailureRecording
                    });
                }
            }
            for (int a = 0; a < diagnosticKinds.Length; a++)
            {
                var prof = LoadAgent(diagnosticKinds[a]);
                for (int s = 0; s < SharedSeeds10.Length; s++)
                {
                    int seed = SharedSeeds10[s];
                    tasks.Add(new SimulationRunTask
                    {
                        label = $"Diag_{diagnosticKinds[a]}_{seed}",
                        agentProfile = prof,
                        gameplayProfile = baselineGp,
                        scenario = naturalScenario,
                        proceduralSeed = seed,
                        agentSeed = seed,
                        requestedSpeed = 8f,
                        maxSimDuration = 360f,
                        maxScore = 300000,
                        recordingDetail = RecordingDetailMode.SummaryOnly
                    });
                }
            }

            var extraList = new List<RunExtraObs>(tasks.Count);
            int curBreakables = 0;
            bool lastLandWasBreakable = false;
            int curFirstShooterScore = -1;
            float curFirstShooterAlt = -1f;
            int curStatic = 0, curMoving = 0, curShooting = 0;

            void OnEnemySpawned(PlatformEnemy e)
            {
                if (e == null) return;
                if (e.Type == PlatformEnemyType.Static) curStatic++;
                else if (e.Type == PlatformEnemyType.Moving) curMoving++;
                else if (e.Type == PlatformEnemyType.Shooting)
                {
                    curShooting++;
                    if (curFirstShooterScore < 0)
                    {
                        curFirstShooterScore = gm.Score;
                        curFirstShooterAlt = e.transform.position.y - gm.StartingPosition.y;
                    }
                }
            }

            void OnBounced(Collider2D col, Vector2 pt, float impact, bool spring)
            {
                bool brk = col != null && col.GetComponent<PlatformerBreakablePlatform>() != null;
                if (brk) curBreakables++;
                lastLandWasBreakable = brk;
            }

            void OnRunStarted()
            {
                curBreakables = 0;
                lastLandWasBreakable = false;
                curFirstShooterScore = -1;
                curFirstShooterAlt = -1f;
                curStatic = curMoving = curShooting = 0;
            }

            void OnRunDone(ClimbRunSummary sum)
            {
                bool diag = sum.agentPreset == AgentPresetKind.EliteAnalytical || sum.agentPreset == AgentPresetKind.Oracle;
                bool brkFall = sum.terminationReason == RunTerminationReason.Death &&
                               sum.deathOrigin == ClimbDeathOrigin.Fall &&
                               lastLandWasBreakable;
                extraList.Add(new RunExtraObs
                {
                    agentName = sum.agentName,
                    seed = sum.proceduralSeed,
                    isDiagnosticAgent = diag,
                    breakableLandings = curBreakables,
                    firstShooterScore = curFirstShooterScore,
                    firstShooterAltitude = curFirstShooterAlt,
                    staticSpawned = curStatic,
                    movingSpawned = curMoving,
                    shootingSpawned = curShooting,
                    lastBounceWasBreakableDeaths = brkFall ? 1 : 0,
                    breakablesAfterLastBounceDeaths = sum.deathCause == DeathCauseCategory.PlatformBrokeBeforeSafeTraversal ? 1 : 0
                });
            }

            gm.RunStarted += OnRunStarted;
            gm.platformGenerator.EnemySpawned += OnEnemySpawned;
            gm.player.PlatformBounced += OnBounced;
            runner.RunCompleted += OnRunDone;

            runner.StartBatchExperiment(gm, "TrueOriginalBaseline_PreChange", tasks, true, 1200.0);
            while (runner.IsBusy) yield return null;

            gm.RunStarted -= OnRunStarted;
            gm.platformGenerator.EnemySpawned -= OnEnemySpawned;
            gm.player.PlatformBounced -= OnBounced;
            runner.RunCompleted -= OnRunDone;

            var session = runner.SessionData;
            Directory.CreateDirectory(BaselineOutDir);

            var csv = new StringBuilder(16384);
            csv.AppendLine("agent,is_diagnostic,seed,termination,score,max_alt,sim_s,landings,patterns_ok,death_origin,death_cause,breakable_landings,last_bounce_brk_death,first_shooter_score,first_shooter_alt,static_spawned,moving_spawned,shooting_spawned");
            for (int i = 0; i < session.runs.Count && i < extraList.Count; i++)
            {
                var r = session.runs[i];
                var x = extraList[i];
                csv.AppendLine($"{r.agentName},{(x.isDiagnosticAgent ? 1 : 0)},{r.proceduralSeed},{r.terminationReason},{r.finalScore},{r.maximumAltitude:F2},{r.simulatedDuration:F2},{r.successfulLandings},{r.patternsCompleted},{r.deathOrigin},{r.deathCause},{x.breakableLandings},{x.lastBounceWasBreakableDeaths},{x.firstShooterScore},{x.firstShooterAltitude:F2},{x.staticSpawned},{x.movingSpawned},{x.shootingSpawned}");
            }
            File.WriteAllText(Path.Combine(BaselineOutDir, "baseline_runs.csv"), csv.ToString());
            File.WriteAllText(Path.Combine(BaselineOutDir, "baseline_summary.json"), JsonUtility.ToJson(session, true));

            report.AppendLine("=== TreeClimb True Pre-Change Baseline Report ===");
            SummarizeByProfile(report, session.runs);

            runner.StopSession();
            UnityEngine.Object.Destroy(runnerGo);
        }

        static ClimbAgentProfile LoadAgent(AgentPresetKind kind)
        {
            return AssetDatabase.LoadAssetAtPath<ClimbAgentProfile>($"{ClimbAgentProfileAssets.AgentFolder}/{kind}.asset");
        }
    }
}
