using System;
using UnityEngine;

namespace TreeClimb
{
    public enum BreakableFairnessTier
    {
        StrictEarly = 0,
        Development = 1,
        Challenge = 2,
        Advanced = 3
    }

    [Serializable]
    public sealed class BreakableFairnessSettings
    {
        [HideInInspector] public bool initialized;

        [Tooltip("Enable difficulty-dependent procedural fairness checks on breakable platforms.")]
        public bool enabled = true;

        [Min(0), Tooltip("Strict protection applies below this progression score (Tier A).")]
        public int strictStageEndScore = 20000;

        [Min(0), Tooltip("Development gradual relaxation band ends at this score (Tier B: StrictEnd..DevEnd).")]
        public int developmentStageEndScore = 35000;

        [Min(0), Tooltip("Challenge progression band ends at this score (Tier C: DevEnd..ChallengeEnd; above is Advanced Tier D).")]
        public int challengeStageEndScore = 50000;

        [Range(0.15f, 1.5f), Tooltip("Minimum extra landing width beyond player collider width on early breakable continuations.")]
        public float earlyMinSafeLandingMargin = 0.55f;

        [Range(0.05f, 0.45f), Tooltip("Horizontal reach reserve margin preserved on early breakable continuations.")]
        public float earlyHorizontalReachReserve = 0.25f;

        [Range(0.02f, 0.30f), Tooltip("Vertical jump-height reserve preserved on early breakable continuations.")]
        public float earlyVerticalReachReserve = 0.14f;

        [Range(1, 4), Tooltip("Max consecutive breakable platforms during Strict Early (<= StrictEnd).")]
        public int earlyMaxConsecutiveBreakables = 1;

        [Range(1, 4), Tooltip("Max consecutive breakable platforms during Development (StrictEnd..DevEnd).")]
        public int developmentMaxConsecutiveBreakables = 2;

        [Range(1, 5), Tooltip("Max consecutive breakable platforms during Challenge (DevEnd..ChallengeEnd).")]
        public int challengeMaxConsecutiveBreakables = 2;

        [Range(1, 6), Tooltip("Max consecutive breakable platforms during Advanced (> ChallengeEnd).")]
        public int advancedMaxConsecutiveBreakables = 3;

        [Tooltip("Require a stable non-moving continuation branch after every Strict Early breakable.")]
        public bool requireEarlyStableContinuation = true;

        [Tooltip("Require either a direct bypass or a validated stable recovery branch on Strict Early breakables.")]
        public bool requireEarlyBypassOrRecovery = true;

        [Tooltip("Allow enemy spawns directly on Strict Early breakable platforms.")]
        public bool allowEarlyBreakableEnemies;

        [Tooltip("Allow Strict Early breakables to lead directly onto moving platforms without an intermediate static anchor.")]
        public bool allowEarlyBreakableToMoving;

        [Tooltip("Allow generator to pre-place at most one non-overlapping stable alternative branch when a Strict Early breakable lacks bypass/recovery.")]
        public bool allowNaturalStableAlternative = true;

        [Range(1, 16), Tooltip("Maximum deterministic placement adjustment attempts per breakable candidate before fallback to Static.")]
        public int maxFairnessRetries = 6;

        public void EnsureDefaults()
        {
            if (initialized) return;
            enabled = true;
            strictStageEndScore = 20000;
            developmentStageEndScore = 35000;
            challengeStageEndScore = 50000;
            earlyMinSafeLandingMargin = 0.55f;
            earlyHorizontalReachReserve = 0.25f;
            earlyVerticalReachReserve = 0.14f;
            earlyMaxConsecutiveBreakables = 1;
            developmentMaxConsecutiveBreakables = 2;
            challengeMaxConsecutiveBreakables = 2;
            advancedMaxConsecutiveBreakables = 3;
            requireEarlyStableContinuation = true;
            requireEarlyBypassOrRecovery = true;
            allowEarlyBreakableEnemies = false;
            allowEarlyBreakableToMoving = false;
            allowNaturalStableAlternative = true;
            maxFairnessRetries = 6;
            initialized = true;
        }

        public BreakableFairnessTier GetTierForScore(int score)
        {
            EnsureDefaults();
            if (score < strictStageEndScore) return BreakableFairnessTier.StrictEarly;
            if (score < developmentStageEndScore) return BreakableFairnessTier.Development;
            if (score < challengeStageEndScore) return BreakableFairnessTier.Challenge;
            return BreakableFairnessTier.Advanced;
        }

