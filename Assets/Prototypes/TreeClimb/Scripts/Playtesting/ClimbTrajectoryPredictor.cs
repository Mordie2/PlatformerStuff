using UnityEngine;

namespace TreeClimb
{
    public struct TrajectoryPrediction
    {
        public bool isReachable;
        public bool usesWrap;
        public bool requiresApexClimb;
        public float landingTime;
        public Vector2 targetPositionAtLanding;
        public float targetTopAtLanding;
        public float predictedLandX;
        public float minReachX;
        public float maxReachX;
        public float horizontalError;
        public float requiredSteerFraction;
        public float uncertaintyRadius;
    }

    public sealed class ClimbTrajectoryPredictor
    {
        public const int ArcPointCount = 12;
        public readonly Vector2[] selectedArcPoints = new Vector2[ArcPointCount];
        public bool hasSelectedArc;

        public static Vector2 PredictPlatformPosition(
            in PlayerPerception player,
            in PerceivedPlatform platform,
            float seconds,
            AgentPerceptionMode mode,
            float movingAccuracy,
            float predErrorBias)
        {
            if (platform.kind != PlannedPlatformKind.Moving || seconds <= 0f)
                return platform.position;

            Vector2 exact = platform.mover != null
                ? platform.mover.PredictPositionAfter(seconds)
                : platform.position;

            if (mode != AgentPerceptionMode.HumanLike && movingAccuracy >= 0.99f)
                return exact;

            // HumanLike infers linear velocity within observed bounds rather than internal phase.
            Vector2 linear = platform.position + platform.velocity * Mathf.Min(seconds, 0.45f);
            if (platform.mover != null)
            {
                Vector2 spanMin = platform.inferredMinPos;
                Vector2 spanMax = platform.inferredMaxPos;
                if ((spanMax - spanMin).sqrMagnitude > 0.001f)
                {
                    linear.x = Mathf.Clamp(linear.x, spanMin.x - 0.35f, spanMax.x + 0.35f);
                    linear.y = Mathf.Clamp(linear.y, spanMin.y - 0.35f, spanMax.y + 0.35f);
                }
            }

            float alpha = Mathf.Clamp01(movingAccuracy);
            Vector2 blended = Vector2.Lerp(linear, exact, mode == AgentPerceptionMode.HumanLike ? alpha * 0.72f : alpha);
            blended.x += predErrorBias * 0.45f;
            return blended;
        }

        public static TrajectoryPrediction PredictToPlatform(
            in PlayerPerception player,
            in PerceivedPlatform platform,
            float desiredLandingX,
            AgentPerceptionMode mode,
            float wrapAwareness,
            float movingAccuracy,
            float predErrorBias)
        {
            TrajectoryPrediction result = default;
            float g = Mathf.Max(0.1f, player.gravity);
            float feetY0 = player.feetY;
            float vy0 = player.velocity.y;
            float targetTop = platform.topY;

            if (player.isFlying)
            {
                // Predict coasting arc after Rocket ends
                float fRem = Mathf.Max(0f, player.flightRemaining);
                float vyExit = Mathf.Max(player.velocity.y, player.rocketSpeed);
                float feetExit = feetY0 + vyExit * fRem;
                float exitDisc = vyExit * vyExit - 2f * g * (targetTop - feetExit);
                if (exitDisc >= 0f)
                {
                    float tAfterExit = (vyExit + Mathf.Sqrt(exitDisc)) / g;
                    if (tAfterExit > 0.01f && vyExit - g * tAfterExit <= 0f)
                    {
                        float tTotal = fRem + tAfterExit;
                        return EvaluateHorizontalFit(player, platform, desiredLandingX, tTotal, targetTop, platform.position, wrapAwareness, false);
                    }
                }
                result.isReachable = false;
                return result;
            }

            // Iteratively solve vertical crossing time for potentially moving vertical platforms (3 fixed-point passes)
            float tCross = -1f;
            Vector2 predictedPlatPos = platform.position;
            float predictedTop = platform.topY;
            bool requiresClimb = vy0 > 0f;

            for (int iter = 0; iter < 3; iter++)
            {
                float guessT = tCross > 0f ? tCross : 0.25f;
                predictedPlatPos = PredictPlatformPosition(player, platform, guessT, mode, movingAccuracy, predErrorBias);
                predictedTop = predictedPlatPos.y + platform.halfHeight;

                float dy = predictedTop - feetY0;
                float disc = vy0 * vy0 - 2f * g * dy;
                if (disc < 0f)
                {
                    tCross = -1f;
                    break;
                }

                float root = (vy0 + Mathf.Sqrt(disc)) / g;
                float vyAtLand = vy0 - g * root;
                if (root <= 0.001f || vyAtLand > 0.05f)
                {
                    tCross = -1f;
                    break;
                }
                tCross = root;
                if (platform.kind != PlannedPlatformKind.Moving || platform.moveAxis == PlatformerMovementAxis.Horizontal)
                    break;
            }

            if (tCross <= 0f)
            {
                result.isReachable = false;
                result.targetPositionAtLanding = predictedPlatPos;
                result.targetTopAtLanding = predictedTop;
                result.uncertaintyRadius = predErrorBias + (platform.kind == PlannedPlatformKind.Moving ? (1f - movingAccuracy) * 0.6f : 0f);
                return result;
            }

            return EvaluateHorizontalFit(player, platform, desiredLandingX + predictedPlatPos.x - platform.position.x, tCross, predictedTop, predictedPlatPos, wrapAwareness, requiresClimb);
        }

