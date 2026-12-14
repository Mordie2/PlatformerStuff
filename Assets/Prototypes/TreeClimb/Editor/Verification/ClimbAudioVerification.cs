using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;

namespace TreeClimb.Editor
{
    /// <summary>
    /// Comprehensive Edit Mode and Play Mode verification suite for TreeClimb's audio system,
    /// event wiring audit, voice management, persistent loops, mixer routing, and Artist Tools Audio page.
    /// Uses transient in-memory AudioClips so no placeholder sound assets are left in the project.
    /// </summary>
    [InitializeOnLoad]
    public static class ClimbAudioVerification
    {
        const string PlayModeSessionKey = "TreeClimb.AudioPlayModeVerify";

        static bool batchStepActive;

        static ClimbAudioVerification()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChangedForBatch;
            EditorApplication.playModeStateChanged += OnPlayModeChangedForBatch;
        }

        static void TickBatchPlayMode()
        {
            if (batchStepActive && Application.isBatchMode && EditorApplication.isPlaying)
            {
                EditorApplication.Step();
            }
        }

        static readonly List<string> reportLines = new List<string>();
        static int passCount;
        static int failCount;

        static void ResetReport()
        {
            reportLines.Clear();
            passCount = 0;
            failCount = 0;
        }

        static void Check(bool condition, string message)
        {
            if (condition)
            {
                passCount++;
                reportLines.Add("[PASS] " + message);
            }
            else
            {
                failCount++;
                reportLines.Add("[FAIL] " + message);
                Debug.LogError("[ClimbAudioVerification FAIL] " + message);
            }
        }

