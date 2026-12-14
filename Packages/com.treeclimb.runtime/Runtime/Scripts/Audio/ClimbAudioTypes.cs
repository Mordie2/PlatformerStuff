using System;
using UnityEngine;

namespace TreeClimb
{
    /// <summary>
    /// Canonical identifiers for every configurable gameplay audio event and persistent loop.
    /// Kept independent of Unity AudioSource details so a future FMOD backend can reuse the same mapping.
    /// </summary>
    public enum ClimbAudioEventId
    {
        Land = 0,
        Spring = 1,
        RocketStart = 2,
        RocketEnd = 3,
        FreezeStart = 4,
        FreezeEnd = 5,
        BranchBreak = 6,
        EnemyStomp = 7,
        EnemyAnticipation = 8,
        ProjectileFired = 9,
        PlayerKnockback = 10,
        PlayerDeath = 11,
        DeathImpact = 12,
        DeathCauseRevealed = 13,
        DeathResultsPresented = 14,
        PatternEntered = 15,
        PatternCompleted = 16,
        RocketLoop = 17,
        FreezeLoop = 18
    }

    /// <summary>
    /// Mixer buses exposed by the TreeClimb AudioMixer hierarchy.
    /// </summary>
    public enum ClimbAudioCategory
    {
        Master = 0,
        SFX = 1,
        Player = 2,
        Platforms = 3,
        Enemies = 4,
        Powerups = 5,
        DeathAndCinematics = 6,
        UI = 7,
        Ambience = 8,
        Music = 9
    }

    /// <summary>
    /// Browser grouping categories displayed in the Artist Tools Audio page.
    /// </summary>
    public enum ClimbAudioEventGroup
    {
        Player = 0,
        Platforms = 1,
        Powerups = 2,
        Enemies = 3,
        DeathPresentation = 4,
        ProceduralPatterns = 5
    }

    /// <summary>
    /// Clip selection strategy across variations within a single sound layer.
    /// </summary>
    public enum ClimbAudioSelectionMode
    {
        Random = 0,
        WeightedRandom = 1,
        Sequential = 2
    }

    /// <summary>
    /// Policy used when an event or the bounded voice pool has no free one-shot voice.
    /// </summary>
    public enum ClimbAudioVoiceStealing
    {
        RejectNew = 0,
        StealOldest = 1,
        StealQuietest = 2,
        StealLowestPriority = 3
    }

    /// <summary>
    /// Defines how a persistent loop reacts when gameplay is paused and resumed.
    /// </summary>
    public enum ClimbAudioLoopPauseBehavior
    {
        Pause = 0,
        FadeOutAndPause = 1,
        KeepPlaying = 2
    }

    /// <summary>
    /// Playback decision recorded by the Live Audio Event Monitor.
    /// </summary>
    public enum ClimbAudioPlaybackOutcome
    {
        Played = 0,
        LoopStarted = 1,
        LoopUpdated = 2,
        LoopStopped = 3,
        SkippedNoProfile = 4,
        SkippedEventDisabled = 5,
        SkippedEventMuted = 6,
        SkippedNoClipAssigned = 7,
        SkippedProbability = 8,
        SkippedCooldown = 9,
        SkippedVoiceLimit = 10,
        SkippedDuplicateDeathClip = 11
    }

    /// <summary>
    /// Context payload passed into audio resolution and editor auditioning without raising gameplay events.
    /// </summary>
    public struct ClimbAudioPlayContext
    {
        public Vector2 worldPosition;
        public float impactVelocity;
        public bool isBreakable;
        public PlatformEnemyType enemyType;
        public int stompReward;
        public float freezeRadius;
        public bool hasDeathContext;
        public ClimbDeathContext deathContext;
        public string patternId;
        public PatternArchetype patternArchetype;
        public float patternIntensity;
        public int scoreAtDeath;
        public float maxHeightAtDeath;
    }

    /// <summary>
    /// Bounded diagnostic entry captured by ClimbAudioController when live monitoring is enabled.
    /// </summary>
    public struct ClimbAudioMonitorEntry
    {
        public double timestamp;
        public ClimbAudioEventId eventId;
        public string eventName;
        public string parametersSummary;
        public string resolvedAudioSummary;
        public float appliedGainDb;
        public float appliedPitchSemitones;
        public ClimbAudioPlaybackOutcome outcome;
        public string detail;
        public bool isAudition;
    }

