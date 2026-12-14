using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TreeClimb.Editor
{
    public static class PlatformerProgressionVerification
    {
        [MenuItem("Tree Climb/Verification/Gameplay/Verify Progression and Pause", false, 330)]
        public static void Run()
        {
            if (EditorApplication.isPlaying) return;
            SessionState.SetBool("TreeClimb.ProgressionOnly", true);
            PrototypeVerification.Run();
        }

        public static IEnumerator<float> CheckProgression(GameManager manager, Action<bool, string> check, Action<Key[]> keys)
        {
            var g = manager.platformGenerator;
            var tuning = new EnemyVerificationSettings(g);
            var p = manager.player;
            tuning.StaticMinimumScore = 0; tuning.MovingMinimumScore = int.MaxValue; tuning.ShootingMinimumScore = int.MaxValue;
            g.staticPlatformMinimumScore = 0; g.breakablePlatformMinimumScore = 500; g.movingPlatformMinimumScore = 2000;
            g.staticPlatformWeight = 55; g.breakablePlatformWeight = 25; g.movingPlatformWeight = 20;
            g.generationDistanceAhead = 6;
            g.seed = 321;
            tuning.SpawnChance = g.powerupSpawnChance = 0;
            p.moveSpeed = 6; p.windStrength = 0;
            manager.UseKeyboard(); keys(Array.Empty<Key>());
            manager.RestartRun(); p.Body.simulated = false;
            float startY = p.Body.position.y;
            yield return 0.06f;
            check(AllStatic(g.Platforms) && manager.Score == 0, "A fresh run generates only static platforms below the default unlock thresholds");
            var original = new List<Transform>(g.Platforms);
            var positions = g.Platforms.ConvertAll(t => t.position);
            g.breakablePlatformWeight = g.movingPlatformWeight = 10000;
            manager.RestartRun(); p.Body.simulated = false;
            yield return 0.06f;
            bool same = positions.Count == g.Platforms.Count;
            for (int i = 0; same && i < positions.Count; i++) same &= positions[i] == g.Platforms[i].position;
            check(same && AllStatic(g.Platforms), "Changing locked weights cannot change the normalized eligible selection or create empty spawns");
            float offsetSum = 0f; int offsetCount = 0;
            for (int i = 2; i < g.Platforms.Count; i++)
            { offsetSum += Mathf.Abs(g.GetHorizontalDelta(g.Platforms[i - 1].position.x, g.Platforms[i].position.x)); offsetCount++; }
            check(offsetCount > 0 && offsetSum / offsetCount >= g.minimumHorizontalOffset - 0.02f,
                "Generated static branches require meaningful horizontal offsets instead of a vertical stack");
            g.staticPlatformWeight = 0; g.breakablePlatformWeight = 1; g.movingPlatformWeight = 10000;
            SetScorePose(p, startY, 499, manager.scoreScale);
            g.generationDistanceAhead += 8;
            yield return 0.08f;
            check(manager.Score == 499 && AllStatic(g.Platforms), "At score 499 breakable and moving weights are both excluded");
            var before = new HashSet<Transform>(g.Platforms);
            SetScorePose(p, startY, 500, manager.scoreScale); g.generationDistanceAhead += 8;
            yield return 0.08f;
            var added = g.Platforms.FindAll(t => !before.Contains(t));
            check(manager.Score == 500 && added.Exists(t => t.GetComponent<PlatformerBreakablePlatform>() != null) &&
                !added.Exists(t => t.GetComponent<PlatformerMovingPlatform>() != null),
                "At score 500 the eligible breakable weight is used while moving remains locked");
            check(g.Platforms.TrueForAll(t => t != null) && new List<Transform>(before).TrueForAll(t => t != null && g.Platforms.Contains(t)),
                "Crossing an unlock threshold leaves already-generated branches in place");
            before = new HashSet<Transform>(g.Platforms);
            g.breakablePlatformWeight = 0; g.movingPlatformWeight = 1;
            SetScorePose(p, startY, 1999, manager.scoreScale); g.generationDistanceAhead += 8;
            yield return 0.08f;
            added = g.Platforms.FindAll(t => !before.Contains(t));
            check(manager.Score == 1999 && added.Count > 0 && AllStatic(added), "At score 1999 a locked-only weight configuration safely falls back to static");
            before = new HashSet<Transform>(g.Platforms);
            SetScorePose(p, startY, 2000, manager.scoreScale); g.generationDistanceAhead += 8;
            yield return 0.08f;
            added = g.Platforms.FindAll(t => !before.Contains(t));
            check(manager.Score == 2000 && added.Exists(t => t.GetComponent<PlatformerMovingPlatform>() != null),
                "Moving platforms become eligible exactly at score 2000");
            p.Body.position += Vector2.down * 4f; p.transform.position = p.Body.position; p.Body.linearVelocity = Vector2.down;
            g.generationDistanceAhead += 8;
            yield return 0.12f;
            check(manager.Score == 2000 && g.CurrentRunScore == 2000 && !manager.IsGameOver,
                "Falling preserves the highest run score and unlocked availability");
            float end = Time.time + 0.8f;
            while (Time.time < end) yield return 0.02f;
            int visible = 0;
            foreach (var branch in g.Platforms)
            { var v = manager.viewCamera.WorldToViewportPoint(branch.position); if (v.y >= 0 && v.y <= 1) visible++; }
            check(visible <= 14, "Measured portrait density: " + visible + " platforms; normal jump height " + p.JumpHeight.ToString("F2") +
                ", camera height " + (manager.viewCamera.orthographicSize * 2).ToString("F2") + " (reachability takes priority over 4-6)");

            g.generationDistanceAhead = 6; g.breakablePlatformMinimumScore = 100; g.movingPlatformMinimumScore = 300;
            manager.RestartRun(); p.Body.simulated = false;
            yield return 0.06f;
            check(manager.Score == 0 && AllStatic(g.Platforms), "Replay resets score progression and removes previously unlocked types");
            g.breakablePlatformWeight = 1; g.movingPlatformWeight = 0;
            SetScorePose(p, startY, 100, manager.scoreScale); g.generationDistanceAhead += 16;
            yield return 0.08f;
            check(manager.Score == 100 && g.Platforms.Exists(t => t.GetComponent<PlatformerBreakablePlatform>() != null),
                "Inspector threshold 100 unlocks breakables without a code change");
            g.breakablePlatformWeight = 0; g.movingPlatformWeight = 1;
            SetScorePose(p, startY, 300, manager.scoreScale); g.generationDistanceAhead += 8;
            yield return 0.08f;
            check(manager.Score == 300 && g.Platforms.Exists(t => t.GetComponent<PlatformerMovingPlatform>() != null),
                "Inspector threshold 300 unlocks movers without a code change");
            g.staticPlatformMinimumScore = g.breakablePlatformMinimumScore = g.movingPlatformMinimumScore = 99999;
            manager.RestartRun(); p.Body.simulated = false;
            yield return 0.06f;
            check(g.TotalSpawned > 2 && AllStatic(g.Platforms), "Static remains a safe fallback even when all weighted types are locked");

            // Real pause overlay and local simulation freeze, including a pending break.
            g.staticPlatformMinimumScore = g.breakablePlatformMinimumScore = g.movingPlatformMinimumScore = 0;
            g.generationDistanceAhead = 6;
            g.staticPlatformWeight = g.movingPlatformWeight = 0; g.breakablePlatformWeight = 1;
            g.powerupSpawnChance = tuning.SpawnChance = 1;
            manager.RestartRun();
            yield return 0.06f;
            var breaker = g.Platforms.Find(t => t.GetComponent<PlatformerBreakablePlatform>() != null).GetComponent<PlatformerBreakablePlatform>();
            g.breakablePlatformWeight = 0; g.movingPlatformWeight = 1; g.generationDistanceAhead += 16;
            yield return 0.06f;
            var mover = g.Platforms.Find(t => t.GetComponent<PlatformerMovingPlatform>() != null).GetComponent<PlatformerMovingPlatform>();
            var enemy = mover.GetComponentInChildren<PlatformEnemy>();
            check(!manager.debugControlsPanel.activeInHierarchy && !manager.pausePanel.activeSelf,
                "Normal gameplay hides control selection and the pause overlay");
            p.CollectBoost(); breaker.OnPlayerBounce();
            float globalScale = Time.timeScale;
            Click(manager.playingPanel, "Pause", check);
            Vector2 playerPosition = p.Body.position, velocity = p.Body.linearVelocity, moverPosition = mover.Body.position;
            Vector3 cameraPosition = manager.viewCamera.transform.position, enemyPosition = enemy.transform.localPosition;
            int score = manager.Score, spawned = g.TotalSpawned;
            check(manager.IsPaused && manager.pausePanel.activeSelf && !p.Body.simulated && !g.IsRunning && !manager.debugControlsPanel.activeInHierarchy,
                "Pause stops player simulation and generation with Debug Controls collapsed by default");
            keys(new[] { Key.D });
            yield return 0.3f;
            check(p.Body.position == playerPosition && mover.Body.position == moverPosition && enemy.transform.localPosition == enemyPosition &&
                manager.viewCamera.transform.position == cameraPosition && g.TotalSpawned == spawned && manager.Score == score && breaker != null,
                "Player, camera, movers, enemies, score, spawning and pending break timers remain frozen while paused");
            check(Time.timeScale == globalScale && p.HasBoost, "Pause preserves temporary powerups and does not alter global Time.timeScale");
            Click(manager.pausePanel, "Debug Controls", check);
            check(manager.debugControlsPanel.activeInHierarchy, "Debug Controls expands using an actual Inspector-bound button");
            Click(manager.debugControlsPanel, "Keyboard", check);
            check(p.controlMode == PlatformerControlMode.Keyboard, "Paused debug button selects Keyboard");
            Click(manager.debugControlsPanel, "Tilt", check);
            check(p.controlMode == PlatformerControlMode.DeviceTilt && manager.calibrateButton.activeInHierarchy, "Paused debug button selects Tilt and exposes calibration");
            Click(manager.debugControlsPanel, "Touch", check);
            check(p.controlMode == PlatformerControlMode.TouchButtons && manager.controlModeLabel.text.Contains("Touch") && !manager.touchControls.activeInHierarchy &&
                manager.Score == score && p.HasBoost, "Paused debug button selects Touch without restarting or showing live movement buttons");
            keys(Array.Empty<Key>());
            Click(manager.pausePanel, "Resume", check);
            check(!manager.IsPaused && p.Body.simulated && g.IsRunning && p.Body.linearVelocity == velocity && manager.touchControls.activeInHierarchy &&
                !manager.debugControlsPanel.activeInHierarchy, "Resume restores velocity and the same run with the selected Touch mode");
            yield return 0.2f;
            check(mover.Body.position != moverPosition && breaker == null && p.Body.position != playerPosition,
                "Gameplay and pending platform break timers continue after Resume");
            for (int i = 0; i < 3; i++)
            {
                manager.PauseRun();
                check(!manager.debugControlsPanel.activeInHierarchy, "Repeated pause starts with Debug Controls collapsed (" + i + ")");
                manager.ResumeRun();
                yield return 0.02f;
            }
            manager.showDebugControls = false; manager.PauseRun(); manager.ToggleDebugControls();
            check(!manager.debugToggleButton.activeInHierarchy && !manager.debugControlsPanel.activeInHierarchy && manager.pausePanel.activeSelf,
                "Debug controls can be hidden while Resume and Quit remain available");
            manager.ResumeRun(); manager.showDebugControls = true;
            manager.hideDebugControlsInReleaseBuilds = true; manager.PauseRun();
            check(manager.DebugControlsAvailable, "Editor retains debug access when the release-build hiding option is enabled");
            manager.RestartRun();
            check(!manager.IsPaused && p.Body.simulated && manager.Score == 0 && !manager.pausePanel.activeSelf,
                "Restart from pause resets local pause state without leaving physics frozen");
            int exits = 0, rewards = 0;
            Action onExit = () => exits++;
            Action<PlatformerRunResult> onResult = value => rewards++;
            manager.ExitRequested += onExit; manager.RunFinished += onResult;
            manager.PauseRun(); Click(manager.pausePanel, "Quit Minigame", check);
            check(exits == 1 && rewards == 0 && !manager.IsPaused && !p.Body.simulated && manager.State == PlatformerRunState.NotStarted && Time.timeScale == globalScale,
                "Paused Quit uses ExitRequested, awards no unfinished reward and restores the standalone Start screen");
            manager.ExitRequested -= onExit; manager.RunFinished -= onResult;
        }
        static void SetScorePose(PlayerController player, float startY, int score, float scale)
        {
            player.Body.simulated = false;
            player.Body.position = new Vector2(0, startY + (score + 0.1f) / scale);
            player.transform.position = player.Body.position;
            player.Body.linearVelocity = Vector2.up;
        }
        static bool AllStatic(List<Transform> branches) => branches.TrueForAll(t =>
            t != null && t.GetComponent<PlatformerMovingPlatform>() == null && t.GetComponent<PlatformerBreakablePlatform>() == null);
        static void Click(GameObject panel, string name, Action<bool, string> check)
        {
            foreach (var button in panel.GetComponentsInChildren<Button>(true))
            {
                if (button.name != name) continue;
                check(button.onClick.GetPersistentEventCount() == 1, name + " has a saved Inspector OnClick binding");
                button.onClick.Invoke(); return;
            }
            throw new Exception("Button missing: " + name);
        }
    }
}
