using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TreeClimb.Editor
{
    /// <summary>
    /// Safe editor auditioning helper for the Artist Tools Audio page.
    /// In Play Mode, routes directly through the active ClimbAudioController (full AudioMixer routing
    /// and +12 dB gain headroom). In Edit Mode, uses an isolated HideAndDontSave preview host
    /// (with automatic cleanup on close, play mode switch, scene change, and script reload) without
    /// ever invoking gameplay events or mutating scene state.
    /// </summary>
    public static class ClimbAudioEditorPreview
    {
        const int EditModePreviewVoices = 8;

        static readonly System.Random previewRandom = new System.Random(unchecked(Environment.TickCount ^ 0x2F8C11A3));
        static readonly Dictionary<ClimbAudioLayerConfig, int> lastSelectedVariationIndex =
            new Dictionary<ClimbAudioLayerConfig, int>(16);
        static readonly Dictionary<ClimbAudioLayerConfig, int> sequentialVariationCursor =
            new Dictionary<ClimbAudioLayerConfig, int>(16);

        static GameObject previewHost;
        static AudioSource[] previewSources;
        static AudioSource previewLoopSource;
        static AudioListener temporaryListener;
        static bool hooksRegistered;
        static bool isLoopPreviewActive;
        static ClimbAudioEventId activePreviewLoopId;

        static MethodInfo playPreviewClipMethod;
        static MethodInfo stopAllPreviewClipsMethod;
        static bool audioUtilResolved;

        public static bool IsPlayModeRouted => Application.isPlaying && ClimbAudioController.ActiveInstance != null;
        public static bool IsPreviewPlaying
        {
            get
            {
                if (IsPlayModeRouted)
                {
                    ClimbAudioRuntimeStats stats = ClimbAudioController.ActiveInstance.GetRuntimeStats();
                    return stats.activeOneShotVoices > 0 || stats.rocketLoopActive || stats.freezeLoopActive;
                }

                if (isLoopPreviewActive && previewLoopSource != null && previewLoopSource.isPlaying)
                {
                    return true;
                }

                if (previewSources != null)
                {
                    for (int i = 0; i < previewSources.Length; i++)
                    {
                        if (previewSources[i] != null && previewSources[i].isPlaying)
                        {
                            return true;
                        }
                    }
                }

                return false;
            }
        }

        static void RegisterCleanupHooks()
        {
            if (hooksRegistered)
            {
                return;
            }

            hooksRegistered = true;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorSceneManager.activeSceneChangedInEditMode += OnActiveSceneChanged;
            AssemblyReloadEvents.beforeAssemblyReload += CleanupAll;
            EditorApplication.quitting += CleanupAll;
        }

        static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            CleanupAll();
        }

        static void OnActiveSceneChanged(Scene previous, Scene current)
        {
            CleanupAll();
        }


        // --- Public Audition Actions ---

        public static void AuditionSingleClip(
            AudioClip clip,
            ClimbAudioCategory category,
            float gainDb = 0f,
            float pitchSemitones = 0f)
        {
            if (clip == null)
            {
                return;
            }

            if (IsPlayModeRouted)
            {
                ClimbAudioController.ActiveInstance.AuditionSingleClip(clip, category, gainDb, pitchSemitones);
                return;
            }

            StopAll();
            PlayEditModeOneShot(clip, gainDb, pitchSemitones, 0f, 0f);
        }

        public static void AuditionLayer(
            ClimbAudioEventEntry entry,
            ClimbAudioLayerConfig layer,
            in ClimbAudioPlayContext context)
        {
            if (entry == null || layer == null || !layer.HasValidVariation)
            {
                return;
            }

            if (IsPlayModeRouted)
            {
                ClimbAudioController.ActiveInstance.AuditionLayer(entry, layer, in context);
                return;
            }

            StopEditModeLoopOnly();

            ClimbAudioClipVariation variation = SelectVariationForPreview(layer);

            if (variation == null || variation.clip == null)
            {
                return;
            }

            float totalGainDb = ComputePreviewEventGain(entry, in context, null) +
                layer.gainDb +
                SampleRange(layer.randomGainMinDb, layer.randomGainMaxDb) +
                variation.gainOffsetDb;

            float totalPitchSt = ComputePreviewEventPitch(entry, in context, null) +
                layer.pitchSemitones +
                SampleRange(layer.randomPitchMinSemitones, layer.randomPitchMaxSemitones) +
                variation.pitchOffsetSemitones;

            float delay = Mathf.Max(0f, entry.delaySeconds + layer.delaySeconds);
            PlayEditModeOneShot(variation.clip, totalGainDb, totalPitchSt, delay, entry.stereoPan);
        }

        public static void AuditionEvent(
            ClimbAudioProfile profile,
            ClimbAudioEventEntry entry,
            in ClimbAudioPlayContext context)
        {
            if (entry == null)
            {
                return;
            }

            if (IsPlayModeRouted)
            {
                ClimbAudioController.ActiveInstance.AuditionEvent(entry.eventId, in context);
                return;
            }

            StopEditModeLoopOnly();

            ClimbAudioContextOverride activeOverride = ResolvePreviewContextOverride(entry, in context);
            List<ClimbAudioLayerConfig> activeLayers =
                activeOverride != null ? activeOverride.layers : entry.layers;

            if (activeLayers == null || activeLayers.Count == 0)
            {
                return;
            }

            float baseGainDb = ComputePreviewEventGain(entry, in context, activeOverride);
            float basePitchSt = ComputePreviewEventPitch(entry, in context, activeOverride);

            for (int i = 0; i < activeLayers.Count; i++)
            {
                ClimbAudioLayerConfig layer = activeLayers[i];

                if (layer == null || !layer.enabled || !layer.HasValidVariation)
                {
                    continue;
                }

                if (layer.probability < 0.9999f && previewRandom.NextDouble() > layer.probability)
                {
                    continue;
                }

                ClimbAudioClipVariation variation = SelectVariationForPreview(layer);

                if (variation == null || variation.clip == null)
                {
                    continue;
                }

                float layerGainDb =
                    baseGainDb +
                    layer.gainDb +
                    SampleRange(layer.randomGainMinDb, layer.randomGainMaxDb) +
                    variation.gainOffsetDb;

                float layerPitchSt =
                    basePitchSt +
                    layer.pitchSemitones +
                    SampleRange(layer.randomPitchMinSemitones, layer.randomPitchMaxSemitones) +
                    variation.pitchOffsetSemitones;

                float delay = Mathf.Max(0f, entry.delaySeconds + layer.delaySeconds);
                PlayEditModeOneShot(variation.clip, layerGainDb, layerPitchSt, delay, entry.stereoPan);
            }
        }

        public static void AuditionLoop(ClimbAudioLoopConfig loopConfig)
        {
            if (loopConfig == null || loopConfig.clip == null)
            {
                return;
            }

            if (IsPlayModeRouted)
            {
                ClimbAudioPlayContext emptyContext = default;
                ClimbAudioController.ActiveInstance.AuditionEvent(loopConfig.loopId, in emptyContext);
                return;
            }

            EnsureEditModeHost();

            if (previewLoopSource == null)
            {
                return;
            }

            previewLoopSource.Stop();
            previewLoopSource.clip = loopConfig.clip;
            previewLoopSource.outputAudioMixerGroup = null;
            previewLoopSource.volume = ClimbAudioMath.EventGainDbToSourceVolume(loopConfig.gainDb, false);
            previewLoopSource.pitch = ClimbAudioMath.SemitonesToPitchRatio(loopConfig.pitchSemitones);
            previewLoopSource.panStereo = Mathf.Clamp(loopConfig.stereoPan, -1f, 1f);
            previewLoopSource.loop = true;
            previewLoopSource.time = 0f;
            previewLoopSource.Play();

            isLoopPreviewActive = true;
            activePreviewLoopId = loopConfig.loopId;
        }

        public static void StopAll()
        {
            if (Application.isPlaying && ClimbAudioController.ActiveInstance != null)
            {
                ClimbAudioController.ActiveInstance.StopAuditionPlayback();
            }

            StopEditModeSources();
            StopAudioUtilPreviewClips();
        }

        public static void CleanupAll()
        {
            StopAll();

            if (previewHost != null)
            {
                UnityEngine.Object.DestroyImmediate(previewHost);
                previewHost = null;
            }

            previewSources = null;
            previewLoopSource = null;
            temporaryListener = null;
            isLoopPreviewActive = false;
        }


        // --- Edit Mode Preview Host ---

        static void EnsureEditModeHost()
        {
            RegisterCleanupHooks();

            if (previewHost != null)
            {
                EnsureEditModeListenerPresence();
                return;
            }

            previewHost = new GameObject("TreeClimb_AudioEditorPreviewHost")
            {
                hideFlags = HideFlags.HideAndDontSave
            };

            previewSources = new AudioSource[EditModePreviewVoices];

            for (int i = 0; i < EditModePreviewVoices; i++)
            {
                AudioSource source = previewHost.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 0f;
                previewSources[i] = source;
            }

            previewLoopSource = previewHost.AddComponent<AudioSource>();
            previewLoopSource.playOnAwake = false;
            previewLoopSource.loop = true;
            previewLoopSource.spatialBlend = 0f;

            EnsureEditModeListenerPresence();
        }

        static void EnsureEditModeListenerPresence()
        {
            if (previewHost == null)
            {
                return;
            }

            // Never leave a duplicate AudioListener in the scene. Only add a temporary HideAndDontSave
            // listener when no active AudioListener exists in the loaded scene.
            AudioListener[] listeners = UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
            bool hasExternalListener = false;

            for (int i = 0; i < listeners.Length; i++)
            {
                if (listeners[i] != null && listeners[i] != temporaryListener && listeners[i].isActiveAndEnabled)
                {
                    hasExternalListener = true;
                    break;
                }
            }

            if (hasExternalListener)
            {
                if (temporaryListener != null)
                {
                    UnityEngine.Object.DestroyImmediate(temporaryListener);
                    temporaryListener = null;
                }
            }
            else if (temporaryListener == null)
            {
                temporaryListener = previewHost.AddComponent<AudioListener>();
            }
        }

        static void PlayEditModeOneShot(
            AudioClip clip,
            float gainDb,
            float pitchSemitones,
            float delaySeconds,
            float stereoPan)
        {
            EnsureEditModeHost();

            if (previewSources == null || previewSources.Length == 0)
            {
                PlayAudioUtilFallback(clip);
                return;
            }

            AudioSource chosen = previewSources[0];

            for (int i = 0; i < previewSources.Length; i++)
            {
                if (previewSources[i] != null && !previewSources[i].isPlaying)
                {
                    chosen = previewSources[i];
                    break;
                }
            }

            if (chosen == null)
            {
                PlayAudioUtilFallback(clip);
                return;
            }

            chosen.Stop();
            chosen.clip = clip;
            chosen.outputAudioMixerGroup = null;
            chosen.volume = ClimbAudioMath.EventGainDbToSourceVolume(gainDb, false);
            chosen.pitch = ClimbAudioMath.SemitonesToPitchRatio(pitchSemitones);
            chosen.panStereo = Mathf.Clamp(stereoPan, -1f, 1f);
            chosen.spatialBlend = 0f;

            if (delaySeconds > 0.001f)
            {
                chosen.PlayScheduled(AudioSettings.dspTime + delaySeconds);
            }
            else
            {
                chosen.Play();

                if (!chosen.isPlaying)
                {
                    PlayAudioUtilFallback(clip);
                }
            }
        }

        static void StopEditModeLoopOnly()
        {
            if (previewLoopSource != null)
            {
                previewLoopSource.Stop();
            }

            isLoopPreviewActive = false;
        }

        static void StopEditModeSources()
        {
            if (previewSources != null)
            {
                for (int i = 0; i < previewSources.Length; i++)
                {
                    if (previewSources[i] != null)
                    {
                        previewSources[i].Stop();
                    }
                }
            }

            StopEditModeLoopOnly();
        }

        static void ResolveAudioUtilMethods()
        {
            if (audioUtilResolved)
            {
                return;
            }

            audioUtilResolved = true;
            Type audioUtilType = typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil");

            if (audioUtilType == null)
            {
                return;
            }

            playPreviewClipMethod = audioUtilType.GetMethod(
                "PlayPreviewClip",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                new[] { typeof(AudioClip), typeof(int), typeof(bool) },
                null
            );

            stopAllPreviewClipsMethod = audioUtilType.GetMethod(
                "StopAllPreviewClips",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic
            );
        }

        static void PlayAudioUtilFallback(AudioClip clip)
        {
            ResolveAudioUtilMethods();

            if (playPreviewClipMethod != null && clip != null)
            {
                playPreviewClipMethod.Invoke(null, new object[] { clip, 0, false });
            }
        }

        static void StopAudioUtilPreviewClips()
        {
            ResolveAudioUtilMethods();

            if (stopAllPreviewClipsMethod != null)
            {
                stopAllPreviewClipsMethod.Invoke(null, null);
            }
        }


        // --- Preview Context & Variation Helpers ---

        static ClimbAudioContextOverride ResolvePreviewContextOverride(
            ClimbAudioEventEntry entry,
            in ClimbAudioPlayContext context)
        {
            string key = null;

            switch (entry.eventId)
            {
                case ClimbAudioEventId.Land:
                    if (context.isBreakable)
                    {
                        key = "BreakableBranch";
                    }
                    break;

                case ClimbAudioEventId.EnemyStomp:
                    key = context.enemyType.ToString();
                    break;

                case ClimbAudioEventId.PlayerDeath:
                case ClimbAudioEventId.DeathImpact:
                case ClimbAudioEventId.DeathCauseRevealed:
                case ClimbAudioEventId.DeathResultsPresented:
                    if (context.hasDeathContext && context.deathContext.reason != ClimbDeathReason.None)
                    {
                        key = context.deathContext.reason.ToString();
                    }
                    break;

                case ClimbAudioEventId.PatternEntered:
                    key = context.patternArchetype.ToString();
                    break;
            }

            if (string.IsNullOrEmpty(key))
            {
                return null;
            }

            ClimbAudioContextOverride candidate = entry.FindContextOverride(key);

            if (candidate != null && candidate.HasValidAudio)
            {
                return candidate;
            }

            return null;
        }

        static float ComputePreviewEventGain(
            ClimbAudioEventEntry entry,
            in ClimbAudioPlayContext context,
            ClimbAudioContextOverride activeOverride)
        {
            float gainDb = entry.gainDb + SampleRange(entry.randomGainMinDb, entry.randomGainMaxDb);

            if (activeOverride != null)
            {
                gainDb += activeOverride.gainOffsetDb;
            }

            if (entry.parameterMapping != null && entry.parameterMapping.enabled)
            {
                float input = GetParameterInput(entry.eventId, in context);
                entry.parameterMapping.Evaluate(input, out float paramGainDb, out _);
                gainDb += paramGainDb;
            }

            return gainDb;
        }

        static float ComputePreviewEventPitch(
            ClimbAudioEventEntry entry,
            in ClimbAudioPlayContext context,
            ClimbAudioContextOverride activeOverride)
        {
            float pitchSt = entry.pitchSemitones + SampleRange(entry.randomPitchMinSemitones, entry.randomPitchMaxSemitones);

            if (activeOverride != null)
            {
                pitchSt += activeOverride.pitchOffsetSemitones;
            }

            if (entry.parameterMapping != null && entry.parameterMapping.enabled)
            {
                float input = GetParameterInput(entry.eventId, in context);
                entry.parameterMapping.Evaluate(input, out _, out float paramPitchSt);
                pitchSt += paramPitchSt;
            }

            return pitchSt;
        }

        static float GetParameterInput(ClimbAudioEventId eventId, in ClimbAudioPlayContext context)
        {
            if (eventId == ClimbAudioEventId.Land)
            {
                return context.impactVelocity;
            }

            if (eventId == ClimbAudioEventId.FreezeStart)
            {
                return context.freezeRadius;
            }

            if (eventId == ClimbAudioEventId.PatternEntered)
            {
                return context.patternIntensity;
            }

            return 0f;
        }

        static ClimbAudioClipVariation SelectVariationForPreview(ClimbAudioLayerConfig layer)
        {
            if (layer.variations == null || layer.variations.Count == 0)
            {
                return null;
            }

            var validIndices = new List<int>(layer.variations.Count);

            for (int i = 0; i < layer.variations.Count; i++)
            {
                if (layer.variations[i] != null && layer.variations[i].IsValid)
                {
                    validIndices.Add(i);
                }
            }

            if (validIndices.Count == 0)
            {
                return null;
            }

            if (validIndices.Count == 1)
            {
                lastSelectedVariationIndex[layer] = validIndices[0];
                return layer.variations[validIndices[0]];
            }

            int lastIndex = lastSelectedVariationIndex.TryGetValue(layer, out int stored) ? stored : -1;
            bool avoidLast = layer.preventImmediateRepeat && lastIndex >= 0;

            if (layer.selectionMode == ClimbAudioSelectionMode.Sequential)
            {
                int cursor = sequentialVariationCursor.TryGetValue(layer, out int c) ? c : 0;
                int count = layer.variations.Count;

                for (int step = 0; step < count; step++)
                {
                    int idx = (cursor + step) % count;

                    if (layer.variations[idx] != null && layer.variations[idx].IsValid)
                    {
                        sequentialVariationCursor[layer] = (idx + 1) % count;
                        lastSelectedVariationIndex[layer] = idx;
                        return layer.variations[idx];
                    }
                }
            }
            else if (layer.selectionMode == ClimbAudioSelectionMode.Random)
            {
                var eligible = new List<int>(validIndices.Count);

                for (int i = 0; i < validIndices.Count; i++)
                {
                    if (!avoidLast || validIndices[i] != lastIndex)
                    {
                        eligible.Add(validIndices[i]);
                    }
                }

                int chosen = eligible[previewRandom.Next(0, eligible.Count)];
                lastSelectedVariationIndex[layer] = chosen;
                return layer.variations[chosen];
            }
            else
            {
                double totalWeight = 0.0;

                for (int i = 0; i < validIndices.Count; i++)
                {
                    int idx = validIndices[i];

                    if (!avoidLast || idx != lastIndex)
                    {
                        totalWeight += Mathf.Max(0.01f, layer.variations[idx].weight);
                    }
                }

                double roll = previewRandom.NextDouble() * totalWeight;
                double cumulative = 0.0;

                for (int i = 0; i < validIndices.Count; i++)
                {
                    int idx = validIndices[i];

                    if (avoidLast && idx == lastIndex)
                    {
                        continue;
                    }

                    cumulative += Mathf.Max(0.01f, layer.variations[idx].weight);

                    if (roll <= cumulative)
                    {
                        lastSelectedVariationIndex[layer] = idx;
                        return layer.variations[idx];
                    }
                }
            }

            lastSelectedVariationIndex[layer] = validIndices[0];
            return layer.variations[validIndices[0]];
        }

        static float SampleRange(float min, float max)
        {
            if (Mathf.Approximately(min, max))
            {
                return min;
            }

            float low = Mathf.Min(min, max);
            float high = Mathf.Max(min, max);

            return low + (float)previewRandom.NextDouble() * (high - low);
        }
    }
}