    /// <summary>
    /// Lightweight runtime playback snapshot displayed in Artist Tools during Play Mode.
    /// </summary>
    public struct ClimbAudioRuntimeStats
    {
        public int activeOneShotVoices;
        public int totalVoicePoolSize;
        public bool rocketLoopActive;
        public bool freezeLoopActive;
        public float masterPeakDb;
        public float masterRmsDb;
        public float masterPeakHoldDb;
        public bool masterClipped;
    }

    /// <summary>
    /// Shared audio math, gain headroom, pitch conversion, and metadata helpers.
    /// </summary>
    public static class ClimbAudioMath
    {
        public const float MinEventGainDb = -60f;
        public const float MaxEventGainDb = 12f;
        public const float MinMixerGainDb = -60f;
        public const float MaxMixerGainDb = 6f;
        public const float SilentMixerDb = -80f;

        // Unity AudioSource.volume clamps to [0, 1] (0 dB max). To deliver true +12 dB event gain
        // without silent clamping, AudioSources attenuate by -12 dB while the mixer applies +6 dB
        // makeup on each leaf category and +6 dB makeup on Master (total +12 dB in 32-bit float DSP).
        public const float PositiveHeadroomDb = 12f;
        public const float LeafBusMakeupDb = 6f;
        public const float MasterBusMakeupDb = 6f;

        public const float MinPitchSemitones = -24f;
        public const float MaxPitchSemitones = 24f;
        public const float MinPlaybackPitchRatio = 0.25f;
        public const float MaxPlaybackPitchRatio = 3f;


        // Decibel and pitch conversions

        public static float DecibelsToLinear(float gainDb)
        {
            if (gainDb <= SilentMixerDb)
            {
                return 0f;
            }

            return Mathf.Pow(10f, gainDb / 20f);
        }

        public static float LinearToDecibels(float linear)
        {
            if (linear <= 0.0001f)
            {
                return SilentMixerDb;
            }

            return 20f * Mathf.Log10(linear);
        }

        public static float EventGainDbToSourceVolume(float gainDb, bool mixerProvidesHeadroom)
        {
            float clampedDb = Mathf.Clamp(gainDb, MinEventGainDb, MaxEventGainDb);

            if (mixerProvidesHeadroom)
            {
                float sourceDb = clampedDb - PositiveHeadroomDb;
                return Mathf.Clamp01(DecibelsToLinear(sourceDb));
            }

            return Mathf.Clamp01(DecibelsToLinear(Mathf.Min(0f, clampedDb)));
        }

        public static float SemitonesToPitchRatio(float semitones)
        {
            float clampedSemitones = Mathf.Clamp(semitones, MinPitchSemitones, MaxPitchSemitones);
            float ratio = Mathf.Pow(2f, clampedSemitones / 12f);

            return Mathf.Clamp(ratio, MinPlaybackPitchRatio, MaxPlaybackPitchRatio);
        }

        public static float PitchRatioToSemitones(float pitchRatio)
        {
            if (pitchRatio <= 0.001f)
            {
                return MinPitchSemitones;
            }

            return 12f * Mathf.Log(pitchRatio, 2f);
        }


        // Mixer hierarchy metadata

        public static string GetMixerGroupName(ClimbAudioCategory category)
        {
            switch (category)
            {
                case ClimbAudioCategory.Master:
                    return "Master";
                case ClimbAudioCategory.SFX:
                    return "SFX";
                case ClimbAudioCategory.Player:
                    return "Player";
                case ClimbAudioCategory.Platforms:
                    return "Platforms";
                case ClimbAudioCategory.Enemies:
                    return "Enemies";
                case ClimbAudioCategory.Powerups:
                    return "Powerups";
                case ClimbAudioCategory.DeathAndCinematics:
                    return "Death & Cinematics";
                case ClimbAudioCategory.UI:
                    return "UI";
                case ClimbAudioCategory.Ambience:
                    return "Ambience";
                case ClimbAudioCategory.Music:
                    return "Music";
                default:
                    return "SFX";
            }
        }

        public static string GetExposedVolumeParameter(ClimbAudioCategory category)
        {
            switch (category)
            {
                case ClimbAudioCategory.Master:
                    return "MasterVolume";
                case ClimbAudioCategory.SFX:
                    return "SFXVolume";
                case ClimbAudioCategory.Player:
                    return "PlayerVolume";
                case ClimbAudioCategory.Platforms:
                    return "PlatformsVolume";
                case ClimbAudioCategory.Enemies:
                    return "EnemiesVolume";
                case ClimbAudioCategory.Powerups:
                    return "PowerupsVolume";
                case ClimbAudioCategory.DeathAndCinematics:
                    return "DeathVolume";
                case ClimbAudioCategory.UI:
                    return "UIVolume";
                case ClimbAudioCategory.Ambience:
                    return "AmbienceVolume";
                case ClimbAudioCategory.Music:
                    return "MusicVolume";
                default:
                    return "SFXVolume";
            }
        }

