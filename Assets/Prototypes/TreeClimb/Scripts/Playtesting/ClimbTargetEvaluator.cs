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

    public enum AgentStrategyMode
    {
        NormalClimb = 0,
        FastProgress = 1,
        HazardAvoidance = 2,
        PowerupPursuit = 3,
        PrecisionHighDifficulty = 4,
        RocketExitPrep = 5,
        EmergencyRecovery = 6,
        StallEscape = 7
    }

    public struct PlannedRouteStep
    {
        public int branchId;
        public float aimX;
        public float topY;
        public float landingTime;
        public PlannedPlatformKind kind;
        public bool hasPowerup;
        public bool stompChosen;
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
        public float desiredExitVx;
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
        public float revisitPenalty;
        public float totalScore;
        public float hazardRisk;
        public bool hasPowerup;
        public ClimbPowerup powerupKind;
        public bool hasEnemy;
        public bool stompChosen;
        public int stompEnemyId;
        public int followUpReachableCount;
        public string patternId;
        public CandidateRejectionReason rejectionReason;
    }

    public sealed class ClimbTargetEvaluator
    {
        struct BeamNode
        {
            public int evalIndex;
            public int rootEvalIndex;
            public int branchId;
            public float landX;
            public float topY;
            public float nextBounceVy;
            public float tAccum;
            public float score;
            public float firstStepDesiredVx;
            public int depth;
            public int stepCount;
            public int brokenId1;
            public int brokenId2;
            public PlannedRouteStep s0, s1, s2, s3, s4;

            public void SetStep(int idx, in PlannedRouteStep st)
            {
                switch (idx)
                {
                    case 0: s0 = st; break;
                    case 1: s1 = st; break;
                    case 2: s2 = st; break;
                    case 3: s3 = st; break;
                    case 4: s4 = st; break;
                }
            }
        }

        const int MaxBeamWidth = 10;
        const int MaxRouteDepth = 5;
        const int RevisitHistorySize = 8;

        readonly List<CandidateEvaluation> evaluations = new List<CandidateEvaluation>(48);
        readonly List<int> lookaheadPool = new List<int>(8);
        readonly BeamNode[] beamCurrent = new BeamNode[MaxBeamWidth];
        readonly BeamNode[] beamNext = new BeamNode[MaxBeamWidth];
        readonly PlannedRouteStep[] plannedRoute = new PlannedRouteStep[MaxRouteDepth];

        readonly int[] recentBranchIds = new int[RevisitHistorySize];
        int recentWriteIdx;
        int recentCount;
        float stagnationTimer;
        float progressBaselineY;
        int progressBaselineScore;

        public IReadOnlyList<CandidateEvaluation> LastEvaluations => evaluations;
        public int CommittedBranchId { get; private set; }
        public float CommitmentElapsed { get; private set; }
        public int TargetSwitchCount { get; private set; }
        public string LastDecisionReason { get; private set; } = "Initializing";
        public bool HasSelectedCandidate { get; private set; }
        public CandidateEvaluation SelectedCandidate { get; private set; }
        public AgentStrategyMode StrategyMode { get; private set; } = AgentStrategyMode.NormalClimb;
        public int LastSearchExpansions { get; private set; }
        public int PlannedRouteLength { get; private set; }
        public float StagnationSeconds => stagnationTimer;

        public PlannedRouteStep GetPlannedStep(int index) =>
            index >= 0 && index < PlannedRouteLength ? plannedRoute[index] : default;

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
            StrategyMode = AgentStrategyMode.NormalClimb;
            LastSearchExpansions = 0;
            PlannedRouteLength = 0;
            recentWriteIdx = 0;
            recentCount = 0;
            stagnationTimer = 0f;
            progressBaselineY = float.NegativeInfinity;
            progressBaselineScore = 0;
            Array.Clear(recentBranchIds, 0, recentBranchIds.Length);
        }

        public void NotifyPlatformLanded(int branchId, float highestY, int score)
        {
            if (branchId != 0)
            {
                recentBranchIds[recentWriteIdx] = branchId;
                recentWriteIdx = (recentWriteIdx + 1) % RevisitHistorySize;
                if (recentCount < RevisitHistorySize) recentCount++;
            }

            if (progressBaselineY < -1e6f || highestY > progressBaselineY + 0.55f || score > progressBaselineScore + 45)
            {
                progressBaselineY = Mathf.Max(progressBaselineY, highestY);
                progressBaselineScore = Mathf.Max(progressBaselineScore, score);
                stagnationTimer = 0f;
            }
        }

        int CountRecentVisits(int branchId)
        {
            if (branchId == 0 || recentCount == 0) return 0;
            int hits = 0;
            for (int i = 0; i < recentCount; i++)
                if (recentBranchIds[i] == branchId) hits++;
            return hits;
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
                PlannedRouteLength = 0;
                LastSearchExpansions = 0;
                CommitmentElapsed += dtSinceLastEval;

                if (snapshot == null || snapshot.platforms.Count == 0 || profile == null)
                {
                    HasSelectedCandidate = false;
                    LastDecisionReason = "No visible platforms";
                    return false;
                }

                var player = snapshot.player;
                if (progressBaselineY < -1e6f || player.highestY > progressBaselineY + 0.55f || player.score > progressBaselineScore + 45)
                {
                    progressBaselineY = Mathf.Max(progressBaselineY, player.highestY);
                    progressBaselineScore = Mathf.Max(progressBaselineScore, player.score);
                    stagnationTimer = 0f;
                }
                else
                {
                    stagnationTimer += dtSinceLastEval;
                }

                if (profile.useLegacyPlanner)
                    return EvaluateLegacy(snapshot, profile, agentRandom);

                return EvaluateStrategic(snapshot, profile, agentRandom);
            }
        }

        bool EvaluateStrategic(PerceptionSnapshot snapshot, ClimbAgentProfile profile, System.Random agentRandom)
        {
            var player = snapshot.player;
            float g = Mathf.Max(0.1f, player.gravity);
            float maxReachY = player.feetY + (player.velocity.y > 0f ? (player.velocity.y * player.velocity.y) / (2f * g) : 0f);
            float predNoise = profile.predictionError > 0f && agentRandom != null
                ? ((float)agentRandom.NextDouble() * 2f - 1f) * profile.predictionError
                : 0f;

            bool isStallEscape = stagnationTimer >= Mathf.Max(1.5f, profile.stagnationEscapeSeconds);
            bool rocketMode = player.isFlying;
            bool highDiff = player.score >= 50000;
            bool projectileActive = snapshot.projectiles.Count > 0;

            if (rocketMode) StrategyMode = AgentStrategyMode.RocketExitPrep;
            else if (isStallEscape) StrategyMode = AgentStrategyMode.StallEscape;
            else if (projectileActive) StrategyMode = AgentStrategyMode.HazardAvoidance;
            else if (highDiff) StrategyMode = AgentStrategyMode.PrecisionHighDifficulty;
            else StrategyMode = AgentStrategyMode.NormalClimb;

            float vertMult = isStallEscape ? 1.85f : 1f;
            float hazardMult = isStallEscape ? 0.58f : (highDiff ? 1.15f : 1f);
            float puMult = highDiff ? 1.15f : 1f;

            int reachableUpwardCount = 0;
            int topPlatformCount = 0;
            bool sawPowerup = false;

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

                if (!player.isFlying && plat.topY > maxReachY + (plat.kind == PlannedPlatformKind.Moving ? 1.0f : 0.16f))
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
                if (plat.hasEnemy && hazard.hasSafeInterval && Mathf.Abs(hazard.bestAimX - plat.position.x) > 0.12f)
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
                    eval.landingTime = pred.landingTime;
                    eval.usesWrap = pred.usesWrap;
                    eval.horizontalError = pred.horizontalError;
                }

                eval.isReachable = true;
                eval.aimX = hazard.bestAimX;
                eval.safeMinX = hazard.safeMinX;
                eval.safeMaxX = hazard.safeMaxX;
                eval.hazardRisk = hazard.hazardRisk;
                eval.isEmergencyBelow = plat.topY < player.feetY - 0.1f;

                if (hazard.blockedByEnemy && !hazard.stompAvailable)
                    eval.rejectionReason = CandidateRejectionReason.BlockedByEnemy;
                else if (hazard.lethalMidflightRisk && profile.riskTolerance < 0.85f && !isStallEscape)
                    eval.rejectionReason = CandidateRejectionReason.BlockedByEnemy;
                else if (hazard.projectileRisk > 0.92f && profile.riskTolerance < 0.65f)
                    eval.rejectionReason = CandidateRejectionReason.ExtremeProjectileHazard;

                float dy = plat.topY - player.feetY;
                if (!eval.isEmergencyBelow && eval.rejectionReason == CandidateRejectionReason.None)
                    reachableUpwardCount++;

                float safeIntervalWidth = Mathf.Max(0.1f, eval.safeMaxX - eval.safeMinX);
                eval.verticalGainScore = (dy >= -0.05f ? Mathf.Max(0f, dy) * 1.48f : dy * 0.55f) * profile.verticalProgressionWeight * vertMult;
                eval.horizontalCostScore = pred.requiredSteerFraction * 0.85f;
                eval.widthSafetyScore = Mathf.Min(1.7f, safeIntervalWidth * 0.48f) * profile.widthSafetyWeight;
                eval.hazardPenalty = hazard.hazardRisk * (2.0f + 1.35f * profile.hazardAvoidanceWeight) * hazardMult;

                if (hazard.stompAvailable && !eval.isEmergencyBelow)
                {
                    int residentIdx = plat.enemyIndex;
                    int eid = residentIdx >= 0 && residentIdx < snapshot.enemies.Count ? snapshot.enemies[residentIdx].enemyId : 0;
                    bool residentLethal = residentIdx >= 0 && residentIdx < snapshot.enemies.Count && snapshot.enemies[residentIdx].isLethal;
                    eval.stompBonus = profile.enemyStompPreference * (residentLethal ? 0.75f : 1.25f);
                    if (profile.enemyStompPreference > 1.0f || hazard.blockedByEnemy || (isStallEscape && hazard.stompAvailable))
                    {
                        eval.aimX = hazard.stompAimX;
                        eval.stompChosen = true;
                        eval.stompEnemyId = eid;
                    }
                }

                if (plat.hasPickup && plat.pickupIndex >= 0 && plat.pickupIndex < snapshot.pickups.Count)
                {
                    var pu = snapshot.pickups[plat.pickupIndex];
                    eval.hasPowerup = true;
                    eval.powerupKind = pu.kind;
                    sawPowerup = true;
                    float kindMult = pu.kind == ClimbPowerup.Rocket ? 3.8f : pu.kind == ClimbPowerup.Spring ? 3.0f :
                        (snapshot.enemies.Count > 1 || projectileActive ? 2.5f : 1.7f);
                    eval.powerupBonus = kindMult * profile.powerupPreference * puMult;

                    if (profile.powerupPreference >= 0.5f && hazard.hazardRisk < 0.45f &&
                        pu.position.x >= eval.safeMinX - 0.15f && pu.position.x <= eval.safeMaxX + 0.15f)
                    {
                        eval.aimX = Mathf.Clamp(pu.position.x, eval.safeMinX, eval.safeMaxX);
                        float tight = pu.kind == ClimbPowerup.Spring ? 0.14f : 0.22f;
                        eval.safeMinX = eval.aimX - tight;
                        eval.safeMaxX = eval.aimX + tight;
                    }
                }

                if (plat.kind == PlannedPlatformKind.Breakable)
                    eval.breakablePenalty = 0.50f * profile.breakableCaution;

                if (plat.kind == PlannedPlatformKind.Moving)
                    eval.movingUncertaintyPenalty = (1f - profile.movingPredictionAccuracy) * 1.15f + pred.uncertaintyRadius * 0.30f;

                eval.recoveryBonus = eval.isEmergencyBelow ? profile.recoveryAggressiveness * 0.9f : 0f;

                int visits = CountRecentVisits(plat.branchId);
                if (visits > 0)
                {
                    eval.revisitPenalty = visits * profile.revisitPenaltyWeight * (isStallEscape ? 3.2f : 1.85f);
                    if (dy <= 0.15f && isStallEscape) eval.revisitPenalty += 4.5f;
                }

                if (eval.branchId == CommittedBranchId && !isStallEscape)
                    eval.commitmentBonus = profile.targetCommitment * 0.75f;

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
                    + eval.commitmentBonus
                    - eval.revisitPenalty;

                if (eval.rejectionReason != CandidateRejectionReason.None)
                    eval.totalScore -= (isStallEscape ? 5.5f : 9.5f);

                evaluations.Add(eval);
            }

            if (reachableUpwardCount == 0 && !rocketMode && !isStallEscape)
                StrategyMode = AgentStrategyMode.EmergencyRecovery;
            else if (sawPowerup && StrategyMode == AgentStrategyMode.NormalClimb && profile.powerupPreference >= 1.0f)
                StrategyMode = AgentStrategyMode.PowerupPursuit;

            if (profile.planningHorizon >= 2)
                ApplyStrategicBeamSearch(snapshot, profile, reachableUpwardCount > 0, topPlatformCount > 0);

            // Pick best reachable upward candidate (or emergency recovery if none exists).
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

            if (committedIdx >= 0 && committedIdx != chosenIdx && !isStallEscape)
            {
                var committed = evaluations[committedIdx];
                var challenger = evaluations[chosenIdx];
                bool committedUnsafe = committed.hazardRisk >= 0.60f || committed.rejectionReason != CandidateRejectionReason.None;
                bool fallingBelowCommitted = player.velocity.y < -1.5f && committed.topY > player.feetY - 0.1f;
                bool sameDirectionClass = committed.isEmergencyBelow == challenger.isEmergencyBelow;
                bool withinMinTime = CommitmentElapsed < profile.minCommitmentSeconds;
                bool marginTooSmall = (challenger.totalScore - committed.totalScore) < profile.targetSwitchThreshold;

                if (!committedUnsafe && !fallingBelowCommitted && sameDirectionClass && (withinMinTime || marginTooSmall))
                {
                    chosenIdx = committedIdx;
                    LastDecisionReason = $"Maintaining #{committed.branchId} [{StrategyMode}]";
                }
                else
                {
                    TargetSwitchCount++;
                    LastDecisionReason = committedUnsafe
                        ? $"Evading hazard -> #{challenger.branchId} [{StrategyMode}]"
                        : $"Route switch -> #{challenger.branchId} (depth {Mathf.Max(1, PlannedRouteLength)}, {StrategyMode})";
                }
            }
            else if (committedIdx != chosenIdx)
            {
                if (CommittedBranchId != 0) TargetSwitchCount++;
                LastDecisionReason = evaluations[chosenIdx].isEmergencyBelow
                    ? $"Emergency recovery -> #{evaluations[chosenIdx].branchId}"
                    : isStallEscape
                        ? $"StallEscape route -> #{evaluations[chosenIdx].branchId}"
                        : $"Beam route -> #{evaluations[chosenIdx].branchId} (depth {Mathf.Max(1, PlannedRouteLength)})";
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

        void ApplyStrategicBeamSearch(PerceptionSnapshot snapshot, ClimbAgentProfile profile, bool hasUpward, bool hasHigherUnreached)
        {
            int horizon = Mathf.Clamp(profile.planningHorizon, 2, MaxRouteDepth);
            int widthCap = Mathf.Clamp(profile.beamWidth, 2, MaxBeamWidth);
            var player = snapshot.player;

            lookaheadPool.Clear();
            for (int i = 0; i < evaluations.Count; i++)
            {
                var e = evaluations[i];
                if (!e.isReachable) continue;
                if (hasUpward && e.isEmergencyBelow) continue;
                lookaheadPool.Add(i);
            }
            if (lookaheadPool.Count == 0) return;

            int rootCount = Mathf.Min(widthCap, lookaheadPool.Count);
            for (int a = 0; a < rootCount; a++)
            {
                int bestPos = a;
                for (int b = a + 1; b < lookaheadPool.Count; b++)
                    if (evaluations[lookaheadPool[b]].totalScore > evaluations[lookaheadPool[bestPos]].totalScore)
                        bestPos = b;
                if (bestPos != a)
                {
                    int tmp = lookaheadPool[a];
                    lookaheadPool[a] = lookaheadPool[bestPos];
                    lookaheadPool[bestPos] = tmp;
                }
            }

            int beamCount = rootCount;
            for (int r = 0; r < beamCount; r++)
            {
                int idx = lookaheadPool[r];
                var e = evaluations[idx];
                float nextVy = e.hasPowerup && e.powerupKind == ClimbPowerup.Spring
                    ? player.bounceSpeed * player.springSpeedMultiplier
                    : player.hasBoost ? player.boostedBounceSpeed : player.bounceSpeed;
                float bounceX = e.aimX;

                var node = new BeamNode
                {
                    evalIndex = idx,
                    rootEvalIndex = idx,
                    branchId = e.branchId,
                    landX = bounceX,
                    topY = e.topY,
                    nextBounceVy = nextVy,
                    tAccum = Mathf.Max(0.05f, e.landingTime),
                    score = e.totalScore,
                    depth = 1,
                    stepCount = 1,
                    brokenId1 = e.kind == PlannedPlatformKind.Breakable ? e.branchId : 0
                };
                node.SetStep(0, new PlannedRouteStep
                {
                    branchId = e.branchId,
                    aimX = e.aimX,
                    topY = e.topY,
                    landingTime = e.landingTime,
                    kind = e.kind,
                    hasPowerup = e.hasPowerup,
                    stompChosen = e.stompChosen
                });
                beamCurrent[r] = node;
            }

            // Expand beam across depths 2..horizon with bounded node budget (zero GC).
            const int MaxExpansions = 88;
            int expansions = 0;
            float bestRootFollowUpBonus = float.NegativeInfinity;
            BeamNode bestTerminalNode = beamCurrent[0];

            for (int d = 2; d <= horizon && expansions < MaxExpansions; d++)
            {
                int nextCount = 0;
                float discount = Mathf.Pow(0.76f, d - 1);

                for (int b = 0; b < beamCount && expansions < MaxExpansions; b++)
                {
                    var parent = beamCurrent[b];
                    int childHits = 0;

                    for (int j = 0; j < snapshot.platforms.Count && expansions < MaxExpansions; j++)
                    {
                        var nextPlat = snapshot.platforms[j];
                        if (nextPlat.isBreaking || nextPlat.branchId == parent.branchId) continue;
                        if (nextPlat.branchId == parent.brokenId1 || nextPlat.branchId == parent.brokenId2) continue;

                        // Estimate platform future height at rough hop time (~0.45s) for early cull.
                        float futureTopGuess = nextPlat.kind == PlannedPlatformKind.Moving
                            ? ClimbTrajectoryPredictor.PredictPlatformPosition(player, nextPlat, parent.tAccum + 0.45f, snapshot.mode, profile.movingPredictionAccuracy, 0f).y + nextPlat.halfHeight
                            : nextPlat.topY;
                        if (futureTopGuess <= parent.topY + 0.25f) continue;

                        expansions++;

                        PerceivedPlatform shiftedPlat = nextPlat;
                        if (nextPlat.kind == PlannedPlatformKind.Moving && parent.tAccum > 0.01f)
                        {
                            Vector2 posAtParent = ClimbTrajectoryPredictor.PredictPlatformPosition(
                                player, nextPlat, parent.tAccum, snapshot.mode, profile.movingPredictionAccuracy, 0f);
                            shiftedPlat.position = posAtParent;
                            shiftedPlat.topY = posAtParent.y + nextPlat.halfHeight;
                        }

                        var predNext = ClimbTrajectoryPredictor.PredictHypothetical(
                            player,
                            parent.topY,
                            parent.landX,
                            parent.depth == 1 ? parent.firstStepDesiredVx : 0f,
                            parent.nextBounceVy,
                            shiftedPlat,
                            snapshot.mode,
                            profile.wrapAwareness,
                            profile.movingPredictionAccuracy);

                        if (!predNext.isReachable) continue;
                        childHits++;

                        float aimNextX = predNext.targetPositionAtLanding.x;
                        float stepRisk = 0f;
                        if (shiftedPlat.hasEnemy && shiftedPlat.enemyIndex >= 0 && shiftedPlat.enemyIndex < snapshot.enemies.Count)
                        {
                            var en = snapshot.enemies[shiftedPlat.enemyIndex];
                            if (!en.isFrozen && en.isLethal) stepRisk += 0.85f;
                            else if (!en.isFrozen) stepRisk += 0.3f;
                        }

                        float dy = (predNext.targetTopAtLanding - parent.topY);
                        float puBonus = shiftedPlat.hasPickup ? 1.8f * profile.powerupPreference : 0f;
                        float stepVal = (dy * 1.35f * profile.verticalProgressionWeight
                                         + Mathf.Min(1.2f, shiftedPlat.width * 0.35f) * profile.widthSafetyWeight
                                         - predNext.requiredSteerFraction * 0.65f
                                         - stepRisk * profile.hazardAvoidanceWeight
                                         + puBonus
                                         - (shiftedPlat.kind == PlannedPlatformKind.Breakable ? 0.35f * profile.breakableCaution : 0f)) * discount;

                        float candTotal = parent.score + stepVal;
                        float nextBounce = (shiftedPlat.hasPickup && shiftedPlat.pickupIndex >= 0 && shiftedPlat.pickupIndex < snapshot.pickups.Count &&
                                            snapshot.pickups[shiftedPlat.pickupIndex].kind == ClimbPowerup.Spring)
                            ? player.bounceSpeed * player.springSpeedMultiplier
                            : player.bounceSpeed;

                        float rootExitVx = parent.firstStepDesiredVx;
                        if (d == 2)
                        {
                            float dx12 = player.screenWrapping && profile.wrapAwareness > 0.25f
                                ? Mathf.Repeat((aimNextX - parent.landX) + player.horizontalLimit, player.horizontalLimit * 2f) - player.horizontalLimit
                                : aimNextX - parent.landX;
                            rootExitVx = Mathf.Clamp(dx12 / Mathf.Max(0.15f, predNext.landingTime), -player.moveSpeed, player.moveSpeed);
                        }

                        var child = parent;
                        child.branchId = shiftedPlat.branchId;
                        child.landX = aimNextX;
                        child.topY = predNext.targetTopAtLanding;
                        child.nextBounceVy = nextBounce;
                        child.tAccum = parent.tAccum + Mathf.Max(0.05f, predNext.landingTime);
                        child.score = candTotal;
                        child.firstStepDesiredVx = rootExitVx;
                        child.depth = d;
                        child.stepCount = Mathf.Min(MaxRouteDepth, d);
                        if (shiftedPlat.kind == PlannedPlatformKind.Breakable)
                        {
                            if (child.brokenId1 == 0) child.brokenId1 = shiftedPlat.branchId;
                            else if (child.brokenId2 == 0) child.brokenId2 = shiftedPlat.branchId;
                        }
                        child.SetStep(d - 1, new PlannedRouteStep
                        {
                            branchId = shiftedPlat.branchId,
                            aimX = aimNextX,
                            topY = predNext.targetTopAtLanding,
                            landingTime = predNext.landingTime,
                            kind = shiftedPlat.kind,
                            hasPowerup = shiftedPlat.hasPickup,
                            stompChosen = false
                        });

                        // Record depth-2 followUp count and exitVx onto root candidate immediately!
                        if (d == 2)
                        {
                            var rootEval = evaluations[parent.rootEvalIndex];
                            rootEval.followUpReachableCount++;
                            if (stepVal > rootEval.lookaheadBonus || rootEval.followUpReachableCount == 1)
                            {
                                rootEval.desiredExitVx = rootExitVx;
                            }
                            evaluations[parent.rootEvalIndex] = rootEval;
                        }

                        InsertBeamSorted(beamNext, ref nextCount, widthCap, in child);
                    }

                    // Dead-end penalty if step 1 has zero follow-ups while higher branches exist.
                    if (d == 2 && childHits == 0 && hasHigherUnreached)
                    {
                        var rootEval = evaluations[parent.rootEvalIndex];
                        rootEval.lookaheadBonus = -9.0f;
                        rootEval.totalScore -= 9.0f;
                        evaluations[parent.rootEvalIndex] = rootEval;
                    }
                }

                if (nextCount == 0) break;
                for (int i = 0; i < nextCount; i++) beamCurrent[i] = beamNext[i];
                beamCount = nextCount;
                bestTerminalNode = beamCurrent[0];
            }

            // Propagate best multi-step continuation back to each surviving root candidate & copy winning path.
            for (int r = 0; r < beamCount; r++)
            {
                var node = beamCurrent[r];
                int rIdx = node.rootEvalIndex;
                var rootEval = evaluations[rIdx];
                float netGain = node.score - rootEval.totalScore;
                float clampedBonus = Mathf.Clamp(netGain, -6f, 9f);
                if (clampedBonus > rootEval.lookaheadBonus)
                {
                    rootEval.totalScore -= rootEval.lookaheadBonus;
                    rootEval.lookaheadBonus = clampedBonus;
                    rootEval.totalScore += clampedBonus;
                    if (Mathf.Abs(node.firstStepDesiredVx) > 0.01f)
                        rootEval.desiredExitVx = node.firstStepDesiredVx;
                    evaluations[rIdx] = rootEval;
                }
                if (node.score > bestRootFollowUpBonus)
                {
                    bestRootFollowUpBonus = node.score;
                    bestTerminalNode = node;
                }
            }

            LastSearchExpansions = expansions;
            PlannedRouteLength = Mathf.Clamp(bestTerminalNode.stepCount, 0, MaxRouteDepth);
            if (PlannedRouteLength > 0) plannedRoute[0] = bestTerminalNode.s0;
            if (PlannedRouteLength > 1) plannedRoute[1] = bestTerminalNode.s1;
            if (PlannedRouteLength > 2) plannedRoute[2] = bestTerminalNode.s2;
            if (PlannedRouteLength > 3) plannedRoute[3] = bestTerminalNode.s3;
            if (PlannedRouteLength > 4) plannedRoute[4] = bestTerminalNode.s4;
        }

        static void InsertBeamSorted(BeamNode[] arr, ref int count, int capacity, in BeamNode node)
        {
            int pos = -1;
            for (int i = 0; i < count; i++)
            {
                if (node.score > arr[i].score)
                {
                    pos = i;
                    break;
                }
            }
            if (pos < 0)
            {
                if (count < capacity) arr[count++] = node;
                return;
            }
            int limit = Mathf.Min(count, capacity - 1);
            for (int j = limit; j > pos; j--)
                arr[j] = arr[j - 1];
            arr[pos] = node;
            if (count < capacity) count++;
        }

        // Exact pre-upgrade legacy evaluation preserved for Baseline comparisons.
        bool EvaluateLegacy(PerceptionSnapshot snapshot, ClimbAgentProfile profile, System.Random agentRandom)
        {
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
                if (plat.topY > maxReachY + 0.05f && !player.isFlying) topPlatformCount++;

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
                if (!player.isFlying && plat.topY > maxReachY + (plat.kind == PlannedPlatformKind.Moving ? 0.8f : 0.15f))
                {
                    eval.rejectionReason = CandidateRejectionReason.AboveJumpPeak;
                    eval.totalScore = -500f;
                    evaluations.Add(eval);
                    continue;
                }

                var pred = ClimbTrajectoryPredictor.PredictToPlatform(
                    player, plat, plat.position.x, snapshot.mode, profile.wrapAwareness, profile.movingPredictionAccuracy, predNoise);
                eval.landingTime = pred.landingTime;
                eval.usesWrap = pred.usesWrap;
                eval.horizontalError = pred.horizontalError;

                if (!pred.isReachable)
                {
                    eval.rejectionReason = pred.landingTime <= 0f ? CandidateRejectionReason.AboveJumpPeak : CandidateRejectionReason.OutOfHorizontalReach;
                    eval.totalScore = -300f - pred.horizontalError;
                    evaluations.Add(eval);
                    continue;
                }

                var hazard = ClimbHazardEvaluator.EvaluateCandidate(snapshot, plat, pred, pred.landingTime, profile);
                if (plat.hasEnemy && hazard.hasSafeInterval && Mathf.Abs(hazard.bestAimX - plat.position.x) > 0.1f)
                {
                    pred = ClimbTrajectoryPredictor.PredictToPlatform(
                        player, plat, hazard.bestAimX, snapshot.mode, profile.wrapAwareness, profile.movingPredictionAccuracy, predNoise);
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

                if (hazard.blockedByEnemy && !hazard.stompAvailable) eval.rejectionReason = CandidateRejectionReason.BlockedByEnemy;
                else if (hazard.projectileRisk > 0.9f && profile.riskTolerance < 0.6f) eval.rejectionReason = CandidateRejectionReason.ExtremeProjectileHazard;

                float dy = plat.topY - player.feetY;
                if (!eval.isEmergencyBelow) reachableUpwardCount++;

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
                    if (pu.kind == ClimbPowerup.Freeze && snapshot.enemies.Count > 1) kindMult = 2.2f;
                    eval.powerupBonus = kindMult * profile.powerupPreference;
                    if (profile.powerupPreference >= 0.5f && hazard.hazardRisk < 0.35f &&
                        pu.position.x >= eval.safeMinX - 0.15f && pu.position.x <= eval.safeMaxX + 0.15f)
                    {
                        eval.aimX = Mathf.Clamp(pu.position.x, eval.safeMinX, eval.safeMaxX);
                        float tight = pu.kind == ClimbPowerup.Spring ? 0.14f : 0.22f;
                        eval.safeMinX = eval.aimX - tight;
                        eval.safeMaxX = eval.aimX + tight;
                    }
                }

                if (plat.kind == PlannedPlatformKind.Breakable) eval.breakablePenalty = 0.55f * profile.breakableCaution;
                if (plat.kind == PlannedPlatformKind.Moving) eval.movingUncertaintyPenalty = (1f - profile.movingPredictionAccuracy) * 1.25f + pred.uncertaintyRadius * 0.35f;
                eval.recoveryBonus = eval.isEmergencyBelow ? profile.recoveryAggressiveness * 0.8f : 0f;
                if (eval.branchId == CommittedBranchId) eval.commitmentBonus = profile.targetCommitment * 0.85f;

                eval.totalScore = eval.verticalGainScore - eval.horizontalCostScore + eval.widthSafetyScore - eval.hazardPenalty
                    + eval.stompBonus + eval.powerupBonus - eval.breakablePenalty - eval.movingUncertaintyPenalty
                    + eval.recoveryBonus + eval.commitmentBonus;

                if (eval.rejectionReason != CandidateRejectionReason.None) eval.totalScore -= 8f;
                evaluations.Add(eval);
            }

            if (profile.planningHorizon >= 2)
                ApplyBoundedLookaheadLegacy(snapshot, profile, reachableUpwardCount > 0, topPlatformCount > 0);

            int bestIdx = -1, bestFallbackIdx = -1, committedIdx = -1;
            float bestScore = float.NegativeInfinity, bestFallbackScore = float.NegativeInfinity;
            for (int i = 0; i < evaluations.Count; i++)
            {
                var e = evaluations[i];
                if (e.branchId == CommittedBranchId && e.isReachable) committedIdx = i;
                if (!e.isReachable) continue;
                if (!e.isEmergencyBelow) { if (e.totalScore > bestScore) { bestScore = e.totalScore; bestIdx = i; } }
                else { if (e.totalScore > bestFallbackScore) { bestFallbackScore = e.totalScore; bestFallbackIdx = i; } }
            }

            int chosenIdx = bestIdx >= 0 ? bestIdx : bestFallbackIdx;
            if (chosenIdx < 0)
            {
                HasSelectedCandidate = false;
                LastDecisionReason = "No reachable landing surface detected";
                return false;
            }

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
                    LastDecisionReason = committedUnsafe ? "Emergency target switch due to hazard/invalidity" : "Switched target to higher-scoring route";
                }
            }
            else if (committedIdx != chosenIdx)
            {
                if (CommittedBranchId != 0) TargetSwitchCount++;
                LastDecisionReason = evaluations[chosenIdx].isEmergencyBelow ? "Emergency downward recovery target selected" : "Selected highest-utility reachable platform";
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

        void ApplyBoundedLookaheadLegacy(PerceptionSnapshot snapshot, ClimbAgentProfile profile, bool hasUpward, bool hasHigherUnreached)
        {
            lookaheadPool.Clear();
            for (int i = 0; i < evaluations.Count; i++)
            {
                var e = evaluations[i];
                if (!e.isReachable || (hasUpward && e.isEmergencyBelow)) continue;
                lookaheadPool.Add(i);
            }
            if (lookaheadPool.Count == 0) return;
            int topK = Mathf.Min(8, lookaheadPool.Count);
            for (int a = 0; a < topK; a++)
            {
                int bestPos = a;
                for (int b = a + 1; b < lookaheadPool.Count; b++)
                    if (evaluations[lookaheadPool[b]].totalScore > evaluations[lookaheadPool[bestPos]].totalScore)
                        bestPos = b;
                if (bestPos != a) { int tmp = lookaheadPool[a]; lookaheadPool[a] = lookaheadPool[bestPos]; lookaheadPool[bestPos] = tmp; }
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
                    if (nextPlat.branchId == e.branchId || nextPlat.isBreaking || nextPlat.topY <= e.topY + 0.25f) continue;
                    higherExistAboveCandidate = true;
                    var pred2 = ClimbTrajectoryPredictor.PredictHypothetical(
                        player, e.topY, e.aimX, nextVy, nextPlat, snapshot.mode, profile.wrapAwareness, profile.movingPredictionAccuracy);
                    if (pred2.isReachable) followUps++;
                }
                e.followUpReachableCount = followUps;
                float bonus = followUps > 0 ? Mathf.Min(1.6f, followUps * 0.45f) : (higherExistAboveCandidate && !hasHigherUnreached ? -2.2f : 0f);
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
                return $"Penalized branch #{eval.branchId}: enemy blocks safe pocket or path (risk {eval.hazardRisk:F2}).";
            if (eval.rejectionReason == CandidateRejectionReason.ExtremeProjectileHazard)
                return $"Penalized branch #{eval.branchId}: predicted projectile intersection on approach (risk {eval.hazardRisk:F2}).";
            if (!eval.isReachable)
                return $"Rejected branch #{eval.branchId}: unreachable on current arc.";

            return $"Branch #{eval.branchId} ({eval.kind}) score={eval.totalScore:F2}: vert=+{eval.verticalGainScore:F2}, width=+{eval.widthSafetyScore:F2}, haz=-{eval.hazardPenalty:F2}, lookahead=+{eval.lookaheadBonus:F2}, followUps={eval.followUpReachableCount}, exitVx={eval.desiredExitVx:F1}"
                + (eval.hasPowerup ? $", powerup={eval.powerupKind}" : string.Empty)
                + (eval.usesWrap ? ", wrap" : string.Empty) + ".";
        }
    }
}
