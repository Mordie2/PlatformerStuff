using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TreeClimb.Editor
{
    public static class EnemyDeathCinematicVerification
    {
        [MenuItem("Tree Climb/Verification/Enemies/Verify Enemy Death Cinematic", false, 380)]
        public static void RunDeathFocusVerification()
        {
            if (EditorApplication.isPlaying) return;
            SessionState.SetBool("TreeClimb.VerifyDeathFocus", true);
            PrototypeVerification.Run();
        }

        internal static IEnumerator<float> CheckDeathFocus(GameManager game, Action<bool, string> check, Action<Key[]> keys)
        {
            bool graphical = !Application.isBatchMode && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            var camera = game.viewCamera;
            var presentation = game.deathCinematic;
            var generator = game.platformGenerator;
            var results = UnityEngine.Object.FindFirstObjectByType<TreeClimbUI>().results;
            presentation.reducedMotion = false;
            presentation.allowSkipping = true;
            presentation.minimumSkipDelay = .02f;
            int deaths = 0, rewards = 0, starts = 0, focuses = 0, completions = 0;
            Vector2 subject = default;
            game.DeathOccurred += (_, __) => deaths++;
            game.RunFinished += _ => rewards++;
            game.DeathCinematicStarted += (_, pos) => { starts++; subject = pos; };
            game.EnemyFocusReached += _ => focuses++;
            game.DeathCinematicCompleted += () => completions++;
            var causes = new[] { ClimbDeathOrigin.StaticEnemy, ClimbDeathOrigin.MovingEnemy, ClimbDeathOrigin.ShootingEnemy,
                ClimbDeathOrigin.Projectile, ClimbDeathOrigin.Projectile };
            for (int i = 0; i < causes.Length; i++)
            {
                game.RestartRun();
                game.SetDesignerDifficulty(true, 0); // Keep real player preferences untouched.
                generator.ClearRun();
                generator.SetRunning(true);
                presentation.closeUpHold = i == 0 ? 8f : .4f;
                float size = camera.orthographicSize;
                Vector3 original = camera.transform.position;
                bool projectile = causes[i] == ClimbDeathOrigin.Projectile;
                bool distant = i == 4;
                Vector2 pos = (Vector2)original + new Vector2(i % 2 == 0 ? 2f : -2f, distant ? 3f * size : 1f);
                var prefab = causes[i] == ClimbDeathOrigin.StaticEnemy ? generator.staticEnemyPrefab :
                    causes[i] == ClimbDeathOrigin.MovingEnemy ? generator.movingEnemyPrefab : generator.shootingEnemyPrefab;
                var enemy = UnityEngine.Object.Instantiate(prefab, pos, Quaternion.identity, generator.transform);
                enemy.lethalStaticContact = true;
                Vector2 expected = enemy.GetComponentInChildren<SpriteRenderer>().bounds.center;
                Vector2 impact = projectile ? (Vector2)original : pos;
                game.player.ResetRun(impact, true);
                Physics2D.SyncTransforms();
                var collider = game.player.GetComponent<BoxCollider2D>();
                if (projectile)
                {
                    var shot = UnityEngine.Object.Instantiate(generator.enemyProjectilePrefab, impact, Quaternion.identity, generator.transform);
                    shot.Configure(enemy.GetComponent<PlatformEnemyShooter>(), enemy, generator, Vector2.zero, 2f, .18f);
                    shot.SendMessage("OnTriggerEnter2D", collider);
                    if (distant) expected = impact;
                }
                else enemy.SendMessage("OnTriggerEnter2D", collider);
                game.GameOver(); // Duplicate notification on the same tick.
                check(game.IsGameOver && game.LastDeathOrigin == causes[i] && deaths == i + 1 &&
                    game.LastResult.Value.XpReward == 0 && game.LastResult.Value.CollectibleReward == null && rewards == 0,
                    causes[i] + " finalizes one practice death at contact");
                check(!game.player.Body.simulated && !generator.IsRunning && game.IsDeathCinematicActive == graphical &&
                    results.activeSelf != graphical, "Local simulation stops and results respect presentation eligibility");
                if (!graphical) continue;
                check(starts == i + 1 && Vector2.Distance(subject, expected) < .02f, "Focused the captured killer or impact");
                int score = game.Score;
                float until = Time.realtimeSinceStartup + 4f;
                while (focuses <= i && Time.realtimeSinceStartup < until) yield return 0f;
                check(focuses == i + 1 && game.Score == score && !results.activeSelf &&
                    Vector2.Distance(camera.transform.position, expected) < .02f &&
                    Mathf.Abs(camera.orthographicSize - size * presentation.closeUpSize) < .01f, "Close-up centres and holds the killer");
                if (i == 0) keys(new[] { Key.R }); // A missed skip cannot finish the eight-second hold by the deadline.
                while (game.IsDeathCinematicActive && Time.realtimeSinceStartup < until) yield return 0f;
                if (i == 0) { keys(Array.Empty<Key>()); yield return .03f; }
                check(results.activeSelf && game.IsGameOver && completions == i + 1,
                    "Results open once, with no restart from the skip press");
                game.RestartRun();
                check(camera.transform.position == original && Mathf.Approximately(camera.orthographicSize, size) &&
                    game.player.Body.simulated && generator.IsRunning, "Restart restores camera and gameplay");
            }
            game.RestartRun();
            game.SetDesignerDifficulty(true, 0);
            game.player.Body.position = game.StartingPosition + Vector2.down * (game.deathFallDistance + 2f);
            yield return .08f;
            check(game.LastDeathOrigin == ClimbDeathOrigin.Fall && !game.IsDeathCinematicActive && results.activeSelf, "Falling opens results immediately");
            game.QuitRun();
        }
    }
}
