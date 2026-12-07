using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    public sealed class ClimbFailureClassifier
    {
        public const int HistoryCapacity = 180;
        readonly FailureContextFrame[] historyRing = new FailureContextFrame[HistoryCapacity];
        int head;
        int count;

        public float LastRocketEndSimTime { get; set; } = -100f;
        public float LastSpringSimTime { get; set; } = -100f;
        public float LastFreezeEndSimTime { get; set; } = -100f;

        public void Reset()
        {
            head = 0;
            count = 0;
            LastRocketEndSimTime = -100f;
            LastSpringSimTime = -100f;
            LastFreezeEndSimTime = -100f;
        }

        public void RecordFrame(
            int tick,
            float simTime,
            PlayerController player,
            ClimbPlaytestAgent agent)
        {
            if (player == null || player.Body == null) return;
            var eval = agent != null ? agent.Evaluator : null;
            var snap = agent != null ? agent.Snapshot : null;
            var sel = eval != null ? eval.SelectedCandidate : default;
            bool hasSel = eval != null && eval.HasSelectedCandidate;

            Vector2 nearE = Vector2.zero;
            bool hasE = false;
            float bestEDist = float.PositiveInfinity;
            Vector2 nearP = Vector2.zero;
            bool hasP = false;
            float bestPDist = float.PositiveInfinity;

            Vector2 pPos = player.Body.position;
            if (snap != null)
            {
                for (int i = 0; i < snap.enemies.Count; i++)
                {
                    float d = (snap.enemies[i].position - pPos).sqrMagnitude;
                    if (d < bestEDist) { bestEDist = d; nearE = snap.enemies[i].position; hasE = true; }
                }
                for (int i = 0; i < snap.projectiles.Count; i++)
                {
                    float d = (snap.projectiles[i].position - pPos).sqrMagnitude;
                    if (d < bestPDist) { bestPDist = d; nearP = snap.projectiles[i].position; hasP = true; }
                }
            }

            int idx = (head + count) % HistoryCapacity;
            historyRing[idx] = new FailureContextFrame
            {
                tick = tick,
                simTime = simTime,
                playerPos = pPos,
                playerVel = player.Body.linearVelocity,
                horizontalInput = player.CurrentHorizontalInput,
                agentState = agent != null ? agent.State : ClimbAgentState.Observing,
                targetBranchId = hasSel ? sel.branchId : 0,
                targetPos = hasSel ? sel.position : Vector2.zero,
                intendedLandX = hasSel ? sel.aimX : 0f,
                hazardRisk = hasSel ? sel.hazardRisk : 0f,
                candidateCount = eval != null ? eval.LastEvaluations.Count : 0,
                hasNearestEnemy = hasE,
                nearestEnemyPos = nearE,
                hasNearestProjectile = hasP,
                nearestProjectilePos = nearP
            };

            if (count < HistoryCapacity) count++;
            else head = (head + 1) % HistoryCapacity;
        }

        public void CopyHistory(List<FailureContextFrame> dst)
        {
            dst.Clear();
            for (int i = 0; i < count; i++)
            {
                int idx = (head + i) % HistoryCapacity;
                dst.Add(historyRing[idx]);
            }
        }

        public void ClassifyDeath(
            ClimbDeathOrigin origin,
            Vector2 hazardPos,
            float simTime,
            PlayerController player,
            ClimbPlaytestAgent agent,
            bool timedOut,
            bool cancelled,
            out DeathCauseCategory category,
            out FailureConfidence confidence,
            out string directCause,
            out string contributing)
        {
            if (cancelled)
            {
                category = DeathCauseCategory.TestCancellation;
                confidence = FailureConfidence.ConfirmedGameplayCause;
                directCause = "Cancelled by user or runner.";
                contributing = string.Empty;
                return;
            }
            if (timedOut)
            {
                category = DeathCauseCategory.SimulationTimeout;
                confidence = FailureConfidence.ConfirmedGameplayCause;
                directCause = "Terminated due to configured limit/watchdog.";
                contributing = string.Empty;
                return;
            }

            if (origin == ClimbDeathOrigin.Projectile)
            {
                bool freezeExpired = (simTime - LastFreezeEndSimTime) < 1.25f;
                category = freezeExpired ? DeathCauseCategory.HazardDuringFreezeExpiration : DeathCauseCategory.ProjectileCollision;
                confidence = FailureConfidence.ConfirmedGameplayCause;
                directCause = $"Struck by enemy projectile at ({hazardPos.x:F2}, {hazardPos.y:F2}).";
                contributing = freezeExpired ? "Freeze aura expired shortly before impact." : DescribeApproachFactors(agent);
                return;
            }

            if (origin == ClimbDeathOrigin.MovingEnemy || origin == ClimbDeathOrigin.ShootingEnemy)
            {
                bool tryingStomp = agent != null && (agent.State == ClimbAgentState.PreparingStomp ||
                    (agent.Evaluator.HasSelectedCandidate && agent.Evaluator.SelectedCandidate.stompChosen));
                bool rocketRecovery = (simTime - LastRocketEndSimTime) < 1.5f;
                bool freezeExpired = (simTime - LastFreezeEndSimTime) < 1.25f;

                category = freezeExpired ? DeathCauseCategory.HazardDuringFreezeExpiration :
                    rocketRecovery ? DeathCauseCategory.FailedRocketRecovery :
                    tryingStomp ? DeathCauseCategory.FailedStomp :
                    origin == ClimbDeathOrigin.MovingEnemy ? DeathCauseCategory.MovingEnemyCollision : DeathCauseCategory.StaticEnemyCollision;

                confidence = FailureConfidence.ConfirmedGameplayCause;
                directCause = $"Lethal contact with {origin} at ({hazardPos.x:F2}, {hazardPos.y:F2}).";
                contributing = tryingStomp ? "Attempted stomp missed top hitbox margin." : DescribeApproachFactors(agent);
                return;
            }

            if (origin == ClimbDeathOrigin.StaticEnemy)
            {
                category = DeathCauseCategory.StaticEnemyCollision;
                confidence = FailureConfidence.ConfirmedGameplayCause;
                directCause = $"Contacted static obstacle at ({hazardPos.x:F2}, {hazardPos.y:F2}).";
                contributing = DescribeApproachFactors(agent);
                return;
            }

            if (origin != ClimbDeathOrigin.Fall)
            {
                category = DeathCauseCategory.Unknown;
                confidence = FailureConfidence.Unknown;
                directCause = "Insufficient event context for death origin.";
                contributing = string.Empty;
                return;
            }

            // Fall death root-cause analysis from bounded history and current evaluations
            if (player != null && player.HasUnrecoveredKnockback && (Time.fixedTime - player.LastKnockbackTime) < 2.2f)
            {
                category = DeathCauseCategory.KnockbackAssociatedFall;
                confidence = FailureConfidence.ConfirmedGameplayCause;
                directCause = $"Knocked off branch after enemy knockback at ({player.LastKnockbackPos.x:F2}, {player.LastKnockbackPos.y:F2}).";
                contributing = DescribeApproachFactors(agent);
                return;
            }
            if (player != null && player.LastBouncedWasBreakable && (Time.fixedTime - player.LastBouncedBreakableTime) < 2.6f)
            {
                var evalBrk = agent != null ? agent.Evaluator : null;
                int reachableAbove = 0, blockedAbove = 0, movingAbove = 0;
                if (evalBrk != null)
                {
                    var evs = evalBrk.LastEvaluations;
                    for (int i = 0; i < evs.Count; i++)
                    {
                        var c = evs[i];
                        if (c.topY <= player.LastBouncedBreakablePos.y + 0.05f) continue;
                        if (c.isReachable)
                        {
                            reachableAbove++;
                            if (c.kind == PlannedPlatformKind.Moving) movingAbove++;
                            if (c.hazardRisk >= 0.7f) blockedAbove++;
                        }
                    }
                }
                if (reachableAbove == 0)
                {
                    category = DeathCauseCategory.BreakableInsufficientContinuation;
                    confidence = FailureConfidence.PotentialGeometryIssue;
                    directCause = $"Fell after breakable branch at ({player.LastBouncedBreakablePos.x:F2}, {player.LastBouncedBreakablePos.y:F2}) with no reachable continuation.";
                }
                else if (blockedAbove == reachableAbove)
                {
                    category = DeathCauseCategory.BreakableBlockedByEnemy;
                    confidence = FailureConfidence.LikelyAgentControlCause;
                    directCause = $"Breakable continuation at ({player.LastBouncedBreakablePos.x:F2}, {player.LastBouncedBreakablePos.y:F2}) obstructed by high hazard risk.";
                }
                else if (evalBrk != null && evalBrk.HasSelectedCandidate && evalBrk.SelectedCandidate.kind == PlannedPlatformKind.Moving && movingAbove > 0)
                {
                    category = DeathCauseCategory.BreakableMovingTimingConflict;
                    confidence = FailureConfidence.LikelyAgentControlCause;
                    directCause = $"Missed moving continuation after breakable branch #{player.LastBouncedBranchId}.";
                }
                else
                {
                    category = DeathCauseCategory.BreakableMissedContinuation;
                    confidence = FailureConfidence.LikelyAgentControlCause;
                    directCause = $"Missed available continuation after breakable branch #{player.LastBouncedBranchId} ({reachableAbove} reachable).";
                }
                contributing = DescribeApproachFactors(agent);
                return;
            }
            if (simTime - LastRocketEndSimTime < 2.2f)
            {
                category = DeathCauseCategory.FailedRocketRecovery;
                confidence = FailureConfidence.LikelyAgentControlCause;
                directCause = "Fell below fall-death threshold shortly after Rocket exit.";
                contributing = DescribeApproachFactors(agent);
                return;
            }
            if (simTime - LastSpringSimTime < 2.2f)
            {
                category = DeathCauseCategory.FailedSpringRecovery;
                confidence = FailureConfidence.LikelyAgentControlCause;
                directCause = "Fell below threshold following Spring high jump.";
                contributing = DescribeApproachFactors(agent);
                return;
            }

            var eval = agent != null ? agent.Evaluator : null;
            if (eval == null || !eval.HasSelectedCandidate)
            {
                bool sawAnyCandidate = false;
                for (int i = count - 1; i >= Mathf.Max(0, count - 30); i--)
                {
                    int idx = (head + i) % HistoryCapacity;
                    if (historyRing[idx].targetBranchId != 0) { sawAnyCandidate = true; break; }
                }

                category = sawAnyCandidate ? DeathCauseCategory.MissedLanding : DeathCauseCategory.NoSuitableCandidateIdentified;
                confidence = sawAnyCandidate ? FailureConfidence.LikelyAgentControlCause : FailureConfidence.PotentialGeometryIssue;
                directCause = sawAnyCandidate
                    ? "Fell past visible supports without committing to a recovery branch."
                    : "No reachable candidate platform identified across recent frames.";
                contributing = DescribeApproachFactors(agent);
                return;
            }

            var sel = eval.SelectedCandidate;
            if (sel.kind == PlannedPlatformKind.Moving)
            {
                category = DeathCauseCategory.IncorrectMovingPlatformPrediction;
                confidence = FailureConfidence.LikelyAgentControlCause;
                directCause = $"Missed moving platform #{sel.branchId} and fell.";
                contributing = $"Predicted land x={sel.aimX:F2}, remaining error {sel.horizontalError:F2}.";
                return;
            }
            if (sel.kind == PlannedPlatformKind.Breakable)
            {
                category = DeathCauseCategory.PlatformBrokeBeforeSafeTraversal;
                confidence = FailureConfidence.LikelyAgentControlCause;
                directCause = $"Targeted breakable branch #{sel.branchId} prior to fall.";
                contributing = DescribeApproachFactors(agent);
                return;
            }

            float px = player != null && player.Body != null ? player.Body.position.x : 0f;
            float signedDx = sel.aimX - px;
            if (sel.usesWrap)
            {
                category = DeathCauseCategory.IncorrectWrapDecision;
                confidence = FailureConfidence.LikelyAgentControlCause;
                directCause = $"Fell while pursuing wrapped target #{sel.branchId}.";
            }
            else if (Mathf.Abs(signedDx) > 0.6f && Mathf.Abs(player != null && player.Body != null ? player.Body.linearVelocity.x : 0f) < 1.5f)
            {
                category = DeathCauseCategory.InsufficientHorizontalMovement;
                confidence = FailureConfidence.LikelyAgentControlCause;
                directCause = $"Fell short horizontally (dx={signedDx:F2}) of branch #{sel.branchId}.";
            }
            else
            {
                category = DeathCauseCategory.MissedLanding;
                confidence = FailureConfidence.LikelyAgentControlCause;
                directCause = $"Missed landing onto branch #{sel.branchId} and fell.";
            }
            contributing = DescribeApproachFactors(agent);
        }

        static string DescribeApproachFactors(ClimbPlaytestAgent agent)
        {
            if (agent == null) return "No active agent.";
            var eval = agent.Evaluator;
            var prof = agent.Profile;
            string pInfo = prof != null ? $"reaction={prof.reactionDelay:F2}s, acc={prof.steeringAccuracy:F2}" : "";
            return $"State={agent.State}, switches={eval.TargetSwitchCount}, cands={eval.LastEvaluations.Count}; {pInfo}";
        }
    }
}
