using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace TreeClimb
{
    /// <summary>
    /// ScriptableObject configuration for all TreeClimb gameplay sound assignments,
    /// contextual overrides, persistent loops, voice pool limits, and category mix levels.
    /// </summary>
    [CreateAssetMenu(
        fileName = "NewAudioProfile",
        menuName = "Tree Climb/Audio Profile"
    )]
    public sealed class ClimbAudioProfile : ScriptableObject
    {
        // --- Mixer and Pool Settings ---

        [Header("Mixer & Voice Budget")]
        [Tooltip("Native Unity AudioMixer used for category routing, mixing, and +12 dB positive event gain headroom.")]
        public AudioMixer audioMixer;

        [Range(4, 32), Tooltip("Bounded pool of reusable one-shot AudioSources (mobile friendly).")]
        public int oneShotVoicePoolSize = 16;

        [Tooltip("Category volume, mute, and solo settings persisted with this profile.")]
        public List<ClimbAudioCategoryMix> categoryMixes = new List<ClimbAudioCategoryMix>();

        // --- Gameplay Event Configurations ---

        [Header("Gameplay Audio Events")]
        public List<ClimbAudioEventEntry> events = new List<ClimbAudioEventEntry>();

        [Header("Persistent Loops")]
        public List<ClimbAudioLoopConfig> loops = new List<ClimbAudioLoopConfig>();

        // --- Static Event Ordering ---

        public static readonly ClimbAudioEventId[] AllOneShotEvents =
        {
            ClimbAudioEventId.Land,
            ClimbAudioEventId.PlayerKnockback,
            ClimbAudioEventId.PlayerDeath,
            ClimbAudioEventId.BranchBreak,
            ClimbAudioEventId.Spring,
            ClimbAudioEventId.RocketStart,
            ClimbAudioEventId.RocketEnd,
            ClimbAudioEventId.FreezeStart,
            ClimbAudioEventId.FreezeEnd,
            ClimbAudioEventId.EnemyStomp,
            ClimbAudioEventId.EnemyAnticipation,
            ClimbAudioEventId.ProjectileFired,
            ClimbAudioEventId.DeathImpact,
            ClimbAudioEventId.DeathCauseRevealed,
            ClimbAudioEventId.DeathResultsPresented,
            ClimbAudioEventId.PatternEntered,
            ClimbAudioEventId.PatternCompleted
        };

        public static readonly ClimbAudioEventId[] AllLoopEvents =
        {
            ClimbAudioEventId.RocketLoop,
            ClimbAudioEventId.FreezeLoop
        };

        public static readonly ClimbAudioCategory[] AllMixerCategories =
        {
            ClimbAudioCategory.Master,
            ClimbAudioCategory.SFX,
            ClimbAudioCategory.Player,
            ClimbAudioCategory.Platforms,
            ClimbAudioCategory.Enemies,
            ClimbAudioCategory.Powerups,
            ClimbAudioCategory.DeathAndCinematics,
            ClimbAudioCategory.UI,
            ClimbAudioCategory.Ambience,
            ClimbAudioCategory.Music
        };

        public static readonly ClimbDeathReason[] SupportedDeathReasons =
        {
            ClimbDeathReason.BeeSting,
            ClimbDeathReason.WaspContact,
            ClimbDeathReason.WaspProjectile,
            ClimbDeathReason.LethalCaterpillar,
            ClimbDeathReason.BreakableBranchFall,
            ClimbDeathReason.KnockbackFall,
            ClimbDeathReason.OrdinaryFall
        };


        // --- Runtime Lookup Helpers ---

        public ClimbAudioEventEntry GetEventEntry(ClimbAudioEventId eventId)
        {
            if (events == null)
            {
                return null;
            }

            for (int i = 0; i < events.Count; i++)
            {
                ClimbAudioEventEntry entry = events[i];

                if (entry != null && entry.eventId == eventId)
                {
                    return entry;
                }
            }

            return null;
        }

        public ClimbAudioLoopConfig GetLoopConfig(ClimbAudioEventId loopId)
        {
            if (loops == null)
            {
                return null;
            }

            for (int i = 0; i < loops.Count; i++)
            {
                ClimbAudioLoopConfig config = loops[i];

                if (config != null && config.loopId == loopId)
                {
                    return config;
                }
            }

            return null;
        }

        public ClimbAudioCategoryMix GetCategoryMix(ClimbAudioCategory category)
        {
            if (categoryMixes == null)
            {
                return null;
            }

            for (int i = 0; i < categoryMixes.Count; i++)
            {
                ClimbAudioCategoryMix mix = categoryMixes[i];

                if (mix != null && mix.category == category)
                {
                    return mix;
                }
            }

            return null;
        }

        public void CountAssignmentCoverage(
            out int totalEntries,
            out int assignedEntries,
            out int missingEntries,
            out int disabledEntries)
        {
            totalEntries = 0;
            assignedEntries = 0;
            missingEntries = 0;
            disabledEntries = 0;

            if (events != null)
            {
                for (int i = 0; i < events.Count; i++)
                {
                    ClimbAudioEventEntry entry = events[i];

                    if (entry == null)
                    {
                        continue;
                    }

                    totalEntries++;

                    if (!entry.enabled)
                    {
                        disabledEntries++;
                    }

                    if (entry.HasAnyAssignedClip)
                    {
                        assignedEntries++;
                    }
                    else
                    {
                        missingEntries++;
                    }
                }
            }

            if (loops != null)
            {
                for (int i = 0; i < loops.Count; i++)
                {
                    ClimbAudioLoopConfig loop = loops[i];

                    if (loop == null)
                    {
                        continue;
                    }

                    totalEntries++;

                    if (!loop.enabled)
                    {
                        disabledEntries++;
                    }

                    if (loop.HasValidClip)
                    {
                        assignedEntries++;
                    }
                    else
                    {
                        missingEntries++;
                    }
                }
            }
        }


        // --- Default Population & Validation ---

        void Reset()
        {
            EnsureDefaults();
        }

        void OnValidate()
        {
            oneShotVoicePoolSize = Mathf.Clamp(oneShotVoicePoolSize, 4, 32);
            EnsureDefaults();
        }

        public void EnsureDefaults()
        {
            if (categoryMixes == null)
            {
                categoryMixes = new List<ClimbAudioCategoryMix>();
            }

            if (events == null)
            {
                events = new List<ClimbAudioEventEntry>();
            }

            if (loops == null)
            {
                loops = new List<ClimbAudioLoopConfig>();
            }

            EnsureCategoryMixDefaults();
            EnsureEventEntryDefaults();
            EnsureLoopDefaults();
        }

        public void ResetMixToDefaults()
        {
            if (categoryMixes == null)
            {
                categoryMixes = new List<ClimbAudioCategoryMix>();
            }

            categoryMixes.Clear();
            EnsureCategoryMixDefaults();
        }

        void EnsureCategoryMixDefaults()
        {
            for (int i = 0; i < AllMixerCategories.Length; i++)
            {
                ClimbAudioCategory category = AllMixerCategories[i];
                ClimbAudioCategoryMix existing = GetCategoryMix(category);

                if (existing == null)
                {
                    // Provide 2 dB of master headroom by default for layered simultaneous sounds.
                    float defaultGain = category == ClimbAudioCategory.Master ? -2f : 0f;

                    categoryMixes.Add(new ClimbAudioCategoryMix
                    {
                        category = category,
                        gainDb = defaultGain,
                        muted = false,
                        solo = false
                    });
                }
                else
                {
                    existing.gainDb = Mathf.Clamp(
                        existing.gainDb,
                        ClimbAudioMath.MinMixerGainDb,
                        ClimbAudioMath.MaxMixerGainDb
                    );
                }
            }
        }

        void EnsureEventEntryDefaults()
        {
            for (int i = 0; i < AllOneShotEvents.Length; i++)
            {
                ClimbAudioEventId eventId = AllOneShotEvents[i];
                ClimbAudioEventEntry entry = GetEventEntry(eventId);

                if (entry == null)
                {
                    entry = CreateDefaultEventEntry(eventId);
                    events.Add(entry);
                }

                entry.EnsureDefaultLayer();

                if (string.IsNullOrEmpty(entry.displayName))
                {
                    entry.displayName = ClimbAudioMath.GetDefaultDisplayName(eventId);
                }

                ClampEventEntry(entry);
                EnsureContextDefaults(entry);
            }
        }

        void EnsureLoopDefaults()
        {
            for (int i = 0; i < AllLoopEvents.Length; i++)
            {
                ClimbAudioEventId loopId = AllLoopEvents[i];
                ClimbAudioLoopConfig loop = GetLoopConfig(loopId);

                if (loop == null)
                {
                    loop = CreateDefaultLoopConfig(loopId);
                    loops.Add(loop);
                }

                if (string.IsNullOrEmpty(loop.displayName))
                {
                    loop.displayName = ClimbAudioMath.GetDefaultDisplayName(loopId);
                }

                loop.gainDb = Mathf.Clamp(loop.gainDb, ClimbAudioMath.MinEventGainDb, ClimbAudioMath.MaxEventGainDb);
                loop.pitchSemitones = Mathf.Clamp(
                    loop.pitchSemitones,
                    ClimbAudioMath.MinPitchSemitones,
                    ClimbAudioMath.MaxPitchSemitones
                );
                loop.fadeInSeconds = Mathf.Max(0f, loop.fadeInSeconds);
                loop.fadeOutSeconds = Mathf.Max(0f, loop.fadeOutSeconds);
                loop.stereoPan = Mathf.Clamp(loop.stereoPan, -1f, 1f);
            }
        }

        static ClimbAudioEventEntry CreateDefaultEventEntry(ClimbAudioEventId eventId)
        {
            var entry = new ClimbAudioEventEntry
            {
                eventId = eventId,
                displayName = ClimbAudioMath.GetDefaultDisplayName(eventId),
                enabled = true,
                mute = false,
                category = ClimbAudioMath.GetDefaultCategory(eventId),
                gainDb = 0f,
                pitchSemitones = 0f,
                probability = 1f,
                delaySeconds = 0f,
                minRetriggerInterval = 0f,
                maxSimultaneousVoices = 4,
                priority = 128,
                voiceStealing = ClimbAudioVoiceStealing.StealOldest
            };

            entry.EnsureDefaultLayer();

            switch (eventId)
            {
                case ClimbAudioEventId.Land:
                    entry.minRetriggerInterval = 0.04f;
                    entry.maxSimultaneousVoices = 3;
                    entry.priority = 160;
                    entry.parameterMapping = new ClimbAudioParameterMapping
                    {
                        enabled = true,
                        parameterLabel = "Impact Velocity",
                        unitsLabel = "u/s",
                        inputMin = 0f,
                        inputMax = 25f,
                        responseCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f),
                        affectGain = true,
                        minGainDb = -8f,
                        maxGainDb = 0f,
                        affectPitch = false,
                        minPitchSemitones = -1.5f,
                        maxPitchSemitones = 1.5f
                    };
                    break;

                case ClimbAudioEventId.Spring:
                    entry.priority = 64;
                    entry.maxSimultaneousVoices = 2;
                    break;

                case ClimbAudioEventId.RocketStart:
                case ClimbAudioEventId.RocketEnd:
                case ClimbAudioEventId.FreezeEnd:
                    entry.priority = 64;
                    entry.maxSimultaneousVoices = 2;
                    break;

                case ClimbAudioEventId.FreezeStart:
                    entry.priority = 64;
                    entry.maxSimultaneousVoices = 2;
                    entry.parameterMapping = new ClimbAudioParameterMapping
                    {
                        enabled = false,
                        parameterLabel = "Freeze Radius",
                        unitsLabel = "u",
                        inputMin = 1f,
                        inputMax = 10f,
                        responseCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f),
                        affectGain = true,
                        minGainDb = -4f,
                        maxGainDb = 2f,
                        affectPitch = false,
                        minPitchSemitones = -1f,
                        maxPitchSemitones = 1f
                    };
                    break;

                case ClimbAudioEventId.BranchBreak:
                    entry.priority = 112;
                    entry.maxSimultaneousVoices = 3;
                    entry.minRetriggerInterval = 0.04f;
                    break;

                case ClimbAudioEventId.EnemyStomp:
                    entry.priority = 80;
                    entry.maxSimultaneousVoices = 3;
                    break;

                case ClimbAudioEventId.EnemyAnticipation:
                    entry.priority = 112;
                    entry.maxSimultaneousVoices = 3;
                    entry.minRetriggerInterval = 0.08f;
                    break;

                case ClimbAudioEventId.ProjectileFired:
                    entry.priority = 96;
                    entry.maxSimultaneousVoices = 4;
                    entry.minRetriggerInterval = 0.05f;
                    break;

                case ClimbAudioEventId.PlayerKnockback:
                    entry.priority = 48;
                    entry.maxSimultaneousVoices = 2;
                    break;

                case ClimbAudioEventId.PlayerDeath:
                case ClimbAudioEventId.DeathImpact:
                case ClimbAudioEventId.DeathCauseRevealed:
                case ClimbAudioEventId.DeathResultsPresented:
                    entry.priority = 16;
                    entry.maxSimultaneousVoices = 2;
                    entry.voiceStealing = ClimbAudioVoiceStealing.StealLowestPriority;
                    break;

                case ClimbAudioEventId.PatternEntered:
                    entry.priority = 192;
                    entry.maxSimultaneousVoices = 2;
                    entry.parameterMapping = new ClimbAudioParameterMapping
                    {
                        enabled = false,
                        parameterLabel = "Pattern Intensity",
                        unitsLabel = string.Empty,
                        inputMin = 0f,
                        inputMax = 1f,
                        responseCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f),
                        affectGain = true,
                        minGainDb = -6f,
                        maxGainDb = 0f,
                        affectPitch = false,
                        minPitchSemitones = -1f,
                        maxPitchSemitones = 2f
                    };
                    break;

                case ClimbAudioEventId.PatternCompleted:
                    entry.priority = 192;
                    entry.maxSimultaneousVoices = 2;
                    break;
            }

            EnsureContextDefaults(entry);
            return entry;
        }

        static ClimbAudioLoopConfig CreateDefaultLoopConfig(ClimbAudioEventId loopId)
        {
            bool isRocket = loopId == ClimbAudioEventId.RocketLoop;

            return new ClimbAudioLoopConfig
            {
                loopId = loopId,
                displayName = ClimbAudioMath.GetDefaultDisplayName(loopId),
                enabled = true,
                mute = false,
                category = ClimbAudioCategory.Powerups,
                clip = null,
                gainDb = isRocket ? -2f : -4f,
                pitchSemitones = 0f,
                fadeInSeconds = isRocket ? 0.08f : 0.14f,
                fadeOutSeconds = isRocket ? 0.18f : 0.25f,
                pauseBehavior = ClimbAudioLoopPauseBehavior.FadeOutAndPause,
                restartOnRetrigger = false,
                stereoPan = 0f
            };
        }

        static void EnsureContextDefaults(ClimbAudioEventEntry entry)
        {
            if (entry.contextOverrides == null)
            {
                entry.contextOverrides = new List<ClimbAudioContextOverride>();
            }

            switch (entry.eventId)
            {
                case ClimbAudioEventId.Land:
                    EnsureContextSlot(entry, "BreakableBranch", "Breakable Branch");
                    break;

                case ClimbAudioEventId.EnemyStomp:
                    EnsureContextSlot(entry, PlatformEnemyType.Static.ToString(), "Caterpillar (Static)");
                    EnsureContextSlot(entry, PlatformEnemyType.Moving.ToString(), "Bee (Moving)");
                    EnsureContextSlot(entry, PlatformEnemyType.Shooting.ToString(), "Wasp (Shooting)");
                    break;

                case ClimbAudioEventId.PlayerDeath:
                case ClimbAudioEventId.DeathImpact:
                case ClimbAudioEventId.DeathCauseRevealed:
                case ClimbAudioEventId.DeathResultsPresented:
                    EnsureDeathContextSlots(entry);
                    break;
            }
        }

        static void EnsureDeathContextSlots(ClimbAudioEventEntry entry)
        {
            for (int i = 0; i < SupportedDeathReasons.Length; i++)
            {
                ClimbDeathReason reason = SupportedDeathReasons[i];
                EnsureContextSlot(entry, reason.ToString(), FormatDeathReasonLabel(reason));
            }
        }

        static void EnsureContextSlot(ClimbAudioEventEntry entry, string key, string label)
        {
            ClimbAudioContextOverride existing = entry.FindContextOverride(key);

            if (existing == null)
            {
                var created = new ClimbAudioContextOverride
                {
                    contextKey = key,
                    displayLabel = label,
                    enabled = false
                };

                created.EnsureDefaultLayer();
                entry.contextOverrides.Add(created);
            }
            else
            {
                if (string.IsNullOrEmpty(existing.displayLabel))
                {
                    existing.displayLabel = label;
                }

                existing.EnsureDefaultLayer();
            }
        }

        public static string FormatDeathReasonLabel(ClimbDeathReason reason)
        {
            switch (reason)
            {
                case ClimbDeathReason.BeeSting:
                    return "Bee Sting (Moving Enemy)";
                case ClimbDeathReason.WaspContact:
                    return "Wasp Contact (Shooting Enemy)";
                case ClimbDeathReason.WaspProjectile:
                    return "Wasp Projectile Impact";
                case ClimbDeathReason.LethalCaterpillar:
                    return "Caterpillar (Static Enemy)";
                case ClimbDeathReason.BreakableBranchFall:
                    return "Breakable Branch Fall";
                case ClimbDeathReason.KnockbackFall:
                    return "Knockback Fall";
                case ClimbDeathReason.OrdinaryFall:
                    return "Ordinary Fall";
                default:
                    return reason.ToString();
            }
        }

        static void ClampEventEntry(ClimbAudioEventEntry entry)
        {
            entry.gainDb = Mathf.Clamp(entry.gainDb, ClimbAudioMath.MinEventGainDb, ClimbAudioMath.MaxEventGainDb);
            entry.pitchSemitones = Mathf.Clamp(
                entry.pitchSemitones,
                ClimbAudioMath.MinPitchSemitones,
                ClimbAudioMath.MaxPitchSemitones
            );
            entry.probability = Mathf.Clamp01(entry.probability);
            entry.delaySeconds = Mathf.Max(0f, entry.delaySeconds);
            entry.minRetriggerInterval = Mathf.Max(0f, entry.minRetriggerInterval);
            entry.maxSimultaneousVoices = Mathf.Clamp(entry.maxSimultaneousVoices, 1, 16);
            entry.priority = Mathf.Clamp(entry.priority, 0, 256);
            entry.spatialBlend = Mathf.Clamp01(entry.spatialBlend);
            entry.stereoPan = Mathf.Clamp(entry.stereoPan, -1f, 1f);

            if (entry.randomGainMinDb > entry.randomGainMaxDb)
            {
                float swap = entry.randomGainMinDb;
                entry.randomGainMinDb = entry.randomGainMaxDb;
                entry.randomGainMaxDb = swap;
            }

            if (entry.randomPitchMinSemitones > entry.randomPitchMaxSemitones)
            {
                float swap = entry.randomPitchMinSemitones;
                entry.randomPitchMinSemitones = entry.randomPitchMaxSemitones;
                entry.randomPitchMaxSemitones = swap;
            }
        }
    }
}
