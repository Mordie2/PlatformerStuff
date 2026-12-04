using UnityEngine;

namespace TreeClimb
{
    public struct HazardAssessment
    {
        public float hazardRisk;         // 0 (safe) .. 1+ (lethal / extreme risk)
        public bool hasSafeInterval;
        public float safeMinX;
        public float safeMaxX;
        public float bestAimX;
        public bool stompAvailable;
        public float stompAimX;
        public float projectileRisk;
        public float avoidanceShiftX;
        public bool blockedByEnemy;
        public bool nearProjectile;
        public bool nearShooterWarning;
        public bool lethalMidflightRisk;
    }

    public struct SweptTrajectoryRisk
    {
        public bool hasLethalContact;
        public bool hasProjectileHit;
        public float minEnemyClearance;
        public float minProjectileClearance;
        public float totalRisk;
    }

    public sealed class ClimbHazardEvaluator
    {
        public static Vector2 PredictEnemyPosition(
            in PerceivedEnemy enemy,
            AgentPerceptionMode mode,
            float seconds,
            float movingAccuracy = 1f)
        {
            if (seconds <= 0f) return enemy.position;
            if (mode != AgentPerceptionMode.HumanLike && enemy.enemy != null && movingAccuracy >= 0.99f)
                return enemy.enemy.PredictPositionAfter(seconds);

            if (enemy.enemy != null && mode == AgentPerceptionMode.HumanLike && movingAccuracy >= 0.8f)
            {
                // Blend observed motion with bounded enemy prediction scaled by movingAccuracy.
                Vector2 exact = enemy.enemy.PredictPositionAfter(seconds);
                Vector2 linear = enemy.position + enemy.velocity * Mathf.Min(seconds, 0.55f);
                return Vector2.Lerp(linear, exact, Mathf.Clamp01(movingAccuracy * 0.85f));
            }
            return enemy.position + enemy.velocity * Mathf.Min(seconds, 0.45f);
        }

