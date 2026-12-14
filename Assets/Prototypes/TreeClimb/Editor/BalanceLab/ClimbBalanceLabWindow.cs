using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TreeClimb.Editor
{
    public sealed class ClimbBalanceLabWindow : EditorWindow
    {
        static readonly string[] TabNames = { "Overview", "Live Spectator", "Agent Designer", "Experiments", "Analytics", "Failure & Replay" };
        [SerializeField] int selectedTab;

        readonly BalanceLabOverviewTab overviewTab = new BalanceLabOverviewTab();
        readonly BalanceLabSpectatorTab spectatorTab = new BalanceLabSpectatorTab();
        readonly BalanceLabAgentDesignerTab designerTab = new BalanceLabAgentDesignerTab();
        readonly BalanceLabExperimentTab experimentTab = new BalanceLabExperimentTab();
        readonly BalanceLabAnalyticsTab analyticsTab = new BalanceLabAnalyticsTab();
        readonly BalanceLabFailureReplayTab failureTab = new BalanceLabFailureReplayTab();

        readonly List<ClimbAgentProfile> agentProfiles = new List<ClimbAgentProfile>(16);
        readonly List<GameplayProfile> gameplayProfiles = new List<GameplayProfile>(8);
        readonly List<ClimbRunSummary> filteredRuns = new List<ClimbRunSummary>(128);
        PlaytestSessionData lastCompletedSession = new PlaytestSessionData();

        GameManager sceneGameManager;
        ClimbSimulationRunner runner;

        // Global analytics filters
        string filterAgent = "All";
        string filterGameplay = "All";
        bool excludeMixed = true;
        bool excludeDiagnostic;

        public GameManager SceneGameManager
        {
            get
            {
                if (sceneGameManager == null) sceneGameManager = FindFirstObjectByType<GameManager>();
                return sceneGameManager;
            }
        }

        public ClimbSimulationRunner Runner
        {
            get
            {
                if (!Application.isPlaying) return null;
                var gm = SceneGameManager;
                if (gm == null) return null;
                if (runner == null)
                {
                    runner = FindFirstObjectByType<ClimbSimulationRunner>();
                    if (runner == null)
                    {
                        var go = new GameObject("TreeClimb Playtest Runner (Transient)");
                        go.hideFlags = HideFlags.DontSave;
                        runner = go.AddComponent<ClimbSimulationRunner>();
                    }
                    runner.EnsureBound(gm);
                    runner.RunCompleted += OnRunnerRunCompleted;
                    runner.BatchCompleted += OnRunnerBatchCompleted;
                }
                return runner;
            }
        }

        public IReadOnlyList<ClimbAgentProfile> AgentProfiles => agentProfiles;
        public IReadOnlyList<GameplayProfile> GameplayProfiles => gameplayProfiles;

        [MenuItem("Tree Climb/Playtesting/Balance Lab", false, 100)]
        public static void Open()
        {
            var win = GetWindow<ClimbBalanceLabWindow>("TreeClimb Balance Lab");
            win.minSize = new Vector2(820, 560);
        }

        void OnEnable()
        {
            RefreshAssets();
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            if (runner != null)
            {
                runner.RunCompleted -= OnRunnerRunCompleted;
                runner.BatchCompleted -= OnRunnerBatchCompleted;
                runner.StopSession();
            }
        }

        void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingPlayMode || change == PlayModeStateChange.EnteredEditMode)
            {
                if (runner != null)
                {
                    runner.StopSession();
                    runner = null;
                }
                sceneGameManager = null;
                Time.timeScale = 1f;
            }
            Repaint();
        }

        public void RefreshAssets()
        {
            agentProfiles.Clear();
            agentProfiles.AddRange(ClimbAgentProfileAssets.LoadAllProjectProfiles());
            gameplayProfiles.Clear();
            gameplayProfiles.AddRange(ClimbAgentProfileAssets.LoadAllGameplayProfiles());
        }

        void OnRunnerRunCompleted(ClimbRunSummary summary)
        {
            if (runner != null) lastCompletedSession = runner.SessionData;
            Repaint();
        }

        void OnRunnerBatchCompleted(PlaytestSessionData data)
        {
            if (data != null) lastCompletedSession = data;
            Repaint();
        }

        void OnGUI()
        {
            if (agentProfiles.Count == 0)
            {
                RefreshAssets();
            }

            bool hasLiveSessionRuns =
                Application.isPlaying &&
                runner != null &&
                runner.SessionData != null &&
                runner.SessionData.runs.Count > 0;

            PlaytestSessionData activeSession =
                hasLiveSessionRuns
                    ? runner.SessionData
                    : lastCompletedSession;


            // Navigation toolbar and shared run filter bar

            selectedTab = GUILayout.Toolbar(selectedTab, TabNames);
            DrawFilterBar(activeSession);
            RebuildFilteredRuns(activeSession);


            // Active tab content

            EditorGUILayout.Space(4);

            switch (selectedTab)
            {
                case 0:
                    overviewTab.Draw(this, filteredRuns, activeSession);
                    break;
                case 1:
                    spectatorTab.Draw(this);
                    break;
                case 2:
                    designerTab.Draw(this);
                    break;
                case 3:
                    experimentTab.Draw(this);
                    break;
                case 4:
                    analyticsTab.Draw(this, filteredRuns, activeSession);
                    break;
                case 5:
                    failureTab.Draw(this, filteredRuns, activeSession);
                    break;
            }

            if (Application.isPlaying && runner != null && runner.IsBusy)
            {
                Repaint();
            }
        }

        void DrawFilterBar(PlaytestSessionData session)
        {
            if (selectedTab == 1 || selectedTab == 2 || selectedTab == 3) return;
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            excludeMixed = GUILayout.Toggle(excludeMixed, "Exclude Mixed", EditorStyles.toolbarButton, GUILayout.Width(105));
            excludeDiagnostic = GUILayout.Toggle(excludeDiagnostic, "Natural Only", EditorStyles.toolbarButton, GUILayout.Width(95));
            filterAgent = EditorGUILayout.TextField("Agent Filter", filterAgent, GUILayout.Width(190));
            filterGameplay = EditorGUILayout.TextField("Profile Filter", filterGameplay, GUILayout.Width(190));
            EditorGUILayout.EndHorizontal();
        }

        void RebuildFilteredRuns(PlaytestSessionData session)
        {
            filteredRuns.Clear();
            if (session == null || session.runs == null) return;
            for (int i = 0; i < session.runs.Count; i++)
            {
                var r = session.runs[i];
                if (excludeMixed && (r.isMixedControl || r.isDynamicallyConfigured)) continue;
                if (excludeDiagnostic && (r.isDiagnosticScenario || r.isInitializedDifficultyScenario)) continue;
                if (!string.IsNullOrEmpty(filterAgent) && filterAgent != "All" && !r.agentName.Contains(filterAgent)) continue;
                if (!string.IsNullOrEmpty(filterGameplay) && filterGameplay != "All" && !r.gameplayProfileName.Contains(filterGameplay)) continue;
                filteredRuns.Add(r);
            }
        }

        // Quick-start helpers invoked from Overview / Failure tabs
        public void QuickStartSpectator(AgentPresetKind kind)
        {
            selectedTab = 1;
            if (!Application.isPlaying) { EditorApplication.isPlaying = true; return; }
            var ap = FindProfile(kind);
            var gp = AssetDatabase.LoadAssetAtPath<GameplayProfile>(ClimbAgentProfileAssets.DefaultGameplayPath);
            Runner?.StartSpectatorRun(SceneGameManager, ap, gp, ClimbScenarioCatalog.FindById("natural_full_run"), 12345, 54321, 1f, interactivePreview: true);
        }

        public void StartSeedInSpectator(int seed, AgentPresetKind kind)
        {
            selectedTab = 1;
            if (!Application.isPlaying) { EditorApplication.isPlaying = true; return; }
            var ap = FindProfile(kind);
            var gp = AssetDatabase.LoadAssetAtPath<GameplayProfile>(ClimbAgentProfileAssets.DefaultGameplayPath);
            Runner?.StartSpectatorRun(SceneGameManager, ap, gp, ClimbScenarioCatalog.FindById("natural_full_run"), seed, seed ^ 0x1357, 1f, interactivePreview: true);
        }

        public void QuickRunPresetBatch(AgentPresetKind kind, int count)
        {
            selectedTab = 3;
            if (!Application.isPlaying) { EditorApplication.isPlaying = true; return; }
            var ap = FindProfile(kind);
            var gp = AssetDatabase.LoadAssetAtPath<GameplayProfile>(ClimbAgentProfileAssets.DefaultGameplayPath);
            var sc = ClimbScenarioCatalog.FindById("natural_full_run");
            var list = new List<SimulationRunTask>(count);
            for (int i = 0; i < count; i++)
                list.Add(new SimulationRunTask { label = kind.ToString(), agentProfile = ap, gameplayProfile = gp, scenario = sc, proceduralSeed = 1000 + i, agentSeed = 2000 + i, requestedSpeed = 4f, maxSimDuration = 45f, recordingDetail = RecordingDetailMode.FailureRecording });
            Runner?.StartBatchExperiment(SceneGameManager, "Quick_" + kind, list, true);
        }

        public void QuickCompareDefaultAgents(int seeds)
        {
            selectedTab = 3;
            if (!Application.isPlaying) { EditorApplication.isPlaying = true; return; }
            AgentPresetKind[] presets = { AgentPresetKind.Beginner, AgentPresetKind.Intermediate, AgentPresetKind.Advanced, AgentPresetKind.Expert };
            var gp = AssetDatabase.LoadAssetAtPath<GameplayProfile>(ClimbAgentProfileAssets.DefaultGameplayPath);
            var sc = ClimbScenarioCatalog.FindById("natural_full_run");
            var list = new List<SimulationRunTask>();
            for (int s = 0; s < seeds; s++)
                for (int a = 0; a < presets.Length; a++)
                    list.Add(new SimulationRunTask { label = presets[a].ToString(), agentProfile = FindProfile(presets[a]), gameplayProfile = gp, scenario = sc, proceduralSeed = 500 + s, agentSeed = 900 + s, requestedSpeed = 4f, maxSimDuration = 45f, recordingDetail = RecordingDetailMode.FailureRecording });
            Runner?.StartBatchExperiment(SceneGameManager, "CompareDefaults", list, true);
        }

        public void QuickTestAllPatterns(int seeds)
        {
            selectedTab = 3;
            if (!Application.isPlaying) { EditorApplication.isPlaying = true; return; }
            var ap = FindProfile(AgentPresetKind.Expert);
            var gp = AssetDatabase.LoadAssetAtPath<GameplayProfile>(ClimbAgentProfileAssets.DefaultGameplayPath);
            var all = ClimbScenarioCatalog.GetAll();
            var list = new List<SimulationRunTask>();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].category != ScenarioCategory.ProceduralPattern) continue;
                for (int s = 0; s < seeds; s++)
                    list.Add(new SimulationRunTask { label = all[i].id, agentProfile = ap, gameplayProfile = gp, scenario = all[i], proceduralSeed = 700 + s, agentSeed = 1100 + s, requestedSpeed = 4f, maxSimDuration = 25f, recordingDetail = RecordingDetailMode.FailureRecording });
            }
            Runner?.StartBatchExperiment(SceneGameManager, "AllPatterns", list, true);
        }

        public void QuickRunHighDifficulty(int seeds)
        {
            selectedTab = 3;
            if (!Application.isPlaying) { EditorApplication.isPlaying = true; return; }
            var ap = FindProfile(AgentPresetKind.Expert);
            var gp = AssetDatabase.LoadAssetAtPath<GameplayProfile>(ClimbAgentProfileAssets.DefaultGameplayPath);
            int[] scores = { 25000, 50000, 100000, 200000 };
            var list = new List<SimulationRunTask>();
            for (int i = 0; i < scores.Length; i++)
            {
                var sc = ClimbScenarioCatalog.FindById("diff_" + scores[i]);
                for (int s = 0; s < seeds; s++)
                    list.Add(new SimulationRunTask { label = sc.id, agentProfile = ap, gameplayProfile = gp, scenario = sc, proceduralSeed = 300 + s, agentSeed = 1700 + s, requestedSpeed = 4f, maxSimDuration = 30f, recordingDetail = RecordingDetailMode.FailureRecording });
            }
            Runner?.StartBatchExperiment(SceneGameManager, "HighDifficulty", list, true);
        }

        public void OpenLatestFailure()
        {
            selectedTab = 5;
            if (filteredRuns.Count > 0)
                failureTab.SelectRunById(filteredRuns[filteredRuns.Count - 1].runId, filteredRuns);
        }

        public void InspectRunFailure(string runId)
        {
            selectedTab = 5;
            failureTab.SelectRunById(runId, filteredRuns);
        }

        ClimbAgentProfile FindProfile(AgentPresetKind kind)
        {
            for (int i = 0; i < agentProfiles.Count; i++)
                if (agentProfiles[i].presetKind == kind) return agentProfiles[i];
            return ClimbAgentProfile.CreateRuntimePreset(kind);
        }
    }
}