        static AudioClip CreateInMemoryTestClip(string clipName, float durationSeconds = 0.25f, float frequencyHz = 440f)
        {
            int sampleRate = 22050;
            int sampleCount = Mathf.Max(64, Mathf.RoundToInt(sampleRate * durationSeconds));
            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, sampleRate, false);
            float[] samples = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / sampleRate;
                float env = Mathf.Clamp01(1f - (float)i / sampleCount);
                samples[i] = Mathf.Sin(2f * Mathf.PI * frequencyHz * t) * 0.25f * env;
            }

            clip.SetData(samples, 0);
            return clip;
        }


        // --- Edit Mode Verification (Assets, Mixer, Profile, Math, Editor Window) ---

        [MenuItem("Tree Climb/Verification/Audio/Verify Audio Assets & Editor (Edit Mode)", false, 460)]
        public static void RunEditModeVerification()
        {
            ResetReport();

            // Ensure default mixer, profile, and scene setup exist.
            ClimbAudioAssetUtility.InitializeAudioAssetsAndScene();

            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(ClimbAudioAssetUtility.DefaultMixerPath);
            ClimbAudioProfile profile = AssetDatabase.LoadAssetAtPath<ClimbAudioProfile>(ClimbAudioAssetUtility.DefaultProfilePath);

            Check(mixer != null, "Default AudioMixer exists at " + ClimbAudioAssetUtility.DefaultMixerPath);
            Check(profile != null, "Default AudioProfile exists at " + ClimbAudioAssetUtility.DefaultProfilePath);

            if (mixer != null)
            {
                bool allGroupsFound = true;
                bool allParamsExposed = true;

                for (int i = 0; i < ClimbAudioProfile.AllMixerCategories.Length; i++)
                {
                    ClimbAudioCategory cat = ClimbAudioProfile.AllMixerCategories[i];
                    string groupName = ClimbAudioMath.GetMixerGroupName(cat);
                    string paramName = ClimbAudioMath.GetExposedVolumeParameter(cat);

                    AudioMixerGroup[] found = mixer.FindMatchingGroups(groupName);

                    if (found == null || found.Length == 0)
                    {
                        allGroupsFound = false;
                        reportLines.Add("  Missing mixer group: " + groupName);
                    }

                    if (!mixer.GetFloat(paramName, out _))
                    {
                        allParamsExposed = false;
                        reportLines.Add("  Missing exposed mixer parameter: " + paramName);
                    }
                }

                Check(allGroupsFound, "All 10 AudioMixer groups exist in TreeClimbAudioMixer");
                Check(allParamsExposed, "All 10 AudioMixer volume parameters are exposed");
            }

            if (profile != null)
            {
                Check(profile.audioMixer == mixer, "DefaultAudioProfile references TreeClimbAudioMixer");
                Check(profile.events.Count == ClimbAudioProfile.AllOneShotEvents.Length, "DefaultAudioProfile contains all 17 gameplay one-shot events");
                Check(profile.loops.Count == ClimbAudioProfile.AllLoopEvents.Length, "DefaultAudioProfile contains RocketLoop and FreezeLoop");
                Check(profile.categoryMixes.Count == ClimbAudioProfile.AllMixerCategories.Length, "DefaultAudioProfile contains all 10 mixer categories");

                profile.CountAssignmentCoverage(out int total, out int assigned, out int missing, out _);
                Check(total == 19 && assigned == 0 && missing == 19, "DefaultAudioProfile has 19 empty slots (no placeholder audio assets)");
            }


            // Verify scene wiring: exactly 1 AudioListener and 1 ClimbAudioController

            AudioListener[] listeners = UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
            ClimbAudioController[] controllers = UnityEngine.Object.FindObjectsByType<ClimbAudioController>(FindObjectsSortMode.None);

            Check(listeners.Length == 1, "TreeClimb.unity has exactly 1 AudioListener (found " + listeners.Length + ")");
            Check(controllers.Length == 1, "TreeClimb.unity has exactly 1 ClimbAudioController (found " + controllers.Length + ")");

            if (controllers.Length == 1)
            {
                Check(controllers[0].audioProfile == profile, "Scene ClimbAudioController references DefaultAudioProfile");
                Check(controllers[0].gameManager != null, "Scene ClimbAudioController links GameManager");
            }


            // Verify gain dB headroom & semitone math

            float volPlus12 = ClimbAudioMath.EventGainDbToSourceVolume(12f, true);
            float volZero = ClimbAudioMath.EventGainDbToSourceVolume(0f, true);
            float volMinus60 = ClimbAudioMath.EventGainDbToSourceVolume(-60f, true);
            float volNoMixerPlus12 = ClimbAudioMath.EventGainDbToSourceVolume(12f, false);

            Check(Mathf.Abs(volPlus12 - 1f) < 0.001f, "+12 dB with mixer headroom maps cleanly to AudioSource volume 1.0 (not clamped)");
            Check(Mathf.Abs(volZero - 0.2511886f) < 0.002f, "0 dB with mixer headroom maps to -12 dB AudioSource volume (~0.2512)");
            Check(volMinus60 > 0f && volMinus60 < 0.001f, "-60 dB with mixer headroom maps to quiet non-zero linear gain");
            Check(Mathf.Abs(volNoMixerPlus12 - 1f) < 0.001f, "Fallback without mixer clamps cleanly at 1.0");

            float pitchUpOctave = ClimbAudioMath.SemitonesToPitchRatio(12f);
            float pitchDownOctave = ClimbAudioMath.SemitonesToPitchRatio(-12f);
            float pitchZero = ClimbAudioMath.SemitonesToPitchRatio(0f);

            Check(Mathf.Abs(pitchUpOctave - 2f) < 0.001f, "+12 semitones converts to 2.0x pitch ratio");
            Check(Mathf.Abs(pitchDownOctave - 0.5f) < 0.001f, "-12 semitones converts to 0.5x pitch ratio");
            Check(Mathf.Abs(pitchZero - 1f) < 0.001f, "0 semitones converts to 1.0x pitch ratio");


            // Verify Artist Tools window opens and renders Audio page cleanly

            TreeClimbArtistToolsWindow window = EditorWindow.GetWindow<TreeClimbArtistToolsWindow>("Artist Tools");
            window.position = new Rect(100, 100, 920, 680);
            window.Repaint();
            Check(window != null, "Artist Tools window opens cleanly");
            TreeClimbArtistToolsWindow.OpenAudioWorkspace();
            window.position = new Rect(100, 100, 360, 640);
            window.Repaint();
            ClimbAudioEditorPreview.CleanupAll();
            window.Close();

            // Verify zero leaked preview hosts
            GameObject leakedHost = GameObject.Find("TreeClimb_AudioEditorPreviewHost");
            Check(leakedHost == null, "No hidden audio preview host remains after cleanup");

            WriteReport("ClimbAudio_EditMode_Report.txt");

            if (Application.isBatchMode)
            {
                EditorApplication.Exit(failCount == 0 ? 0 : 1);
            }
        }


        // --- Play Mode Verification (Playback Features + Live Gameplay Event Audit) ---

        [MenuItem("Tree Climb/Verification/Audio/Verify Playback in Play Mode")]
        public static void RunBatchPlayModeVerification()
        {
            if (EditorSceneManager.GetActiveScene().path != PrototypeSetup.ScenePath)
            {
                EditorSceneManager.OpenScene(PrototypeSetup.ScenePath, OpenSceneMode.Single);
            }

            ClimbAudioAssetUtility.InitializeAudioAssetsAndScene();

            SessionState.SetBool(PlayModeSessionKey, true);
            EditorApplication.isPlaying = true;
        }

        static void OnPlayModeChangedForBatch(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(PlayModeSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(PlayModeSessionKey, false);
            Application.runInBackground = true;

            if (Application.isBatchMode)
            {
                EditorApplication.isPaused = true;
                batchStepActive = true;
                EditorApplication.update -= TickBatchPlayMode;
                EditorApplication.update += TickBatchPlayMode;
            }

            var runnerObj = new GameObject("ClimbAudioVerificationRunner");
            UnityEngine.Object.DontDestroyOnLoad(runnerObj);
            AudioPlayModeTestBehaviour runner = runnerObj.AddComponent<AudioPlayModeTestBehaviour>();
            runner.StartCoroutine(runner.ExecuteAllChecks());
        }

        sealed class AudioPlayModeTestBehaviour : MonoBehaviour
        {
            public IEnumerator ExecuteAllChecks()
            {
                ResetReport();
                yield return null;
                yield return new WaitForFixedUpdate();

                GameManager gm = FindFirstObjectByType<GameManager>();
                ClimbAudioController audio = FindFirstObjectByType<ClimbAudioController>();
                PlatformGenerator gen = gm != null ? gm.platformGenerator : null;

                Check(gm != null && gen != null && audio != null, "Scene has GameManager, PlatformGenerator, and ClimbAudioController in Play Mode");

                if (gm == null || gen == null || audio == null)
                {
                    FinishAndExit();
                    yield break;
                }

                ClimbAudioProfile originalProfile = audio.audioProfile;
                ClimbAudioProfile testProfile = ScriptableObject.Instantiate(originalProfile);
                testProfile.hideFlags = HideFlags.HideAndDontSave;

                AudioClip clipA = CreateInMemoryTestClip("TestClip_A", 0.35f, 440f);
                AudioClip clipB = CreateInMemoryTestClip("TestClip_B", 0.35f, 660f);
                AudioClip clipC = CreateInMemoryTestClip("TestClip_C", 0.35f, 880f);
                AudioClip clipLayer2 = CreateInMemoryTestClip("TestClip_Layer2", 0.35f, 220f);
                AudioClip clipBreakable = CreateInMemoryTestClip("TestClip_Breakable", 0.35f, 330f);
                AudioClip clipBee = CreateInMemoryTestClip("TestClip_BeeStomp", 0.35f, 520f);
                AudioClip clipDeath = CreateInMemoryTestClip("TestClip_Death", 0.4f, 180f);
                AudioClip clipDeathImpactDistinct = CreateInMemoryTestClip("TestClip_DeathImpactDistinct", 0.4f, 240f);
                AudioClip clipLoopRocket = CreateInMemoryTestClip("TestClip_RocketLoop", 0.5f, 150f);
                AudioClip clipLoopFreeze = CreateInMemoryTestClip("TestClip_FreezeLoop", 0.5f, 310f);

                try
                {
                    // --- Part 1: Playback Unit Verification on Runtime Controller ---

                    // Unassigned profile safety check
                    audio.ApplyProfile(null, false);
                    audio.MonitoringEnabled = true;
                    audio.ClearMonitorHistory();
                    ClimbAudioPlayContext emptyCtx = default;
                    ClimbAudioPlaybackOutcome noProfileOutcome = audio.AuditionEvent(ClimbAudioEventId.Spring, in emptyCtx);
                    Check(noProfileOutcome == ClimbAudioPlaybackOutcome.SkippedNoProfile, "Unassigned AudioProfile skips safely with SkippedNoProfile");

                    // Apply test profile with clips configured across variations, layers, overrides, loops
                    ConfigureTestProfile(
                        testProfile,
                        clipA,
                        clipB,
                        clipC,
                        clipLayer2,
                        clipBreakable,
                        clipBee,
                        clipDeath,
                        clipDeathImpactDistinct,
                        clipLoopRocket,
                        clipLoopFreeze
                    );

                    audio.ApplyProfile(testProfile, false);
                    audio.ClearMonitorHistory();

                    // Test sequential variation selection & repeat prevention
                    ClimbAudioEventEntry springEntry = testProfile.GetEventEntry(ClimbAudioEventId.Spring);
                    springEntry.layers[0].selectionMode = ClimbAudioSelectionMode.Sequential;
                    audio.AuditionEvent(ClimbAudioEventId.Spring, in emptyCtx);
                    audio.AuditionEvent(ClimbAudioEventId.Spring, in emptyCtx);
                    audio.AuditionEvent(ClimbAudioEventId.Spring, in emptyCtx);

                    bool seqMatched =
                        audio.TryGetMonitorEntry(0, out ClimbAudioMonitorEntry e0) && e0.resolvedAudioSummary == "TestClip_A" &&
                        audio.TryGetMonitorEntry(1, out ClimbAudioMonitorEntry e1) && e1.resolvedAudioSummary == "TestClip_B" &&
                        audio.TryGetMonitorEntry(2, out ClimbAudioMonitorEntry e2) && e2.resolvedAudioSummary == "TestClip_C";
                    Check(seqMatched, "Sequential variation selection cycles A -> B -> C deterministically");

                    // Test preventImmediateRepeat on WeightedRandom
                    springEntry.layers[0].selectionMode = ClimbAudioSelectionMode.WeightedRandom;
                    springEntry.layers[0].preventImmediateRepeat = true;
                    audio.ClearMonitorHistory();
                    bool repeatedImmediately = false;
                    string prevClip = string.Empty;

                    for (int i = 0; i < 20; i++)
                    {
                        audio.AuditionEvent(ClimbAudioEventId.Spring, in emptyCtx);

                        if (audio.TryGetMonitorEntry(i, out ClimbAudioMonitorEntry item))
                        {
                            if (i > 0 && item.resolvedAudioSummary == prevClip)
                            {
                                repeatedImmediately = true;
                            }

                            prevClip = item.resolvedAudioSummary;
                        }
                    }

                    Check(!repeatedImmediately, "Prevent immediate repeat avoids back-to-back duplicates across 20 weighted draws");

                    // Test multi-layer playback (BranchBreak has 2 layers)
                    audio.ClearMonitorHistory();
                    audio.AuditionEvent(ClimbAudioEventId.BranchBreak, in emptyCtx);
                    bool gotLayer = audio.TryGetMonitorEntry(0, out ClimbAudioMonitorEntry layerEntry);
                    bool layeredPlayed =
                        gotLayer &&
                        layerEntry.outcome == ClimbAudioPlaybackOutcome.Played &&
                        layerEntry.resolvedAudioSummary.Contains("TestClip_A") &&
                        layerEntry.resolvedAudioSummary.Contains("TestClip_Layer2");
                    Check(layeredPlayed, "Layered event plays multiple simultaneous layers in one trigger (got=" + gotLayer + ", out=" + layerEntry.outcome + ", clips=" + layerEntry.resolvedAudioSummary + ", detail=" + layerEntry.detail + ")");

                    // Test contextual override: Breakable Land vs Normal Land + impact velocity mapping
                    audio.ClearMonitorHistory();
                    var normalLandCtx = new ClimbAudioPlayContext { impactVelocity = 20f, isBreakable = false };
                    var breakLandCtx = new ClimbAudioPlayContext { impactVelocity = 12f, isBreakable = true };
                    audio.AuditionEvent(ClimbAudioEventId.Land, in normalLandCtx);
                    audio.AuditionEvent(ClimbAudioEventId.Land, in breakLandCtx);
                    bool gotL0 = audio.TryGetMonitorEntry(0, out ClimbAudioMonitorEntry normLand);
                    bool gotL1 = audio.TryGetMonitorEntry(1, out ClimbAudioMonitorEntry brkLand);
                    bool landContextOk =
                        gotL0 && normLand.resolvedAudioSummary == "TestClip_A" &&
                        gotL1 && brkLand.resolvedAudioSummary == "TestClip_Breakable";
                    Check(landContextOk, "Landing resolves BreakableBranch override when isBreakable=true and base clip otherwise (0=" + normLand.outcome + ":" + normLand.resolvedAudioSummary + ", 1=" + brkLand.outcome + ":" + brkLand.resolvedAudioSummary + ")");

                    // Test contextual override: EnemyStomp Bee override vs Static fallback
                    audio.ClearMonitorHistory();
                    var beeCtx = new ClimbAudioPlayContext { enemyType = PlatformEnemyType.Moving, stompReward = 50 };
                    var catCtx = new ClimbAudioPlayContext { enemyType = PlatformEnemyType.Static, stompReward = 50 };
                    audio.AuditionEvent(ClimbAudioEventId.EnemyStomp, in beeCtx);
                    audio.AuditionEvent(ClimbAudioEventId.EnemyStomp, in catCtx);
                    bool gotS0 = audio.TryGetMonitorEntry(0, out ClimbAudioMonitorEntry beeRes);
                    bool gotS1 = audio.TryGetMonitorEntry(1, out ClimbAudioMonitorEntry catRes);
                    bool stompContextOk =
                        gotS0 && beeRes.resolvedAudioSummary == "TestClip_BeeStomp" &&
                        gotS1 && catRes.resolvedAudioSummary == "TestClip_A";
                    Check(stompContextOk, "EnemyStomp uses Bee override and falls back cleanly for Caterpillar (0=" + beeRes.outcome + ":" + beeRes.resolvedAudioSummary + ", 1=" + catRes.outcome + ":" + catRes.resolvedAudioSummary + ")");

                    // Test cooldown and voice limit enforcement
                    audio.StopAllPlayback(true);
                    ClimbAudioEventEntry landEntry = testProfile.GetEventEntry(ClimbAudioEventId.Land);
                    landEntry.minRetriggerInterval = 0.5f;
                    audio.ClearMonitorHistory();
                    ClimbAudioEvents.RaiseLand(Vector2.zero, 12f, false);
                    ClimbAudioEvents.RaiseLand(Vector2.zero, 12f, false);
                    bool cooldownBlocked =
                        audio.TryGetMonitorEntry(0, out ClimbAudioMonitorEntry cd0) && cd0.outcome == ClimbAudioPlaybackOutcome.Played &&
                        audio.TryGetMonitorEntry(1, out ClimbAudioMonitorEntry cd1) && cd1.outcome == ClimbAudioPlaybackOutcome.SkippedCooldown;
                    Check(cooldownBlocked, "Retrigger cooldown skips rapid duplicate triggers cleanly");
                    landEntry.minRetriggerInterval = 0.04f;

                    // Test voice limit RejectNew
                    audio.StopAllPlayback(true);
                    ClimbAudioEventEntry projEntry = testProfile.GetEventEntry(ClimbAudioEventId.ProjectileFired);
                    projEntry.minRetriggerInterval = 0f;
                    projEntry.maxSimultaneousVoices = 2;
                    projEntry.voiceStealing = ClimbAudioVoiceStealing.RejectNew;
                    audio.ClearMonitorHistory();
                    ClimbAudioEvents.RaiseProjectileFired(Vector2.zero);
                    ClimbAudioEvents.RaiseProjectileFired(Vector2.zero);
                    ClimbAudioEvents.RaiseProjectileFired(Vector2.zero);
                    bool voiceLimitRejected =
                        audio.TryGetMonitorEntry(0, out ClimbAudioMonitorEntry vl0) && vl0.outcome == ClimbAudioPlaybackOutcome.Played &&
                        audio.TryGetMonitorEntry(1, out ClimbAudioMonitorEntry vl1) && vl1.outcome == ClimbAudioPlaybackOutcome.Played &&
                        audio.TryGetMonitorEntry(2, out ClimbAudioMonitorEntry vl2) && vl2.outcome == ClimbAudioPlaybackOutcome.SkippedVoiceLimit;
                    Check(voiceLimitRejected, "Per-event maxSimultaneousVoices with RejectNew enforces voice cap");

                    // Test duplicate PlayerDeath / DeathImpact clip suppression vs intentional layering
                    audio.StopAllPlayback(true);
                    audio.ClearMonitorHistory();
                    ClimbAudioEventEntry impactEntry = testProfile.GetEventEntry(ClimbAudioEventId.DeathImpact);
                    impactEntry.layers[0].variations[0].clip = clipDeath; // Same clip as PlayerDeath!
                    ClimbDeathContext dummyDeath = ClimbDeathContext.Capture(
                        ClimbDeathOrigin.MovingEnemy, Vector2.zero, Vector2.zero, 100, 10f,
                        null, null, false, false, Vector2.zero, false, Vector2.zero
                    );
                    ClimbAudioEvents.RaisePlayerDeath(100, 10f);
                    ClimbAudioEvents.RaiseDeathImpact(in dummyDeath);
                    bool duplicateDeathSuppressed =
                        audio.TryGetMonitorEntry(1, out ClimbAudioMonitorEntry dupDeath) &&
                        dupDeath.eventId == ClimbAudioEventId.DeathImpact &&
                        dupDeath.outcome == ClimbAudioPlaybackOutcome.SkippedDuplicateDeathClip;
                    Check(duplicateDeathSuppressed, "Accidental identical AudioClip on PlayerDeath and DeathImpact is suppressed");

                    impactEntry.layers[0].variations[0].clip = clipDeathImpactDistinct;
                    audio.ClearMonitorHistory();
                    ClimbAudioEvents.RaisePlayerDeath(100, 10f);
                    ClimbAudioEvents.RaiseDeathImpact(in dummyDeath);
                    bool distinctDeathLayered =
                        audio.TryGetMonitorEntry(1, out ClimbAudioMonitorEntry layeredDeath) &&
                        layeredDeath.eventId == ClimbAudioEventId.DeathImpact &&
                        layeredDeath.outcome == ClimbAudioPlaybackOutcome.Played;
                    Check(distinctDeathLayered, "Distinct AudioClips on PlayerDeath and DeathImpact intentionally layer cleanly");

                    // Test Rocket persistent loop start, extension without overlap, pause, and death interruption
                    audio.StopAllPlayback(true);
                    audio.ClearMonitorHistory();
                    ClimbAudioEvents.RaiseRocketStart(Vector2.zero);
                    bool rocketStarted = audio.GetRuntimeStats().rocketLoopActive;
                    ClimbAudioEvents.RaiseRocketStart(Vector2.zero); // Extension
                    bool rocketExtendedWithoutOverlap =
                        audio.GetRuntimeStats().rocketLoopActive &&
                        audio.TryGetMonitorEntry(3, out ClimbAudioMonitorEntry extEntry) &&
                        extEntry.outcome == ClimbAudioPlaybackOutcome.LoopUpdated;
                    Check(rocketStarted && rocketExtendedWithoutOverlap, "Rocket loop starts once and extends seamlessly without overlapping loops");

                    ClimbAudioEvents.RaisePlayerDeath(100, 10f);
                    bool rocketStoppedOnDeath = !audio.GetRuntimeStats().rocketLoopActive;
                    Check(rocketStoppedOnDeath, "Rocket persistent loop stops cleanly on PlayerDeath");

                    // Test live mixer adjustments & non-destructive Play Mode isolation
                    float savedMasterBefore = testProfile.GetCategoryMix(ClimbAudioCategory.Master).gainDb;
                    audio.SetLiveCategoryGain(ClimbAudioCategory.Master, -6f);
                    audio.SetLiveCategoryMute(ClimbAudioCategory.Enemies, true);
                    audio.SetLiveCategorySolo(ClimbAudioCategory.Player, true);
                    Check(audio.HasUnsavedMixChanges, "Live mixer adjustments mark HasUnsavedMixChanges");
                    Check(Mathf.Approximately(testProfile.GetCategoryMix(ClimbAudioCategory.Master).gainDb, savedMasterBefore),
                        "Live Play Mode mixing does not silently mutate ClimbAudioProfile");
                    audio.CopyLiveMixToProfile(testProfile);
                    Check(!audio.HasUnsavedMixChanges && Mathf.Approximately(testProfile.GetCategoryMix(ClimbAudioCategory.Master).gainDb, -6f),
                        "Explicit save persists live mix adjustments to profile");

                    // --- Part 2: Real Gameplay Event Audit in Play Mode ---

                    audio.StopAllPlayback(true);
                    audio.ApplyProfile(originalProfile, false); // Empty default profile — monitor must still observe all gameplay events!
                    audio.MonitoringEnabled = true;
                    audio.ClearMonitorHistory();

                    // Verify ResetRun does NOT prematurely fire OnPatternEntered, OnPatternCompleted, OnFreezeEnd, or OnRocketEnd
                    gm.SetForcedPractice(true);
                    gm.RestartRun();
                    yield return null;

                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.PatternEntered) == 0,
                        "ResetRun does NOT prematurely fire OnPatternEntered during lookahead generation");
                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.PatternCompleted) == 0,
                        "ResetRun does NOT prematurely fire OnPatternCompleted during lookahead generation");
                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.FreezeEnd) == 0,
                        "ResetRun does NOT falsely fire OnFreezeEnd");
                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.RocketEnd) == 0,
                        "ResetRun does NOT falsely fire OnRocketEnd");

                    // Observe natural Landing on starting branch
                    float waitLand = Time.realtimeSinceStartup + 2.5f;

                    while (audio.GetEventTriggerCount(ClimbAudioEventId.Land) == 0 && Time.realtimeSinceStartup < waitLand)
                    {
                        yield return new WaitForFixedUpdate();
                    }

                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.Land) >= 1,
                        "Real gameplay landing observed via OnLand (count=" + audio.GetEventTriggerCount(ClimbAudioEventId.Land) + ")");

                    // Observe Freeze Start -> Natural Freeze Expiration (verifying inverted EndFreeze fix!)
                    gen.freezeDuration = 0.25f;
                    gen.ActivateFreeze(null);
                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.FreezeStart) == 1,
                        "FreezeStart fires once on ActivateFreeze");

                    for (int f = 0; f < 30; f++)
                    {
                        yield return new WaitForFixedUpdate();
                    }

                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.FreezeEnd) == 1,
                        "FreezeEnd fires ONCE on natural freeze expiration (fixed inverted bug!)");

                    // Observe Freeze interrupted by QuitRun does NOT fire bogus FreezeEnd
                    gen.freezeDuration = 5f;
                    gen.ActivateFreeze(null);
                    int freezeEndsBeforeQuit = audio.GetEventTriggerCount(ClimbAudioEventId.FreezeEnd);
                    gm.QuitRun();
                    yield return null;
                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.FreezeEnd) == freezeEndsBeforeQuit,
                        "QuitRun during active freeze does NOT falsely fire OnFreezeEnd");

                    // Observe Rocket Start -> Natural Rocket End
                    gm.RestartRun();
                    yield return null;
                    gm.player.rocketDuration = 0.22f;
                    gm.player.StartRocket(null, gen);
                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.RocketStart) == 1,
                        "RocketStart fires once on StartRocket");

                    for (int f = 0; f < 30; f++)
                    {
                        yield return new WaitForFixedUpdate();
                    }

                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.RocketEnd) == 1,
                        "RocketEnd fires once when rocket flight finishes naturally");

                    // Observe Spring, Breakable Branch, Knockback, Enemy Stomp, Shooter Anticipation & Projectile, Death sequence
                    gm.player.BounceFromSpring();
                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.Spring) == 1, "OnSpring fires once on BounceFromSpring");

                    // Breakable branch
                    GameObject brkObj = UnityEngine.Object.Instantiate(gen.platformPrefab, Vector3.zero, Quaternion.identity, gen.transform);
                    PlatformerBreakablePlatform brk = brkObj.AddComponent<PlatformerBreakablePlatform>();
                    brk.breakDelay = 0.05f;
                    brk.OnPlayerBounce();
                    brk.OnPlayerBounce(); // Duplicate call must be guarded
                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.BranchBreak) == 1, "OnBranchBreak fires exactly once even if re-entered");

                    // Knockback
                    gm.player.TryApplyEnemyKnockback(gm.player.Body.position.x + 1f, 5f, 2f, 0.8f);
                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.PlayerKnockback) == 1, "OnPlayerKnockback fires once");

                    // Shooter anticipation & projectile fired (with designer difficulty override so Sky biome check passes)
                    gen.ClearRun();
                    gen.SetRunning(true);
                    gm.SetDesignerDifficulty(true, 10000);
                    gm.player.ResetRun(new Vector2(-1.5f, 4f), true);
                    gm.player.Body.bodyType = RigidbodyType2D.Kinematic;
                    gm.player.Body.linearVelocity = Vector2.zero;
                    PlatformEnemy wasp = UnityEngine.Object.Instantiate(gen.shootingEnemyPrefab, new Vector2(2.2f, 4.5f), Quaternion.identity, gen.transform);
                    wasp.ConfigureShooting(12f, 100);
                    PlatformEnemyShooter shooter = wasp.GetComponent<PlatformEnemyShooter>();
                    shooter.anticipation = 0.2f;
                    shooter.Configure(gen.enemyProjectilePrefab, 0.4f, 3f, 2f, 0.18f, 7f);
                    Physics2D.SyncTransforms();

                    int antBefore = audio.GetEventTriggerCount(ClimbAudioEventId.EnemyAnticipation);
                    int fireBefore = audio.GetEventTriggerCount(ClimbAudioEventId.ProjectileFired);

                    for (int f = 0; f < 16; f++)
                    {
                        yield return new WaitForFixedUpdate();
                    }

                    int antDelta = audio.GetEventTriggerCount(ClimbAudioEventId.EnemyAnticipation) - antBefore;
                    int fireDelta = audio.GetEventTriggerCount(ClimbAudioEventId.ProjectileFired) - fireBefore;
                    Check(antDelta == 1 && fireDelta == 1,
                        "Shooter raises EnemyAnticipation once and ProjectileFired once for one shot cycle (ant=" + antDelta + ", fire=" + fireDelta + ")");
                    UnityEngine.Object.Destroy(wasp.gameObject);
                    gm.SetDesignerDifficulty(false, 0);
                    gm.player.Body.bodyType = RigidbodyType2D.Dynamic;
                    gm.RestartRun();
                    yield return null;
                    gen.ClearRun();
                    gen.SetRunning(true);

                    // Observe real Enemy Stomp via descending onto a Moving enemy (Bee)
                    PlatformEnemy bee = UnityEngine.Object.Instantiate(gen.movingEnemyPrefab, new Vector2(0f, 3.0f), Quaternion.identity, gen.transform);
                    bee.ConfigureMoving(PlatformerMovementAxis.Horizontal, 0f, 0f, 0f, 12f, 50);
                    gm.player.ResetRun(new Vector2(0f, 4.3f), true);
                    gm.player.Body.linearVelocity = new Vector2(0f, -8f);
                    Physics2D.SyncTransforms();

                    int stompBefore = audio.GetEventTriggerCount(ClimbAudioEventId.EnemyStomp);
                    float waitStomp = Time.realtimeSinceStartup + 1.5f;

                    while (audio.GetEventTriggerCount(ClimbAudioEventId.EnemyStomp) == stompBefore && Time.realtimeSinceStartup < waitStomp)
                    {
                        yield return new WaitForFixedUpdate();
                    }

                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.EnemyStomp) == stompBefore + 1,
                        "Real enemy stomp raises OnEnemyStomp exactly once");

                    // Observe PatternEntered & PatternCompleted when player climbs through a generated pattern
                    gm.RestartRun();
                    yield return null;

                    if (gm.RunProfile != null && gm.RunProfile.patterns != null && gm.RunProfile.patterns.enabled)
                    {
                        int patEntBefore = audio.GetEventTriggerCount(ClimbAudioEventId.PatternEntered);
                        int patCompBefore = audio.GetEventTriggerCount(ClimbAudioEventId.PatternCompleted);

                        // Climb monotonically in small non-debug steps to pass through spawned pattern spans
                        for (int step = 0; step < 90; step++)
                        {
                            float nextY = gm.player.Body.position.y + 1.2f;
                            gm.player.Body.position = new Vector2(0f, nextY);
                            gm.player.transform.position = new Vector3(0f, nextY, gm.player.transform.position.z);
                            gm.player.Body.linearVelocity = new Vector2(0f, 8f);
                            Physics2D.SyncTransforms();
                            yield return new WaitForFixedUpdate();

                            if (audio.GetEventTriggerCount(ClimbAudioEventId.PatternEntered) > patEntBefore &&
                                audio.GetEventTriggerCount(ClimbAudioEventId.PatternCompleted) > patCompBefore)
                            {
                                break;
                            }
                        }

                        Check(audio.GetEventTriggerCount(ClimbAudioEventId.PatternEntered) > patEntBefore,
                            "Climbing into a procedural pattern raises OnPatternEntered (count=" +
                            (audio.GetEventTriggerCount(ClimbAudioEventId.PatternEntered) - patEntBefore) + ")");
                        Check(audio.GetEventTriggerCount(ClimbAudioEventId.PatternCompleted) > patCompBefore,
                            "Climbing past the final slot of a procedural pattern raises OnPatternCompleted (count=" +
                            (audio.GetEventTriggerCount(ClimbAudioEventId.PatternCompleted) - patCompBefore) + ")");
                    }

                    // Pause / Resume lifecycle
                    gm.PauseRun();
                    yield return null;
                    Check(gm.IsPaused, "PauseRun pauses cleanly with audio controller active");
                    gm.ResumeRun();
                    yield return null;
                    Check(!gm.IsPaused, "ResumeRun resumes cleanly with audio controller active");

                    // Full Death Presentation Sequence (PlayerDeath -> DeathImpact -> CauseRevealed -> ResultsPresented)
                    // Disable forcedPracticeRun so GameManager runs the interactive death cinematic rather than automated bypass.
                    gm.SetForcedPractice(false);
                    gm.RestartRun();
                    yield return null;
                    gm.SetDesignerDifficulty(true, 0);
                    gen.ClearRun();
                    gen.SetRunning(true);

                    PlatformEnemy deathWasp = UnityEngine.Object.Instantiate(gen.shootingEnemyPrefab, new Vector2(1.2f, 4.5f), Quaternion.identity, gen.transform);
                    deathWasp.ConfigureShooting(12f, 100);

                    gm.deathCinematic.forcePresentInHeadlessForTest = true;
                    gm.deathCinematic.enabled = true;
                    gm.deathCinematic.reducedMotion = false;
                    gm.deathCinematic.impactFreeze = 0.03f;
                    gm.deathCinematic.zoomDuration = 0.12f;
                    gm.deathCinematic.closeUpHold = 0.12f;
                    gm.deathCinematic.scoreTransition = 0.08f;

                    int deathBefore = audio.GetEventTriggerCount(ClimbAudioEventId.PlayerDeath);
                    int impactBefore = audio.GetEventTriggerCount(ClimbAudioEventId.DeathImpact);
                    int causeBefore = audio.GetEventTriggerCount(ClimbAudioEventId.DeathCauseRevealed);
                    int resultsBefore = audio.GetEventTriggerCount(ClimbAudioEventId.DeathResultsPresented);

                    gm.GameOver(ClimbDeathOrigin.ShootingEnemy, deathWasp.transform.position, deathWasp, null);

                    float waitDeath = Time.realtimeSinceStartup + 3f;

                    while (gm.IsDeathCinematicActive && Time.realtimeSinceStartup < waitDeath)
                    {
                        yield return null;
                    }

                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.PlayerDeath) == deathBefore + 1, "OnPlayerDeath fires once on enemy death");
                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.DeathImpact) == impactBefore + 1, "OnDeathImpact fires once when cinematic starts");
                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.DeathCauseRevealed) == causeBefore + 1, "OnDeathCauseRevealed fires once at focus reveal");
                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.DeathResultsPresented) == resultsBefore + 1, "OnDeathResultsPresented fires once when results open");

                    // Restart mid-cinematic does NOT falsely fire OnDeathResultsPresented
                    gm.RestartRun();
                    yield return null;
                    gm.deathCinematic.closeUpHold = 3f;
                    int resultsBeforeInterrupt = audio.GetEventTriggerCount(ClimbAudioEventId.DeathResultsPresented);
                    gm.GameOver(ClimbDeathOrigin.MovingEnemy, Vector2.zero, null, null);
                    yield return null;
                    gm.RestartRun();
                    yield return null;
                    Check(audio.GetEventTriggerCount(ClimbAudioEventId.DeathResultsPresented) == resultsBeforeInterrupt,
                        "Restarting during active death cinematic does NOT falsely fire OnDeathResultsPresented");

                    // Verify monitoring disabled produces zero overhead / zero new entries
                    audio.MonitoringEnabled = false;
                    audio.ClearMonitorHistory();
                    ClimbAudioEvents.RaiseSpring(Vector2.zero);
                    Check(audio.MonitorEntryCount == 0, "Disabled monitor records zero entries");
                }
                finally
                {
                    if (audio != null)
                    {
                        audio.ApplyProfile(originalProfile, false);
                        audio.StopAllPlayback(true);
                    }

                    UnityEngine.Object.Destroy(testProfile);
                    UnityEngine.Object.Destroy(clipA);
                    UnityEngine.Object.Destroy(clipB);
                    UnityEngine.Object.Destroy(clipC);
                    UnityEngine.Object.Destroy(clipLayer2);
                    UnityEngine.Object.Destroy(clipBreakable);
                    UnityEngine.Object.Destroy(clipBee);
                    UnityEngine.Object.Destroy(clipDeath);
                    UnityEngine.Object.Destroy(clipDeathImpactDistinct);
                    UnityEngine.Object.Destroy(clipLoopRocket);
                    UnityEngine.Object.Destroy(clipLoopFreeze);
                }

                FinishAndExit();
            }

            void FinishAndExit()
            {
                batchStepActive = false;
                EditorApplication.update -= TickBatchPlayMode;
                WriteReport("ClimbAudio_PlayMode_Report.txt");

                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(failCount == 0 ? 0 : 1);
                }
                else
                {
                    EditorApplication.isPlaying = false;
                }
            }
        }

        static void ConfigureTestProfile(
            ClimbAudioProfile profile,
            AudioClip clipA,
            AudioClip clipB,
            AudioClip clipC,
            AudioClip clipLayer2,
            AudioClip clipBreakable,
            AudioClip clipBee,
            AudioClip clipDeath,
            AudioClip clipDeathImpactDistinct,
            AudioClip clipLoopRocket,
            AudioClip clipLoopFreeze)
        {
            profile.EnsureDefaults();

            // Spring: 3 weighted variations
            ClimbAudioEventEntry spring = profile.GetEventEntry(ClimbAudioEventId.Spring);
            spring.layers[0].variations.Add(new ClimbAudioClipVariation { clip = clipA, weight = 1f, enabled = true });
            spring.layers[0].variations.Add(new ClimbAudioClipVariation { clip = clipB, weight = 2f, enabled = true });
            spring.layers[0].variations.Add(new ClimbAudioClipVariation { clip = clipC, weight = 1f, enabled = true });

            // BranchBreak: 2 simultaneous layers
            ClimbAudioEventEntry brk = profile.GetEventEntry(ClimbAudioEventId.BranchBreak);
            brk.layers[0].variations.Add(new ClimbAudioClipVariation { clip = clipA, weight = 1f, enabled = true });
            brk.layers.Add(new ClimbAudioLayerConfig
            {
                layerName = "Impact",
                enabled = true,
                variations = new List<ClimbAudioClipVariation>
                {
                    new ClimbAudioClipVariation { clip = clipLayer2, weight = 1f, enabled = true }
                }
            });

            // Land: base clip + Breakable override
            ClimbAudioEventEntry land = profile.GetEventEntry(ClimbAudioEventId.Land);
            land.layers[0].variations.Add(new ClimbAudioClipVariation { clip = clipA, weight = 1f, enabled = true });
            ClimbAudioContextOverride brkOverride = land.FindContextOverride("BreakableBranch");
            brkOverride.enabled = true;
            brkOverride.layers[0].variations.Add(new ClimbAudioClipVariation { clip = clipBreakable, weight = 1f, enabled = true });

            // EnemyStomp: base fallback + Bee override
            ClimbAudioEventEntry stomp = profile.GetEventEntry(ClimbAudioEventId.EnemyStomp);
            stomp.layers[0].variations.Add(new ClimbAudioClipVariation { clip = clipA, weight = 1f, enabled = true });
            ClimbAudioContextOverride beeOverride = stomp.FindContextOverride(PlatformEnemyType.Moving.ToString());
            beeOverride.enabled = true;
            beeOverride.layers[0].variations.Add(new ClimbAudioClipVariation { clip = clipBee, weight = 1f, enabled = true });

            // ProjectileFired
            ClimbAudioEventEntry proj = profile.GetEventEntry(ClimbAudioEventId.ProjectileFired);
            proj.layers[0].variations.Add(new ClimbAudioClipVariation { clip = clipB, weight = 1f, enabled = true });

            // PlayerDeath & DeathImpact
            ClimbAudioEventEntry pDeath = profile.GetEventEntry(ClimbAudioEventId.PlayerDeath);
            pDeath.layers[0].variations.Add(new ClimbAudioClipVariation { clip = clipDeath, weight = 1f, enabled = true });

            ClimbAudioEventEntry dImpact = profile.GetEventEntry(ClimbAudioEventId.DeathImpact);
            dImpact.layers[0].variations.Add(new ClimbAudioClipVariation { clip = clipDeathImpactDistinct, weight = 1f, enabled = true });

            // Persistent loops
            ClimbAudioLoopConfig rocketLoop = profile.GetLoopConfig(ClimbAudioEventId.RocketLoop);
            rocketLoop.clip = clipLoopRocket;
            rocketLoop.fadeInSeconds = 0.05f;
            rocketLoop.fadeOutSeconds = 0.08f;

            ClimbAudioLoopConfig freezeLoop = profile.GetLoopConfig(ClimbAudioEventId.FreezeLoop);
            freezeLoop.clip = clipLoopFreeze;
            freezeLoop.fadeInSeconds = 0.05f;
            freezeLoop.fadeOutSeconds = 0.08f;
        }

        static void WriteReport(string fileName)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TreeClimb Audio Verification Report ===");
            sb.AppendLine("Passed: " + passCount + " | Failed: " + failCount);
            sb.AppendLine();

            for (int i = 0; i < reportLines.Count; i++)
            {
                sb.AppendLine(reportLines[i]);
            }

            string reportText = sb.ToString();
            string logsDir = Path.Combine(Application.dataPath, "..", "Logs");
            Directory.CreateDirectory(logsDir);
            File.WriteAllText(Path.Combine(logsDir, fileName), reportText);

            Debug.Log(reportText);
        }
    }
}
