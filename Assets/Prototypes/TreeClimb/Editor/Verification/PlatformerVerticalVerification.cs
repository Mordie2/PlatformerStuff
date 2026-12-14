using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TreeClimb.Editor
{
    public static class PlatformerVerticalVerification
    {
        [MenuItem("Tree Climb/Verification/Gameplay/Verify Vertical Bounce", false, 310)]
        public static void Run()
        {
            if (EditorApplication.isPlaying) return;
            SessionState.SetBool("TreeClimb.VerticalOnly", true);
            PrototypeVerification.Run();
        }
        public static IEnumerator<float> CheckVertical(GameManager manager, Action<bool, string> check, Action<Key[]> keys)
        {
            var p = manager.player;
            var g = manager.platformGenerator;
            var tuning = new EnemyVerificationSettings(g);
            manager.deathFallDistance = 1000f;
            tuning.SpawnChance = g.powerupSpawnChance = 0f;
            manager.UseKeyboard(); keys(Array.Empty<Key>());
            manager.RestartRun();
            foreach (var branch in g.Platforms) branch.GetComponent<BoxCollider2D>().enabled = false;
            g.enabled = false; // Keep collision fixtures isolated; movers still read IsRunning. 
            var lower = MakeMover(g, new Vector2(0, 20), 0.25f, 0.175f);
            var upper = MakeMover(g, new Vector2(0, 21.8f), 0.25f, 0.175f);
            p.ResetRun(new Vector2(0, 20.55f), true);
            p.Body.linearVelocity = Vector2.down;
            float maxY = p.Body.position.y;
            var trace = new List<string> { "time,player_y,player_vy,lower_y,lower_vy,upper_y,upper_vy,bounces" };
            float until = Time.time + 2.4f;
            while (Time.time < until)
            {
                yield return 0.02f;
                maxY = Mathf.Max(maxY, p.Body.position.y);
                trace.Add(Time.time + "," + p.Body.position.y + "," + p.Body.linearVelocity.y + "," + lower.Body.position.y + "," + lower.Body.linearVelocity.y +
                    "," + upper.Body.position.y + "," + upper.Body.linearVelocity.y + "," + p.BounceCount);
            }
            Directory.CreateDirectory("Logs/VerticalBounceReview");
            File.WriteAllLines("Logs/VerticalBounceReview/StackedMovingTrace.csv", trace);
            check(p.BounceCount > 0 && maxY > 22.6f,
                "Normal bounce separates from stacked vertical movers and passes through the upper branch (peak=" + maxY + ", bounces=" + p.BounceCount + ")");
            upper.GetComponent<BoxCollider2D>().enabled = false;
            lower.Configure(PlatformerMovementAxis.Vertical, 0.25f, 0.175f, p.horizontalLimit);
            p.ResetRun(new Vector2(lower.Body.position.x, lower.Body.position.y + 0.55f), true);
            p.Body.linearVelocity = Vector2.down;
            float lastLanding = -100f, lastLandingY = 0f;
            bool singleContact = true, fullArc = true;
            int count = 0, upwardLandings = 0, downwardLandings = 0;
            var repeatedTrace = new List<string> { "time,y,vy,bounces,platform_y,platform_vy" };
            until = Time.time + 9f;
            while (Time.time < until)
            {
                yield return 0.02f;
                repeatedTrace.Add(Time.time + "," + p.Body.position.y + "," + p.Body.linearVelocity.y + "," + p.BounceCount + "," + lower.Body.position.y + "," + lower.StepVelocity.y);
                if (p.BounceCount != count)
                {
                    singleContact &= p.BounceCount == count + 1 && Time.time - lastLanding > 0.6f;
                    count = p.BounceCount; lastLanding = Time.time; lastLandingY = p.Body.position.y;
                    if (lower.StepVelocity.y > 0.1f) upwardLandings++;
                    if (lower.StepVelocity.y < -0.1f) downwardLandings++;
                }
                if (Time.time - lastLanding > 0.25f && Time.time - lastLanding < 0.3f)
                    fullArc &= p.Body.position.y > lastLandingY + 1.5f;
            }
            File.WriteAllLines("Logs/VerticalBounceReview/RepeatedLandingTrace.csv", repeatedTrace);
            check(singleContact && fullArc && count >= 8 && upwardLandings > 0 && downwardLandings > 0,
                "Repeated vertical landings each separate into a full normal bounce in both directions (up=" + upwardLandings + ", down=" + downwardLandings + ", contacts=" + singleContact + ", arc=" + fullArc + ")");

            // A platform overtaking an ASCENDING player must not invent a landing or
            // replace that player's ballistic velocity with the kinematic velocity.
            p.Body.simulated = false;
            lower.Configure(PlatformerMovementAxis.Vertical, 5f, 0.5f, p.horizontalLimit);
            p.ResetRun(new Vector2(lower.Origin.x, lower.Origin.y + lower.HalfHeight + 0.325f + 0.01f), true);
            p.Body.linearVelocity = Vector2.up * 3f;
            yield return 0.08f;
            check(p.BounceCount == 0 && p.Body.linearVelocity.y > 0f && p.Body.linearVelocity.y < 3f,
                "A vertical platform overtaking an ascending player neither bounces nor pushes/cancels their ascent");

            g.enabled = true;
            g.staticPlatformMinimumScore = g.breakablePlatformMinimumScore = g.movingPlatformMinimumScore = 0;
            g.staticPlatformWeight = g.breakablePlatformWeight = 0f; g.movingPlatformWeight = 1f;
            g.platformMovementSpeed = 0.25f;
            g.HorizontalTravelRange = 0.2f; g.VerticalTravelRange = 0.3f;
            g.horizontalMovementChance = 1f;
            manager.RestartRun(); p.Body.simulated = false;
            yield return 0.06f;
            var horizontal = g.Platforms.Find(t => t.GetComponent<PlatformerMovingPlatform>() != null).GetComponent<PlatformerMovingPlatform>();
            check(horizontal.ActualTravelRange > 0f && horizontal.ActualTravelRange <= 0.201f && Mathf.Abs(g.VerticalTravelRange - 0.3f) < 0.001f,
                "Horizontal total travel changes its own axis without changing the saved vertical range");
            g.horizontalMovementChance = 0f;
            manager.RestartRun(); p.Body.simulated = false;
            yield return 0.06f;
            var vertical = g.Platforms.Find(t => t.GetComponent<PlatformerMovingPlatform>() != null).GetComponent<PlatformerMovingPlatform>();
            check(vertical.ActualTravelRange > 0.02f && vertical.ActualTravelRange <= 0.301f,
                "Vertical total travel is endpoint-to-endpoint and fits actual motion between the unchanged neighboring spawn positions");
            g.VerticalTravelRange = 6.68f;
            manager.RestartRun(); p.Body.simulated = false;
            yield return 0.06f;
            float previousTop = float.NegativeInfinity;
            bool separated = true, clamped = false;
            foreach (var branch in g.Platforms)
            {
                var mover = branch.GetComponent<PlatformerMovingPlatform>();
                float center = mover != null ? mover.Origin.y : branch.position.y;
                float halfTravel = mover != null ? mover.TravelDistance : 0f;
                separated &= center - halfTravel - 0.125f >= previousTop + g.minimumPlatformClearance - 0.02f;
                previousTop = center + halfTravel + 0.125f;
                if (mover != null) clamped |= mover.ActualTravelRange < g.VerticalTravelRange;
            }
            check(separated && clamped && Mathf.Abs(g.VerticalTravelRange - 6.68f) < 0.001f,
                "The legacy 3.34 half-range stays saved as 6.68 total; generated envelopes shorten travel without overlaps");
            // Exercise the real generated motion over a complete cycle, including ranges
            // that the former hidden ~0.20-unit horizontal cap silently ignored.
            g.platformMovementSpeed = 2.4f;
            var measurements = new List<string> { "axis,requested,limit,allocated,measured" };
            foreach (bool horizontalAxis in new[] { true, false })
            {
                g.horizontalMovementChance = horizontalAxis ? 1f : 0f;
                foreach (float requested in horizontalAxis ? new[] { 0.2f, 0.5f, 1f, 2f, 1000f } : new[] { 0.2f, 0.5f, 0.8f, 1000f })
                {
                    if (horizontalAxis) g.HorizontalTravelRange = requested; else g.VerticalTravelRange = requested;
                    manager.RestartRun(); p.Body.simulated = false;
                    yield return 0.06f;
                    var moving = g.Platforms.Find(t => t.GetComponent<PlatformerMovingPlatform>() != null).GetComponent<PlatformerMovingPlatform>();
                    float limit = horizontalAxis ? g.HorizontalTravelLimit : g.VerticalTravelLimit;
                    float expected = moving.ActualTravelRange;
                    float low = float.PositiveInfinity, high = float.NegativeInfinity;
                    float end = Time.time + expected * 2f / 2.4f + 0.12f;
                    while (Time.time < end)
                    {
                        yield return 0.02f;
                        float coordinate = horizontalAxis ? moving.Body.position.x : moving.Body.position.y;
                        low = Mathf.Min(low, coordinate); high = Mathf.Max(high, coordinate);
                    }
                    measurements.Add((horizontalAxis ? "H" : "V") + "," + requested + "," + limit + "," + moving.ActualTravelRange + "," + (high - low));
                    check(expected > 0.01f && expected <= Mathf.Min(requested, limit) + 0.001f && high - low > Mathf.Max(expected * 0.4f, expected - 0.07f) && high - low <= expected + 0.01f,
                        (horizontalAxis ? "Horizontal" : "Vertical") + " requested " + requested + " has upper bound " + limit + " and physically travels its locally fitted range: " + (high - low));
                }
            }
            File.WriteAllLines("Logs/VerticalBounceReview/TravelRangeMeasurements.csv", measurements);
            manager.QuitRun();
            yield return 0.04f;
        }
        static PlatformerMovingPlatform MakeMover(PlatformGenerator generator, Vector2 position, float speed, float halfRange)
        {
            var obj = UnityEngine.Object.Instantiate(generator.platformPrefab, position, Quaternion.identity, generator.transform);
            obj.name = "Vertical bounce regression fixture";
            generator.Platforms.Add(obj.transform);
            var mover = obj.AddComponent<PlatformerMovingPlatform>();
            mover.Configure(PlatformerMovementAxis.Vertical, speed, halfRange, generator.player.horizontalLimit);
            return mover;
        }
    }
}
