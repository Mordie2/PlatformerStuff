using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TreeClimb
{
    public enum PlatformerRunState { NotStarted, Playing, GameOver }

    public enum ClimbDeathOrigin { Unknown, Fall, StaticEnemy, MovingEnemy, ShootingEnemy, Projectile }

    /// <summary>
    /// Coordinates TreeClimb run lifecycle, score progression, GameplayProfile binding,
    /// practice-mode protection, death presentation handoff, and HUD updates.
    /// Executes at order -100 so height scoring, freeze timers, and platform generation
    /// advance before PlayerController and enemies on each FixedUpdate step.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "TreeClimb", "Assembly-CSharp")]
    public class GameManager : MonoBehaviour
    {
        // --- Serialized Configuration ---

        public PlayerController player;
        public Camera viewCamera;
        public PlatformGenerator platformGenerator;
        [Tooltip("Gameplay tuning for the next run. Unassigned scenes use their component settings.")]
        public GameplayProfile gameplayProfile;
        public EnemyDeathCinematic deathCinematic = new EnemyDeathCinematic();
        [SerializeField] TreeClimbUI interfaceView;

        public Text heightLabel;
        public Text finalHeightLabel;
        public GameObject gameOverPanel;
        public GameObject startPanel;
        public GameObject playingPanel;
        public GameObject touchControls;
        public GameObject calibrateButton;
        public Text controlModeLabel;

        [Header("Pause and debug UI")]
        public GameObject pausePanel;
        public GameObject debugControlsPanel;
        public GameObject debugToggleButton;
        public Text debugToggleLabel;
        public bool showDebugControls = true;
        public bool hideDebugControlsInReleaseBuilds;

        [Tooltip("Game Over after falling this far below the highest world Y reached this run.")]
        [Min(1f)] public float deathFallDistance = 10f;
        [Min(0.01f)] public float scoreScale = 100f;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [Header("Debug Rocket Skip")]
        public bool enableDebugSkip = true;
        [Min(1)] public int skipScoreAmount = 10000;
        [Min(.1f)] public float skipDuration = 2.5f;
#endif

        [Header("End-of-run rewards")]
        public PlatformerCollectibleRewards collectibleRewards = new PlatformerCollectibleRewards();

        // --- Events ---

        public event Action<PlatformerRunResult> RunFinished;
        public event Action RunStarted;
        public event Action<ClimbDeathOrigin, Vector2> DeathOccurred;
        public event Action ExitRequested;
        public event Action<ClimbDeathOrigin, Vector2> DeathCinematicStarted;
        public event Action<Vector2> EnemyFocusReached;
        public event Action DeathCinematicCompleted;

        // --- Public & Internal Properties ---

        public GameplayProfile RunProfile { get; private set; }
        public PlatformerRunState State { get; private set; }
        public bool IsGameOver => State == PlatformerRunState.GameOver;
        public bool IsPaused { get; private set; }
        public bool IsPractice => practiceRun;
        public bool IsDeathCinematicActive => deathCinematic.Active;
        public bool DebugControlsAvailable => showDebugControls &&
            (Application.isEditor || Debug.isDebugBuild);

        public float MaximumHeight { get; private set; }
        public int HeightScore { get; private set; }
        public int EnemyBonusScore { get; private set; }
        public int Score => (int)Math.Min(int.MaxValue, (long)HeightScore + EnemyBonusScore);
        public Vector2 StartingPosition => startingPosition;
        public PlatformerRunResult? LastResult { get; private set; }
        public ClimbDeathOrigin LastDeathOrigin { get; private set; }
        public Vector2 LastDeathHazardPosition { get; private set; }
        public ClimbDeathContext LastDeathContext { get; private set; }

        internal IClimbSimulationHook SimulationHook { get; set; }
        internal IClimbDebugUIContributor DebugControls { get; set; }
        internal static event Action<GameManager> ManagerInitialized;
        [SerializeField, HideInInspector] internal Toggle diagnosticToggle;
        [SerializeField, HideInInspector] internal Text diagnosticLabel;
        public bool ExternalProgression { get; private set; }
        internal string DisplayTitle { get; private set; }
        TreeClimbSession session;
        string treeId;
        IClimbCollectibleProvider provider;
        Guid runId;
        bool resultDispatchedForCurrentRun = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearSubscribers()
        {
            ManagerInitialized = null;
        }

        internal ClimbScores Scores { get; private set; }
        internal bool PersonalBest { get; private set; }
        internal GameObject ResultsPanel => interfaceView != null ? interfaceView.results : gameOverPanel;

        // --- Runtime State ---

        readonly PlatformerGameplaySettings hostOverrides = new PlatformerGameplaySettings();
        GameplayProfile initialTuning;
        GameplayProfile externalRunProfile;
        bool externalProfileIsPractice;
        Vector2 startingPosition;
        CameraController cameraController;
        Text spawnStatus;
        int? externalSeedOverride;
        bool initialized;
        bool practiceRun;
        bool forcedPracticeRun;
        bool debugExpanded;
        bool resultsPresentedRaised;
#if UNITY_EDITOR
        GameplayProfile previewTuning;
#endif

        // Unity lifecycle

        void Awake()
        {
            Initialize();
        }

        void OnEnable()
        {
            if (initialized && IsGameOver)
            {
                RefreshUI();
            }
        }

        void OnDisable()
        {
            RestoreDeathPresentation();
        }

        void OnDestroy()
        {
            deathCinematic.Dispose();
            session?.Dispose();
            provider = null;

            if (RunProfile != null)
            {
                Destroy(RunProfile);
            }

            if (initialTuning != null)
            {
                Destroy(initialTuning);
            }

            if (externalRunProfile != null)
            {
                Destroy(externalRunProfile);
            }

#if UNITY_EDITOR
            if (previewTuning != null)
            {
                Destroy(previewTuning);
            }
#endif
        }

        // Runs before enemies and shooters so every affected enemy thaws on the same step,
        // and drives score/generation/fall-check deterministically across 1x..8x timeScale.
        void FixedUpdate()
        {
            if (State != PlatformerRunState.Playing || IsPaused)
            {
                return;
            }

            UpdateHeightScore();
            platformGenerator.TickFreeze();
            platformGenerator.StepGenerationAndCleanup();

            float fallDistance = player.HighestY - player.Body.position.y;

            if (fallDistance > deathFallDistance)
            {
                GameOver(ClimbDeathOrigin.Fall, player.Body.position);
            }
        }

        void Update()
        {
            // Pause / resume shortcut

            bool escapePressed =
                State == PlatformerRunState.Playing &&
                Keyboard.current != null &&
                Keyboard.current.escapeKey.wasPressedThisFrame;

            if (escapePressed)
            {
                if (IsPaused && debugExpanded)
                {
                    ToggleDebugControls();
                }
                else if (IsPaused)
                {
                    ResumeRun();
                }
                else
                {
                    PauseRun();
                }
            }

            if (IsPaused)
            {
                return;
            }


            // Game over quick restart

            if (State == PlatformerRunState.GameOver)
            {
                bool restartPressed =
                    !IsDeathCinematicActive &&
                    Keyboard.current != null &&
                    Keyboard.current.rKey.wasPressedThisFrame;

                if (restartPressed)
                {
                    RestartRun();
                }

                return;
            }

            if (State != PlatformerRunState.Playing)
            {
                return;
            }


            // Debug rocket skip shortcut

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame)
            {
                ActivateDebugSkip();
            }
#endif


            // Live score display

            if (interfaceView != null)
            {
                interfaceView.SetScore(Score);
            }
            else
            {
                heightLabel.text = "Score: " + Score;
            }
        }

        void LateUpdate()
        {
            if (!IsDeathCinematicActive)
            {
                return;
            }

            bool wasFocusReached = deathCinematic.FocusReached;
            ClimbFeedback activeFeedback = player != null ? player.Feedback : null;
            bool cinematicFinished = deathCinematic.Advance(cameraController, activeFeedback);

            if (!wasFocusReached && deathCinematic.FocusReached)
            {
                EnemyFocusReached?.Invoke(deathCinematic.FocusPoint);
            }

            if (cinematicFinished && IsDeathCinematicActive)
            {
                deathCinematic.Finish();
                RefreshUI();

                if (!resultsPresentedRaised)
                {
                    resultsPresentedRaised = true;
                    ClimbAudioEvents.RaiseDeathResultsPresented(LastDeathContext);
                }

                DeathCinematicCompleted?.Invoke();
            }
        }


        // Public run control and configuration

        public void StartRun()
        {
            Initialize();

            if (State == PlatformerRunState.Playing)
            {
                return;
            }

            BeginRun();
        }

        public void RestartRun()
        {
            Initialize();
            BeginRun();
        }

        public void QuitRun()
        {
            Initialize();
            RestoreDeathPresentation();
            ClimbAudioEvents.RaiseRunLifecycleReset();

            IsPaused = false;
            debugExpanded = false;

            player.ResetRun(startingPosition, false);
            platformGenerator.ClearRun();

            if (interfaceView != null)
            {
                platformGenerator.ShowStartLayout(true);
            }

            cameraController.ResetRun();


            // Reset run state and diagnostics

            State = PlatformerRunState.NotStarted;
            HeightScore = 0;
            EnemyBonusScore = 0;
            MaximumHeight = 0f;
            LastDeathOrigin = ClimbDeathOrigin.Unknown;
            LastDeathHazardPosition = Vector2.zero;
            LastDeathContext = default;
            resultsPresentedRaised = false;
            LastResult = null;

            RefreshUI();

            // Always provide a standalone start-screen fallback; the host may unload afterward.
            ExitRequested?.Invoke();
        }

        public void PauseRun()
        {
            if (State != PlatformerRunState.Playing || IsPaused)
            {
                return;
            }

            IsPaused = true;
            debugExpanded = false;

            player.SetPaused(true);
            platformGenerator.SetRunning(false);
            ClimbAudioEvents.RaisePauseStateChanged(true);

            RefreshUI();
        }

        public void ResumeRun()
        {
            if (!IsPaused)
            {
                return;
            }

            IsPaused = false;
            debugExpanded = false;

            player.SetPaused(false);
            platformGenerator.SetRunning(State == PlatformerRunState.Playing);
            ClimbAudioEvents.RaisePauseStateChanged(false);

            RefreshUI();
        }

        // Fall death and lethal enemy contact share this single guarded transition.
        public void GameOver()
        {
            Vector2 playerPosition =
                player != null && player.Body != null
                    ? player.Body.position
                    : Vector2.zero;

            GameOver(ClimbDeathOrigin.Unknown, playerPosition);
        }

        internal void GameOver(
            ClimbDeathOrigin origin,
            Vector2 hazardPosition,
            PlatformEnemy enemy = null,
            EnemyProjectile shot = null)
        {
            if (State != PlatformerRunState.Playing || IsPaused)
            {
                return;
            }

            UpdateHeightScore();

            State = PlatformerRunState.GameOver;
            LastDeathOrigin = origin;
            LastDeathHazardPosition = hazardPosition;


            // Capture authoritative death context before despawning projectiles or stopping encounters

            bool shooterVisible =
                enemy != null &&
                EnemyDeathCinematic.InView(viewCamera, enemy.transform.position);

            bool hasRecentKnockback =
                origin == ClimbDeathOrigin.Fall &&
                player != null &&
                player.HasUnrecoveredKnockback &&
                (Time.fixedTime - player.LastKnockbackTime) <= 2.2f;

            bool hasRecentBreakable =
                origin == ClimbDeathOrigin.Fall &&
                player != null &&
                player.LastBouncedWasBreakable &&
                (Time.fixedTime - player.LastBouncedBreakableTime) <= 2.6f;

            Vector2 playerPosition =
                player != null && player.Body != null
                    ? player.Body.position
                    : hazardPosition;

            Vector2 knockbackPosition =
                player != null ? player.LastKnockbackPos : Vector2.zero;

            Vector2 breakablePosition =
                player != null ? player.LastBouncedBreakablePos : Vector2.zero;

            LastDeathContext = ClimbDeathContext.Capture(
                origin,
                hazardPosition,
                playerPosition,
                Score,
                MaximumHeight,
                enemy,
                shot,
                shooterVisible,
                hasRecentKnockback,
                knockbackPosition,
                hasRecentBreakable,
                breakablePosition
            );


            // Determine presentation eligibility and halt active gameplay

            bool isReplaying =
                SimulationHook?.IsReplayActive == true;

            bool isAutomatedRun =
                forcedPracticeRun ||
                player.ExternalInputSource != null;

            bool isLiveSpectator =
                SimulationHook?.IsInteractiveSpectator == true;

            bool isHeadless =
                Application.isBatchMode ||
                SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;

            bool canPlayCinematic =
                !isReplaying &&
                isActiveAndEnabled &&
                deathCinematic.CanPresent(origin, isAutomatedRun, isLiveSpectator, isHeadless);

            if (canPlayCinematic)
            {
                deathCinematic.Begin(this, cameraController, LastDeathContext, enemy, shot);
            }

            if (shot != null)
            {
                shot.Despawn();
            }

            player.Stop();

            bool canPlayImpactFeedback =
                (!isAutomatedRun || isLiveSpectator) &&
                (!isHeadless || deathCinematic.forcePresentInHeadlessForTest) &&
                !deathCinematic.reducedMotion;

            if (canPlayImpactFeedback)
            {
                player.Feedback?.PlayDeathImpact(
                    LastDeathContext,
                    false,
                    deathCinematic.playEnemyParticles,
                    deathCinematic.playFallParticles
                );

                float shakeAmount = canPlayCinematic ? deathCinematic.shakeIntensity : 1f;
                player.Feedback?.Shake(shakeAmount);
            }

            platformGenerator.EndEncounters();


            // Record run rewards, score, and notifications

            int xp;

            if (practiceRun)
            {
                xp = 0;
            }
            else if (RunProfile != null)
            {
                xp = RunProfile.XpAtScore(Score);
            }
            else
            {
                xp = CalculateXp(Score);
            }

            string reward = null;
            bool discovery = false;
            ClimbCollectible selected = null;
            if (!practiceRun && collectibleRewards != null)
            {
                if (!ExternalProgression)
                {
                    reward = collectibleRewards.FinishRun(Score);
                    discovery = reward != null;
                }
                else if (provider != null && !string.IsNullOrWhiteSpace(treeId))
                {
                    try
                    {
                        selected = collectibleRewards.EvaluateExternal(Score, provider.GetPool(treeId), out discovery);
                        reward = selected?.Id;
                    }
                    catch (Exception error)
                    {
                        Debug.LogException(error, this);
                    }
                }
            }

            var result = new PlatformerRunResult(runId, Score, MaximumHeight, xp, practiceRun,
                LastDeathContext.reason, treeId, reward, discovery, selected?.DisplayName, selected?.Icon);

            PersonalBest = !practiceRun && Scores.Record(Score);
            LastResult = result;
            resultsPresentedRaised = false;

            ClimbAudioEvents.RaisePlayerDeath(Score, MaximumHeight);
            DeathOccurred?.Invoke(origin, hazardPosition);

            RefreshUI();

            if (result.RunInstanceId != runId || State != PlatformerRunState.GameOver)
            {
                return;
            }

            if (!resultDispatchedForCurrentRun && (!result.IsPractice || ExternalProgression))
            {
                resultDispatchedForCurrentRun = true;
                RunFinished?.Invoke(result);
            }

            if (result.RunInstanceId != runId || State != PlatformerRunState.GameOver)
            {
                return;
            }


            // Notify death presentation events

            if (IsDeathCinematicActive)
            {
                DeathCinematicStarted?.Invoke(origin, deathCinematic.FocusPoint);
                ClimbAudioEvents.RaiseDeathImpact(LastDeathContext);
            }
            else if (ResultsPanel != null && ResultsPanel.activeSelf && !resultsPresentedRaised)
            {
                resultsPresentedRaised = true;
                ClimbAudioEvents.RaiseDeathResultsPresented(LastDeathContext);
            }
        }

        // Apply before starting; never change the main game's progression or save data.
        public void Configure(PlatformerGameplaySettings settings)
        {
            Initialize();

            if (State == PlatformerRunState.Playing)
            {
                throw new InvalidOperationException("Configure before starting a run.");
            }

            if (settings == null)
            {
                return;
            }

            hostOverrides.MoveSpeed = settings.MoveSpeed ?? hostOverrides.MoveSpeed;
            hostOverrides.WindStrength = settings.WindStrength ?? hostOverrides.WindStrength;
            hostOverrides.BounceStrength = settings.BounceStrength ?? hostOverrides.BounceStrength;
            hostOverrides.MinimumPlatformSpacing = settings.MinimumPlatformSpacing ?? hostOverrides.MinimumPlatformSpacing;
            hostOverrides.MaximumPlatformSpacing = settings.MaximumPlatformSpacing ?? hostOverrides.MaximumPlatformSpacing;
            hostOverrides.EnemySpawnChance = settings.EnemySpawnChance ?? hostOverrides.EnemySpawnChance;
            hostOverrides.PowerupSpawnChance = settings.PowerupSpawnChance ?? hostOverrides.PowerupSpawnChance;
            hostOverrides.ScreenWrapping = settings.ScreenWrapping ?? hostOverrides.ScreenWrapping;
            hostOverrides.ControlMode = settings.ControlMode ?? hostOverrides.ControlMode;

            ApplyOverrides(settings);
        }

        public static int CalculateXp(int score)
        {
            if (score < 500)
            {
                return 5;
            }

            if (score < 1000)
            {
                return 10;
            }

            if (score < 2000)
            {
                return 15;
            }

            if (score < 3000)
            {
                return 20;
            }

            return 30;
        }

        public void UseKeyboard() => SetControlMode(PlatformerControlMode.Keyboard);
        public void UseDeviceTilt() => SetControlMode(PlatformerControlMode.DeviceTilt);
        public void UseTouchButtons() => SetControlMode(PlatformerControlMode.TouchButtons);
        public void CalibrateTilt() => player.CalibrateTilt();

        public void SetControlMode(PlatformerControlMode mode)
        {
            player.SetControlMode(mode);
            RefreshUI();
        }


        // Practice, automated run, and debug hooks

        internal void MarkPractice()
        {
            practiceRun = true;
        }

        public void SetForcedPractice(bool forced)
        {
            forcedPracticeRun = forced;

            if (forced)
            {
                practiceRun = true;
            }
            else
            {
                externalSeedOverride = null;
            }
        }

        public void SetExternalRunProfile(GameplayProfile profile, int? seedOverride = null)
        {
            SetExternalRunProfile(profile, seedOverride, true);
        }

        void SetExternalRunProfile(GameplayProfile profile, int? seedOverride, bool practice)
        {
            if (externalRunProfile != null)
            {
                Destroy(externalRunProfile);
            }

            externalRunProfile = null;
            externalProfileIsPractice = practice && profile != null;
            externalSeedOverride = seedOverride;

            if (profile != null)
            {
                externalRunProfile = Instantiate(profile);
                externalRunProfile.hideFlags = HideFlags.HideAndDontSave;

                if (seedOverride.HasValue)
                {
                    externalRunProfile.advanced.seed = seedOverride.Value;
                }

                if (practice)
                {
                    SetForcedPractice(true);
                }
            }
        }

        internal void AwardEnemyBonus(int points)
        {
            if (State != PlatformerRunState.Playing || IsPaused || points <= 0)
            {
                return;
            }

            EnemyBonusScore = (int)Math.Min(int.MaxValue, (long)EnemyBonusScore + points);

            if (interfaceView != null)
            {
                interfaceView.SetScore(Score);
            }
            else
            {
                heightLabel.text = "Score: " + Score;
            }
        }

        public void ToggleDebugControls()
        {
            if (!IsPaused || !DebugControlsAvailable)
            {
                return;
            }

            debugExpanded = !debugExpanded;

            if (debugExpanded && interfaceView == null)
            {
                if (spawnStatus == null)
                {
                    CreateSpawnControls();
                }

                bool freezeActive = platformGenerator.FreezeRemaining > 0f;

                if (freezeActive)
                {
                    spawnStatus.text =
                        $"Freeze active   {platformGenerator.FreezeRemaining:F1} s remaining   {platformGenerator.FrozenEnemyCount} frozen";
                }
                else
                {
                    spawnStatus.text = "Freeze inactive";
                }
            }

            RefreshUI();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public void SetDesignerDifficulty(bool active, int score)
        {
            platformGenerator.overrideEnemyDifficultyScore = active;
            platformGenerator.enemyDebugDifficultyScore = Mathf.Max(0, score);

            if (active)
            {
                MarkPractice();
            }
        }

        public void ActivateDebugSkip()
        {
            if (!enableDebugSkip || State != PlatformerRunState.Playing || IsPaused || !player.IsAlive)
            {
                return;
            }

            MarkPractice();

            float startY = startingPosition.y + MaximumHeight;
            float skipHeight = Mathf.Max(1, skipScoreAmount) / Mathf.Max(.01f, scoreScale);
            float duration = Mathf.Max(.1f, skipDuration);

            player.StartDebugSkip(startY, skipHeight, duration, platformGenerator);
        }
#endif

#if UNITY_EDITOR
        public void RestartPreview(GameplayProfile settings)
        {
            if (previewTuning != null)
            {
                Destroy(previewTuning);
            }

            previewTuning = Instantiate(settings);
            previewTuning.hideFlags = HideFlags.HideAndDontSave;

            RestartRun();
        }

        public void RestartAssigned()
        {
            if (previewTuning != null)
            {
                Destroy(previewTuning);
            }

            previewTuning = null;

            RestartRun();
        }
#endif


        // Internal implementation

        void Initialize()
        {
            if (initialized)
            {
                return;
            }

            initialized = true;

            var request = TreeClimbSession.Consume();
            ExternalProgression = request.ExternalProgression;
            treeId = request.TreeId;
            provider = request.Collectibles;
            DisplayTitle = request.Experience != null ? request.Experience.displayTitle : null;
            if (!TryGetComponent<TreeClimbGlobalStateScope>(out var scope))
            {
                scope = gameObject.AddComponent<TreeClimbGlobalStateScope>();
            }
            scope.Enter(request);

            Scores = new ClimbScores(!ExternalProgression, request.PreviousScores);
            ManagerInitialized?.Invoke(this);

            if (interfaceView != null)
            {
                interfaceView.Bind(this);
            }

            startingPosition = player.transform.position;
            cameraController = viewCamera.GetComponent<CameraController>();
            cameraController.CaptureStart();

            player.Feedback = GetComponent<ClimbFeedback>();
            platformGenerator.gameManager = this;
            platformGenerator.Initialize();

            if (interfaceView != null)
            {
                platformGenerator.ShowStartLayout(true);
            }

            player.ResetRun(startingPosition, false);
            State = PlatformerRunState.NotStarted;

            // Editor defaults remain keyboard; standalone Android starts with tilt.
            if (Application.isMobilePlatform)
            {
                player.SetControlMode(PlatformerControlMode.DeviceTilt);
            }

            var experience = request.Experience;
            if (experience != null)
            {
                if (experience.gameplayProfile != null)
                {
                    SetExternalRunProfile(experience.gameplayProfile, null, false);
                }

                foreach (var root in gameObject.scene.GetRootGameObjects())
                {
                    var scenery = root.GetComponentInChildren<ClimbEnvironment>(true);
                    if (scenery != null && experience.sceneryProfile != null)
                    {
                        scenery.ApplyProfile(experience.sceneryProfile);
                    }

                    var audio = root.GetComponentInChildren<ClimbAudioController>(true);
                    if (audio != null && experience.audioProfile != null)
                    {
                        audio.ApplyProfile(experience.audioProfile);
                    }
                }

                Configure(new PlatformerGameplaySettings
                {
                    WindStrength = experience.overrideWind ? experience.windStrength : null,
                    ControlMode = experience.overrideControls ? experience.controlMode : null
                });
            }

            Configure(request.GameplayOverrides);
            RefreshUI();
            session = new TreeClimbSession(this);
        }

        void Start()
        {
            session?.Ready();
        }

        void BeginRun()
        {
            runId = Guid.NewGuid();
            resultDispatchedForCurrentRun = false;
            RestoreDeathPresentation();
            ClimbAudioEvents.RaiseRunLifecycleReset();
            ResolveTuning();

            IsPaused = false;
            debugExpanded = false;
            State = PlatformerRunState.Playing;

            MaximumHeight = 0f;
            HeightScore = 0;
            EnemyBonusScore = 0;
            LastDeathOrigin = ClimbDeathOrigin.Unknown;
            LastDeathHazardPosition = Vector2.zero;
            LastDeathContext = default;
            resultsPresentedRaised = false;
            LastResult = null;

            player.ResetRun(startingPosition, true);
            cameraController.ResetRun();

            if (interfaceView != null)
            {
                platformGenerator.ShowStartLayout(false);
            }

            platformGenerator.ResetRun();
            Physics2D.SyncTransforms();

            RefreshUI();
            RunStarted?.Invoke();
        }

        void ResolveTuning()
        {
            GameplayProfile sourceProfile =
                externalRunProfile != null ? externalRunProfile : gameplayProfile;

            // Practice flags accumulate with |= so debug/preview/agent runs can never leak XP or highscores.
            practiceRun = forcedPracticeRun || externalProfileIsPractice;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            practiceRun |=
                platformGenerator.overrideEnemyDifficultyScore ||
                platformGenerator.HasPatternDebugOverrides;
#endif

#if UNITY_EDITOR
            if (previewTuning != null)
            {
                sourceProfile = previewTuning;
                practiceRun = true;
            }
#endif

            if (sourceProfile != null && initialTuning == null)
            {
                initialTuning = ScriptableObject.CreateInstance<GameplayProfile>();
                initialTuning.hideFlags = HideFlags.HideAndDontSave;
                initialTuning.CaptureComponents(this, true);
            }

            if (sourceProfile == null)
            {
                sourceProfile = initialTuning;
            }

            if (RunProfile != null)
            {
                Destroy(RunProfile);
            }

            // Clone the active profile so runtime overrides never mutate serialized ScriptableObject assets.
            RunProfile = sourceProfile != null ? Instantiate(sourceProfile) : null;

            if (RunProfile != null)
            {
                RunProfile.hideFlags = HideFlags.HideAndDontSave;
                RunProfile.Apply(this, cameraController);

                bool experimentalAssistEnabled =
                    RunProfile.patterns != null &&
                    RunProfile.patterns.enableExperimentalSkillAssist;

                practiceRun |= RunProfile.rewards.practice || experimentalAssistEnabled;

                if (!RunProfile.player.keepCurrentControls)
                {
                    player.SetControlMode(RunProfile.player.controlMode);
                }
            }

            ApplyOverrides(hostOverrides);

            if (externalSeedOverride.HasValue)
            {
                platformGenerator.seed = externalSeedOverride.Value;
            }
        }

        void UpdateHeightScore()
        {
            float previousMaximum = MaximumHeight;
            float currentHeight = Mathf.Max(0f, player.Body.position.y - startingPosition.y);

            MaximumHeight = Mathf.Max(
                MaximumHeight,
                player.HighestY - startingPosition.y,
                currentHeight
            );

            // Camera look-ahead keeps the player below the upper quarter in this prototype.
            // Use rising world height so following downward never blocks or creates score.
            bool reachedNewPeakWhileRising =
                player.Body.linearVelocity.y > 0f &&
                currentHeight > previousMaximum;

            if (reachedNewPeakWhileRising)
            {
                HeightScore = Mathf.Max(HeightScore, Mathf.FloorToInt(currentHeight * scoreScale));
            }
        }

        void RestoreDeathPresentation()
        {
            bool interrupted = IsDeathCinematicActive;

            deathCinematic.Restore(cameraController);

            if (player != null)
            {
                player.Feedback?.ClearDeathEffects();
            }

            if (interrupted)
            {
                DeathCinematicCompleted?.Invoke();
            }
        }

        void RefreshUI()
        {
            if (interfaceView != null)
            {
                interfaceView.Refresh(debugExpanded);
                return;
            }


            // Game state panels

            bool showStartPanel = State == PlatformerRunState.NotStarted;
            bool showPlayingPanel = State == PlatformerRunState.Playing;
            bool showGameOverPanel = IsGameOver && !IsDeathCinematicActive;
            bool showPausePanel = State == PlatformerRunState.Playing && IsPaused;

            startPanel.SetActive(showStartPanel);
            playingPanel.SetActive(showPlayingPanel);
            gameOverPanel.SetActive(showGameOverPanel);
            pausePanel.SetActive(showPausePanel);


            // Debug controls

            bool showDebugPanel = IsPaused && debugExpanded && DebugControlsAvailable;
            string debugPrefix = debugExpanded ? "[-] " : "[+] ";

            debugToggleButton.SetActive(DebugControlsAvailable);
            debugControlsPanel.SetActive(showDebugPanel);
            debugToggleLabel.text = debugPrefix + "Debug Controls";


            // Player input controls

            bool showTouchControls =
                State == PlatformerRunState.Playing &&
                !IsPaused &&
                player.controlMode == PlatformerControlMode.TouchButtons;

            bool showCalibrateButton =
                player.controlMode == PlatformerControlMode.DeviceTilt;

            touchControls.SetActive(showTouchControls);
            calibrateButton.SetActive(showCalibrateButton);


            // Score and control mode labels

            heightLabel.text = "Score: " + Score;

            string controlModeDescription;

            if (player.controlMode == PlatformerControlMode.Keyboard)
            {
                controlModeDescription = "Keyboard";
            }
            else if (player.controlMode == PlatformerControlMode.TouchButtons)
            {
                controlModeDescription = "Touch buttons";
            }
            else if (player.TiltAvailable)
            {
                controlModeDescription = "Device tilt";
            }
            else
            {
                controlModeDescription = "Tilt unavailable - choose Touch";
            }

            controlModeLabel.text = "Controls: " + controlModeDescription;


            // Final game over results

            if (LastResult.HasValue)
            {
                PlatformerRunResult result = LastResult.Value;
                string headline = LastDeathContext.headline;
                string summaryText;

                if (string.IsNullOrEmpty(headline))
                {
                    summaryText =
                        "GAME OVER\n\nScore: " + result.FinalScore +
                        "\nXP earned: " + result.XpReward;
                }
                else
                {
                    summaryText =
                        "GAME OVER\n" + headline +
                        "\n\nScore: " + result.FinalScore +
                        "\nXP earned: " + result.XpReward;
                }

                if (result.CollectibleReward != null)
                {
                    summaryText +=
                        "\n<size=26>Collectible discovered: " + result.CollectibleReward + "</size>";
                }

                finalHeightLabel.text = summaryText;
            }
        }

        void CreateSpawnControls()
        {
            Button template = calibrateButton.GetComponent<Button>();

            AddSpawnButton(template, 0, "Spring", ClimbPowerup.Spring, default);
            AddSpawnButton(template, 1, "Freeze", ClimbPowerup.Freeze, default);
            AddSpawnButton(template, 2, "Rocket", ClimbPowerup.Rocket, default);
            AddSpawnButton(template, 3, "Static enemy", null, PlatformEnemyType.Static);
            AddSpawnButton(template, 4, "Moving enemy", null, PlatformEnemyType.Moving);
            AddSpawnButton(template, 5, "Shooter", null, PlatformEnemyType.Shooting);

            spawnStatus = Instantiate(controlModeLabel, debugControlsPanel.transform);
            spawnStatus.name = "Spawn feedback";
            spawnStatus.rectTransform.anchoredPosition = new Vector2(0f, -269f);
            spawnStatus.fontSize = 22;
        }

        void AddSpawnButton(Button template, int index, string label, ClimbPowerup? pickup, PlatformEnemyType enemy)
        {
            Button button = Instantiate(template, debugControlsPanel.transform);
            button.name = "Spawn " + label;

            RectTransform rect = (RectTransform)button.transform;
            rect.anchoredPosition = new Vector2((index % 3 - 1) * 218f, -145f - index / 3 * 62f);
            rect.sizeDelta = new Vector2(205f, 54f);

            button.GetComponentInChildren<Text>(true).text = label;
            button.onClick = new Button.ButtonClickedEvent();

            button.onClick.AddListener(() =>
            {
                bool placed = platformGenerator.DebugSpawn(pickup, enemy);

                if (placed)
                {
                    MarkPractice();
                }

                spawnStatus.text = placed
                    ? label + " spawned above you"
                    : "No free branch nearby. Climb a little higher.";
            });

            button.gameObject.SetActive(true);
        }

        void ApplyOverrides(PlatformerGameplaySettings settings)
        {
            if (settings.MoveSpeed.HasValue)
            {
                player.moveSpeed = Mathf.Max(0.1f, settings.MoveSpeed.Value);
            }

            if (settings.WindStrength.HasValue)
            {
                player.windStrength = settings.WindStrength.Value;
            }

            if (settings.BounceStrength.HasValue)
            {
                player.bounceSpeed = Mathf.Max(0.1f, settings.BounceStrength.Value);
            }

            if (settings.MinimumPlatformSpacing.HasValue)
            {
                platformGenerator.minimumVerticalSpacing = Mathf.Max(0.1f, settings.MinimumPlatformSpacing.Value);
            }

            if (settings.MaximumPlatformSpacing.HasValue)
            {
                platformGenerator.maximumVerticalSpacing = Mathf.Max(0.1f, settings.MaximumPlatformSpacing.Value);
            }

            if (settings.EnemySpawnChance.HasValue)
            {
                platformGenerator.SetEnemySpawnChance(settings.EnemySpawnChance.Value);
            }

            if (settings.PowerupSpawnChance.HasValue)
            {
                platformGenerator.powerupSpawnChance = Mathf.Clamp01(settings.PowerupSpawnChance.Value);
            }

            if (RunProfile != null)
            {
                foreach (GameplayStage stage in RunProfile.stages)
                {
                    if (stage == null)
                    {
                        continue;
                    }

                    bool hasStagePickups =
                        settings.PowerupSpawnChance.HasValue &&
                        GameplayStage.Total(stage.Pickups(RunProfile)) > 0;

                    if (hasStagePickups)
                    {
                        stage.pickupChance = Mathf.Clamp01(settings.PowerupSpawnChance.Value);
                    }
                }
            }

            if (settings.ScreenWrapping.HasValue)
            {
                player.screenWrapping = settings.ScreenWrapping.Value;
            }

            if (settings.ControlMode.HasValue)
            {
                SetControlMode(settings.ControlMode.Value);
            }
        }
    }
}