        public static HazardAssessment EvaluateCandidate(
            in PerceptionSnapshot snapshot,
            in PerceivedPlatform platform,
            in TrajectoryPrediction pred,
            float tLand,
            ClimbAgentProfile profile)
        {
            HazardAssessment result = default;
            var p = snapshot.player;
            float platCenter = pred.targetPositionAtLanding.x != 0f || pred.isReachable
                ? pred.targetPositionAtLanding.x
                : platform.position.x;
            float halfW = platform.width * 0.5f;
            float playerHalfW = p.colliderSize.x * 0.5f;
            float edgeInset = Mathf.Min(halfW * 0.25f, playerHalfW * 0.35f + 0.06f);
            float limitLeft = Mathf.Max(platCenter - halfW + edgeInset, -p.horizontalLimit + playerHalfW * 0.5f);
            float limitRight = Mathf.Min(platCenter + halfW - edgeInset, p.horizontalLimit - playerHalfW * 0.5f);
            if (limitLeft > limitRight)
                limitLeft = limitRight = Mathf.Clamp(platCenter, -p.horizontalLimit, p.horizontalLimit);

            result.safeMinX = limitLeft;
            result.safeMaxX = limitRight;
            result.hasSafeInterval = true;
            result.bestAimX = Mathf.Clamp(platCenter, limitLeft, limitRight);

            float freezeSafetyPad = 0.22f;
            bool freezeProtects = p.freezeRemaining > tLand + freezeSafetyPad;
            bool rocketProtects = p.protectedFromEnemies && (p.flightRemaining + p.protectionRemaining) > tLand + 0.08f;
            float movingAcc = profile != null ? profile.movingPredictionAccuracy : 0.95f;
            int residentEnemyId = 0;

            // 1. Evaluate branch-resident enemy pocket & stomp opportunity.
            if (platform.hasEnemy && platform.enemyIndex >= 0 && platform.enemyIndex < snapshot.enemies.Count)
            {
                var enemy = snapshot.enemies[platform.enemyIndex];
                residentEnemyId = enemy.enemyId;
                bool enemyFreezeActive = enemy.isFrozen && (p.freezeRemaining <= 0f || p.freezeRemaining > tLand + freezeSafetyPad);
                if (!freezeProtects && !rocketProtects && !enemyFreezeActive)
                {
                    Vector2 enemyPred = PredictEnemyPosition(enemy, snapshot.mode, tLand, movingAcc);
                    float uncertainty = enemy.isMoving
                        ? (snapshot.mode == AgentPerceptionMode.HumanLike ? (1.1f - movingAcc) * 0.45f + 0.10f : 0.10f)
                        : 0.06f;
                    float enemyGuard = enemy.extents.x + playerHalfW + 0.14f + uncertainty;
                    float eLeftEdge = enemyPred.x - enemyGuard;
                    float eRightEdge = enemyPred.x + enemyGuard;

                    float leftWidth = Mathf.Max(0f, eLeftEdge - limitLeft);
                    float rightWidth = Mathf.Max(0f, limitRight - eRightEdge);
                    bool approachFromRight = WrapDelta(p.position.x, enemyPred.x, p.horizontalLimit, p.screenWrapping) < 0f;
                    float leftScore = leftWidth + (!approachFromRight && leftWidth > 0.12f ? 0.55f : 0f);
                    float rightScore = rightWidth + (approachFromRight && rightWidth > 0.12f ? 0.55f : 0f);

                    if (leftWidth <= 0.08f && rightWidth <= 0.08f)
                    {
                        result.hasSafeInterval = false;
                        result.blockedByEnemy = true;
                        result.hazardRisk += enemy.isLethal ? 1.15f : 0.55f;
                    }
                    else if (leftScore >= rightScore)
                    {
                        result.safeMinX = limitLeft;
                        result.safeMaxX = Mathf.Min(limitRight, eLeftEdge);
                        result.bestAimX = Mathf.Lerp(result.safeMinX, result.safeMaxX, 0.42f);
                        result.hazardRisk += (enemy.isLethal ? 0.25f : 0.10f) * Mathf.Clamp01(0.65f / Mathf.Max(0.2f, leftWidth));
                    }
                    else
                    {
                        result.safeMinX = Mathf.Max(limitLeft, eRightEdge);
                        result.safeMaxX = limitRight;
                        result.bestAimX = Mathf.Lerp(result.safeMinX, result.safeMaxX, 0.58f);
                        result.hazardRisk += (enemy.isLethal ? 0.25f : 0.10f) * Mathf.Clamp01(0.65f / Mathf.Max(0.2f, rightWidth));
                    }

                    // Stomp assessment: player must crest cleanly above enemy top before descending.
                    float g = Mathf.Max(0.1f, p.gravity);
                    float peakFeet = p.feetY + (p.velocity.y > 0f ? (p.velocity.y * p.velocity.y) / (2f * g) : 0f);
                    float enemyTop = enemyPred.y + enemy.extents.y;
                    if (peakFeet > enemyTop + 0.22f && profile != null && profile.steeringAccuracy >= 0.80f &&
                        (!enemy.isMoving || snapshot.mode != AgentPerceptionMode.HumanLike || movingAcc >= 0.85f))
                    {
                        result.stompAvailable = true;
                        result.stompAimX = Mathf.Clamp(enemyPred.x, -p.horizontalLimit, p.horizontalLimit);
                        if (profile.enemyStompPreference >= 1.1f && (!enemy.isLethal || peakFeet > enemyTop + 0.45f))
                            result.bestAimX = result.stompAimX;
                    }
                }

                if (enemy.type == PlatformEnemyType.Shooting && !freezeProtects && !enemy.isFrozen)
                {
                    if (enemy.showingShotWarning || (enemy.timeUntilShot >= 0f && enemy.timeUntilShot <= tLand + 0.35f))
                    {
                        result.nearShooterWarning = true;
                        result.hazardRisk += 0.28f;
                    }
                }
            }

            // 2. Swept mid-flight hazard check along nominal arc toward bestAimX against ALL active enemies and projectiles!
            bool legacyMode = profile != null && profile.useLegacyPlanner;
            if (!freezeProtects && !rocketProtects && tLand > 0.02f)
            {
                if (legacyMode)
                {
                    if (snapshot.projectiles.Count > 0)
                    {
                        float minClearance = float.PositiveInfinity;
                        Vector2 threatDir = Vector2.zero;
                        float g = Mathf.Max(0.1f, p.gravity);
                        float maxSafeDist = playerHalfW + 0.35f;
                        const int steps = 5;
                        for (int pi = 0; pi < snapshot.projectiles.Count; pi++)
                        {
                            var proj = snapshot.projectiles[pi];
                            if (proj.remainingLifetime <= 0f) continue;
                            for (int s = 1; s <= steps; s++)
                            {
                                float ts = tLand * (s / (float)steps);
                                if (ts > proj.remainingLifetime) break;
                                Vector2 projAtT = proj.position + proj.velocity * ts;
                                float px = Mathf.Lerp(p.position.x, result.bestAimX, s / (float)steps);
                                float py = p.position.y + p.velocity.y * ts - 0.5f * g * ts * ts;
                                Vector2 diff = new Vector2(px - projAtT.x, py - projAtT.y);
                                float dist = diff.magnitude - proj.radius - playerHalfW;
                                if (dist < minClearance) { minClearance = dist; threatDir = diff; }
                            }
                        }
                        if (minClearance < maxSafeDist)
                        {
                            result.nearProjectile = true;
                            result.projectileRisk = 0.35f + 0.65f * Mathf.Clamp01(1f - minClearance / maxSafeDist);
                            result.hazardRisk += result.projectileRisk;
                        }
                    }
                    return result;
                }

                float steerDir = EstimateAverageInputForTarget(p, result.bestAimX, tLand, profile != null ? profile.wrapAwareness : 1f);
                float margin = profile != null ? profile.projectileSafetyMargin : 0.45f;
                int ignoreStomp = result.stompAvailable && profile != null && (profile.enemyStompPreference > 1.0f || result.blockedByEnemy) ? residentEnemyId : 0;

                var swept = EvaluateTrajectorySwept(
                    snapshot,
                    p.position.x,
                    p.position.y,
                    p.velocity.x,
                    p.velocity.y,
                    tLand,
                    steerDir,
                    steerDir,
                    1f,
                    margin,
                    movingAcc,
                    ignoreStomp);

                if (swept.hasLethalContact)
                {
                    result.lethalMidflightRisk = true;
                    result.hazardRisk += 1.4f;
                }
                if (swept.hasProjectileHit || swept.minProjectileClearance < margin)
                {
                    result.nearProjectile = true;
                    float severity = Mathf.Clamp01(1f - swept.minProjectileClearance / Mathf.Max(0.15f, margin + 0.2f));
                    result.projectileRisk = 0.35f + 0.75f * severity;
                    result.hazardRisk += result.projectileRisk;
                }
                else
                {
                    result.hazardRisk += Mathf.Min(1.2f, swept.totalRisk);
                }

                // Shift aim away from close projectile corridor if safe pocket allows.
                if (result.nearProjectile && result.hasSafeInterval)
                {
                    float testLeft = Mathf.Lerp(result.safeMinX, result.bestAimX, 0.2f);
                    float testRight = Mathf.Lerp(result.bestAimX, result.safeMaxX, 0.8f);
                    float dL = EstimateAverageInputForTarget(p, testLeft, tLand, 1f);
                    float dR = EstimateAverageInputForTarget(p, testRight, tLand, 1f);
                    var sL = EvaluateTrajectorySwept(snapshot, p.position.x, p.position.y, p.velocity.x, p.velocity.y, tLand, dL, dL, 1f, margin, movingAcc, ignoreStomp);
                    var sR = EvaluateTrajectorySwept(snapshot, p.position.x, p.position.y, p.velocity.x, p.velocity.y, tLand, dR, dR, 1f, margin, movingAcc, ignoreStomp);
                    if (sL.totalRisk < swept.totalRisk - 0.1f && sL.totalRisk <= sR.totalRisk)
                    {
                        result.avoidanceShiftX = testLeft - result.bestAimX;
                        result.bestAimX = testLeft;
                    }
                    else if (sR.totalRisk < swept.totalRisk - 0.1f)
                    {
                        result.avoidanceShiftX = testRight - result.bestAimX;
                        result.bestAimX = testRight;
                    }
                }
            }

            if (p.freezeRemaining > 0f && p.freezeRemaining <= tLand + freezeSafetyPad && platform.hasEnemy)
                result.hazardRisk += 0.35f;

            return result;
        }