        public static bool IsLeafOutputCategory(ClimbAudioCategory category)
        {
            return category != ClimbAudioCategory.Master && category != ClimbAudioCategory.SFX;
        }

        public static bool IsSfxChildCategory(ClimbAudioCategory category)
        {
            return category == ClimbAudioCategory.Player ||
                category == ClimbAudioCategory.Platforms ||
                category == ClimbAudioCategory.Enemies ||
                category == ClimbAudioCategory.Powerups ||
                category == ClimbAudioCategory.DeathAndCinematics;
        }

        public static float GetMixerMakeupDb(ClimbAudioCategory category)
        {
            if (category == ClimbAudioCategory.Master)
            {
                return MasterBusMakeupDb;
            }

            if (IsLeafOutputCategory(category))
            {
                return LeafBusMakeupDb;
            }

            return 0f;
        }


        // Event metadata helpers

        public static bool IsPersistentLoop(ClimbAudioEventId eventId)
        {
            return eventId == ClimbAudioEventId.RocketLoop || eventId == ClimbAudioEventId.FreezeLoop;
        }

        public static string GetDefaultDisplayName(ClimbAudioEventId eventId)
        {
            switch (eventId)
            {
                case ClimbAudioEventId.Land:
                    return "Landing";
                case ClimbAudioEventId.Spring:
                    return "Spring";
                case ClimbAudioEventId.RocketStart:
                    return "Rocket Start";
                case ClimbAudioEventId.RocketLoop:
                    return "Rocket Loop";
                case ClimbAudioEventId.RocketEnd:
                    return "Rocket End";
                case ClimbAudioEventId.FreezeStart:
                    return "Freeze Start";
                case ClimbAudioEventId.FreezeLoop:
                    return "Freeze Loop";
                case ClimbAudioEventId.FreezeEnd:
                    return "Freeze End";
                case ClimbAudioEventId.BranchBreak:
                    return "Branch Break";
                case ClimbAudioEventId.EnemyStomp:
                    return "Enemy Stomp";
                case ClimbAudioEventId.EnemyAnticipation:
                    return "Enemy Anticipation";
                case ClimbAudioEventId.ProjectileFired:
                    return "Projectile Fired";
                case ClimbAudioEventId.PlayerKnockback:
                    return "Player Knockback";
                case ClimbAudioEventId.PlayerDeath:
                    return "Player Death";
                case ClimbAudioEventId.DeathImpact:
                    return "Death Impact";
                case ClimbAudioEventId.DeathCauseRevealed:
                    return "Cause Revealed";
                case ClimbAudioEventId.DeathResultsPresented:
                    return "Results Presented";
                case ClimbAudioEventId.PatternEntered:
                    return "Pattern Entered";
                case ClimbAudioEventId.PatternCompleted:
                    return "Pattern Completed";
                default:
                    return eventId.ToString();
            }
        }

        public static ClimbAudioEventGroup GetEventGroup(ClimbAudioEventId eventId)
        {
            switch (eventId)
            {
                case ClimbAudioEventId.Land:
                case ClimbAudioEventId.PlayerKnockback:
                case ClimbAudioEventId.PlayerDeath:
                    return ClimbAudioEventGroup.Player;

                case ClimbAudioEventId.BranchBreak:
                    return ClimbAudioEventGroup.Platforms;

                case ClimbAudioEventId.Spring:
                case ClimbAudioEventId.RocketStart:
                case ClimbAudioEventId.RocketLoop:
                case ClimbAudioEventId.RocketEnd:
                case ClimbAudioEventId.FreezeStart:
                case ClimbAudioEventId.FreezeLoop:
                case ClimbAudioEventId.FreezeEnd:
                    return ClimbAudioEventGroup.Powerups;

                case ClimbAudioEventId.EnemyStomp:
                case ClimbAudioEventId.EnemyAnticipation:
                case ClimbAudioEventId.ProjectileFired:
                    return ClimbAudioEventGroup.Enemies;

                case ClimbAudioEventId.DeathImpact:
                case ClimbAudioEventId.DeathCauseRevealed:
                case ClimbAudioEventId.DeathResultsPresented:
                    return ClimbAudioEventGroup.DeathPresentation;

                case ClimbAudioEventId.PatternEntered:
                case ClimbAudioEventId.PatternCompleted:
                    return ClimbAudioEventGroup.ProceduralPatterns;

                default:
                    return ClimbAudioEventGroup.Player;
            }
        }

