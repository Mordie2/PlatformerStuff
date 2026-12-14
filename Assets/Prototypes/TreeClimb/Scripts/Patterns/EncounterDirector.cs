using System;
using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    /// <summary>
    /// Selects when and which procedural encounter pattern starts based on score pacing,
    /// biome eligibility, recovery cadence, and optional debug/practice overrides.
    /// Uses caller-supplied deterministic PRNG streams and reuses candidate lists to avoid allocations.
    /// </summary>
    public sealed class EncounterDirector
    {
        readonly List<PatternDefinition> eligibleCandidates = new List<PatternDefinition>(16);
        readonly List<float> candidateWeights = new List<float>(16);

        public int OrdinarySinceLastPattern { get; private set; }
        public int ConsecutiveChallengingPatterns { get; private set; }
        public bool RecoveryRequiredNext { get; private set; }
        public string LastPatternId { get; private set; } = string.Empty;
        public PatternDefinition LastPatternDef { get; private set; }
        public float LastEvaluatedStartChance { get; private set; }
        public float LastEvaluatedRecoveryPreference { get; private set; }

        // Optional debug/practice overrides (only mutated by debug tools or tests).
        public bool DisablePatternsOverride { get; set; }
        public bool ForceOrdinaryOverride { get; set; }
        public bool ForceRecoveryNext { get; set; }
        public string ForcedPatternId { get; set; } = string.Empty;
        public bool RepeatForcedPattern { get; set; }
        public bool HasAnyDebugOverride =>
            DisablePatternsOverride || ForceOrdinaryOverride || ForceRecoveryNext || !string.IsNullOrEmpty(ForcedPatternId);

        public void Reset()
        {
            OrdinarySinceLastPattern = 0;
            ConsecutiveChallengingPatterns = 0;
            RecoveryRequiredNext = false;
            LastPatternId = string.Empty;
            LastPatternDef = null;
            LastEvaluatedStartChance = 0f;
            LastEvaluatedRecoveryPreference = 0f;
        }

        public void ClearDebugOverrides()
        {
            DisablePatternsOverride = false;
            ForceOrdinaryOverride = false;
            ForceRecoveryNext = false;
            ForcedPatternId = string.Empty;
            RepeatForcedPattern = false;
        }

        public void OnOrdinaryGenerated()
        {
            OrdinarySinceLastPattern++;
        }

        public void OnPatternCommitted(PatternDefinition def, PatternsTuning tuning, PatternTelemetry telemetry)
        {
            OrdinarySinceLastPattern = 0;
            LastPatternId = def.id;
            LastPatternDef = def;

            if (def.archetype == PatternArchetype.Recovery)
            {
                ConsecutiveChallengingPatterns = 0;
                RecoveryRequiredNext = false;
            }
            else
            {
                if (def.challengeIntensity >= tuning.challengingIntensityThreshold)
                    ConsecutiveChallengingPatterns++;
                else
                    ConsecutiveChallengingPatterns = Mathf.Max(0, ConsecutiveChallengingPatterns - 1);

                RecoveryRequiredNext = def.requiresRecoveryAfter ||
                    ConsecutiveChallengingPatterns >= Mathf.Max(1, tuning.maxConsecutiveChallengingPatterns);
            }

            telemetry?.RecordHistory(def.id);
        }

        public static void GetPacingForScore(
            PatternsTuning tuning,
            GameplayStage stage,
            int score,
            out float startChance,
            out float recoveryPreference)
        {
            bool useStageOverride =
                stage != null &&
                stage.patternSettings != null &&
                stage.patternSettings.overridePatternSettings;

            if (useStageOverride)
            {
                startChance = stage.patternSettings.patternStartChance;
                recoveryPreference = stage.patternSettings.recoveryPreference;
            }
            else if (score < 1000)
            {
                startChance = 0.05f;
                recoveryPreference = 0.90f;
            }
            else if (score < 2500)
            {
                startChance = 0.10f;
                recoveryPreference = 0.75f;
            }
            else if (score < 5000)
            {
                startChance = 0.15f;
                recoveryPreference = 0.70f;
            }
            else if (score < 10000)
            {
                startChance = 0.20f;
                recoveryPreference = 0.55f;
            }
            else if (score < 15000)
            {
                startChance = 0.25f;
                recoveryPreference = 0.50f;
            }
            else if (score < 20000)
            {
                startChance = 0.30f;
                recoveryPreference = 0.45f;
            }
            else if (score < 25000)
            {
                startChance = 0.35f;
                recoveryPreference = 0.38f;
            }
            else if (score < 35000)
            {
                startChance = 0.40f;
                recoveryPreference = 0.34f;
            }
            else if (score < 50000)
            {
                startChance = 0.45f;
                recoveryPreference = 0.26f;
            }
            else
            {
                startChance = 0.50f;
                recoveryPreference = 0.22f;
            }

            float frequencyMultiplier = tuning != null ? tuning.frequencyMultiplier : 1f;
            startChance = Mathf.Clamp01(startChance * Mathf.Max(0f, frequencyMultiplier));
            recoveryPreference = Mathf.Clamp01(recoveryPreference);
        }

        public static bool IsPatternMechanicEligible(
            PlannerContext ctx,
            GameplayStage stage,
            PatternDefinition def,
            out string reason) => IsPatternMechanicEligible(ctx, stage, def, float.PositiveInfinity, out reason);

        public static bool IsPatternMechanicEligible(
            PlannerContext ctx,
            GameplayStage stage,
            PatternDefinition def,
            float expectedWorldY,
            out string reason)
        {
            reason = string.Empty;
            if (def == null) { reason = "Null definition"; return false; }

            PlatformTypes allowedPlatforms = ctx.EffectiveAllowedPlatforms(stage);
            EnemyTypes allowedEnemies = ctx.EffectiveAllowedEnemies(stage);
            PickupTypes allowedPickups = ctx.EffectiveAllowedPickups(stage);

            switch (def.archetype)
            {
                case PatternArchetype.BreakableRush:
                    if ((allowedPlatforms & PlatformTypes.Breakable) == 0)
                    {
                        reason = "Breakable platforms are not unlocked/enabled in this stage";
                        return false;
                    }
                    break;
                case PatternArchetype.HorizontalMovingChallenge:
                case PatternArchetype.VerticalMovingChallenge:
                    if ((allowedPlatforms & PlatformTypes.Moving) == 0)
                    {
                        reason = "Moving platforms are not unlocked/enabled in this stage";
                        return false;
                    }
                    break;
                case PatternArchetype.EnemyGauntlet:
                    if (allowedEnemies == EnemyTypes.None)
                    {
                        reason = "Enemies are not unlocked/enabled in this stage";
                        return false;
                    }
                    break;
                case PatternArchetype.ShootingCorridor:
                    if ((allowedEnemies & EnemyTypes.Shooting) == 0)
                    {
                        reason = "Shooting enemies are not unlocked/enabled in this stage";
                        return false;
                    }
                    if (!float.IsPositiveInfinity(expectedWorldY) && !ctx.IsShootingCorridorEligibleAt(expectedWorldY))
                    {
                        reason = "Shooting Corridor requires Sky biome";
                        return false;
                    }
                    break;
                case PatternArchetype.PowerupAssisted:
                    if (allowedPickups == PickupTypes.None)
                    {
                        reason = "Pickups are not unlocked/enabled in this stage";
                        return false;
                    }
                    break;
                case PatternArchetype.Custom:
                    if (def.customSteps == null || def.customSteps.Count == 0)
                    {
                        reason = "Custom pattern has no sequence steps";
                        return false;
                    }
                    if (!float.IsPositiveInfinity(expectedWorldY) && !ctx.allowDiagnosticShooterOverride)
                    {
                        for (int s = 0; s < def.customSteps.Count; s++)
                        {
                            if (def.customSteps[s] != null &&
                                def.customSteps[s].encounterPreference == PatternEncounterPreference.ShootingEnemy &&
                                !ctx.IsShooterEligibleAt(expectedWorldY, out _))
                            {
                                reason = "Custom pattern requests shooting enemy below Sky biome";
                                return false;
                            }
                        }
                    }
                    break;
            }
            return true;
        }

        public bool IsPatternEligible(
            PlannerContext ctx,
            PatternsTuning tuning,
            GameplayStage stage,
            PatternDefinition def,
            int score,
            PatternTelemetry telemetry,
            bool ignoreCooldown,
            out float effectiveWeight,
            out string reason) => IsPatternEligible(ctx, tuning, stage, def, score, float.PositiveInfinity, telemetry, ignoreCooldown, out effectiveWeight, out reason);

        public bool IsPatternEligible(
            PlannerContext ctx,
            PatternsTuning tuning,
            GameplayStage stage,
            PatternDefinition def,
            int score,
            float expectedWorldY,
            PatternTelemetry telemetry,
            bool ignoreCooldown,
            out float effectiveWeight,
            out string reason)
        {
            effectiveWeight = 0f;
            if (def == null) { reason = "Null"; return false; }
            if (!def.enabled) { reason = "Disabled"; return false; }
            if (def.experimental && !tuning.enableExperimentalBranching) { reason = "Experimental feature off"; return false; }
            if (score < def.minimumScore) { reason = $"Requires score {def.minimumScore}"; return false; }
            if (def.maximumScore > 0 && score > def.maximumScore) { reason = $"Above max score {def.maximumScore}"; return false; }

            if (stage != null && stage.patternSettings != null && stage.patternSettings.overridePatternSettings)
            {
                if ((stage.patternSettings.allowedCategories & def.category) == 0)
                {
                    reason = "Category excluded by stage";
                    return false;
                }
                if (def.challengeIntensity > stage.patternSettings.maxChallengeIntensity + 0.001f &&
                    def.archetype != PatternArchetype.Recovery)
                {
                    reason = "Intensity exceeds stage limit";
                    return false;
                }
            }

            if (!IsPatternMechanicEligible(ctx, stage, def, expectedWorldY, out reason))
                return false;

            if (!ignoreCooldown)
            {
                if (LastPatternDef != null && !LastPatternDef.AllowsSuccessor(def.id))
                {
                    reason = "Disallowed by previous pattern successor list";
                    return false;
                }
                if (!def.AllowsPredecessor(LastPatternId))
                {
                    reason = "Requires specific predecessor pattern";
                    return false;
                }

                if (telemetry != null && def.cooldownPatterns > 0)
                {
                    int recentCount = telemetry.recentPatternIds.Count;
                    int checkBack = Mathf.Min(recentCount, def.cooldownPatterns);
                    for (int i = recentCount - 1; i >= recentCount - checkBack; i--)
                    {
                        if (string.Equals(telemetry.recentPatternIds[i], def.id, StringComparison.Ordinal))
                        {
                            reason = "In cooldown";
                            return false;
                        }
                    }
                }
            }

            float stageMult = stage != null && stage.patternSettings != null
                ? stage.patternSettings.GetWeightMultiplier(def.id) : 1f;
            effectiveWeight = Mathf.Max(0f, def.weight) * stageMult;
            if (effectiveWeight <= 0f)
            {
                reason = "Zero effective weight";
                return false;
            }
            return true;
        }

        public bool TrySelectNextPattern(
            PlannerContext ctx,
            PatternsTuning tuning,
            GameplayStage stage,
            int score,
            float currentY,
            PatternTelemetry telemetry,
            System.Random selectRng,
            out PatternDefinition selected,
            out int targetLength,
            bool skillAssistBoostRecovery = false)
        {
            selected = null;
            targetLength = 0;
            if (ctx == null || tuning == null || !tuning.enabled || selectRng == null)
                return false;

            if (DisablePatternsOverride || ForceOrdinaryOverride)
                return false;

            // Do not start patterns right on top of the starting launch branches.
            if (currentY < ctx.firstEncounterHeight * 0.5f && string.IsNullOrEmpty(ForcedPatternId) && !ForceRecoveryNext)
                return false;

            tuning.EnsureInitialized();
            GetPacingForScore(tuning, stage, score, out float startChance, out float recoveryPref);
            LastEvaluatedStartChance = startChance;
            LastEvaluatedRecoveryPreference = recoveryPref;

            // Debug forced pattern overrides normal chance & cooldowns (while still respecting mechanic safety).
            if (!string.IsNullOrEmpty(ForcedPatternId))
            {
                var forced = tuning.FindById(ForcedPatternId);
                if (!RepeatForcedPattern) ForcedPatternId = string.Empty;
                if (forced != null && IsPatternMechanicEligible(ctx, stage, forced, currentY, out _))
                {
                    selected = forced;
                    targetLength = ComputeTargetLength(tuning, stage, selected, score, selectRng);
                    return true;
                }
            }

            if (ForceRecoveryNext)
            {
                ForceRecoveryNext = false;
                var rec = PickRecoveryPattern(ctx, tuning, stage, score, currentY, telemetry, selectRng);
                if (rec != null)
                {
                    selected = rec;
                    targetLength = ComputeTargetLength(tuning, stage, selected, score, selectRng);
                    return true;
                }
            }

            if (OrdinarySinceLastPattern < Mathf.Max(0, tuning.minimumOrdinaryInterval))
                return false;

            if (selectRng.NextDouble() >= startChance)
                return false;

            // If a challenging streak needs recovery, schedule a recovery pattern (or fall back to ordinary spacing).
            if (RecoveryRequiredNext)
            {
                var rec = PickRecoveryPattern(ctx, tuning, stage, score, currentY, telemetry, selectRng);
                RecoveryRequiredNext = false;
                ConsecutiveChallengingPatterns = 0;
                if (rec != null)
                {
                    selected = rec;
                    targetLength = ComputeTargetLength(tuning, stage, selected, score, selectRng);
                    return true;
                }
                return false;
            }

            eligibleCandidates.Clear();
            candidateWeights.Clear();
            float totalWeight = 0f;

            for (int i = 0; i < tuning.definitions.Count; i++)
            {
                var def = tuning.definitions[i];
                if (!IsPatternEligible(ctx, tuning, stage, def, score, currentY, telemetry, false, out float weight, out _))
                    continue;

                if (def.archetype == PatternArchetype.Recovery)
                {
                    // Recovery probability scales with stage recovery preference and global recovery multiplier.
                    float recScale = Mathf.Lerp(0.35f, 2.2f, recoveryPref) * Mathf.Max(0f, tuning.recoveryFrequencyMultiplier);
                    if (skillAssistBoostRecovery && tuning.enableExperimentalSkillAssist) recScale *= 1.8f;
                    weight *= recScale;
                }
                else if (telemetry != null && tuning.repetitionHistorySize > 0)
                {
                    int recentCount = telemetry.recentPatternIds.Count;
                    int window = Mathf.Min(recentCount, tuning.repetitionHistorySize);
                    for (int h = recentCount - 1; h >= recentCount - window; h--)
                    {
                        if (string.Equals(telemetry.recentPatternIds[h], def.id, StringComparison.Ordinal))
                        {
                            weight *= 0.3f;
                            break;
                        }
                    }
                }

                if (weight <= 0f) continue;
                eligibleCandidates.Add(def);
                candidateWeights.Add(weight);
                totalWeight += weight;
            }

            if (eligibleCandidates.Count == 0 || totalWeight <= 0f)
                return false;

            double roll = selectRng.NextDouble() * totalWeight;
            float accum = 0f;
            for (int i = 0; i < eligibleCandidates.Count; i++)
            {
                accum += candidateWeights[i];
                if (roll <= accum || i == eligibleCandidates.Count - 1)
                {
                    selected = eligibleCandidates[i];
                    break;
                }
            }

            if (selected == null) return false;
            targetLength = ComputeTargetLength(tuning, stage, selected, score, selectRng);
            return true;
        }

        PatternDefinition PickRecoveryPattern(
            PlannerContext ctx,
            PatternsTuning tuning,
            GameplayStage stage,
            int score,
            float currentY,
            PatternTelemetry telemetry,
            System.Random rng)
        {
            eligibleCandidates.Clear();
            candidateWeights.Clear();
            float total = 0f;
            for (int i = 0; i < tuning.definitions.Count; i++)
            {
                var def = tuning.definitions[i];
                if (def == null || def.archetype != PatternArchetype.Recovery) continue;
                if (!IsPatternEligible(ctx, tuning, stage, def, score, currentY, telemetry, true, out float w, out _)) continue;
                eligibleCandidates.Add(def);
                candidateWeights.Add(w);
                total += w;
            }
            if (eligibleCandidates.Count == 0) return null;
            if (eligibleCandidates.Count == 1 || total <= 0f) return eligibleCandidates[0];
            double roll = rng.NextDouble() * total;
            float acc = 0f;
            for (int i = 0; i < eligibleCandidates.Count; i++)
            {
                acc += candidateWeights[i];
                if (roll <= acc) return eligibleCandidates[i];
            }
            return eligibleCandidates[eligibleCandidates.Count - 1];
        }

        static int ComputeTargetLength(
            PatternsTuning tuning,
            GameplayStage stage,
            PatternDefinition def,
            int score,
            System.Random rng)
        {
            if (def.archetype == PatternArchetype.Custom && def.customSteps != null && def.customSteps.Count > 0)
                return def.customSteps.Count;

            int minL = Mathf.Clamp(Mathf.Min(def.minLength, def.maxLength), 2, 12);
            int maxL = Mathf.Clamp(Mathf.Max(def.minLength, def.maxLength), minL, 12);
            int len = rng.Next(minL, maxL + 1);

            if (stage != null && stage.patternSettings != null && stage.patternSettings.overridePatternSettings)
                len = Mathf.RoundToInt(len * stage.patternSettings.lengthScale);

            if (tuning.highScoreMaxExtraLength > 0 && score >= tuning.highScoreLengthBonusStart &&
                def.archetype != PatternArchetype.Recovery)
            {
                float t = Mathf.Clamp01((score - tuning.highScoreLengthBonusStart) / 150000f);
                int bonus = Mathf.RoundToInt(t * tuning.highScoreMaxExtraLength);
                maxL = Mathf.Min(12, maxL + tuning.highScoreMaxExtraLength);
                len += bonus;
            }

            return Mathf.Clamp(len, minL, maxL);
        }
    }
}
