using System;
using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    /// <summary>
    /// A single selectable AudioClip variation inside a sound layer.
    /// </summary>
    [Serializable]
    public sealed class ClimbAudioClipVariation
    {
        public AudioClip clip;
        [Min(0.01f)] public float weight = 1f;
        [Range(ClimbAudioMath.MinEventGainDb, ClimbAudioMath.MaxEventGainDb)] public float gainOffsetDb;
        [Range(ClimbAudioMath.MinPitchSemitones, ClimbAudioMath.MaxPitchSemitones)] public float pitchOffsetSemitones;
        public bool enabled = true;

        public bool IsValid => enabled && clip != null && weight > 0f;

        public ClimbAudioClipVariation Clone()
        {
            return new ClimbAudioClipVariation
            {
                clip = clip,
                weight = weight,
                gainOffsetDb = gainOffsetDb,
                pitchOffsetSemitones = pitchOffsetSemitones,
                enabled = enabled
            };
        }
    }

    /// <summary>
    /// One simultaneous sound layer inside an audio event.
    /// Variations within a layer choose one alternative clip; multiple layers play together.
    /// </summary>
    [Serializable]
    public sealed class ClimbAudioLayerConfig
    {
        public string layerName = "Main";
        public bool enabled = true;
        public List<ClimbAudioClipVariation> variations = new List<ClimbAudioClipVariation>();
        public ClimbAudioSelectionMode selectionMode = ClimbAudioSelectionMode.WeightedRandom;
        public bool preventImmediateRepeat = true;

        [Range(ClimbAudioMath.MinEventGainDb, ClimbAudioMath.MaxEventGainDb)]
        public float gainDb;
        public float randomGainMinDb;
        public float randomGainMaxDb;

        [Range(ClimbAudioMath.MinPitchSemitones, ClimbAudioMath.MaxPitchSemitones)]
        public float pitchSemitones;
        public float randomPitchMinSemitones;
        public float randomPitchMaxSemitones;

        [Range(0f, 1f)]
        public float probability = 1f;
        [Min(0f)]
        public float delaySeconds;

        public bool HasValidVariation
        {
            get
            {
                if (!enabled || variations == null)
                {
                    return false;
                }

                for (int i = 0; i < variations.Count; i++)
                {
                    if (variations[i] != null && variations[i].IsValid)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public int ValidVariationCount
        {
            get
            {
                if (variations == null)
                {
                    return 0;
                }

                int count = 0;

                for (int i = 0; i < variations.Count; i++)
                {
                    if (variations[i] != null && variations[i].IsValid)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public ClimbAudioLayerConfig Clone()
        {
            var copy = new ClimbAudioLayerConfig
            {
                layerName = layerName,
                enabled = enabled,
                selectionMode = selectionMode,
                preventImmediateRepeat = preventImmediateRepeat,
                gainDb = gainDb,
                randomGainMinDb = randomGainMinDb,
                randomGainMaxDb = randomGainMaxDb,
                pitchSemitones = pitchSemitones,
                randomPitchMinSemitones = randomPitchMinSemitones,
                randomPitchMaxSemitones = randomPitchMaxSemitones,
                probability = probability,
                delaySeconds = delaySeconds
            };

            if (variations != null)
            {
                for (int i = 0; i < variations.Count; i++)
                {
                    if (variations[i] != null)
                    {
                        copy.variations.Add(variations[i].Clone());
                    }
                }
            }

            return copy;
        }
    }

    /// <summary>
    /// Maps a continuous gameplay parameter (such as impact velocity, freeze radius, or pattern intensity)
    /// to gain and optional pitch offsets via an artist-editable response curve.
    /// </summary>
    [Serializable]
    public sealed class ClimbAudioParameterMapping
    {
        public bool enabled;
        public string parameterLabel = "Parameter";
        public string unitsLabel = string.Empty;
        public float inputMin;
        public float inputMax = 1f;
        public AnimationCurve responseCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

        public bool affectGain = true;
        [Range(-36f, 12f)] public float minGainDb = -8f;
        [Range(-36f, 12f)] public float maxGainDb;

        public bool affectPitch;
        [Range(-12f, 12f)] public float minPitchSemitones = -1f;
        [Range(-12f, 12f)] public float maxPitchSemitones = 1f;

        public float EvaluateNormalized(float inputValue)
        {
            float span = inputMax - inputMin;
            float normalizedInput;

            if (span <= 0.0001f)
            {
                normalizedInput = inputValue >= inputMax ? 1f : 0f;
            }
            else
            {
                normalizedInput = Mathf.Clamp01((inputValue - inputMin) / span);
            }

            if (responseCurve == null || responseCurve.length == 0)
            {
                return normalizedInput;
            }

            return Mathf.Clamp01(responseCurve.Evaluate(normalizedInput));
        }

        public void Evaluate(float inputValue, out float gainOffsetDb, out float pitchOffsetSemitones)
        {
            gainOffsetDb = 0f;
            pitchOffsetSemitones = 0f;

            if (!enabled)
            {
                return;
            }

            float curved = EvaluateNormalized(inputValue);

            if (affectGain)
            {
                gainOffsetDb = Mathf.Lerp(minGainDb, maxGainDb, curved);
            }

            if (affectPitch)
            {
                pitchOffsetSemitones = Mathf.Lerp(minPitchSemitones, maxPitchSemitones, curved);
            }
        }

        public ClimbAudioParameterMapping Clone()
        {
            AnimationCurve clonedCurve = responseCurve != null
                ? new AnimationCurve(responseCurve.keys)
                : AnimationCurve.Linear(0f, 0f, 1f, 1f);

            return new ClimbAudioParameterMapping
            {
                enabled = enabled,
                parameterLabel = parameterLabel,
                unitsLabel = unitsLabel,
                inputMin = inputMin,
                inputMax = inputMax,
                responseCurve = clonedCurve,
                affectGain = affectGain,
                minGainDb = minGainDb,
                maxGainDb = maxGainDb,
                affectPitch = affectPitch,
                minPitchSemitones = minPitchSemitones,
                maxPitchSemitones = maxPitchSemitones
            };
        }
    }

    /// <summary>
    /// Contextual sound override for a specific gameplay sub-case (such as breakable branch landing,
    /// a specific enemy type stomp, a specific death cause, or a procedural pattern archetype).
    /// </summary>
    [Serializable]
    public sealed class ClimbAudioContextOverride
    {
        public string contextKey = string.Empty;
        public string displayLabel = string.Empty;
        public bool enabled;
        public List<ClimbAudioLayerConfig> layers = new List<ClimbAudioLayerConfig>();
        [Range(-24f, 12f)] public float gainOffsetDb;
        [Range(-12f, 12f)] public float pitchOffsetSemitones;

        public bool HasValidAudio
        {
            get
            {
                if (!enabled || layers == null)
                {
                    return false;
                }

                for (int i = 0; i < layers.Count; i++)
                {
                    if (layers[i] != null && layers[i].HasValidVariation)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public void EnsureDefaultLayer()
        {
            if (layers == null)
            {
                layers = new List<ClimbAudioLayerConfig>();
            }

            if (layers.Count == 0)
            {
                layers.Add(new ClimbAudioLayerConfig { layerName = "Main" });
            }
        }

        public ClimbAudioContextOverride Clone()
        {
            var copy = new ClimbAudioContextOverride
            {
                contextKey = contextKey,
                displayLabel = displayLabel,
                enabled = enabled,
                gainOffsetDb = gainOffsetDb,
                pitchOffsetSemitones = pitchOffsetSemitones
            };

            if (layers != null)
            {
                for (int i = 0; i < layers.Count; i++)
                {
                    if (layers[i] != null)
                    {
                        copy.layers.Add(layers[i].Clone());
                    }
                }
            }

            return copy;
        }
    }

    /// <summary>
    /// Full sound design and playback configuration for one gameplay event.
    /// </summary>
    [Serializable]
    public sealed class ClimbAudioEventEntry
    {
        public ClimbAudioEventId eventId;
        public string displayName = string.Empty;
        public bool enabled = true;
        public bool mute;
        public ClimbAudioCategory category = ClimbAudioCategory.SFX;

        [Range(ClimbAudioMath.MinEventGainDb, ClimbAudioMath.MaxEventGainDb)]
        public float gainDb;
        public float randomGainMinDb;
        public float randomGainMaxDb;

        [Range(ClimbAudioMath.MinPitchSemitones, ClimbAudioMath.MaxPitchSemitones)]
        public float pitchSemitones;
        public float randomPitchMinSemitones;
        public float randomPitchMaxSemitones;

        [Range(0f, 1f)]
        public float probability = 1f;
        [Min(0f)]
        public float delaySeconds;

        [Min(0f)]
        public float minRetriggerInterval;
        [Range(1, 16)]
        public int maxSimultaneousVoices = 4;
        [Range(0, 256)]
        public int priority = 128;
        public ClimbAudioVoiceStealing voiceStealing = ClimbAudioVoiceStealing.StealOldest;

        public bool spatialize;
        [Range(0f, 1f)]
        public float spatialBlend;
        [Range(-1f, 1f)]
        public float stereoPan;

        public List<ClimbAudioLayerConfig> layers = new List<ClimbAudioLayerConfig>();
        public ClimbAudioParameterMapping parameterMapping = new ClimbAudioParameterMapping();
        public List<ClimbAudioContextOverride> contextOverrides = new List<ClimbAudioContextOverride>();

        public bool HasAnyAssignedClip
        {
            get
            {
                if (layers != null)
                {
                    for (int i = 0; i < layers.Count; i++)
                    {
                        if (layers[i] != null && layers[i].HasValidVariation)
                        {
                            return true;
                        }
                    }
                }

                if (contextOverrides != null)
                {
                    for (int i = 0; i < contextOverrides.Count; i++)
                    {
                        if (contextOverrides[i] != null && contextOverrides[i].HasValidAudio)
                        {
                            return true;
                        }
                    }
                }

                return false;
            }
        }

        public bool IsLayered
        {
            get
            {
                if (layers == null)
                {
                    return false;
                }

                int activeLayers = 0;

                for (int i = 0; i < layers.Count; i++)
                {
                    if (layers[i] != null && layers[i].enabled)
                    {
                        activeLayers++;
                    }
                }

                return activeLayers > 1;
            }
        }

        public int TotalVariationCount
        {
            get
            {
                if (layers == null)
                {
                    return 0;
                }

                int count = 0;

                for (int i = 0; i < layers.Count; i++)
                {
                    if (layers[i] != null)
                    {
                        count += layers[i].ValidVariationCount;
                    }
                }

                return count;
            }
        }

        public void EnsureDefaultLayer()
        {
            if (layers == null)
            {
                layers = new List<ClimbAudioLayerConfig>();
            }

            if (layers.Count == 0)
            {
                layers.Add(new ClimbAudioLayerConfig { layerName = "Main" });
            }
        }

        public ClimbAudioContextOverride FindContextOverride(string key)
        {
            if (contextOverrides == null || string.IsNullOrEmpty(key))
            {
                return null;
            }

            for (int i = 0; i < contextOverrides.Count; i++)
            {
                ClimbAudioContextOverride candidate = contextOverrides[i];

                if (candidate != null && string.Equals(candidate.contextKey, key, StringComparison.Ordinal))
                {
                    return candidate;
                }
            }

            return null;
        }

        public ClimbAudioEventEntry Clone()
        {
            var copy = new ClimbAudioEventEntry
            {
                eventId = eventId,
                displayName = displayName,
                enabled = enabled,
                mute = mute,
                category = category,
                gainDb = gainDb,
                randomGainMinDb = randomGainMinDb,
                randomGainMaxDb = randomGainMaxDb,
                pitchSemitones = pitchSemitones,
                randomPitchMinSemitones = randomPitchMinSemitones,
                randomPitchMaxSemitones = randomPitchMaxSemitones,
                probability = probability,
                delaySeconds = delaySeconds,
                minRetriggerInterval = minRetriggerInterval,
                maxSimultaneousVoices = maxSimultaneousVoices,
                priority = priority,
                voiceStealing = voiceStealing,
                spatialize = spatialize,
                spatialBlend = spatialBlend,
                stereoPan = stereoPan,
                parameterMapping = parameterMapping != null
                    ? parameterMapping.Clone()
                    : new ClimbAudioParameterMapping()
            };

            if (layers != null)
            {
                for (int i = 0; i < layers.Count; i++)
                {
                    if (layers[i] != null)
                    {
                        copy.layers.Add(layers[i].Clone());
                    }
                }
            }

            if (contextOverrides != null)
            {
                for (int i = 0; i < contextOverrides.Count; i++)
                {
                    if (contextOverrides[i] != null)
                    {
                        copy.contextOverrides.Add(contextOverrides[i].Clone());
                    }
                }
            }

            return copy;
        }
    }

    /// <summary>
    /// Configuration for a persistent lifecycle-managed loop (Rocket flight or Freeze ambience).
    /// Owned separately from the pooled one-shot voices.
    /// </summary>
    [Serializable]
    public sealed class ClimbAudioLoopConfig
    {
        public ClimbAudioEventId loopId = ClimbAudioEventId.RocketLoop;
        public string displayName = "Rocket Loop";
        public bool enabled = true;
        public bool mute;
        public ClimbAudioCategory category = ClimbAudioCategory.Powerups;
        public AudioClip clip;

        [Range(ClimbAudioMath.MinEventGainDb, ClimbAudioMath.MaxEventGainDb)]
        public float gainDb = -3f;
        [Range(ClimbAudioMath.MinPitchSemitones, ClimbAudioMath.MaxPitchSemitones)]
        public float pitchSemitones;
        [Min(0f)]
        public float fadeInSeconds = 0.08f;
        [Min(0f)]
        public float fadeOutSeconds = 0.18f;
        public ClimbAudioLoopPauseBehavior pauseBehavior = ClimbAudioLoopPauseBehavior.FadeOutAndPause;
        public bool restartOnRetrigger;
        [Range(-1f, 1f)]
        public float stereoPan;

        public bool HasValidClip => clip != null;

        public ClimbAudioLoopConfig Clone()
        {
            return new ClimbAudioLoopConfig
            {
                loopId = loopId,
                displayName = displayName,
                enabled = enabled,
                mute = mute,
                category = category,
                clip = clip,
                gainDb = gainDb,
                pitchSemitones = pitchSemitones,
                fadeInSeconds = fadeInSeconds,
                fadeOutSeconds = fadeOutSeconds,
                pauseBehavior = pauseBehavior,
                restartOnRetrigger = restartOnRetrigger,
                stereoPan = stereoPan
            };
        }
    }

    /// <summary>
    /// Persistent mixing channel settings stored inside a ClimbAudioProfile.
    /// </summary>
    [Serializable]
    public sealed class ClimbAudioCategoryMix
    {
        public ClimbAudioCategory category;
        [Range(ClimbAudioMath.MinMixerGainDb, ClimbAudioMath.MaxMixerGainDb)]
        public float gainDb;
        public bool muted;
        public bool solo;

        public ClimbAudioCategoryMix Clone()
        {
            return new ClimbAudioCategoryMix
            {
                category = category,
                gainDb = gainDb,
                muted = muted,
                solo = solo
            };
        }
    }
}
