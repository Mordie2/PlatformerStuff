using System;
using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    public enum SimulationRunMode
    {
        Idle = 0,
        LiveSpectator = 1,
        BatchExperiment = 2,
        InputReplay = 3,
        RecordedStatePlayback = 4
    }

    public enum StepDebugCommand
    {
        None = 0,
        PhysicsTicks = 1,
        Frames = 2,
        Decisions = 3,
        UntilLanding = 4,
        UntilPatternTransition = 5,
        UntilPowerup = 6,
        UntilDeath = 7
    }

    [Serializable]
    public struct SimulationRunTask
    {
        public string label;
        public ClimbAgentProfile agentProfile;
        public GameplayProfile gameplayProfile;
        public ClimbScenarioDefinition scenario;
        public int proceduralSeed;
        public int agentSeed;
        public float requestedSpeed;
        public float maxSimDuration;
        public int maxPhysicsTicks;
        public int maxScore;
        public RecordingDetailMode recordingDetail;
    }

    [DefaultExecutionOrder(50)]
    public sealed class ClimbSimulationRunner : MonoBehaviour, IClimbSimulationHook
    {
        bool IClimbSimulationHook.IsSimulationActive => Mode != SimulationRunMode.Idle;
        bool IClimbSimulationHook.IsBatchExperiment => Mode == SimulationRunMode.BatchExperiment;
        bool IClimbSimulationHook.IsReplayActive => Replay.IsInputReplayActive || Replay.IsRecordedPlaybackActive;
        bool IClimbSimulationHook.IsInteractiveSpectator => InteractiveSpectator;

        GameManager gameManager;
        PlayerController player;
        PlatformGenerator generator;
        CameraController cameraController;
        ClimbPlaytestAgent agent;
        AgentClimbInputSource agentInput;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        ClimbAgentDebugVisualizer debugVisualizer;
        ClimbSpectatorOverlay spectatorOverlay;
#endif
        readonly ClimbGameplayAnalytics analytics = new ClimbGameplayAnalytics();
        readonly ClimbRunRecorder recorder = new ClimbRunRecorder();
        readonly ClimbReplayController replay = new ClimbReplayController();

        readonly Queue<SimulationRunTask> queuedTasks = new Queue<SimulationRunTask>(128);
        readonly List<ClimbRunRecording> retainedRecordings = new List<ClimbRunRecording>(16);
        PlaytestSessionData sessionData = new PlaytestSessionData();
        SimulationRunTask currentTask;

        SimulationRunMode mode = SimulationRunMode.Idle;
        StepDebugCommand activeStepCommand = StepDebugCommand.None;
        int stepRemainingCount;
        string stepStartPatternId = string.Empty;
        int runCounter;
        bool hasActiveRun;
        bool autoRestartSpectator = true;
        bool waitingForSpectatorCinematic;
        internal bool InteractiveSpectator { get; private set; }
        bool batchModeSuppressVisuals;
        bool stateSnapshotCaptured;

        // Global state backup for guaranteed clean restoration
        float savedTimeScale = 1f;
        float savedMaxDeltaTime = 0.333f;
        bool savedRunInBackground;
        int savedGeneratorSeed;
        bool savedSceneryEnabled = true;
        bool savedFeedbackActive = true;
        RigidbodyInterpolation2D savedPlayerInterpolation = RigidbodyInterpolation2D.Interpolate;

        float requestedSpeed = 1f;
        float achievedSpeed = 1f;
        double lastSpeedCheckRealTime;
        float lastSpeedCheckSimTime;
        float noProgressTimer;
        int lastProgressScore;
        float noProgressTimeoutSeconds = 20f;
        double batchWallClockStart;
        double batchWallClockLimitSeconds = 0.0; // 0 = no limit
        int initialBatchCount;
        bool batchPaused;
        bool stopAfterCurrentRun;
        bool hasPendingStop;
        RunTerminationReason pendingStopReason;
        public Vector2 LastCompletedEndPosition { get; private set; }
        public int LastCompletedEndScore { get; private set; }

        public int MaxRetainedRecordings { get; set; } = 8;
        public bool CompactAnalyticsMode
        {
            get => analytics.CompactAnalyticsMode;
            set => analytics.CompactAnalyticsMode = value;
        }
        public SimulationRunMode Mode => mode;
        public bool IsBusy => mode != SimulationRunMode.Idle;
        public bool IsBatchPaused => batchPaused;
        public bool StopAfterCurrentRun => stopAfterCurrentRun;
        public bool HasActiveRun => hasActiveRun;
        public int RemainingQueuedRuns => queuedTasks.Count;
        public int PlannedBatchTotal => initialBatchCount;
        public int CompletedRunsInSession => sessionData.runs.Count;
        public float RequestedSpeed => requestedSpeed;
        public float AchievedSpeed => achievedSpeed;
        public PlaytestSessionData SessionData => sessionData;
        public IReadOnlyList<ClimbRunRecording> RetainedRecordings => retainedRecordings;
        public ClimbPlaytestAgent Agent => agent;
        public AgentClimbInputSource AgentInputSource => agentInput;
        public ClimbGameplayAnalytics Analytics => analytics;
        public ClimbReplayController Replay => replay;
        public SimulationRunTask CurrentTask => currentTask;
        public bool AutoRestartSpectator { get => autoRestartSpectator; set => autoRestartSpectator = value; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public ClimbAgentDebugVisualizer Visualizer => debugVisualizer;
        public ClimbSpectatorOverlay SpectatorOverlay => spectatorOverlay;
#endif

        public event Action<ClimbRunSummary> RunCompleted;
        public event Action<PlaytestSessionData> BatchCompleted;

        public void EnsureBound(GameManager gm)
        {
            if (gm == null) return;
            if (gameManager == gm && agent != null) return;

            if (gameManager != null && ReferenceEquals(gameManager.SimulationHook, this)) gameManager.SimulationHook = null;
            gameManager = gm;
            gm.SimulationHook = this;
            player = gm.player;
            generator = gm.platformGenerator;
            cameraController = gm.viewCamera != null ? gm.viewCamera.GetComponent<CameraController>() : null;

            agent = GetComponent<ClimbPlaytestAgent>();
            if (agent == null) agent = gameObject.AddComponent<ClimbPlaytestAgent>();
            if (agentInput == null) agentInput = new AgentClimbInputSource(agent);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            debugVisualizer = GetComponent<ClimbAgentDebugVisualizer>();
            if (debugVisualizer == null) debugVisualizer = gameObject.AddComponent<ClimbAgentDebugVisualizer>();
            debugVisualizer.Bind(agent);

            spectatorOverlay = GetComponent<ClimbSpectatorOverlay>();
            if (spectatorOverlay == null) spectatorOverlay = gameObject.AddComponent<ClimbSpectatorOverlay>();
            spectatorOverlay.Bind(gameManager, agent, agentInput, debugVisualizer);
            spectatorOverlay.OnSpeedRequested = SetSimulationSpeed;
            spectatorOverlay.OnPauseToggleRequested = TogglePause;
            spectatorOverlay.OnRestartSameSeedRequested = RestartCurrentSeed;
            spectatorOverlay.OnTakeoverToggled = ToggleManualTakeover;
            spectatorOverlay.OnStopRequested = StopSession;
#endif
        }

        void CaptureGlobalStateSnapshot()
        {
            if (stateSnapshotCaptured) return;
            stateSnapshotCaptured = true;
            savedTimeScale = Time.timeScale;
            savedMaxDeltaTime = Time.maximumDeltaTime;
            savedRunInBackground = Application.runInBackground;
            savedGeneratorSeed = generator != null ? generator.seed : 0;
            savedSceneryEnabled = generator != null && generator.environment != null ? generator.environment.sceneryRenderingEnabled : true;
            var fb = gameManager != null ? gameManager.GetComponent<ClimbFeedback>() : null;
            savedFeedbackActive = fb == null || fb.feedbackEnabled;
            savedPlayerInterpolation = player != null && player.Body != null ? player.Body.interpolation : RigidbodyInterpolation2D.Interpolate;
        }

        public void RestoreAllGlobalState()
        {
            Time.timeScale = 1f;
            if (stateSnapshotCaptured)
            {
                Time.maximumDeltaTime = savedMaxDeltaTime;
                Application.runInBackground = savedRunInBackground;
                if (generator != null)
                {
                    generator.seed = savedGeneratorSeed;
                    generator.SuspendProceduralGeneration = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    generator.ClearPatternDebugOverrides();
#endif
                    if (generator.environment != null) generator.environment.sceneryRenderingEnabled = savedSceneryEnabled;
                }
                var fb = gameManager != null ? gameManager.GetComponent<ClimbFeedback>() : null;
                if (fb != null) fb.feedbackEnabled = savedFeedbackActive;
                if (player != null && player.Body != null) player.Body.interpolation = savedPlayerInterpolation;
                stateSnapshotCaptured = false;
            }
            if (player != null)
            {
                player.SetPaused(false);
                player.SetExternalInputSource(null);
                player.PlatformBounced -= OnStepHookPlatformBounced;
                player.PowerupActivated -= OnStepHookPowerupActivated;
            }
            if (gameManager != null)
            {
                InteractiveSpectator = false;
                gameManager.SetForcedPractice(false);
                gameManager.SetExternalRunProfile(null);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                gameManager.SetDesignerDifficulty(false, 0);
#endif
            }
            if (cameraController != null) cameraController.FixedFollowManagedExternally = false;
            ClimbGhostController.SuppressBatchGhostRecording = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (spectatorOverlay != null) spectatorOverlay.visible = false;
            if (debugVisualizer != null) debugVisualizer.SetEnabled(false);
#endif
        }

        void OnDisable() => StopSession();
        void OnDestroy() => StopSession();
        void OnApplicationQuit() => StopSession();

        public void StartSpectatorRun(
            GameManager gm,
            ClimbAgentProfile agentProfile,
            GameplayProfile gameplayProfile,
            ClimbScenarioDefinition scenario,
            int procSeed,
            int agSeed,
            float speed = 1f,
            float maxDuration = 0f,
            int maxScore = 0,
            RecordingDetailMode recMode = RecordingDetailMode.FailureRecording,
            bool interactivePreview = false)
        {
            StopSession();
            EnsureBound(gm);
            CaptureGlobalStateSnapshot();
            BeginNewSession("Spectator_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss"), agentProfile, gameplayProfile, scenario, procSeed, agSeed, speed);
            mode = SimulationRunMode.LiveSpectator;
            InteractiveSpectator = interactivePreview;
            batchModeSuppressVisuals = false;
            noProgressTimeoutSeconds = 0f;

            var task = new SimulationRunTask
            {
                label = "Live Spectator",
                agentProfile = agentProfile,
                gameplayProfile = gameplayProfile,
                scenario = scenario ?? ClimbScenarioCatalog.FindById("natural_full_run"),
                proceduralSeed = procSeed,
                agentSeed = agSeed,
                requestedSpeed = speed,
                maxSimDuration = maxDuration,
                maxScore = maxScore,
                recordingDetail = recMode
            };
            StartTask(task);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (spectatorOverlay != null) spectatorOverlay.visible = true;
            if (debugVisualizer != null) debugVisualizer.SetEnabled(true);
#endif
        }

        public void StartBatchExperiment(
            GameManager gm,
            string sessionName,
            IReadOnlyList<SimulationRunTask> tasks,
            bool suppressVisuals = true,
            double wallClockLimitSec = 0.0)
        {
            StopSession();
            EnsureBound(gm);
            CaptureGlobalStateSnapshot();
            queuedTasks.Clear();
            for (int i = 0; i < tasks.Count; i++) queuedTasks.Enqueue(tasks[i]);

            initialBatchCount = queuedTasks.Count;
            batchPaused = false;
            stopAfterCurrentRun = false;
            batchModeSuppressVisuals = suppressVisuals;
            batchWallClockStart = Time.realtimeSinceStartupAsDouble;
            batchWallClockLimitSeconds = Math.Max(0.0, wallClockLimitSec);

            var first = tasks.Count > 0 ? tasks[0] : default;
            BeginNewSession(sessionName, first.agentProfile, first.gameplayProfile, first.scenario, first.proceduralSeed, first.agentSeed, first.requestedSpeed > 0f ? first.requestedSpeed : 4f);
            mode = SimulationRunMode.BatchExperiment;
            noProgressTimeoutSeconds = 12f;
            ClimbGhostController.SuppressBatchGhostRecording = true;
            Application.runInBackground = true;

            if (suppressVisuals)
            {
                if (generator != null && generator.environment != null)
                    generator.environment.sceneryRenderingEnabled = false;
                var fb = gameManager != null ? gameManager.GetComponent<ClimbFeedback>() : null;
                if (fb != null) fb.feedbackEnabled = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (spectatorOverlay != null) spectatorOverlay.visible = false;
                if (debugVisualizer != null) debugVisualizer.SetEnabled(false);
#endif
            }

            if (queuedTasks.Count > 0)
                StartTask(queuedTasks.Dequeue());
            else
                FinishBatch();
        }

        public bool StartInputReplayRun(GameManager gm, ClimbRunRecording recording, GameplayProfile overrideProfile = null, float speed = 1f, int maxTicks = 0)
        {
            if (recording == null || recording.inputTimeline == null || recording.inputTimeline.Length == 0) return false;
            StopSession();
            EnsureBound(gm);
            if (!replay.StartInputReplay(recording)) return false;
            CaptureGlobalStateSnapshot();

            var meta = recording.metadata;
            var scen = ClimbScenarioCatalog.FindById(meta.scenarioId);
            int replaySeed = recording.summary.proceduralSeed != 0 ? recording.summary.proceduralSeed : meta.proceduralSeed;
            BeginNewSession("Replay_" + recording.summary.runId, null, overrideProfile, scen, replaySeed, meta.agentSeed, speed);
            mode = SimulationRunMode.InputReplay;

            currentTask = new SimulationRunTask
            {
                label = "Replay " + recording.summary.runId,
                gameplayProfile = overrideProfile,
                scenario = scen,
                proceduralSeed = replaySeed,
                agentSeed = meta.agentSeed,
                requestedSpeed = speed,
                maxPhysicsTicks = maxTicks,
                recordingDetail = RecordingDetailMode.SummaryOnly
            };
            StartTaskInternal(currentTask, true);
            return true;
        }

        void BeginNewSession(
            string prefix,
            ClimbAgentProfile agentProf,
            GameplayProfile gpProf,
            ClimbScenarioDefinition scen,
            int pSeed,
            int aSeed,
            float speed)
        {
            sessionData = new PlaytestSessionData();
            retainedRecordings.Clear();
            runCounter = 0;
            sessionData.metadata = new PlaytestSessionMetadata
            {
                sessionId = prefix,
                timestampIso = DateTime.UtcNow.ToString("O"),
                unityVersion = Application.unityVersion,
                buildTarget = Application.platform.ToString(),
                executionEnvironment = Application.isBatchMode ? "UnityBatchmode" : (Application.isEditor ? "UnityEditor" : "RuntimePlayer"),
                gameplayProfileName = gpProf != null ? gpProf.name : "SceneDefault",
                gameplayProfileFingerprint = gpProf != null && gpProf.patterns != null ? gpProf.patterns.definitions.Count.ToString() : "0",
                patternConfigFingerprint = gpProf != null && gpProf.patterns != null ? (gpProf.patterns.enabled ? "On" : "Off") + "_" + gpProf.patterns.frequencyMultiplier.ToString("F2") : "Default",
                breakableFairnessFingerprint = gpProf != null && gpProf.platforms.breakableFairness.enabled ? $"T{gpProf.platforms.breakableFairness.strictStageEndScore}/{gpProf.platforms.breakableFairness.developmentStageEndScore}/{gpProf.platforms.breakableFairness.challengeStageEndScore}_M{gpProf.platforms.breakableFairness.earlyMinSafeLandingMargin:F2}_R{gpProf.platforms.breakableFairness.earlyHorizontalReachReserve:F2}" : "Off",
                generationRulesVersion = ClimbRunRecording.CurrentGenerationRulesVersion,
                biomeContractVersion = ClimbRunRecording.CurrentBiomeContractVersion,
                agentProfileName = agentProf != null ? agentProf.displayName : "Replay/None",
                agentProfileFingerprint = agentProf != null ? agentProf.ComputeFingerprint() : "0",
                perceptionMode = agentProf != null ? agentProf.perceptionMode : AgentPerceptionMode.HumanLike,
                scenarioId = scen != null ? scen.id : "natural_full_run",
                isDiagnosticScenario = scen != null && scen.isDiagnosticScenario,
                isInitializedDifficultyScenario = scen != null && scen.isInitializedDifficultyScenario,
                proceduralSeed = pSeed,
                agentSeed = aSeed,
                requestedSpeed = speed
            };
            analytics.BeginSession(sessionData);
        }

        void StartTask(SimulationRunTask task) => StartTaskInternal(task, false);

        void StartTaskInternal(SimulationRunTask task, bool isReplay)
        {
            using (ClimbProfilerMarkers.PlaytestOrchestration.Auto())
            {
                currentTask = task;
                waitingForSpectatorCinematic = false;
                runCounter++;
                string runId = $"{sessionData.metadata.sessionId}_r{runCounter:000}";
                var scen = task.scenario ?? ClimbScenarioCatalog.FindById("natural_full_run");

                int pSeed = task.proceduralSeed == 0 ? (1000 + runCounter * 37) : task.proceduralSeed;
                gameManager.SetForcedPractice(true);
                gameManager.SetExternalRunProfile(task.gameplayProfile, pSeed);
                generator.SuspendProceduralGeneration = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                generator.ClearPatternDebugOverrides();
                gameManager.SetDesignerDifficulty(false, 0);
#endif
                generator.seed = pSeed;

                if (isReplay)
                {
                    player.SetExternalInputSource(replay.InputSource);
                }
                else
                {
                    var activeAgentProf = task.agentProfile != null ? task.agentProfile : ClimbAgentProfile.CreateRuntimePreset(AgentPresetKind.Expert);
                    agent.Configure(gameManager, activeAgentProf, task.agentSeed == 0 ? pSeed ^ 0x2468 : task.agentSeed);
                    agentInput.Reset();
                    player.SetExternalInputSource(agentInput);
                }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (scen.overrideDifficultyScore >= 0)
                    gameManager.SetDesignerDifficulty(true, scen.overrideDifficultyScore);
                if (!string.IsNullOrEmpty(scen.forcedPatternId))
                    generator.ForceNextPattern(scen.forcedPatternId, true);
#endif

                gameManager.RestartRun();
                if (mode == SimulationRunMode.BatchExperiment && player != null && player.Body != null)
                {
                    player.Body.interpolation = RigidbodyInterpolation2D.None;
                    Physics2D.SyncTransforms();
                }

                if (scen.diagnosticBuilder != null)
                {
                    generator.ClearRun();
                    generator.SuspendProceduralGeneration = true;
                    scen.diagnosticBuilder(generator, player);
                    Vector2 resetPos = player.Body != null ? player.Body.position : gameManager.StartingPosition;
                    player.ResetRun(resetPos, true);
                    generator.SetRunning(true);
                    Physics2D.SyncTransforms();
                }

                if (cameraController != null) cameraController.FixedFollowManagedExternally = true;
                SetSimulationSpeed(task.requestedSpeed > 0f ? task.requestedSpeed : 1f);
                analytics.AttachAndStartRun(
                    gameManager,
                    isReplay ? null : agent,
                    runId,
                    scen.id,
                    scen.isDiagnosticScenario,
                    scen.isInitializedDifficultyScenario,
                    requestedSpeed);
                recorder.BeginRecording(task.recordingDetail);

                hasActiveRun = true;
                hasPendingStop = false;
                activeStepCommand = StepDebugCommand.None;
                noProgressTimer = 0f;
                lastProgressScore = 0;
                lastSpeedCheckRealTime = Time.realtimeSinceStartupAsDouble;
                lastSpeedCheckSimTime = 0f;
                achievedSpeed = requestedSpeed;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (spectatorOverlay != null)
                    spectatorOverlay.CurrentRunId = runId;
#endif
            }
        }

        public void SetSimulationSpeed(float speed)
        {
            requestedSpeed = Mathf.Clamp(speed, 0.25f, 16f);
            if (!gameManager.IsPaused && !batchPaused)
                ApplyTimeScale(requestedSpeed);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (spectatorOverlay != null)
                spectatorOverlay.RequestedSpeed = requestedSpeed;
#endif
        }

        void ApplyTimeScale(float scale)
        {
            Time.timeScale = scale;
            Time.maximumDeltaTime = Mathf.Max(savedMaxDeltaTime, Time.fixedDeltaTime * Mathf.Clamp(scale * 6f, 8f, 64f));
        }

        public void TogglePause()
        {
            if (!hasActiveRun || gameManager == null) return;
            if (gameManager.IsPaused)
            {
                gameManager.ResumeRun();
                ApplyTimeScale(requestedSpeed);
            }
            else
            {
                gameManager.PauseRun();
            }
        }

        public void ToggleManualTakeover()
        {
            if (agentInput == null) return;
            agentInput.SetManualTakeover(!agentInput.ManualTakeoverActive);
        }

        public void SetManualTakeover(bool active)
        {
            agentInput?.SetManualTakeover(active);
        }

        public void RestartCurrentSeed()
        {
            if (mode != SimulationRunMode.LiveSpectator && mode != SimulationRunMode.InputReplay) return;
            if (hasActiveRun)
                FinishCurrentRun(RunTerminationReason.Cancelled, true);
            StartTaskInternal(currentTask, mode == SimulationRunMode.InputReplay);
        }

        public void RestartNewSeed(int newSeed = 0)
        {
            currentTask.proceduralSeed = newSeed == 0 ? UnityEngine.Random.Range(1000, 999999) : newSeed;
            RestartCurrentSeed();
        }

        public void PauseBatch() { batchPaused = true; if (gameManager != null && hasActiveRun) gameManager.PauseRun(); }
        public void ResumeBatch() { batchPaused = false; if (gameManager != null && hasActiveRun) { gameManager.ResumeRun(); ApplyTimeScale(requestedSpeed); } }
        public void RequestStopAfterCurrent() => stopAfterCurrentRun = true;

        public void ExecuteSingleStep(StepDebugCommand cmd, int count = 1)
        {
            if (!hasActiveRun || gameManager == null) return;
            activeStepCommand = cmd;
            stepRemainingCount = Mathf.Max(1, count);
            stepStartPatternId = generator != null ? generator.PatternStats.currentGeneratedPatternId : string.Empty;

            if (cmd == StepDebugCommand.UntilLanding)
                player.PlatformBounced += OnStepHookPlatformBounced;
            else if (cmd == StepDebugCommand.UntilPowerup)
                player.PowerupActivated += OnStepHookPowerupActivated;

            if (gameManager.IsPaused)
            {
                gameManager.ResumeRun();
                ApplyTimeScale(requestedSpeed);
            }
        }

        void OnStepHookPlatformBounced(Collider2D c, Vector2 p, float i, bool s)
        {
            player.PlatformBounced -= OnStepHookPlatformBounced;
            if (activeStepCommand == StepDebugCommand.UntilLanding)
            {
                activeStepCommand = StepDebugCommand.None;
                gameManager?.PauseRun();
            }
        }

        void OnStepHookPowerupActivated(ClimbPowerup k, Vector2 p)
        {
            player.PowerupActivated -= OnStepHookPowerupActivated;
            if (activeStepCommand == StepDebugCommand.UntilPowerup)
            {
                activeStepCommand = StepDebugCommand.None;
                gameManager?.PauseRun();
            }
        }

        void FixedUpdate()
        {
            if (!hasActiveRun || gameManager == null || batchPaused || hasPendingStop) return;
            if (gameManager.State == PlatformerRunState.GameOver)
            {
                TriggerPendingStop(RunTerminationReason.Death);
                return;
            }
            if (gameManager.State != PlatformerRunState.Playing || gameManager.IsPaused) return;

            if (cameraController != null)
                cameraController.StepFixedFollow(Time.fixedDeltaTime);

            bool mixed = agentInput != null && agentInput.HasMixedControl;
            bool dynamic = agent != null && agent.IsDynamicallyConfigured;

            double realNow = Time.realtimeSinceStartupAsDouble;
            double dReal = realNow - lastSpeedCheckRealTime;
            if (dReal >= 0.2)
            {
                achievedSpeed = (analytics.CurrentRunSimTime - lastSpeedCheckSimTime) / (float)dReal;
                lastSpeedCheckRealTime = realNow;
                lastSpeedCheckSimTime = analytics.CurrentRunSimTime;
            }

            if (mode == SimulationRunMode.InputReplay)
                replay.CheckTickDivergence(player, gameManager);

            analytics.StepFixedUpdate(Time.fixedDeltaTime, mixed, dynamic, achievedSpeed);
            recorder.RecordTick(analytics.CurrentRunPhysicsTicks, analytics.CurrentRunSimTime, player, gameManager);

            if (noProgressTimeoutSeconds > 0f && mode == SimulationRunMode.BatchExperiment)
            {
                if (gameManager.Score > lastProgressScore)
                {
                    lastProgressScore = gameManager.Score;
                    noProgressTimer = 0f;
                }
                else
                {
                    noProgressTimer += Time.fixedDeltaTime;
                }
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (spectatorOverlay != null)
            {
                spectatorOverlay.AchievedSpeed = achievedSpeed;
                spectatorOverlay.FixedStepsProcessed = analytics.CurrentRunPhysicsTicks;
            }
#endif

            // Deterministic per-tick stop checks so accelerated batch runs never overrun score/duration/watchdog caps between frames.
            if (mode == SimulationRunMode.BatchExperiment && batchWallClockLimitSeconds > 0.0 &&
                (Time.realtimeSinceStartupAsDouble - batchWallClockStart) >= batchWallClockLimitSeconds)
            {
                LastCompletedEndPosition = player != null && player.Body != null ? player.Body.position : Vector2.zero;
                LastCompletedEndScore = gameManager.Score;
                CompleteAndAdvance(RunTerminationReason.Cancelled, true);
                queuedTasks.Clear();
                FinishBatch();
                return;
            }
            if (currentTask.maxScore > 0 && gameManager.Score >= currentTask.maxScore)
            {
                TriggerPendingStop(RunTerminationReason.MaxScoreReached);
                return;
            }
            if (currentTask.maxSimDuration > 0f && analytics.CurrentRunSimTime >= currentTask.maxSimDuration)
            {
                TriggerPendingStop(RunTerminationReason.MaxDurationReached);
                return;
            }
            if (currentTask.maxPhysicsTicks > 0 && analytics.CurrentRunPhysicsTicks >= currentTask.maxPhysicsTicks)
            {
                TriggerPendingStop(RunTerminationReason.MaxTicksReached);
                return;
            }
            if (noProgressTimeoutSeconds > 0f && mode == SimulationRunMode.BatchExperiment && noProgressTimer >= noProgressTimeoutSeconds)
            {
                TriggerPendingStop(RunTerminationReason.NoProgressWatchdog);
                return;
            }

            if (activeStepCommand == StepDebugCommand.PhysicsTicks || activeStepCommand == StepDebugCommand.Decisions)
            {
                stepRemainingCount--;
                if (stepRemainingCount <= 0)
                {
                    activeStepCommand = StepDebugCommand.None;
                    gameManager.PauseRun();
                    return;
                }
            }
            else if (activeStepCommand == StepDebugCommand.UntilPatternTransition && generator != null)
            {
                string curPat = generator.PatternStats.currentGeneratedPatternId;
                if (!string.Equals(curPat, stepStartPatternId, StringComparison.Ordinal))
                {
                    activeStepCommand = StepDebugCommand.None;
                    gameManager.PauseRun();
                    return;
                }
            }
        }

        void TriggerPendingStop(RunTerminationReason reason)
        {
            hasPendingStop = true;
            pendingStopReason = reason;
            LastCompletedEndPosition = player != null && player.Body != null ? player.Body.position : Vector2.zero;
            LastCompletedEndScore = gameManager != null ? gameManager.Score : 0;
            if (player != null) player.SetPaused(true);
            if (generator != null) generator.SetRunning(false);
        }

        void Update()
        {
            if (waitingForSpectatorCinematic)
            {
                if (!gameManager.IsDeathCinematicActive)
                {
                    waitingForSpectatorCinematic = false;
                    AdvanceSpectator(RunTerminationReason.Death);
                }
                return;
            }
            if (!hasActiveRun || gameManager == null) return;

            if (activeStepCommand == StepDebugCommand.Frames && !gameManager.IsPaused)
            {
                stepRemainingCount--;
                if (stepRemainingCount <= 0)
                {
                    activeStepCommand = StepDebugCommand.None;
                    gameManager.PauseRun();
                    return;
                }
            }

            if (batchPaused) return;

            if (hasPendingStop)
            {
                hasPendingStop = false;
                if (pendingStopReason == RunTerminationReason.Death && activeStepCommand == StepDebugCommand.UntilDeath)
                    activeStepCommand = StepDebugCommand.None;
                CompleteAndAdvance(pendingStopReason, false);
                return;
            }

            if (gameManager.IsGameOver)
            {
                if (activeStepCommand == StepDebugCommand.UntilDeath)
                    activeStepCommand = StepDebugCommand.None;
                LastCompletedEndPosition = player != null && player.Body != null ? player.Body.position : Vector2.zero;
                LastCompletedEndScore = gameManager.Score;
                CompleteAndAdvance(RunTerminationReason.Death, false);
            }
        }

        void CompleteAndAdvance(RunTerminationReason reason, bool incomplete)
        {
            FinishCurrentRun(reason, incomplete);

            if (mode == SimulationRunMode.LiveSpectator)
            {
                // Recording and analytics are already closed. Only the next run waits.
                if (reason == RunTerminationReason.Death && gameManager.IsDeathCinematicActive)
                    waitingForSpectatorCinematic = true;
                else AdvanceSpectator(reason);
                return;
            }

            if (mode == SimulationRunMode.InputReplay)
            {
                mode = SimulationRunMode.Idle;
                replay.Stop();
                RestoreAllGlobalState();
                return;
            }

            if (mode == SimulationRunMode.BatchExperiment)
            {
                if (stopAfterCurrentRun || queuedTasks.Count == 0)
                    FinishBatch();
                else
                    StartTask(queuedTasks.Dequeue());
            }
        }

        void AdvanceSpectator(RunTerminationReason reason)
        {
            if (autoRestartSpectator && reason == RunTerminationReason.Death)
            {
                currentTask.proceduralSeed = currentTask.proceduralSeed == 0 ? 0 : currentTask.proceduralSeed + 1;
                StartTaskInternal(currentTask, false);
            }
            else
            {
                mode = SimulationRunMode.Idle;
                RestoreAllGlobalState();
            }
        }

        ClimbRunSummary FinishCurrentRun(RunTerminationReason reason, bool incomplete)
        {
            hasActiveRun = false;
            hasPendingStop = false;
            if (mode == SimulationRunMode.LiveSpectator && !incomplete)
                ClimbGhostController.Instance?.NotifyExternalRunFinished(reason.ToString());
            bool saveRec = currentTask.recordingDetail >= RecordingDetailMode.FailureRecording && MaxRetainedRecordings > 0;
            var summary = analytics.FinalizeRun(reason, incomplete, saveRec);
            if (saveRec)
            {
                var rec = recorder.FinalizeRecording(sessionData.metadata, summary, analytics.FailureClassifier, agent);
                while (retainedRecordings.Count >= MaxRetainedRecordings) retainedRecordings.RemoveAt(0);
                retainedRecordings.Add(rec);
            }
            RunCompleted?.Invoke(summary);
            return summary;
        }

        void FinishBatch()
        {
            mode = SimulationRunMode.Idle;
            RestoreAllGlobalState();
            BatchCompleted?.Invoke(sessionData);
        }

        public void StopSession()
        {
            waitingForSpectatorCinematic = false;
            if (hasActiveRun)
                FinishCurrentRun(RunTerminationReason.Cancelled, true);
            queuedTasks.Clear();
            replay.Stop();
            mode = SimulationRunMode.Idle;
            RestoreAllGlobalState();
        }
    }
}
