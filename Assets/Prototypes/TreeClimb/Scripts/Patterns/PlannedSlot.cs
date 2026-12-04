using System;
using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    public enum PlannedPlatformKind
    {
        Static = 0,
        Moving = 1,
        Breakable = 2
    }

    public enum SlotValidationStatus
    {
        Valid = 0,
        Relaxed = 1,
        FallbackOrdinary = 2,
        Rejected = 3
    }

    [Serializable]
    public struct MovementSpec
    {
        public PlatformerMovementAxis axis;
        public MovingReachability mode;
        public float requestedSpeed;
        public float actualSpeed;
        public float requestedRange;
        public float actualHalfTravel;
        public float pathCenterX;
        public float cycleSeconds;
        public bool timingReachabilityVerified;
        public string timingNote;

        public float HorizontalHalfTravel => axis == PlatformerMovementAxis.Horizontal ? actualHalfTravel : 0f;
        public float VerticalHalfTravel => axis == PlatformerMovementAxis.Vertical ? actualHalfTravel : 0f;
    }

    [Serializable]
    public struct ReachableInterval
    {
        public float minX;
        public float maxX;
        public bool isValid;
        public float Width => isValid ? Mathf.Max(0f, maxX - minX) : 0f;
        public float Center => (minX + maxX) * 0.5f;
    }

    [Serializable]
    public struct PlannedPlatformSlot
    {
        public int slotIndex;
        public Vector2 position;
        public float branchWidth;
        public float branchHeight;
        public PlannedPlatformKind kind;
        public MovementSpec movement;
        public Bounds sweptEnvelope;

        public string patternId;
        public string patternDisplayName;
        public PatternArchetype patternArchetype;
        public int patternInstanceId;
        public int indexInPattern;
        public int patternLength;
        public bool isOptionalBranch;

        public int stageMinimumScore;
        public string stageName;
        public float challengeIntensity;

        public PatternEncounterPreference requestedEncounter;
        public bool allowEnemy;
        public bool allowPowerup;
        public float enemyChanceOverride; // < 0 means use stage default
        public Vector3 enemyWeightsOverride; // zero length means use stage weights
        public float powerupChanceOverride; // < 0 means use stage default
        public Vector3 powerupWeightsOverride;
        public int encounterSpacingOverride;
        public bool enemyFreeLandingRequired;
        public float preferredEnemyNormalizedX; // -1 = unspecified, 0..1 = normalized side/position preference

        public ReachableInterval landingInterval;
        public SlotValidationStatus validationStatus;
        public string validationNote;

        public bool IsPatternSlot => !string.IsNullOrEmpty(patternId);
        public float HalfWidth => branchWidth * 0.5f;
        public float HalfHeight => branchHeight * 0.5f;
        public float HorizontalHalfTravel => kind == PlannedPlatformKind.Moving ? movement.HorizontalHalfTravel : 0f;
        public float VerticalHalfTravel => kind == PlannedPlatformKind.Moving ? movement.VerticalHalfTravel : 0f;
    }

    public sealed class PlannedSequence
    {
        public readonly List<PlannedPlatformSlot> slots = new List<PlannedPlatformSlot>(12);
        public readonly List<PlannedPlatformSlot> optionalBranchSlots = new List<PlannedPlatformSlot>(6);
        public readonly List<string> warnings = new List<string>(8);
        public PatternDefinition source;
        public int instanceId;
        public bool mirrored;
        public int directionSign = 1;
        public bool isRelaxed;
        public bool committed;
        public int retriesUsed;
        public int fallbackSlotsCount;
        public float planningTimeMs;
        public string diagnosticReason;

        public void Clear()
        {
            slots.Clear();
            optionalBranchSlots.Clear();
            warnings.Clear();
            source = null;
            instanceId = 0;
            mirrored = false;
            directionSign = 1;
            isRelaxed = false;
            committed = false;
            retriesUsed = 0;
            fallbackSlotsCount = 0;
            planningTimeMs = 0f;
            diagnosticReason = string.Empty;
        }
    }

    public struct ActiveSlotRecord
    {
        public float minY;
        public float maxY;
        public string patternId;
        public string patternDisplayName;
        public int patternInstanceId;
        public int indexInPattern;
        public int patternLength;
        public float challengeIntensity;
        public bool isOptionalBranch;
    }

    public sealed class PatternTelemetry
    {
        public const int MaxHistoryEntries = 16;
        public readonly List<string> recentPatternIds = new List<string>(MaxHistoryEntries);
        public readonly Dictionary<string, int> countsByPattern = new Dictionary<string, int>(StringComparer.Ordinal);
        public readonly Dictionary<string, int> abortsByPattern = new Dictionary<string, int>(StringComparer.Ordinal);
        public readonly Dictionary<string, int> fallbacksByPattern = new Dictionary<string, int>(StringComparer.Ordinal);

        public int patternPlatformsGenerated;
        public int ordinaryPlatformsGenerated;
        public int optionalBranchPlatformsGenerated;
        public int patternsStarted;
        public int patternsCompleted;
        public int patternsAborted;
        public int patternsRelaxed;
        public int placementRetries;
        public int ordinaryFallbacks;
        public int envelopeRejections;
        public int timingWarnings;
        public int budgetExceededFallbacks;

        public string currentGeneratedPatternId;
        public string currentGeneratedPatternName;
        public int currentGeneratedStep;
        public int currentGeneratedLength;
        public float currentChallengeIntensity;
        public string lastAbortReason;
        public ulong layoutHash = 14695981039346656037UL;

        public int TotalPlatforms => patternPlatformsGenerated + ordinaryPlatformsGenerated;
        public float PatternCoveragePercent => TotalPlatforms > 0 ? (patternPlatformsGenerated * 100f) / TotalPlatforms : 0f;
        public string LayoutSignature => layoutHash.ToString("X16");

        public void Reset()
        {
            recentPatternIds.Clear();
            countsByPattern.Clear();
            abortsByPattern.Clear();
            fallbacksByPattern.Clear();
            patternPlatformsGenerated = 0;
            ordinaryPlatformsGenerated = 0;
            optionalBranchPlatformsGenerated = 0;
            patternsStarted = 0;
            patternsCompleted = 0;
            patternsAborted = 0;
            patternsRelaxed = 0;
            placementRetries = 0;
            ordinaryFallbacks = 0;
            envelopeRejections = 0;
            timingWarnings = 0;
            budgetExceededFallbacks = 0;
            currentGeneratedPatternId = string.Empty;
            currentGeneratedPatternName = string.Empty;
            currentGeneratedStep = 0;
            currentGeneratedLength = 0;
            currentChallengeIntensity = 0f;
            lastAbortReason = string.Empty;
            layoutHash = 14695981039346656037UL;
        }

        public void RecordHistory(string patternId)
        {
            if (string.IsNullOrEmpty(patternId)) return;
            recentPatternIds.Add(patternId);
            if (recentPatternIds.Count > MaxHistoryEntries)
                recentPatternIds.RemoveAt(0);
        }

        public void IncrementPatternCount(string patternId)
        {
            if (string.IsNullOrEmpty(patternId)) return;
            countsByPattern.TryGetValue(patternId, out int c);
            countsByPattern[patternId] = c + 1;
        }

        public void IncrementAbortCount(string patternId)
        {
            if (string.IsNullOrEmpty(patternId)) return;
            abortsByPattern.TryGetValue(patternId, out int c);
            abortsByPattern[patternId] = c + 1;
        }

        public void IncrementFallbackCount(string patternId)
        {
            if (string.IsNullOrEmpty(patternId)) return;
            fallbacksByPattern.TryGetValue(patternId, out int c);
            fallbacksByPattern[patternId] = c + 1;
        }

        public void HashSlot(in PlannedPlatformSlot slot)
        {
            unchecked
            {
                const ulong prime = 1099511628211UL;
                layoutHash ^= (ulong)slot.slotIndex; layoutHash *= prime;
                layoutHash ^= (ulong)Mathf.RoundToInt(slot.position.x * 1000f); layoutHash *= prime;
                layoutHash ^= (ulong)Mathf.RoundToInt(slot.position.y * 1000f); layoutHash *= prime;
                layoutHash ^= (ulong)Mathf.RoundToInt(slot.branchWidth * 1000f); layoutHash *= prime;
                layoutHash ^= (ulong)slot.kind; layoutHash *= prime;
                layoutHash ^= (ulong)(slot.patternId != null ? slot.patternId.GetHashCode() : 0); layoutHash *= prime;
                layoutHash ^= (ulong)Mathf.RoundToInt(slot.movement.actualHalfTravel * 1000f); layoutHash *= prime;
            }
        }
    }
}
