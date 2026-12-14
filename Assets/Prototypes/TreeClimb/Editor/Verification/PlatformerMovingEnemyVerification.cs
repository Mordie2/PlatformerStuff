using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TreeClimb.Editor
{
    public static class PlatformerMovingEnemyVerification
    {
        [MenuItem("Tree Climb/Verification/Enemies/Verify Moving Enemies", false, 350)]
        public static void Run()
        {
            if (EditorApplication.isPlaying) return;
            SessionState.SetBool("TreeClimb.MovingEnemiesOnly", true);
            PrototypeVerification.Run();
        }
        public static IEnumerator<float> CheckMovingEnemies(GameManager manager, Action<bool, string> check, Action<Key[]> keys)
        {
            var g = manager.platformGenerator;
            var tuning = new EnemyVerificationSettings(g); var p = manager.player;
            string gs = JsonUtility.ToJson(g), ps = JsonUtility.ToJson(p);
            float death = manager.deathFallDistance;
            manager.UseKeyboard(); keys(Array.Empty<Key>());
            try
            {
                check(g.movingEnemyPrefab != null && g.staticEnemyPrefab != null && g.movingEnemyPrefab.Type == PlatformEnemyType.Moving,
                    "Both enemy prefabs are assigned and static/moving types remain correctly assigned");
                manager.deathFallDistance = 1000;
                tuning.ShootingMinimumScore = int.MaxValue;
                tuning.SpawnChance = g.powerupSpawnChance = 0;
                // Own-axis motion plus both platform axes; record extrema rather than an aliased endpoint.
                for (int mode = 0; mode < 4; mode++)
                {
                    Prepare(manager);
                    var support = MakePlatform(g, mode >= 2 && mode != 5 ? (PlatformerMovementAxis?)(mode == 2 ? PlatformerMovementAxis.Horizontal : PlatformerMovementAxis.Vertical) : null);
                    var enemy = MakeEnemy(g, support, mode % 2 == 0 ? PlatformerMovementAxis.Horizontal : PlatformerMovementAxis.Vertical, 0.8f);
                    float low = float.PositiveInfinity, high = float.NegativeInfinity, previous = 0, direction = 0;
                    bool reversal = false, bounded = true;
                    float end = Time.time + 2.1f;
                    while (Time.time < end)
                    {
                        yield return 0.02f;
                        var eb = enemy.GetComponent<BoxCollider2D>().bounds;
                        var pb = support.GetComponent<BoxCollider2D>().bounds;
                        float coordinate = mode % 2 == 0 ? enemy.transform.localPosition.x * support.lossyScale.x : enemy.transform.localPosition.y * support.lossyScale.y;
                        float delta = coordinate - previous;
                        if (direction * delta < -0.000001f) reversal = true;
                        if (Mathf.Abs(delta) > 0.0001f) direction = delta;
                        previous = coordinate; low = Mathf.Min(low, coordinate); high = Mathf.Max(high, coordinate);
                        bounded &= eb.min.x >= pb.min.x - 0.02f && eb.max.x <= pb.max.x + 0.02f && eb.min.y >= pb.max.y - 0.025f &&
                            eb.min.x >= -p.horizontalLimit && eb.max.x <= p.horizontalLimit;
                    }
                    check(high - low > 0.15f && reversal && bounded, "Enemy movement mode " + mode + " reverses on one relative axis, stays above its surface and follows its parent (span=" + (high - low) + ")");
                    manager.PauseRun(); Vector3 ep = enemy.transform.localPosition;
                    var parentBody = support.GetComponent<Rigidbody2D>();
                    Vector2 sp = parentBody != null ? parentBody.position : (Vector2)support.position;
                    yield return 0.15f;
                    check(Vector3.Distance(ep, enemy.transform.localPosition) < 0.001f && Vector2.Distance(sp, parentBody != null ? parentBody.position : (Vector2)support.position) < 0.001f,
                        "Pause freezes enemy and parent motion (mode " + mode + ")");
                    manager.ResumeRun(); p.Body.simulated = false;
                }
                for (int mode = 0; mode < 6; mode++)
                {
                    Prepare(manager);
                    var support = MakePlatform(g, mode >= 2 && mode != 5 ? (PlatformerMovementAxis?)(mode == 2 ? PlatformerMovementAxis.Horizontal : PlatformerMovementAxis.Vertical) : null);
                    var enemy = MakeEnemy(g, support, mode % 2 == 0 && mode != 4 ? PlatformerMovementAxis.Horizontal : PlatformerMovementAxis.Vertical, mode == 4 ? 3f : 0.6f);
                    if (mode == 5)
                    {
                        support.position = new Vector2(-3.65f, 20);
                        enemy.transform.position = new Vector2(-4.45f, 20.3f);
                        enemy.ConfigureMoving(PlatformerMovementAxis.Horizontal, 0, 0, 0, 14, 50);
                        Physics2D.SyncTransforms();
                    }
                    // Establish a higher genuine height score first, so the kill's bonus can be measured independently.
                    p.ResetRun(new Vector2(0, 40), true); p.Body.simulated = false; p.Body.linearVelocity = Vector2.up;
                    yield return 0.04f;
                    float maximum = manager.MaximumHeight; int heightScore = manager.HeightScore;
                    var eb = enemy.GetComponent<BoxCollider2D>().bounds;
                    p.ResetRun(new Vector2(mode == 5 ? p.horizontalLimit + 0.01f : eb.center.x, eb.max.y + 0.325f + (mode == 4 ? 0.005f : 0.035f)), true);
                    if (mode == 1) p.CollectBoost();
                    p.Body.linearVelocity = Vector2.up * (mode == 4 ? 1f : -4f);
                    float end = Time.time + 0.3f;
                    while (manager.EnemyBonusScore == 0 && !manager.IsGameOver && Time.time < end) yield return 0.001f;
                    p.Body.simulated = false;
                    check(manager.State == PlatformerRunState.Playing && manager.EnemyBonusScore == 50 && p.BounceCount == 1 && p.Body.linearVelocity.y > 0 &&
                        Mathf.Approximately(p.LastBounceSpeed, 14f), "Top-down relative stomp " + mode + " defeats once and uses the configured bounce without Game Over (bonus=" + manager.EnemyBonusScore + ", bounces=" + p.BounceCount + ")");
                    if (mode == 1) check(p.HasBoost, "Enemy stomp uses its own strength and preserves the pending platform boost");
                    check(manager.HeightScore == heightScore && manager.MaximumHeight == maximum && manager.Score == heightScore + 50,
                        "Kill bonus is separate from height score and maximum height (stomp " + mode + ")");
                    int bonus = manager.EnemyBonusScore;
                    yield return 0.06f;
                    check(enemy == null && manager.EnemyBonusScore == bonus && !manager.IsGameOver && p.BounceCount == 1,
                        "Defeated enemy cannot damage, reward or bounce again (stomp " + mode + ")");
                    if (mode == 0)
                    {
                        int results = 0; PlatformerRunResult result = default;
                        Action<PlatformerRunResult> finished = value => { results++; result = value; };
                        manager.RunFinished += finished;
                        manager.GameOver(); manager.GameOver();
                        manager.RunFinished -= finished;
                        check(results == 1 && result.FinalScore == heightScore + 50 && result.XpReward == GameManager.CalculateXp(result.FinalScore),
                            "One existing Game Over transition reports total height-plus-enemy score and unchanged XP tiers");
                    }
                    manager.RestartRun(); p.Body.simulated = false;
                    check(manager.Score == 0 && manager.EnemyBonusScore == 0, "Immediate replay after a stomp resets bonus and progression");
                }
                // Native platform contact and trigger contact can occur in either callback order.
                Prepare(manager);
                var breakSupport = MakePlatform(g, null);
                var breakable = breakSupport.gameObject.AddComponent<PlatformerBreakablePlatform>();
                var simultaneous = MakeEnemy(g, breakSupport, PlatformerMovementAxis.Horizontal, 0f);
                var top = simultaneous.GetComponent<BoxCollider2D>().bounds.max.y;
                var duplicate = p.gameObject.AddComponent<BoxCollider2D>(); duplicate.size = Vector2.one;
                p.ResetRun(new Vector2(simultaneous.transform.position.x, top + 0.325f + 0.02f), true); p.Body.linearVelocity = Vector2.down * 30;
                yield return 0.04f;
                UnityEngine.Object.Destroy(duplicate);
                check(!manager.IsGameOver && manager.EnemyBonusScore == 50 && p.BounceCount == 1 && Mathf.Approximately(p.LastBounceSpeed, 14) && !breakable.IsBreaking,
                    "Simultaneous supporting-platform/duplicate-trigger contacts preserve stomp priority, one bounce and one reward (state=" + manager.State + ", bonus=" + manager.EnemyBonusScore + ", bounces=" + p.BounceCount + ", strength=" + p.LastBounceSpeed + ", breaking=" + breakable.IsBreaking + ")");

                foreach (string contact in new[] { "side", "bottom", "ascending", "corner", "wrap-side", "falling-away" })
                {
                    Prepare(manager);
                    var support = MakePlatform(g, null);
                    if (contact == "wrap-side") support.position = new Vector2(-3.65f, 20);
                    var enemy = MakeEnemy(g, support, contact == "falling-away" ? PlatformerMovementAxis.Vertical : PlatformerMovementAxis.Horizontal, contact == "falling-away" ? 1f : 0f);
                    if (contact == "falling-away")
                    {
                        float end = Time.time + 1f;
                        while (enemy.StepVelocity.y >= -0.5f && Time.time < end) yield return 0.02f;
                    }
                    var eb = enemy.GetComponent<BoxCollider2D>().bounds;
                    p.gravityScale = 0f;
                    Vector2 pose = new Vector2(eb.max.x + 0.275f + 0.02f, eb.center.y), velocity = Vector2.left * 4;
                    if (contact == "bottom") { pose = new Vector2(eb.center.x, eb.min.y - 0.325f - 0.02f); velocity = Vector2.up * 4; }
                    if (contact == "ascending") { pose = new Vector2(eb.center.x, eb.max.y + 0.325f - 0.05f); velocity = Vector2.up * 2; }
                    if (contact == "corner") { pose = new Vector2(eb.max.x + 0.275f + 0.03f, eb.max.y + 0.325f + 0.02f); velocity = new Vector2(-6, -3); }
                    if (contact == "wrap-side") { enemy.transform.position = new Vector2(-4.45f, eb.center.y); enemy.ConfigureMoving(PlatformerMovementAxis.Horizontal, 0, 0, 0, 14, 50); pose = new Vector2(p.horizontalLimit + 0.01f, eb.center.y); velocity = Vector2.zero; }
                    if (contact == "falling-away") { pose = new Vector2(eb.center.x, eb.max.y + 0.325f - 0.04f); velocity = Vector2.down * 0.1f; }
                    p.ResetRun(pose, true); p.Body.linearVelocity = velocity;
                    // A prior static hit cooldown must never protect from a lethal enemy.
                    p.TryApplyEnemyKnockback(pose.x - 1, 0, 0.001f, 20);
                    int results = 0; Action<PlatformerRunResult> finished = value => results++;
                    manager.RunFinished += finished;
                    yield return 0.12f;
                    manager.RunFinished -= finished;
                    check(manager.IsGameOver && results == 1 && manager.EnemyBonusScore == 0 && enemy.IsAlive,
                        "Lethal " + contact + " contact ends the run once, bypasses static cooldown and awards no kill score");
                    p.gravityScale = 3;
                }
                // Actual score-based generation at both GDD boundaries.
                g.enabled = true; tuning.SpawnChance = 1; g.generationDistanceAhead = 40; g.powerupSpawnChance = 0;
                tuning.StaticMinimumScore = 1000; tuning.MovingMinimumScore = 2000;
                g.staticPlatformWeight = 1; g.movingPlatformWeight = g.breakablePlatformWeight = 0;
                g.enemyHorizontalTravelRange = 0.4f; g.enemyVerticalTravelRange = 0.4f;
                foreach (int score in new[] { 999, 1000, 1999, 2000 })
                {
                    tuning.StaticWeight = score <= 1000 ? 1 : 0; tuning.MovingWeight = score <= 1000 ? 0 : 1;
                    manager.RestartRun(); p.Body.simulated = false;
                    Vector2 start = p.Body.position;
                    p.Body.position = new Vector2(0, start.y + (score + 0.1f) / manager.scoreScale); p.transform.position = p.Body.position; p.Body.linearVelocity = Vector2.up;
                    yield return 0.08f;
                    var enemies = UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None);
                    check(manager.Score == score && (score == 999 || score == 1999 ? enemies.Length == 0 : enemies.Length > 0 && Array.TrueForAll(enemies, e => e.Type == (score == 1000 ? PlatformEnemyType.Static : PlatformEnemyType.Moving))),
                        "Enemy score unlock boundary " + score + " excludes locked weights and enables only the eligible selected type (count=" + enemies.Length + ")");
                }
                int existing = UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None).Length;
                p.Body.position -= Vector2.up * 3; p.transform.position = p.Body.position; p.Body.linearVelocity = Vector2.down;
                g.generationDistanceAhead += 20;
                yield return 0.06f;
                check(manager.Score >= 2000 && UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None).Length > existing,
                    "Falling does not relock moving enemies or reduce the highest run score");
                var old = UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None);
                manager.RestartRun(); p.Body.simulated = false;
                yield return 0.04f;
                check(Array.TrueForAll(old, e => e == null) && manager.Score == 0 && UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None).Length == 0,
                    "Restart removes all enemy state and restores locked progression without a cleanup reward");
                foreach (float horizontalChance in new[] { 1f, 0f })
                {
                    g.enabled = true; g.seed = 8837;
                    tuning.StaticMinimumScore = tuning.MovingMinimumScore = 0;
                    tuning.StaticWeight = 0; tuning.MovingWeight = 1;
                    g.enemyHorizontalMovementChance = horizontalChance;
                    g.enemyHorizontalTravelRange = g.enemyVerticalTravelRange = 1000;
                    g.enemyMovementSpeed = 0.8f;
                    g.staticPlatformMinimumScore = g.movingPlatformMinimumScore = g.breakablePlatformMinimumScore = 0;
                    g.staticPlatformWeight = 55; g.movingPlatformWeight = 20; g.breakablePlatformWeight = 25;
                    g.generationDistanceAhead = 40;
                    manager.RestartRun(); p.Body.simulated = false;
                    yield return 0.06f;
                    var generated = UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None);
                    check(generated.Length > 3 && Array.TrueForAll(generated, e => e.Type == PlatformEnemyType.Moving &&
                        e.movementAxis == (horizontalChance == 1 ? PlatformerMovementAxis.Horizontal : PlatformerMovementAxis.Vertical)),
                        "Eligible weights and 0/100% axis probability generate only the requested moving enemy axis");
                    int count = g.TotalSpawned;
                    bool bounds = true, clearStrip = true, rowsClear = true;
                    float until = Time.time + 3f;
                    while (Time.time < until)
                    {
                        yield return 0.02f;
                        foreach (var enemy in generated)
                        {
                            if (enemy == null) { bounds = false; continue; }
                            var eb = enemy.GetComponent<BoxCollider2D>().bounds;
                            var pb = enemy.transform.parent.GetComponent<BoxCollider2D>().bounds;
                            bounds &= eb.min.x >= pb.min.x - 0.02f && eb.max.x <= pb.max.x + 0.02f && eb.min.y >= pb.max.y - 0.02f &&
                                eb.min.x >= -p.horizontalLimit - 0.02f && eb.max.x <= p.horizontalLimit + 0.02f;
                            float fullPlayerWidth = p.GetComponent<BoxCollider2D>().size.x * Mathf.Abs(p.transform.lossyScale.x);
                            clearStrip &= pb.size.x - eb.size.x - (horizontalChance == 1 ? enemy.ActualTravelRange : 0) >= fullPlayerWidth + 0.14f;
                            var parent = enemy.transform.parent;
                            int i = g.Platforms.IndexOf(parent);
                            if (i + 1 >= g.Platforms.Count) continue;
                            var parentMover = parent.GetComponent<PlatformerMovingPlatform>();
                            var next = g.Platforms[i + 1]; var nextMover = next.GetComponent<PlatformerMovingPlatform>();
                            float origin = parentMover != null ? parentMover.Origin.y : parent.position.y;
                            float parentY = parentMover != null && parentMover.axis == PlatformerMovementAxis.Vertical ? parentMover.TravelDistance : 0;
                            float nextY = nextMover != null ? nextMover.Origin.y : next.position.y;
                            float nextTravel = nextMover != null && nextMover.axis == PlatformerMovementAxis.Vertical ? nextMover.TravelDistance : 0;
                            float nextBottom = nextY - nextTravel - next.GetComponent<BoxCollider2D>().size.y * Mathf.Abs(next.lossyScale.y) * 0.5f;
                            float enemyTop = origin + parentY + pb.extents.y + eb.size.y + (horizontalChance == 0 ? enemy.ActualTravelRange : 0);
                            rowsClear &= enemyTop <= nextBottom - g.minimumPlatformClearance + 0.025f;
                        }
                    }
                    check(bounds && clearStrip && rowsClear && g.TotalSpawned == count && manager.EnemyBonusScore == 0,
                        "Complete generated enemy sweeps, including oversized requests, fit all parent types/play bounds, leave a landing strip and do not add platform rows");
                    var tooWide = UnityEngine.Object.Instantiate(g.movingEnemyPrefab);
                    tooWide.gameObject.SetActive(false); tooWide.transform.localScale = new Vector3(3, 0.35f, 1);
                    var originalPrefab = g.movingEnemyPrefab; g.movingEnemyPrefab = tooWide;
                    manager.RestartRun(); p.Body.simulated = false;
                    yield return 0.04f;
                    check(UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None).Length == 0 && g.TotalSpawned == count,
                        "An enemy wider than its supporting platform is skipped without changing platform generation");
                    g.movingEnemyPrefab = originalPrefab; UnityEngine.Object.Destroy(tooWide.gameObject);
                }
                tuning.SpawnChance = 0;
                Prepare(manager); var cleanupSupport = MakePlatform(g, PlatformerMovementAxis.Vertical);
                var cleaned = MakeEnemy(g, cleanupSupport, PlatformerMovementAxis.Vertical, 0.8f);
                g.enabled = true;
                p.Body.position = new Vector2(0, cleanupSupport.position.y + g.platformCleanupDistance + 1);
                p.transform.position = p.Body.position;
                yield return 0.08f;
                check(cleaned == null && manager.EnemyBonusScore == 0, "High-water cleanup removes a moving enemy and its platform without a kill reward");
                // Parenting handles non-stomp removal with no score award.
                Prepare(manager); var doomedSupport = MakePlatform(g, null); var doomed = MakeEnemy(g, doomedSupport, PlatformerMovementAxis.Vertical, 1);
                var breaker = doomedSupport.gameObject.AddComponent<PlatformerBreakablePlatform>(); breaker.OnPlayerBounce();
                yield return 0.2f;
                check(doomed == null && manager.EnemyBonusScore == 0, "Breaking a supporting platform removes its moving enemy without awarding kill score");
                manager.QuitRun(); yield return 0.04f;
                check(UnityEngine.Object.FindObjectsByType<PlatformEnemy>(FindObjectsSortMode.None).Length == 0, "Quit clears moving enemies and all pending contacts");
            }
            finally
            {
                g.enabled = true; keys(Array.Empty<Key>());
                JsonUtility.FromJsonOverwrite(gs, g); JsonUtility.FromJsonOverwrite(ps, p); manager.deathFallDistance = death;
            }
        }
        static void Prepare(GameManager manager)
        {
            manager.platformGenerator.enabled = true;
            manager.RestartRun(); manager.player.Body.simulated = false;
            foreach (var branch in manager.platformGenerator.Platforms) branch.GetComponent<BoxCollider2D>().enabled = false;
            manager.platformGenerator.enabled = false;
        }
        static Transform MakePlatform(PlatformGenerator g, PlatformerMovementAxis? axis)
        {
            var branch = UnityEngine.Object.Instantiate(g.platformPrefab, new Vector2(0, 20), Quaternion.identity, g.transform);
            g.Platforms.Add(branch.transform);
            if (axis.HasValue) branch.AddComponent<PlatformerMovingPlatform>().Configure(axis.Value, 0.5f, 0.15f, g.player.horizontalLimit);
            return branch.transform;
        }
        static PlatformEnemy MakeEnemy(PlatformGenerator g, Transform support, PlatformerMovementAxis axis, float speed)
        {
            var enemy = UnityEngine.Object.Instantiate(g.movingEnemyPrefab);
            var platform = support.GetComponent<BoxCollider2D>();
            float top = support.TransformPoint(platform.offset + Vector2.up * platform.size.y * 0.5f).y;
            enemy.transform.position = new Vector2(support.position.x, top + 0.175f);
            enemy.transform.SetParent(support, true);
            enemy.ConfigureMoving(axis, speed, 0.4f, 0.3f, 14, 50);
            Physics2D.SyncTransforms();
            return enemy;
        }
    }
}