        public static string GetEventGroupDisplayName(ClimbAudioEventGroup group)
        {
            switch (group)
            {
                case ClimbAudioEventGroup.Player:
                    return "Player";
                case ClimbAudioEventGroup.Platforms:
                    return "Platforms";
                case ClimbAudioEventGroup.Powerups:
                    return "Powerups";
                case ClimbAudioEventGroup.Enemies:
                    return "Enemies";
                case ClimbAudioEventGroup.DeathPresentation:
                    return "Death Presentation";
                case ClimbAudioEventGroup.ProceduralPatterns:
                    return "Procedural Patterns";
                default:
                    return group.ToString();
            }
        }

        public static ClimbAudioCategory GetDefaultCategory(ClimbAudioEventId eventId)
        {
            switch (eventId)
            {
                case ClimbAudioEventId.Land:
                case ClimbAudioEventId.PlayerKnockback:
                    return ClimbAudioCategory.Player;

                case ClimbAudioEventId.BranchBreak:
                case ClimbAudioEventId.PatternEntered:
                case ClimbAudioEventId.PatternCompleted:
                    return ClimbAudioCategory.Platforms;

                case ClimbAudioEventId.Spring:
                case ClimbAudioEventId.RocketStart:
                case ClimbAudioEventId.RocketLoop:
                case ClimbAudioEventId.RocketEnd:
                case ClimbAudioEventId.FreezeStart:
                case ClimbAudioEventId.FreezeLoop:
                case ClimbAudioEventId.FreezeEnd:
                    return ClimbAudioCategory.Powerups;

                case ClimbAudioEventId.EnemyStomp:
                case ClimbAudioEventId.EnemyAnticipation:
                case ClimbAudioEventId.ProjectileFired:
                    return ClimbAudioCategory.Enemies;

                case ClimbAudioEventId.PlayerDeath:
                case ClimbAudioEventId.DeathImpact:
                case ClimbAudioEventId.DeathCauseRevealed:
                case ClimbAudioEventId.DeathResultsPresented:
                    return ClimbAudioCategory.DeathAndCinematics;

                default:
                    return ClimbAudioCategory.SFX;
            }
        }

        public static string GetAudioImportSubfolder(ClimbAudioCategory category)
        {
            switch (category)
            {
                case ClimbAudioCategory.Player:
                    return "SFX/Player";
                case ClimbAudioCategory.Platforms:
                    return "SFX/Platforms";
                case ClimbAudioCategory.Enemies:
                    return "SFX/Enemies";
                case ClimbAudioCategory.Powerups:
                    return "SFX/Powerups";
                case ClimbAudioCategory.DeathAndCinematics:
                    return "SFX/Death";
                case ClimbAudioCategory.UI:
                    return "UI";
                case ClimbAudioCategory.Ambience:
                    return "Ambience";
                case ClimbAudioCategory.Music:
                    return "Music";
                default:
                    return "SFX";
            }
        }

        public static string GetOutcomeLabel(ClimbAudioPlaybackOutcome outcome)
        {
            switch (outcome)
            {
                case ClimbAudioPlaybackOutcome.Played:
                    return "Played";
                case ClimbAudioPlaybackOutcome.LoopStarted:
                    return "Loop Started";
                case ClimbAudioPlaybackOutcome.LoopUpdated:
                    return "Loop Continued";
                case ClimbAudioPlaybackOutcome.LoopStopped:
                    return "Loop Stopped";
                case ClimbAudioPlaybackOutcome.SkippedNoProfile:
                    return "Skipped: No profile";
                case ClimbAudioPlaybackOutcome.SkippedEventDisabled:
                    return "Skipped: Disabled";
                case ClimbAudioPlaybackOutcome.SkippedEventMuted:
                    return "Skipped: Muted";
                case ClimbAudioPlaybackOutcome.SkippedNoClipAssigned:
                    return "Skipped: No clip";
                case ClimbAudioPlaybackOutcome.SkippedProbability:
                    return "Skipped: Probability";
                case ClimbAudioPlaybackOutcome.SkippedCooldown:
                    return "Skipped: Cooldown";
                case ClimbAudioPlaybackOutcome.SkippedVoiceLimit:
                    return "Skipped: Voice limit";
                case ClimbAudioPlaybackOutcome.SkippedDuplicateDeathClip:
                    return "Skipped: Duplicate death clip";
                default:
                    return outcome.ToString();
            }
        }
    }
}
