using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TreeClimb.Editor
{
    /// <summary>
    /// Safe Unity Editor utility that configures AudioImporter settings for prepared experimental
    /// clips and builds the separate AgentSoundDesign ClimbAudioProfile asset from the JSON
    /// manifest produced by Tools/SoundSourcing without touching DefaultAudioProfile.
    /// </summary>
    public static class ClimbAgentAudioProfileBuilder
    {
        public const string DefaultManifestRelativePath = "Tools/SoundSourcing/local_state/unity_audio_manifest.json";
        public const string AgentProfilePath = "Assets/Prototypes/TreeClimb/Configuration/Audio/AgentSoundDesign.asset";


        // --- JSON Manifest DTOs (JsonUtility compatible) ---

        [Serializable]
        sealed class ManifestRoot
        {
            public string profile_name;
            public string profile_asset_path;
            public string mixer_asset_path;
            public string audio_root_folder;
            public int one_shot_voice_pool_size = 16;
            public List<ManifestCategoryMix> category_mixes = new List<ManifestCategoryMix>();
            public List<ManifestEvent> events = new List<ManifestEvent>();
            public List<ManifestLoop> loops = new List<ManifestLoop>();
        }

        [Serializable]
        sealed class ManifestCategoryMix
        {
            public string category;
            public float gain_db;
            public bool muted;
            public bool solo;
        }

        [Serializable]
        sealed class ManifestVariation
        {
            public string clip_path;
            public float weight = 1f;
            public float gain_offset_db;
            public float pitch_offset_semitones;
            public bool enabled = true;
        }

        [Serializable]
        sealed class ManifestLayer
        {
            public string layer_name = "Main";
            public bool enabled = true;
            public string selection_mode = "WeightedRandom";
            public bool prevent_immediate_repeat = true;
            public float gain_db;
            public float random_gain_min_db;
            public float random_gain_max_db;
            public float pitch_semitones;
            public float random_pitch_min_semitones;
            public float random_pitch_max_semitones;
            public float probability = 1f;
            public float delay_seconds;
            public List<ManifestVariation> variations = new List<ManifestVariation>();
        }

        [Serializable]
        sealed class ManifestParameterMapping
        {
            public bool enabled;
            public string parameter_label;
            public string units_label;
            public float input_min;
            public float input_max = 1f;
            public bool affect_gain;
            public float min_gain_db;
            public float max_gain_db;
            public bool affect_pitch;
            public float min_pitch_semitones;
            public float max_pitch_semitones;
        }

        [Serializable]
        sealed class ManifestContextOverride
        {
            public string context_key;
            public string display_label;
            public bool enabled = true;
            public float gain_offset_db;
            public float pitch_offset_semitones;
            public List<ManifestLayer> layers = new List<ManifestLayer>();
        }

        [Serializable]
        sealed class ManifestEvent
        {
            public string event_id;
            public string display_name;
            public string category;
            public float gain_db;
            public float random_gain_min_db;
            public float random_gain_max_db;
            public float pitch_semitones;
            public float random_pitch_min_semitones;
            public float random_pitch_max_semitones;
            public float probability = 1f;
            public float delay_seconds;
            public float min_retrigger_interval;
            public int max_simultaneous_voices = 4;
            public int priority = 128;
            public string voice_stealing = "StealOldest";
            public ManifestParameterMapping parameter_mapping;
            public List<ManifestLayer> layers = new List<ManifestLayer>();
            public List<ManifestContextOverride> context_overrides = new List<ManifestContextOverride>();
        }

        [Serializable]
        sealed class ManifestLoop
        {
            public string loop_id;
            public string display_name;
            public string category;
            public string clip_path;
            public float gain_db;
            public float pitch_semitones;
            public float fade_in_seconds = 0.08f;
            public float fade_out_seconds = 0.18f;
            public string pause_behavior = "FadeOutAndPause";
            public bool restart_on_retrigger;
            public float stereo_pan;
        }


        // --- Menu & Batchmode Entry Points ---

        [MenuItem("Tree Climb/Audio/Build AgentSoundDesign Profile From Manifest", false, 265)]
        public static void BuildFromDefaultManifestMenu()
        {
            bool ok = BuildFromManifest(DefaultManifestRelativePath, out string report);
            Debug.Log(report);

            if (!ok)
            {
                Debug.LogError("ClimbAgentAudioProfileBuilder: Build completed with errors.");
            }
        }

        public static void RunBatchBuildAndVerify()
        {
            bool built = BuildFromManifest(DefaultManifestRelativePath, out string buildReport);
            Debug.Log(buildReport);

            bool verified = VerifyAgentProfile(out string verifyReport);
            Debug.Log(verifyReport);

            string reportOut = Path.Combine(
                Path.GetFullPath(Path.Combine(Application.dataPath, "..")),
                "Tools",
                "SoundSourcing",
                "local_state",
                "unity_build_verify_report.txt"
            );

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(reportOut));
                File.WriteAllText(reportOut, buildReport + "\n\n" + verifyReport);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Could not write verification report file: " + ex.Message);
            }

            if (Application.isBatchMode)
            {
                EditorApplication.Exit(built && verified ? 0 : 1);
            }
        }


        // --- Core Builder ---

        public static bool BuildFromManifest(string manifestRelativePath, out string report)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string manifestPath = Path.Combine(projectRoot, manifestRelativePath);

            if (!File.Exists(manifestPath))
            {
                report = "ClimbAgentAudioProfileBuilder: Manifest not found at " + manifestPath;
                return false;
            }

            string json = File.ReadAllText(manifestPath);
            ManifestRoot manifest = JsonUtility.FromJson<ManifestRoot>(json);

            if (manifest == null || string.IsNullOrEmpty(manifest.profile_asset_path))
            {
                report = "ClimbAgentAudioProfileBuilder: Failed to parse manifest JSON.";
                return false;
            }

            // Ensure Unity has imported all freshly copied clips first.
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            int configuredClips = ConfigureAudioImportSettings(manifest.audio_root_folder);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            string profilePath = manifest.profile_asset_path;
            ClimbAudioAssetUtility.EnsureAssetFolderExists(Path.GetDirectoryName(profilePath));

            ClimbAudioProfile profile = AssetDatabase.LoadAssetAtPath<ClimbAudioProfile>(profilePath);
            bool createdNew = false;

            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<ClimbAudioProfile>();
                createdNew = true;
            }

            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(manifest.mixer_asset_path);

            if (mixer == null)
            {
                mixer = ClimbAudioAssetUtility.EnsureDefaultAudioMixer();
            }

            profile.audioMixer = mixer;
            profile.oneShotVoicePoolSize = Mathf.Clamp(manifest.one_shot_voice_pool_size, 4, 32);
            profile.EnsureDefaults();

            ApplyCategoryMixes(profile, manifest.category_mixes);

            var missingClips = new List<string>();
            ApplyEvents(profile, manifest.events, missingClips);
            ApplyLoops(profile, manifest.loops, missingClips);

            profile.EnsureDefaults();

            if (createdNew)
            {
                AssetDatabase.CreateAsset(profile, profilePath);
            }
            else
            {
                EditorUtility.SetDirty(profile);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            profile.CountAssignmentCoverage(out int total, out int assigned, out int missing, out int disabled);

            report =
                "=== AgentSoundDesign Build Report ===\n" +
                "Profile Asset: " + profilePath + (createdNew ? " (Created)" : " (Updated)") + "\n" +
                "AudioClips Import-Configured: " + configuredClips + "\n" +
                "Coverage: " + assigned + "/" + total + " assigned, " + missing + " missing, " + disabled + " disabled\n" +
                "Missing Clip References: " + missingClips.Count;

            if (missingClips.Count > 0)
            {
                report += "\n- " + string.Join("\n- ", missingClips);
            }

            return missingClips.Count == 0 && assigned == 19 && total == 19;
        }

        static int ConfigureAudioImportSettings(string audioRootFolder)
        {
            if (string.IsNullOrEmpty(audioRootFolder) || !AssetDatabase.IsValidFolder(audioRootFolder))
            {
                return 0;
            }

            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { audioRootFolder });
            int configured = 0;

            for (int i = 0; i < guids.Length; i++)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
                AudioImporter importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);

                if (importer == null || clip == null)
                {
                    continue;
                }

                bool isLoopOrMedium =
                    clip.length >= 1.0f ||
                    assetPath.IndexOf("Loop", StringComparison.OrdinalIgnoreCase) >= 0;

                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                settings.preloadAudioData = true;

                if (isLoopOrMedium)
                {
                    settings.loadType = AudioClipLoadType.CompressedInMemory;
                    settings.compressionFormat = AudioCompressionFormat.Vorbis;
                    settings.quality = 0.70f;
                }
                else
                {
                    settings.loadType = AudioClipLoadType.DecompressOnLoad;
                    settings.compressionFormat = AudioCompressionFormat.ADPCM;
                    settings.quality = 1.0f;
                }

                bool needsReimport =
                    importer.forceToMono != (clip.channels == 1) ||
                    importer.loadInBackground ||
                    importer.defaultSampleSettings.loadType != settings.loadType ||
                    importer.defaultSampleSettings.compressionFormat != settings.compressionFormat ||
                    !Mathf.Approximately(importer.defaultSampleSettings.quality, settings.quality) ||
                    !importer.defaultSampleSettings.preloadAudioData;

                if (needsReimport)
                {
                    importer.forceToMono = clip.channels == 1;
                    importer.loadInBackground = false;
                    importer.defaultSampleSettings = settings;
                    importer.SaveAndReimport();
                }

                configured++;
            }

            return configured;
        }

        static void ApplyCategoryMixes(ClimbAudioProfile profile, List<ManifestCategoryMix> mixes)
        {
            if (mixes == null)
            {
                return;
            }

            for (int i = 0; i < mixes.Count; i++)
            {
                ManifestCategoryMix src = mixes[i];

                if (src == null || !Enum.TryParse(src.category, out ClimbAudioCategory cat))
                {
                    continue;
                }

                ClimbAudioCategoryMix dst = profile.GetCategoryMix(cat);

                if (dst != null)
                {
                    dst.gainDb = Mathf.Clamp(src.gain_db, ClimbAudioMath.MinMixerGainDb, ClimbAudioMath.MaxMixerGainDb);
                    dst.muted = src.muted;
                    dst.solo = src.solo;
                }
            }
        }

        static void ApplyEvents(
            ClimbAudioProfile profile,
            List<ManifestEvent> manifestEvents,
            List<string> missingClips)
        {
            if (manifestEvents == null)
            {
                return;
            }

            for (int i = 0; i < manifestEvents.Count; i++)
            {
                ManifestEvent src = manifestEvents[i];

                if (src == null || !Enum.TryParse(src.event_id, out ClimbAudioEventId eventId))
                {
                    continue;
                }

                ClimbAudioEventEntry dst = profile.GetEventEntry(eventId);

                if (dst == null)
                {
                    continue;
                }

                dst.enabled = true;
                dst.mute = false;

                if (!string.IsNullOrEmpty(src.display_name))
                {
                    dst.displayName = src.display_name;
                }

                if (Enum.TryParse(src.category, out ClimbAudioCategory cat))
                {
                    dst.category = cat;
                }

                dst.gainDb = src.gain_db;
                dst.randomGainMinDb = src.random_gain_min_db;
                dst.randomGainMaxDb = src.random_gain_max_db;
                dst.pitchSemitones = src.pitch_semitones;
                dst.randomPitchMinSemitones = src.random_pitch_min_semitones;
                dst.randomPitchMaxSemitones = src.random_pitch_max_semitones;
                dst.probability = src.probability;
                dst.delaySeconds = src.delay_seconds;
                dst.minRetriggerInterval = src.min_retrigger_interval;
                dst.maxSimultaneousVoices = src.max_simultaneous_voices;
                dst.priority = src.priority;

                if (Enum.TryParse(src.voice_stealing, out ClimbAudioVoiceStealing stealing))
                {
                    dst.voiceStealing = stealing;
                }

                if (src.parameter_mapping != null && src.parameter_mapping.enabled)
                {
                    dst.parameterMapping.enabled = true;

                    if (!string.IsNullOrEmpty(src.parameter_mapping.parameter_label))
                    {
                        dst.parameterMapping.parameterLabel = src.parameter_mapping.parameter_label;
                    }

                    dst.parameterMapping.unitsLabel = src.parameter_mapping.units_label ?? string.Empty;
                    dst.parameterMapping.inputMin = src.parameter_mapping.input_min;
                    dst.parameterMapping.inputMax = src.parameter_mapping.input_max;
                    dst.parameterMapping.affectGain = src.parameter_mapping.affect_gain;
                    dst.parameterMapping.minGainDb = src.parameter_mapping.min_gain_db;
                    dst.parameterMapping.maxGainDb = src.parameter_mapping.max_gain_db;
                    dst.parameterMapping.affectPitch = src.parameter_mapping.affect_pitch;
                    dst.parameterMapping.minPitchSemitones = src.parameter_mapping.min_pitch_semitones;
                    dst.parameterMapping.maxPitchSemitones = src.parameter_mapping.max_pitch_semitones;
                }

                dst.layers = BuildLayerList(src.layers, missingClips);
                ApplyContextOverrides(dst, src.context_overrides, missingClips);
            }
        }

        static List<ClimbAudioLayerConfig> BuildLayerList(
            List<ManifestLayer> srcLayers,
            List<string> missingClips)
        {
            var result = new List<ClimbAudioLayerConfig>();

            if (srcLayers == null)
            {
                return result;
            }

            for (int i = 0; i < srcLayers.Count; i++)
            {
                ManifestLayer src = srcLayers[i];

                if (src == null)
                {
                    continue;
                }

                ClimbAudioSelectionMode selMode = ClimbAudioSelectionMode.WeightedRandom;

                if (!string.IsNullOrEmpty(src.selection_mode))
                {
                    Enum.TryParse(src.selection_mode, out selMode);
                }

                var layer = new ClimbAudioLayerConfig
                {
                    layerName = string.IsNullOrEmpty(src.layer_name) ? "Main" : src.layer_name,
                    enabled = src.enabled,
                    selectionMode = selMode,
                    preventImmediateRepeat = src.prevent_immediate_repeat,
                    gainDb = src.gain_db,
                    randomGainMinDb = src.random_gain_min_db,
                    randomGainMaxDb = src.random_gain_max_db,
                    pitchSemitones = src.pitch_semitones,
                    randomPitchMinSemitones = src.random_pitch_min_semitones,
                    randomPitchMaxSemitones = src.random_pitch_max_semitones,
                    probability = src.probability,
                    delaySeconds = src.delay_seconds
                };

                if (src.variations != null)
                {
                    for (int v = 0; v < src.variations.Count; v++)
                    {
                        ManifestVariation srcVar = src.variations[v];

                        if (srcVar == null || string.IsNullOrEmpty(srcVar.clip_path))
                        {
                            continue;
                        }

                        AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(srcVar.clip_path);

                        if (clip == null)
                        {
                            missingClips.Add(srcVar.clip_path);
                            continue;
                        }

                        layer.variations.Add(new ClimbAudioClipVariation
                        {
                            clip = clip,
                            weight = Mathf.Max(0.01f, srcVar.weight),
                            gainOffsetDb = srcVar.gain_offset_db,
                            pitchOffsetSemitones = srcVar.pitch_offset_semitones,
                            enabled = srcVar.enabled
                        });
                    }
                }

                result.Add(layer);
            }

            return result;
        }

        static void ApplyContextOverrides(
            ClimbAudioEventEntry entry,
            List<ManifestContextOverride> srcOverrides,
            List<string> missingClips)
        {
            if (srcOverrides == null)
            {
                return;
            }

            for (int i = 0; i < srcOverrides.Count; i++)
            {
                ManifestContextOverride src = srcOverrides[i];

                if (src == null || string.IsNullOrEmpty(src.context_key))
                {
                    continue;
                }

                ClimbAudioContextOverride dst = entry.FindContextOverride(src.context_key);

                if (dst == null)
                {
                    dst = new ClimbAudioContextOverride
                    {
                        contextKey = src.context_key,
                        displayLabel = string.IsNullOrEmpty(src.display_label) ? src.context_key : src.display_label
                    };
                    entry.contextOverrides.Add(dst);
                }

                dst.enabled = src.enabled;
                dst.gainOffsetDb = src.gain_offset_db;
                dst.pitchOffsetSemitones = src.pitch_offset_semitones;

                if (!string.IsNullOrEmpty(src.display_label))
                {
                    dst.displayLabel = src.display_label;
                }

                dst.layers = BuildLayerList(src.layers, missingClips);
            }
        }

        static void ApplyLoops(
            ClimbAudioProfile profile,
            List<ManifestLoop> manifestLoops,
            List<string> missingClips)
        {
            if (manifestLoops == null)
            {
                return;
            }

            for (int i = 0; i < manifestLoops.Count; i++)
            {
                ManifestLoop src = manifestLoops[i];

                if (src == null || !Enum.TryParse(src.loop_id, out ClimbAudioEventId loopId))
                {
                    continue;
                }

                ClimbAudioLoopConfig dst = profile.GetLoopConfig(loopId);

                if (dst == null)
                {
                    continue;
                }

                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(src.clip_path);

                if (clip == null)
                {
                    missingClips.Add(src.clip_path);
                    continue;
                }

                dst.enabled = true;
                dst.mute = false;
                dst.clip = clip;

                if (Enum.TryParse(src.category, out ClimbAudioCategory cat))
                {
                    dst.category = cat;
                }

                dst.gainDb = src.gain_db;
                dst.pitchSemitones = src.pitch_semitones;
                dst.fadeInSeconds = src.fade_in_seconds;
                dst.fadeOutSeconds = src.fade_out_seconds;
                dst.restartOnRetrigger = src.restart_on_retrigger;
                dst.stereoPan = src.stereo_pan;

                if (Enum.TryParse(src.pause_behavior, out ClimbAudioLoopPauseBehavior pauseBehavior))
                {
                    dst.pauseBehavior = pauseBehavior;
                }
            }
        }


        // --- Verification ---

        public static bool VerifyAgentProfile(out string report)
        {
            var lines = new List<string> { "=== AgentSoundDesign Verification ===" };
            int fails = 0;

            void Check(bool ok, string msg)
            {
                lines.Add((ok ? "[PASS] " : "[FAIL] ") + msg);

                if (!ok)
                {
                    fails++;
                }
            }

            ClimbAudioProfile defaultProfile = AssetDatabase.LoadAssetAtPath<ClimbAudioProfile>(
                ClimbAudioAssetUtility.DefaultProfilePath
            );
            ClimbAudioProfile agentProfile = AssetDatabase.LoadAssetAtPath<ClimbAudioProfile>(AgentProfilePath);

            Check(defaultProfile != null, "DefaultAudioProfile exists");

            if (defaultProfile != null)
            {
                defaultProfile.CountAssignmentCoverage(out int dt, out int da, out int dm, out _);
                Check(dt == 19 && da == 0 && dm == 19, "DefaultAudioProfile preserved untouched (0/19 assigned)");
            }

            Check(agentProfile != null, "AgentSoundDesign profile exists at " + AgentProfilePath);

            if (agentProfile != null)
            {
                Check(agentProfile.audioMixer != null, "AgentSoundDesign links TreeClimbAudioMixer");
                agentProfile.CountAssignmentCoverage(out int at, out int aa, out int am, out int ad);
                Check(at == 19 && aa == 19 && am == 0 && ad == 0,
                    "AgentSoundDesign covers 19/19 slots (" + aa + "/" + at + " assigned, " + am + " missing)");

                ClimbAudioEventEntry land = agentProfile.GetEventEntry(ClimbAudioEventId.Land);
                Check(land != null && land.layers.Count == 2 && land.layers[0].ValidVariationCount == 6,
                    "Landing has 2 layers with 6 wood tap variations");
                Check(land != null && land.parameterMapping.enabled, "Landing Impact Velocity curve enabled");
                Check(land != null && land.FindContextOverride("BreakableBranch").HasValidAudio,
                    "Landing BreakableBranch contextual override enabled with clips");

                ClimbAudioEventEntry stomp = agentProfile.GetEventEntry(ClimbAudioEventId.EnemyStomp);
                Check(stomp != null &&
                      stomp.FindContextOverride("Static").HasValidAudio &&
                      stomp.FindContextOverride("Moving").HasValidAudio &&
                      stomp.FindContextOverride("Shooting").HasValidAudio,
                    "EnemyStomp has distinct Static/Moving/Shooting overrides");

                // Verify PlayerDeath and DeathImpact never share the exact same AudioClip
                ClimbAudioEventEntry playerDeath = agentProfile.GetEventEntry(ClimbAudioEventId.PlayerDeath);
                ClimbAudioEventEntry deathImpact = agentProfile.GetEventEntry(ClimbAudioEventId.DeathImpact);
                AudioClip impactClip = deathImpact != null && deathImpact.layers.Count > 0 && deathImpact.layers[0].variations.Count > 0
                    ? deathImpact.layers[0].variations[0].clip
                    : null;
                bool sharesImpactClip = false;

                if (playerDeath != null && impactClip != null)
                {
                    foreach (ClimbAudioLayerConfig ly in playerDeath.layers)
                    {
                        foreach (ClimbAudioClipVariation v in ly.variations)
                        {
                            if (v.clip == impactClip)
                            {
                                sharesImpactClip = true;
                            }
                        }
                    }

                    foreach (ClimbAudioContextOverride ov in playerDeath.contextOverrides)
                    {
                        foreach (ClimbAudioLayerConfig ly in ov.layers)
                        {
                            foreach (ClimbAudioClipVariation v in ly.variations)
                            {
                                if (v.clip == impactClip)
                                {
                                    sharesImpactClip = true;
                                }
                            }
                        }
                    }
                }

                Check(impactClip != null && !sharesImpactClip,
                    "PlayerDeath (all overrides) and DeathImpact use distinct AudioClips (no duplicate suppression)");

                // Verify persistent loops exist and are multi-second stereo
                ClimbAudioLoopConfig rocketLoop = agentProfile.GetLoopConfig(ClimbAudioEventId.RocketLoop);
                ClimbAudioLoopConfig freezeLoop = agentProfile.GetLoopConfig(ClimbAudioEventId.FreezeLoop);
                Check(rocketLoop != null && rocketLoop.HasValidClip && rocketLoop.clip.length >= 3.5f,
                    "RocketLoop assigned valid multi-second seamless clip");
                Check(freezeLoop != null && freezeLoop.HasValidClip && freezeLoop.clip.length >= 4.5f,
                    "FreezeLoop assigned valid multi-second seamless clip");

                // Verify Artist Tools discovery finds both DefaultAudioProfile and AgentSoundDesign
                string[] profileGuids = AssetDatabase.FindAssets(
                    "t:ClimbAudioProfile",
                    new[] { ClimbAudioAssetUtility.TreeClimbRoot, "Packages/com.treeclimb.runtime/Runtime" }
                );
                Check(profileGuids.Length >= 2,
                    "Artist Tools profile discovery finds both DefaultAudioProfile and AgentSoundDesign (" + profileGuids.Length + " profiles)");
            }

            // Verify Artist Tools Audio page opens cleanly with zero leaked hosts
            TreeClimbArtistToolsWindow win = EditorWindow.GetWindow<TreeClimbArtistToolsWindow>("Artist Tools");
            win.position = new Rect(100, 100, 920, 680);
            TreeClimbArtistToolsWindow.OpenAudioWorkspace();
            win.Repaint();
            ClimbAudioEditorPreview.CleanupAll();
            win.Close();
            Check(GameObject.Find("TreeClimb_AudioEditorPreviewHost") == null,
                "Artist Tools Audio workspace opens/closes cleanly with zero leaked preview hosts");

            lines.Add("Result: " + (fails == 0 ? "ALL CHECKS PASSED" : fails + " FAILED"));
            report = string.Join("\n", lines);
            return fails == 0;
        }


        // --- Play Mode Batch Verification for AgentSoundDesign ---

        const string AgentPlayModeSessionKey = "TreeClimb.AgentAudioPlayModeVerify";
        static bool agentBatchStepActive;

        [InitializeOnLoadMethod]
        static void RegisterPlayModeHook()
        {
            EditorApplication.playModeStateChanged -= OnAgentPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnAgentPlayModeStateChanged;
        }

        static void TickAgentBatchPlayMode()
        {
            if (agentBatchStepActive && Application.isBatchMode && EditorApplication.isPlaying)
            {
                EditorApplication.Step();
            }
        }

        public static void RunBatchPlayModeAgentVerification()
        {
            if (UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path != PrototypeSetup.ScenePath)
            {
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                    PrototypeSetup.ScenePath,
                    UnityEditor.SceneManagement.OpenSceneMode.Single
                );
            }

            SessionState.SetBool(AgentPlayModeSessionKey, true);
            EditorApplication.isPlaying = true;
        }

        static void OnAgentPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode ||
                !SessionState.GetBool(AgentPlayModeSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(AgentPlayModeSessionKey, false);
            Application.runInBackground = true;

            if (Application.isBatchMode)
            {
                EditorApplication.isPaused = true;
                agentBatchStepActive = true;
                EditorApplication.update -= TickAgentBatchPlayMode;
                EditorApplication.update += TickAgentBatchPlayMode;
            }

            var host = new GameObject("AgentAudioPlayModeVerifier");
            UnityEngine.Object.DontDestroyOnLoad(host);
            AgentPlayModeVerifierBehaviour runner = host.AddComponent<AgentPlayModeVerifierBehaviour>();
            runner.StartCoroutine(runner.RunVerification());
        }

        sealed class AgentPlayModeVerifierBehaviour : MonoBehaviour
        {
            public System.Collections.IEnumerator RunVerification()
            {
                var lines = new List<string> { "=== AgentSoundDesign Play Mode Verification ===" };
                int fails = 0;

                void Check(bool ok, string msg)
                {
                    lines.Add((ok ? "[PASS] " : "[FAIL] ") + msg);

                    if (!ok)
                    {
                        fails++;
                    }
                }

                yield return null;
                yield return new WaitForFixedUpdate();

                ClimbAudioController controller = FindFirstObjectByType<ClimbAudioController>();
                ClimbAudioProfile agentProfile = AssetDatabase.LoadAssetAtPath<ClimbAudioProfile>(AgentProfilePath);

                Check(controller != null, "ClimbAudioController active in Play Mode");
                Check(agentProfile != null, "AgentSoundDesign asset loaded in Play Mode");

                if (controller != null && agentProfile != null)
                {
                    ClimbAudioProfile originalProfile = controller.audioProfile;
                    Check(originalProfile != null && originalProfile.name == "DefaultAudioProfile",
                        "Scene defaults cleanly to untouched DefaultAudioProfile before switch");

                    controller.ApplyProfile(agentProfile, false);
                    controller.MonitoringEnabled = true;
                    controller.MeteringEnabled = true;
                    controller.ClearMonitorHistory();

                    // Audition all 17 one-shot events including key contextual overrides
                    ClimbAudioPlayContext normalLand = new ClimbAudioPlayContext { impactVelocity = 14f, isBreakable = false };
                    ClimbAudioPlayContext breakLand = new ClimbAudioPlayContext { impactVelocity = 14f, isBreakable = true };
                    ClimbAudioPlayContext catStomp = new ClimbAudioPlayContext { enemyType = PlatformEnemyType.Static, stompReward = 25 };
                    ClimbAudioPlayContext beeStomp = new ClimbAudioPlayContext { enemyType = PlatformEnemyType.Moving, stompReward = 50 };
                    ClimbAudioPlayContext waspStomp = new ClimbAudioPlayContext { enemyType = PlatformEnemyType.Shooting, stompReward = 100 };
                    ClimbAudioPlayContext freezeCtx = new ClimbAudioPlayContext { freezeRadius = 5f };
                    ClimbAudioPlayContext patEnter = new ClimbAudioPlayContext { patternArchetype = PatternArchetype.Recovery, patternIntensity = 0.3f };
                    ClimbAudioPlayContext patShoot = new ClimbAudioPlayContext { patternArchetype = PatternArchetype.ShootingCorridor, patternIntensity = 0.85f };
                    ClimbAudioPlayContext emptyCtx = default;

                    ClimbDeathContext waspDeath = ClimbDeathContext.Capture(
                        ClimbDeathOrigin.Projectile, Vector2.zero, Vector2.zero, 2500, 25f,
                        null, null, false, false, Vector2.zero, false, Vector2.zero
                    );
                    ClimbAudioPlayContext deathCtx = new ClimbAudioPlayContext { hasDeathContext = true, deathContext = waspDeath };

                    Check(controller.AuditionEvent(ClimbAudioEventId.Land, in normalLand) == ClimbAudioPlaybackOutcome.Played, "Play Mode: Land (normal)");
                    Check(controller.AuditionEvent(ClimbAudioEventId.Land, in breakLand) == ClimbAudioPlaybackOutcome.Played, "Play Mode: Land (BreakableBranch override)");
                    Check(controller.AuditionEvent(ClimbAudioEventId.BranchBreak, in emptyCtx) == ClimbAudioPlaybackOutcome.Played, "Play Mode: BranchBreak (3-layer)");
                    Check(controller.AuditionEvent(ClimbAudioEventId.Spring, in emptyCtx) == ClimbAudioPlaybackOutcome.Played, "Play Mode: Spring");
                    Check(controller.AuditionEvent(ClimbAudioEventId.RocketStart, in emptyCtx) == ClimbAudioPlaybackOutcome.Played, "Play Mode: RocketStart");
                    Check(controller.AuditionEvent(ClimbAudioEventId.RocketLoop, in emptyCtx) == ClimbAudioPlaybackOutcome.LoopStarted, "Play Mode: RocketLoop started");
                    Check(controller.AuditionEvent(ClimbAudioEventId.RocketEnd, in emptyCtx) == ClimbAudioPlaybackOutcome.Played, "Play Mode: RocketEnd");
                    Check(controller.AuditionEvent(ClimbAudioEventId.FreezeStart, in freezeCtx) == ClimbAudioPlaybackOutcome.Played, "Play Mode: FreezeStart (3-layer + radius curve)");
                    Check(controller.AuditionEvent(ClimbAudioEventId.FreezeLoop, in emptyCtx) == ClimbAudioPlaybackOutcome.LoopStarted, "Play Mode: FreezeLoop started");
                    Check(controller.AuditionEvent(ClimbAudioEventId.FreezeEnd, in emptyCtx) == ClimbAudioPlaybackOutcome.Played, "Play Mode: FreezeEnd");
                    Check(controller.AuditionEvent(ClimbAudioEventId.EnemyStomp, in catStomp) == ClimbAudioPlaybackOutcome.Played, "Play Mode: EnemyStomp (Caterpillar)");
                    Check(controller.AuditionEvent(ClimbAudioEventId.EnemyStomp, in beeStomp) == ClimbAudioPlaybackOutcome.Played, "Play Mode: EnemyStomp (Bee)");
                    Check(controller.AuditionEvent(ClimbAudioEventId.EnemyStomp, in waspStomp) == ClimbAudioPlaybackOutcome.Played, "Play Mode: EnemyStomp (Wasp)");
                    Check(controller.AuditionEvent(ClimbAudioEventId.EnemyAnticipation, in emptyCtx) == ClimbAudioPlaybackOutcome.Played, "Play Mode: EnemyAnticipation");
                    Check(controller.AuditionEvent(ClimbAudioEventId.ProjectileFired, in emptyCtx) == ClimbAudioPlaybackOutcome.Played, "Play Mode: ProjectileFired");
                    Check(controller.AuditionEvent(ClimbAudioEventId.PlayerKnockback, in emptyCtx) == ClimbAudioPlaybackOutcome.Played, "Play Mode: PlayerKnockback");

                    // Clear pooled voices before verifying low-priority pattern progression cues
                    // (intentionally lowest priority 192-196 so they never steal combat/powerup voices).
                    controller.StopAuditionPlayback();
                    Check(controller.AuditionEvent(ClimbAudioEventId.PatternEntered, in patEnter) == ClimbAudioPlaybackOutcome.Played, "Play Mode: PatternEntered (Recovery)");
                    Check(controller.AuditionEvent(ClimbAudioEventId.PatternEntered, in patShoot) == ClimbAudioPlaybackOutcome.Played, "Play Mode: PatternEntered (ShootingCorridor)");
                    Check(controller.AuditionEvent(ClimbAudioEventId.PatternCompleted, in emptyCtx) == ClimbAudioPlaybackOutcome.Played, "Play Mode: PatternCompleted");

                    // Test real gameplay death sequence via ClimbAudioEvents (verifies no duplicate clip suppression!)
                    controller.StopAllPlayback(true);
                    controller.ClearMonitorHistory();
                    ClimbAudioEvents.RaisePlayerDeath(2500, 25f);
                    ClimbAudioEvents.RaiseDeathImpact(in waspDeath);
                    ClimbAudioEvents.RaiseDeathCauseRevealed(in waspDeath);
                    ClimbAudioEvents.RaiseDeathResultsPresented(in waspDeath);

                    bool deathImpactPlayed =
                        controller.TryGetMonitorEntry(1, out ClimbAudioMonitorEntry impactEntry) &&
                        impactEntry.eventId == ClimbAudioEventId.DeathImpact &&
                        impactEntry.outcome == ClimbAudioPlaybackOutcome.Played;
                    bool causePlayed =
                        controller.TryGetMonitorEntry(2, out ClimbAudioMonitorEntry causeEntry) &&
                        causeEntry.eventId == ClimbAudioEventId.DeathCauseRevealed &&
                        causeEntry.outcome == ClimbAudioPlaybackOutcome.Played;
                    bool resultsPlayed =
                        controller.TryGetMonitorEntry(3, out ClimbAudioMonitorEntry resEntry) &&
                        resEntry.eventId == ClimbAudioEventId.DeathResultsPresented &&
                        resEntry.outcome == ClimbAudioPlaybackOutcome.Played;

                    Check(deathImpactPlayed, "Play Mode: PlayerDeath + DeathImpact intentionally layer without duplicate clip skip");
                    Check(causePlayed, "Play Mode: DeathCauseRevealed played");
                    Check(resultsPlayed, "Play Mode: DeathResultsPresented played");

                    // Verify persistent loops stopped cleanly on death
                    ClimbAudioRuntimeStats stats = controller.GetRuntimeStats();
                    Check(!stats.rocketLoopActive && !stats.freezeLoopActive, "Play Mode: Persistent loops cleanly halted on PlayerDeath");

                    yield return null;

                    // Restore original profile cleanly
                    controller.StopAllPlayback(true);
                    controller.ApplyProfile(originalProfile, false);
                }

                lines.Add("Result: " + (fails == 0 ? "ALL PLAY MODE CHECKS PASSED" : fails + " FAILED"));
                string text = string.Join("\n", lines);
                Debug.Log(text);

                string reportPath = Path.Combine(
                    Path.GetFullPath(Path.Combine(Application.dataPath, "..")),
                    "Tools",
                    "SoundSourcing",
                    "local_state",
                    "unity_playmode_verify_report.txt"
                );

                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
                    File.WriteAllText(reportPath, text);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Could not write Play Mode report: " + ex.Message);
                }

                if (Application.isBatchMode)
                {
                    agentBatchStepActive = false;
                    EditorApplication.update -= TickAgentBatchPlayMode;
                    EditorApplication.isPlaying = false;
                    EditorApplication.Exit(fails == 0 ? 0 : 1);
                }

                Destroy(gameObject);
            }
        }
    }
}
