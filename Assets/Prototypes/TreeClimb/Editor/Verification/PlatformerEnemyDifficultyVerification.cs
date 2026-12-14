using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TreeClimb.Editor
{
    public static class PlatformerEnemyDifficultyVerification
    {
        [MenuItem("Tree Climb/Verification/Enemies/Verify Enemy Difficulty", false, 370)]
        public static void Run()
        {
            if (EditorApplication.isPlaying) return;
            SessionState.SetBool("TreeClimb.DifficultyOnly", true); PrototypeVerification.Run();
        }
        public static IEnumerator<float> CheckDifficulty(GameManager manager, Action<bool, string> check, Action<Key[]> keys)
        {
            var g = manager.platformGenerator; var p = manager.player;
            string gs = JsonUtility.ToJson(g), ps = JsonUtility.ToJson(p);
            float death = manager.deathFallDistance;
            manager.UseKeyboard(); keys(Array.Empty<Key>());
            var rows = new List<string> { "stage,chance,static_weight,moving_weight,shooting_weight,all_generated_rows,eligible_rows,chance_passes,static_count,moving_count,shooting_count,fit_skips,safety_skips,observed_eligible_frequency,observed_all_row_frequency" };
            try
            {
                manager.deathFallDistance = 100000;
                g.enemyDifficultyStages = EnemyDifficultyStage.Defaults(); g.minimumSafePlatformsBetweenLethalEnemies = 1;
                g.overrideEnemyDifficultyScore = false; g.showEnemyDifficultyDebug = false;
                g.powerupSpawnChance = 0.18f; g.seed = 5421; g.generationDistanceAhead = 6;
                p.moveSpeed = 6; p.windStrength = 0;
                foreach (int score in new[] { 0, 499, 500, 999, 1000, 1999, 2000, 2999, 3000, 10000 })
                {
                    manager.RestartRun(); p.Body.simulated = false;
                    Vector2 start = p.Body.position;
                    p.Body.position = new Vector2(0, start.y + (score + 0.1f) / manager.scoreScale); p.transform.position = p.Body.position; p.Body.linearVelocity = Vector2.up;
                    yield return 0.06f;
                    int expected = score >= 3000 ? 3000 : score >= 2000 ? 2000 : score >= 1000 ? 1000 : score >= 500 ? 500 : 0;
                    var stage = g.CurrentEnemyStage;
                    bool allowed = true;
                    foreach (var enemy in UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None))
                        allowed &= enemy.Type == PlatformEnemyType.Static || (enemy.Type == PlatformEnemyType.Moving ? score >= 2000 : score >= 3000);
                    check(manager.Score == score && stage.minimumScore == expected && allowed &&
                        (score >= 1000 || g.StaticEnemiesGenerated + g.MovingEnemiesGenerated + g.ShootingEnemiesGenerated == 0),
                        "Actual score boundary " + score + " uses stage " + expected + " with no locked enemy types");
                }
                int peak = manager.Score; int active = g.CurrentEnemyStage.minimumScore;
                p.Body.position -= Vector2.up * 3; p.transform.position = p.Body.position; p.Body.linearVelocity = Vector2.down;
                g.generationDistanceAhead += 12;
                yield return 0.06f;
                check(manager.Score == peak && g.CurrentEnemyStage.minimumScore == active, "Falling preserves the highest enemy stage and actual monotonic score");
                manager.RestartRun(); p.Body.simulated = false;
                yield return 0.04f;
                check(g.CurrentEnemyStage.minimumScore == 0 && manager.Score == 0 && g.StaticEnemiesGenerated + g.MovingEnemiesGenerated + g.ShootingEnemiesGenerated == 0,
                    "Replay resets stage/counters and enemy progression to the first stage");

                // Inspector editing: unordered lists, tied milestones, empty lists and future stages.
                g.enemyDifficultyStages.Reverse();
                check(g.SelectEnemyStage(2000).minimumScore == 2000 && g.SelectEnemyStage(100000).minimumScore == 3000,
                    "Unordered Inspector stages select the highest eligible minimum and the final stage stays flat at higher scores");
                g.enemyDifficultyStages.Add(new EnemyDifficultyStage(5000, 0.24f, 10, 40, 50));
                check(g.SelectEnemyStage(4999).minimumScore == 3000 && g.SelectEnemyStage(5000).enemyChance == 0.24f,
                    "An Inspector-added 5000 milestone takes effect without changing code");
                g.enemyDifficultyStages.Add(new EnemyDifficultyStage(5000, 0.27f, 0, 0, 1));
                string edited = JsonUtility.ToJson(g); g.enemyDifficultyStages.Clear(); JsonUtility.FromJsonOverwrite(edited, g);
                check(g.SelectEnemyStage(5000).enemyChance == 0.27f && g.SelectEnemyStage(5000).shootingWeight == 1,
                    "Stage list edits round-trip through Unity serialization and the last tied milestone wins deterministically");
                g.enemyDifficultyStages.Clear();
                check(g.CurrentEnemyStage == null, "An empty stage list disables enemy generation safely");

                g.enemyDifficultyStages = EnemyDifficultyStage.Defaults(); g.overrideEnemyDifficultyScore = true; g.enemyDebugDifficultyScore = 3000;
                g.generationDistanceAhead = 100;
                int events = 0; Action<PlatformerRunResult> finished = value => events++; Action exit = () => events++;
                manager.RunFinished += finished; manager.ExitRequested += exit;
                manager.RestartRun(); p.Body.simulated = false;
                yield return 0.06f;
                check(g.CurrentEnemyStage.minimumScore == 3000 && g.StaticEnemiesGenerated + g.MovingEnemiesGenerated + g.ShootingEnemiesGenerated > 0 &&
                    manager.Score == 0 && manager.HeightScore == 0 && manager.EnemyBonusScore == 0 && manager.MaximumHeight == 0 && events == 0 && GameManager.CalculateXp(manager.Score) == 5,
                    "Editor difficulty override generates the 3000 enemy stage without changing score, XP, height or integration events");
                check(g.Platforms.TrueForAll(t => t.GetComponent<PlatformerMovingPlatform>() == null && t.GetComponent<PlatformerBreakablePlatform>() == null),
                    "Enemy-only debug score does not unlock moving/breakable platform types");
                var old = UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None);
                g.enemyDebugDifficultyScore = 500; g.generationDistanceAhead += 20;
                yield return 0.04f;
                check(g.CurrentEnemyStage.minimumScore == 500 && Array.TrueForAll(old, e => e != null && e.IsAlive),
                    "Changing enemy debug stage affects new rows only; existing enemies retain their behavior and lifetime");
                manager.RunFinished -= finished; manager.ExitRequested -= exit;
                g.overrideEnemyDifficultyScore = false;
                check(g.CurrentEnemyStage.minimumScore == 0 && manager.Score == 0, "Disabling the Editor override restores actual enemy progression without a stale high debug score");

                // Sequence identity and lethal spacing at high pressure; no extra rows are inserted.
                g.overrideEnemyDifficultyScore = true; g.enemyDebugDifficultyScore = 3000; g.generationDistanceAhead = 200; g.powerupSpawnChance = 0;
                g.enemyDifficultyStages = new List<EnemyDifficultyStage> { new EnemyDifficultyStage(0, 0, 0, 0, 0) };
                manager.RestartRun(); p.Body.simulated = false;
                yield return 0.04f;
                var baseline = Positions(g);
                foreach (int gap in new[] { 0, 1, 2 })
                {
                    g.minimumSafePlatformsBetweenLethalEnemies = gap;
                    g.enemyDifficultyStages = new List<EnemyDifficultyStage> { new EnemyDifficultyStage(0, 1, 0, 1, 1) };
                    manager.RestartRun(); p.Body.simulated = false;
                    yield return 0.06f;
                    bool spacing = true, onePerBranch = true; int previous = -100000, lethal = 0; bool consecutive = false;
                    for (int i = 0; i < g.Platforms.Count; i++)
                    {
                        var actors = g.Platforms[i].GetComponentsInChildren<PlatformEnemy>();
                        onePerBranch &= actors.Length <= 1;
                        if (actors.Length == 0 || !actors[0].IsLethal) continue;
                        spacing &= i - previous > gap; consecutive |= i - previous == 1; previous = i; lethal++;
                    }
                    check(Same(baseline, Positions(g)) && onePerBranch && spacing && lethal > 15 && (gap != 0 || consecutive),
                        "Lethal gap " + gap + " follows generated indices with one enemy per branch and exactly the original platform positions/count");
                    if (gap > 0) check(g.EnemySafetySkips > 0, "Lethal-spacing rejections are counted without inserting recovery platforms");
                }
                g.minimumSafePlatformsBetweenLethalEnemies = 1;
                g.powerupSpawnChance = 1;
                manager.RestartRun(); p.Body.simulated = false;
                yield return 0.06f;
                check(g.MovingEnemiesGenerated + g.ShootingEnemiesGenerated == 0 && g.EnemyPlacementSkips > 0 && Same(baseline, Positions(g)),
                    "Powerup-conflicting lethal placements are skipped while the platform sequence remains identical");
                g.powerupSpawnChance = 0;
                var source = g.movingEnemyPrefab;
                var tooWide = UnityEngine.Object.Instantiate(source); tooWide.gameObject.SetActive(false); tooWide.transform.localScale = new Vector3(3, 0.35f, 1);
                g.movingEnemyPrefab = tooWide; g.enemyDifficultyStages = new List<EnemyDifficultyStage> { new EnemyDifficultyStage(0, 1, 0, 1, 0) };
                manager.RestartRun(); p.Body.simulated = false;
                yield return 0.04f;
                check(g.MovingEnemiesGenerated == 0 && g.EnemyPlacementSkips > 0 && Same(baseline, Positions(g)), "Unsupported enemy sizes are counted/skipped without changing reachable platform positions");
                g.movingEnemyPrefab = source; UnityEngine.Object.Destroy(tooWide.gameObject);
                g.enemyDifficultyStages = new List<EnemyDifficultyStage> { new EnemyDifficultyStage(0, 1, 0, 0, 0) };
                manager.RestartRun(); p.Body.simulated = false; yield return 0.04f;
                check(g.EnemyWeightSkips > 0 && g.StaticEnemiesGenerated + g.MovingEnemiesGenerated + g.ShootingEnemiesGenerated == 0,
                    "All-zero stage weights produce no enemy even with 100% candidate chance");

                // Several thousand seeded rows per active stage, mixed platforms and normal powerups.
                g.enemyDifficultyStages = EnemyDifficultyStage.Defaults(); g.minimumSafePlatformsBetweenLethalEnemies = 1;
                g.powerupSpawnChance = 0.18f; g.generationDistanceAhead = 120;
                g.staticPlatformMinimumScore = g.movingPlatformMinimumScore = g.breakablePlatformMinimumScore = 0;
                g.staticPlatformWeight = 55; g.movingPlatformWeight = 20; g.breakablePlatformWeight = 25;
                foreach (int score in new[] { 0, 500, 1000, 2000, 3000 })
                {
                    g.enemyDebugDifficultyScore = score;
                    long all = 0, eligible = 0, candidates = 0, a = 0, b = 0, c = 0, fit = 0, safety = 0;
                    int runs = score < 1000 ? 8 : 48;
                    for (int seed = 1; seed <= runs; seed++)
                    {
                        g.seed = seed; manager.RestartRun(); p.Body.simulated = false;
                        yield return 0.025f;
                        all += g.ProceduralPlatformsGenerated; eligible += g.EnemyPlatformsEvaluated; candidates += g.EnemyChancePasses;
                        a += g.StaticEnemiesGenerated; b += g.MovingEnemiesGenerated; c += g.ShootingEnemiesGenerated;
                        fit += g.EnemyPlacementSkips; safety += g.EnemySafetySkips;
                        int previous = -100000;
                        for (int i = 0; i < g.Platforms.Count; i++)
                        {
                            var actors = g.Platforms[i].GetComponentsInChildren<PlatformEnemy>();
                            if (actors.Length > 1) throw new Exception("Duplicate generated enemies in distribution sample");
                            if (actors.Length == 1 && actors[0].IsLethal)
                            { if (i - previous <= 1) throw new Exception("Lethal spacing violated in distribution sample"); previous = i; }
                        }
                    }
                    var stage = g.SelectEnemyStage(score);
                    double expected = stage.enemyChance, candidateRate = (double)candidates / eligible, observed = (double)(a + b + c) / eligible;
                    double tolerance = 0.01 + 4 * Math.Sqrt(expected * (1 - expected) / eligible);
                    check(Math.Abs(candidateRate - expected) <= tolerance && observed <= candidateRate + 0.00001 &&
                        (score >= 1000 || a + b + c == 0) && (score >= 2000 || b == 0) && (score >= 3000 || c == 0),
                        "Stage " + score + " measured " + eligible + " eligible rows: configured " + (expected * 100).ToString("F1") + "%, candidate " + (candidateRate * 100).ToString("F2") + "%, observed " + (observed * 100).ToString("F2") + "% (S/M/Sh=" + a + "/" + b + "/" + c + ", fit/safety skips=" + fit + "/" + safety + ")");
                    if (score >= 1000) check(a > 0 && (score < 2000 || b > 0) && (score < 3000 || c > 0), "Every positive unlocked stage weight appears across the seeded distribution sample");
                    rows.Add(string.Join(",", new object[] { score, expected.ToString(CultureInfo.InvariantCulture), stage.staticWeight, stage.movingWeight, stage.shootingWeight,
                        all, eligible, candidates, a, b, c, fit, safety, observed.ToString(CultureInfo.InvariantCulture), ((double)(a + b + c) / all).ToString(CultureInfo.InvariantCulture) }));
                }
                Directory.CreateDirectory("Logs/EnemyDifficultyReview"); File.WriteAllLines("Logs/EnemyDifficultyReview/Distribution.csv", rows);
                manager.QuitRun(); yield return 0.04f;
                check(UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None).Length == 0 && UnityEngine.Object.FindObjectsByType<EnemyProjectile>(FindObjectsSortMode.None).Length == 0,
                    "Difficulty sampling/replay/quit leave no enemy or projectile objects behind");
            }
            finally
            {
                g.enabled = true; keys(Array.Empty<Key>()); JsonUtility.FromJsonOverwrite(gs, g); JsonUtility.FromJsonOverwrite(ps, p); manager.deathFallDistance = death;
            }
        }
        static List<Vector2> Positions(PlatformGenerator g) => g.Platforms.ConvertAll(t => t.GetComponent<PlatformerMovingPlatform>() != null ? t.GetComponent<PlatformerMovingPlatform>().Origin : (Vector2)t.position);
        static bool Same(List<Vector2> a, List<Vector2> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (Vector2.Distance(a[i], b[i]) > 0.0001f) return false;
            return true;
        }
    }
}
