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
        public const int ArcPointCount = 16;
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

            // HumanLike infers linear velocity within observed/reflected bounds rather than reading internal phase.
            Vector2 linear = platform.position + platform.velocity * Mathf.Min(seconds, 0.85f);
            if (platform.mover != null)
            {
                Vector2 spanMin = platform.inferredMinPos;
                Vector2 spanMax = platform.inferredMaxPos;
                if ((spanMax - spanMin).sqrMagnitude > 0.002f)
                {
                    linear.x = PingPongInBounds(linear.x, spanMin.x, spanMax.x);
                    linear.y = PingPongInBounds(linear.y, spanMin.y, spanMax.y);
                }
            }

            float alpha = Mathf.Clamp01(movingAccuracy);
            float blend = mode == AgentPerceptionMode.HumanLike ? alpha * 0.85f : alpha;
            Vector2 blended = Vector2.Lerp(linear, exact, blend);
            blended.x += predErrorBias * 0.45f;
            return blended;
        }

        static float PingPongInBounds(float value, float min, float max)
        {
            float span = max - min;
            if (span <= 0.001f) return value;
            if (value >= min && value <= max) return value;
            return min + Mathf.PingPong(value - min, span);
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

            if (player.isFlying)
            {
                // Match PlayerController rocket climb velocity ramp + post-rocket ballistic coasting arc.
                float dt = Time.fixedDeltaTime > 0.001f ? Time.fixedDeltaTime : 0.02f;
                float rem = Mathf.Max(0f, player.flightRemaining);
                float vyExit = Mathf.Max(0f, vy0);
                float feetExit = feetY0;
                int fSteps = Mathf.CeilToInt(rem / dt);
                for (int s = 0; s < fSteps; s++)
                {
                    float stepDt = Mathf.Min(dt, rem - s * dt);
                    vyExit = Mathf.MoveTowards(vyExit, player.rocketSpeed, player.rocketSpeed * 6f * stepDt);
                    feetExit += vyExit * stepDt;
                }

                float exitTop = platform.topY;
                if (platform.kind == PlannedPlatformKind.Moving)
                {
                    float roughTime = rem + (vyExit + Mathf.Sqrt(Mathf.Max(0f, vyExit * vyExit + 2f * g * Mathf.Max(0f, feetExit - platform.topY)))) / g;
                    exitTop = PredictPlatformPosition(player, platform, roughTime, mode, movingAccuracy, predErrorBias).y + platform.halfHeight;
                }

                float exitDisc = vyExit * vyExit - 2f * g * (exitTop - feetExit);
                if (exitDisc >= 0f)
                {
                    float tAfterExit = (vyExit + Mathf.Sqrt(exitDisc)) / g;
                    if (tAfterExit > 0.01f && vyExit - g * tAfterExit <= 0f)
                    {
                        float tTotal = rem + tAfterExit;
                        var pPos = PredictPlatformPosition(player, platform, tTotal, mode, movingAccuracy, predErrorBias);
                        return EvaluateHorizontalFit(player, platform, desiredLandingX + pPos.x - platform.position.x, tTotal, pPos.y + platform.halfHeight, pPos, wrapAwareness, false, mode, movingAccuracy);
                    }
                }
                result.isReachable = false;
                return result;
            }

            // Multi-interception solver for static and moving platforms.
            float tCross = -1f;
            Vector2 predictedPlatPos = platform.position;
            float predictedTop = platform.topY;
            bool requiresClimb = vy0 > 0f;

            for (int iter = 0; iter < 5; iter++)
            {
                float guessT = tCross > 0f ? tCross : (vy0 > 0f ? vy0 / g + 0.25f : 0.22f);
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

                bool converged = tCross > 0f && Mathf.Abs(root - tCross) < 0.008f;
                tCross = root;
                if (converged || platform.kind != PlannedPlatformKind.Moving || platform.moveAxis == PlatformerMovementAxis.Horizontal)
                    break;
            }

            // Fallback descending scan for vertical movers (captures rising mover interception even if fixed-point diverged).
            if (tCross <= 0f && platform.kind == PlannedPlatformKind.Moving && platform.moveAxis == PlatformerMovementAxis.Vertical)
            {
                float tStart = Mathf.Max(0.02f, vy0 > 0f ? vy0 / g : 0.02f);
                float tEnd = tStart + 1.35f;
                float prevDiff = (feetY0 + vy0 * tStart - 0.5f * g * tStart * tStart)
                    - (PredictPlatformPosition(player, platform, tStart, mode, movingAccuracy, predErrorBias).y + platform.halfHeight);

                for (float ts = tStart + 0.04f; ts <= tEnd; ts += 0.04f)
                {
                    Vector2 pAtT = PredictPlatformPosition(player, platform, ts, mode, movingAccuracy, predErrorBias);
                    float topT = pAtT.y + platform.halfHeight;
                    float feetAtT = feetY0 + vy0 * ts - 0.5f * g * ts * ts;
                    float curDiff = feetAtT - topT;
                    if (prevDiff >= -0.04f && curDiff <= 0.02f)
                    {
                        float frac = Mathf.Clamp01(prevDiff / Mathf.Max(0.0001f, prevDiff - curDiff));
                        tCross = Mathf.Lerp(ts - 0.04f, ts, frac);
                        predictedPlatPos = PredictPlatformPosition(player, platform, tCross, mode, movingAccuracy, predErrorBias);
                        predictedTop = predictedPlatPos.y + platform.halfHeight;
                        break;
                    }
                    prevDiff = curDiff;
                }
            }

            if (tCross <= 0f)
            {
                result.isReachable = false;
                result.targetPositionAtLanding = predictedPlatPos;
                result.targetTopAtLanding = predictedTop;
                result.uncertaintyRadius = predErrorBias + (platform.kind == PlannedPlatformKind.Moving ? (1f - movingAccuracy) * 0.6f : 0f);
                return result;
            }

            return EvaluateHorizontalFit(
                player,
                platform,
                desiredLandingX + predictedPlatPos.x - platform.position.x,
                tCross,
                predictedTop,
                predictedPlatPos,
                wrapAwareness,
                requiresClimb,
                mode,
                movingAccuracy);
        }

        static TrajectoryPrediction EvaluateHorizontalFit(
            in PlayerPerception player,
            in PerceivedPlatform platform,
            float targetLandX,
            float tLand,
            float topAtLand,
            Vector2 platPosAtLand,
            float wrapAwareness,
            bool requiresClimb,
            AgentPerceptionMode mode,
            float movingAccuracy)
        {
            float halfLimit = player.horizontalLimit;
            float period = halfLimit * 2f;
            float x0 = player.position.x;
            float vx0 = player.velocity.x;
            float maxSpd = player.moveSpeed * (player.isFlying ? player.rocketSteeringMultiplier : 1f);
            float accel = player.acceleration;
            float decel = player.deceleration;
            float wind = player.windStrength;

            float dt = Time.fixedDeltaTime > 0.001f ? Time.fixedDeltaTime : 0.02f;
            SimulateHorizontalDiscrete(0f, vx0, -1f, maxSpd, accel, decel, wind, tLand, dt, out float dxMin, out _);
            SimulateHorizontalDiscrete(0f, vx0, 1f, maxSpd, accel, decel, wind, tLand, dt, out float dxMax, out _);
            SimulateHorizontalDiscrete(0f, vx0, 0f, maxSpd, accel, decel, wind, tLand, dt, out float dxCoast, out _);

            float xMinUnwrapped = x0 + dxMin;
            float xMaxUnwrapped = x0 + dxMax;
            float xCoastUnwrapped = x0 + dxCoast;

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
            float unc = platform.kind == PlannedPlatformKind.Moving
                ? (mode == AgentPerceptionMode.HumanLike ? (1f - movingAccuracy * 0.7f) * 0.35f : (1f - movingAccuracy) * 0.25f)
                : 0.03f;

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
                uncertaintyRadius = unc
            };
        }

        /// <summary>
        /// Discrete horizontal fixed-step integration matching PlayerController.FixedUpdate exactly.
        /// </summary>
        public static void StepHorizontalDiscrete(
            ref float x,
            ref float vx,
            float inputDir,
            float maxSpeed,
            float acceleration,
            float deceleration,
            float wind,
            float dt,
            float halfLimit,
            bool wrap)
        {
            float targetVx = inputDir * maxSpeed + wind;
            float rate = Mathf.Abs(inputDir) < 0.001f ? Mathf.Max(0.1f, deceleration) : Mathf.Max(0.1f, acceleration);
            vx = Mathf.MoveTowards(vx, targetVx, rate * dt);
            x += vx * dt;
            if (Mathf.Abs(x) > halfLimit && halfLimit > 0.1f)
            {
                if (wrap)
                    x = Mathf.Repeat(x + halfLimit, halfLimit * 2f) - halfLimit;
                else
                {
                    x = Mathf.Clamp(x, -halfLimit, halfLimit);
                    if (Mathf.Sign(vx) == Mathf.Sign(x)) vx = 0f;
                }
            }
        }

        public static void SimulateHorizontalDiscrete(
            float x0,
            float vx0,
            float inputDir,
            float maxSpeed,
            float acceleration,
            float deceleration,
            float wind,
            float totalTime,
            float dt,
            out float endX,
            out float endVx)
        {
            endX = x0;
            endVx = vx0;
            if (totalTime <= 0f) return;

            float step = dt > 0.001f ? dt : 0.02f;
            float targetVx = inputDir * maxSpeed + wind;
            float rate = Mathf.Abs(inputDir) < 0.001f ? Mathf.Max(0.1f, deceleration) : Mathf.Max(0.1f, acceleration);
            float t = totalTime;
            while (t > 0.0001f)
            {
                float s = t >= step ? step : t;
                endVx = Mathf.MoveTowards(endVx, targetVx, rate * s);
                endX += endVx * s;
                t -= s;
            }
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
            SimulateHorizontalDiscrete(0f, vx0, inputDir, maxSpeed, acceleration, deceleration, wind, time, 0.02f, out float dx, out _);
            return dx;
        }

        public static TrajectoryPrediction PredictHypothetical(
            in PlayerPerception player,
            float fromFeetY,
            float fromX,
            float fromVx,
            float fromVy,
            in PerceivedPlatform toPlat,
            AgentPerceptionMode mode,
            float wrapAwareness,
            float movingAccuracy)
        {
            PlayerPerception hypothetical = player;
            hypothetical.position = new Vector2(fromX, fromFeetY + player.colliderSize.y * 0.5f);
            hypothetical.feetY = fromFeetY;
            hypothetical.velocity = new Vector2(fromVx, fromVy);
            hypothetical.isFlying = false;
            return PredictToPlatform(hypothetical, toPlat, toPlat.position.x, mode, wrapAwareness, movingAccuracy, 0f);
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
            return PredictHypothetical(player, fromFeetY, fromX, 0f, fromVy, toPlat, mode, wrapAwareness, movingAccuracy);
        }

        public void BuildVisualArc(in PlayerPerception player, float steerDir, float tEnd)
        {
            BuildVisualArcPolicy(player, steerDir, steerDir, 1f, tEnd);
        }

        public void BuildVisualArcPolicy(in PlayerPerception player, float u0, float u1, float switchFrac, float tEnd)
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
            float x = player.position.x;
            float vx = player.velocity.x;
            float dtSlice = tEnd / Mathf.Max(1, ArcPointCount - 1);
            float tSwitch = tEnd * Mathf.Clamp01(switchFrac);

            selectedArcPoints[0] = player.position;
            for (int i = 1; i < ArcPointCount; i++)
            {
                float t = dtSlice * i;
                float u = t <= tSwitch ? u0 : u1;
                StepHorizontalDiscrete(
                    ref x, ref vx, u, maxSpd, player.acceleration, player.deceleration, player.windStrength,
                    dtSlice, halfLimit, player.screenWrapping);

                float y = player.isFlying
                    ? player.position.y + Mathf.Max(player.velocity.y, player.rocketSpeed) * Mathf.Min(t, player.flightRemaining)
                        + (t > player.flightRemaining ? (player.rocketSpeed * (t - player.flightRemaining) - 0.5f * g * (t - player.flightRemaining) * (t - player.flightRemaining)) : 0f)
                    : player.position.y + player.velocity.y * t - 0.5f * g * t * t;

                selectedArcPoints[i] = new Vector2(x, y);
            }
        }
    }
}
