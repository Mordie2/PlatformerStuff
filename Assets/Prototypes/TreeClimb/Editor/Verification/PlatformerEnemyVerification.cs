using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TreeClimb.Editor
{
    public static class PlatformerEnemyVerification
    {
        [MenuItem("Tree Climb/Verification/Enemies/Verify Static Enemies", false, 340)]
        public static void Run()
        {
            if (EditorApplication.isPlaying) return;
            SessionState.SetBool("TreeClimb.EnemiesOnly", true);
            PrototypeVerification.Run();
        }
        public static IEnumerator<float> CheckEnemies(GameManager manager, Action<bool, string> check, Action<Key[]> keys)
        {
            var g = manager.platformGenerator;
            var tuning = new EnemyVerificationSettings(g);
            var p = manager.player;
            string generatorSettings = JsonUtility.ToJson(g), playerSettings = JsonUtility.ToJson(p);
            float deathDistance = manager.deathFallDistance;
            manager.UseKeyboard(); keys(Array.Empty<Key>());
            try
            {
                check(g.staticEnemyPrefab != null && g.staticEnemyPrefab.GetComponent<Rigidbody2D>() == null &&
                    g.staticEnemyPrefab.GetComponent<BoxCollider2D>().isTrigger, "Static enemy prefab is assigned, trigger-only and has no independent Rigidbody");
                manager.deathFallDistance = 1000f;
                g.seed = 7823;
                tuning.StaticMinimumScore = 0; tuning.MovingMinimumScore = int.MaxValue; tuning.ShootingMinimumScore = int.MaxValue; g.generationDistanceAhead = 30;
                g.staticPlatformMinimumScore = g.breakablePlatformMinimumScore = g.movingPlatformMinimumScore = 0;
                g.staticPlatformWeight = 1; g.movingPlatformWeight = g.breakablePlatformWeight = 0;
                g.powerupSpawnChance = tuning.SpawnChance = 0;
                g.horizontalKnockback = 2; g.verticalKnockback = 1.5f; g.enemyKnockbackCooldown = 0.8f;
                manager.RestartRun(); p.Body.simulated = false;
                yield return 0.04f;
                var positions = g.Platforms.ConvertAll(t => t.position);
                tuning.SpawnChance = 1;
                manager.RestartRun(); p.Body.simulated = false;
                yield return 0.06f;
                bool same = g.Platforms.Count == positions.Count, bounded = true;
                for (int i = 0; same && i < positions.Count; i++) same &= positions[i] == g.Platforms[i].position;
                var enemies = UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None);
                foreach (var item in enemies)
                {
                    var platform = item.transform.parent.GetComponent<BoxCollider2D>();
                    var shape = item.GetComponent<BoxCollider2D>();
                    bounded &= shape.bounds.min.x >= platform.bounds.min.x - 0.001f && shape.bounds.max.x <= platform.bounds.max.x + 0.001f &&
                        shape.bounds.min.x >= -p.horizontalLimit && shape.bounds.max.x <= p.horizontalLimit && Mathf.Abs(shape.bounds.min.y - platform.bounds.max.y) < 0.01f;
                }
                check(same && enemies.Length > 8 && bounded, "Frequent enemies use existing platforms, preserve every spawn position/count and fit their supporting surfaces/play bounds");
                var enemy = enemies[0];
                var support = enemy.transform.parent.GetComponent<BoxCollider2D>();
                check(enemy.Type == PlatformEnemyType.Static && !enemy.IsLethal && !enemy.CanBeStomped && enemy.IsAlive,
                    "Static enemy identifies its type and cannot be lethal or stomped");
                g.enabled = false;
                foreach (var branch in g.Platforms)
                {
                    branch.GetComponent<BoxCollider2D>().enabled = false;
                    foreach (var other in branch.GetComponentsInChildren<PlatformEnemy>()) other.GetComponent<BoxCollider2D>().enabled = other == enemy;
                }
                p.gravityScale = p.acceleration = p.deceleration = p.windStrength = 0;
                p.horizontalLimit = 100; p.screenWrapping = false;
                var shapeEnemy = enemy.GetComponent<BoxCollider2D>();
                Vector2 center = enemy.transform.position;
                enemy.Configure(0, 0, 20);
                p.ResetRun(center + new Vector2(0.1f, 0.1f), true);
                p.Body.linearVelocity = new Vector2(1, 3);
                yield return 0.04f;
                check((p.Body.linearVelocity - new Vector2(1, 3)).sqrMagnitude < 0.001f && p.IsAlive && enemy.IsAlive,
                    "Zero knockback has no velocity, bounce, death or enemy-destruction effect");
                check(p.TryApplyEnemyKnockback(center.x, 2, 1.5f, 0.8f), "A zero-strength contact does not consume the player's enemy cooldown");
                Place(p, center + Vector2.up * 10);
                yield return 0.04f;
                enemy.Configure(2, 1.5f, 0.8f);
                // Large trigger keeps this controlled fixture in one continuous overlap.
                shapeEnemy.size = Vector2.one * 30;
                p.ResetRun(center + new Vector2(0.1f, 0.1f), true);
                yield return 0.04f;
                check((p.Body.linearVelocity - new Vector2(2, -1.5f)).sqrMagnitude < 0.001f && !manager.IsGameOver,
                    "Actual static-enemy contact applies the configured small impulse and never directly ends the run");
                Vector3 local = enemy.transform.localPosition;
                var second = UnityEngine.Object.Instantiate(g.staticEnemyPrefab, enemy.transform.position, Quaternion.identity, enemy.transform.parent);
                second.Configure(2, 1.5f, 0.8f);
                yield return 0.04f;
                check((p.Body.linearVelocity - new Vector2(2, -1.5f)).sqrMagnitude < 0.001f,
                    "The player-wide cooldown prevents two overlapping enemies from stacking knockback");
                UnityEngine.Object.Destroy(second.gameObject);
                float until = Time.time + 1.05f;
                while (Time.time < until) yield return 0.02f;
                check((p.Body.linearVelocity - new Vector2(2, -1.5f)).sqrMagnitude < 0.001f && enemy.transform.localPosition == local,
                    "Continuous overlap beyond cooldown produces only one hit and the enemy never patrols");
                Place(p, center + Vector2.up * 10);
                yield return 0.04f;
                Place(p, center + new Vector2(-0.1f, 0.1f)); p.Body.linearVelocity = Vector2.zero;
                yield return 0.04f;
                check((p.Body.linearVelocity - new Vector2(-2, -1.5f)).sqrMagnitude < 0.001f,
                    "A fresh contact after cooldown knocks away on the opposite side");
                manager.PauseRun(); Vector2 pausedVelocity = p.Body.linearVelocity;
                yield return 0.85f;
                manager.ResumeRun();
                yield return 0.04f;
                check((p.Body.linearVelocity - pausedVelocity).sqrMagnitude < 0.001f,
                    "Pause/resume preserves contact gating and cannot restart a knockback loop");
                Place(p, center + Vector2.up * 10);
                yield return 0.04f;
                Place(p, center + new Vector2(0.1f, 0.1f)); p.Body.linearVelocity = Vector2.zero;
                yield return 0.04f;
                check(p.Body.linearVelocity.sqrMagnitude < 0.001f,
                    "Enemy cooldown uses minigame time and does not expire while paused");
                Place(p, center + Vector2.up * 10);
                yield return 0.04f;
                shapeEnemy.size = Vector2.one;
                enemy.Configure(0, 0, 0);
                int score = manager.Score;
                p.ResetRun(center + Vector2.up * 0.55f, true); p.Body.linearVelocity = Vector2.down * 4;
                yield return 0.12f;
                check(enemy != null && enemy.IsAlive && p.IsAlive && p.BounceCount == 0 && manager.Score == score,
                    "Falling onto a static enemy cannot stomp/kill it, bounce off its trigger, award points or cause Game Over");
                p.gravityScale = 3; p.acceleration = 40; p.deceleration = 48;
                enemy.Configure(2, 1.5f, 0.8f); support.enabled = true;
                p.ResetRun(new Vector2(center.x + 0.15f, support.bounds.max.y + 0.325f + 0.02f), true);
                p.Body.linearVelocity = Vector2.down;
                until = Time.time + 0.4f;
                while (p.BounceCount == 0 && Time.time < until) yield return 0.02f;
                check(p.BounceCount == 1 && p.Body.linearVelocity.y > 0 && enemy.IsAlive && Mathf.Approximately(p.LastBounceSpeed, p.bounceSpeed),
                    "Static enemy contact cannot suppress the supporting platform's normal automatic bounce");
                keys(new[] { Key.D });
                yield return 0.2f;
                check(p.IsAlive && p.Body.linearVelocity.x > 0 && p.Body.position.y > support.bounds.max.y + 0.7f,
                    "The player separates into a full jump and regains normal steering after knockback");
                keys(Array.Empty<Key>());
                JsonUtility.FromJsonOverwrite(playerSettings, p);
                g.enabled = true;
                g.staticPlatformWeight = g.breakablePlatformWeight = 0; g.movingPlatformWeight = 1;
                g.platformMovementSpeed = 0.7f; g.HorizontalTravelRange = 0.5f; g.VerticalTravelRange = 0.2f;
                foreach (float chance in new[] { 1f, 0f })
                {
                    g.horizontalMovementChance = chance;
                    manager.RestartRun(); p.Body.simulated = false;
                    yield return 0.06f;
                    enemy = Array.Find(UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None), e => e.transform.parent.GetComponent<PlatformerMovingPlatform>() != null);
                    local = enemy.transform.localPosition; Vector3 world = enemy.transform.position;
                    float greatestMotion = 0f;
                    bool attached = true;
                    until = Time.time + 0.75f;
                    while (Time.time < until)
                    {
                        yield return 0.02f;
                        greatestMotion = Mathf.Max(greatestMotion, Vector3.Distance(world, enemy.transform.position));
                        attached &= enemy.transform.localPosition == local && Vector3.Distance(enemy.transform.position, enemy.transform.parent.TransformPoint(local)) < 0.001f;
                    }
                    check(attached && greatestMotion > 0.01f,
                        "Static enemy follows its " + (chance == 1 ? "horizontal" : "vertical") + " moving parent without independent movement (observed travel=" + greatestMotion + ")");
                }
                var oldEnemies = UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None);
                g.movingPlatformWeight = 0; g.breakablePlatformWeight = 1;
                manager.RestartRun(); p.Body.simulated = false;
                yield return 0.06f;
                check(Array.TrueForAll(oldEnemies, e => e == null), "Replay destroys every enemy from the previous run");
                enemy = UnityEngine.Object.FindFirstObjectByType<PlatformEnemy>();
                var breaker = enemy.transform.parent.GetComponent<PlatformerBreakablePlatform>();
                breaker.OnPlayerBounce();
                yield return g.platformBreakDelay + 0.08f;
                check(enemy == null && breaker == null, "Consumed breakable platforms destroy their static enemies after the existing break delay");
                g.breakablePlatformWeight = 0; g.staticPlatformWeight = 1;
                manager.RestartRun(); p.Body.simulated = false;
                yield return 0.06f;
                enemy = UnityEngine.Object.FindFirstObjectByType<PlatformEnemy>();
                float cutoff = enemy.transform.parent.position.y + g.platformCleanupDistance + 0.5f;
                Place(p, new Vector2(0, cutoff));
                yield return 0.08f;
                check(enemy == null, "High-water platform cleanup destroys its static enemy children");
                manager.QuitRun();
                yield return 0.04f;
                check(UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None).Length == 0,
                    "Quit leaves no live enemies and retains the existing Start-screen behavior");
            }
            finally
            {
                keys(Array.Empty<Key>());
                g.enabled = true;
                JsonUtility.FromJsonOverwrite(generatorSettings, g);
                JsonUtility.FromJsonOverwrite(playerSettings, p);
                manager.deathFallDistance = deathDistance;
            }
        }
        static void Place(PlayerController player, Vector2 position)
        {
            player.Body.position = position;
            player.transform.position = position;
            Physics2D.SyncTransforms();
        }
    }
}