        static TrajectoryPrediction EvaluateHorizontalFit(
            in PlayerPerception player,
            in PerceivedPlatform platform,
            float targetLandX,
            float tLand,
            float topAtLand,
            Vector2 platPosAtLand,
            float wrapAwareness,
            bool requiresClimb)
        {
            float halfLimit = player.horizontalLimit;
            float period = halfLimit * 2f;
            float x0 = player.position.x;
            float vx0 = player.velocity.x;
            float maxSpd = player.moveSpeed * (player.isFlying ? player.rocketSteeringMultiplier : 1f);
            float accel = player.acceleration;
            float decel = player.deceleration;
            float wind = player.windStrength;

            float xMinUnwrapped = x0 + IntegrateDisplacement(vx0, -1f, maxSpd, accel, decel, wind, tLand);
            float xMaxUnwrapped = x0 + IntegrateDisplacement(vx0, 1f, maxSpd, accel, decel, wind, tLand);
            float xCoastUnwrapped = x0 + IntegrateDisplacement(vx0, 0f, maxSpd, accel, decel, wind, tLand);

            // Allow landing anywhere the player's collider overlaps the platform surface within TryBounce inset.
            float margin = Mathf.Max(0.05f, platform.width * 0.5f + player.colliderSize.x * 0.35f - 0.06f);
            float bestDiff = float.PositiveInfinity;
            float bestTargetCopyX = targetLandX;
            bool bestWrap = false;

            int copies = player.screenWrapping && wrapAwareness > 0.05f ? 1 : 0;
            for (int c = -copies; c <= copies; c++)
            {
                float candidateX = targetLandX + c * period;
                float diff = Mathf.Abs(candidateX - xCoastUnwrapped);
                bool insideReach = candidateX + margin >= xMinUnwrapped && candidateX - margin <= xMaxUnwrapped;
                if (c != 0)
                {
                    if (!insideReach || wrapAwareness < 0.2f) continue;
                    // Penalize partial wrap awareness slightly so novices ignore subtle wrap opportunities.
                    diff *= (1.35f - 0.35f * wrapAwareness);
                }
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    bestTargetCopyX = candidateX;
                    bestWrap = c != 0;
                }
            }

            float platMinCopy = bestTargetCopyX - margin;
            float platMaxCopy = bestTargetCopyX + margin;
            bool reachable = xMaxUnwrapped >= platMinCopy && xMinUnwrapped <= platMaxCopy;

            float clampedLandX = Mathf.Clamp(bestTargetCopyX, xMinUnwrapped, xMaxUnwrapped);
            float wrappedPredX = player.screenWrapping
                ? Mathf.Repeat(clampedLandX + halfLimit, period) - halfLimit
                : Mathf.Clamp(clampedLandX, -halfLimit, halfLimit);

