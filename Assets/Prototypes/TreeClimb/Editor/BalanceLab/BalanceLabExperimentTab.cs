using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TreeClimb.Editor
{
    public sealed class BalanceLabExperimentTab
    {
        public enum ExperimentMode
        {
            MultiSeedAgents = 0,
            ProfileComparison = 1,
            PatternCoverage = 2,
            ScenarioSuite = 3,
            ParameterSweep = 4,
            AgentCalibration = 5
        }

        ExperimentMode expMode = ExperimentMode.MultiSeedAgents;
        int startSeed = 1000;
        int seedCount = 10;
        float speed = 4f;
        float maxDuration = 45f;
        int maxScore = 50000;
        bool suppressVisuals = true;
        RecordingDetailMode recordingDetail = RecordingDetailMode.FailureRecording;

        readonly HashSet<int> selectedAgentIndices = new HashSet<int> { 0, 3 };
        int gpAIndex;
        int gpBIndex = 1;
        int sweepParamIndex;
        float sweepMin = 0.2f;
        float sweepMax = 2.0f;
        int sweepSteps = 4;
        int scenarioIndex;
        CalibrationParameterSet lastCalibBestParams;
        ClimbAgentProfile lastCalibBaseProfile;
        bool hasCalibResult;
        string lastCalibSummaryText = string.Empty;

        static readonly string[] SweepParams =
        {
            "Pattern Frequency Multiplier",
            "Platform Spacing Min",
            "Moving Platform Speed",
            "Enemy Chance Multiplier",
            "Powerup Chance Multiplier"
        };

        double runStartReal;

        public void Draw(ClimbBalanceLabWindow window)
        {
            EditorGUILayout.LabelField("Experiment Runner & Scenarios", EditorStyles.boldLabel);

            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("Enter Play Mode to run real physics experiments across seeds, agents, profiles, and parameter sweeps.", MessageType.Info);
                if (GUILayout.Button("Enter Play Mode")) EditorApplication.isPlaying = true;
                return;
            }

            var runner = window.Runner;
            var gm = window.SceneGameManager;
            var agents = window.AgentProfiles;
            var gps = window.GameplayProfiles;
            var scenarios = ClimbScenarioCatalog.GetAll();

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            expMode = (ExperimentMode)EditorGUILayout.EnumPopup("Experiment Type", expMode);
            startSeed = EditorGUILayout.IntField("Start Seed", startSeed);
            seedCount = EditorGUILayout.IntSlider("Seeds Count", seedCount, 1, 100);
            speed = EditorGUILayout.Slider("Simulation Speed", speed, 1f, 8f);
            maxDuration = EditorGUILayout.FloatField("Max Sim Seconds / Run", maxDuration);
            maxScore = EditorGUILayout.IntField("Max Score Cap (0=∞)", maxScore);
            recordingDetail = (RecordingDetailMode)EditorGUILayout.EnumPopup("Recording Detail", recordingDetail);
            suppressVisuals = EditorGUILayout.Toggle("Suppress Scenery/VFX", suppressVisuals);
            EditorGUILayout.EndVertical();

            // Agent multi-select
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Select Agents:", EditorStyles.boldLabel);
            for (int row = 0; row < agents.Count; row += 5)
            {
                EditorGUILayout.BeginHorizontal();
                for (int i = row; i < agents.Count && i < row + 5; i++)
                {
                    bool on = selectedAgentIndices.Contains(i);
                    bool next = GUILayout.Toggle(on, agents[i].displayName, "Button");
                    if (next && !on) selectedAgentIndices.Add(i);
                    else if (!next && on) selectedAgentIndices.Remove(i);
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndVertical();

            // Mode-specific configuration
            string[] gpNames = new string[gps.Count];
            for (int i = 0; i < gps.Count; i++) gpNames[i] = gps[i].name;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            int plannedRuns = seedCount * Mathf.Max(1, selectedAgentIndices.Count);
            if (expMode == ExperimentMode.ProfileComparison && gps.Count > 0)
            {
                gpAIndex = EditorGUILayout.Popup("Baseline Profile A", Mathf.Clamp(gpAIndex, 0, gps.Count - 1), gpNames);
                gpBIndex = EditorGUILayout.Popup("Variant Profile B", Mathf.Clamp(gpBIndex, 0, gps.Count - 1), gpNames);
                plannedRuns *= 2;
            }
            else if (expMode == ExperimentMode.PatternCoverage)
            {
                plannedRuns = 12 * seedCount;
                EditorGUILayout.LabelField("Will test all 12 production patterns with selected/Expert agent across seeds.", EditorStyles.miniLabel);
            }
            else if (expMode == ExperimentMode.ScenarioSuite)
            {
                string[] scNames = new string[scenarios.Count];
                for (int i = 0; i < scenarios.Count; i++) scNames[i] = scenarios[i].displayName;
                scenarioIndex = EditorGUILayout.Popup("Scenario", Mathf.Clamp(scenarioIndex, 0, scenarios.Count - 1), scNames);
                EditorGUILayout.LabelField(scenarios[Mathf.Clamp(scenarioIndex, 0, scenarios.Count - 1)].description, EditorStyles.wordWrappedMiniLabel);
            }
            else if (expMode == ExperimentMode.ParameterSweep && gps.Count > 0)
            {
                gpAIndex = EditorGUILayout.Popup("Baseline Profile", Mathf.Clamp(gpAIndex, 0, gps.Count - 1), gpNames);
                sweepParamIndex = EditorGUILayout.Popup("Sweep Parameter", sweepParamIndex, SweepParams);
                sweepMin = EditorGUILayout.FloatField("Min Value", sweepMin);
                sweepMax = EditorGUILayout.FloatField("Max Value", sweepMax);
                sweepSteps = EditorGUILayout.IntSlider("Steps", sweepSteps, 2, 10);
                plannedRuns = sweepSteps * seedCount;
            }
            else if (expMode == ExperimentMode.AgentCalibration)
            {
                int calSeeds = Mathf.Clamp(seedCount, 3, 12);
                int candCount = 5;
                plannedRuns = candCount * calSeeds;
                EditorGUILayout.LabelField("Multi-seed composite search across disjoint seeds (never overwrites built-in presets).", EditorStyles.miniLabel);
                if (hasCalibResult && lastCalibBaseProfile != null)
                {
                    EditorGUILayout.HelpBox(lastCalibSummaryText, MessageType.Info);
                    if (GUILayout.Button("Save Calibrated Profile As New Asset..."))
                    {
                        ClimbAgentProfileAssets.EnsureDefaultAssets(false);
                        string path = AssetDatabase.GenerateUniqueAssetPath($"{ClimbAgentProfileAssets.AgentFolder}/Calibrated_{lastCalibBaseProfile.presetKind}.asset");
                        var asset = UnityEngine.Object.Instantiate(lastCalibBaseProfile);
                        asset.displayName = $"{lastCalibBaseProfile.displayName} (Calibrated)";
                        lastCalibBestParams.ApplyToProfile(asset);
                        AssetDatabase.CreateAsset(asset, path);
                        AssetDatabase.SaveAssets();
                        EditorGUIUtility.PingObject(asset);
                    }
                }
            }
            else if (gps.Count > 0)
            {
                gpAIndex = EditorGUILayout.Popup("GameplayProfile", Mathf.Clamp(gpAIndex, 0, gps.Count - 1), gpNames);
            }

            EditorGUILayout.LabelField($"Planned Total Runs: {plannedRuns}", EditorStyles.boldLabel);
            EditorGUILayout.EndVertical();

            // Execution controls & progress
            bool isRunning = runner.Mode == SimulationRunMode.BatchExperiment;
            if (!isRunning)
            {
                if (GUILayout.Button("Start Experiment Batch", GUILayout.Height(28)))
                {
                    var tasks = BuildTasks(window);
                    if (tasks.Count > 0)
                    {
                        runStartReal = EditorApplication.timeSinceStartup;
                        if (expMode == ExperimentMode.AgentCalibration)
                        {
                            runner.CompactAnalyticsMode = true;
                            runner.MaxRetainedRecordings = 0;
                            runner.BatchCompleted += OnCalibrationBatchCompleted;
                        }
                        else
                        {
                            runner.CompactAnalyticsMode = false;
                            runner.MaxRetainedRecordings = 8;
                        }
                        runner.StartBatchExperiment(gm, $"Exp_{expMode}_{DateTime.UtcNow:HHmmss}", tasks, suppressVisuals, 0.0);
                    }
                }
            }
            else
            {
                int done = runner.CompletedRunsInSession;
                int total = Mathf.Max(1, runner.PlannedBatchTotal);
                float pct = Mathf.Clamp01(done / (float)total);
                double elapsed = EditorApplication.timeSinceStartup - runStartReal;
                string eta = done > 0 ? $"~{(elapsed / done * (total - done)):F1}s (est.)" : "calculating...";

                Rect r = GUILayoutUtility.GetRect(200f, 22f, GUILayout.ExpandWidth(true));
                EditorGUI.ProgressBar(r, pct, $"Run {done + 1}/{total} | {runner.CurrentTask.label} | Score {gm.Score} | ETA {eta}");

                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button(runner.IsBatchPaused ? "Resume" : "Pause"))
                {
                    if (runner.IsBatchPaused) runner.ResumeBatch(); else runner.PauseBatch();
                }
                if (GUILayout.Button("Stop After Current")) runner.RequestStopAfterCurrent();
                if (GUILayout.Button("Cancel & Keep Results")) runner.StopSession();
                EditorGUILayout.EndHorizontal();
            }
        }

        List<SimulationRunTask> BuildTasks(ClimbBalanceLabWindow window)
        {
            var tasks = new List<SimulationRunTask>();
            var agents = window.AgentProfiles;
            var gps = window.GameplayProfiles;
            var scenarios = ClimbScenarioCatalog.GetAll();
            var chosenAgents = new List<ClimbAgentProfile>();
            foreach (int idx in selectedAgentIndices)
                if (idx >= 0 && idx < agents.Count) chosenAgents.Add(agents[idx]);
            if (chosenAgents.Count == 0 && agents.Count > 0) chosenAgents.Add(agents[0]);

            var baseGp = gps.Count > 0 ? gps[Mathf.Clamp(gpAIndex, 0, gps.Count - 1)] : null;
            var nat = ClimbScenarioCatalog.FindById("natural_full_run");

            if (expMode == ExperimentMode.MultiSeedAgents)
            {
                for (int s = 0; s < seedCount; s++)
                    for (int a = 0; a < chosenAgents.Count; a++)
                        tasks.Add(MakeTask(chosenAgents[a].displayName, chosenAgents[a], baseGp, nat, startSeed + s));
            }
            else if (expMode == ExperimentMode.ProfileComparison && gps.Count > 0)
            {
                var gpB = gps[Mathf.Clamp(gpBIndex, 0, gps.Count - 1)];
                for (int s = 0; s < seedCount; s++)
                    for (int a = 0; a < chosenAgents.Count; a++)
                    {
                        tasks.Add(MakeTask("A:" + baseGp.name, chosenAgents[a], baseGp, nat, startSeed + s));
                        tasks.Add(MakeTask("B:" + gpB.name, chosenAgents[a], gpB, nat, startSeed + s));
                    }
            }
            else if (expMode == ExperimentMode.PatternCoverage)
            {
                var ag = chosenAgents[0];
                for (int i = 0; i < scenarios.Count; i++)
                {
                    if (scenarios[i].category != ScenarioCategory.ProceduralPattern) continue;
                    for (int s = 0; s < seedCount; s++)
                        tasks.Add(MakeTask(scenarios[i].id, ag, baseGp, scenarios[i], startSeed + s));
                }
            }
            else if (expMode == ExperimentMode.ScenarioSuite)
            {
                var sc = scenarios[Mathf.Clamp(scenarioIndex, 0, scenarios.Count - 1)];
                for (int s = 0; s < seedCount; s++)
                    for (int a = 0; a < chosenAgents.Count; a++)
                        tasks.Add(MakeTask(sc.id, chosenAgents[a], baseGp, sc, startSeed + s));
            }
            else if (expMode == ExperimentMode.ParameterSweep && baseGp != null)
            {
                var ag = chosenAgents[0];
                for (int step = 0; step < sweepSteps; step++)
                {
                    float val = Mathf.Lerp(sweepMin, sweepMax, sweepSteps > 1 ? step / (float)(sweepSteps - 1) : 0f);
                    var clone = UnityEngine.Object.Instantiate(baseGp);
                    clone.hideFlags = HideFlags.HideAndDontSave;
                    clone.name = $"{baseGp.name}_Sweep_{val:F2}";
                    ApplySweepValue(clone, sweepParamIndex, val);
                    for (int s = 0; s < seedCount; s++)
                        tasks.Add(MakeTask(clone.name, ag, clone, nat, startSeed + s));
                }
            }
            else if (expMode == ExperimentMode.AgentCalibration)
            {
                var baseAgent = chosenAgents[0];
                lastCalibBaseProfile = baseAgent;
                hasCalibResult = false;
                var baseParams = CalibrationParameterSet.FromProfile(baseAgent);
                var rng = new System.Random(startSeed ^ 0x4242);
                var candidates = ClimbAgentCalibrator.GenerateSearchCandidates(baseParams, 1.0f, 5, rng);
                int nSeeds = Mathf.Clamp(seedCount, 3, 12);
                for (int c = 0; c < candidates.Count; c++)
                {
                    var tempAgent = ClimbAgentCalibrator.CreateClonedProfile(baseAgent, candidates[c], $"{baseAgent.displayName}_Calib{c}");
                    for (int s = 0; s < nSeeds; s++)
                        tasks.Add(MakeTask($"Calib_{c}", tempAgent, baseGp, nat, startSeed + s));
                }
            }
            return tasks;
        }

        SimulationRunTask MakeTask(string lbl, ClimbAgentProfile ap, GameplayProfile gp, ClimbScenarioDefinition sc, int pSeed)
        {
            return new SimulationRunTask
            {
                label = lbl,
                agentProfile = ap,
                gameplayProfile = gp,
                scenario = sc,
                proceduralSeed = pSeed,
                agentSeed = pSeed ^ 0x5A5A,
                requestedSpeed = speed,
                maxSimDuration = maxDuration,
                maxScore = maxScore,
                recordingDetail = recordingDetail
            };
        }

        static void ApplySweepValue(GameplayProfile gp, int paramIdx, float val)
        {
            switch (paramIdx)
            {
                case 0:
                    if (gp.patterns != null) gp.patterns.frequencyMultiplier = Mathf.Clamp(val, 0f, 3f);
                    break;
                case 1:
                    gp.platforms.minimumVerticalSpacing = Mathf.Clamp(val, 0.5f, 3.0f);
                    break;
                case 2:
                    gp.platforms.platformMovementSpeed = Mathf.Clamp(val, 0.1f, 3.5f);
                    break;
                case 3:
                    for (int i = 0; i < gp.stages.Count; i++)
                        gp.stages[i].enemyChance = Mathf.Clamp01(gp.stages[i].enemyChance * val);
                    break;
                case 4:
                    for (int i = 0; i < gp.stages.Count; i++)
                        gp.stages[i].pickupChance = Mathf.Clamp01(gp.stages[i].pickupChance * val);
                    break;
            }
        }

        void OnCalibrationBatchCompleted(PlaytestSessionData session)
        {
            var runner = ClimbSimulationRunnerExists();
            if (runner != null) runner.BatchCompleted -= OnCalibrationBatchCompleted;
            if (session == null || session.runs.Count == 0 || lastCalibBaseProfile == null) return;

            int nSeeds = Mathf.Clamp(seedCount, 3, 12);
            var baseParams = CalibrationParameterSet.FromProfile(lastCalibBaseProfile);
            var rng = new System.Random(startSeed ^ 0x4242);
            var candidates = ClimbAgentCalibrator.GenerateSearchCandidates(baseParams, 1.0f, 5, rng);

            int bestCand = 0;
            float bestFit = float.NegativeInfinity;
            CalibrationFitnessBreakdown bestBreak = default;
            CalibrationFitnessBreakdown baseBreak = default;

            for (int c = 0; c < candidates.Count; c++)
            {
                int offset = c * nSeeds;
                if (offset + nSeeds > session.runs.Count) break;
                var fb = ClimbAgentCalibrator.ComputeCompositeFitness(session.runs, offset, nSeeds);
                if (c == 0) baseBreak = fb;
                if (fb.compositeFitness > bestFit)
                {
                    bestFit = fb.compositeFitness;
                    bestCand = c;
                    bestBreak = fb;
                }
            }

            lastCalibBestParams = candidates[bestCand];
            hasCalibResult = true;
            lastCalibSummaryText = $"Best candidate #{bestCand}: Fit {baseBreak.compositeFitness:F0} -> {bestBreak.compositeFitness:F0} | Med {baseBreak.medianScore:F0} -> {bestBreak.medianScore:F0} | Land {bestBreak.landingSuccessRate * 100f:F1}%";
        }

        static ClimbSimulationRunner ClimbSimulationRunnerExists() =>
            UnityEngine.Object.FindFirstObjectByType<ClimbSimulationRunner>();
    }
}
