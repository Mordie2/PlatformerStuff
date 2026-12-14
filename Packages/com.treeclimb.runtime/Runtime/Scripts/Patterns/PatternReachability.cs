using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    public static class PatternReachability
    {
        public static bool ComputeReachableLandingInterval(
            PlannerContext ctx,
            Vector2 fromPos,
            float fromTravelX,
            float fromTravelY,
            float toY,
            float toWidth,
            float toTravelX,
            float toTravelY,
            out ReachableInterval interval)
        {
            interval = default;
            float dy = toY - fromPos.y + fromTravelY + toTravelY;
            if (dy > ctx.MaximumGenerationGap + 0.001f) return false;
            float reach = ctx.HorizontalReach(dy);
            float landingAllowance = ctx.LandingReachAllowance(toWidth);
            float effectiveReach = reach + landingAllowance - fromTravelX - toTravelX;
            if (effectiveReach < -0.001f) return false;
            effectiveReach = Mathf.Max(0f, effectiveReach);

            // Compute unwrapped interval around fromPos.x, clamped to play bounds.
            float limit = Mathf.Max(0f, ctx.horizontalLimit - toWidth * 0.5f);
            float lo = Mathf.Clamp(fromPos.x - effectiveReach, -limit, limit);
            float hi = Mathf.Clamp(fromPos.x + effectiveReach, -limit, limit);
            if (lo > hi) return false;
            interval = new ReachableInterval { minX = lo, maxX = hi, isValid = true };
            return true;
        }

        public static bool IsHorizontalStepReachable(
            PlannerContext ctx,
            Vector2 fromPos,
            float fromTravelX,
            float fromTravelY,
            Vector2 toPos,
            float toWidth,
            float toTravelX,
            float toTravelY)
        {
            float dy = toPos.y - fromPos.y + fromTravelY + toTravelY;
            if (dy <= 0.01f || dy > ctx.MaximumGenerationGap + 0.001f) return false;
            float reach = ctx.HorizontalReach(dy);
            float allowance = ctx.LandingReachAllowance(toWidth);
            float dx = Mathf.Abs(ctx.GetHorizontalDelta(fromPos.x, toPos.x));
            return dx + fromTravelX + toTravelX <= reach + allowance + 0.001f;
        }

        public static bool IsTransitionValid(
            PlannerContext ctx,
            in PlannedPlatformSlot from,
            in PlannedPlatformSlot to,
            out ReachableInterval interval)
        {
            interval = default;
            float fromTravelY = from.VerticalHalfTravel;
            float toTravelY = to.VerticalHalfTravel;
            float minSurfaceGap = to.position.y - toTravelY - (from.position.y + fromTravelY);
            if (minSurfaceGap < ctx.MinimumGenerationGap - 0.005f) return false;

            float fromTravelX = from.HorizontalHalfTravel;
            float toTravelX = to.HorizontalHalfTravel;

            // For Strict or Static, require full conservative reachability.
            // For TimingBased/Unrestricted movers, check conservative reachability first;
            // if timing-dependent, verify via bounded phase sampling.
            bool conservative = IsHorizontalStepReachable(
                ctx, from.position, fromTravelX, fromTravelY,
                to.position, to.branchWidth, toTravelX, toTravelY);

            ComputeReachableLandingInterval(
                ctx, from.position, fromTravelX, fromTravelY,
                to.position.y, to.branchWidth, toTravelX, toTravelY, out interval);

            if (conservative) return true;

            bool involvesMover = from.kind == PlannedPlatformKind.Moving || to.kind == PlannedPlatformKind.Moving;
            if (!involvesMover) return false;

            MovingReachability mode = to.kind == PlannedPlatformKind.Moving ? to.movement.mode : from.movement.mode;
            if (mode == MovingReachability.Strict) return false;

            return SampleMovingTransitionTiming(ctx, from, to);
        }

        /// <summary>
        /// Bounded phase-sampling check (10 samples across mover cycle) verifying that a moving
        /// platform transition admits reachable landing windows without running a full physics solver.
        /// </summary>
        public static bool SampleMovingTransitionTiming(
            PlannerContext ctx,
            in PlannedPlatformSlot from,
            in PlannedPlatformSlot to)
        {
            const int samples = 10;
            float fromCenterX = from.kind == PlannedPlatformKind.Moving && from.movement.axis == PlatformerMovementAxis.Horizontal
                ? from.movement.pathCenterX : from.position.x;
            float toCenterX = to.kind == PlannedPlatformKind.Moving && to.movement.axis == PlatformerMovementAxis.Horizontal
                ? to.movement.pathCenterX : to.position.x;

            float fromHx = from.HorizontalHalfTravel;
            float fromHy = from.VerticalHalfTravel;
            float toHx = to.HorizontalHalfTravel;
            float toHy = to.VerticalHalfTravel;

            for (int i = 0; i < samples; i++)
            {
                float phaseA = -1f + 2f * (i / (float)(samples - 1));
                Vector2 pFrom = new Vector2(fromCenterX + phaseA * fromHx, from.position.y + phaseA * fromHy);
                for (int j = 0; j < samples; j++)
                {
                    float phaseB = -1f + 2f * (j / (float)(samples - 1));
                    Vector2 pTo = new Vector2(toCenterX + phaseB * toHx, to.position.y + phaseB * toHy);
                    float dy = pTo.y - pFrom.y;
                    if (dy <= 0.05f || dy > ctx.MaximumGenerationGap + 0.001f) continue;
                    float dx = Mathf.Abs(ctx.GetHorizontalDelta(pFrom.x, pTo.x));
                    float reach = ctx.HorizontalReach(dy) + ctx.LandingReachAllowance(to.branchWidth);
                    if (dx <= reach + 0.001f) return true;
                }
            }
            return false;
        }

        public static Bounds ComputeSweptEnvelope(
            PlannerContext ctx,
            Vector2 position,
            float width,
            PlannedPlatformKind kind,
            PlatformerMovementAxis axis,
            MovingReachability mode,
            float halfTravel)
        {
            Vector2 size = new Vector2(width, ctx.branchHeight);
            if (kind == PlannedPlatformKind.Moving && halfTravel > 0f)
            {
                if (axis == PlatformerMovementAxis.Horizontal)
                {
                    float room = Mathf.Max(0f, ctx.horizontalLimit - width * 0.5f);
                    halfTravel = Mathf.Min(halfTravel,
                        mode == MovingReachability.Strict ? Mathf.Max(0f, room - Mathf.Abs(position.x)) : room);
                    position.x = Mathf.Clamp(position.x, -room + halfTravel, room - halfTravel);
                    size.x += halfTravel * 2f;
                }
                else
                {
                    size.y += halfTravel * 2f;
                }
            }
            return new Bounds(position + ctx.colliderOffset, size);
        }

        public static bool ResolveMovingSpec(
            PlannerContext ctx,
            GameplayStage stage,
            Vector2 prevPos,
            float prevTravelX,
            float prevTravelY,
            Vector2 pos,
            float width,
            Vector2 nextPos,
            PlatformerMovementAxis axis,
            float speedMult,
            float travelMult,
            float minMeaningfulTravel,
            out MovementSpec spec)
        {
            var mode = stage != null && stage.overrideMovementMode ? stage.movementMode : ctx.defaultMovementMode;
            bool tune = stage != null && stage.overrideMovementTuning;
            float baseSpeed = tune ? stage.movementSpeed : ctx.platformMovementSpeed;
            float baseRange = axis == PlatformerMovementAxis.Horizontal
                ? (tune ? stage.horizontalTravel : ctx.horizontalTravelRange)
                : (tune ? stage.verticalTravel : ctx.verticalTravelRange);

            float requestedSpeed = Mathf.Max(0.1f, baseSpeed * Mathf.Max(0.2f, speedMult));
            float requestedRange = Mathf.Max(0.1f, baseRange * Mathf.Max(0.2f, travelMult));
            float halfTravel = requestedRange * 0.5f;
            float maxGap = ctx.MaximumGenerationGap;
            float screenRange = Mathf.Max(0f, ctx.horizontalLimit - width * 0.5f);
            float spawnRange = Mathf.Min(ctx.horizontalSpawnRange, screenRange);

            if (axis == PlatformerMovementAxis.Horizontal)
            {
                if (mode == MovingReachability.Strict)
                {
                    float incomingGap = pos.y - prevPos.y;
                    float outgoingGap = nextPos.y - pos.y;
                    float incomingX = Mathf.Abs(ctx.GetHorizontalDelta(prevPos.x, pos.x));
                    float outgoingX = Mathf.Abs(ctx.GetHorizontalDelta(pos.x, nextPos.x));
                    float allowance = ctx.LandingReachAllowance(width);
                    float incomingBudget = ctx.HorizontalReach(incomingGap + prevTravelY) + allowance - incomingX - prevTravelX;
                    float outgoingBudget = (ctx.HorizontalReach(outgoingGap) + allowance - outgoingX) * 0.5f;
                    halfTravel = Mathf.Max(0f, Mathf.Min(
                        Mathf.Min(requestedRange, ctx.HorizontalTravelLimit) * 0.5f,
                        incomingBudget,
                        outgoingBudget,
                        Mathf.Max(0f, spawnRange - Mathf.Abs(pos.x))));
                }
                else
                {
                    halfTravel = Mathf.Min(halfTravel, screenRange);
                }
            }
            else
            {
                float incomingGap = pos.y - prevPos.y;
                float outgoingGap = nextPos.y - pos.y;
                float clearanceFloor = ctx.MinimumGenerationGap + ctx.minimumMovementClearance;
                if (mode == MovingReachability.Strict)
                {
                    float incomingX = Mathf.Abs(ctx.GetHorizontalDelta(prevPos.x, pos.x));
                    float outgoingX = Mathf.Abs(ctx.GetHorizontalDelta(pos.x, nextPos.x));
                    float allowance = ctx.LandingReachAllowance(width);
                    float incomingBudget = Mathf.Min(
                        incomingGap - ctx.MinimumGenerationGap - prevTravelY,
                        maxGap - incomingGap - prevTravelY,
                        ctx.GapForHorizontalOffset(Mathf.Max(0f, incomingX + prevTravelX - allowance)) - incomingGap - prevTravelY);
                    float outgoingBudget = Mathf.Min(
                        outgoingGap - ctx.MinimumGenerationGap,
                        maxGap - outgoingGap,
                        ctx.GapForHorizontalOffset(Mathf.Max(0f, outgoingX - allowance)) - outgoingGap) * 0.5f;
                    halfTravel = Mathf.Max(0f, Mathf.Min(
                        Mathf.Min(requestedRange, ctx.VerticalTravelLimit) * 0.5f,
                        incomingBudget,
                        outgoingBudget));
                }
                else
                {
                    // Keep vertical envelope safely separated from prev and next positions.
                    float maxByPrev = Mathf.Max(0f, incomingGap - clearanceFloor - prevTravelY);
                    float maxByNext = Mathf.Max(0f, outgoingGap - clearanceFloor);
                    halfTravel = Mathf.Min(halfTravel, maxByPrev, maxByNext);
                }
            }

            float pathCenterX = pos.x;
            if (axis == PlatformerMovementAxis.Horizontal && mode != MovingReachability.Strict)
            {
                float room = Mathf.Max(0f, screenRange - halfTravel);
                pathCenterX = Mathf.Clamp(pos.x, -room, room);
            }

            float actualSpeed = mode == MovingReachability.Strict
                ? Mathf.Min(requestedSpeed, ctx.bounceSpeed * 0.2f)
                : requestedSpeed;
            actualSpeed = Mathf.Min(actualSpeed, Mathf.Max(0.01f, ctx.branchHeight * 0.5f) / Time.fixedDeltaTime);

            float turnDist = axis == PlatformerMovementAxis.Horizontal
                ? Mathf.Min(halfTravel * 0.125f, actualSpeed * 0.035f) : 0f;
            float bouncePeriod = 2f * ctx.bounceSpeed / Mathf.Max(0.1f, ctx.gravity);
            float landingWindow = mode == MovingReachability.TimingBased && axis == PlatformerMovementAxis.Vertical
                ? Mathf.Max(0f, bouncePeriod) : 0f;
            float cycleSeconds = actualSpeed > 0f && halfTravel > 0f
                ? (4f * halfTravel + 4f * turnDist) / actualSpeed + landingWindow
                : float.PositiveInfinity;

            bool verified = mode == MovingReachability.Strict;
            string note = verified ? "Conservative Strict reachability" : "Phase-sampled timing";
            if (!verified)
            {
                float dyIn = pos.y - prevPos.y;
                float dxIn = Mathf.Abs(ctx.GetHorizontalDelta(prevPos.x, pathCenterX));
                float maxPhaseReach = ctx.HorizontalReach(Mathf.Max(0.05f, dyIn - (axis == PlatformerMovementAxis.Vertical ? halfTravel : 0f)))
                    + ctx.LandingReachAllowance(width) + (axis == PlatformerMovementAxis.Horizontal ? halfTravel : 0f);
                verified = dxIn <= maxPhaseReach + 0.001f && halfTravel * 2f >= minMeaningfulTravel * 0.5f;
            }

            spec = new MovementSpec
            {
                axis = axis,
                mode = mode,
                requestedSpeed = requestedSpeed,
                actualSpeed = actualSpeed,
                requestedRange = requestedRange,
                actualHalfTravel = halfTravel,
                pathCenterX = pathCenterX,
                cycleSeconds = cycleSeconds,
                timingReachabilityVerified = verified,
                timingNote = note
            };

            return halfTravel * 2f >= minMeaningfulTravel;
        }

        public static bool OverlapsAny(
            Bounds candidate,
            float clearance,
            IReadOnlyList<Bounds> existingEnvelopes,
            List<PlannedPlatformSlot> sequenceSlots,
            List<PlannedPlatformSlot> optionalSlots,
            int ignoreSequenceIndex = -1)
        {
            Bounds expanded = candidate;
            expanded.Expand(2f * clearance);

            if (existingEnvelopes != null)
            {
                for (int i = 0; i < existingEnvelopes.Count; i++)
                    if (expanded.Intersects(existingEnvelopes[i])) return true;
            }
            if (sequenceSlots != null)
            {
                for (int i = 0; i < sequenceSlots.Count; i++)
                {
                    if (i == ignoreSequenceIndex) continue;
                    if (expanded.Intersects(sequenceSlots[i].sweptEnvelope)) return true;
                }
            }
            if (optionalSlots != null)
            {
                for (int i = 0; i < optionalSlots.Count; i++)
                    if (expanded.Intersects(optionalSlots[i].sweptEnvelope)) return true;
            }
            return false;
        }

        public static bool CanFitSafeEnemy(
            PlannerContext ctx,
            in PlannedPlatformSlot slot,
            Vector2 arrivalPosition,
            float arrivalTravelX,
            float arrivalTravelY,
            float nextY,
            PlatformEnemyType enemyType,
            out float validMinX,
            out float validMaxX)
        {
            validMinX = validMaxX = slot.position.x;
            if (enemyType == PlatformEnemyType.Static && !ctx.hasStaticEnemyPrefab) return false;
            if (enemyType == PlatformEnemyType.Moving && !ctx.hasMovingEnemyPrefab) return false;
            if (enemyType == PlatformEnemyType.Shooting && !ctx.hasShootingEnemyPrefab) return false;

            float halfWidth = enemyType == PlatformEnemyType.Moving ? ctx.movingEnemyHalfWidth :
                enemyType == PlatformEnemyType.Shooting ? ctx.shootingEnemyHalfWidth : ctx.staticEnemyHalfWidth;
            float halfHeight = enemyType == PlatformEnemyType.Moving ? ctx.movingEnemyHalfHeight :
                enemyType == PlatformEnemyType.Shooting ? ctx.shootingEnemyHalfHeight : ctx.staticEnemyHalfHeight;

            float platformHalfWidth = slot.HalfWidth;
            float platformHalfHeight = slot.HalfHeight;
            if (halfWidth > platformHalfWidth || halfWidth > ctx.horizontalLimit) return false;

            float left = Mathf.Max(slot.position.x - platformHalfWidth + halfWidth, -ctx.horizontalLimit + halfWidth);
            float right = Mathf.Min(slot.position.x + platformHalfWidth - halfWidth, ctx.horizontalLimit - halfWidth);
            if (left > right) return false;

            float available = platformHalfWidth * 2f - halfWidth * 2f - ctx.playerWidth - 0.15f;
            if (available < 0f) return false;

            float horizontal = 0f;
            if (enemyType == PlatformEnemyType.Moving)
            {
                bool hAxis = ctx.enemyHorizontalMovementChance >= 0.5f;
                horizontal = hAxis ? Mathf.Min(ctx.enemyHorizontalTravelRange, available) : 0f;
                float sweepY = slot.VerticalHalfTravel;
                float verticalRoom = nextY - slot.position.y - sweepY - ctx.VerticalTravelLimit * 0.5f -
                    platformHalfHeight * 2f - halfHeight * 2f - ctx.minimumPlatformClearance;
                float vertical = !hAxis ? Mathf.Min(ctx.enemyVerticalTravelRange, Mathf.Max(0f, verticalRoom)) : 0f;
                if ((hAxis ? horizontal : vertical) <= 0.01f) return false;
            }

            float halfSweep = horizontal * 0.5f;
            float minX = left + halfSweep;
            float maxX = right - halfSweep;
            if (minX > maxX) return false;

            float playerHalfWidth = ctx.playerWidth * 0.5f;
            float leftLandingX = slot.position.x - platformHalfWidth + playerHalfWidth + 0.05f;
            float rightLandingX = slot.position.x + platformHalfWidth - playerHalfWidth - 0.05f;
            float separation = halfWidth + halfSweep + playerHalfWidth + 0.1f;

            float leftEnemyMax = Mathf.Min(maxX, rightLandingX - separation);
            float rightEnemyMin = Mathf.Max(minX, leftLandingX + separation);

            float dy = slot.position.y - arrivalPosition.y + arrivalTravelY + slot.VerticalHalfTravel;
            float reach = ctx.HorizontalReach(dy) - arrivalTravelX - slot.HorizontalHalfTravel;

            bool canLeft = minX <= leftEnemyMax && Mathf.Abs(ctx.GetHorizontalDelta(arrivalPosition.x, rightLandingX)) <= reach;
            bool canRight = rightEnemyMin <= maxX && Mathf.Abs(ctx.GetHorizontalDelta(arrivalPosition.x, leftLandingX)) <= reach;

            if (!canLeft && !canRight) return false;
            if (canLeft && canRight) { validMinX = minX; validMaxX = maxX; }
            else if (canLeft) { validMinX = minX; validMaxX = leftEnemyMax; }
            else { validMinX = rightEnemyMin; validMaxX = maxX; }
            return validMinX <= validMaxX;
        }
    }
}