            float span = Mathf.Max(0.01f, (xMaxUnwrapped - xMinUnwrapped) * 0.5f);
            float reqFrac = Mathf.Clamp(Mathf.Abs(bestTargetCopyX - xCoastUnwrapped) / span, 0f, 2f);

            return new TrajectoryPrediction
            {
                isReachable = reachable,
                usesWrap = bestWrap,
                requiresApexClimb = requiresClimb,
                landingTime = tLand,
                targetPositionAtLanding = platPosAtLand,
                targetTopAtLanding = topAtLand,
                predictedLandX = wrappedPredX,
                minReachX = xMinUnwrapped,
                maxReachX = xMaxUnwrapped,
                horizontalError = Mathf.Abs(clampedLandX - bestTargetCopyX),
                requiredSteerFraction = reqFrac,
                uncertaintyRadius = platform.kind == PlannedPlatformKind.Moving ? 0.25f : 0.05f
            };
        }

        public static float IntegrateDisplacement(
            float vx0,
            float inputDir,
            float maxSpeed,
            float acceleration,
            float deceleration,
            float wind,
            float time)
        {
            if (time <= 0f) return 0f;
            float targetVx = inputDir * maxSpeed + wind;
            float rate = Mathf.Abs(inputDir) < 0.001f ? Mathf.Max(0.1f, deceleration) : Mathf.Max(0.1f, acceleration);
            float dv = Mathf.Abs(targetVx - vx0);
            float tRamp = Mathf.Min(time, dv / rate);
            float vxEnd = Mathf.MoveTowards(vx0, targetVx, rate * tRamp);
            float disp = 0.5f * (vx0 + vxEnd) * tRamp;
            float tCruise = time - tRamp;
            if (tCruise > 0f) disp += vxEnd * tCruise;
            return disp;
        }

        public static TrajectoryPrediction PredictHypothetical(
            in PlayerPerception player,
            float fromFeetY,
            float fromX,
            float fromVy,
            in PerceivedPlatform toPlat,
            AgentPerceptionMode mode,
            float wrapAwareness,
            float movingAccuracy)
        {
            PlayerPerception hypothetical = player;
            hypothetical.position = new Vector2(fromX, fromFeetY + player.colliderSize.y * 0.5f);
            hypothetical.feetY = fromFeetY;
            hypothetical.velocity = new Vector2(0f, fromVy);
            hypothetical.isFlying = false;
            return PredictToPlatform(hypothetical, toPlat, toPlat.position.x, mode, wrapAwareness, movingAccuracy, 0f);
        }

        public void BuildVisualArc(in PlayerPerception player, float steerDir, float tEnd)
        {
            if (tEnd <= 0.01f)
            {
                hasSelectedArc = false;
                return;
            }
            hasSelectedArc = true;
            float halfLimit = player.horizontalLimit;
            float period = halfLimit * 2f;
            float g = Mathf.Max(0.1f, player.gravity);
            float maxSpd = player.moveSpeed * (player.isFlying ? player.rocketSteeringMultiplier : 1f);

            for (int i = 0; i < ArcPointCount; i++)
            {
                float t = tEnd * (i / (float)(ArcPointCount - 1));
                float dx = IntegrateDisplacement(player.velocity.x, steerDir, maxSpd, player.acceleration, player.deceleration, player.windStrength, t);
                float x = player.position.x + dx;
                if (player.screenWrapping && period > 0.1f)
                    x = Mathf.Repeat(x + halfLimit, period) - halfLimit;
                else
                    x = Mathf.Clamp(x, -halfLimit, halfLimit);

                float y = player.isFlying
                    ? player.position.y + Mathf.Max(player.velocity.y, player.rocketSpeed) * Mathf.Min(t, player.flightRemaining)
                        + (t > player.flightRemaining ? (player.rocketSpeed * (t - player.flightRemaining) - 0.5f * g * (t - player.flightRemaining) * (t - player.flightRemaining)) : 0f)
                    : player.position.y + player.velocity.y * t - 0.5f * g * t * t;

                selectedArcPoints[i] = new Vector2(x, y);
            }
        }
    }
}
