using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TreeClimb.Editor
{
    // Editor-only physical regression; all changes are reverted when Play Mode ends.
    public static class PlatformerPlatformVerification
    {
        [MenuItem("Tree Climb/Verification/Gameplay/Verify Platform Types", false, 320)]
        public static void Run()
        {
            if (EditorApplication.isPlaying) return;
            SessionState.SetBool("TreeClimb.PlatformsOnly", true);
            PrototypeVerification.Run();
        }

        public static IEnumerator<float> CheckPlatforms(GameManager manager, Action<bool, string> check, Action<Key[]> keys)
        {
            var player = manager.player;
            var generator = manager.platformGenerator;
            var tuning = new EnemyVerificationSettings(generator);
            tuning.StaticMinimumScore = 0; tuning.MovingMinimumScore = int.MaxValue; tuning.ShootingMinimumScore = int.MaxValue;
            var generationChecks = CheckSharedGeneration(manager, check);
            while (generationChecks.MoveNext()) yield return generationChecks.Current;
            generator.staticPlatformMinimumScore = generator.breakablePlatformMinimumScore = generator.movingPlatformMinimumScore = 0;
            float deathDistance = manager.deathFallDistance;
            manager.deathFallDistance = 1000f; // Isolate collision fixtures from fall-death.
            player.moveSpeed = 6f;
            player.windStrength = 0f;
            manager.UseKeyboard();
            keys(Array.Empty<Key>());
            generator.seed = 12345;
            generator.staticPlatformWeight = generator.breakablePlatformWeight = 0f;
            generator.movingPlatformWeight = 1f;
            generator.horizontalMovementChance = 1f;
            generator.platformMovementDistance = 0.35f;
            generator.platformMovementSpeed = 0.7f;
            tuning.SpawnChance = generator.powerupSpawnChance = 1f;
            manager.RestartRun();
            player.Body.simulated = false;
            yield return 0.08f;
            var horizontal = FindMover(generator, PlatformerMovementAxis.Horizontal, 4f);
            check(horizontal != null, "Generator replaces shared slots with horizontal moving platforms");
            var enemy = horizontal.GetComponentInChildren<PlatformEnemy>();
            var leaf = horizontal.GetComponentInChildren<LeafPowerup>();
            check(enemy != null && leaf != null, "Enemies and seeds can both spawn on moving platforms");
            enemy.GetComponent<BoxCollider2D>().enabled = false;
            leaf.GetComponent<BoxCollider2D>().enabled = false;
            Vector3 leafLocal = leaf.transform.localPosition;
            float firstX = horizontal.Body.position.x, fixedY = horizontal.Body.position.y;
            Vector3 enemyLocal = enemy.transform.localPosition;
            bool moved = false, reversed = false, bounded = true, enemyAttached = true;
            float previousX = firstX, previousDelta = 0f;
            float end = Time.time + 2.6f;
            while (Time.time < end)
            {
                yield return 0.02f;
                float x = horizontal.Body.position.x;
                float delta = x - previousX;
                if (Mathf.Abs(delta) > 0.001f)
                {
                    moved = true;
                    if (previousDelta * delta < 0f) reversed = true;
                    previousDelta = delta;
                }
                previousX = x;
                bounded &= Mathf.Abs(x - horizontal.Origin.x) <= horizontal.TravelDistance + 0.015f &&
                    Mathf.Abs(horizontal.Body.position.y - fixedY) < 0.01f &&
                    Mathf.Abs(x) + horizontal.HalfWidth <= player.horizontalLimit + 0.02f;
                // Disabled triggers still expose transforms/geometry; don't use their empty bounds.
                float enemyHalf = 0.225f;
                enemyAttached &= enemy.transform.localPosition == enemyLocal && Mathf.Abs(enemy.transform.position.x - horizontal.transform.position.x) + enemyHalf <= horizontal.HalfWidth + 0.03f;
            }
            check(moved && reversed && bounded, "Horizontal mover reverses, stays on one axis and keeps its full width inside play bounds");
            check(enemyAttached, "Static enemy stays fixed within its moving parent platform");
            check((leaf.transform.localPosition - leafLocal).sqrMagnitude < 0.0001f &&
                (leaf.transform.position - horizontal.transform.TransformPoint(leafLocal)).sqrMagnitude < 0.0001f,
                "Attached seed follows the platform without changing its local offset");
            check(horizontal.Body.bodyType == RigidbodyType2D.Kinematic && horizontal.GetComponent<PlatformEffector2D>().useOneWay,
                "Moving platforms use kinematic physics and retain the one-way effector");
            leaf.GetComponent<BoxCollider2D>().enabled = true;
            player.ResetRun(leaf.transform.position, true);
            yield return 0.06f;
            check(leaf == null && player.HasBoost, "Collecting a seed attached to a kinematic moving platform arms the normal boost");
            horizontal.GetComponent<BoxCollider2D>().enabled = false;
            enemy.GetComponent<BoxCollider2D>().enabled = true;
            player.ResetRun(enemy.transform.position + new Vector3(0.12f, 0.25f, 0), true);
            player.Body.linearVelocity = Vector2.up * 4f;
            yield return 0.04f;
            check(player.IsAlive && player.Body.linearVelocity.x >= generator.horizontalKnockback - 0.01f && player.Body.linearVelocity.y < 0f,
                "Static enemy attached to a kinematic moving platform applies configured outward/downward knockback");
            enemy.GetComponent<BoxCollider2D>().enabled = false;
            var horizontalLanding = CheckLanding(manager, horizontal.transform, check, "horizontal moving", keys);
            while (horizontalLanding.MoveNext()) yield return horizontalLanding.Current;

            generator.horizontalMovementChance = 0f;
            tuning.SpawnChance = generator.powerupSpawnChance = 0f;
            manager.RestartRun();
            player.Body.simulated = false;
            yield return 0.06f;
            var vertical = FindMover(generator, PlatformerMovementAxis.Vertical, 4f);
            check(vertical != null && vertical.TravelDistance > 0.01f, "Generator creates vertical moving platforms with a safe nonzero range");
            float fixedX = vertical.Body.position.x;
            float firstY = vertical.Body.position.y, previousY = firstY;
            previousDelta = 0f;
            moved = reversed = false; bounded = true;
            end = Time.time + 1.8f;
            while (Time.time < end)
            {
                yield return 0.02f;
                float y = vertical.Body.position.y;
                float delta = y - previousY;
                if (Mathf.Abs(delta) > 0.001f)
                {
                    moved = true;
                    if (previousDelta * delta < 0f) reversed = true;
                    previousDelta = delta;
                }
                previousY = y;
                bounded &= Mathf.Abs(y - vertical.Origin.y) <= vertical.TravelDistance + 0.015f && Mathf.Abs(vertical.Body.position.x - fixedX) < 0.01f;
            }
            check(moved && reversed && bounded, "Vertical mover reverses within range without horizontal drift");
            var verticalLanding = CheckLanding(manager, vertical.transform, check, "vertical moving", keys);
            while (verticalLanding.MoveNext()) yield return verticalLanding.Current;
            vertical.Configure(PlatformerMovementAxis.Vertical, 0.7f, vertical.TravelDistance, player.horizontalLimit);
            player.ResetRun(new Vector2(vertical.Origin.x, vertical.Origin.y + vertical.HalfHeight + 0.325f + 0.03f), true);
            player.Body.linearVelocity = Vector2.down * 0.1f;
            end = Time.time + 0.35f;
            while (player.BounceCount == 0 && Time.time < end) yield return 0.02f;
            check(player.BounceCount == 1 && player.Body.linearVelocity.y > 0f,
                "An upward-moving platform catches a slowly falling player and bounces once");

            generator.movingPlatformWeight = 0f;
            generator.breakablePlatformWeight = 1f;
            tuning.SpawnChance = generator.powerupSpawnChance = 1f;
            generator.platformBreakDelay = 0.18f;
            manager.RestartRun();
            player.Body.simulated = false;
            yield return 0.12f;
            var breakable = FindBreakable(generator);
            var childEnemy = breakable.GetComponentInChildren<PlatformEnemy>();
            var childLeaf = breakable.GetComponentInChildren<LeafPowerup>();
            check(breakable != null && !breakable.IsBreaking && childEnemy != null && childLeaf != null,
                "Enemy/seed contact does not consume a breakable platform");
            foreach (var item in generator.Platforms)
            {
                item.GetComponent<BoxCollider2D>().enabled = item == breakable.transform;
                foreach (var extra in item.GetComponentsInChildren<PlatformEnemy>()) extra.GetComponent<BoxCollider2D>().enabled = false;
                foreach (var extra in item.GetComponentsInChildren<LeafPowerup>()) extra.GetComponent<BoxCollider2D>().enabled = false;
            }
            player.ResetRun(new Vector2(breakable.transform.position.x, breakable.transform.position.y - 0.8f), true);
            player.Body.linearVelocity = Vector2.up * player.bounceSpeed;
            yield return 0.14f;
            check(breakable != null && !breakable.IsBreaking && player.BounceCount == 0 && player.Body.linearVelocity.y > 0f,
                "Passing through a breakable from below does not break it");
            end = Time.time + 1.5f;
            while (player.BounceCount == 0 && Time.time < end) yield return 0.02f;
            check(breakable != null && breakable.IsBreaking && player.BounceCount == 1 && player.Body.linearVelocity.y > 0f &&
                Mathf.Approximately(player.LastBounceSpeed, player.bounceSpeed) && !breakable.GetComponent<BoxCollider2D>().enabled,
                "Valid top landing bounces once before consuming the breakable collider");
            yield return 0.25f;
            check(breakable == null && childEnemy == null && childLeaf == null,
                "Break delay removes the platform together with its enemy and seed");
            check(generator.Platforms.TrueForAll(t => t != null), "Generator safely removes broken references from its live list");

            generator.staticPlatformWeight = 60f;
            generator.movingPlatformWeight = 25f;
            generator.breakablePlatformWeight = 15f;
            generator.horizontalMovementChance = 0.5f;
            tuning.SpawnChance = generator.powerupSpawnChance = 0f;
            bool routeReachable = true, envelopesSeparated = true, allInBounds = true;
            int moversSeen = 0, breakablesSeen = 0;
            for (int seed = 1; seed <= 24; seed++)
            {
                generator.HorizontalTravelRange = seed <= 12 ? 0.7f : 1000f;
                generator.VerticalTravelRange = seed <= 12 ? 6.68f : 1000f;
                generator.seed = seed;
                manager.RestartRun();
                player.Body.simulated = false;
                player.Body.position = new Vector2(0, 35f);
                player.transform.position = player.Body.position;
                yield return 0.04f;
                Vector2? previousOrigin = null;
                float previousTravelY = 0f, previousTravelX = 0f;
                foreach (var branch in generator.Platforms)
                {
                    var mover = branch.GetComponent<PlatformerMovingPlatform>();
                    var breaker = branch.GetComponent<PlatformerBreakablePlatform>();
                    var collider = branch.GetComponent<BoxCollider2D>();
                    Vector2 origin = mover != null ? mover.Origin : (Vector2)branch.position;
                    float halfWidth = collider.size.x * Mathf.Abs(branch.lossyScale.x) * 0.5f;
                    float halfHeight = collider.size.y * Mathf.Abs(branch.lossyScale.y) * 0.5f;
                    float travelX = mover != null && mover.axis == PlatformerMovementAxis.Horizontal ? mover.TravelDistance : 0f;
                    float travelY = mover != null && mover.axis == PlatformerMovementAxis.Vertical ? mover.TravelDistance : 0f;
                    allInBounds &= Mathf.Abs(origin.x) + halfWidth + travelX <= player.horizontalLimit + 0.02f;
                    if (previousOrigin.HasValue)
                    {
                        envelopesSeparated &= origin.y - travelY - previousOrigin.Value.y - previousTravelY >= halfHeight * 2f + generator.minimumPlatformClearance - 0.02f;
                        float dy = origin.y - previousOrigin.Value.y + previousTravelY + travelY;
                        float discriminant = player.bounceSpeed * player.bounceSpeed - 2f * player.Gravity * dy;
                        float flightTime = (player.bounceSpeed + Mathf.Sqrt(Mathf.Max(0f, discriminant))) / player.Gravity;
                        // Check every consecutive slot, including the single-use branches.
                        // Destination edge credit still keeps the player's full collider on top.
                        var playerShape = player.GetComponent<BoxCollider2D>();
                        float landingMargin = Mathf.Max(0f, halfWidth - playerShape.size.x * Mathf.Abs(player.transform.lossyScale.x) * 0.5f - 0.05f);
                        float requiredTravel = Mathf.Max(0f, Mathf.Abs(generator.GetHorizontalDelta(previousOrigin.Value.x, origin.x)) + previousTravelX + travelX - landingMargin);
                        routeReachable &= discriminant > 0f && dy <= player.JumpHeight * generator.jumpHeightSafety + 0.02f &&
                            requiredTravel / (player.moveSpeed * generator.horizontalReachSafety) + 2f * player.moveSpeed / player.acceleration <= flightTime + 0.02f;
                    }
                    previousOrigin = origin; previousTravelY = travelY; previousTravelX = travelX;
                    if (mover != null) moversSeen++;
                    if (breaker != null) breakablesSeen++;
                }
            }
            check(routeReachable, "Twenty-four seeded layouts, including maximum travel, keep every consecutive slot reachable with normal bounce and steering");
            check(envelopesSeparated && allInBounds, "Generated travel envelopes stay separated and inside the playable horizontal area");
            check(moversSeen > 0 && breakablesSeen > 0, "Mixed weighted generation includes moving and breakable branches");

            generator.HorizontalTravelRange = 0.7f;
            generator.VerticalTravelRange = 6.68f;

            // Check cleanup against the highest possible top, not the mover's current trough.
            generator.staticPlatformWeight = generator.breakablePlatformWeight = 0f;
            generator.movingPlatformWeight = 1f;
            generator.horizontalMovementChance = 0f;
            manager.RestartRun();
            player.Body.simulated = false;
            yield return 0.04f;
            vertical = FindMover(generator, PlatformerMovementAxis.Vertical, 4f);
            vertical.enabled = false;
            vertical.Body.position = vertical.Origin - Vector2.up * vertical.TravelDistance;
            vertical.transform.position = vertical.Body.position;
            float cutoff = vertical.Origin.y;
            player.ResetRun(new Vector2(0, cutoff + generator.platformCleanupDistance), true);
            player.Body.simulated = false;
            yield return 0.08f;
            check(vertical != null && generator.Platforms.Contains(vertical.transform), "Cleanup retains a mover whose upper travel range still reaches above cutoff");
            float top = vertical.UpperY;
            player.Body.position = new Vector2(0, top + generator.platformCleanupDistance + 0.5f);
            player.transform.position = player.Body.position;
            yield return 0.08f;
            check(vertical == null && generator.TotalRemoved > 0, "Cleanup removes moving platforms after their entire range falls below the high-water cutoff");

            // Actual keyboard climb through consecutive slots, including breakables.
            generator.staticPlatformWeight = 60f; generator.movingPlatformWeight = 25f; generator.breakablePlatformWeight = 15f;
            generator.horizontalMovementChance = 0.5f; generator.seed = 2468;
            manager.deathFallDistance = deathDistance;
            manager.RestartRun();
            end = Time.time + 35f;
            Transform landing = null;
            int lastBounce = -1;
            while (player.Body.position.y < 22f && Time.time < end && !manager.IsGameOver)
            {
                if (lastBounce != player.BounceCount || landing == null)
                {
                    lastBounce = player.BounceCount; landing = null;
                    float bestY = float.PositiveInfinity, feet = player.Body.position.y - 0.325f;
                    foreach (var branch in generator.Platforms)
                    {
                        if (branch == null) continue;
                        float y = branch.GetComponent<BoxCollider2D>().bounds.max.y;
                        if (y <= feet + 0.25f || y > feet + player.JumpHeight * 0.95f || y >= bestY) continue;
                        landing = branch; bestY = y;
                    }
                }
                if (landing != null)
                {
                    float dx = generator.GetHorizontalDelta(player.Body.position.x, landing.position.x);
                    float stopping = player.Body.linearVelocity.x * Mathf.Abs(player.Body.linearVelocity.x) / (2f * player.deceleration);
                    keys(Mathf.Abs(dx - stopping) < 0.18f ? Array.Empty<Key>() : new[] { dx > stopping ? Key.D : Key.A });
                }
                yield return 0.02f;
            }
            keys(Array.Empty<Key>());
            check(!manager.IsGameOver && player.Body.position.y >= 22f && generator.TotalRemoved > 0,
                "Keyboard climb succeeds through mixed platforms while generation and high-water cleanup continue");
            var oldBranches = new List<Transform>(generator.Platforms);
            manager.RestartRun();
            yield return 0.04f;
            check(oldBranches.TrueForAll(t => t == null) && generator.Platforms.TrueForAll(t => t != null &&
                (t.GetComponent<PlatformerBreakablePlatform>() == null || !t.GetComponent<PlatformerBreakablePlatform>().IsBreaking)),
                "Replay destroys all old platform states and recreates fresh moving/breakable branches");
            generator.staticPlatformWeight = generator.breakablePlatformWeight = 0f;
            generator.movingPlatformWeight = 1f;
            manager.RestartRun();
            yield return 0.04f;
            check(generator.Platforms.Exists(t => t.GetComponent<PlatformerMovingPlatform>() != null) &&
                generator.Platforms.TrueForAll(t => t.GetComponent<PlatformerMovingPlatform>() == null ||
                    Vector2.Distance(t.GetComponent<PlatformerMovingPlatform>().Body.position, t.GetComponent<PlatformerMovingPlatform>().Origin) < 0.1f),
                "Replay recreates moving platforms at the start of their travel");
            generator.movingPlatformWeight = 0f; generator.breakablePlatformWeight = 1f;
            manager.RestartRun();
            yield return 0.04f;
            var consumed = FindBreakable(generator);
            consumed.OnPlayerBounce();
            manager.RestartRun();
            yield return 0.04f;
            check(consumed == null && generator.Platforms.Exists(t => t.GetComponent<PlatformerBreakablePlatform>() != null) &&
                generator.Platforms.TrueForAll(t => t.GetComponent<PlatformerBreakablePlatform>() == null || !t.GetComponent<PlatformerBreakablePlatform>().IsBreaking),
                "Replay cancels a pending break and creates unconsumed breakable platforms");
            manager.QuitRun();
            yield return 0.04f;
            check(generator.Platforms.Count == 0 && manager.State == PlatformerRunState.NotStarted,
                "Quit clears every platform type and returns to Start");
        }

        static IEnumerator<float> CheckSharedGeneration(GameManager manager, Action<bool, string> check)
        {
            var g = manager.platformGenerator;
            var tuning = new EnemyVerificationSettings(g);
            var p = manager.player;
            string saved = JsonUtility.ToJson(g);
            var debug = new List<string>();
            Application.LogCallback capture = (message, stack, type) => { if (message.StartsWith("[TreeClimb Generation]")) debug.Add(message); };
            Application.logMessageReceived += capture;
            var rows = new List<string> { "profile,index,type,spawn_x,spawn_y,gap,actual_travel" };
            try
            {
                check(!g.showGenerationDebug, "Generation debugging is disabled by default");
                g.seed = 54321;
                g.staticPlatformMinimumScore = g.breakablePlatformMinimumScore = g.movingPlatformMinimumScore = 0;
                g.generationDistanceAhead = 48f;
                g.HorizontalTravelRange = g.VerticalTravelRange = 1000f;
                var baseline = new List<Vector2>();
                int baselineCount = 0;
                for (int profile = 0; profile < 5; profile++)
                {
                    g.staticPlatformWeight = profile == 0 || profile == 4 ? 1f : 0f;
                    g.breakablePlatformWeight = profile == 1 || profile == 4 ? 1f : 0f;
                    g.movingPlatformWeight = profile == 2 || profile == 3 || profile == 4 ? 1f : 0f;
                    g.horizontalMovementChance = profile == 3 ? 0f : profile == 4 ? 0.5f : 1f;
                    tuning.SpawnChance = g.powerupSpawnChance = profile == 4 ? 1f : 0f;
                    g.showGenerationDebug = profile == 4;
                    manager.RestartRun(); p.Body.simulated = false;
                    yield return 0.06f;
                    bool same = profile == 0 || baselineCount == g.TotalSpawned;
                    bool spacing = true, types = true, noDuplicates = true;
                    int generated = 0, movingCount = 0, breakingCount = 0;
                    var unique = new HashSet<int>();
                    for (int i = 0; i < g.Platforms.Count; i++)
                    {
                        var branch = g.Platforms[i];
                        var mover = branch.GetComponent<PlatformerMovingPlatform>();
                        var breaker = branch.GetComponent<PlatformerBreakablePlatform>();
                        Vector2 position = mover != null ? mover.Origin : (Vector2)branch.position;
                        string kind = mover != null ? "Moving" : breaker != null ? "Breakable" : "Static";
                        if (profile == 0) baseline.Add(position); else same &= i < baseline.Count && Vector2.Distance(position, baseline[i]) < 0.0001f;
                        noDuplicates &= unique.Add(branch.GetInstanceID());
                        if (!branch.name.Contains(" Branch ")) continue; // Authored starting branches are retained.
                        generated++;
                        if (mover != null) movingCount++;
                        if (breaker != null) breakingCount++;
                        types &= profile == 4 || (profile == 0 ? kind == "Static" : profile == 1 ? kind == "Breakable" : kind == "Moving");
                        Vector2 previous = i == 0 ? position : baseline[i - 1];
                        float gap = position.y - previous.y;
                        float dx = Mathf.Abs(g.GetHorizontalDelta(previous.x, position.x));
                        spacing &= gap >= g.minimumVerticalSpacing - 0.001f && gap <= g.maximumVerticalSpacing + 0.001f &&
                            dx >= g.minimumHorizontalOffset - 0.001f && dx <= g.maximumHorizontalStep + 0.001f && Mathf.Abs(position.x) <= g.horizontalSpawnRange + 0.001f;
                        rows.Add(profile + "," + i + "," + kind + "," + position.x + "," + position.y + "," + gap + "," + (mover != null ? mover.ActualTravelRange : 0f));
                    }
                    if (profile == 0) baselineCount = g.TotalSpawned;
                    int active = 0;
                    foreach (Transform child in g.transform) if (child.gameObject.activeSelf) active++;
                    check(same && g.Platforms.Count == baselineCount && active == baselineCount && noDuplicates,
                        "Profile " + profile + " has the same " + baselineCount + " unique spawn positions/count as static-only, including with extras enabled");
                    check(generated > 15 && spacing && types && (profile != 4 || movingCount > 0 && breakingCount > 0),
                        "Profile " + profile + " uses shared spacing and the configured eligible weights without inserted recovery rows");
                    if (profile == 3) check(g.Platforms.Exists(t => t.GetComponent<PlatformerMovingPlatform>() != null && t.GetComponent<PlatformerMovingPlatform>().ActualTravelRange > 0.02f),
                        "Vertical movement remains nonzero while initial spacing matches the static sequence");
                    int count = g.TotalSpawned;
                    yield return 0.06f;
                    check(g.TotalSpawned == count, "Repeated generation updates do not duplicate already-covered slots (profile " + profile + ")");
                }
                check(debug.Count > 15 && debug.TrueForAll(line => line.Contains("index=") && line.Contains("type=") && line.Contains("spawn=") && line.Contains("deltaY=")),
                    "Optional generation logging reports each index, type, initial position and previous-position gap");
                System.IO.Directory.CreateDirectory("Logs/SpecialGenerationReview");
                System.IO.File.WriteAllLines("Logs/SpecialGenerationReview/SharedSequence.csv", rows);
                System.IO.File.WriteAllLines("Logs/SpecialGenerationReview/GenerationDebug.txt", debug);
                manager.QuitRun();
            }
            finally
            {
                Application.logMessageReceived -= capture;
                JsonUtility.FromJsonOverwrite(saved, g);
            }
        }

        static PlatformerMovingPlatform FindMover(PlatformGenerator generator, PlatformerMovementAxis axis, float aboveY)
        {
            foreach (var branch in generator.Platforms)
            {
                var mover = branch.GetComponent<PlatformerMovingPlatform>();
                if (mover != null && mover.axis == axis && mover.Origin.y > aboveY) return mover;
            }
            return null;
        }
        static PlatformerBreakablePlatform FindBreakable(PlatformGenerator generator)
        {
            foreach (var branch in generator.Platforms)
            {
                var result = branch.GetComponent<PlatformerBreakablePlatform>();
                if (result != null && branch.position.y > 4f) return result;
            }
            return null;
        }
        static IEnumerator<float> CheckLanding(GameManager manager, Transform platform, Action<bool, string> check, string type, Action<Key[]> keys)
        {
            foreach (var branch in manager.platformGenerator.Platforms)
            {
                branch.GetComponent<BoxCollider2D>().enabled = branch == platform;
                foreach (var enemy in branch.GetComponentsInChildren<PlatformEnemy>()) enemy.GetComponent<BoxCollider2D>().enabled = false;
                foreach (var leaf in branch.GetComponentsInChildren<LeafPowerup>()) leaf.GetComponent<BoxCollider2D>().enabled = false;
            }
            keys(Array.Empty<Key>());
            var mover = platform.GetComponent<PlatformerMovingPlatform>();
            var player = manager.player;
            Vector2 origin = mover.Origin;
            player.ResetRun(new Vector2(origin.x, origin.y - mover.TravelDistance - 0.8f), true);
            player.Body.linearVelocity = Vector2.up * player.bounceSpeed;
            yield return 0.18f;
            check(player.BounceCount == 0 && player.Body.linearVelocity.y > 0f,
                "Player passes upward through " + type + " platform without a false bounce");
            float end = Time.time + 1.6f;
            while (player.BounceCount == 0 && Time.time < end) yield return 0.02f;
            check(player.BounceCount == 1 && player.Body.linearVelocity.y > 0f && Mathf.Approximately(player.LastBounceSpeed, player.bounceSpeed),
                "Descending onto " + type + " platform produces one normal bounce");
            yield return 0.06f;
            check(player.BounceCount == 1, "Single contact on " + type + " platform does not bounce repeatedly");
            player.Body.simulated = false;
        }
    }
}
