using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TreeClimb
{
    public enum PlatformerRunState { NotStarted, Playing, GameOver }

    public enum ClimbDeathOrigin { Unknown, Fall, StaticEnemy, MovingEnemy, ShootingEnemy, Projectile }

    [DefaultExecutionOrder(-100)]
    public class GameManager : MonoBehaviour
    {
        public PlayerController player;
        public Camera viewCamera;
        public PlatformGenerator platformGenerator;
        [Tooltip("Gameplay tuning for the next run. Unassigned scenes use their component settings.")]
        public GameplayProfile gameplayProfile;
        public EnemyDeathCinematic deathCinematic = new EnemyDeathCinematic();
        public bool IsDeathCinematicActive => deathCinematic.Active;
        internal ClimbSimulationRunner SimulationRunner { get; set; }
        public event Action<ClimbDeathOrigin, Vector2> DeathCinematicStarted;
        public event Action<Vector2> EnemyFocusReached;
        public event Action DeathCinematicCompleted;
        public GameplayProfile RunProfile { get; private set; }
        GameplayProfile initialTuning;
        GameplayProfile externalRunProfile;
        readonly PlatformerGameplaySettings hostOverrides = new PlatformerGameplaySettings();
        bool practiceRun;
        bool forcedPracticeRun;
        int? externalSeedOverride;
        public bool IsPractice => practiceRun;
        public ClimbDeathOrigin LastDeathOrigin { get; private set; }
        public Vector2 LastDeathHazardPosition { get; private set; }
        public ClimbDeathContext LastDeathContext { get; private set; }
        bool resultsPresentedRaised;
        public Vector2 StartingPosition => startingPosition;
        internal ClimbScores Scores { get; private set; }
        internal bool PersonalBest { get; private set; }
        [SerializeField] TreeClimbUI interfaceView;
        internal GameObject ResultsPanel => interfaceView != null ? interfaceView.results : gameOverPanel;
#if UNITY_EDITOR
        GameplayProfile previewTuning;
#endif
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public void SetDesignerDifficulty(bool active, int score)
        {
            platformGenerator.overrideEnemyDifficultyScore = active;
            platformGenerator.enemyDebugDifficultyScore = Mathf.Max(0, score);
            if (active) MarkPractice();
        }
#endif
#if UNITY_EDITOR
        public void RestartPreview(GameplayProfile settings)
        {
            if (previewTuning != null) Destroy(previewTuning);
            previewTuning = Instantiate(settings);
            previewTuning.hideFlags = HideFlags.HideAndDontSave;
            RestartRun();
        }
        public void RestartAssigned()
        {
            if (previewTuning != null) Destroy(previewTuning);
            previewTuning = null;
            RestartRun();
        }
#endif
        internal void MarkPractice() => practiceRun = true;
        public void SetForcedPractice(bool forced)
        {
            forcedPracticeRun = forced;
            if (forced) practiceRun = true;
            else externalSeedOverride = null;
        }
        public void SetExternalRunProfile(GameplayProfile profile, int? seedOverride = null)
        {
            if (externalRunProfile != null) Destroy(externalRunProfile);
            externalRunProfile = null;
            externalSeedOverride = seedOverride;
            if (profile != null)
            {
                externalRunProfile = Instantiate(profile);
                externalRunProfile.hideFlags = HideFlags.HideAndDontSave;
                if (seedOverride.HasValue) externalRunProfile.advanced.seed = seedOverride.Value;
                SetForcedPractice(true);
            }
        }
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
        public bool IsPaused { get; private set; }
        public bool DebugControlsAvailable => showDebugControls &&
            (Application.isEditor || Debug.isDebugBuild);
        bool debugExpanded;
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
        public float MaximumHeight { get; private set; }
        public int HeightScore { get; private set; }
        public int EnemyBonusScore { get; private set; }
        public int Score => (int)Math.Min(int.MaxValue, (long)HeightScore + EnemyBonusScore);
        public PlatformerRunState State { get; private set; }
        public bool IsGameOver => State == PlatformerRunState.GameOver;
        public PlatformerRunResult? LastResult { get; private set; }
        public event Action<PlatformerRunResult> RunFinished;
        public event Action RunStarted;
        public event Action<ClimbDeathOrigin, Vector2> DeathOccurred;
        public event Action ExitRequested;
        Vector2 startingPosition;
        CameraController cameraController;
        bool initialized;

        void Awake() => Initialize();
        void Initialize()
        {
            if (initialized) return;
            initialized = true;
            ClimbQualitySettings.EnsureInitialized();
            ClimbQualitySettings.ApplyActivePipelineSettings();
            Scores = new ClimbScores();
            ClimbGhostController.EnsureOn(this);
            if (interfaceView != null) interfaceView.Bind(this);
            startingPosition = player.transform.position;
            cameraController = viewCamera.GetComponent<CameraController>();
            cameraController.CaptureStart();
            player.Feedback = GetComponent<ClimbFeedback>();
            platformGenerator.gameManager = this;
            platformGenerator.Initialize();
            if (interfaceView != null) platformGenerator.ShowStartLayout(true);
            player.ResetRun(startingPosition, false);
            State = PlatformerRunState.NotStarted;
            // Editor defaults remain keyboard; standalone Android starts with tilt.
            if (Application.isMobilePlatform) player.SetControlMode(PlatformerControlMode.DeviceTilt);
            RefreshUI();
        }
        // Runs before enemies and shooters so every affected enemy thaws on the same step,
        // and drives score/generation/fall-check deterministically across 1x..8x timeScale.
        void FixedUpdate()
        {
            if (State != PlatformerRunState.Playing || IsPaused) return;
            UpdateHeightScore();
            platformGenerator.TickFreeze();
            platformGenerator.StepGenerationAndCleanup();
            if (player.HighestY - player.Body.position.y > deathFallDistance)
                GameOver(ClimbDeathOrigin.Fall, player.Body.position);
        }
        void Update()
        {
            if (State == PlatformerRunState.Playing && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (IsPaused && debugExpanded) ToggleDebugControls();
                else if (IsPaused) ResumeRun();
                else PauseRun();
            }
            if (IsPaused) return;
            if (State == PlatformerRunState.GameOver)
            {
                if (!IsDeathCinematicActive && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) RestartRun();
                return;
            }
            if (State != PlatformerRunState.Playing) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame) ActivateDebugSkip();
#endif
            if (interfaceView != null) interfaceView.SetScore(Score);
            else heightLabel.text = "Score: " + Score;
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public void ActivateDebugSkip()
        {
            if (!enableDebugSkip || State != PlatformerRunState.Playing || IsPaused || !player.IsAlive) return;
            MarkPractice();
            player.StartDebugSkip(startingPosition.y + MaximumHeight, Mathf.Max(1, skipScoreAmount) /
                Mathf.Max(.01f, scoreScale), Mathf.Max(.1f, skipDuration), platformGenerator);
        }
#endif
        void UpdateHeightScore()
        {
            float previousMaximum = MaximumHeight;
            float currentHeight = Mathf.Max(0f, player.Body.position.y - startingPosition.y);
            MaximumHeight = Mathf.Max(MaximumHeight, player.HighestY - startingPosition.y, currentHeight);
            // Camera look-ahead keeps the player below the upper quarter in this prototype.
            // Use rising world height so following downward never blocks or creates score.
            if (player.Body.linearVelocity.y > 0f && currentHeight > previousMaximum)
                HeightScore = Mathf.Max(HeightScore, Mathf.FloorToInt(currentHeight * scoreScale));
        }
        // Fall death and lethal enemy contact share this single guarded transition.
        public void GameOver() => GameOver(ClimbDeathOrigin.Unknown, player != null && player.Body != null ? player.Body.position : Vector2.zero);

        internal void GameOver(ClimbDeathOrigin origin, Vector2 hazardPosition, PlatformEnemy enemy = null, EnemyProjectile shot = null)
        {
            if (State != PlatformerRunState.Playing || IsPaused) return;
            UpdateHeightScore();
            State = PlatformerRunState.GameOver;
            LastDeathOrigin = origin;
            LastDeathHazardPosition = hazardPosition;

            bool shooterVisible = enemy != null && EnemyDeathCinematic.InView(viewCamera, enemy.transform.position);
            bool recentKnockback = origin == ClimbDeathOrigin.Fall && player != null &&
                player.HasUnrecoveredKnockback && (Time.fixedTime - player.LastKnockbackTime) <= 2.2f;
            bool recentBreakable = origin == ClimbDeathOrigin.Fall && player != null &&
                player.LastBouncedWasBreakable && (Time.fixedTime - player.LastBouncedBreakableTime) <= 2.6f;

            LastDeathContext = ClimbDeathContext.Capture(
                origin,
                hazardPosition,
                player != null && player.Body != null ? player.Body.position : hazardPosition,
                Score,
                MaximumHeight,
                enemy,
                shot,
                shooterVisible,
                recentKnockback,
                player != null ? player.LastKnockbackPos : Vector2.zero,
                recentBreakable,
                player != null ? player.LastBouncedBreakablePos : Vector2.zero);

            bool enemyDeath = EnemyDeathCinematic.IsEnemyDeath(origin);
            bool replaying = SimulationRunner != null &&
                (SimulationRunner.Replay.IsInputReplayActive || SimulationRunner.Replay.IsRecordedPlaybackActive);
            bool automated = forcedPracticeRun || player.ExternalInputSource != null;
            bool liveSpectator = SimulationRunner != null && SimulationRunner.InteractiveSpectator;
            bool headless = Application.isBatchMode || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;
            bool cinematic = !replaying && isActiveAndEnabled && deathCinematic.CanPresent(origin, automated, liveSpectator, headless);
            if (cinematic) deathCinematic.Begin(this, cameraController, LastDeathContext, enemy, shot);
            if (shot != null) shot.Despawn();
            player.Stop();
            if ((!automated || liveSpectator) && (!headless || deathCinematic.forcePresentInHeadlessForTest))
            {
                if (!deathCinematic.reducedMotion)
                {
                    player.Feedback?.PlayDeathImpact(LastDeathContext, false, deathCinematic.playEnemyParticles, deathCinematic.playFallParticles);
                    player.Feedback?.Shake(cinematic ? deathCinematic.shakeIntensity : 1f);
                }
            }
            platformGenerator.EndEncounters();
            int xp = practiceRun ? 0 : RunProfile != null ? RunProfile.XpAtScore(Score) : CalculateXp(Score);
            var result = new PlatformerRunResult(Score, MaximumHeight, xp, practiceRun ? null : collectibleRewards.FinishRun(Score));
            PersonalBest = !practiceRun && Scores.Record(Score);
            LastResult = result;
            resultsPresentedRaised = false;
            ClimbAudioEvents.RaisePlayerDeath(Score, MaximumHeight);
            DeathOccurred?.Invoke(origin, hazardPosition);
            RefreshUI();
            if (!practiceRun) RunFinished?.Invoke(result);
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

        void LateUpdate()
        {
            if (!IsDeathCinematicActive) return;
            bool previouslyReached = deathCinematic.FocusReached;
            bool done = deathCinematic.Advance(cameraController, player != null ? player.Feedback : null);
            if (!previouslyReached && deathCinematic.FocusReached) EnemyFocusReached?.Invoke(deathCinematic.FocusPoint);
            if (done && IsDeathCinematicActive)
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

        void RestoreDeathPresentation()
        {
            bool interrupted = IsDeathCinematicActive;
            deathCinematic.Restore(cameraController);
            if (player != null) player.Feedback?.ClearDeathEffects();
            if (interrupted) DeathCinematicCompleted?.Invoke();
        }

        void OnDisable() => RestoreDeathPresentation();
        void OnEnable() { if (initialized && IsGameOver) RefreshUI(); }
        internal void AwardEnemyBonus(int points)
        {
            if (State != PlatformerRunState.Playing || IsPaused || points <= 0) return;
            EnemyBonusScore = (int)Math.Min(int.MaxValue, (long)EnemyBonusScore + points);
            if (interfaceView != null) interfaceView.SetScore(Score);
            else heightLabel.text = "Score: " + Score;
        }
        public void StartRun()
        {
            Initialize();
            if (State == PlatformerRunState.Playing) return;
            BeginRun();
        }
        public void RestartRun() { Initialize(); BeginRun(); }
        void BeginRun()
        {
            RestoreDeathPresentation();
            ResolveTuning();
            IsPaused = debugExpanded = false;
            State = PlatformerRunState.Playing;
            MaximumHeight = 0f;
            HeightScore = EnemyBonusScore = 0;
            LastDeathOrigin = ClimbDeathOrigin.Unknown;
            LastDeathHazardPosition = Vector2.zero;
            LastDeathContext = default;
            resultsPresentedRaised = false;
            LastResult = null;
            player.ResetRun(startingPosition, true);
            cameraController.ResetRun();
            if (interfaceView != null) platformGenerator.ShowStartLayout(false);
            platformGenerator.ResetRun();
            Physics2D.SyncTransforms();
            RefreshUI();
            RunStarted?.Invoke();
        }
        void ResolveTuning()
        {
            var source = externalRunProfile != null ? externalRunProfile : gameplayProfile;
            practiceRun = forcedPracticeRun || externalRunProfile != null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            practiceRun |= platformGenerator.overrideEnemyDifficultyScore || platformGenerator.HasPatternDebugOverrides;
#endif
#if UNITY_EDITOR
            if (previewTuning != null) { source = previewTuning; practiceRun = true; }
#endif
            if (source != null && initialTuning == null)
            {
                initialTuning = ScriptableObject.CreateInstance<GameplayProfile>();
                initialTuning.hideFlags = HideFlags.HideAndDontSave;
                initialTuning.CaptureComponents(this, true);
            }
            if (source == null) source = initialTuning;
            if (RunProfile != null) Destroy(RunProfile);
            RunProfile = source != null ? Instantiate(source) : null;
            if (RunProfile != null)
            {
                RunProfile.hideFlags = HideFlags.HideAndDontSave;
                RunProfile.Apply(this, cameraController);
                practiceRun |= RunProfile.rewards.practice ||
                    (RunProfile.patterns != null && RunProfile.patterns.enableExperimentalSkillAssist);
                if (!RunProfile.player.keepCurrentControls) player.SetControlMode(RunProfile.player.controlMode);
            }
            ApplyOverrides(hostOverrides);
            if (externalSeedOverride.HasValue)
                platformGenerator.seed = externalSeedOverride.Value;
        }
        void OnDestroy()
        {
            deathCinematic.Dispose();
            ClimbQualitySettings.RestorePipelineSettings();
            if (RunProfile != null) Destroy(RunProfile);
            if (initialTuning != null) Destroy(initialTuning);
            if (externalRunProfile != null) Destroy(externalRunProfile);
#if UNITY_EDITOR
            if (previewTuning != null) Destroy(previewTuning);
#endif
        }
        public void QuitRun()
        {
            Initialize();
            RestoreDeathPresentation();
            IsPaused = debugExpanded = false;
            player.ResetRun(startingPosition, false);
            platformGenerator.ClearRun();
            if (interfaceView != null) platformGenerator.ShowStartLayout(true);
            cameraController.ResetRun();
            State = PlatformerRunState.NotStarted;
            HeightScore = EnemyBonusScore = 0;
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
            if (State != PlatformerRunState.Playing || IsPaused) return;
            IsPaused = true;
            debugExpanded = false;
            player.SetPaused(true);
            platformGenerator.SetRunning(false);
            RefreshUI();
        }
        public void ResumeRun()
        {
            if (!IsPaused) return;
            IsPaused = debugExpanded = false;
            player.SetPaused(false);
            platformGenerator.SetRunning(State == PlatformerRunState.Playing);
            RefreshUI();
        }
        public void ToggleDebugControls()
        {
            if (!IsPaused || !DebugControlsAvailable) return;
            debugExpanded = !debugExpanded;
            if (debugExpanded && interfaceView == null)
            {
                if (spawnStatus == null) CreateSpawnControls();
                spawnStatus.text = platformGenerator.FreezeRemaining > 0f
                    ? $"Freeze active   {platformGenerator.FreezeRemaining:F1} s remaining   {platformGenerator.FrozenEnemyCount} frozen"
                    : "Freeze inactive";
            }
            RefreshUI();
        }
        Text spawnStatus;
        void CreateSpawnControls()
        {
            var template = calibrateButton.GetComponent<Button>();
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
            var button = Instantiate(template, debugControlsPanel.transform);
            button.name = "Spawn " + label;
            var rect = (RectTransform)button.transform;
            rect.anchoredPosition = new Vector2((index % 3 - 1) * 218f, -145f - index / 3 * 62f);
            rect.sizeDelta = new Vector2(205f, 54f);
            button.GetComponentInChildren<Text>(true).text = label;
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(() =>
            {
                bool placed = platformGenerator.DebugSpawn(pickup, enemy);
                if (placed) MarkPractice();
                spawnStatus.text = placed ? label + " spawned above you" : "No free branch nearby. Climb a little higher.";
            });
            button.gameObject.SetActive(true);
        }
        public static int CalculateXp(int score) => score < 500 ? 5 : score < 1000 ? 10 :
            score < 2000 ? 15 : score < 3000 ? 20 : 30;
        public void UseKeyboard() => SetControlMode(PlatformerControlMode.Keyboard);
        public void UseDeviceTilt() => SetControlMode(PlatformerControlMode.DeviceTilt);
        public void UseTouchButtons() => SetControlMode(PlatformerControlMode.TouchButtons);
        public void CalibrateTilt() => player.CalibrateTilt();
        public void SetControlMode(PlatformerControlMode mode) { player.SetControlMode(mode); RefreshUI(); }
        void RefreshUI()
        {
            if (interfaceView != null)
            {
                interfaceView.Refresh(debugExpanded);
                return;
            }
            startPanel.SetActive(State == PlatformerRunState.NotStarted);
            playingPanel.SetActive(State == PlatformerRunState.Playing);
            gameOverPanel.SetActive(IsGameOver && !IsDeathCinematicActive);
            pausePanel.SetActive(State == PlatformerRunState.Playing && IsPaused);
            debugToggleButton.SetActive(DebugControlsAvailable);
            debugControlsPanel.SetActive(IsPaused && debugExpanded && DebugControlsAvailable);
            debugToggleLabel.text = (debugExpanded ? "[-] " : "[+] ") + "Debug Controls";
            touchControls.SetActive(State == PlatformerRunState.Playing && !IsPaused && player.controlMode == PlatformerControlMode.TouchButtons);
            calibrateButton.SetActive(player.controlMode == PlatformerControlMode.DeviceTilt);
            if (interfaceView != null) interfaceView.SetScore(Score);
            else heightLabel.text = "Score: " + Score;
            controlModeLabel.text = "Controls: " + (player.controlMode == PlatformerControlMode.Keyboard ? "Keyboard" :
                player.controlMode == PlatformerControlMode.TouchButtons ? "Touch buttons" :
                player.TiltAvailable ? "Device tilt" : "Tilt unavailable - choose Touch");
            if (LastResult.HasValue)
            {
                var result = LastResult.Value;
                string headline = LastDeathContext.headline;
                finalHeightLabel.text = string.IsNullOrEmpty(headline)
                    ? "GAME OVER\n\nScore: " + result.FinalScore + "\nXP earned: " + result.XpReward
                    : "GAME OVER\n" + headline + "\n\nScore: " + result.FinalScore + "\nXP earned: " + result.XpReward;
                if (result.CollectibleReward != null)
                    finalHeightLabel.text += "\n<size=26>Collectible discovered: " + result.CollectibleReward + "</size>";
            }
        }
        // Apply before starting; never change the main game's progression or save data.
        public void Configure(PlatformerGameplaySettings settings)
        {
            Initialize();
            if (State == PlatformerRunState.Playing) throw new InvalidOperationException("Configure before starting a run.");
            if (settings == null) return;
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
        void ApplyOverrides(PlatformerGameplaySettings settings)
        {
            if (settings.MoveSpeed.HasValue) player.moveSpeed = Mathf.Max(0.1f, settings.MoveSpeed.Value);
            if (settings.WindStrength.HasValue) player.windStrength = settings.WindStrength.Value;
            if (settings.BounceStrength.HasValue) player.bounceSpeed = Mathf.Max(0.1f, settings.BounceStrength.Value);
            if (settings.MinimumPlatformSpacing.HasValue) platformGenerator.minimumVerticalSpacing = Mathf.Max(0.1f, settings.MinimumPlatformSpacing.Value);
            if (settings.MaximumPlatformSpacing.HasValue) platformGenerator.maximumVerticalSpacing = Mathf.Max(0.1f, settings.MaximumPlatformSpacing.Value);
            if (settings.EnemySpawnChance.HasValue) platformGenerator.SetEnemySpawnChance(settings.EnemySpawnChance.Value);
            if (settings.PowerupSpawnChance.HasValue) platformGenerator.powerupSpawnChance = Mathf.Clamp01(settings.PowerupSpawnChance.Value);
            if (RunProfile != null)
                foreach (var stage in RunProfile.stages)
                {
                    if (stage == null) continue;
                    if (settings.PowerupSpawnChance.HasValue && GameplayStage.Total(stage.Pickups(RunProfile)) > 0)
                        stage.pickupChance = Mathf.Clamp01(settings.PowerupSpawnChance.Value);
                }
            if (settings.ScreenWrapping.HasValue) player.screenWrapping = settings.ScreenWrapping.Value;
            if (settings.ControlMode.HasValue) SetControlMode(settings.ControlMode.Value);
        }
    }
}
