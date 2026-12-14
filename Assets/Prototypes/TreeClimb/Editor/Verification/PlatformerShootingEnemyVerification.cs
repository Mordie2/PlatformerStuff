using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TreeClimb.Editor
{
    public static class PlatformerShootingEnemyVerification
    {
        [MenuItem("Tree Climb/Verification/Enemies/Verify Shooting Enemies", false, 360)]
        public static void Run()
        {
            if (EditorApplication.isPlaying) return;
            SessionState.SetBool("TreeClimb.ShootingOnly", true); PrototypeVerification.Run();
        }
        public static IEnumerator<float> CheckShooting(GameManager manager, Action<bool, string> check, Action<Key[]> keys)
        {
            var g = manager.platformGenerator;
            var tuning = new EnemyVerificationSettings(g); var p = manager.player;
            string gs = JsonUtility.ToJson(g), ps = JsonUtility.ToJson(p);
            var follow = manager.viewCamera.GetComponent<CameraController>(); bool followEnabled = follow.enabled;
            float death = manager.deathFallDistance;
            var trace = new List<string> { "case,time,shots,timer,projectiles" };
            manager.UseKeyboard(); keys(Array.Empty<Key>());
            try
            {
                check(g.shootingEnemyPrefab != null && g.enemyProjectilePrefab != null && g.shootingEnemyPrefab.Type == PlatformEnemyType.Shooting &&
                    g.enemyProjectilePrefab.GetComponent<Rigidbody2D>().bodyType == RigidbodyType2D.Kinematic && g.enemyProjectilePrefab.GetComponent<BoxCollider2D>().isTrigger,
                    "Shooting enemy/projectile prefabs are assigned with a stationary lethal shooter and independent kinematic trigger projectile");
                manager.deathFallDistance = 1000; tuning.SpawnChance = g.powerupSpawnChance = 0;
                Prepare(manager);
                // Opposing velocity used to cancel the additive hit. Keep counter-steering held through the suppression period.
                p.gravityScale = p.deceleration = 0; p.acceleration = 40; p.windStrength = 0;
                p.ResetRun(new Vector2(0, 20), true); p.Body.linearVelocity = new Vector2(6, 10);
                check(p.TryApplyEnemyKnockback(1, 6, 4, 0.8f, 0.2f) && p.Body.linearVelocity.x <= -6 && Mathf.Abs(p.Body.linearVelocity.y - 6) < 0.001f,
                    "Strong static knockback guarantees outward speed despite opposing incoming velocity and applies the configured downward change");
                keys(new[] { Key.D }); float startX = p.Body.position.x;
                yield return 0.16f;
                check(p.IsAlive && !manager.IsGameOver && p.Body.linearVelocity.x <= -5.99f && p.Body.position.x < startX - 0.75f,
                    "Counter-steering cannot erase the visible knockback during configurable suppression");
                yield return 0.24f;
                check(p.Body.linearVelocity.x > -5 && p.IsAlive, "Normal steering resumes after suppression and the player remains recoverable");
                keys(Array.Empty<Key>()); JsonUtility.FromJsonOverwrite(ps, p);

                Prepare(manager); var support = MakePlatform(g, null); var enemy = MakeShooter(g, support, 5);
                var shooter = enemy.GetComponent<PlatformEnemyShooter>(); Vector3 local = enemy.transform.localPosition;
                yield return 4.85f;
                check(shooter.ShotsFired == 0 && enemy.transform.localPosition == local, "Default shooter stays fixed relative to its platform and waits the five-second GDD interval");
                yield return 0.22f;
                check(shooter.ShotsFired == 1 && shooter.ActiveProjectileCount == 1, "Default five-second interval fires exactly one shot without an initial burst");
                var shot = UnityEngine.Object.FindFirstObjectByType<EnemyProjectile>();
                Vector2 velocity = shot.Velocity, shotStart = shot.Body.position;
                float step = Time.fixedTime;
                p.Body.position = new Vector2(-2, 23); p.transform.position = p.Body.position;
                yield return 0.14f;
                check(Vector2.Distance(shot.Body.position, shotStart + velocity * (Time.fixedTime - step)) < 0.04f && shot.Velocity == velocity && velocity.x > 0 && Mathf.Abs(velocity.y) < 0.01f,
                    "Projectile aims at the fire-time player position and travels straight without homing after the player moves");
                check(!shot.transform.IsChildOf(support) && shot.transform.parent == g.transform, "A travelling projectile is independent of its owning platform hierarchy");
                trace.Add("default," + Time.time + "," + shooter.ShotsFired + "," + shooter.TimeUntilNextShot + "," + shooter.ActiveProjectileCount);

                // Timer and projectile age/position freeze together; resuming does not reset/catch up.
                shooter.Configure(g.enemyProjectilePrefab, 0.3f, 2, 6, 0.18f, 7);
                yield return 0.12f;
                manager.PauseRun(); float timer = shooter.TimeUntilNextShot, life = shot.RemainingLifetime; Vector2 pausedPosition = shot.Body.position;
                yield return 0.35f;
                check(Mathf.Abs(timer - shooter.TimeUntilNextShot) < 0.001f && shot.Body.position == pausedPosition && Mathf.Abs(life - shot.RemainingLifetime) < 0.001f,
                    "Pause freezes shooting progress, projectile travel and projectile lifetime without changing global time scale");
                manager.ResumeRun(); p.Body.simulated = false;
                yield return Mathf.Max(0.01f, timer - 0.04f);
                check(shooter.ShotsFired == 0, "Resume retains the remaining firing delay rather than firing a duplicate shot immediately");
                yield return 0.08f;
                check(shooter.ShotsFired == 1, "Resume fires once when the preserved delay expires, without resetting the interval");
                shooter.StopAttacking(); yield return 0.02f;
                check(UnityEngine.Object.FindObjectsByType<EnemyProjectile>(FindObjectsSortMode.None).Length == 0, "Stopping an attack immediately clears all owned travelling projectiles");

                Prepare(manager); support = MakePlatform(g, null); enemy = MakeShooter(g, support, 0.15f); shooter = enemy.GetComponent<PlatformEnemyShooter>();
                shooter.maximumShootingDistance = 1; yield return 0.22f;
                check(shooter.ShotsFired == 0, "Targets beyond maximum shooting distance cannot draw fire");
                shooter.maximumShootingDistance = 7; manager.viewCamera.transform.position = new Vector3(0, 80, -10);
                yield return 0.22f;
                check(shooter.ShotsFired == 0, "Off-screen enemies do not charge or fire unexpected distant shots");
                manager.viewCamera.transform.position = new Vector3(0, 20, -10); p.gameObject.SetActive(false);
                yield return 0.22f;
                check(shooter.ShotsFired == 0, "Inactive players cannot be targeted");
                p.gameObject.SetActive(true); p.Body.simulated = false;
                yield return 0.18f;
                check(shooter.ShotsFired == 1, "Shooting begins only after an active visible player is in range");
                manager.GameOver(); int fired = shooter.ShotsFired;
                yield return 0.25f;
                check(shooter.ShotsFired == fired && UnityEngine.Object.FindObjectsByType<EnemyProjectile>(FindObjectsSortMode.None).Length == 0,
                    "Game Over stops firing and removes in-flight projectiles");
                manager.QuitRun(); support = MakePlatform(g, null); enemy = MakeShooter(g, support, 0.1f); shooter = enemy.GetComponent<PlatformEnemyShooter>();
                yield return 0.2f;
                check(shooter.ShotsFired == 0 && manager.State == PlatformerRunState.NotStarted, "Start-screen enemies cannot shoot");

                foreach (var axis in new[] { PlatformerMovementAxis.Horizontal, PlatformerMovementAxis.Vertical })
                {
                    Prepare(manager); support = MakePlatform(g, axis); enemy = MakeShooter(g, support, 0.1f); shooter = enemy.GetComponent<PlatformEnemyShooter>();
                    local = enemy.transform.localPosition; Vector3 start = enemy.transform.position;
                    yield return 0.14f;
                    shot = UnityEngine.Object.FindFirstObjectByType<EnemyProjectile>(); shotStart = shot.Body.position; velocity = shot.Velocity; step = Time.fixedTime;
                    yield return 0.3f;
                    check(enemy.transform.localPosition == local && Vector3.Distance(start, enemy.transform.position) > 0.02f &&
                        !shot.transform.IsChildOf(support) && Vector2.Distance(shot.Body.position, shotStart + velocity * (Time.fixedTime - step)) < 0.05f,
                        "Shooting enemy follows its " + axis + " moving platform while fired projectiles do not inherit or double-count parent motion");
                }
                Prepare(manager); support = MakePlatform(g, null); enemy = MakeShooter(g, support, 100); shooter = enemy.GetComponent<PlatformEnemyShooter>();
                shot = MakeShot(g, enemy, new Vector2(0, 20.8f), Vector2.down * 3, 3);
                yield return 0.5f;
                check(shot != null && shot.Body.position.y < support.GetComponent<BoxCollider2D>().bounds.min.y - 0.4f && enemy.IsAlive,
                    "Projectile triggers pass through their source enemy and supporting platform without a bounce or blockage (y=" + (shot != null ? shot.Body.position.y.ToString() : "removed") + ")");
                shot.Despawn();
                shot = MakeShot(g, enemy, new Vector2(1, 21), Vector2.right, 0.12f);
                yield return 0.2f;
                check(shot == null && shooter.ActiveProjectileCount == 0 && manager.EnemyBonusScore == 0, "Projectile lifetime expiry removes ownership references without a score reward");
                shot = MakeShot(g, enemy, new Vector2(p.horizontalLimit + 2.5f, 20), Vector2.right, 20);
                yield return 0.04f;
                check(shot == null, "Projectile leaving the useful gameplay area is removed before its lifetime expires");

                Prepare(manager); support = MakePlatform(g, null); enemy = MakeShooter(g, support, 100);
                p.gravityScale = 0; p.ResetRun(new Vector2(2, 21), true); p.Body.linearVelocity = Vector2.down * 2;
                var duplicate = p.gameObject.AddComponent<BoxCollider2D>(); duplicate.size = Vector2.one;
                shot = MakeShot(g, enemy, new Vector2(2, 21 - 0.325f - 0.09f - 0.02f), Vector2.up * 2, 3);
                int completed = 0; Action<PlatformerRunResult> finished = value => completed++;
                manager.RunFinished += finished;
                yield return 0.12f;
                manager.RunFinished -= finished; UnityEngine.Object.Destroy(duplicate);
                check(manager.IsGameOver && completed == 1 && p.BounceCount == 0 && manager.EnemyBonusScore == 0 && shot == null,
                    "Projectile contact is lethal even from above, cannot be stomped, gives no points and completes the run only once with duplicate contacts");
                JsonUtility.FromJsonOverwrite(ps, p);

                for (int mode = 0; mode < 3; mode++)
                {
                    Prepare(manager); support = MakePlatform(g, mode == 0 ? (PlatformerMovementAxis?)null : mode == 1 ? PlatformerMovementAxis.Horizontal : PlatformerMovementAxis.Vertical);
                    enemy = MakeShooter(g, support, 0.1f); shooter = enemy.GetComponent<PlatformEnemyShooter>();
                    p.ResetRun(new Vector2(0, 40), true); p.Body.simulated = false; p.Body.linearVelocity = Vector2.up;
                    yield return 0.04f;
                    int heightScore = manager.HeightScore; float maximum = manager.MaximumHeight;
                    p.ResetRun(new Vector2(3, 20.3f), true); p.Body.simulated = false;
                    yield return 0.14f;
                    check(shooter.ActiveProjectileCount > 0, "Shooter fixture has an in-flight projectile before stomp cleanup");
                    var eb = enemy.GetComponent<BoxCollider2D>().bounds;
                    p.ResetRun(new Vector2(eb.center.x, eb.max.y + 0.325f + 0.035f), true); p.Body.linearVelocity = Vector2.down * 4;
                    if (mode == 0) MakeShot(g, enemy, p.Body.position, Vector2.zero, 3); // Same-step shot/owner contact must keep stomp priority.
                    yield return 0.04f; p.Body.simulated = false;
                    check(!manager.IsGameOver && manager.EnemyBonusScore == 100 && p.BounceCount == 1 && Mathf.Approximately(p.LastBounceSpeed, 14) &&
                        manager.HeightScore == heightScore && manager.MaximumHeight == maximum && UnityEngine.Object.FindObjectsByType<EnemyProjectile>(FindObjectsSortMode.None).Length == 0,
                        "Shared shooting-enemy stomp " + mode + " gives one configured bounce/100 bonus, preserves height, and immediately clears every owned shot without Game Over");
                    yield return 0.1f;
                    check(enemy == null && manager.EnemyBonusScore == 100 && !manager.IsGameOver, "Defeated shooting enemy cannot fire, damage or reward again");
                }
                foreach (string contact in new[] { "side", "bottom", "ascending", "corner" })
                {
                    Prepare(manager); support = MakePlatform(g, null); enemy = MakeShooter(g, support, 100);
                    var eb = enemy.GetComponent<BoxCollider2D>().bounds; p.gravityScale = 0;
                    Vector2 pose = new Vector2(eb.max.x + 0.275f + 0.02f, eb.center.y), velocityContact = Vector2.left * 4;
                    if (contact == "bottom") { pose = new Vector2(eb.center.x, eb.min.y - 0.325f - 0.02f); velocityContact = Vector2.up * 4; }
                    if (contact == "ascending") { pose = new Vector2(eb.center.x, eb.max.y + 0.325f - 0.05f); velocityContact = Vector2.up * 2; }
                    if (contact == "corner") { pose = new Vector2(eb.max.x + 0.275f + 0.03f, eb.max.y + 0.325f + 0.02f); velocityContact = new Vector2(-6, -3); }
                    p.ResetRun(pose, true); p.Body.linearVelocity = velocityContact;
                    p.TryApplyEnemyKnockback(pose.x - 1, 0, 0.001f, 20);
                    yield return 0.12f;
                    check(manager.IsGameOver && manager.EnemyBonusScore == 0 && enemy.IsAlive, "Shared shooting-enemy " + contact + " contact is lethal and cannot award a stomp or be masked by static cooldown");
                    JsonUtility.FromJsonOverwrite(ps, p);
                }
                foreach (string removal in new[] { "break", "cleanup", "restart", "quit" })
                {
                    Prepare(manager); support = MakePlatform(g, null); enemy = MakeShooter(g, support, 100);
                    shot = MakeShot(g, enemy, new Vector2(1, 21), Vector2.right, 20);
                    if (removal == "break") support.gameObject.AddComponent<PlatformerBreakablePlatform>().OnPlayerBounce();
                    if (removal == "cleanup") { g.enabled = true; p.Body.position = new Vector2(0, 20 + g.platformCleanupDistance + 1); p.transform.position = p.Body.position; }
                    if (removal == "restart") { manager.RestartRun(); p.Body.simulated = false; }
                    if (removal == "quit") manager.QuitRun();
                    yield return 0.22f;
                    check(enemy == null && shot == null && UnityEngine.Object.FindObjectsByType<EnemyProjectile>(FindObjectsSortMode.None).Length == 0 && manager.EnemyBonusScore == 0,
                        "Owner/platform " + removal + " clears independent projectiles and enemies without kill score");
                }

                // GDD boundary and weighted eligibility with actual generated branch slots.
                follow.enabled = followEnabled;
                g.enabled = true; tuning.SpawnChance = 1; g.powerupSpawnChance = 0; g.generationDistanceAhead = 40; g.seed = 9846;
                tuning.StaticMinimumScore = 1000; tuning.MovingMinimumScore = 2000; tuning.ShootingMinimumScore = 3000;
                tuning.StaticWeight = tuning.MovingWeight = 0; tuning.ShootingWeight = 1; g.enemyFireInterval = 100;
                g.staticPlatformMinimumScore = g.movingPlatformMinimumScore = g.breakablePlatformMinimumScore = 0;
                g.staticPlatformWeight = 55; g.movingPlatformWeight = 20; g.breakablePlatformWeight = 25;
                foreach (int score in new[] { 2999, 3000 })
                {
                    manager.RestartRun(); p.Body.simulated = false;
                    Vector2 start = p.Body.position;
                    p.Body.position = new Vector2(0, start.y + (score + 0.1f) / manager.scoreScale); p.transform.position = p.Body.position; p.Body.linearVelocity = Vector2.up;
                    yield return 0.08f;
                    var enemies = UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None);
                    check(manager.Score == score && (score == 2999 ? enemies.Length == 0 : enemies.Length > 3 && Array.TrueForAll(enemies, e => e.Type == PlatformEnemyType.Shooting)),
                        "Shooting enemy unlock boundary " + score + " excludes locked weights and selects only unlocked configured types");
                }
                var generated = UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None);
                bool placement = true;
                foreach (var item in generated)
                {
                    var eb = item.GetComponent<BoxCollider2D>().bounds; var supportShape = item.transform.parent.GetComponent<BoxCollider2D>(); var pb = supportShape.bounds;
                    float playerWidth = p.GetComponent<BoxCollider2D>().size.x * Mathf.Abs(p.transform.lossyScale.x);
                    placement &= item.transform.parent.GetComponentsInChildren<PlatformEnemy>().Length == 1 && item.GetComponent<PlatformEnemyShooter>() != null &&
                        item.transform.parent.GetComponentInChildren<LeafPowerup>() == null && pb.size.x - eb.size.x >= playerWidth + 0.14f &&
                        eb.min.x >= pb.min.x - 0.02f && eb.max.x <= pb.max.x + 0.02f && eb.min.x >= -p.horizontalLimit - 0.02f && eb.max.x <= p.horizontalLimit + 0.02f;
                }
                check(placement, "Generated shooters use one existing branch slot, fit parent/play bounds and retain a full safe landing strip without powerup overlap");
                int count = g.TotalSpawned;
                g.powerupSpawnChance = 1;
                manager.RestartRun(); p.Body.simulated = false;
                Vector2 initial = p.Body.position; p.Body.position = new Vector2(0, initial.y + 3000.1f / manager.scoreScale); p.transform.position = p.Body.position; p.Body.linearVelocity = Vector2.up;
                yield return 0.08f;
                check(UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None).Length == 0 && g.TotalSpawned == count,
                    "Powerup-overlapping shooter placements are skipped without adding or changing platform rows");
                g.powerupSpawnChance = 0; tuning.StaticWeight = tuning.MovingWeight = tuning.ShootingWeight = 1;
                var seen = new HashSet<PlatformEnemyType>();
                for (int seed = 1; seed <= 4; seed++)
                {
                    g.seed = seed; manager.RestartRun(); p.Body.simulated = false;
                    initial = p.Body.position; p.Body.position = new Vector2(0, initial.y + 3000.1f / manager.scoreScale); p.transform.position = p.Body.position; p.Body.linearVelocity = Vector2.up;
                    yield return 0.08f;
                    foreach (var item in UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None)) seen.Add(item.Type);
                }
                check(seen.Count == 3, "Relative weights include static, moving and shooting enemies once all three score gates are unlocked");
                manager.QuitRun(); yield return 0.04f;
                check(UnityEngine.Object.FindObjectsByType<EnemyProjectile>(FindObjectsSortMode.None).Length == 0, "Final Quit leaves no projectile objects or active owner references");
                System.IO.Directory.CreateDirectory("Logs/ShootingEnemyReview"); System.IO.File.WriteAllLines("Logs/ShootingEnemyReview/Timing.csv", trace);
            }
            finally
            {
                p.gameObject.SetActive(true); g.enabled = true; follow.enabled = followEnabled; keys(Array.Empty<Key>());
                JsonUtility.FromJsonOverwrite(gs, g); JsonUtility.FromJsonOverwrite(ps, p); manager.deathFallDistance = death;
            }
        }
        static void Prepare(GameManager manager)
        {
            var g = manager.platformGenerator;
            var tuning = new EnemyVerificationSettings(g);
            g.enabled = true; tuning.SpawnChance = g.powerupSpawnChance = 0;
            manager.RestartRun(); manager.player.Body.simulated = false;
            foreach (var branch in g.Platforms) branch.GetComponent<BoxCollider2D>().enabled = false;
            g.enabled = false;
            manager.viewCamera.GetComponent<CameraController>().enabled = false; manager.viewCamera.transform.position = new Vector3(0, 20, -10);
            manager.player.ResetRun(new Vector2(3, 20.3f), true); manager.player.Body.simulated = false;
        }
        static Transform MakePlatform(PlatformGenerator g, PlatformerMovementAxis? axis)
        {
            var branch = UnityEngine.Object.Instantiate(g.platformPrefab, new Vector2(0, 20), Quaternion.identity, g.transform);
            g.Platforms.Add(branch.transform);
            if (axis.HasValue) branch.AddComponent<PlatformerMovingPlatform>().Configure(axis.Value, 0.6f, 0.2f, g.player.horizontalLimit);
            return branch.transform;
        }
        static PlatformEnemy MakeShooter(PlatformGenerator g, Transform support, float interval)
        {
            var enemy = UnityEngine.Object.Instantiate(g.shootingEnemyPrefab);
            var shape = support.GetComponent<BoxCollider2D>();
            float top = support.TransformPoint(shape.offset + Vector2.up * shape.size.y * 0.5f).y;
            enemy.transform.position = new Vector2(support.position.x, top + 0.175f); enemy.transform.SetParent(support, true);
            enemy.ConfigureShooting(14, 100); enemy.GetComponent<PlatformEnemyShooter>().Configure(g.enemyProjectilePrefab, interval, 2, 6, 0.18f, 7);
            Physics2D.SyncTransforms(); return enemy;
        }
        static EnemyProjectile MakeShot(PlatformGenerator g, PlatformEnemy enemy, Vector2 position, Vector2 velocity, float lifetime)
        {
            var shot = UnityEngine.Object.Instantiate(g.enemyProjectilePrefab, position, Quaternion.identity, g.transform);
            shot.Configure(enemy.GetComponent<PlatformEnemyShooter>(), enemy, g, velocity, lifetime, 0.18f);
            Physics2D.SyncTransforms(); return shot;
        }
    }
}
