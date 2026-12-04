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
    }

    public sealed class ClimbHazardEvaluator
    {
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

            bool freezeProtects = p.freezeRemaining > tLand + 0.05f;
            bool rocketProtects = p.protectedFromEnemies && (p.flightRemaining + p.protectionRemaining) > tLand + 0.05f;

            // Evaluate branch-resident enemy
            if (platform.hasEnemy && platform.enemyIndex >= 0 && platform.enemyIndex < snapshot.enemies.Count)
            {
                var enemy = snapshot.enemies[platform.enemyIndex];
                if (!freezeProtects && !rocketProtects && !enemy.isFrozen)
                {
                    Vector2 enemyPred = enemy.position;
                    if (snapshot.mode != AgentPerceptionMode.HumanLike && enemy.enemy != null)
                        enemyPred = enemy.enemy.PredictPositionAfter(tLand);
                    else
                        enemyPred = enemy.position + enemy.velocity * Mathf.Min(tLand, 0.4f);

                    float uncertainty = enemy.isMoving ? (snapshot.mode == AgentPerceptionMode.HumanLike ? 0.32f : 0.12f) : 0.06f;
                    float enemyGuard = enemy.extents.x + playerHalfW + 0.10f + uncertainty;
                    float eLeftEdge = enemyPred.x - enemyGuard;
                    float eRightEdge = enemyPred.x + enemyGuard;

                    // Left safe pocket vs right safe pocket (accounting for horizontal approach direction!)
                    float leftWidth = Mathf.Max(0f, eLeftEdge - limitLeft);
                    float rightWidth = Mathf.Max(0f, limitRight - eRightEdge);
                    bool approachFromRight = p.position.x > enemyPred.x;
                    float leftScore = leftWidth + (!approachFromRight && leftWidth > 0.1f ? 0.55f : 0f);
                    float rightScore = rightWidth + (approachFromRight && rightWidth > 0.1f ? 0.55f : 0f);

                    if (leftWidth <= 0.06f && rightWidth <= 0.06f)
                    {
                        result.hasSafeInterval = false;
                        result.blockedByEnemy = true;
                        result.hazardRisk += enemy.isLethal ? 0.95f : 0.55f;
                    }
                    else if (leftScore >= rightScore)
                    {
                        result.safeMinX = limitLeft;
                        result.safeMaxX = Mathf.Min(limitRight, eLeftEdge);
                        result.bestAimX = Mathf.Lerp(result.safeMinX, result.safeMaxX, 0.45f);
                        result.hazardRisk += (enemy.isLethal ? 0.25f : 0.12f) * Mathf.Clamp01(0.65f / Mathf.Max(0.2f, leftWidth));
                    }
                    else
                    {
                        result.safeMinX = Mathf.Max(limitLeft, eRightEdge);
                        result.safeMaxX = limitRight;
                        result.bestAimX = Mathf.Lerp(result.safeMinX, result.safeMaxX, 0.55f);
                        result.hazardRisk += (enemy.isLethal ? 0.25f : 0.12f) * Mathf.Clamp01(0.65f / Mathf.Max(0.2f, rightWidth));
                    }

                    // Stomp assessment: player must crest clearly above enemy top before descending.
                    float g = Mathf.Max(0.1f, p.gravity);
                    float peakFeet = p.feetY + (p.velocity.y > 0f ? (p.velocity.y * p.velocity.y) / (2f * g) : 0f);
                    float enemyTop = enemyPred.y + enemy.extents.y;
                    if (peakFeet > enemyTop + 0.18f && profile != null && profile.steeringAccuracy >= 0.80f)
                    {
                        result.stompAvailable = true;
                        result.stompAimX = Mathf.Clamp(enemyPred.x, -p.horizontalLimit, p.horizontalLimit);
                        if (profile != null && profile.enemyStompPreference >= 1.1f && !enemy.isLethal)
                            result.bestAimX = result.stompAimX;
                    }

                    // Check if direct horizontal approach to bestAimX intersects a lethal enemy's body box mid-flight
                    if (enemy.isLethal && tLand > 0.04f && !result.stompAvailable)
                    {
                        bool crossesEnemyX = (p.position.x <= enemyPred.x && result.bestAimX >= eLeftEdge) ||
                                             (p.position.x >= enemyPred.x && result.bestAimX <= eRightEdge) ||
                                             Mathf.Abs(result.bestAimX - enemyPred.x) < enemyGuard * 0.85f;
                        if (crossesEnemyX && !pred.usesWrap)
                        {
                            result.hazardRisk += 0.65f;
                        }
                    }
                }

                if (enemy.type == PlatformEnemyType.Shooting && !freezeProtects && !enemy.isFrozen)
                {
                    if (enemy.showingShotWarning || (enemy.timeUntilShot >= 0f && enemy.timeUntilShot <= tLand + 0.25f))
                    {
                        result.nearShooterWarning = true;
                        result.hazardRisk += 0.22f;
                    }
                }
            }

            // Evaluate projectile sweep along the predicted trajectory to target
            if (!freezeProtects && !rocketProtects && snapshot.projectiles.Count > 0 && tLand > 0.02f)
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
                        if (dist < minClearance)
                        {
                            minClearance = dist;
                            threatDir = diff;
                        }
                    }
                }

                if (minClearance < maxSafeDist)
                {
                    result.nearProjectile = true;
                    float severity = Mathf.Clamp01(1f - minClearance / maxSafeDist);
                    result.projectileRisk = 0.35f + 0.65f * severity;
                    result.hazardRisk += result.projectileRisk;

                    // Nudge aim away from approaching projectile X when safe pocket allows
                    if (Mathf.Abs(threatDir.x) < 0.8f && result.hasSafeInterval)
                    {
                        float shiftSign = threatDir.x >= 0f ? 1f : -1f;
                        float shifted = Mathf.Clamp(result.bestAimX + shiftSign * 0.45f, result.safeMinX, result.safeMaxX);
                        result.avoidanceShiftX = shifted - result.bestAimX;
                        result.bestAimX = shifted;
                    }
                }
            }

            // Soft risk penalty if freeze is about to expire while landing next to an enemy
            if (p.freezeRemaining > 0f && p.freezeRemaining <= tLand + 0.15f && platform.hasEnemy)
            {
                result.hazardRisk += 0.18f;
            }

            return result;
        }
    }
}