        public int GetMaxConsecutiveForTier(BreakableFairnessTier tier)
        {
            EnsureDefaults();
            switch (tier)
            {
                case BreakableFairnessTier.StrictEarly: return Mathf.Max(1, earlyMaxConsecutiveBreakables);
                case BreakableFairnessTier.Development: return Mathf.Max(1, developmentMaxConsecutiveBreakables);
                case BreakableFairnessTier.Challenge: return Mathf.Max(1, challengeMaxConsecutiveBreakables);
                default: return Mathf.Max(1, advancedMaxConsecutiveBreakables);
            }
        }
    }

    public static class BreakableFairnessValidator
    {
        public struct ValidationResult
        {
            public bool isFair;
            public bool hasSafeContinuation;
            public bool hasBypassRoute;
            public bool hasRecoveryAnchor;
            public bool requiresAlternative;
            public float landingMargin;
            public float horizontalMargin;
            public float verticalMargin;
            public float recoveryDrop;
            public string reason;
        }

        public static ValidationResult ValidateBreakableTransition(
            PlannerContext ctx,
            BreakableFairnessSettings settings,
            BreakableFairnessTier tier,
            float deathFallDistance,
            float cleanupDistance,
            bool prevIsStableAnchor,
            Vector2 prevPos,
            float prevWidth,
            Vector2 breakablePos,
            float breakableWidth,
            int consecutiveBreakables,
            PlannedPlatformKind nextKind,
            Vector2 nextPos,
            float nextWidth,
            float nextHalfTravelX,
            float nextHalfTravelY,
            MovingReachability nextMoveMode)
        {
            settings?.EnsureDefaults();
            var res = new ValidationResult { isFair = true, reason = "Valid" };
            if (ctx == null || settings == null || !settings.enabled)
                return res;

            int maxConsec = settings.GetMaxConsecutiveForTier(tier);
            if (consecutiveBreakables > maxConsec)
            {
                res.isFair = false;
                res.reason = $"Consecutive breakables ({consecutiveBreakables}) exceeds tier cap ({maxConsec})";
                return res;
            }

            if (tier == BreakableFairnessTier.StrictEarly)
            {
                if (settings.requireEarlyStableContinuation && nextKind == PlannedPlatformKind.Breakable)
                {
                    res.isFair = false;
                    res.reason = "Strict Early requires non-breakable continuation";
                    return res;
                }
                if (!settings.allowEarlyBreakableToMoving && nextKind == PlannedPlatformKind.Moving)
                {
                    res.isFair = false;
                    res.reason = "Strict Early disallows direct breakable-to-moving continuation";
                    return res;
                }
            }
            else if (nextKind == PlannedPlatformKind.Breakable && consecutiveBreakables >= maxConsec)
            {
                res.isFair = false;
                res.reason = $"Continuation breakable would exceed tier consecutive cap ({maxConsec})";
                return res;
            }

            float horizReserve;
            float vertReserve;
            float minLandingStrip;
            bool allowWrapContinuation;

            switch (tier)
            {
                case BreakableFairnessTier.StrictEarly:
                    horizReserve = settings.earlyHorizontalReachReserve;
                    vertReserve = settings.earlyVerticalReachReserve;
                    minLandingStrip = settings.earlyMinSafeLandingMargin;
                    allowWrapContinuation = false;
                    break;
                case BreakableFairnessTier.Development:
                    horizReserve = settings.earlyHorizontalReachReserve * 0.60f;
                    vertReserve = settings.earlyVerticalReachReserve * 0.55f;
                    minLandingStrip = Mathf.Max(0.28f, settings.earlyMinSafeLandingMargin * 0.65f);
                    allowWrapContinuation = true;
                    break;
                case BreakableFairnessTier.Challenge:
                    horizReserve = settings.earlyHorizontalReachReserve * 0.32f;
                    vertReserve = settings.earlyVerticalReachReserve * 0.30f;
                    minLandingStrip = 0.22f;
                    allowWrapContinuation = true;
                    break;
                default:
                    horizReserve = 0.02f;
                    vertReserve = 0f;
                    minLandingStrip = 0.12f;
                    allowWrapContinuation = true;
                    break;
            }

            res.landingMargin = nextWidth - ctx.playerWidth;
            if (res.landingMargin < minLandingStrip - 0.005f)
            {
                res.isFair = false;
                res.reason = $"Landing margin {res.landingMargin:F2}u below tier minimum {minLandingStrip:F2}u";
                return res;
            }

            float dyCont = nextPos.y + nextHalfTravelY - breakablePos.y;
            float maxDy = ctx.MaximumGenerationGap * (1f - vertReserve);
            res.verticalMargin = maxDy - dyCont;
            if (dyCont <= 0.05f || res.verticalMargin < -0.01f)
            {
                res.isFair = false;
                res.reason = $"Vertical continuation {dyCont:F2}u exceeds safe envelope {maxDy:F2}u";
                return res;
            }

            float usableReach = ctx.HorizontalReach(dyCont) * (1f - horizReserve);
            float directDx = Mathf.Abs(nextPos.x - breakablePos.x);
            float wrappedDx = Mathf.Abs(ctx.GetHorizontalDelta(breakablePos.x, nextPos.x));
            float dx = allowWrapContinuation ? wrappedDx : directDx;

            float reachAllowance = tier == BreakableFairnessTier.StrictEarly
                ? Mathf.Max(0f, nextWidth * 0.5f - ctx.playerWidth * 0.5f - 0.10f)
                : ctx.LandingReachAllowance(nextWidth);

            res.horizontalMargin = usableReach + reachAllowance - nextHalfTravelX - dx;

            if (res.horizontalMargin < 0f)
            {
                bool timingOk = false;
                if (tier >= BreakableFairnessTier.Challenge && nextKind == PlannedPlatformKind.Moving && nextMoveMode != MovingReachability.Strict)
                {
                    var fromStub = new PlannedPlatformSlot
                    {
                        position = breakablePos,
                        branchWidth = breakableWidth,
                        branchHeight = ctx.branchHeight,
                        kind = PlannedPlatformKind.Breakable
                    };
                    var toStub = new PlannedPlatformSlot
                    {
                        position = nextPos,
                        branchWidth = nextWidth,
                        branchHeight = ctx.branchHeight,
                        kind = PlannedPlatformKind.Moving,
                        movement = new MovementSpec { axis = nextHalfTravelX > 0f ? PlatformerMovementAxis.Horizontal : PlatformerMovementAxis.Vertical, mode = nextMoveMode, actualHalfTravel = Mathf.Max(nextHalfTravelX, nextHalfTravelY), pathCenterX = nextPos.x }
                    };
                    timingOk = PatternReachability.SampleMovingTransitionTiming(ctx, fromStub, toStub);
                    if (timingOk) res.horizontalMargin = 0.05f;
                }
                if (!timingOk)
                {
                    res.isFair = false;
                    res.reason = $"Horizontal continuation dx={dx:F2}u exceeds reserved reach (margin={res.horizontalMargin:F2}u)";
                    return res;
                }
            }

            res.hasSafeContinuation = true;

            // Bypass & Recovery assessment.
            float recoveryDrop = breakablePos.y - prevPos.y;
            res.recoveryDrop = recoveryDrop;
            float maxRecoveryDrop = Mathf.Min(
                Mathf.Max(3.5f, deathFallDistance * (tier == BreakableFairnessTier.StrictEarly ? 0.48f : 0.68f)),
                Mathf.Max(2.5f, cleanupDistance - 2.5f));

            if (prevIsStableAnchor && nextKind == PlannedPlatformKind.Static)
            {
                float dyBypass = nextPos.y - prevPos.y;
                if (dyBypass > 0.1f && dyBypass <= ctx.MaximumGenerationGap * 0.96f)
                {
                    float dxBypass = tier == BreakableFairnessTier.StrictEarly
                        ? Mathf.Abs(nextPos.x - prevPos.x)
                        : Mathf.Abs(ctx.GetHorizontalDelta(prevPos.x, nextPos.x));
                    float bypassReach = ctx.HorizontalReach(dyBypass) + Mathf.Max(0f, ctx.LandingReachAllowance(nextWidth) - 0.10f);
                    res.hasBypassRoute = dxBypass <= bypassReach;
                }
            }

            if (prevIsStableAnchor && recoveryDrop > 0.1f && recoveryDrop <= maxRecoveryDrop)
            {
                float recDx = tier == BreakableFairnessTier.StrictEarly
                    ? Mathf.Abs(breakablePos.x - prevPos.x)
                    : Mathf.Abs(ctx.GetHorizontalDelta(breakablePos.x, prevPos.x));
                float maxReturnDx = ctx.HorizontalReach(recoveryDrop) * (tier == BreakableFairnessTier.StrictEarly ? 0.85f : 1.05f) + ctx.LandingReachAllowance(prevWidth);
                res.hasRecoveryAnchor = recDx <= maxReturnDx;
            }

            if (tier == BreakableFairnessTier.StrictEarly && settings.requireEarlyBypassOrRecovery)
            {
                if (!res.hasBypassRoute && !res.hasRecoveryAnchor)
                {
                    res.requiresAlternative = true;
                    res.isFair = false;
                    res.reason = "Strict Early breakable lacks both direct bypass and reachable stable recovery";
                    return res;
                }
            }

            return res;
        }
    }
}