        public static SweptTrajectoryRisk EvaluateTrajectorySwept(
            in PerceptionSnapshot snapshot,
            float x0,
            float y0,
            float vx0,
            float vy0,
            float tEnd,
            float u0,
            float u1,
            float switchFraction,
            float safetyMargin,
            float movingAccuracy,
            int allowStompEnemyId = 0)
        {
            SweptTrajectoryRisk outRisk = new SweptTrajectoryRisk
            {
                minEnemyClearance = float.PositiveInfinity,
                minProjectileClearance = float.PositiveInfinity
            };
            if (tEnd <= 0.01f) return outRisk;

            var p = snapshot.player;
            if (p.isFlying && p.flightRemaining >= tEnd) return outRisk;

            float g = Mathf.Max(0.1f, p.gravity);
            float halfLimit = p.horizontalLimit;
            float maxSpd = p.moveSpeed * (p.isFlying ? p.rocketSteeringMultiplier : 1f);
            float halfW = p.colliderSize.x * 0.5f;
            float halfH = p.colliderSize.y * 0.5f;

            const int samples = 8;
            float dtStep = tEnd / samples;
            float x = x0;
            float vx = vx0;
            float tSwitch = tEnd * Mathf.Clamp01(switchFraction);

            for (int s = 1; s <= samples; s++)
            {
                float ts = dtStep * s;
                float u = ts <= tSwitch ? u0 : u1;
                ClimbTrajectoryPredictor.StepHorizontalDiscrete(
                    ref x, ref vx, u, maxSpd, p.acceleration, p.deceleration, p.windStrength, dtStep, halfLimit, p.screenWrapping);

                if (p.protectedFromEnemies && (p.flightRemaining + p.protectionRemaining) > ts + 0.05f)
                    continue;
                if (p.freezeRemaining > ts + 0.18f)
                    continue;

                float y = y0 + vy0 * ts - 0.5f * g * ts * ts;
                float vy = vy0 - g * ts;
                float feetY = y - halfH;

                // Check enemies (ignoring ones way outside height window).
                for (int ei = 0; ei < snapshot.enemies.Count; ei++)
                {
                    var en = snapshot.enemies[ei];
                    if (en.isFrozen && (p.freezeRemaining <= 0f || p.freezeRemaining > ts + 0.15f)) continue;
                    if (Mathf.Abs(en.position.y - y) > 4.2f) continue;

                    Vector2 ePos = PredictEnemyPosition(en, snapshot.mode, ts, movingAccuracy);
                    float dx = Mathf.Abs(WrapDelta(x, ePos.x, halfLimit, p.screenWrapping));
                    float dy = Mathf.Abs(y - ePos.y);
                    float clearX = dx - (halfW + en.extents.x);
                    float clearY = dy - (halfH + en.extents.y);
                    float boxDist = Mathf.Max(clearX, clearY);

                    if (boxDist < outRisk.minEnemyClearance)
                        outRisk.minEnemyClearance = boxDist;

                    bool safeStompApproach = en.enemyId == allowStompEnemyId && vy < -0.1f && feetY >= ePos.y + en.extents.y * 0.45f;
                    if (safeStompApproach) continue;

                    if (clearX < 0.06f && clearY < 0.06f)
                    {
                        if (en.isLethal) outRisk.hasLethalContact = true;
                        outRisk.totalRisk += en.isLethal ? 3.5f : 0.9f;
                    }
                    else if (clearX < safetyMargin * 0.75f && clearY < safetyMargin * 0.65f)
                    {
                        float proximity = 1f - Mathf.Clamp01(Mathf.Max(0f, boxDist) / Mathf.Max(0.15f, safetyMargin * 0.75f));
                        outRisk.totalRisk += (en.isLethal ? 1.1f : 0.3f) * proximity;
                    }

                    // Penalize lingering in shooter firing corridor right before/during shot.
                    if (en.type == PlatformEnemyType.Shooting && (en.showingShotWarning || (en.timeUntilShot >= 0f && en.timeUntilShot <= ts + 0.3f)))
                    {
                        if (dx < halfW + en.extents.x + 0.4f && y > ePos.y - 0.5f && y < ePos.y + 4.5f)
                            outRisk.totalRisk += 0.35f;
                    }
                }

                // Check active projectiles along swept trajectory.
                for (int pi = 0; pi < snapshot.projectiles.Count; pi++)
                {
                    var proj = snapshot.projectiles[pi];
                    if (proj.remainingLifetime < ts) continue;
                    Vector2 prPos = proj.position + proj.velocity * ts;
                    float dx = Mathf.Abs(WrapDelta(x, prPos.x, halfLimit, p.screenWrapping));
                    float dy = Mathf.Abs(y - prPos.y);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - proj.radius - halfW;
                    if (dist < outRisk.minProjectileClearance)
                        outRisk.minProjectileClearance = dist;

                    if (dist < 0.08f)
                    {
                        outRisk.hasProjectileHit = true;
                        outRisk.totalRisk += 4.5f;
                    }
                    else if (dist < safetyMargin)
                    {
                        float sev = 1f - Mathf.Clamp01(dist / Mathf.Max(0.15f, safetyMargin));
                        outRisk.totalRisk += 1.6f * sev;
                    }
                }
            }

            return outRisk;
        }

        static float EstimateAverageInputForTarget(in PlayerPerception p, float aimX, float tLand, float wrapAwareness)
        {
            bool allowWrap = p.screenWrapping && wrapAwareness >= 0.2f;
            float dx = WrapDelta(p.position.x, aimX, p.horizontalLimit, allowWrap);
            float reqVx = dx / Mathf.Max(0.08f, tLand) - p.windStrength;
            return Mathf.Clamp((reqVx - p.velocity.x * 0.4f) / Mathf.Max(0.5f, p.moveSpeed), -1f, 1f);
        }

        static float WrapDelta(float from, float to, float halfLimit, bool wrap)
        {
            float delta = to - from;
            if (!wrap || halfLimit <= 0.1f) return delta;
            return Mathf.Repeat(delta + halfLimit, halfLimit * 2f) - halfLimit;
        }
    }
}
