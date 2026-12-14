using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace TreeClimb
{
    /// <summary>
    /// Dedicated gameplay audio playback controller that subscribes to ClimbAudioEvents,
    /// resolves ClimbAudioProfile settings, manages a bounded pool of one-shot voices,
    /// owns persistent Rocket/Freeze loop voices, routes to the TreeClimb AudioMixer,
    /// and exposes live mixing, auditioning, and zero-overhead diagnostics.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ClimbAudioController : MonoBehaviour
    {
        // --- Nested Runtime State Types ---

        sealed class VariationState
        {
            public int lastIndex = -1;
            public int sequentialCursor;
        }

        sealed class VoiceSlot
        {
            public AudioSource source;
            public ClimbAudioEventId eventId;
            public ClimbAudioCategory category;
            public int priority;
            public double startDspTime;
            public double scheduledEndDspTime;
            public float appliedGainDb;
            public bool active;
            public bool isAudition;
            public bool pausedByGameplay;
        }

        sealed class PersistentLoopVoice
        {
            public ClimbAudioEventId loopId;
            public AudioSource source;
            public ClimbAudioLoopConfig activeConfig;
            public bool logicallyActive;
            public bool fadingOut;
            public bool pausedByGameplay;
            public bool fadingOutForPause;
            public bool isAudition;
            public float currentFade;
            public float currentTargetVolume;
            public ClimbAudioCategory category;
        }

        public struct LiveMixChannelState
        {
            public ClimbAudioCategory category;
            public float gainDb;
            public bool muted;
            public bool solo;
        }

        // --- Serialized Configuration ---

        [Header("Configuration")]
        [Tooltip("Active ScriptableObject audio profile defining clips, layers, context overrides, loops, and mix levels.")]
        public ClimbAudioProfile audioProfile;

        [Tooltip("Optional reference to the scene GameManager used to read LastDeathContext on PlayerDeath.")]
        public GameManager gameManager;

        [Header("Diagnostics")]
        [Tooltip("When disabled, live event monitoring skips all diagnostic string formatting and history writes.")]
        [SerializeField] bool monitoringEnabled;

        // --- Static Active Instance Guard ---

        public static ClimbAudioController ActiveInstance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStaticState()
        {
            ActiveInstance = null;
        }

        // --- Public Properties ---

        public bool IsSubscribed => isSubscribed;
        public bool HasActiveMixer => audioProfile != null && audioProfile.audioMixer != null;
        public bool MonitoringEnabled
        {
            get => monitoringEnabled;
            set => monitoringEnabled = value;
        }
        public bool MonitoringPaused { get; set; }
        public bool MeteringEnabled { get; set; }
        public bool HasUnsavedMixChanges => hasUnsavedMixChanges;
        public int MonitorRevision => monitorRevision;
        public int MonitorEntryCount => monitorCount;
        public int VoicePoolCapacity => voicePool != null ? voicePool.Length : 0;

        // --- Runtime State ---

        const int MonitorRingCapacity = 128;
        const int MeterSampleCount = 256;
        const double DeathDuplicateWindowSeconds = 0.06;

        readonly System.Random audioRandom = new System.Random(unchecked(Environment.TickCount ^ 0x4A31B29D));
        readonly Dictionary<ClimbAudioLayerConfig, VariationState> variationStates =
            new Dictionary<ClimbAudioLayerConfig, VariationState>(32);
        readonly AudioMixerGroup[] cachedMixerGroups = new AudioMixerGroup[10];
        readonly LiveMixChannelState[] liveMix = new LiveMixChannelState[10];
        readonly double[] lastEventPlayedTime = new double[19];
        readonly int[] eventTriggerCounts = new int[19];
        readonly int[] activeVoicesByCategory = new int[10];
        readonly AudioClip[] recentPlayerDeathClips = new AudioClip[8];
        readonly ClimbAudioMonitorEntry[] monitorRing = new ClimbAudioMonitorEntry[MonitorRingCapacity];
        readonly float[] meterSamples = new float[MeterSampleCount];

        Transform voicePoolRoot;
        VoiceSlot[] voicePool;
        PersistentLoopVoice rocketLoop;
        PersistentLoopVoice freezeLoop;
        ClimbAudioProfile appliedProfile;

        bool initialized;
        bool isSubscribed;
        bool gameplayPaused;
        bool hasUnsavedMixChanges;
        int recentPlayerDeathClipCount;
        double recentPlayerDeathTime = -10.0;

        int monitorWriteIndex;
        int monitorCount;
        int monitorRevision;

        float measuredPeakDb = ClimbAudioMath.SilentMixerDb;
        float measuredRmsDb = ClimbAudioMath.SilentMixerDb;
        float measuredPeakHoldDb = ClimbAudioMath.SilentMixerDb;
        float peakHoldTimer;
        bool measuredClipped;


        // --- Unity Lifecycle ---

        void Awake()
        {
            InitializeIfNeeded();
        }

        void OnEnable()
        {
            InitializeIfNeeded();

            if (ActiveInstance != null && ActiveInstance != this)
            {
                Debug.LogWarning(
                    "ClimbAudioController: Another active controller already exists in the scene. " +
                    "Skipping duplicate ClimbAudioEvents subscription on " + gameObject.name + "."
                );
                return;
            }

            ActiveInstance = this;
            SubscribeEvents();
            ApplyProfile(audioProfile, false);
        }

        void OnDisable()
        {
            UnsubscribeEvents();
            StopAllPlayback(true);

            if (ActiveInstance == this)
            {
                ActiveInstance = null;
            }
        }

        void OnDestroy()
        {
            UnsubscribeEvents();
            StopAllPlayback(true);

            if (ActiveInstance == this)
            {
                ActiveInstance = null;
            }
        }

        void Update()
        {
            float unscaledDelta = Time.unscaledDeltaTime;
            double dspNow = AudioSettings.dspTime;

            UpdateVoicePool(dspNow);
            UpdatePersistentLoop(rocketLoop, unscaledDelta);
            UpdatePersistentLoop(freezeLoop, unscaledDelta);

            if (MeteringEnabled)
            {
                UpdateMasterMeter(unscaledDelta);
            }
        }


        // --- Initialization & Profile Binding ---

        void InitializeIfNeeded()
        {
            if (initialized)
            {
                return;
            }

            initialized = true;

            if (gameManager == null)
            {
                gameManager = GetComponent<GameManager>();
            }

            if (gameManager == null)
            {
                gameManager = FindFirstObjectByType<GameManager>();
            }

            for (int i = 0; i < lastEventPlayedTime.Length; i++)
            {
                lastEventPlayedTime[i] = -1000.0;
            }

            InitializeLiveMixDefaults();
            CreateLoopVoices();
            RebuildVoicePool(audioProfile != null ? audioProfile.oneShotVoicePoolSize : 16);
        }

        void InitializeLiveMixDefaults()
        {
            for (int i = 0; i < ClimbAudioProfile.AllMixerCategories.Length; i++)
            {
                ClimbAudioCategory category = ClimbAudioProfile.AllMixerCategories[i];
                int index = (int)category;

                liveMix[index] = new LiveMixChannelState
                {
                    category = category,
                    gainDb = category == ClimbAudioCategory.Master ? -2f : 0f,
                    muted = false,
                    solo = false
                };
            }
        }

        void CreateLoopVoices()
        {
            rocketLoop = CreatePersistentLoopVoice(ClimbAudioEventId.RocketLoop, "Loop - Rocket");
            freezeLoop = CreatePersistentLoopVoice(ClimbAudioEventId.FreezeLoop, "Loop - Freeze");
        }

        PersistentLoopVoice CreatePersistentLoopVoice(ClimbAudioEventId loopId, string childName)
        {
            var host = new GameObject(childName);
            host.transform.SetParent(transform, false);

            AudioSource source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = 0f;

            return new PersistentLoopVoice
            {
                loopId = loopId,
                source = source,
                category = ClimbAudioCategory.Powerups
            };
        }

        void RebuildVoicePool(int desiredSize)
        {
            int clampedSize = Mathf.Clamp(desiredSize, 4, 32);

            if (voicePool != null && voicePool.Length == clampedSize)
            {
                return;
            }

            if (voicePoolRoot != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(voicePoolRoot.gameObject);
                }
                else
                {
                    DestroyImmediate(voicePoolRoot.gameObject);
                }
            }

            var rootObject = new GameObject("Audio Voices");
            rootObject.transform.SetParent(transform, false);
            voicePoolRoot = rootObject.transform;

            voicePool = new VoiceSlot[clampedSize];

            for (int i = 0; i < clampedSize; i++)
            {
                var voiceObject = new GameObject("Voice_" + i);
                voiceObject.transform.SetParent(voicePoolRoot, false);

                AudioSource source = voiceObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 0f;

                voicePool[i] = new VoiceSlot
                {
                    source = source,
                    active = false
                };
            }
        }

        public void ApplyProfile(ClimbAudioProfile profile, bool preserveLiveMixOverrides = false)
        {
            InitializeIfNeeded();

            audioProfile = profile;
            appliedProfile = profile;

            if (profile != null)
            {
                profile.EnsureDefaults();
                RebuildVoicePool(profile.oneShotVoicePoolSize);
                CacheMixerGroups(profile.audioMixer);

                if (!preserveLiveMixOverrides)
                {
                    LoadLiveMixFromProfile(profile);
                }
            }
            else
            {
                Array.Clear(cachedMixerGroups, 0, cachedMixerGroups.Length);

                if (!preserveLiveMixOverrides)
                {
                    InitializeLiveMixDefaults();
                    hasUnsavedMixChanges = false;
                }
            }

            ApplyLiveMixToAudioMixer();
            RefreshActiveLoopSettings();
        }

        void CacheMixerGroups(AudioMixer mixer)
        {
            Array.Clear(cachedMixerGroups, 0, cachedMixerGroups.Length);

            if (mixer == null)
            {
                return;
            }

            for (int i = 0; i < ClimbAudioProfile.AllMixerCategories.Length; i++)
            {
                ClimbAudioCategory category = ClimbAudioProfile.AllMixerCategories[i];
                string groupName = ClimbAudioMath.GetMixerGroupName(category);
                AudioMixerGroup[] matches = mixer.FindMatchingGroups(groupName);

                AudioMixerGroup resolvedGroup = null;

                if (matches != null && matches.Length > 0)
                {
                    for (int m = 0; m < matches.Length; m++)
                    {
                        if (matches[m] != null && string.Equals(matches[m].name, groupName, StringComparison.Ordinal))
                        {
                            resolvedGroup = matches[m];
                            break;
                        }
                    }

                    if (resolvedGroup == null)
                    {
                        resolvedGroup = matches[0];
                    }
                }

                cachedMixerGroups[(int)category] = resolvedGroup;
            }
        }

        public AudioMixerGroup GetMixerGroup(ClimbAudioCategory category)
        {
            int index = (int)category;

            if (index < 0 || index >= cachedMixerGroups.Length)
            {
                return null;
            }

            AudioMixerGroup group = cachedMixerGroups[index];

            if (group != null)
            {
                return group;
            }

            return cachedMixerGroups[(int)ClimbAudioCategory.SFX];
        }


        // --- Event Subscription ---

        void SubscribeEvents()
        {
            if (isSubscribed)
            {
                return;
            }

            ClimbAudioEvents.OnLand += HandleLand;
            ClimbAudioEvents.OnSpring += HandleSpring;
            ClimbAudioEvents.OnRocketStart += HandleRocketStart;
            ClimbAudioEvents.OnRocketEnd += HandleRocketEnd;
            ClimbAudioEvents.OnFreezeStart += HandleFreezeStart;
            ClimbAudioEvents.OnFreezeEnd += HandleFreezeEnd;
            ClimbAudioEvents.OnBranchBreak += HandleBranchBreak;
            ClimbAudioEvents.OnEnemyStomp += HandleEnemyStomp;
            ClimbAudioEvents.OnEnemyAnticipation += HandleEnemyAnticipation;
            ClimbAudioEvents.OnProjectileFired += HandleProjectileFired;
            ClimbAudioEvents.OnPlayerKnockback += HandlePlayerKnockback;
            ClimbAudioEvents.OnPlayerDeath += HandlePlayerDeath;
            ClimbAudioEvents.OnDeathImpact += HandleDeathImpact;
            ClimbAudioEvents.OnDeathCauseRevealed += HandleDeathCauseRevealed;
            ClimbAudioEvents.OnDeathResultsPresented += HandleDeathResultsPresented;
            ClimbAudioEvents.OnPatternEntered += HandlePatternEntered;
            ClimbAudioEvents.OnPatternCompleted += HandlePatternCompleted;
            ClimbAudioEvents.OnPauseStateChanged += HandlePauseStateChanged;
            ClimbAudioEvents.OnRunLifecycleReset += HandleRunLifecycleReset;

            isSubscribed = true;
        }

        void UnsubscribeEvents()
        {
            if (!isSubscribed)
            {
                return;
            }

            ClimbAudioEvents.OnLand -= HandleLand;
            ClimbAudioEvents.OnSpring -= HandleSpring;
            ClimbAudioEvents.OnRocketStart -= HandleRocketStart;
            ClimbAudioEvents.OnRocketEnd -= HandleRocketEnd;
            ClimbAudioEvents.OnFreezeStart -= HandleFreezeStart;
            ClimbAudioEvents.OnFreezeEnd -= HandleFreezeEnd;
            ClimbAudioEvents.OnBranchBreak -= HandleBranchBreak;
            ClimbAudioEvents.OnEnemyStomp -= HandleEnemyStomp;
            ClimbAudioEvents.OnEnemyAnticipation -= HandleEnemyAnticipation;
            ClimbAudioEvents.OnProjectileFired -= HandleProjectileFired;
            ClimbAudioEvents.OnPlayerKnockback -= HandlePlayerKnockback;
            ClimbAudioEvents.OnPlayerDeath -= HandlePlayerDeath;
            ClimbAudioEvents.OnDeathImpact -= HandleDeathImpact;
            ClimbAudioEvents.OnDeathCauseRevealed -= HandleDeathCauseRevealed;
            ClimbAudioEvents.OnDeathResultsPresented -= HandleDeathResultsPresented;
            ClimbAudioEvents.OnPatternEntered -= HandlePatternEntered;
            ClimbAudioEvents.OnPatternCompleted -= HandlePatternCompleted;
            ClimbAudioEvents.OnPauseStateChanged -= HandlePauseStateChanged;
            ClimbAudioEvents.OnRunLifecycleReset -= HandleRunLifecycleReset;

            isSubscribed = false;
        }


        // --- Gameplay Event Handlers ---

        void HandleLand(Vector2 position, float impactVelocity, bool isBreakable)
        {
            var context = new ClimbAudioPlayContext
            {
                worldPosition = position,
                impactVelocity = impactVelocity,
                isBreakable = isBreakable
            };

            PlayEventInternal(ClimbAudioEventId.Land, in context, false);
        }

        void HandleSpring(Vector2 position)
        {
            var context = new ClimbAudioPlayContext
            {
                worldPosition = position
            };

            PlayEventInternal(ClimbAudioEventId.Spring, in context, false);
        }

        void HandleRocketStart(Vector2 position)
        {
            var context = new ClimbAudioPlayContext
            {
                worldPosition = position
            };

            PlayEventInternal(ClimbAudioEventId.RocketStart, in context, false);
            StartPersistentLoop(ClimbAudioEventId.RocketLoop, false);
        }

        void HandleRocketEnd(Vector2 position)
        {
            StopPersistentLoop(ClimbAudioEventId.RocketLoop, false, false);

            var context = new ClimbAudioPlayContext
            {
                worldPosition = position
            };

            PlayEventInternal(ClimbAudioEventId.RocketEnd, in context, false);
        }

        void HandleFreezeStart(Vector2 position, float radius)
        {
            var context = new ClimbAudioPlayContext
            {
                worldPosition = position,
                freezeRadius = radius
            };

            PlayEventInternal(ClimbAudioEventId.FreezeStart, in context, false);
            StartPersistentLoop(ClimbAudioEventId.FreezeLoop, false);
        }

        void HandleFreezeEnd()
        {
            StopPersistentLoop(ClimbAudioEventId.FreezeLoop, false, false);

            var context = default(ClimbAudioPlayContext);
            PlayEventInternal(ClimbAudioEventId.FreezeEnd, in context, false);
        }

        void HandleBranchBreak(Vector2 position)
        {
            var context = new ClimbAudioPlayContext
            {
                worldPosition = position
            };

            PlayEventInternal(ClimbAudioEventId.BranchBreak, in context, false);
        }

        void HandleEnemyStomp(Vector2 position, PlatformEnemyType enemyType, int reward)
        {
            var context = new ClimbAudioPlayContext
            {
                worldPosition = position,
                enemyType = enemyType,
                stompReward = reward
            };

            PlayEventInternal(ClimbAudioEventId.EnemyStomp, in context, false);
        }

        void HandleEnemyAnticipation(Vector2 shooterPosition)
        {
            var context = new ClimbAudioPlayContext
            {
                worldPosition = shooterPosition
            };

            PlayEventInternal(ClimbAudioEventId.EnemyAnticipation, in context, false);
        }

        void HandleProjectileFired(Vector2 muzzlePosition)
        {
            var context = new ClimbAudioPlayContext
            {
                worldPosition = muzzlePosition
            };

            PlayEventInternal(ClimbAudioEventId.ProjectileFired, in context, false);
        }

        void HandlePlayerKnockback(Vector2 position)
        {
            var context = new ClimbAudioPlayContext
            {
                worldPosition = position
            };

            PlayEventInternal(ClimbAudioEventId.PlayerKnockback, in context, false);
        }

        void HandlePlayerDeath(int score, float maxHeight)
        {
            // Interrupt any active gameplay powerup loops cleanly on death.
            StopPersistentLoop(ClimbAudioEventId.RocketLoop, false, false);
            StopPersistentLoop(ClimbAudioEventId.FreezeLoop, false, false);

            var context = new ClimbAudioPlayContext
            {
                scoreAtDeath = score,
                maxHeightAtDeath = maxHeight
            };

            if (gameManager != null && gameManager.LastDeathContext.reason != ClimbDeathReason.None)
            {
                context.hasDeathContext = true;
                context.deathContext = gameManager.LastDeathContext;
                context.worldPosition = gameManager.LastDeathContext.impactPosition;
            }

            PlayEventInternal(ClimbAudioEventId.PlayerDeath, in context, false);
        }

        void HandleDeathImpact(ClimbDeathContext deathContext)
        {
            var context = new ClimbAudioPlayContext
            {
                worldPosition = deathContext.impactPosition,
                hasDeathContext = true,
                deathContext = deathContext
            };

            PlayEventInternal(ClimbAudioEventId.DeathImpact, in context, false);
        }

        void HandleDeathCauseRevealed(ClimbDeathContext deathContext)
        {
            var context = new ClimbAudioPlayContext
            {
                worldPosition = deathContext.focusPosition,
                hasDeathContext = true,
                deathContext = deathContext
            };

            PlayEventInternal(ClimbAudioEventId.DeathCauseRevealed, in context, false);
        }

        void HandleDeathResultsPresented(ClimbDeathContext deathContext)
        {
            var context = new ClimbAudioPlayContext
            {
                worldPosition = deathContext.focusPosition,
                hasDeathContext = true,
                deathContext = deathContext
            };

            PlayEventInternal(ClimbAudioEventId.DeathResultsPresented, in context, false);
        }

        void HandlePatternEntered(string patternId, PatternArchetype archetype, float intensity)
        {
            var context = new ClimbAudioPlayContext
            {
                patternId = patternId,
                patternArchetype = archetype,
                patternIntensity = intensity
            };

            PlayEventInternal(ClimbAudioEventId.PatternEntered, in context, false);
        }

        void HandlePatternCompleted(string patternId)
        {
            var context = new ClimbAudioPlayContext
            {
                patternId = patternId
            };

            PlayEventInternal(ClimbAudioEventId.PatternCompleted, in context, false);
        }

        void HandlePauseStateChanged(bool paused)
        {
            gameplayPaused = paused;
            ApplyPauseToOneShotVoices(paused);
            ApplyPauseToPersistentLoop(rocketLoop, paused);
            ApplyPauseToPersistentLoop(freezeLoop, paused);
        }

        void HandleRunLifecycleReset()
        {
            gameplayPaused = false;
            recentPlayerDeathClipCount = 0;

            StopPersistentLoop(ClimbAudioEventId.RocketLoop, true, false);
            StopPersistentLoop(ClimbAudioEventId.FreezeLoop, true, false);
            StopGameplayOneShots();
        }


        // --- Dedicated Audition API (Does Not Trigger Gameplay Events) ---

        public ClimbAudioPlaybackOutcome AuditionEvent(ClimbAudioEventId eventId, in ClimbAudioPlayContext context)
        {
            InitializeIfNeeded();

            if (appliedProfile != audioProfile)
            {
                ApplyProfile(audioProfile, true);
            }

            if (ClimbAudioMath.IsPersistentLoop(eventId))
            {
                return StartPersistentLoop(eventId, true);
            }

            return PlayEventInternal(eventId, in context, true);
        }

        public ClimbAudioPlaybackOutcome AuditionLayer(
            ClimbAudioEventEntry entry,
            ClimbAudioLayerConfig layer,
            in ClimbAudioPlayContext context)
        {
            InitializeIfNeeded();

            if (appliedProfile != audioProfile)
            {
                ApplyProfile(audioProfile, true);
            }

            if (entry == null || layer == null || !layer.HasValidVariation)
            {
                return ClimbAudioPlaybackOutcome.SkippedNoClipAssigned;
            }

            ClimbAudioClipVariation variation = SelectVariation(layer, out _);

            if (variation == null || variation.clip == null)
            {
                return ClimbAudioPlaybackOutcome.SkippedNoClipAssigned;
            }

            float totalGainDb = ComputeEventBaseGain(entry, in context, null) +
                layer.gainDb +
                SampleRandomRange(layer.randomGainMinDb, layer.randomGainMaxDb) +
                variation.gainOffsetDb;

            float totalPitchSt = ComputeEventBasePitch(entry, in context, null) +
                layer.pitchSemitones +
                SampleRandomRange(layer.randomPitchMinSemitones, layer.randomPitchMaxSemitones) +
                variation.pitchOffsetSemitones;

            float totalDelay = Mathf.Max(0f, entry.delaySeconds + layer.delaySeconds);

            VoiceSlot slot = AcquireVoice(entry, totalGainDb, true);

            if (slot == null)
            {
                return ClimbAudioPlaybackOutcome.SkippedVoiceLimit;
            }

            TriggerVoice(
                slot,
                entry,
                variation.clip,
                totalGainDb,
                totalPitchSt,
                totalDelay,
                context.worldPosition,
                true
            );

            return ClimbAudioPlaybackOutcome.Played;
        }

        public ClimbAudioPlaybackOutcome AuditionSingleClip(
            AudioClip clip,
            ClimbAudioCategory category,
            float gainDb,
            float pitchSemitones)
        {
            InitializeIfNeeded();

            if (clip == null)
            {
                return ClimbAudioPlaybackOutcome.SkippedNoClipAssigned;
            }

            if (appliedProfile != audioProfile)
            {
                ApplyProfile(audioProfile, true);
            }

            VoiceSlot slot = AcquireUnrestrictedAuditionVoice();

            if (slot == null)
            {
                return ClimbAudioPlaybackOutcome.SkippedVoiceLimit;
            }

            AudioSource source = slot.source;
            source.Stop();
            source.clip = clip;
            source.outputAudioMixerGroup = GetMixerGroup(category);
            source.volume = ClimbAudioMath.EventGainDbToSourceVolume(gainDb, HasActiveMixer);
            source.pitch = ClimbAudioMath.SemitonesToPitchRatio(pitchSemitones);
            source.spatialBlend = 0f;
            source.panStereo = 0f;
            source.priority = 64;
            source.Play();

            double dspNow = AudioSettings.dspTime;
            double duration = clip.length / Mathf.Max(0.1f, Mathf.Abs(source.pitch));

            slot.eventId = ClimbAudioEventId.Land;
            slot.category = category;
            slot.priority = 64;
            slot.startDspTime = dspNow;
            slot.scheduledEndDspTime = dspNow + duration + 0.05;
            slot.appliedGainDb = gainDb;
            slot.active = true;
            slot.isAudition = true;
            slot.pausedByGameplay = false;

            return ClimbAudioPlaybackOutcome.Played;
        }

        public void StopAuditionPlayback()
        {
            if (voicePool != null)
            {
                for (int i = 0; i < voicePool.Length; i++)
                {
                    VoiceSlot slot = voicePool[i];

                    if (slot != null && slot.active && slot.isAudition)
                    {
                        slot.source.Stop();
                        slot.active = false;
                        slot.isAudition = false;
                    }
                }
            }

            if (rocketLoop != null && rocketLoop.isAudition)
            {
                StopPersistentLoop(ClimbAudioEventId.RocketLoop, true, true);
            }

            if (freezeLoop != null && freezeLoop.isAudition)
            {
                StopPersistentLoop(ClimbAudioEventId.FreezeLoop, true, true);
            }
        }

        public void StopAllPlayback(bool immediate)
        {
            if (voicePool != null)
            {
                for (int i = 0; i < voicePool.Length; i++)
                {
                    VoiceSlot slot = voicePool[i];

                    if (slot != null && slot.source != null)
                    {
                        slot.source.Stop();
                        slot.active = false;
                        slot.pausedByGameplay = false;
                        slot.isAudition = false;
                    }
                }
            }

            StopPersistentLoop(ClimbAudioEventId.RocketLoop, immediate, false);
            StopPersistentLoop(ClimbAudioEventId.FreezeLoop, immediate, false);
        }


        // --- Core One-Shot Resolution & Playback ---

        ClimbAudioPlaybackOutcome PlayEventInternal(
            ClimbAudioEventId eventId,
            in ClimbAudioPlayContext context,
            bool isAudition)
        {
            int eventIndex = (int)eventId;

            if (!isAudition && eventIndex >= 0 && eventIndex < eventTriggerCounts.Length)
            {
                eventTriggerCounts[eventIndex]++;
            }

            if (audioProfile == null)
            {
                RecordMonitorEvent(
                    eventId,
                    in context,
                    string.Empty,
                    0f,
                    0f,
                    ClimbAudioPlaybackOutcome.SkippedNoProfile,
                    "No ClimbAudioProfile assigned",
                    isAudition
                );
                return ClimbAudioPlaybackOutcome.SkippedNoProfile;
            }

            if (appliedProfile != audioProfile)
            {
                ApplyProfile(audioProfile, true);
            }

            ClimbAudioEventEntry entry = audioProfile.GetEventEntry(eventId);

            if (entry == null)
            {
                RecordMonitorEvent(
                    eventId,
                    in context,
                    string.Empty,
                    0f,
                    0f,
                    ClimbAudioPlaybackOutcome.SkippedNoClipAssigned,
                    "Event missing from profile",
                    isAudition
                );
                return ClimbAudioPlaybackOutcome.SkippedNoClipAssigned;
            }

            if (!entry.enabled)
            {
                RecordMonitorEvent(
                    eventId,
                    in context,
                    string.Empty,
                    entry.gainDb,
                    entry.pitchSemitones,
                    ClimbAudioPlaybackOutcome.SkippedEventDisabled,
                    "Event disabled",
                    isAudition
                );
                return ClimbAudioPlaybackOutcome.SkippedEventDisabled;
            }

            if (entry.mute)
            {
                RecordMonitorEvent(
                    eventId,
                    in context,
                    string.Empty,
                    entry.gainDb,
                    entry.pitchSemitones,
                    ClimbAudioPlaybackOutcome.SkippedEventMuted,
                    "Event muted",
                    isAudition
                );
                return ClimbAudioPlaybackOutcome.SkippedEventMuted;
            }


            // Evaluate cooldown and event-level probability

            double now = Time.unscaledTimeAsDouble;

            if (!isAudition && entry.minRetriggerInterval > 0f)
            {
                double elapsedSinceLast = now - lastEventPlayedTime[eventIndex];

                if (elapsedSinceLast < entry.minRetriggerInterval)
                {
                    RecordMonitorEvent(
                        eventId,
                        in context,
                        string.Empty,
                        entry.gainDb,
                        entry.pitchSemitones,
                        ClimbAudioPlaybackOutcome.SkippedCooldown,
                        "Retrigger cooldown active",
                        isAudition
                    );
                    return ClimbAudioPlaybackOutcome.SkippedCooldown;
                }
            }

            if (entry.probability < 0.9999f && audioRandom.NextDouble() > entry.probability)
            {
                RecordMonitorEvent(
                    eventId,
                    in context,
                    string.Empty,
                    entry.gainDb,
                    entry.pitchSemitones,
                    ClimbAudioPlaybackOutcome.SkippedProbability,
                    "Event probability roll skipped",
                    isAudition
                );
                return ClimbAudioPlaybackOutcome.SkippedProbability;
            }


            // Resolve active layer list (context override or fallback base layers)

            ClimbAudioContextOverride activeOverride = ResolveContextOverride(entry, in context);
            List<ClimbAudioLayerConfig> activeLayers =
                activeOverride != null ? activeOverride.layers : entry.layers;

            if (activeLayers == null || activeLayers.Count == 0)
            {
                RecordMonitorEvent(
                    eventId,
                    in context,
                    string.Empty,
                    entry.gainDb,
                    entry.pitchSemitones,
                    ClimbAudioPlaybackOutcome.SkippedNoClipAssigned,
                    "No layers configured",
                    isAudition
                );
                return ClimbAudioPlaybackOutcome.SkippedNoClipAssigned;
            }

            float eventGainDb = ComputeEventBaseGain(entry, in context, activeOverride);
            float eventPitchSt = ComputeEventBasePitch(entry, in context, activeOverride);

            bool isPlayerDeathEvent = eventId == ClimbAudioEventId.PlayerDeath && !isAudition;
            bool checkDeathImpactDuplicate =
                eventId == ClimbAudioEventId.DeathImpact &&
                !isAudition &&
                recentPlayerDeathClipCount > 0 &&
                (now - recentPlayerDeathTime) <= DeathDuplicateWindowSeconds;

            if (isPlayerDeathEvent)
            {
                recentPlayerDeathClipCount = 0;
                recentPlayerDeathTime = now;
            }


            // Trigger each eligible layer

            int layersPlayed = 0;
            int validLayersFound = 0;
            bool skippedByDuplicateDeath = false;
            bool skippedByVoiceLimit = false;
            bool skippedByLayerProbability = false;
            float firstPlayedGainDb = eventGainDb;
            float firstPlayedPitchSt = eventPitchSt;
            string playedClipSummary = string.Empty;

            for (int i = 0; i < activeLayers.Count; i++)
            {
                ClimbAudioLayerConfig layer = activeLayers[i];

                if (layer == null || !layer.enabled || !layer.HasValidVariation)
                {
                    continue;
                }

                validLayersFound++;

                if (layer.probability < 0.9999f && audioRandom.NextDouble() > layer.probability)
                {
                    skippedByLayerProbability = true;
                    continue;
                }

                ClimbAudioClipVariation variation = SelectVariation(layer, out _);

                if (variation == null || variation.clip == null)
                {
                    continue;
                }

                if (checkDeathImpactDuplicate && WasRecentlyPlayedByPlayerDeath(variation.clip))
                {
                    skippedByDuplicateDeath = true;
                    continue;
                }

                float layerGainDb =
                    eventGainDb +
                    layer.gainDb +
                    SampleRandomRange(layer.randomGainMinDb, layer.randomGainMaxDb) +
                    variation.gainOffsetDb;

                float layerPitchSt =
                    eventPitchSt +
                    layer.pitchSemitones +
                    SampleRandomRange(layer.randomPitchMinSemitones, layer.randomPitchMaxSemitones) +
                    variation.pitchOffsetSemitones;

                float totalDelay = Mathf.Max(0f, entry.delaySeconds + layer.delaySeconds);

                VoiceSlot slot = AcquireVoice(entry, layerGainDb, isAudition);

                if (slot == null)
                {
                    skippedByVoiceLimit = true;
                    continue;
                }

                TriggerVoice(
                    slot,
                    entry,
                    variation.clip,
                    layerGainDb,
                    layerPitchSt,
                    totalDelay,
                    context.worldPosition,
                    isAudition
                );

                if (isPlayerDeathEvent && recentPlayerDeathClipCount < recentPlayerDeathClips.Length)
                {
                    recentPlayerDeathClips[recentPlayerDeathClipCount] = variation.clip;
                    recentPlayerDeathClipCount++;
                }

                if (layersPlayed == 0)
                {
                    firstPlayedGainDb = layerGainDb;
                    firstPlayedPitchSt = layerPitchSt;
                }

                if (monitoringEnabled && !MonitoringPaused)
                {
                    if (string.IsNullOrEmpty(playedClipSummary))
                    {
                        playedClipSummary = variation.clip.name;
                    }
                    else
                    {
                        playedClipSummary += " + " + variation.clip.name;
                    }
                }

                layersPlayed++;
            }


            // Determine outcome and record live diagnostic entry

            ClimbAudioPlaybackOutcome outcome;
            string detail = string.Empty;

            if (layersPlayed > 0)
            {
                if (!isAudition)
                {
                    lastEventPlayedTime[eventIndex] = now;
                }

                outcome = ClimbAudioPlaybackOutcome.Played;

                if (monitoringEnabled && !MonitoringPaused && activeOverride != null)
                {
                    detail = "Override: " + activeOverride.displayLabel;
                }
            }
            else if (validLayersFound == 0)
            {
                outcome = ClimbAudioPlaybackOutcome.SkippedNoClipAssigned;
                detail = "No AudioClip assigned";
            }
            else if (skippedByDuplicateDeath)
            {
                outcome = ClimbAudioPlaybackOutcome.SkippedDuplicateDeathClip;
                detail = "Same AudioClip already played on PlayerDeath";
            }
            else if (skippedByVoiceLimit)
            {
                outcome = ClimbAudioPlaybackOutcome.SkippedVoiceLimit;
                detail = "Voice limit reached";
            }
            else if (skippedByLayerProbability)
            {
                outcome = ClimbAudioPlaybackOutcome.SkippedProbability;
                detail = "Layer probability skipped";
            }
            else
            {
                outcome = ClimbAudioPlaybackOutcome.SkippedNoClipAssigned;
            }

            RecordMonitorEvent(
                eventId,
                in context,
                playedClipSummary,
                firstPlayedGainDb,
                firstPlayedPitchSt,
                outcome,
                detail,
                isAudition
            );

            return outcome;
        }

        ClimbAudioContextOverride ResolveContextOverride(
            ClimbAudioEventEntry entry,
            in ClimbAudioPlayContext context)
        {
            if (entry.contextOverrides == null || entry.contextOverrides.Count == 0)
            {
                return null;
            }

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

        float ComputeEventBaseGain(
            ClimbAudioEventEntry entry,
            in ClimbAudioPlayContext context,
            ClimbAudioContextOverride activeOverride)
        {
            float gainDb = entry.gainDb + SampleRandomRange(entry.randomGainMinDb, entry.randomGainMaxDb);

            if (activeOverride != null)
            {
                gainDb += activeOverride.gainOffsetDb;
            }

            EvaluateParameterOffsets(entry, in context, out float paramGainDb, out _);
            return gainDb + paramGainDb;
        }

        float ComputeEventBasePitch(
            ClimbAudioEventEntry entry,
            in ClimbAudioPlayContext context,
            ClimbAudioContextOverride activeOverride)
        {
            float pitchSt =
                entry.pitchSemitones +
                SampleRandomRange(entry.randomPitchMinSemitones, entry.randomPitchMaxSemitones);

            if (activeOverride != null)
            {
                pitchSt += activeOverride.pitchOffsetSemitones;
            }

            EvaluateParameterOffsets(entry, in context, out _, out float paramPitchSt);
            return pitchSt + paramPitchSt;
        }

        static void EvaluateParameterOffsets(
            ClimbAudioEventEntry entry,
            in ClimbAudioPlayContext context,
            out float gainOffsetDb,
            out float pitchOffsetSemitones)
        {
            gainOffsetDb = 0f;
            pitchOffsetSemitones = 0f;

            if (entry.parameterMapping == null || !entry.parameterMapping.enabled)
            {
                return;
            }

            switch (entry.eventId)
            {
                case ClimbAudioEventId.Land:
                    entry.parameterMapping.Evaluate(
                        context.impactVelocity,
                        out gainOffsetDb,
                        out pitchOffsetSemitones
                    );
                    break;

                case ClimbAudioEventId.FreezeStart:
                    entry.parameterMapping.Evaluate(
                        context.freezeRadius,
                        out gainOffsetDb,
                        out pitchOffsetSemitones
                    );
                    break;

                case ClimbAudioEventId.PatternEntered:
                    entry.parameterMapping.Evaluate(
                        context.patternIntensity,
                        out gainOffsetDb,
                        out pitchOffsetSemitones
                    );
                    break;
            }
        }

        ClimbAudioClipVariation SelectVariation(ClimbAudioLayerConfig layer, out int selectedIndex)
        {
            selectedIndex = -1;

            if (layer.variations == null || layer.variations.Count == 0)
            {
                return null;
            }

            if (!variationStates.TryGetValue(layer, out VariationState state))
            {
                state = new VariationState();
                variationStates[layer] = state;
            }

            int validCount = 0;
            int singleValidIndex = -1;

            for (int i = 0; i < layer.variations.Count; i++)
            {
                ClimbAudioClipVariation candidate = layer.variations[i];

                if (candidate != null && candidate.IsValid)
                {
                    validCount++;
                    singleValidIndex = i;
                }
            }

            if (validCount == 0)
            {
                return null;
            }

            if (validCount == 1)
            {
                selectedIndex = singleValidIndex;
                state.lastIndex = selectedIndex;
                return layer.variations[selectedIndex];
            }

            bool avoidLast = layer.preventImmediateRepeat && state.lastIndex >= 0;

            if (layer.selectionMode == ClimbAudioSelectionMode.Sequential)
            {
                int count = layer.variations.Count;

                for (int step = 0; step < count; step++)
                {
                    int candidateIndex = (state.sequentialCursor + step) % count;
                    ClimbAudioClipVariation candidate = layer.variations[candidateIndex];

                    if (candidate != null && candidate.IsValid)
                    {
                        selectedIndex = candidateIndex;
                        state.sequentialCursor = (candidateIndex + 1) % count;
                        state.lastIndex = selectedIndex;
                        return candidate;
                    }
                }
            }
            else if (layer.selectionMode == ClimbAudioSelectionMode.Random)
            {
                int eligibleCount = 0;

                for (int i = 0; i < layer.variations.Count; i++)
                {
                    ClimbAudioClipVariation candidate = layer.variations[i];

                    if (candidate != null && candidate.IsValid && (!avoidLast || i != state.lastIndex))
                    {
                        eligibleCount++;
                    }
                }

                int pick = audioRandom.Next(0, Mathf.Max(1, eligibleCount));
                int seen = 0;

                for (int i = 0; i < layer.variations.Count; i++)
                {
                    ClimbAudioClipVariation candidate = layer.variations[i];

                    if (candidate != null && candidate.IsValid && (!avoidLast || i != state.lastIndex))
                    {
                        if (seen == pick)
                        {
                            selectedIndex = i;
                            state.lastIndex = selectedIndex;
                            return candidate;
                        }

                        seen++;
                    }
                }
            }
            else
            {
                double totalWeight = 0.0;

                for (int i = 0; i < layer.variations.Count; i++)
                {
                    ClimbAudioClipVariation candidate = layer.variations[i];

                    if (candidate != null && candidate.IsValid && (!avoidLast || i != state.lastIndex))
                    {
                        totalWeight += Mathf.Max(0.01f, candidate.weight);
                    }
                }

                double roll = audioRandom.NextDouble() * totalWeight;
                double cumulative = 0.0;

                for (int i = 0; i < layer.variations.Count; i++)
                {
                    ClimbAudioClipVariation candidate = layer.variations[i];

                    if (candidate != null && candidate.IsValid && (!avoidLast || i != state.lastIndex))
                    {
                        cumulative += Mathf.Max(0.01f, candidate.weight);

                        if (roll <= cumulative)
                        {
                            selectedIndex = i;
                            state.lastIndex = selectedIndex;
                            return candidate;
                        }
                    }
                }
            }

            selectedIndex = singleValidIndex;
            state.lastIndex = selectedIndex;
            return layer.variations[selectedIndex];
        }

        bool WasRecentlyPlayedByPlayerDeath(AudioClip clip)
        {
            if (clip == null)
            {
                return false;
            }

            for (int i = 0; i < recentPlayerDeathClipCount; i++)
            {
                if (recentPlayerDeathClips[i] == clip)
                {
                    return true;
                }
            }

            return false;
        }

        float SampleRandomRange(float min, float max)
        {
            if (Mathf.Approximately(min, max))
            {
                return min;
            }

            float low = Mathf.Min(min, max);
            float high = Mathf.Max(min, max);

            return low + (float)audioRandom.NextDouble() * (high - low);
        }


        // --- Bounded Voice Pool & Stealing ---

        VoiceSlot AcquireVoice(ClimbAudioEventEntry entry, float incomingGainDb, bool isAudition)
        {
            if (voicePool == null || voicePool.Length == 0)
            {
                return null;
            }

            int eventActiveCount = 0;

            for (int i = 0; i < voicePool.Length; i++)
            {
                VoiceSlot slot = voicePool[i];

                if (slot.active && slot.eventId == entry.eventId && slot.isAudition == isAudition)
                {
                    eventActiveCount++;
                }
            }

            if (eventActiveCount >= entry.maxSimultaneousVoices)
            {
                return StealVoice(entry, incomingGainDb, true, isAudition);
            }

            for (int i = 0; i < voicePool.Length; i++)
            {
                if (!voicePool[i].active)
                {
                    return voicePool[i];
                }
            }

            return StealVoice(entry, incomingGainDb, false, isAudition);
        }

        VoiceSlot StealVoice(
            ClimbAudioEventEntry entry,
            float incomingGainDb,
            bool restrictToSameEvent,
            bool isAudition)
        {
            if (entry.voiceStealing == ClimbAudioVoiceStealing.RejectNew)
            {
                return null;
            }

            VoiceSlot bestCandidate = null;

            for (int i = 0; i < voicePool.Length; i++)
            {
                VoiceSlot candidate = voicePool[i];

                if (!candidate.active)
                {
                    if (restrictToSameEvent)
                    {
                        continue;
                    }

                    return candidate;
                }

                if (restrictToSameEvent && (candidate.eventId != entry.eventId || candidate.isAudition != isAudition))
                {
                    continue;
                }

                // Protect strictly higher-priority events (e.g. PlayerDeath) from being stolen
                // by lower-priority sounds (e.g. Landing) when the global voice pool is full.
                if (!restrictToSameEvent && candidate.priority < entry.priority)
                {
                    continue;
                }

                if (bestCandidate == null)
                {
                    bestCandidate = candidate;
                    continue;
                }

                if (entry.voiceStealing == ClimbAudioVoiceStealing.StealOldest)
                {
                    if (candidate.startDspTime < bestCandidate.startDspTime)
                    {
                        bestCandidate = candidate;
                    }
                }
                else if (entry.voiceStealing == ClimbAudioVoiceStealing.StealQuietest)
                {
                    if (candidate.appliedGainDb < bestCandidate.appliedGainDb)
                    {
                        bestCandidate = candidate;
                    }
                }
                else
                {
                    // StealLowestPriority (higher numeric priority = less important in Unity)
                    bool lowerPriority = candidate.priority > bestCandidate.priority;
                    bool samePriorityOlder =
                        candidate.priority == bestCandidate.priority &&
                        candidate.startDspTime < bestCandidate.startDspTime;

                    if (lowerPriority || samePriorityOlder)
                    {
                        bestCandidate = candidate;
                    }
                }
            }

            if (bestCandidate != null &&
                entry.voiceStealing == ClimbAudioVoiceStealing.StealQuietest &&
                !restrictToSameEvent &&
                bestCandidate.appliedGainDb > incomingGainDb)
            {
                return null;
            }

            return bestCandidate;
        }

        VoiceSlot AcquireUnrestrictedAuditionVoice()
        {
            if (voicePool == null || voicePool.Length == 0)
            {
                return null;
            }

            VoiceSlot oldest = voicePool[0];

            for (int i = 0; i < voicePool.Length; i++)
            {
                if (!voicePool[i].active)
                {
                    return voicePool[i];
                }

                if (voicePool[i].startDspTime < oldest.startDspTime)
                {
                    oldest = voicePool[i];
                }
            }

            return oldest;
        }

        void TriggerVoice(
            VoiceSlot slot,
            ClimbAudioEventEntry entry,
            AudioClip clip,
            float totalGainDb,
            float totalPitchSemitones,
            float delaySeconds,
            Vector2 worldPosition,
            bool isAudition)
        {
            AudioSource source = slot.source;
            source.Stop();

            source.clip = clip;
            source.outputAudioMixerGroup = GetMixerGroup(entry.category);
            source.volume = ClimbAudioMath.EventGainDbToSourceVolume(totalGainDb, HasActiveMixer);
            source.pitch = ClimbAudioMath.SemitonesToPitchRatio(totalPitchSemitones);
            source.priority = Mathf.Clamp(entry.priority, 0, 256);
            source.panStereo = Mathf.Clamp(entry.stereoPan, -1f, 1f);

            if (entry.spatialize && !isAudition)
            {
                source.spatialBlend = Mathf.Clamp01(entry.spatialBlend);
                source.transform.position = new Vector3(worldPosition.x, worldPosition.y, 0f);
            }
            else
            {
                source.spatialBlend = 0f;
                source.transform.localPosition = Vector3.zero;
            }

            double dspNow = AudioSettings.dspTime;
            double playStart = dspNow + Mathf.Max(0f, delaySeconds);
            double clipDuration = clip.length / Mathf.Max(0.1f, Mathf.Abs(source.pitch));

            if (delaySeconds > 0.001f)
            {
                source.PlayScheduled(playStart);
            }
            else
            {
                source.Play();
            }

            slot.eventId = entry.eventId;
            slot.category = entry.category;
            slot.priority = entry.priority;
            slot.startDspTime = playStart;
            slot.scheduledEndDspTime = playStart + clipDuration + 0.05;
            slot.appliedGainDb = totalGainDb;
            slot.active = true;
            slot.isAudition = isAudition;
            slot.pausedByGameplay = false;
        }

        void UpdateVoicePool(double dspNow)
        {
            if (voicePool == null)
            {
                return;
            }

            for (int i = 0; i < voicePool.Length; i++)
            {
                VoiceSlot slot = voicePool[i];

                if (!slot.active || slot.pausedByGameplay)
                {
                    continue;
                }

                if (dspNow >= slot.scheduledEndDspTime && !slot.source.isPlaying)
                {
                    slot.active = false;
                    slot.isAudition = false;
                }
            }
        }

        void ApplyPauseToOneShotVoices(bool paused)
        {
            if (voicePool == null)
            {
                return;
            }

            for (int i = 0; i < voicePool.Length; i++)
            {
                VoiceSlot slot = voicePool[i];

                if (!slot.active || slot.isAudition)
                {
                    continue;
                }

                if (slot.category == ClimbAudioCategory.DeathAndCinematics || slot.category == ClimbAudioCategory.UI)
                {
                    continue;
                }

                if (paused)
                {
                    slot.source.Pause();
                    slot.pausedByGameplay = true;
                }
                else if (slot.pausedByGameplay)
                {
                    slot.source.UnPause();
                    slot.pausedByGameplay = false;
                }
            }
        }

        void StopGameplayOneShots()
        {
            if (voicePool == null)
            {
                return;
            }

            for (int i = 0; i < voicePool.Length; i++)
            {
                VoiceSlot slot = voicePool[i];

                if (!slot.active || slot.isAudition)
                {
                    continue;
                }

                slot.source.Stop();
                slot.active = false;
                slot.pausedByGameplay = false;
            }
        }


        // --- Persistent Loop Ownership & Fade Management ---

        ClimbAudioPlaybackOutcome StartPersistentLoop(ClimbAudioEventId loopId, bool isAudition)
        {
            PersistentLoopVoice voice = GetLoopVoice(loopId);

            if (voice == null)
            {
                return ClimbAudioPlaybackOutcome.SkippedNoClipAssigned;
            }

            if (audioProfile == null)
            {
                return ClimbAudioPlaybackOutcome.SkippedNoProfile;
            }

            ClimbAudioLoopConfig config = audioProfile.GetLoopConfig(loopId);

            if (config == null || !config.enabled)
            {
                RecordLoopMonitorEvent(loopId, null, 0f, 0f, ClimbAudioPlaybackOutcome.SkippedEventDisabled, isAudition);
                return ClimbAudioPlaybackOutcome.SkippedEventDisabled;
            }

            if (config.mute)
            {
                RecordLoopMonitorEvent(loopId, config.clip, config.gainDb, config.pitchSemitones, ClimbAudioPlaybackOutcome.SkippedEventMuted, isAudition);
                return ClimbAudioPlaybackOutcome.SkippedEventMuted;
            }

            if (config.clip == null)
            {
                RecordLoopMonitorEvent(loopId, null, config.gainDb, config.pitchSemitones, ClimbAudioPlaybackOutcome.SkippedNoClipAssigned, isAudition);
                return ClimbAudioPlaybackOutcome.SkippedNoClipAssigned;
            }

            if (!isAudition)
            {
                eventTriggerCounts[(int)loopId]++;
            }

            bool alreadyPlayingSameClip =
                voice.logicallyActive &&
                voice.source.isPlaying &&
                voice.source.clip == config.clip;

            voice.activeConfig = config;
            voice.category = config.category;
            voice.isAudition = isAudition;
            voice.fadingOut = false;
            voice.fadingOutForPause = false;
            voice.pausedByGameplay = false;

            ApplyLoopSourceParameters(voice, config);

            if (alreadyPlayingSameClip && !config.restartOnRetrigger)
            {
                RecordLoopMonitorEvent(loopId, config.clip, config.gainDb, config.pitchSemitones, ClimbAudioPlaybackOutcome.LoopUpdated, isAudition);
                return ClimbAudioPlaybackOutcome.LoopUpdated;
            }

            voice.logicallyActive = true;
            voice.source.Stop();
            voice.source.clip = config.clip;
            voice.source.time = 0f;

            if (config.fadeInSeconds <= 0.001f)
            {
                voice.currentFade = 1f;
                voice.source.volume = voice.currentTargetVolume;
            }
            else
            {
                voice.currentFade = 0f;
                voice.source.volume = 0f;
            }

            voice.source.Play();

            RecordLoopMonitorEvent(loopId, config.clip, config.gainDb, config.pitchSemitones, ClimbAudioPlaybackOutcome.LoopStarted, isAudition);
            return ClimbAudioPlaybackOutcome.LoopStarted;
        }

        void StopPersistentLoop(ClimbAudioEventId loopId, bool immediate, bool isAudition)
        {
            PersistentLoopVoice voice = GetLoopVoice(loopId);

            if (voice == null || voice.source == null)
            {
                return;
            }

            bool wasActive = voice.logicallyActive || voice.source.isPlaying;

            voice.logicallyActive = false;
            voice.pausedByGameplay = false;
            voice.fadingOutForPause = false;

            if (!wasActive)
            {
                voice.fadingOut = false;
                voice.currentFade = 0f;
                voice.source.volume = 0f;
                return;
            }

            float fadeOut = voice.activeConfig != null ? voice.activeConfig.fadeOutSeconds : 0.15f;

            if (immediate || fadeOut <= 0.001f)
            {
                voice.fadingOut = false;
                voice.currentFade = 0f;
                voice.source.volume = 0f;
                voice.source.Stop();
                voice.isAudition = false;
            }
            else
            {
                voice.fadingOut = true;
            }

            AudioClip clip = voice.activeConfig != null ? voice.activeConfig.clip : voice.source.clip;
            float gainDb = voice.activeConfig != null ? voice.activeConfig.gainDb : 0f;
            float pitchSt = voice.activeConfig != null ? voice.activeConfig.pitchSemitones : 0f;

            RecordLoopMonitorEvent(loopId, clip, gainDb, pitchSt, ClimbAudioPlaybackOutcome.LoopStopped, isAudition);
        }

        void ApplyLoopSourceParameters(PersistentLoopVoice voice, ClimbAudioLoopConfig config)
        {
            voice.currentTargetVolume = ClimbAudioMath.EventGainDbToSourceVolume(config.gainDb, HasActiveMixer);
            voice.source.outputAudioMixerGroup = GetMixerGroup(config.category);
            voice.source.pitch = ClimbAudioMath.SemitonesToPitchRatio(config.pitchSemitones);
            voice.source.panStereo = Mathf.Clamp(config.stereoPan, -1f, 1f);
            voice.source.spatialBlend = 0f;
            voice.source.loop = true;
            voice.source.priority = 64;
        }

        void RefreshActiveLoopSettings()
        {
            RefreshSingleLoop(rocketLoop);
            RefreshSingleLoop(freezeLoop);
        }

        void RefreshSingleLoop(PersistentLoopVoice voice)
        {
            if (voice == null || audioProfile == null)
            {
                return;
            }

            ClimbAudioLoopConfig config = audioProfile.GetLoopConfig(voice.loopId);

            if (config == null)
            {
                return;
            }

            voice.activeConfig = config;

            if (voice.logicallyActive || voice.fadingOut)
            {
                ApplyLoopSourceParameters(voice, config);
                voice.source.volume = voice.currentTargetVolume * voice.currentFade;
            }
        }

        void ApplyPauseToPersistentLoop(PersistentLoopVoice voice, bool paused)
        {
            if (voice == null || voice.isAudition || (!voice.logicallyActive && !voice.pausedByGameplay))
            {
                return;
            }

            ClimbAudioLoopPauseBehavior behavior = voice.activeConfig != null
                ? voice.activeConfig.pauseBehavior
                : ClimbAudioLoopPauseBehavior.FadeOutAndPause;

            if (behavior == ClimbAudioLoopPauseBehavior.KeepPlaying)
            {
                return;
            }

            if (paused)
            {
                if (behavior == ClimbAudioLoopPauseBehavior.Pause)
                {
                    voice.source.Pause();
                    voice.pausedByGameplay = true;
                }
                else
                {
                    voice.fadingOutForPause = true;
                }
            }
            else
            {
                voice.fadingOutForPause = false;

                if (voice.pausedByGameplay)
                {
                    voice.source.UnPause();
                    voice.pausedByGameplay = false;
                }
            }
        }

        void UpdatePersistentLoop(PersistentLoopVoice voice, float unscaledDelta)
        {
            if (voice == null || voice.source == null)
            {
                return;
            }

            if (voice.pausedByGameplay)
            {
                return;
            }

            if (voice.fadingOut || voice.fadingOutForPause)
            {
                float fadeOut = voice.activeConfig != null ? Mathf.Max(0.01f, voice.activeConfig.fadeOutSeconds) : 0.15f;
                voice.currentFade = Mathf.MoveTowards(voice.currentFade, 0f, unscaledDelta / fadeOut);
                voice.source.volume = voice.currentTargetVolume * voice.currentFade;

                if (voice.currentFade <= 0.0001f)
                {
                    voice.currentFade = 0f;
                    voice.source.volume = 0f;

                    if (voice.fadingOutForPause)
                    {
                        voice.fadingOutForPause = false;
                        voice.pausedByGameplay = true;
                        voice.source.Pause();
                    }
                    else
                    {
                        voice.fadingOut = false;
                        voice.source.Stop();
                        voice.isAudition = false;
                    }
                }

                return;
            }

            if (!voice.logicallyActive)
            {
                return;
            }

            if (voice.activeConfig != null)
            {
                // Keep Play Mode live edits to loop gain/pitch responsive immediately.
                ApplyLoopSourceParameters(voice, voice.activeConfig);
            }

            if (voice.currentFade < 1f)
            {
                float fadeIn = voice.activeConfig != null ? voice.activeConfig.fadeInSeconds : 0.08f;

                if (fadeIn <= 0.001f)
                {
                    voice.currentFade = 1f;
                }
                else
                {
                    voice.currentFade = Mathf.MoveTowards(voice.currentFade, 1f, unscaledDelta / fadeIn);
                }
            }

            voice.source.volume = voice.currentTargetVolume * voice.currentFade;
        }

        PersistentLoopVoice GetLoopVoice(ClimbAudioEventId loopId)
        {
            if (loopId == ClimbAudioEventId.RocketLoop)
            {
                return rocketLoop;
            }

            if (loopId == ClimbAudioEventId.FreezeLoop)
            {
                return freezeLoop;
            }

            return null;
        }


        // --- Live Mixer Control (Non-Destructive Play Mode Mixing) ---

        public void LoadLiveMixFromProfile(ClimbAudioProfile profile)
        {
            InitializeLiveMixDefaults();

            if (profile != null && profile.categoryMixes != null)
            {
                for (int i = 0; i < profile.categoryMixes.Count; i++)
                {
                    ClimbAudioCategoryMix sourceMix = profile.categoryMixes[i];

                    if (sourceMix == null)
                    {
                        continue;
                    }

                    int index = (int)sourceMix.category;

                    if (index >= 0 && index < liveMix.Length)
                    {
                        liveMix[index] = new LiveMixChannelState
                        {
                            category = sourceMix.category,
                            gainDb = Mathf.Clamp(
                                sourceMix.gainDb,
                                ClimbAudioMath.MinMixerGainDb,
                                ClimbAudioMath.MaxMixerGainDb
                            ),
                            muted = sourceMix.muted,
                            solo = sourceMix.solo
                        };
                    }
                }
            }

            hasUnsavedMixChanges = false;
            ApplyLiveMixToAudioMixer();
        }

        public LiveMixChannelState GetLiveMixState(ClimbAudioCategory category)
        {
            return liveMix[(int)category];
        }

        public void SetLiveCategoryGain(ClimbAudioCategory category, float gainDb)
        {
            int index = (int)category;
            float clamped = Mathf.Clamp(gainDb, ClimbAudioMath.MinMixerGainDb, ClimbAudioMath.MaxMixerGainDb);

            if (Mathf.Approximately(liveMix[index].gainDb, clamped))
            {
                return;
            }

            liveMix[index].gainDb = clamped;
            hasUnsavedMixChanges = true;
            ApplyLiveMixToAudioMixer();
        }

        public void SetLiveCategoryMute(ClimbAudioCategory category, bool muted)
        {
            int index = (int)category;

            if (liveMix[index].muted == muted)
            {
                return;
            }

            liveMix[index].muted = muted;
            hasUnsavedMixChanges = true;
            ApplyLiveMixToAudioMixer();
        }

        public void SetLiveCategorySolo(ClimbAudioCategory category, bool solo)
        {
            int index = (int)category;

            if (liveMix[index].solo == solo)
            {
                return;
            }

            liveMix[index].solo = solo;
            hasUnsavedMixChanges = true;
            ApplyLiveMixToAudioMixer();
        }

        public void ResetLiveMixToDefaults()
        {
            InitializeLiveMixDefaults();
            hasUnsavedMixChanges = true;
            ApplyLiveMixToAudioMixer();
        }

        public void RevertLiveMixToProfile()
        {
            LoadLiveMixFromProfile(audioProfile);
        }

        public void CopyLiveMixToProfile(ClimbAudioProfile targetProfile)
        {
            if (targetProfile == null)
            {
                return;
            }

            targetProfile.EnsureDefaults();

            for (int i = 0; i < ClimbAudioProfile.AllMixerCategories.Length; i++)
            {
                ClimbAudioCategory category = ClimbAudioProfile.AllMixerCategories[i];
                ClimbAudioCategoryMix targetMix = targetProfile.GetCategoryMix(category);
                LiveMixChannelState liveState = liveMix[(int)category];

                if (targetMix != null)
                {
                    targetMix.gainDb = liveState.gainDb;
                    targetMix.muted = liveState.muted;
                    targetMix.solo = liveState.solo;
                }
            }

            hasUnsavedMixChanges = false;
        }

        public void ApplyLiveMixToAudioMixer()
        {
            if (audioProfile == null || audioProfile.audioMixer == null)
            {
                return;
            }

            AudioMixer mixer = audioProfile.audioMixer;
            bool anyLeafSolo = false;

            for (int i = 0; i < ClimbAudioProfile.AllMixerCategories.Length; i++)
            {
                ClimbAudioCategory category = ClimbAudioProfile.AllMixerCategories[i];

                if (ClimbAudioMath.IsLeafOutputCategory(category) && liveMix[(int)category].solo)
                {
                    anyLeafSolo = true;
                    break;
                }
            }

            bool sfxSoloed = liveMix[(int)ClimbAudioCategory.SFX].solo;

            for (int i = 0; i < ClimbAudioProfile.AllMixerCategories.Length; i++)
            {
                ClimbAudioCategory category = ClimbAudioProfile.AllMixerCategories[i];
                LiveMixChannelState state = liveMix[(int)category];
                string paramName = ClimbAudioMath.GetExposedVolumeParameter(category);

                bool silencedByMute = state.muted;
                bool silencedBySolo = false;

                if (ClimbAudioMath.IsLeafOutputCategory(category))
                {
                    if (anyLeafSolo && !state.solo)
                    {
                        bool coveredBySfxSolo = sfxSoloed && ClimbAudioMath.IsSfxChildCategory(category);

                        if (!coveredBySfxSolo)
                        {
                            silencedBySolo = true;
                        }
                    }
                    else if (!anyLeafSolo && sfxSoloed && !ClimbAudioMath.IsSfxChildCategory(category))
                    {
                        silencedBySolo = true;
                    }
                }

                float mixerDb;

                if (silencedByMute || silencedBySolo)
                {
                    mixerDb = ClimbAudioMath.SilentMixerDb;
                }
                else
                {
                    float makeupDb = ClimbAudioMath.GetMixerMakeupDb(category);
                    mixerDb = Mathf.Clamp(state.gainDb + makeupDb, ClimbAudioMath.SilentMixerDb, 20f);
                }

                mixer.SetFloat(paramName, mixerDb);
            }
        }


        // --- Real Measured Master Metering & Diagnostics ---

        void UpdateMasterMeter(float unscaledDelta)
        {
            AudioListener.GetOutputData(meterSamples, 0);

            float peak = 0f;
            float sumSquares = 0f;

            for (int i = 0; i < meterSamples.Length; i++)
            {
                float sample = Mathf.Abs(meterSamples[i]);

                if (sample > peak)
                {
                    peak = sample;
                }

                sumSquares += sample * sample;
            }

            float rms = Mathf.Sqrt(sumSquares / meterSamples.Length);
            measuredPeakDb = ClimbAudioMath.LinearToDecibels(peak);
            measuredRmsDb = ClimbAudioMath.LinearToDecibels(rms);

            if (measuredPeakDb >= measuredPeakHoldDb)
            {
                measuredPeakHoldDb = measuredPeakDb;
                peakHoldTimer = 1.25f;
            }
            else if (peakHoldTimer > 0f)
            {
                peakHoldTimer -= unscaledDelta;
            }
            else
            {
                measuredPeakHoldDb = Mathf.MoveTowards(
                    measuredPeakHoldDb,
                    measuredPeakDb,
                    18f * unscaledDelta
                );
            }

            if (peak >= 0.99f)
            {
                measuredClipped = true;
            }
        }

        public void ResetPeakHoldAndClip()
        {
            measuredPeakHoldDb = ClimbAudioMath.SilentMixerDb;
            measuredClipped = false;
            peakHoldTimer = 0f;
        }

        public ClimbAudioRuntimeStats GetRuntimeStats()
        {
            int activeCount = 0;

            if (voicePool != null)
            {
                for (int i = 0; i < voicePool.Length; i++)
                {
                    if (voicePool[i].active)
                    {
                        activeCount++;
                    }
                }
            }

            return new ClimbAudioRuntimeStats
            {
                activeOneShotVoices = activeCount,
                totalVoicePoolSize = voicePool != null ? voicePool.Length : 0,
                rocketLoopActive = rocketLoop != null && rocketLoop.logicallyActive,
                freezeLoopActive = freezeLoop != null && freezeLoop.logicallyActive,
                masterPeakDb = measuredPeakDb,
                masterRmsDb = measuredRmsDb,
                masterPeakHoldDb = measuredPeakHoldDb,
                masterClipped = measuredClipped
            };
        }

        public int GetActiveVoiceCountForCategory(ClimbAudioCategory category)
        {
            int count = 0;

            if (voicePool != null)
            {
                for (int i = 0; i < voicePool.Length; i++)
                {
                    if (voicePool[i].active && voicePool[i].category == category)
                    {
                        count++;
                    }
                }
            }

            if (rocketLoop != null && rocketLoop.logicallyActive && rocketLoop.category == category)
            {
                count++;
            }

            if (freezeLoop != null && freezeLoop.logicallyActive && freezeLoop.category == category)
            {
                count++;
            }

            return count;
        }

        public int GetEventTriggerCount(ClimbAudioEventId eventId)
        {
            int index = (int)eventId;

            if (index < 0 || index >= eventTriggerCounts.Length)
            {
                return 0;
            }

            return eventTriggerCounts[index];
        }

        public void ClearMonitorHistory()
        {
            monitorWriteIndex = 0;
            monitorCount = 0;
            monitorRevision++;

            Array.Clear(eventTriggerCounts, 0, eventTriggerCounts.Length);
        }

        public bool TryGetMonitorEntry(int chronologicalIndex, out ClimbAudioMonitorEntry entry)
        {
            if (chronologicalIndex < 0 || chronologicalIndex >= monitorCount)
            {
                entry = default;
                return false;
            }

            int oldestIndex = monitorCount < MonitorRingCapacity
                ? 0
                : monitorWriteIndex;

            int ringIndex = (oldestIndex + chronologicalIndex) % MonitorRingCapacity;
            entry = monitorRing[ringIndex];
            return true;
        }

        void RecordMonitorEvent(
            ClimbAudioEventId eventId,
            in ClimbAudioPlayContext context,
            string resolvedAudioSummary,
            float appliedGainDb,
            float appliedPitchSemitones,
            ClimbAudioPlaybackOutcome outcome,
            string detail,
            bool isAudition)
        {
            if (!monitoringEnabled || MonitoringPaused)
            {
                return;
            }

            monitorRing[monitorWriteIndex] = new ClimbAudioMonitorEntry
            {
                timestamp = Time.realtimeSinceStartupAsDouble,
                eventId = eventId,
                eventName = ClimbAudioMath.GetDefaultDisplayName(eventId),
                parametersSummary = FormatParametersSummary(eventId, in context),
                resolvedAudioSummary = resolvedAudioSummary,
                appliedGainDb = appliedGainDb,
                appliedPitchSemitones = appliedPitchSemitones,
                outcome = outcome,
                detail = detail,
                isAudition = isAudition
            };

            monitorWriteIndex = (monitorWriteIndex + 1) % MonitorRingCapacity;

            if (monitorCount < MonitorRingCapacity)
            {
                monitorCount++;
            }

            monitorRevision++;
        }

        void RecordLoopMonitorEvent(
            ClimbAudioEventId loopId,
            AudioClip clip,
            float gainDb,
            float pitchSemitones,
            ClimbAudioPlaybackOutcome outcome,
            bool isAudition)
        {
            if (!monitoringEnabled || MonitoringPaused)
            {
                return;
            }

            monitorRing[monitorWriteIndex] = new ClimbAudioMonitorEntry
            {
                timestamp = Time.realtimeSinceStartupAsDouble,
                eventId = loopId,
                eventName = ClimbAudioMath.GetDefaultDisplayName(loopId),
                parametersSummary = "Loop",
                resolvedAudioSummary = clip != null ? clip.name : string.Empty,
                appliedGainDb = gainDb,
                appliedPitchSemitones = pitchSemitones,
                outcome = outcome,
                detail = string.Empty,
                isAudition = isAudition
            };

            monitorWriteIndex = (monitorWriteIndex + 1) % MonitorRingCapacity;

            if (monitorCount < MonitorRingCapacity)
            {
                monitorCount++;
            }

            monitorRevision++;
        }

        static string FormatParametersSummary(ClimbAudioEventId eventId, in ClimbAudioPlayContext context)
        {
            switch (eventId)
            {
                case ClimbAudioEventId.Land:
                    return string.Format(
                        "Impact: {0:F1} u/s{1}",
                        context.impactVelocity,
                        context.isBreakable ? " (Breakable)" : string.Empty
                    );

                case ClimbAudioEventId.Spring:
                case ClimbAudioEventId.RocketStart:
                case ClimbAudioEventId.RocketEnd:
                case ClimbAudioEventId.BranchBreak:
                case ClimbAudioEventId.EnemyAnticipation:
                case ClimbAudioEventId.ProjectileFired:
                case ClimbAudioEventId.PlayerKnockback:
                    return string.Format("Pos: ({0:F1}, {1:F1})", context.worldPosition.x, context.worldPosition.y);

                case ClimbAudioEventId.FreezeStart:
                    return string.Format("Radius: {0:F1} u", context.freezeRadius);

                case ClimbAudioEventId.FreezeEnd:
                    return "Expired";

                case ClimbAudioEventId.EnemyStomp:
                    return string.Format("Type: {0} (+{1})", context.enemyType, context.stompReward);

                case ClimbAudioEventId.PlayerDeath:
                    if (context.hasDeathContext)
                    {
                        return string.Format(
                            "Score: {0}, Reason: {1}",
                            context.scoreAtDeath,
                            context.deathContext.reason
                        );
                    }

                    return string.Format("Score: {0}, Height: {1:F1}", context.scoreAtDeath, context.maxHeightAtDeath);

                case ClimbAudioEventId.DeathImpact:
                case ClimbAudioEventId.DeathCauseRevealed:
                case ClimbAudioEventId.DeathResultsPresented:
                    return context.hasDeathContext
                        ? "Reason: " + context.deathContext.reason
                        : "Death Context";

                case ClimbAudioEventId.PatternEntered:
                    return string.Format(
                        "{0} ({1}, Int: {2:F2})",
                        context.patternId ?? string.Empty,
                        context.patternArchetype,
                        context.patternIntensity
                    );

                case ClimbAudioEventId.PatternCompleted:
                    return context.patternId ?? string.Empty;

                default:
                    return string.Empty;
            }
        }
    }
}
