using System;
using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    public enum CandidateRejectionReason
    {
        None = 0,
        OutsidePerception = 1,
        AboveJumpPeak = 2,
        OutOfHorizontalReach = 3,
        PlatformBreaking = 4,
        BlockedByEnemy = 5,
        ExtremeProjectileHazard = 6,
        BelowFallbackFloor = 7
    }

    [Serializable]
    public struct CandidateEvaluation
    {
        public int platformIndex;
        public int branchId;
        public int spawnIndex;
        public PlannedPlatformKind kind;
        public Vector2 position;
        public float topY;
        public float width;
        public bool isReachable;
        public bool isEmergencyBelow;
        public bool usesWrap;
        public float aimX;
        public float safeMinX;
        public float safeMaxX;
        public float landingTime;
        public float horizontalError;

        // Weighted scoring breakdown (for inspector + template explanations)
        public float verticalGainScore;
        public float horizontalCostScore;
        public float widthSafetyScore;
        public float hazardPenalty;
        public float stompBonus;
        public float powerupBonus;
        public float breakablePenalty;
        public float movingUncertaintyPenalty;
        public float recoveryBonus;
        public float lookaheadBonus;
        public float commitmentBonus;
        public float totalScore;
        public float hazardRisk;
        public bool hasPowerup;
        public ClimbPowerup powerupKind;
        public bool hasEnemy;
        public bool stompChosen;
        public int followUpReachableCount;
        public string patternId;
        public CandidateRejectionReason rejectionReason;
    }

    public sealed class ClimbTargetEvaluator
    {
        readonly List<CandidateEvaluation> evaluations = new List<CandidateEvaluation>(48);
        readonly List<int> lookaheadPool = new List<int>(8);

        public IReadOnlyList<CandidateEvaluation> LastEvaluations => evaluations;
        public int CommittedBranchId { get; private set; }
        public float CommitmentElapsed { get; private set; }
        public int TargetSwitchCount { get; private set; }
        public string LastDecisionReason { get; private set; } = "Initializing";
        public bool HasSelectedCandidate { get; private set; }
        public CandidateEvaluation SelectedCandidate { get; private set; }

        public void Reset()
        {
            evaluations.Clear();
            lookaheadPool.Clear();
            CommittedBranchId = 0;
            CommitmentElapsed = 0f;
            TargetSwitchCount = 0;
            HasSelectedCandidate = false;
            SelectedCandidate = default;
            LastDecisionReason = "Reset";
        }

        public bool Evaluate(
            PerceptionSnapshot snapshot,
            ClimbAgentProfile profile,
            float dtSinceLastEval,
            System.Random agentRandom)
        {
            using (ClimbProfilerMarkers.PlaytestEvaluation.Auto())
            {
                evaluations.Clear();
                lookaheadPool.Clear();
                CommitmentElapsed += dtSinceLastEval;

                if (snapshot == null || snapshot.platforms.Count == 0 || profile == null)
                {
                    HasSelectedCandidate = false;
                    LastDecisionReason = "No visible platforms";
                    return false;
                }

                var player = snapshot.player;
                float g = Mathf.Max(0.1f, player.gravity);
                float maxReachY = player.feetY + (player.velocity.y > 0f ? (player.velocity.y * player.velocity.y) / (2f * g) : 0f);
                float predNoise = profile.predictionError > 0f && agentRandom != null
                    ? ((float)agentRandom.NextDouble() * 2f - 1f) * profile.predictionError
                    : 0f;

                int reachableUpwardCount = 0;
                int topPlatformCount = 0;

                for (int i = 0; i < snapshot.platforms.Count; i++)
                {
                    var plat = snapshot.platforms[i];
                    if (plat.topY > maxReachY + 0.05f && !player.isFlying)
                        topPlatformCount++;

                    CandidateEvaluation eval = new CandidateEvaluation
                    {
                        platformIndex = i,
                        branchId = plat.branchId,
                        spawnIndex = plat.spawnIndex,
                        kind = plat.kind,
                        position = plat.position,
                        topY = plat.topY,
                        width = plat.width,
                        hasEnemy = plat.hasEnemy,
                        patternId = plat.patternId,
                        safeMinX = plat.position.x - plat.width * 0.4f,
                        safeMaxX = plat.position.x + plat.width * 0.4f,
                        aimX = plat.position.x
                    };

                    if (plat.isBreaking)
                    {
                        eval.rejectionReason = CandidateRejectionReason.PlatformBreaking;
                        eval.totalScore = -1000f;
                        evaluations.Add(eval);
                        continue;
                    }

                    // Skip platforms already well above reachable peak unless flying
                    if (!player.isFlying && plat.topY > maxReachY + (plat.kind == PlannedPlatformKind.Moving ? 0.8f : 0.15f))
                    {
                        eval.rejectionReason = CandidateRejectionReason.AboveJumpPeak;
                        eval.totalScore = -500f;
                        evaluations.Add(eval);
                        continue;
                    }

                    var pred = ClimbTrajectoryPredictor.PredictToPlatform(
                        player,
                        plat,
                        plat.position.x,
                        snapshot.mode,
                        profile.wrapAwareness,
                        profile.movingPredictionAccuracy,
                        predNoise);

                    eval.landingTime = pred.landingTime;
                    eval.usesWrap = pred.usesWrap;
                    eval.horizontalError = pred.horizontalError;

                    if (!pred.isReachable)
                    {
                        eval.rejectionReason = pred.landingTime <= 0f
                            ? CandidateRejectionReason.AboveJumpPeak
                            : CandidateRejectionReason.OutOfHorizontalReach;
                        eval.totalScore = -300f - pred.horizontalError;
                        evaluations.Add(eval);
                        continue;
                    }

                    var hazard = ClimbHazardEvaluator.EvaluateCandidate(snapshot, plat, pred, pred.landingTime, profile);
                    // Re-verify reachability to the chosen safe pocket if an enemy forced side landing.
                    if (plat.hasEnemy && hazard.hasSafeInterval && Mathf.Abs(hazard.bestAimX - plat.position.x) > 0.1f)
                    {
                        pred = ClimbTrajectoryPredictor.PredictToPlatform(
                            player,
                            plat,
                            hazard.bestAimX,
                            snapshot.mode,
                            profile.wrapAwareness,
                            profile.movingPredictionAccuracy,
                            predNoise);
                        if (!pred.isReachable)
                        {
                            eval.rejectionReason = CandidateRejectionReason.OutOfHorizontalReach;
                            eval.totalScore = -250f;
                            evaluations.Add(eval);
                            continue;
                        }
                    }

                    eval.isReachable = true;
                    eval.aimX = hazard.bestAimX;
                    eval.safeMinX = hazard.safeMinX;
                    eval.safeMaxX = hazard.safeMaxX;
                    eval.hazardRisk = hazard.hazardRisk;
                    eval.isEmergencyBelow = plat.topY < player.feetY - 0.1f;

                    if (hazard.blockedByEnemy && !hazard.stompAvailable)
                    {
                        eval.rejectionReason = CandidateRejectionReason.BlockedByEnemy;
                    }
                    else if (hazard.projectileRisk > 0.9f && profile.riskTolerance < 0.6f)
                    {
                        eval.rejectionReason = CandidateRejectionReason.ExtremeProjectileHazard;
                    }

                    float dy = plat.topY - player.feetY;
                    if (!eval.isEmergencyBelow) reachableUpwardCount++;

                    // Score components
                    float safeIntervalWidth = Mathf.Max(0.1f, eval.safeMaxX - eval.safeMinX);
                    eval.verticalGainScore = (dy >= -0.05f ? Mathf.Max(0f, dy) * 1.4f : dy * 0.45f) * profile.verticalProgressionWeight;
                    eval.horizontalCostScore = pred.requiredSteerFraction * 0.95f;
                    eval.widthSafetyScore = Mathf.Min(1.6f, safeIntervalWidth * 0.45f) * profile.widthSafetyWeight;
                    eval.hazardPenalty = hazard.hazardRisk * (1.8f + 1.2f * profile.hazardAvoidanceWeight);

                    if (hazard.stompAvailable && !eval.isEmergencyBelow)
                    {
                        eval.stompBonus = profile.enemyStompPreference * 1.15f;
                        if (profile.enemyStompPreference > 1.0f || hazard.blockedByEnemy)
                        {
                            eval.aimX = hazard.stompAimX;
                            eval.stompChosen = true;
                        }
                    }

                    if (plat.hasPickup && plat.pickupIndex >= 0 && plat.pickupIndex < snapshot.pickups.Count)
                    {
                        var pu = snapshot.pickups[plat.pickupIndex];
                        eval.hasPowerup = true;
                        eval.powerupKind = pu.kind;
                        float kindMult = pu.kind == ClimbPowerup.Rocket ? 3.2f : pu.kind == ClimbPowerup.Spring ? 2.6f : 1.8f;
                        // Freeze scales higher when active hazards are nearby
                        if (pu.kind == ClimbPowerup.Freeze && snapshot.enemies.Count > 1) kindMult = 2.2f;
                        eval.powerupBonus = kindMult * profile.powerupPreference;

                        // Focus landing aim strictly on the powerup hitbox so Spring/Freeze/Rocket pickups are caught reliably.
                        if (profile.powerupPreference >= 0.5f && hazard.hazardRisk < 0.35f &&
                            pu.position.x >= eval.safeMinX - 0.15f && pu.position.x <= eval.safeMaxX + 0.15f)
                        {
                            eval.aimX = Mathf.Clamp(pu.position.x, eval.safeMinX, eval.safeMaxX);
                            float tight = pu.kind == ClimbPowerup.Spring ? 0.14f : 0.22f;
                            eval.safeMinX = eval.aimX - tight;
                            eval.safeMaxX = eval.aimX + tight;
                        }
                    }

                    if (plat.kind == PlannedPlatformKind.Breakable)
                        eval.breakablePenalty = 0.55f * profile.breakableCaution;

                    if (plat.kind == PlannedPlatformKind.Moving)
                        eval.movingUncertaintyPenalty = (1f - profile.movingPredictionAccuracy) * 1.25f + pred.uncertaintyRadius * 0.35f;

                    // Bonus if another lower platform sits nearby as a safety net
                    eval.recoveryBonus = eval.isEmergencyBelow ? profile.recoveryAggressiveness * 0.8f : 0f;

                    if (eval.branchId == CommittedBranchId)
                        eval.commitmentBonus = profile.targetCommitment * 0.85f;

                    eval.totalScore =
                        eval.verticalGainScore
                        - eval.horizontalCostScore
                        + eval.widthSafetyScore
                        - eval.hazardPenalty
                        + eval.stompBonus
                        + eval.powerupBonus
                        - eval.breakablePenalty
                        - eval.movingUncertaintyPenalty
                        + eval.recoveryBonus
                        + eval.commitmentBonus;

                    // Reject lethal traps into total score floor unless desperate
                    if (eval.rejectionReason != CandidateRejectionReason.None)
                        eval.totalScore -= 8f;

                    evaluations.Add(eval);
                }

                // Multi-step bounded lookahead (horizon >= 2) for top-8 reachable candidates
                if (profile.planningHorizon >= 2)
                    ApplyBoundedLookahead(snapshot, profile, reachableUpwardCount > 0, topPlatformCount > 0);

                // Select best valid candidate, favoring upward progress if any upward candidate exists, else best fallback recovery
                int bestIdx = -1;
                float bestScore = float.NegativeInfinity;
                int bestFallbackIdx = -1;
                float bestFallbackScore = float.NegativeInfinity;
                int committedIdx = -1;

                for (int i = 0; i < evaluations.Count; i++)
                {
                    var e = evaluations[i];
                    if (e.branchId == CommittedBranchId && e.isReachable) committedIdx = i;
                    if (!e.isReachable) continue;

                    if (!e.isEmergencyBelow)
                    {
                        if (e.totalScore > bestScore)
                        {
                            bestScore = e.totalScore;
                            bestIdx = i;
                        }
                    }
                    else
                    {
                        if (e.totalScore > bestFallbackScore)
                        {
                            bestFallbackScore = e.totalScore;
                            bestFallbackIdx = i;
                        }
                    }
                }

                int chosenIdx = bestIdx >= 0 ? bestIdx : bestFallbackIdx;
                if (chosenIdx < 0)
                {
                    HasSelectedCandidate = false;
                    LastDecisionReason = "No reachable landing surface detected";
                    return false;
                }

                // Target commitment hysteresis
                if (committedIdx >= 0 && committedIdx != chosenIdx)
                {
                    var committed = evaluations[committedIdx];
                    var challenger = evaluations[chosenIdx];
                    bool committedUnsafe = committed.hazardRisk >= 0.65f || committed.rejectionReason != CandidateRejectionReason.None;
                    bool sameDirectionClass = committed.isEmergencyBelow == challenger.isEmergencyBelow;
                    bool withinMinTime = CommitmentElapsed < profile.minCommitmentSeconds;
                    bool marginTooSmall = (challenger.totalScore - committed.totalScore) < profile.targetSwitchThreshold;

                    if (!committedUnsafe && sameDirectionClass && (withinMinTime || marginTooSmall))
                    {
                        chosenIdx = committedIdx;
                        LastDecisionReason = "Maintaining committed target (within hysteresis threshold)";
                    }
                    else
                    {
                        TargetSwitchCount++;
                        LastDecisionReason = committedUnsafe
                            ? "Emergency target switch due to hazard/invalidity"
                            : "Switched target to higher-scoring route";
                    }
                }
                else if (committedIdx != chosenIdx)
                {
                    if (CommittedBranchId != 0) TargetSwitchCount++;
                    LastDecisionReason = evaluations[chosenIdx].isEmergencyBelow
                        ? "Emergency downward recovery target selected"
                        : "Selected highest-utility reachable platform";
                }

                SelectedCandidate = evaluations[chosenIdx];
                if (SelectedCandidate.branchId != CommittedBranchId)
                {
                    CommittedBranchId = SelectedCandidate.branchId;
                    CommitmentElapsed = 0f;
                }
                HasSelectedCandidate = true;
                return true;
            }
        }

        void ApplyBoundedLookahead(PerceptionSnapshot snapshot, ClimbAgentProfile profile, bool hasUpward, bool hasHigherUnreached)
        {
            lookaheadPool.Clear();
            for (int i = 0; i < evaluations.Count; i++)
            {
                var e = evaluations[i];
                if (!e.isReachable) continue;
                if (hasUpward && e.isEmergencyBelow) continue;
                lookaheadPool.Add(i);
            }
            if (lookaheadPool.Count == 0) return;

            // Keep top-8 by score (in-place partial sort)
            int topK = Mathf.Min(8, lookaheadPool.Count);
            for (int a = 0; a < topK; a++)
            {
                int bestPos = a;
                for (int b = a + 1; b < lookaheadPool.Count; b++)
                {
                    if (evaluations[lookaheadPool[b]].totalScore > evaluations[lookaheadPool[bestPos]].totalScore)
                        bestPos = b;
                }
                if (bestPos != a)
                {
                    int tmp = lookaheadPool[a];
                    lookaheadPool[a] = lookaheadPool[bestPos];
                    lookaheadPool[bestPos] = tmp;
                }
            }

            var player = snapshot.player;
            for (int k = 0; k < topK; k++)
            {
                int idx = lookaheadPool[k];
                var e = evaluations[idx];
                float nextVy = e.hasPowerup && e.powerupKind == ClimbPowerup.Spring
                    ? player.bounceSpeed * player.springSpeedMultiplier
                    : player.hasBoost ? player.boostedBounceSpeed : player.bounceSpeed;

                int followUps = 0;
                bool higherExistAboveCandidate = false;
                for (int j = 0; j < snapshot.platforms.Count; j++)
                {
                    var nextPlat = snapshot.platforms[j];
                    if (nextPlat.branchId == e.branchId || nextPlat.isBreaking) continue;
                    if (nextPlat.topY <= e.topY + 0.25f) continue;
                    higherExistAboveCandidate = true;

                    var pred2 = ClimbTrajectoryPredictor.PredictHypothetical(
                        player,
                        e.topY,
                        e.aimX,
                        nextVy,
                        nextPlat,
                        snapshot.mode,
                        profile.wrapAwareness,
                        profile.movingPredictionAccuracy);
                    if (pred2.isReachable) followUps++;
                }

                e.followUpReachableCount = followUps;
                float bonus = followUps > 0
                    ? Mathf.Min(1.6f, followUps * 0.45f)
                    : (higherExistAboveCandidate && !hasHigherUnreached ? -2.2f : 0f);
                e.lookaheadBonus = bonus;
                e.totalScore += bonus;
                evaluations[idx] = e;
            }
        }

        public static string FormatCandidateExplanation(in CandidateEvaluation eval)
        {
            if (eval.rejectionReason == CandidateRejectionReason.AboveJumpPeak)
                return $"Rejected branch #{eval.branchId}: surface y={eval.topY:F2} lies above current jump apex.";
            if (eval.rejectionReason == CandidateRejectionReason.OutOfHorizontalReach)
                return $"Rejected branch #{eval.branchId}: required horizontal displacement exceeds movement budget (err {eval.horizontalError:F2}).";
            if (eval.rejectionReason == CandidateRejectionReason.PlatformBreaking)
                return $"Rejected branch #{eval.branchId}: breakable surface already breaking.";
            if (eval.rejectionReason == CandidateRejectionReason.BlockedByEnemy)
                return $"Penalized branch #{eval.branchId}: enemy blocks safe landing pocket (risk {eval.hazardRisk:F2}).";
            if (eval.rejectionReason == CandidateRejectionReason.ExtremeProjectileHazard)
                return $"Penalized branch #{eval.branchId}: predicted projectile intersection on approach (risk {eval.hazardRisk:F2}).";
            if (!eval.isReachable)
                return $"Rejected branch #{eval.branchId}: unreachable on current arc.";

            return $"Branch #{eval.branchId} ({eval.kind}) score={eval.totalScore:F2}: vert=+{eval.verticalGainScore:F2}, width=+{eval.widthSafetyScore:F2}, steer=-{eval.horizontalCostScore:F2}, hazard=-{eval.hazardPenalty:F2}, followUps={eval.followUpReachableCount}"
                + (eval.hasPowerup ? $", powerup={eval.powerupKind}" : string.Empty)
                + (eval.usesWrap ? ", via wrap" : string.Empty) + ".";
        }
    }
}
