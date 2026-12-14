using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace TreeClimb.Editor
{
    // Editor-only smoke test. No test controls or automation are included in the game.
    [InitializeOnLoad]
    public static class PrototypeVerification
    {
        static IEnumerator<float> steps;
        static double nextStep;
        static Keyboard keyboard;
        static Mouse mouse;
        static GravitySensor tiltSensor;
        static InputSettings originalInputSettings;
        static InputSettings.EditorInputBehaviorInPlayMode previousEditorInput;
        static InputSettings.BackgroundBehavior previousBackground;
        static bool previousRunInBackground;
        static readonly List<string> results = new List<string>();
        static readonly List<string> consoleErrors = new List<string>();
        const string Report = "Logs/TreeClimbVerification.txt";

        static PrototypeVerification()
        {
            EditorApplication.playModeStateChanged += OnPlayMode;
        }

        [MenuItem("Tree Climb/Verification/Gameplay/Verify in Play Mode %#y", false, 300)]
        public static void Run()
        {
            if (EditorApplication.isPlaying) return;
            PrototypeSetup.CreateOrOpen();
            Directory.CreateDirectory("Logs");
            SessionState.SetBool("TreeClimb.Verify", true);
            EditorApplication.isPlaying = true;
        }

        static void OnPlayMode(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool("TreeClimb.Verify", false))
            {
                SessionState.SetBool("TreeClimb.Verify", false);
                var game = UnityEngine.Object.FindFirstObjectByType<GameManager>();
                bool verifyFocus = SessionState.GetBool("TreeClimb.VerifyDeathFocus", false);
                SessionState.EraseBool("TreeClimb.VerifyDeathFocus");
                game.deathCinematic.enabled = verifyFocus;
                results.Clear();
                consoleErrors.Clear();
                Application.logMessageReceived += RecordError;
                originalInputSettings = InputSystem.settings;
                previousEditorInput = originalInputSettings.editorInputBehaviorInPlayMode;
                previousBackground = originalInputSettings.backgroundBehavior;
                previousRunInBackground = Application.runInBackground;
                originalInputSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                originalInputSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                keyboard = InputSystem.AddDevice<Keyboard>();
                Selection.activeObject = null;
                Application.runInBackground = true;
                if (Application.isBatchMode) EditorApplication.isPaused = true;
                bool platformsOnly = SessionState.GetBool("TreeClimb.PlatformsOnly", false);
                SessionState.SetBool("TreeClimb.PlatformsOnly", false);
                bool progressionOnly = SessionState.GetBool("TreeClimb.ProgressionOnly", false);
                SessionState.SetBool("TreeClimb.ProgressionOnly", false);
                bool verticalOnly = SessionState.GetBool("TreeClimb.VerticalOnly", false);
                SessionState.SetBool("TreeClimb.VerticalOnly", false);
                bool enemiesOnly = SessionState.GetBool("TreeClimb.EnemiesOnly", false);
                SessionState.SetBool("TreeClimb.EnemiesOnly", false);
                bool movingEnemiesOnly = SessionState.GetBool("TreeClimb.MovingEnemiesOnly", false);
                SessionState.SetBool("TreeClimb.MovingEnemiesOnly", false);
                bool shootingOnly = SessionState.GetBool("TreeClimb.ShootingOnly", false);
                SessionState.SetBool("TreeClimb.ShootingOnly", false);
                bool difficultyOnly = SessionState.GetBool("TreeClimb.DifficultyOnly", false);
                SessionState.SetBool("TreeClimb.DifficultyOnly", false);
                steps = difficultyOnly ? PlatformerEnemyDifficultyVerification.CheckDifficulty(UnityEngine.Object.FindFirstObjectByType<GameManager>(), Check, Keys) : shootingOnly ? PlatformerShootingEnemyVerification.CheckShooting(UnityEngine.Object.FindFirstObjectByType<GameManager>(), Check, Keys) : movingEnemiesOnly ? PlatformerMovingEnemyVerification.CheckMovingEnemies(UnityEngine.Object.FindFirstObjectByType<GameManager>(), Check, Keys) : enemiesOnly ? PlatformerEnemyVerification.CheckEnemies(UnityEngine.Object.FindFirstObjectByType<GameManager>(), Check, Keys) : verticalOnly ? PlatformerVerticalVerification.CheckVertical(
                    UnityEngine.Object.FindFirstObjectByType<GameManager>(), Check, Keys) : progressionOnly ? PlatformerProgressionVerification.CheckProgression(
                    UnityEngine.Object.FindFirstObjectByType<GameManager>(), Check, Keys) : platformsOnly ? PlatformerPlatformVerification.CheckPlatforms(
                    UnityEngine.Object.FindFirstObjectByType<GameManager>(), Check, Keys) : CheckGameplay();
                nextStep = Time.time + 1;
                if (verifyFocus) steps = EnemyDeathCinematicVerification.CheckDeathFocus(game, Check, Keys);
                EditorApplication.update += Tick;
            }
            if (state == PlayModeStateChange.ExitingPlayMode) Cleanup();
        }

        static void Tick()
        {
            if (Application.isBatchMode && EditorApplication.isPaused) EditorApplication.Step();
            if (Time.time < nextStep) return;
            try
            {
                if (steps.MoveNext()) nextStep = Time.time + steps.Current;
                else Finish(null);
            }
            catch (Exception error) { Finish(error); }
        }

        static void Finish(Exception error)
        {
            if (error == null && consoleErrors.Count > 0) error = new Exception(string.Join("\n", consoleErrors));
            if (error == null) results.Add("PASS: No console errors during Play Mode");
            if (error != null) results.Add("FAIL: " + error);
            else results.Add("PASS: All Play Mode checks completed.");
            Directory.CreateDirectory("Logs");
            File.WriteAllLines(Report, results);
            Debug.Log(string.Join("\n", results));
            Cleanup();
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(error == null ? 0 : 1);
                return;
            }
            EditorApplication.isPlaying = false;
        }

        static void Cleanup()
        {
            Application.logMessageReceived -= RecordError;
            EditorApplication.update -= Tick;
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            keyboard = null;
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
            mouse = null;
            if (tiltSensor != null && tiltSensor.added) InputSystem.RemoveDevice(tiltSensor);
            tiltSensor = null;
            if (originalInputSettings != null)
            {
                originalInputSettings.editorInputBehaviorInPlayMode = previousEditorInput;
                originalInputSettings.backgroundBehavior = previousBackground;
                Application.runInBackground = previousRunInBackground;
            }
            originalInputSettings = null;
            steps = null;
            if (Application.isBatchMode) EditorApplication.isPaused = false;
        }

        static void RecordError(string message, string stack, LogType type)
        {
            if (!string.IsNullOrEmpty(stack) && stack.Contains("UnityEditor.Search.")) return;
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                consoleErrors.Add(message);
        }

        static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
            results.Add("PASS: " + message);
            File.WriteAllLines(Report, results);
        }

        static void Keys(params Key[] keys) => InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));

        static IEnumerator<float> CheckGameplay()
        {
            var player = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
            var generator = UnityEngine.Object.FindFirstObjectByType<PlatformGenerator>();
            var tuning = new EnemyVerificationSettings(generator);
            var manager = UnityEngine.Object.FindFirstObjectByType<GameManager>();
            tuning.StaticMinimumScore = 0; tuning.MovingMinimumScore = int.MaxValue; tuning.ShootingMinimumScore = int.MaxValue;
            var camera = manager.viewCamera;
            Check(manager.State == PlatformerRunState.NotStarted && manager.startPanel.activeSelf && !player.Body.simulated,
                "Opens at Start with player physics stopped");
            Check(manager.startPanel.GetComponentsInChildren<Button>().Length == 2,
                "Start and Back are actual Unity Buttons");
            foreach (var button in manager.startPanel.GetComponentsInChildren<Button>())
                Check(button.onClick.GetPersistentEventCount() == 1, button.name + " has an Inspector OnClick binding");
            // Original mechanics first, then a separate mixed-platform regression.
            generator.staticPlatformWeight = 1f;
            generator.movingPlatformWeight = generator.breakablePlatformWeight = 0f;
            generator.seed = 12345; // Repeatable layout for the editor regression only.
            Click(manager.startPanel, "Start");
            yield return 0.9f;
            Check(manager.State == PlatformerRunState.Playing && manager.playingPanel.activeSelf && !manager.startPanel.activeSelf,
                "Start button starts a run and shows score HUD");
            int finishedCount = 0, exitCount = 0;
            PlatformerRunResult result = default;
            manager.RunFinished += value => { finishedCount++; result = value; };
            manager.ExitRequested += () => exitCount++;
            int[] boundaries = { 0, 499, 500, 999, 1000, 1999, 2000, 2999, 3000, 99999 };
            int[] rewards = { 5, 5, 10, 10, 15, 15, 20, 20, 30, 30 };
            for (int i = 0; i < boundaries.Length; i++) Check(GameManager.CalculateXp(boundaries[i]) == rewards[i], "XP boundary " + boundaries[i]);
            // Keep the input regression independent of initial random hazards.
            foreach (var item in UnityEngine.Object.FindObjectsByType<LeafPowerup>(FindObjectsSortMode.None))
                item.GetComponent<BoxCollider2D>().enabled = false;
            foreach (var item in UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None))
                item.GetComponent<BoxCollider2D>().enabled = false;
            Check(player.BounceCount > 0 && player.Body.simulated, "Automatic bounce from the starting branch (y=" + player.Body.position.y + ", bounces=" + player.BounceCount + ", time=" + Time.time + ")");
            if (!Application.isBatchMode) ScreenCapture.CaptureScreenshot("Logs/TreeClimbGameplay.png");
            float startX = player.Body.position.x;
            Keys(Key.D);
            yield return 0.18f;
            Check(player.Body.position.x > startX + 0.1f && player.Body.linearVelocity.x > 0, "D moves right with acceleration (dx=" + (player.Body.position.x - startX) + ")");
            Keys(Key.A);
            yield return 0.32f;
            Check(player.Body.linearVelocity.x < -1f, "A reverses direction in the air");
            Keys(Key.RightArrow);
            yield return 0.32f;
            Check(player.Body.linearVelocity.x > 1f, "Right arrow moves right");
            Keys(Key.LeftArrow);
            yield return 0.32f;
            Check(player.Body.linearVelocity.x < -1f, "Left arrow moves left");
            Keys();
            yield return 0.2f;
            Check(Mathf.Abs(player.Body.linearVelocity.x) < 0.1f, "Releasing controls decelerates to a stop");

            manager.UseTouchButtons();
            mouse = InputSystem.AddDevice<Mouse>();
            var rightButton = FindButton(manager.touchControls, "RIGHT");
            Canvas.ForceUpdateCanvases();
            Vector2 mousePosition = RectTransformUtility.WorldToScreenPoint(null, rightButton.transform.position);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = mousePosition });
            yield return 0.08f;
            startX = player.Body.position.x;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = mousePosition }.WithButton(MouseButton.Left));
            yield return 0.22f;
            Check(player.Body.position.x > startX + 0.1f && player.Body.linearVelocity.x > 1f,
                "Holding RIGHT with mouse input continuously moves right through the UI module");
            InputSystem.QueueStateEvent(mouse, new MouseState { position = mousePosition });
            yield return 0.2f;
            Check(Mathf.Abs(player.Body.linearVelocity.x) < 0.1f, "Releasing touch button stops horizontal input");
            var leftButton = FindButton(manager.touchControls, "LEFT");
            mousePosition = RectTransformUtility.WorldToScreenPoint(null, leftButton.transform.position);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = mousePosition });
            yield return 0.06f;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = mousePosition }.WithButton(MouseButton.Left));
            yield return 0.2f;
            Check(player.Body.linearVelocity.x < -1f, "Holding LEFT with mouse input moves left");
            InputSystem.QueueStateEvent(mouse, new MouseState { position = Vector2.zero }.WithButton(MouseButton.Left));
            yield return 0.2f;
            Check(Mathf.Abs(player.Body.linearVelocity.x) < 0.1f, "Dragging off a touch button cancels held input");
            InputSystem.QueueStateEvent(mouse, new MouseState());
            manager.UseDeviceTilt();
            tiltSensor = InputSystem.AddDevice<GravitySensor>();
            InputSystem.EnableDevice(tiltSensor);
            InputSystem.QueueDeltaStateEvent(tiltSensor.gravity, new Vector3(0.2f, -0.9f, 0));
            yield return 0.06f;
            // Calibration now lives inside the paused, expanded debug section.
            manager.PauseRun();
            manager.ToggleDebugControls();
            Canvas.ForceUpdateCanvases();
            mousePosition = RectTransformUtility.WorldToScreenPoint(null, manager.calibrateButton.transform.position);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = mousePosition });
            yield return 0.06f;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = mousePosition }.WithButton(MouseButton.Left));
            yield return 0.06f;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = mousePosition });
            yield return 0.06f;
            manager.ResumeRun();
            yield return 0.2f;
            Check(Mathf.Abs(player.Body.linearVelocity.x) < 0.1f, "Simulated gravity sensor neutral calibration removes tilt offset (vx=" + player.Body.linearVelocity.x + ", sensor=" + tiltSensor.gravity.ReadValue() + ", mode=" + player.controlMode + ", alive=" + player.IsAlive + ")");
            InputSystem.QueueDeltaStateEvent(tiltSensor.gravity, new Vector3(0.65f, -0.7f, 0));
            yield return 0.3f;
            Check(player.Body.linearVelocity.x > 1f, "Simulated gravity tilt moves right");
            player.invertTilt = true;
            yield return 0.35f;
            Check(player.Body.linearVelocity.x < -1f, "Tilt inversion reverses direction");
            player.invertTilt = false;
            manager.UseKeyboard();
            // Isolate wrapping from collision and vertical movement.
            player.Body.simulated = false;
            player.Body.linearVelocity = Vector2.zero;
            player.Body.position = new Vector2(player.horizontalLimit + 0.1f, player.HighestY);
            player.transform.position = player.Body.position;
            yield return 0.06f;
            Check(player.Body.position.x < -player.horizontalLimit + 0.2f && Mathf.Abs(camera.transform.position.x) < 0.01f,
                "Right boundary wraps left without moving the camera horizontally");
            player.Body.position = new Vector2(-player.horizontalLimit - 0.1f, player.HighestY);
            player.transform.position = player.Body.position;
            yield return 0.06f;
            Check(player.Body.position.x > player.horizontalLimit - 0.2f, "Left boundary wraps right");
            player.screenWrapping = false;
            player.Body.position = new Vector2(player.horizontalLimit + 0.1f, player.HighestY);
            player.transform.position = player.Body.position;
            yield return 0.06f;
            Check(Mathf.Abs(player.Body.position.x - player.horizontalLimit) < 0.01f, "Wrapping can be disabled for solid edges");
            player.screenWrapping = true;
            player.Body.simulated = true;

            // Isolate an upward crossing of a real generated one-way platform.
            var target = generator.Platforms.Find(t => t.position.y > camera.transform.position.y + 1f);
            float top = target.GetComponent<BoxCollider2D>().bounds.max.y;
            player.Body.position = new Vector2(target.position.x, target.position.y - 0.7f);
            player.transform.position = player.Body.position;
            player.Body.linearVelocity = new Vector2(0, player.bounceSpeed);
            int bounces = player.BounceCount;
            yield return 0.14f;
            Check(player.Body.position.y > top && player.Body.linearVelocity.y > 0 && player.BounceCount == bounces,
                "Passes upward through branch underside without bouncing or stopping");
            float until = Time.time + 1.5f;
            while (player.BounceCount == bounces && Time.time < until) yield return 0.02f;
            Check(player.BounceCount > bounces, "Descending onto a branch bounces automatically");

            // Force each spawn chance for one wave so these checks do not depend on luck.
            Check(generator.powerupSpawnChance > 0f && generator.powerupSpawnChance < 1f &&
                tuning.SpawnChance > 0f && tuning.SpawnChance < 1f,
                "Default spawn chances produce occasional powerups and enemies");
            player.Body.simulated = false;
            generator.powerupSpawnChance = 1f;
            tuning.SpawnChance = 0f;
            player.Body.position = new Vector2(0, player.HighestY + 15f);
            player.transform.position = player.Body.position;
            yield return 0.1f;
            LeafPowerup leaf = null;
            foreach (var item in UnityEngine.Object.FindObjectsByType<LeafPowerup>(FindObjectsSortMode.None))
                if (leaf == null || item.transform.position.y > leaf.transform.position.y) leaf = item;
            Check(leaf != null && leaf.transform.parent.GetComponent<PlatformEffector2D>() != null,
                "Powerups spawn as platform children");
            Check(Mathf.Abs(leaf.transform.position.y - leaf.transform.parent.GetComponent<BoxCollider2D>().bounds.max.y - 0.7f) < 0.01f,
                "Generated seeds sit just above their branch in world space");
            var boostBranch = leaf.transform.parent;
            LeafPowerup uncollectedLeaf = null;
            foreach (var item in UnityEngine.Object.FindObjectsByType<LeafPowerup>(FindObjectsSortMode.None))
                if (item != leaf) { uncollectedLeaf = item; break; }
            Check(uncollectedLeaf != null, "Additional uncollected seed is present for cleanup verification");
            player.Body.position = leaf.transform.position;
            player.transform.position = player.Body.position;
            player.Body.linearVelocity = Vector2.zero;
            player.Body.simulated = true;
            yield return 0.04f;
            Check(leaf == null && player.HasBoost, "Touching a seed destroys it and arms the next bounce (destroyed=" + (leaf == null) + ", boost=" + player.HasBoost + ", y=" + player.Body.position.y + ", alive=" + player.IsAlive + ")");
            bounces = player.BounceCount;
            player.Body.position = new Vector2(boostBranch.position.x, boostBranch.GetComponent<BoxCollider2D>().bounds.max.y + 0.6f);
            player.transform.position = player.Body.position;
            player.Body.linearVelocity = Vector2.down;
            until = Time.time + 1f;
            while (player.BounceCount == bounces && Time.time < until) yield return 0.02f;
            Check(player.BounceCount > bounces && !player.HasBoost &&
                Mathf.Approximately(player.LastBounceSpeed, player.boostedBounceSpeed) && player.Body.linearVelocity.y > player.bounceSpeed,
                "Next landing produces a stronger bounce and consumes the boost");
            bounces = player.BounceCount;
            player.Body.position = new Vector2(boostBranch.position.x, boostBranch.GetComponent<BoxCollider2D>().bounds.max.y + 0.6f);
            player.transform.position = player.Body.position;
            player.Body.linearVelocity = Vector2.down;
            until = Time.time + 1f;
            while (player.BounceCount == bounces && Time.time < until) yield return 0.02f;
            Check(player.BounceCount > bounces && Mathf.Approximately(player.LastBounceSpeed, player.bounceSpeed),
                "Following bounce returns to normal strength");

            player.Body.simulated = false;
            generator.powerupSpawnChance = 0f;
            tuning.SpawnChance = 1f;
            player.Body.position = new Vector2(0, player.HighestY + 15f);
            player.transform.position = player.Body.position;
            yield return 0.1f;
            PlatformEnemy enemy = null;
            foreach (var item in UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None))
                if (enemy == null || item.transform.position.y > enemy.transform.position.y) enemy = item;
            Check(enemy != null && enemy.transform.parent.GetComponent<PlatformEffector2D>() != null,
                "Enemies spawn as platform children");
            var enemyBranch = enemy.transform.parent;
            Vector3 enemyLocal = enemy.transform.localPosition;
            yield return 0.25f;
            Check(enemy.transform.localPosition == enemyLocal, "Static enemy stays stationary relative to its platform");
            enemyBranch.GetComponent<BoxCollider2D>().enabled = false;
            player.Body.position = enemy.transform.position + new Vector3(0.12f, 0.25f, 0);
            player.transform.position = player.Body.position;
            player.Body.linearVelocity = Vector2.up * 4f;
            player.Body.simulated = true;
            yield return 0.04f;
            Check(player.IsAlive && player.Body.linearVelocity.x >= generator.horizontalKnockback - 0.01f && player.Body.linearVelocity.y < 0f && enemy.IsAlive,
                "Static enemy produces a strong outward/downward disruption without directly killing either actor");
            player.Body.simulated = false;
            yield return generator.enemyKnockbackCooldown + 0.05f;
            player.Body.position = enemy.transform.position + new Vector3(-0.12f, 0.25f, 0);
            player.transform.position = player.Body.position;
            player.Body.linearVelocity = Vector2.up * 4f;
            player.Body.simulated = true;
            yield return 0.04f;
            Check(player.Body.linearVelocity.x <= -generator.horizontalKnockback + 0.01f && player.Body.linearVelocity.y < 0f,
                "Static knockback points away from the enemy on either side with the configured downward impulse");

            enemyBranch.GetComponent<BoxCollider2D>().enabled = true;
            // Isolate the normal traversal regression from random hazards after testing them.
            generator.powerupSpawnChance = 0f;
            tuning.SpawnChance = 0f;
            foreach (var item in UnityEngine.Object.FindObjectsByType<LeafPowerup>(FindObjectsSortMode.None))
                item.GetComponent<BoxCollider2D>().enabled = false;
            foreach (var item in UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None))
                item.GetComponent<BoxCollider2D>().enabled = false;
            player.Body.position = new Vector2(enemyBranch.position.x, enemyBranch.GetComponent<BoxCollider2D>().bounds.max.y + 0.6f);
            player.transform.position = player.Body.position;
            player.Body.linearVelocity = Vector2.zero;
            yield return 0.4f;

            // Steer with the same keyboard path a player uses through a sustained climb.
            int initialSpawned = generator.TotalSpawned;
            float cameraStart = camera.transform.position.y;
            float climbStart = player.Body.position.y;
            until = Time.time + 65f;
            Transform landing = null;
            int lastBounce = -1;
            while (player.Body.position.y < climbStart + 65f && Time.time < until && !manager.IsGameOver)
            {
                if (lastBounce != player.BounceCount || landing == null)
                {
                    lastBounce = player.BounceCount;
                    landing = null;
                    float bestY = float.PositiveInfinity;
                    float feet = player.Body.position.y - 0.325f;
                    foreach (var branch in generator.Platforms)
                    {
                        float y = branch.GetComponent<BoxCollider2D>().bounds.max.y;
                        if (y <= feet + 0.25f || y > feet + player.JumpHeight * 0.95f || y >= bestY) continue;
                        landing = branch;
                        bestY = y;
                    }
                }
                if (landing != null)
                {
                    float dx = generator.GetHorizontalDelta(player.Body.position.x, landing.position.x);
                    float stopping = player.Body.linearVelocity.x * Mathf.Abs(player.Body.linearVelocity.x) / (2f * player.deceleration);
                    if (Mathf.Abs(dx - stopping) < 0.18f) Keys();
                    else Keys(dx > stopping ? Key.D : Key.A);
                }
                yield return 0.02f;
            }
            Keys();
            Check(!manager.IsGameOver && player.Body.position.y >= climbStart + 65f,
                "Sustained climb of 65+ metres using keyboard steering");
            Check(generator.TotalSpawned > initialSpawned + 25, "Procedural generation continues above the player");
            Check(generator.TotalRemoved > 20 && generator.Platforms.Count < 60, "Old branches are removed and live count stays bounded");
            Check(camera.transform.position.y > cameraStart + 55f, "Camera follows upward during the climb");
            Check(manager.MaximumHeight > 65f, "Maximum height score increases during the climb");
            Check(manager.Score > 6500 && manager.Score <= Mathf.FloorToInt(manager.MaximumHeight * manager.scoreScale),
                "Score grows with rising height at the configured scale");
            int visibleBranches = 0;
            foreach (var branch in generator.Platforms)
            {
                float screenY = camera.WorldToViewportPoint(branch.position).y;
                if (screenY >= 0f && screenY <= 1f) visibleBranches++;
            }
            Check(visibleBranches <= 12, "Sparser normal-bounce portrait route has " + visibleBranches + " visible platforms during the climb");
            Check(enemyBranch == null && enemy == null, "Removing a branch also destroys its child enemy");
            Check(boostBranch == null && uncollectedLeaf == null, "Removing old branches also destroys uncollected seeds");

            yield return 0.04f;
            float highestY = player.HighestY;
            player.Body.simulated = false;
            player.Body.position = new Vector2(player.Body.position.x, highestY);
            player.transform.position = player.Body.position;
            yield return 0.5f; // Let upward smoothing settle before measuring the downward follow.
            var retained = new List<Transform>(generator.Platforms);
            Check(retained.TrueForAll(t => t.position.y >= highestY - generator.platformCleanupDistance - 0.1f),
                "Cleanup threshold is based on highest reached Y");
            int spawnedBeforeFall = generator.TotalSpawned;
            float previousCameraY = camera.transform.position.y;
            float previousScore = manager.MaximumHeight;
            player.Body.simulated = false;
            player.Body.position = new Vector2(0, highestY - 4.5f);
            player.transform.position = player.Body.position;
            yield return 0.08f;
            float firstFollowY = camera.transform.position.y;
            float desiredY = player.Body.position.y + camera.GetComponent<CameraController>().lookAhead;
            Check(firstFollowY > desiredY + 0.2f, "Downward camera movement is smoothed rather than snapped");
            yield return 0.5f;
            Check(camera.transform.position.y < previousCameraY - 1f && !manager.IsGameOver,
                "Camera follows a several-platform fall and the run stays alive");
            Check(Mathf.Approximately(previousScore, manager.MaximumHeight) && Mathf.Approximately(highestY, player.HighestY),
                "Falling preserves the run's maximum height");
            Check(generator.TotalSpawned == spawnedBeforeFall && retained.TrueForAll(t => generator.Platforms.Contains(t)),
                "Falling does not regenerate deleted platforms or move cleanup downward");
            Transform recovery = generator.Platforms.Find(t => t.position.y < highestY - 2f && t.position.y > highestY - 6f);
            Check(recovery != null, "Several lower platforms remain available for recovery");
            bounces = player.BounceCount;
            player.Body.position = new Vector2(recovery.position.x, recovery.GetComponent<BoxCollider2D>().bounds.max.y + 0.6f);
            player.transform.position = player.Body.position;
            player.Body.linearVelocity = Vector2.down * 2f;
            player.Body.simulated = true;
            until = Time.time + 0.6f;
            while (player.BounceCount == bounces && Time.time < until) yield return 0.02f;
            Check(!manager.IsGameOver && player.BounceCount > bounces, "Player can land on a retained lower branch and recover");

            int scoreBefore = manager.Score;
            player.Body.simulated = false;
            for (int i = 0; i < 3; i++)
            {
                player.Body.position = new Vector2(i - 1, player.HighestY - 1f);
                player.transform.position = player.Body.position;
                player.Body.linearVelocity = Vector2.up;
                yield return 0.06f;
            }
            Check(manager.Score == scoreBefore, "Repeated rises below the maximum and horizontal motion do not generate score");
            player.Body.position = new Vector2(0f, player.HighestY);
            player.transform.position = player.Body.position;
            player.Body.linearVelocity = Vector2.up;
            yield return 0.06f;
            Check(manager.Score == scoreBefore, "Revisiting the exact peak while rising does not award points");
            player.Body.linearVelocity = Vector2.down;
            yield return 0.06f;
            Check(manager.Score == scoreBefore, "Falling never increases or decreases score");
            float score = manager.MaximumHeight;
            player.Body.position = new Vector2(0, player.HighestY - manager.deathFallDistance - 0.5f);
            player.transform.position = player.Body.position;
            player.Body.linearVelocity = Vector2.down;
            yield return 0.15f;
            Check(manager.IsGameOver && manager.gameOverPanel.activeSelf && !player.Body.simulated, "Exceeding the allowed fall below maximum height triggers Game Over");
            if (!Application.isBatchMode) ScreenCapture.CaptureScreenshot("Logs/TreeClimbGameOver.png");
            Check(Mathf.Approximately(manager.MaximumHeight, score) && manager.finalHeightLabel.text.Contains("Score: " + manager.Score) && manager.finalHeightLabel.text.Contains("XP earned: " + GameManager.CalculateXp(manager.Score)),
                "Game Over displays the final score and XP and preserves maximum height");
            yield return 0.15f;
            Check(finishedCount == 1 && result.FinalScore == manager.Score && result.XpReward == GameManager.CalculateXp(manager.Score),
                "RunFinished fires once with the completed score, maximum height, and XP");
            Check(Mathf.Approximately(result.MaxHeightReached, manager.MaximumHeight), "Result contains run-relative maximum height");
            Click(manager.gameOverPanel, "Replay");
            yield return 0.1f;
            Check(manager.State == PlatformerRunState.Playing && manager.MaximumHeight < 1f && manager.Score < 100 && !manager.gameOverPanel.activeSelf,
                "Replay resets in place, clears score and hides Game Over");
            yield return 0.65f;
            Check(player.BounceCount > 0, "Restarted player automatically bounces again");
            for (int i = 0; i < 4; i++)
            {
                player.CollectBoost();
                manager.RestartRun();
                Check(!player.HasBoost && player.BounceCount == 0 && player.HighestY < 1f && player.Body.linearVelocity == Vector2.zero && manager.Score == 0,
                    "Restart clears position, velocity, highest height and temporary boost (attempt " + i + ")");
                Check(camera.transform.position == new Vector3(0, 4, -10), "Restart resets camera position and smoothing");
                yield return 0.04f;
                int activeBranches = 0;
                foreach (Transform branch in generator.transform) if (branch.gameObject.activeSelf) activeBranches++;
                Check(activeBranches == generator.Platforms.Count && generator.TotalRemoved == 0,
                    "Repeated restart has no duplicate active platforms or leftover children");
            }
            Check(finishedCount == 1, "Restart and unfinished runs never emit a reward");
            Click(manager.playingPanel, "Pause");
            Check(manager.IsPaused, "HUD Pause opens the pause menu");
            Click(manager.pausePanel, "Quit Minigame");
            yield return 0.1f;
            Check(exitCount == 1 && finishedCount == 1 && manager.State == PlatformerRunState.NotStarted && manager.startPanel.activeSelf && !player.Body.simulated && generator.Platforms.Count == 0,
                "Playing Quit raises ExitRequested, returns to Start, clears run and awards no XP");
            manager.StartRun();
            yield return 0.6f;
            player.Body.position = new Vector2(0, player.HighestY - manager.deathFallDistance - 1f);
            player.transform.position = player.Body.position;
            yield return 0.1f;
            Check(finishedCount == 2, "A second completed attempt emits exactly one additional result");
            Click(manager.gameOverPanel, "Back");
            yield return 0.06f;
            Check(exitCount == 2 && finishedCount == 2 && manager.startPanel.activeSelf, "Game Over Back requests exit without awarding XP again");
            manager.Configure(new PlatformerGameplaySettings { WindStrength = 0.5f, MoveSpeed = 7f, EnemySpawnChance = 0.25f });
            Check(player.moveSpeed == 7f && player.windStrength == 0.5f && generator.SelectEnemyStage(1000).enemyChance == 0.25f,
                "Optional external settings apply before a run");
            manager.QuitRun();
            yield return 0.04f;
            // Loaded-scene object counts verify in-place resets, rather than scene reloads.
            Check(UnityEngine.Object.FindObjectsByType<GameManager>(FindObjectsSortMode.None).Length == 1 &&
                UnityEngine.Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None).Length == 1,
                "All replays retain exactly one manager and player");
            var enemyChecks = PlatformerEnemyVerification.CheckEnemies(manager, Check, Keys);
            while (enemyChecks.MoveNext()) yield return enemyChecks.Current;
            var movingEnemyChecks = PlatformerMovingEnemyVerification.CheckMovingEnemies(manager, Check, Keys);
            while (movingEnemyChecks.MoveNext()) yield return movingEnemyChecks.Current;
            var shootingChecks = PlatformerShootingEnemyVerification.CheckShooting(manager, Check, Keys);
            while (shootingChecks.MoveNext()) yield return shootingChecks.Current;
            var difficultyChecks = PlatformerEnemyDifficultyVerification.CheckDifficulty(manager, Check, Keys);
            while (difficultyChecks.MoveNext()) yield return difficultyChecks.Current;
            var platformChecks = PlatformerPlatformVerification.CheckPlatforms(manager, Check, Keys);
            while (platformChecks.MoveNext()) yield return platformChecks.Current;
            var progressionChecks = PlatformerProgressionVerification.CheckProgression(manager, Check, Keys);
            while (progressionChecks.MoveNext()) yield return progressionChecks.Current;
            var verticalChecks = PlatformerVerticalVerification.CheckVertical(manager, Check, Keys);
            while (verticalChecks.MoveNext()) yield return verticalChecks.Current;
        }

        static Button FindButton(GameObject panel, string name)
        {
            foreach (var button in panel.GetComponentsInChildren<Button>(true)) if (button.name == name) return button;
            throw new Exception("Button not found: " + name);
        }
        static void Click(GameObject panel, string name)
        {
            var button = FindButton(panel, name);
            Check(button.onClick.GetPersistentEventCount() == 1, name + " is bound through Inspector OnClick");
            button.onClick.Invoke();
        }


    }
}
