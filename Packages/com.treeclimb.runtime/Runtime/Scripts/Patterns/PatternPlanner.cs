using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace TreeClimb
{
    /// <summary>
    /// Synthesizes deterministic, reachability-validated sequences of PlannedPlatformSlots
    /// for EncounterDirector patterns. Uses caller-provided PRNG streams, a fixed retryBudget
    /// (never wall-clock branching; timer is telemetry-only), and reusable working buffers.
    /// </summary>
    public sealed class PatternPlanner
    {
        readonly List<PlannedPlatformSlot> workingSlots = new List<PlannedPlatformSlot>(16);
        readonly List<PlannedPlatformSlot> workingOptional = new List<PlannedPlatformSlot>(6);
        readonly List<PlannedPlatformSlot> bestPrefixSlots = new List<PlannedPlatformSlot>(16);
        readonly List<float> xCandidatePool = new List<float>(8);
        readonly Stopwatch timer = new Stopwatch();
        int nextInstanceId = 1;

        public bool PlanSequence(
            PlannerContext ctx,
            PatternDefinition def,
            GameplayStage stage,
            Vector2 entrancePos,
            float entranceWidth,
            float entranceTravelX,
            float entranceTravelY,
            int startSlotIndex,
            int initialDirection,
            int targetLength,
            IReadOnlyList<Bounds> existingEnvelopes,
            System.Random geometryRng,
            System.Random retryRng,
            float budgetMs,
            PlannedSequence output)
        {
            return PlanSequence(
                ctx, def, stage, stage != null ? stage.minimumScore : 0,
                false, true, entrancePos + Vector2.down * 1.8f, entranceWidth,
                entrancePos, entranceWidth, entranceTravelX, entranceTravelY,
                startSlotIndex, initialDirection, targetLength, existingEnvelopes,
                geometryRng, retryRng, budgetMs, output);
        }

        public bool PlanSequence(
            PlannerContext ctx,
            PatternDefinition def,
            GameplayStage stage,
            int progressionScore,
            bool entrancePrevIsBreakable,
            bool anchorBeforeEntranceIsStable,
            Vector2 anchorBeforeEntrancePos,
            float anchorBeforeEntranceWidth,
            Vector2 entrancePos,
            float entranceWidth,
            float entranceTravelX,
            float entranceTravelY,
            int startSlotIndex,
            int initialDirection,
            int targetLength,
            IReadOnlyList<Bounds> existingEnvelopes,
            System.Random geometryRng,
            System.Random retryRng,
            float budgetMs,
            PlannedSequence output)
        {
            output.Clear();
            if (ctx == null || def == null || geometryRng == null)
            {
                output.diagnosticReason = "Null planner input";
                return false;
            }

            timer.Restart();
            int instanceId = nextInstanceId++;
            output.source = def;
            output.instanceId = instanceId;

            int minLen = def.archetype == PatternArchetype.Custom && def.customSteps != null && def.customSteps.Count > 0
                ? def.customSteps.Count
                : Mathf.Clamp(Mathf.Min(def.minLength, def.maxLength), 2, 12);
            int maxLen = def.archetype == PatternArchetype.Custom && def.customSteps != null && def.customSteps.Count > 0
                ? def.customSteps.Count
                : Mathf.Clamp(Mathf.Max(def.minLength, def.maxLength), minLen, 12);
            int length = Mathf.Clamp(targetLength, minLen, maxLen);

            int retryBudget = Mathf.Clamp(def.retryBudget, 1, 16);
            bool allowRelax = def.fallbackMode == PatternFallbackMode.RelaxThenOrdinary;
            bool allowShorten = def.fallbackMode != PatternFallbackMode.AbortToOrdinary;
            int totalPasses = allowRelax ? retryBudget + 2 : retryBudget;

            var preEntranceStub = new PlannedPlatformSlot
            {
                slotIndex = startSlotIndex - 2,
                position = anchorBeforeEntrancePos,
                branchWidth = anchorBeforeEntranceWidth > 0.1f ? anchorBeforeEntranceWidth : ctx.WidthAt(anchorBeforeEntrancePos.y),
                branchHeight = ctx.branchHeight,
                kind = anchorBeforeEntranceIsStable ? PlannedPlatformKind.Static : PlannedPlatformKind.Breakable
            };

            var entranceStub = new PlannedPlatformSlot
            {
                slotIndex = startSlotIndex - 1,
                position = entrancePos,
                branchWidth = entranceWidth > 0.1f ? entranceWidth : ctx.WidthAt(entrancePos.y),
                branchHeight = ctx.branchHeight,
                kind = entrancePrevIsBreakable ? PlannedPlatformKind.Breakable : PlannedPlatformKind.Static,
                movement = new MovementSpec { actualHalfTravel = Mathf.Max(entranceTravelX, entranceTravelY), axis = entranceTravelY > entranceTravelX ? PlatformerMovementAxis.Vertical : PlatformerMovementAxis.Horizontal }
            };
            if (!entrancePrevIsBreakable && (entranceTravelX > 0.001f || entranceTravelY > 0.001f))
            {
                entranceStub.kind = PlannedPlatformKind.Moving;
                entranceStub.movement.axis = entranceTravelY > entranceTravelX ? PlatformerMovementAxis.Vertical : PlatformerMovementAxis.Horizontal;
                entranceStub.movement.actualHalfTravel = entranceTravelY > entranceTravelX ? entranceTravelY : entranceTravelX;
                entranceStub.movement.mode = ctx.defaultMovementMode;
            }

            bestPrefixSlots.Clear();
            int fallbackSlots = 0;
            string lastFailure = "Failed to satisfy placement constraints";

            for (int attempt = 0; attempt < totalPasses; attempt++)
            {
                bool relax = attempt >= retryBudget;
                bool strongRelax = attempt >= retryBudget + 1;
                System.Random rng = attempt == 0 ? geometryRng : (retryRng ?? geometryRng);

                bool mirrored = def.allowMirroring && (def.randomizeOrientation ? rng.NextDouble() < 0.5 : false);
                int dirSign = ResolveInitialDirection(def, entrancePos.x, initialDirection, mirrored, rng);

                if (TryBuildCandidateSequence(
                    ctx, def, stage, progressionScore, preEntranceStub, entranceStub, startSlotIndex, length, instanceId,
                    dirSign, mirrored, relax, strongRelax, existingEnvelopes, rng,
                    workingSlots, workingOptional, out fallbackSlots, out string failure))
                {
                    // Validate exit transition feasibility above final slot.
                    var lastSlot = workingSlots[workingSlots.Count - 1];
                    if (ValidateExitFeasibility(ctx, stage, lastSlot, existingEnvelopes, workingSlots, workingOptional))
                    {
                        output.slots.AddRange(workingSlots);
                        output.optionalBranchSlots.AddRange(workingOptional);
                        output.mirrored = mirrored;
                        output.directionSign = dirSign;
                        output.isRelaxed = relax;
                        output.fallbackSlotsCount = fallbackSlots;
                        output.retriesUsed = attempt;
                        output.committed = true;
                        output.planningTimeMs = (float)timer.Elapsed.TotalMilliseconds;
                        output.diagnosticReason = relax ? "Committed with relaxed pattern preferences" : "Committed";
                        return true;
                    }
                    lastFailure = "Exit transition blocked or unreachable";
                }
                else
                {
                    lastFailure = failure;
                }

                // Track longest valid prefix in case shortening is needed.
                if (workingSlots.Count > bestPrefixSlots.Count)
                {
                    bestPrefixSlots.Clear();
                    bestPrefixSlots.AddRange(workingSlots);
                }
            }

            // Structured fallback step 4: shorten to validated prefix if permitted.
            int minShorten = Mathf.Max(2, minLen - 1);
            if (allowShorten && bestPrefixSlots.Count >= minShorten)
            {
                // Trim tail until exit feasibility succeeds.
                while (bestPrefixSlots.Count >= minShorten)
                {
                    var tail = bestPrefixSlots[bestPrefixSlots.Count - 1];
                    if (ValidateExitFeasibility(ctx, stage, tail, existingEnvelopes, bestPrefixSlots, null))
                    {
                        for (int i = 0; i < bestPrefixSlots.Count; i++)
                        {
                            var s = bestPrefixSlots[i];
                            s.patternLength = bestPrefixSlots.Count;
                            s.validationStatus = SlotValidationStatus.Relaxed;
                            bestPrefixSlots[i] = s;
                        }
                        output.slots.AddRange(bestPrefixSlots);
                        output.isRelaxed = true;
                        output.retriesUsed = totalPasses;
                        output.committed = true;
                        output.planningTimeMs = (float)timer.Elapsed.TotalMilliseconds;
                        output.diagnosticReason = $"Shortened to {bestPrefixSlots.Count}/{length} slots ({lastFailure})";
                        output.warnings.Add(output.diagnosticReason);
                        return true;
                    }
                    bestPrefixSlots.RemoveAt(bestPrefixSlots.Count - 1);
                }
            }

            output.retriesUsed = totalPasses;
            output.committed = false;
            output.planningTimeMs = (float)timer.Elapsed.TotalMilliseconds;
            output.diagnosticReason = lastFailure;
            output.warnings.Add(lastFailure);
            return false;
        }

        static int ResolveInitialDirection(
            PatternDefinition def,
            float entranceX,
            int fallbackDir,
            bool mirrored,
            System.Random rng)
        {
            int dir = fallbackDir >= 0 ? 1 : -1;
            switch (def.directionPreference)
            {
                case PatternDirectionPreference.Right: dir = 1; break;
                case PatternDirectionPreference.Left: dir = -1; break;
                case PatternDirectionPreference.AwayFromCenter: dir = entranceX >= 0f ? 1 : -1; break;
                case PatternDirectionPreference.TowardCenter: dir = entranceX >= 0f ? -1 : 1; break;
                case PatternDirectionPreference.Alternate:
                case PatternDirectionPreference.Auto:
                    dir = def.randomizeOrientation ? (rng.NextDouble() < 0.5 ? 1 : -1) : dir;
                    break;
            }
            if (mirrored && def.directionPreference != PatternDirectionPreference.Right && def.directionPreference != PatternDirectionPreference.Left)
                dir = -dir;
            return dir;
        }

        bool TryBuildCandidateSequence(
            PlannerContext ctx,
            PatternDefinition def,
            GameplayStage stage,
            int progressionScore,
            PlannedPlatformSlot preEntrance,
            PlannedPlatformSlot entrance,
            int startSlotIndex,
            int length,
            int instanceId,
            int initialDir,
            bool mirrored,
            bool relax,
            bool strongRelax,
            IReadOnlyList<Bounds> existingEnvelopes,
            System.Random rng,
            List<PlannedPlatformSlot> outSlots,
            List<PlannedPlatformSlot> outOptional,
            out int fallbackSlotsCount,
            out string failureReason)
        {
            outSlots.Clear();
            outOptional.Clear();
            fallbackSlotsCount = 0;
            failureReason = string.Empty;

            int score = Mathf.Max(progressionScore, stage != null ? stage.minimumScore : 0);
            float highScoreT = Mathf.Clamp01((score - 10000f) / 190000f) * def.difficultyScaling;
            float stageGeoScale = stage != null && stage.patternSettings != null && stage.patternSettings.overridePatternSettings
                ? stage.patternSettings.geometryScale : 1f;
            var fairness = ctx.breakableFairness;
            bool fairnessOn = fairness != null && fairness.enabled;
            var fairnessTier = fairnessOn ? fairness.GetTierForScore(score) : BreakableFairnessTier.Advanced;

            // Choose subtype for PowerupAssisted and MixedChallenge per sequence instance.
            ClimbPowerup assistedPowerup = ChooseAssistedPowerup(ctx, stage, rng);
            int mixedFlavor = rng.Next(0, 3); // 0=Precision+Breakable, 1=Moving+Static, 2=Combat+Breakable

            PlannedPlatformSlot prevPrev = preEntrance;
            PlannedPlatformSlot prev = entrance;
            int dir = initialDir;
            int consecutiveBreakables = entrance.kind == PlannedPlatformKind.Breakable ? 1 : 0;
            int consecutiveHazardous = 0;
            int movingCount = 0;
            int lastShooterIndex = -10;
            bool powerupPlaced = false;
            bool forceSafeRecoveryNext = entrance.kind == PlannedPlatformKind.Breakable &&
                fairnessOn && (fairnessTier == BreakableFairnessTier.StrictEarly || consecutiveBreakables >= fairness.GetMaxConsecutiveForTier(fairnessTier));

            for (int i = 0; i < length; i++)
            {
                bool isEntrance = i == 0;
                bool isExit = i == length - 1;
                CustomPatternStep customStep = def.archetype == PatternArchetype.Custom && def.customSteps != null && i < def.customSteps.Count
                    ? def.customSteps[i] : null;

                // 1. Choose requested platform kind.
                PlannedPlatformKind kind = ChooseSlotKind(
                    ctx, def, stage, fairness, fairnessTier, i, length, isEntrance, isExit,
                    consecutiveBreakables, forceSafeRecoveryNext, mixedFlavor, customStep, rng);
                if (prev.kind == PlannedPlatformKind.Breakable && fairnessOn)
                {
                    if (fairnessTier == BreakableFairnessTier.StrictEarly && kind == PlannedPlatformKind.Moving && !fairness.allowEarlyBreakableToMoving)
                        kind = PlannedPlatformKind.Static;
                    if (fairnessTier == BreakableFairnessTier.StrictEarly && fairness.requireEarlyStableContinuation && kind == PlannedPlatformKind.Breakable)
                        kind = PlannedPlatformKind.Static;
                }

                // 2. Choose movement axis if Moving.
                PlatformerMovementAxis axis = ChooseMovementAxis(ctx, def, i, customStep, rng);

                // 3. Determine vertical gap.
                float gap = ChooseSlotGap(ctx, def, stage, fairness, fairnessTier, kind, axis, i, length, prev, stageGeoScale, highScoreT, relax, customStep, rng);

                // 4. Determine branch width.
                float y = prev.position.y + gap;
                float width = ChooseSlotWidth(ctx, def, y, kind, i, length, mixedFlavor, highScoreT, relax, strongRelax, customStep, rng);

                // 5. Choose horizontal position within validated reach & bounds.
                bool enforceTrunk = !ctx.hasEnvironment ? false : (kind != PlannedPlatformKind.Moving || axis == PlatformerMovementAxis.Vertical);
                if (!TryChooseSlotX(
                    ctx, def, fairness, fairnessTier, prevPrev, prev, y, gap, width, kind, axis, i, length, consecutiveBreakables,
                    ref dir, mirrored, enforceTrunk, stageGeoScale, highScoreT, relax, strongRelax, customStep,
                    existingEnvelopes, outSlots, rng, out float chosenX, out string xFail))
                {
                    failureReason = $"Slot {i}: {xFail}";
                    return false;
                }

                Vector2 pos = new Vector2(chosenX, y);

                // 6. Resolve movement spec & swept envelope if Moving.
                MovementSpec moveSpec = default;
                if (kind == PlannedPlatformKind.Moving)
                {
                    // Estimate outgoing gap for Strict lookahead budget.
                    float estNextGap = Mathf.Clamp(gap, ctx.MinimumGenerationGap + 0.35f, ctx.MaximumGenerationGap);
                    Vector2 estNextPos = new Vector2(pos.x, pos.y + estNextGap);
                    float speedMult = def.movementSpeedMultiplier * (1f + highScoreT * 0.2f);
                    float travelMult = relax ? Mathf.Min(1f, def.movementTravelMultiplier * 0.75f) : def.movementTravelMultiplier;
                    if (def.archetype == PatternArchetype.VerticalMovingChallenge && !relax)
                    {
                        travelMult = Mathf.Min(travelMult, 0.24f);
                    }
                    float minMeaningful = (def.archetype == PatternArchetype.HorizontalMovingChallenge || def.archetype == PatternArchetype.VerticalMovingChallenge) && !relax
                        ? 0.45f : 0.15f;

                    bool meaningful = PatternReachability.ResolveMovingSpec(
                        ctx, stage, prev.position, prev.HorizontalHalfTravel, prev.VerticalHalfTravel,
                        pos, width, estNextPos, axis, speedMult, travelMult, minMeaningful, out moveSpec);

                    if (!meaningful)
                    {
                        if (def.minMovingPlatforms > movingCount && !relax)
                        {
                            failureReason = $"Slot {i}: insufficient moving travel room ({moveSpec.actualHalfTravel * 2f:F2}u)";
                            return false;
                        }
                        kind = PlannedPlatformKind.Static;
                        moveSpec = default;
                    }
                    else
                    {
                        movingCount++;
                    }
                }

                Bounds envelope = PatternReachability.ComputeSweptEnvelope(
                    ctx, pos, width, kind, moveSpec.axis, moveSpec.mode, moveSpec.actualHalfTravel);

                // 7. Overlap check against existing live platforms and earlier sequence slots.
                bool fellBackToStatic = false;
                if (ctx.preventPlatformOverlap &&
                    PatternReachability.OverlapsAny(envelope, ctx.minimumMovementClearance, existingEnvelopes, outSlots, null))
                {
                    if (kind == PlannedPlatformKind.Moving)
                    {
                        // Retry as Static on the same validated slot before rejecting.
                        kind = PlannedPlatformKind.Static;
                        moveSpec = default;
                        fellBackToStatic = true;
                        fallbackSlotsCount++;
                        envelope = PatternReachability.ComputeSweptEnvelope(ctx, pos, width, kind, default, default, 0f);
                        if (PatternReachability.OverlapsAny(envelope, ctx.minimumMovementClearance, existingEnvelopes, outSlots, null))
                        {
                            failureReason = $"Slot {i}: swept envelope overlaps nearby platform";
                            return false;
                        }
                    }
                    else
                    {
                        failureReason = $"Slot {i}: envelope overlaps nearby platform";
                        return false;
                    }
                }

                // 8. Build slot and validate transition from prev.
                var slot = new PlannedPlatformSlot
                {
                    slotIndex = startSlotIndex + i,
                    position = pos,
                    branchWidth = width,
                    branchHeight = ctx.branchHeight,
                    kind = kind,
                    movement = moveSpec,
                    sweptEnvelope = envelope,
                    patternId = def.id,
                    patternDisplayName = def.displayName,
                    patternArchetype = def.archetype,
                    patternInstanceId = instanceId,
                    indexInPattern = i,
                    patternLength = length,
                    isOptionalBranch = false,
                    stageMinimumScore = stage != null ? stage.minimumScore : 0,
                    stageName = stage != null ? stage.displayName : "Default",
                    challengeIntensity = def.challengeIntensity,
                    validationStatus = fellBackToStatic ? SlotValidationStatus.FallbackOrdinary : (relax ? SlotValidationStatus.Relaxed : SlotValidationStatus.Valid),
                    preferredEnemyNormalizedX = -1f,
                    enemyChanceOverride = -1f,
                    powerupChanceOverride = -1f,
                    encounterSpacingOverride = def.encounterSpacingOverride
                };

                if (!PatternReachability.IsTransitionValid(ctx, prev, slot, out ReachableInterval interval))
                {
                    failureReason = $"Slot {i}: transition from slot {i - 1} failed reachability";
                    return false;
                }
                slot.landingInterval = interval;

                if (prev.kind == PlannedPlatformKind.Breakable && fairnessOn)
                {
                    var brkCheck = BreakableFairnessValidator.ValidateBreakableTransition(
                        ctx, fairness, fairnessTier, ctx.deathFallDistance, ctx.platformCleanupDistance,
                        prevPrev.kind == PlannedPlatformKind.Static, prevPrev.position, prevPrev.branchWidth,
                        prev.position, prev.branchWidth, consecutiveBreakables,
                        slot.kind, slot.position, slot.branchWidth, slot.HorizontalHalfTravel, slot.VerticalHalfTravel, slot.movement.mode);
                    if (!brkCheck.isFair)
                    {
                        failureReason = $"Slot {i}: breakable fairness ({brkCheck.reason})";
                        return false;
                    }
                }

                // 9. Configure per-slot encounter policy.
                ConfigureSlotEncounter(
                    ctx, def, stage, fairness, fairnessTier, ref slot, isEntrance, isExit, i, length,
                    assistedPowerup, mixedFlavor, customStep, ref consecutiveHazardous, ref lastShooterIndex, ref powerupPlaced, rng);

                outSlots.Add(slot);

                // Update state trackers.
                int effectiveCap = fairnessOn
                    ? Mathf.Min(Mathf.Max(1, def.maxConsecutiveBreakables), fairness.GetMaxConsecutiveForTier(fairnessTier))
                    : Mathf.Max(1, def.maxConsecutiveBreakables);
                if (kind == PlannedPlatformKind.Breakable)
                {
                    consecutiveBreakables++;
                    forceSafeRecoveryNext = consecutiveBreakables >= effectiveCap;
                }
                else
                {
                    consecutiveBreakables = 0;
                    forceSafeRecoveryNext = false;
                }
                prevPrev = prev;
                prev = slot;
            }

            if (def.minMovingPlatforms > 0 && movingCount < Mathf.Min(def.minMovingPlatforms, Mathf.Max(1, length - 2)) && !relax)
            {
                failureReason = $"Moving platform count {movingCount} below minimum";
                return false;
            }

            // 10. Experimental Branching Risk & Reward side route.
            if (def.archetype == PatternArchetype.BranchingRiskReward &&
                ctx.profile != null && ctx.profile.patterns.enableExperimentalBranching &&
                outSlots.Count >= 4)
            {
                TryBuildOptionalBranch(ctx, def, stage, outSlots, startSlotIndex + length, instanceId, existingEnvelopes, rng, outOptional);
            }

            return outSlots.Count == length;
        }

        PlannedPlatformKind ChooseSlotKind(
            PlannerContext ctx,
            PatternDefinition def,
            GameplayStage stage,
            BreakableFairnessSettings fairness,
            BreakableFairnessTier tier,
            int index,
            int length,
            bool isEntrance,
            bool isExit,
            int consecutiveBreakables,
            bool forceSafeRecovery,
            int mixedFlavor,
            CustomPatternStep customStep,
            System.Random rng)
        {
            PlatformTypes allowed = ctx.EffectiveAllowedPlatforms(stage) & def.allowedPlatforms;
            if (allowed == PlatformTypes.None) allowed = ctx.EffectiveAllowedPlatforms(stage);
            if (allowed == PlatformTypes.None) return PlannedPlatformKind.Static;

            bool fairnessOn = fairness != null && fairness.enabled;
            int tierMaxConsec = fairnessOn
                ? Mathf.Min(Mathf.Max(1, def.maxConsecutiveBreakables), fairness.GetMaxConsecutiveForTier(tier))
                : Mathf.Max(1, def.maxConsecutiveBreakables);
            bool exitMustStaySafe = isExit && fairnessOn && tier <= BreakableFairnessTier.Development;
            bool entranceMustStaySafe = isEntrance && forceSafeRecovery;

            bool canStatic = (allowed & PlatformTypes.Static) != 0;
            bool canMoving = (allowed & PlatformTypes.Moving) != 0 && !(entranceMustStaySafe && fairnessOn && tier == BreakableFairnessTier.StrictEarly && !fairness.allowEarlyBreakableToMoving);
            bool canBreakable = (allowed & PlatformTypes.Breakable) != 0 &&
                                !forceSafeRecovery &&
                                !exitMustStaySafe &&
                                !entranceMustStaySafe &&
                                consecutiveBreakables < tierMaxConsec;

            if (customStep != null)
            {
                switch (customStep.platformRequirement)
                {
                    case PatternSlotRequirement.Static:
                    case PatternSlotRequirement.SafeStatic:
                        return canStatic ? PlannedPlatformKind.Static : FallbackKind(canStatic, canMoving, canBreakable);
                    case PatternSlotRequirement.Moving:
                        return canMoving ? PlannedPlatformKind.Moving : FallbackKind(canStatic, canMoving, canBreakable);
                    case PatternSlotRequirement.Breakable:
                        return canBreakable ? PlannedPlatformKind.Breakable : FallbackKind(canStatic, canMoving, canBreakable);
                }
            }

            if ((isEntrance && (def.safeEntrance || entranceMustStaySafe)) || (isExit && (def.safeExit || exitMustStaySafe)))
                if (canStatic) return PlannedPlatformKind.Static;

            switch (def.archetype)
            {
                case PatternArchetype.Recovery:
                case PatternArchetype.ShootingCorridor:
                case PatternArchetype.BranchingRiskReward:
                    return canStatic ? PlannedPlatformKind.Static : FallbackKind(canStatic, canMoving, canBreakable);

                case PatternArchetype.BreakableRush:
                    if (canBreakable && (!isEntrance && !isExit))
                    {
                        // Insert a periodic static recovery platform in longer chains (index 3 in 6-7 length chains).
                        if (length >= 6 && index == length / 2 && canStatic)
                            return PlannedPlatformKind.Static;
                        return PlannedPlatformKind.Breakable;
                    }
                    return canStatic ? PlannedPlatformKind.Static : FallbackKind(canStatic, canMoving, canBreakable);

                case PatternArchetype.HorizontalMovingChallenge:
                case PatternArchetype.VerticalMovingChallenge:
                    if (!isEntrance && !isExit && canMoving)
                        return PlannedPlatformKind.Moving;
                    return canStatic ? PlannedPlatformKind.Static : FallbackKind(canStatic, canMoving, canBreakable);

                case PatternArchetype.PowerupAssisted:
                    if (isEntrance && canStatic) return PlannedPlatformKind.Static;
                    break;

                case PatternArchetype.MixedChallenge:
                    if (mixedFlavor == 0 && !isEntrance && !isExit && canBreakable && (index % 2 == 1))
                        return PlannedPlatformKind.Breakable;
                    if (mixedFlavor == 1 && !isEntrance && !isExit && canMoving && (index % 2 == 1))
                        return PlannedPlatformKind.Moving;
                    if (mixedFlavor == 2 && !isEntrance && !isExit && canBreakable && index == 2)
                        return PlannedPlatformKind.Breakable;
                    break;
            }

            // Weighted fallback using stage weights * pattern bias.
            Vector3 sw = stage != null ? stage.Platforms(ctx.profile) : new Vector3(55f, 20f, 25f);
            float wStatic = canStatic ? Mathf.Max(0f, sw.x) * Mathf.Max(0f, def.platformWeightBias.x) : 0f;
            float wMoving = canMoving ? Mathf.Max(0f, sw.y) * Mathf.Max(0f, def.platformWeightBias.y) : 0f;
            float wBreak = canBreakable ? Mathf.Max(0f, sw.z) * Mathf.Max(0f, def.platformWeightBias.z) : 0f;
            float total = wStatic + wMoving + wBreak;
            if (total <= 0f) return FallbackKind(canStatic, canMoving, canBreakable);
            double roll = rng.NextDouble() * total;
            if (roll < wStatic) return PlannedPlatformKind.Static;
            return roll < wStatic + wMoving ? PlannedPlatformKind.Moving : PlannedPlatformKind.Breakable;
        }

        static PlannedPlatformKind FallbackKind(bool canStatic, bool canMoving, bool canBreakable)
        {
            if (canStatic) return PlannedPlatformKind.Static;
            if (canBreakable) return PlannedPlatformKind.Breakable;
            if (canMoving) return PlannedPlatformKind.Moving;
            return PlannedPlatformKind.Static;
        }

        static PlatformerMovementAxis ChooseMovementAxis(
            PlannerContext ctx,
            PatternDefinition def,
            int index,
            CustomPatternStep customStep,
            System.Random rng)
        {
            var pref = customStep != null && customStep.movementAxis != PatternAxisPreference.StageDefault
                ? customStep.movementAxis : def.movementAxisPreference;
            switch (pref)
            {
                case PatternAxisPreference.Horizontal: return PlatformerMovementAxis.Horizontal;
                case PatternAxisPreference.Vertical: return PlatformerMovementAxis.Vertical;
                case PatternAxisPreference.Alternating:
                    return (index % 2 == 0) ? PlatformerMovementAxis.Horizontal : PlatformerMovementAxis.Vertical;
                default:
                    return rng.NextDouble() < ctx.horizontalMovementChance
                        ? PlatformerMovementAxis.Horizontal : PlatformerMovementAxis.Vertical;
            }
        }

        float ChooseSlotGap(
            PlannerContext ctx,
            PatternDefinition def,
            GameplayStage stage,
            BreakableFairnessSettings fairness,
            BreakableFairnessTier tier,
            PlannedPlatformKind kind,
            PlatformerMovementAxis axis,
            int index,
            int length,
            in PlannedPlatformSlot prev,
            float stageGeoScale,
            float highScoreT,
            bool relax,
            CustomPatternStep customStep,
            System.Random rng)
        {
            Vector2 stageGaps = ctx.GetStageGapRange(stage);
            float minSafe = ctx.MinimumGenerationGap + (prev.kind == PlannedPlatformKind.Moving && prev.movement.axis == PlatformerMovementAxis.Vertical
                ? prev.VerticalHalfTravel + ctx.minimumMovementClearance : 0f);
            float maxSafe = ctx.MaximumGenerationGap - (prev.kind == PlannedPlatformKind.Moving && prev.movement.axis == PlatformerMovementAxis.Vertical
                ? prev.VerticalHalfTravel : 0f);
            if (prev.kind == PlannedPlatformKind.Breakable && fairness != null && fairness.enabled)
            {
                float vertRes = tier == BreakableFairnessTier.StrictEarly ? fairness.earlyVerticalReachReserve
                    : tier == BreakableFairnessTier.Development ? fairness.earlyVerticalReachReserve * 0.55f
                    : tier == BreakableFairnessTier.Challenge ? fairness.earlyVerticalReachReserve * 0.30f : 0f;
                maxSafe = Mathf.Min(maxSafe, ctx.MaximumGenerationGap * (1f - vertRes));
            }
            maxSafe = Mathf.Max(minSafe, maxSafe);

            if (customStep != null)
            {
                float j = (float)(rng.NextDouble() * 2.0 - 1.0) * customStep.verticalJitter;
                return Mathf.Clamp(customStep.relativeVerticalOffset + j, minSafe, maxSafe);
            }

            float lo, hi;
            if (def.useVerticalSpacingOverride)
            {
                lo = Mathf.Min(def.verticalSpacingOverride.x, def.verticalSpacingOverride.y);
                hi = Mathf.Max(def.verticalSpacingOverride.x, def.verticalSpacingOverride.y);
            }
            else
            {
                float mLo = Mathf.Min(def.verticalSpacingMultiplier.x, def.verticalSpacingMultiplier.y);
                float mHi = Mathf.Max(def.verticalSpacingMultiplier.x, def.verticalSpacingMultiplier.y);
                // Recovery gently tightens at very high scores; challenging patterns open slightly.
                if (def.archetype == PatternArchetype.Recovery)
                {
                    mLo = Mathf.Lerp(mLo, 0.96f, highScoreT);
                    mHi = Mathf.Lerp(mHi, 1.02f, highScoreT);
                }
                else
                {
                    mLo *= Mathf.Lerp(1f, stageGeoScale, 0.35f);
                    mHi *= Mathf.Lerp(1f, stageGeoScale, 0.35f);
                }
                lo = stageGaps.x * mLo;
                hi = stageGaps.y * mHi;
            }

            if (kind == PlannedPlatformKind.Moving && axis == PlatformerMovementAxis.Vertical)
            {
                // Center vertical mover gaps so both incoming & outgoing travel envelopes have maximum room.
                float mid = Mathf.Clamp((minSafe + maxSafe) * 0.54f, minSafe + 0.35f, maxSafe - 0.1f);
                lo = Mathf.Max(lo, mid * 0.88f);
                hi = Mathf.Max(lo, Mathf.Min(maxSafe, mid * 1.12f));
                if (prev.kind == PlannedPlatformKind.Moving && prev.movement.axis == PlatformerMovementAxis.Vertical)
                {
                    lo = Mathf.Max(lo, Mathf.Min(maxSafe, minSafe + 0.55f));
                    hi = Mathf.Max(lo, maxSafe);
                }
            }
            else if (def.archetype == PatternArchetype.Zigzag)
            {
                // Ensure enough airtime for full steering reversals.
                float ideal = Mathf.Clamp(ctx.GapForHorizontalOffset(ctx.minimumHorizontalOffset * 0.9f), minSafe, maxSafe);
                hi = Mathf.Min(hi, Mathf.Max(lo, ideal));
            }

            if (relax)
            {
                lo = Mathf.Lerp(lo, stageGaps.x, 0.5f);
                hi = Mathf.Lerp(hi, stageGaps.y, 0.5f);
            }

            lo = Mathf.Clamp(lo, minSafe, maxSafe);
            hi = Mathf.Clamp(Mathf.Max(lo, hi), lo, maxSafe);
            float jitterScale = Mathf.Clamp01(0.2f + def.geometricJitter * 0.8f);
            float gapT = Mathf.Lerp(0.5f, (float)rng.NextDouble(), jitterScale);
            return Mathf.Lerp(lo, hi, gapT);
        }

        float ChooseSlotWidth(
            PlannerContext ctx,
            PatternDefinition def,
            float y,
            PlannedPlatformKind kind,
            int index,
            int length,
            int mixedFlavor,
            float highScoreT,
            bool relax,
            bool strongRelax,
            CustomPatternStep customStep,
            System.Random rng)
        {
            float baseWidth = ctx.WidthAt(y);
            float minSafeFloor = Mathf.Max(def.minBranchWidth, ctx.playerWidth + 0.55f);
            float maxCeil = Mathf.Min(def.maxBranchWidth, ctx.horizontalLimit * 1.6f);

            if (customStep != null)
                return Mathf.Clamp(baseWidth * customStep.widthMultiplier, minSafeFloor, maxCeil);

            float requested;
            if (def.useBranchWidthOverride)
            {
                float lo = Mathf.Min(def.branchWidthOverride.x, def.branchWidthOverride.y);
                float hi = Mathf.Max(def.branchWidthOverride.x, def.branchWidthOverride.y);
                requested = Mathf.Lerp(lo, hi, (float)rng.NextDouble());
            }
            else
            {
                float mLo = Mathf.Min(def.branchWidthMultiplier.x, def.branchWidthMultiplier.y);
                float mHi = Mathf.Max(def.branchWidthMultiplier.x, def.branchWidthMultiplier.y);
                if (def.archetype == PatternArchetype.Recovery)
                {
                    mLo = Mathf.Lerp(mLo, 1.03f, highScoreT);
                    mHi = Mathf.Lerp(mHi, 1.10f, highScoreT);
                }
                else if (def.archetype == PatternArchetype.MixedChallenge && mixedFlavor == 0 && index > 0 && index < length - 1)
                {
                    mLo = 0.72f;
                    mHi = 0.86f;
                }
                requested = baseWidth * Mathf.Lerp(mLo, mHi, (float)rng.NextDouble());
            }

            if (relax) requested = Mathf.Lerp(requested, baseWidth, strongRelax ? 0.8f : 0.45f);
            return Mathf.Clamp(requested, minSafeFloor, Mathf.Max(minSafeFloor, maxCeil));
        }

        bool TryChooseSlotX(
            PlannerContext ctx,
            PatternDefinition def,
            BreakableFairnessSettings fairness,
            BreakableFairnessTier tier,
            in PlannedPlatformSlot prevPrev,
            in PlannedPlatformSlot prev,
            float y,
            float gap,
            float width,
            PlannedPlatformKind kind,
            PlatformerMovementAxis axis,
            int index,
            int length,
            int consecutiveBreakables,
            ref int dir,
            bool mirrored,
            bool enforceTrunk,
            float stageGeoScale,
            float highScoreT,
            bool relax,
            bool strongRelax,
            CustomPatternStep customStep,
            IReadOnlyList<Bounds> existingEnvelopes,
            List<PlannedPlatformSlot> priorSlots,
            System.Random rng,
            out float chosenX,
            out string failReason)
        {
            chosenX = prev.position.x;
            failReason = string.Empty;

            Vector2 bounds = ctx.GetValidHorizontalBounds(y, width, enforceTrunk);
            float minX = bounds.x;
            float maxX = bounds.y;
            if (minX > maxX)
            {
                failReason = "No valid horizontal bounds";
                return false;
            }

            float dy = y - prev.position.y + prev.VerticalHalfTravel;
            float reach = ctx.HorizontalReach(dy) + ctx.LandingReachAllowance(width) - prev.HorizontalHalfTravel;
            reach = Mathf.Min(reach, Mathf.Max(ctx.maximumHorizontalStep, ctx.HorizontalReach(dy)) * 1.15f);
            if (reach < 0.05f) reach = 0.05f;
            bool afterBreakable = prev.kind == PlannedPlatformKind.Breakable && fairness != null && fairness.enabled;
            if (afterBreakable && tier == BreakableFairnessTier.StrictEarly)
            {
                float maxEarlyReach = ctx.HorizontalReach(dy) * (1f - fairness.earlyHorizontalReachReserve) +
                    Mathf.Max(0f, width * 0.5f - ctx.playerWidth * 0.5f - 0.10f);
                reach = Mathf.Min(reach, Mathf.Max(0.15f, maxEarlyReach));
            }

            // Compute desired horizontal offset bounds for this archetype.
            float desiredMinOff, desiredMaxOff;
            bool forceDirection = false;
            bool useColumnBand = false;
            float columnCenter = 0f;

            if (customStep != null)
            {
                float signedOffset = mirrored ? -customStep.relativeHorizontalOffset : customStep.relativeHorizontalOffset;
                dir = signedOffset >= 0f ? 1 : -1;
                float j = customStep.horizontalJitter;
                desiredMinOff = Mathf.Max(0f, Mathf.Abs(signedOffset) - j);
                desiredMaxOff = Mathf.Min(reach, Mathf.Abs(signedOffset) + j);
                forceDirection = true;
            }
            else
            {
                float mLo = Mathf.Min(def.horizontalOffsetMultiplier.x, def.horizontalOffsetMultiplier.y);
                float mHi = Mathf.Max(def.horizontalOffsetMultiplier.x, def.horizontalOffsetMultiplier.y);
                if (def.useHorizontalOffsetOverride)
                {
                    desiredMinOff = Mathf.Min(def.horizontalOffsetOverride.x, def.horizontalOffsetOverride.y);
                    desiredMaxOff = Mathf.Max(def.horizontalOffsetOverride.x, def.horizontalOffsetOverride.y);
                }
                else
                {
                    float baseStep = Mathf.Min(ctx.maximumHorizontalStep, ctx.HorizontalReach(gap));
                    float baseMin = Mathf.Min(ctx.minimumHorizontalOffset, baseStep);
                    desiredMinOff = baseMin * mLo * Mathf.Lerp(1f, stageGeoScale, 0.35f);
                    desiredMaxOff = baseStep * mHi * (1f + highScoreT * 0.1f) * Mathf.Lerp(1f, stageGeoScale, 0.35f);
                }

                switch (def.archetype)
                {
                    case PatternArchetype.Staircase:
                        forceDirection = false; // Reverses cleanly if trunk/screen edge blocks continuation.
                        desiredMinOff = Mathf.Max(desiredMinOff, 1.0f);
                        break;
                    case PatternArchetype.Zigzag:
                        if (index > 0) dir = -dir;
                        forceDirection = false;
                        desiredMinOff = Mathf.Max(desiredMinOff, 1.35f);
                        break;
                    case PatternArchetype.VerticalLadder:
                        useColumnBand = true;
                        columnCenter = ctx.hasEnvironment && ctx.trunk != null ? ctx.trunk.GetTrunkCenterX(y) : 0f;
                        if (index > 0) dir = -dir;
                        desiredMinOff = 0.30f;
                        desiredMaxOff = 0.95f;
                        break;
                    case PatternArchetype.PrecisionClimb:
                        desiredMinOff = Mathf.Max(desiredMinOff, 1.15f);
                        if (index > 0 && rng.NextDouble() > def.directionPersistence) dir = -dir;
                        break;
                    case PatternArchetype.HorizontalMovingChallenge:
                        desiredMinOff = 0.35f;
                        desiredMaxOff = Mathf.Min(desiredMaxOff, 1.85f);
                        break;
                    default:
                        if (def.alternateDirection && index > 0) dir = -dir;
                        else if (index > 0 && rng.NextDouble() > def.directionPersistence) dir = -dir;
                        break;
                }
            }

            if (relax)
            {
                desiredMinOff = strongRelax ? 0f : desiredMinOff * 0.45f;
                desiredMaxOff = Mathf.Max(desiredMaxOff, reach * 0.95f);
            }

            desiredMaxOff = Mathf.Clamp(desiredMaxOff, 0.1f, reach);
            desiredMinOff = Mathf.Clamp(desiredMinOff, 0f, desiredMaxOff);

            float period = ctx.horizontalLimit * 2f;
            int copies = (ctx.screenWrapping && !(afterBreakable && tier == BreakableFairnessTier.StrictEarly)) ? 1 : 0;

            // Try preferred direction & requested offset first, then relax side and offset.
            for (int relaxPass = 0; relaxPass < 3; relaxPass++)
            {
                float loOff = relaxPass == 0 ? desiredMinOff : relaxPass == 1 ? desiredMinOff * 0.4f : 0f;
                float hiOff = relaxPass == 0 ? desiredMaxOff : reach;
                int sideLimit = (forceDirection && relaxPass == 0) ? 1 : 2;

                for (int side = 0; side < sideLimit; side++)
                {
                    int tryDir = side == 0 ? dir : -dir;
                    float a = prev.position.x + tryDir * loOff;
                    float b = prev.position.x + tryDir * hiOff;
                    float lower = Mathf.Min(a, b);
                    float upper = Mathf.Max(a, b);

                    xCandidatePool.Clear();
                    for (int image = -copies; image <= copies; image++)
                    {
                        float lo = Mathf.Max(lower, minX + image * period);
                        float hi = Mathf.Min(upper, maxX + image * period);
                        if (useColumnBand)
                        {
                            float bandLo = columnCenter - 1.35f + image * period;
                            float bandHi = columnCenter + 1.35f + image * period;
                            float clampedLo = Mathf.Max(lo, bandLo);
                            float clampedHi = Mathf.Min(hi, bandHi);
                            if (clampedLo <= clampedHi) { lo = clampedLo; hi = clampedHi; }
                        }
                        if (lo > hi) continue;

                        // Sample up to 3 candidate positions inside [lo, hi] to find an overlap-free X.
                        float jitterScale = Mathf.Clamp01(0.2f + def.geometricJitter * 0.8f);
                        for (int s = 0; s < 3; s++)
                        {
                            float rawT = s == 0
                                ? Mathf.Lerp(0.35f, 0.85f, (float)rng.NextDouble())
                                : (float)rng.NextDouble();
                            float t = Mathf.Lerp(0.6f, rawT, jitterScale);
                            float val = Mathf.Lerp(lo, hi, t) - image * period;
                            val = Mathf.Clamp(val, minX, maxX);
                            xCandidatePool.Add(val);
                        }
                    }

                    for (int c = 0; c < xCandidatePool.Count; c++)
                    {
                        float candX = xCandidatePool[c];
                        if (!PatternReachability.IsHorizontalStepReachable(
                            ctx, prev.position, prev.HorizontalHalfTravel, prev.VerticalHalfTravel,
                            new Vector2(candX, y), width, 0f, 0f))
                            continue;

                        if (ctx.preventPlatformOverlap && kind != PlannedPlatformKind.Moving)
                        {
                            Bounds bnds = PatternReachability.ComputeSweptEnvelope(ctx, new Vector2(candX, y), width, kind, default, default, 0f);
                            if (PatternReachability.OverlapsAny(bnds, ctx.minimumMovementClearance, existingEnvelopes, priorSlots, null))
                                continue;
                        }

                        if (afterBreakable && kind != PlannedPlatformKind.Moving)
                        {
                            var brkRes = BreakableFairnessValidator.ValidateBreakableTransition(
                                ctx, fairness, tier, ctx.deathFallDistance, ctx.platformCleanupDistance,
                                prevPrev.kind == PlannedPlatformKind.Static, prevPrev.position, prevPrev.branchWidth,
                                prev.position, prev.branchWidth, consecutiveBreakables,
                                kind, new Vector2(candX, y), width, 0f, 0f, default);
                            if (!brkRes.isFair) continue;
                        }

                        chosenX = candX;
                        dir = tryDir;
                        return true;
                    }
                }
            }

            failReason = "No reachable non-overlapping horizontal interval";
            return false;
        }

        void ConfigureSlotEncounter(
            PlannerContext ctx,
            PatternDefinition def,
            GameplayStage stage,
            BreakableFairnessSettings fairness,
            BreakableFairnessTier fairnessTier,
            ref PlannedPlatformSlot slot,
            bool isEntrance,
            bool isExit,
            int index,
            int length,
            ClimbPowerup assistedPowerup,
            int mixedFlavor,
            CustomPatternStep customStep,
            ref int consecutiveHazardous,
            ref int lastShooterIndex,
            ref bool powerupPlaced,
            System.Random rng)
        {
            slot.allowEnemy = true;
            slot.allowPowerup = true;
            slot.enemyFreeLandingRequired = false;
            slot.requestedEncounter = PatternEncounterPreference.Default;

            if (slot.position.y < ctx.firstEncounterHeight)
            {
                slot.allowEnemy = false;
                slot.allowPowerup = false;
                return;
            }

            if ((isEntrance && def.enemyFreeEntrance) || (isExit && def.enemyFreeExit))
            {
                slot.allowEnemy = false;
                slot.enemyFreeLandingRequired = true;
            }

            if (customStep != null && customStep.encounterPreference != PatternEncounterPreference.Default)
            {
                ApplyEncounterPreference(ref slot, customStep.encounterPreference, rng);
                EnforceSlotBiomeAndBreakablePolicy(ctx, fairness, fairnessTier, ref slot);
                return;
            }

            // Guarantee requested encounter on PowerupAssisted or guaranteed-encounter patterns.
            if (def.archetype == PatternArchetype.PowerupAssisted && !powerupPlaced)
            {
                PickupTypes allowedPickups = ctx.EffectiveAllowedPickups(stage);
                if (allowedPickups != PickupTypes.None && slot.kind != PlannedPlatformKind.Moving)
                {
                    slot.allowEnemy = false;
                    slot.allowPowerup = true;
                    slot.requestedEncounter = assistedPowerup == ClimbPowerup.Spring ? PatternEncounterPreference.Spring
                        : assistedPowerup == ClimbPowerup.Freeze ? PatternEncounterPreference.Freeze
                        : PatternEncounterPreference.Rocket;
                    powerupPlaced = true;
                    consecutiveHazardous = 0;
                    return;
                }
            }
            else if (def.guaranteeEncounter && !powerupPlaced && index == 0)
            {
                ApplyEncounterPreference(ref slot, def.guaranteedEncounter, rng);
                powerupPlaced = true;
            }

            EnemyTypes allowedEnemies = ctx.EffectiveAllowedEnemies(stage);
            float baseEnemyChance = stage != null ? stage.enemyChance : 0.25f;
            slot.enemyChanceOverride = Mathf.Clamp01(baseEnemyChance * def.enemyChanceMultiplier);

            if (stage != null && ctx.profile != null)
            {
                Vector3 ew = stage.Enemies(ctx.profile);
                slot.enemyWeightsOverride = new Vector3(
                    ew.x * Mathf.Max(0f, def.enemyTypeBias.x),
                    ew.y * Mathf.Max(0f, def.enemyTypeBias.y),
                    ew.z * Mathf.Max(0f, def.enemyTypeBias.z));

                Vector3 pw = stage.Pickups(ctx.profile);
                slot.powerupWeightsOverride = new Vector3(
                    pw.x * Mathf.Max(0f, def.powerupTypeBias.x),
                    pw.y * Mathf.Max(0f, def.powerupTypeBias.y),
                    pw.z * Mathf.Max(0f, def.powerupTypeBias.z));
                slot.powerupChanceOverride = Mathf.Clamp01(stage.pickupChance * def.powerupChanceMultiplier);
            }

            // Archetype-specific encounter orchestration:
            switch (def.archetype)
            {
                case PatternArchetype.Recovery:
                    slot.allowEnemy = !isEntrance && !isExit && rng.NextDouble() < 0.25;
                    slot.enemyChanceOverride = Mathf.Clamp01(baseEnemyChance * 0.25f);
                    break;

                case PatternArchetype.PrecisionClimb:
                    slot.enemyChanceOverride = Mathf.Clamp01(baseEnemyChance * 0.35f);
                    if (slot.branchWidth < ctx.playerWidth + 1.15f)
                        slot.allowEnemy = false;
                    break;

                case PatternArchetype.EnemyGauntlet:
                    if (!isEntrance && !isExit && allowedEnemies != EnemyTypes.None)
                    {
                        bool oddSlot = index % 2 == 1;
                        if (oddSlot && consecutiveHazardous < def.maxConsecutiveHazardous)
                        {
                            slot.enemyChanceOverride = Mathf.Clamp01(Mathf.Max(0.65f, baseEnemyChance * 1.65f));
                            slot.preferredEnemyNormalizedX = Mathf.Lerp(0.12f, 0.88f, (float)rng.NextDouble());
                            if ((allowedEnemies & EnemyTypes.Moving) != 0 && rng.NextDouble() < 0.5)
                                slot.requestedEncounter = PatternEncounterPreference.MovingEnemy;
                            else
                                slot.requestedEncounter = PatternEncounterPreference.AnyEnemy;
                            consecutiveHazardous++;
                        }
                        else
                        {
                            slot.allowEnemy = false;
                            consecutiveHazardous = 0;
                        }
                    }
                    break;

                case PatternArchetype.ShootingCorridor:
                    if (!isEntrance && !isExit && (allowedEnemies & EnemyTypes.Shooting) != 0)
                    {
                        if (index - lastShooterIndex >= 2 && consecutiveHazardous < def.maxConsecutiveHazardous)
                        {
                            slot.requestedEncounter = PatternEncounterPreference.ShootingEnemy;
                            slot.enemyChanceOverride = 0.92f;
                            slot.preferredEnemyNormalizedX = (index % 2 == 0) ? 0.15f : 0.85f;
                            lastShooterIndex = index;
                            consecutiveHazardous++;
                        }
                        else
                        {
                            slot.allowEnemy = false;
                            slot.enemyFreeLandingRequired = true;
                            consecutiveHazardous = 0;
                        }
                    }
                    break;

                case PatternArchetype.MixedChallenge:
                    // Keep mechanics separated across distinct slots: never stack breakable + enemy.
                    if (slot.kind == PlannedPlatformKind.Breakable || slot.branchWidth < ctx.playerWidth + 1.15f)
                    {
                        slot.allowEnemy = false;
                        consecutiveHazardous = 0;
                    }
                    else if (mixedFlavor == 2 && !isEntrance && !isExit && index % 2 == 1)
                    {
                        slot.enemyChanceOverride = Mathf.Clamp01(Mathf.Max(0.55f, baseEnemyChance * 1.35f));
                        consecutiveHazardous++;
                    }
                    break;

                default:
                    if (consecutiveHazardous >= def.maxConsecutiveHazardous)
                    {
                        slot.allowEnemy = false;
                        consecutiveHazardous = 0;
                    }
                    else if (slot.allowEnemy && slot.enemyChanceOverride > 0.35f)
                    {
                        consecutiveHazardous++;
                    }
                    break;
            }

            EnforceSlotBiomeAndBreakablePolicy(ctx, fairness, fairnessTier, ref slot);
        }

        static void EnforceSlotBiomeAndBreakablePolicy(
            PlannerContext ctx,
            BreakableFairnessSettings fairness,
            BreakableFairnessTier tier,
            ref PlannedPlatformSlot slot)
        {
            if (slot.kind == PlannedPlatformKind.Breakable &&
                fairness != null && fairness.enabled &&
                tier == BreakableFairnessTier.StrictEarly &&
                !fairness.allowEarlyBreakableEnemies)
            {
                slot.allowEnemy = false;
                slot.enemyFreeLandingRequired = true;
                if (slot.requestedEncounter == PatternEncounterPreference.AnyEnemy ||
                    slot.requestedEncounter == PatternEncounterPreference.StaticEnemy ||
                    slot.requestedEncounter == PatternEncounterPreference.MovingEnemy ||
                    slot.requestedEncounter == PatternEncounterPreference.ShootingEnemy)
                {
                    slot.requestedEncounter = PatternEncounterPreference.None;
                }
            }

            if (!ctx.allowDiagnosticShooterOverride &&
                !ctx.IsShooterEligibleAt(slot.position.y, out float rampScale))
            {
                float chance = slot.enemyChanceOverride >= 0f ? slot.enemyChanceOverride : 0.25f;
                ctx.biome.ApplyNaturalShooterFilter(slot.position.y, slot.enemyWeightsOverride, chance, out var filteredW, out float filteredC);
                slot.enemyWeightsOverride = filteredW;
                if (slot.enemyChanceOverride >= 0f && slot.enemyWeightsOverride.sqrMagnitude > 0f)
                    slot.enemyChanceOverride = filteredC;

                if (slot.requestedEncounter == PatternEncounterPreference.ShootingEnemy)
                {
                    slot.allowEnemy = false;
                    slot.enemyFreeLandingRequired = true;
                    slot.requestedEncounter = PatternEncounterPreference.None;
                }
            }
            else if (!ctx.allowDiagnosticShooterOverride && slot.enemyWeightsOverride.z > 0f)
            {
                ctx.biome.ApplyNaturalShooterFilter(slot.position.y, slot.enemyWeightsOverride, 1f, out var scaledW, out _);
                slot.enemyWeightsOverride = scaledW;
            }
        }

        static void ApplyEncounterPreference(ref PlannedPlatformSlot slot, PatternEncounterPreference pref, System.Random rng)
        {
            slot.requestedEncounter = pref;
            switch (pref)
            {
                case PatternEncounterPreference.None:
                    slot.allowEnemy = false;
                    slot.allowPowerup = false;
                    slot.enemyFreeLandingRequired = true;
                    break;
                case PatternEncounterPreference.AnyEnemy:
                case PatternEncounterPreference.StaticEnemy:
                case PatternEncounterPreference.MovingEnemy:
                case PatternEncounterPreference.ShootingEnemy:
                    slot.allowEnemy = true;
                    slot.allowPowerup = false;
                    slot.enemyChanceOverride = 1f;
                    slot.preferredEnemyNormalizedX = Mathf.Lerp(0.15f, 0.85f, (float)rng.NextDouble());
                    break;
                case PatternEncounterPreference.AnyPickup:
                case PatternEncounterPreference.Spring:
                case PatternEncounterPreference.Freeze:
                case PatternEncounterPreference.Rocket:
                    slot.allowEnemy = false;
                    slot.allowPowerup = true;
                    slot.powerupChanceOverride = 1f;
                    break;
            }
        }

        static ClimbPowerup ChooseAssistedPowerup(PlannerContext ctx, GameplayStage stage, System.Random rng)
        {
            PickupTypes allowed = ctx.EffectiveAllowedPickups(stage);
            int mask = (int)allowed;
            if ((mask & (int)PickupTypes.Spring) != 0 && ((mask & (int)PickupTypes.Freeze) == 0 || rng.NextDouble() < 0.45))
                return ClimbPowerup.Spring;
            if ((mask & (int)PickupTypes.Freeze) != 0 && ((mask & (int)PickupTypes.Rocket) == 0 || rng.NextDouble() < 0.65))
                return ClimbPowerup.Freeze;
            if ((mask & (int)PickupTypes.Rocket) != 0)
                return ClimbPowerup.Rocket;
            return ClimbPowerup.Spring;
        }

        bool ValidateExitFeasibility(
            PlannerContext ctx,
            GameplayStage stage,
            in PlannedPlatformSlot lastSlot,
            IReadOnlyList<Bounds> existingEnvelopes,
            List<PlannedPlatformSlot> sequenceSlots,
            List<PlannedPlatformSlot> optionalSlots)
        {
            Vector2 gapRange = ctx.GetStageGapRange(stage);
            float exitGap = Mathf.Clamp((gapRange.x + gapRange.y) * 0.5f,
                ctx.MinimumGenerationGap + lastSlot.VerticalHalfTravel,
                ctx.MaximumGenerationGap - lastSlot.VerticalHalfTravel);
            if (exitGap <= ctx.MinimumGenerationGap - 0.05f) return false;

            float exitY = lastSlot.position.y + exitGap;
            float exitWidth = ctx.WidthAt(exitY);
            Vector2 bounds = ctx.GetValidHorizontalBounds(exitY, exitWidth, true);
            if (bounds.x > bounds.y) return false;

            float reach = ctx.HorizontalReach(exitGap - lastSlot.VerticalHalfTravel) + ctx.LandingReachAllowance(exitWidth) - lastSlot.HorizontalHalfTravel;
            if (reach < 0f) return false;

            // Sample 5 horizontal exit points across reachable interval.
            float lo = Mathf.Clamp(lastSlot.position.x - reach, bounds.x, bounds.y);
            float hi = Mathf.Clamp(lastSlot.position.x + reach, bounds.x, bounds.y);
            for (int s = 0; s < 5; s++)
            {
                float x = Mathf.Lerp(lo, hi, s / 4f);
                Bounds exitEnv = PatternReachability.ComputeSweptEnvelope(ctx, new Vector2(x, exitY), exitWidth, PlannedPlatformKind.Static, default, default, 0f);
                if (!ctx.preventPlatformOverlap || !PatternReachability.OverlapsAny(exitEnv, ctx.minimumMovementClearance, existingEnvelopes, sequenceSlots, optionalSlots))
                    return true;
            }
            return false;
        }

        void TryBuildOptionalBranch(
            PlannerContext ctx,
            PatternDefinition def,
            GameplayStage stage,
            List<PlannedPlatformSlot> primarySlots,
            int optionalStartIndex,
            int instanceId,
            IReadOnlyList<Bounds> existingEnvelopes,
            System.Random rng,
            List<PlannedPlatformSlot> outOptional)
        {
            outOptional.Clear();
            var entrance = primarySlots[0];
            var exit = primarySlots[primarySlots.Count - 1];
            float totalSpanY = exit.position.y - entrance.position.y;
            int count = Mathf.Clamp(def.branchingOptionalSlots, 1, 3);
            if (totalSpanY > ctx.MaximumGenerationGap * (count + 1) * 0.95f) return;

            // Choose side opposite to primary midpoint so side route separates horizontally.
            var midPrimary = primarySlots[primarySlots.Count / 2];
            int optDir = midPrimary.position.x >= 0f ? -1 : 1;
            PlannedPlatformSlot prevOpt = entrance;
            float stepY = totalSpanY / (count + 1);
            if (stepY < ctx.MinimumGenerationGap + 0.25f || stepY > ctx.MaximumGenerationGap * 0.92f) return;

            for (int k = 0; k < count; k++)
            {
                float y = entrance.position.y + stepY * (k + 1);
                float width = Mathf.Clamp(ctx.WidthAt(y) * 0.82f, Mathf.Max(1.3f, ctx.playerWidth + 0.55f), ctx.horizontalLimit);
                Vector2 bounds = ctx.GetValidHorizontalBounds(y, width, true);
                float targetX = Mathf.Clamp(optDir * Mathf.Lerp(1.6f, 2.9f, (float)rng.NextDouble()), bounds.x, bounds.y);
                Vector2 pos = new Vector2(targetX, y);
                Bounds env = PatternReachability.ComputeSweptEnvelope(ctx, pos, width, PlannedPlatformKind.Static, default, default, 0f);

                if (PatternReachability.OverlapsAny(env, ctx.minimumMovementClearance + 0.15f, existingEnvelopes, primarySlots, outOptional))
                    return; // Abort optional route silently; primary route stays valid.

                var optSlot = new PlannedPlatformSlot
                {
                    slotIndex = optionalStartIndex + k,
                    position = pos,
                    branchWidth = width,
                    branchHeight = ctx.branchHeight,
                    kind = PlannedPlatformKind.Static,
                    sweptEnvelope = env,
                    patternId = def.id,
                    patternDisplayName = def.displayName,
                    patternArchetype = def.archetype,
                    patternInstanceId = instanceId,
                    indexInPattern = k,
                    patternLength = count,
                    isOptionalBranch = true,
                    stageMinimumScore = stage != null ? stage.minimumScore : 0,
                    stageName = stage != null ? stage.displayName : "Default",
                    challengeIntensity = def.challengeIntensity,
                    allowEnemy = k == 0 && def.branchingRewardPreference == PatternEncounterPreference.AnyEnemy,
                    allowPowerup = k == count - 1,
                    requestedEncounter = k == count - 1 ? def.branchingRewardPreference : PatternEncounterPreference.None,
                    powerupChanceOverride = k == count - 1 ? 1f : 0f,
                    enemyChanceOverride = -1f,
                    preferredEnemyNormalizedX = 0.5f,
                    validationStatus = SlotValidationStatus.Valid
                };

                if (!PatternReachability.IsTransitionValid(ctx, prevOpt, optSlot, out ReachableInterval interval))
                    return;

                optSlot.landingInterval = interval;
                outOptional.Add(optSlot);
                prevOpt = optSlot;
            }

            // Confirm final optional slot can reconnect back to shared primary exit.
            if (!PatternReachability.IsTransitionValid(ctx, prevOpt, exit, out _))
                outOptional.Clear();
        }
    }
}
