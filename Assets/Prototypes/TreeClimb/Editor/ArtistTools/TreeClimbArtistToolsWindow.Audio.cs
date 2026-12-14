using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace TreeClimb.Editor
{
    public sealed partial class TreeClimbArtistToolsWindow
    {
        enum AudioSubTab
        {
            Events = 0,
            Mixer = 1,
            Monitor = 2
        }

        enum AudioStatusFilter
        {
            All = 0,
            Assigned = 1,
            Missing = 2,
            Disabled = 3,
            Layered = 4,
            Looping = 5
        }

        enum MonitorOutcomeFilter
        {
            All = 0,
            PlayedOnly = 1,
            SkippedOnly = 2
        }

        // --- Serialized Audio Workspace State ---

        [SerializeField] AudioSubTab audioSubTab = AudioSubTab.Events;
        [SerializeField] ClimbAudioEventId selectedAudioEvent = ClimbAudioEventId.Land;
        [SerializeField] string audioSearchQuery = string.Empty;
        [SerializeField] int audioGroupFilter = -1;
        [SerializeField] AudioStatusFilter audioStatusFilter = AudioStatusFilter.All;
        [SerializeField] bool showAudioOverviewDetails = true;
        [SerializeField] bool showAdvancedPlayback;
        [SerializeField] bool showContextSection = true;
        [SerializeField] bool showAuditionParameters = true;

        // Simulated audition parameter state
        [SerializeField] float auditionImpactVelocity = 12f;
        [SerializeField] bool auditionBreakableLanding;
        [SerializeField] PlatformEnemyType auditionEnemyType = PlatformEnemyType.Moving;
        [SerializeField] float auditionFreezeRadius = 4.5f;
        [SerializeField] ClimbDeathReason auditionDeathReason = ClimbDeathReason.BeeSting;
        [SerializeField] PatternArchetype auditionPatternArchetype = PatternArchetype.Zigzag;
        [SerializeField] float auditionPatternIntensity = 0.5f;

        // Profile restore tracking (mirrors Bark demo restore UX)
        [SerializeField] ClimbAudioController audioRestoreTarget;
        [SerializeField] ClimbAudioProfile audioRestoreProfile;
        [SerializeField] bool canRestoreAudioProfile;

        // Live Monitor UI state
        [SerializeField] bool monitorAutoScroll = true;
        [SerializeField] bool monitorShowTriggerCounts;
        [SerializeField] int monitorEventFilter = -1;
        [SerializeField] MonitorOutcomeFilter monitorOutcomeFilter = MonitorOutcomeFilter.All;

        // Cached audio references and UI state
        ClimbAudioController audioController;
        readonly List<ClimbAudioProfile> audioProfiles = new List<ClimbAudioProfile>();
        readonly HashSet<string> expandedAudioOverrides = new HashSet<string>();
        readonly HashSet<int> collapsedAudioLayers = new HashSet<int>();

        Vector2 audioBrowserScroll;
        Vector2 audioInspectorScroll;
        Vector2 audioMonitorScroll;
        int lastMonitorRevision = -1;
        int pendingPatternOverrideChoice;

        // Preserved Play Mode mix adjustments so exiting Play Mode never silently loses mix work.
        bool hasPendingPostPlayMix;
        ClimbAudioProfile pendingPostPlayMixTarget;
        ClimbAudioController.LiveMixChannelState[] pendingPostPlayMixSnapshot;

        ClimbAudioProfile ActiveAudioProfile
        {
            get
            {
                if (audioController != null && audioController.audioProfile != null)
                {
                    return audioController.audioProfile;
                }

                if (audioProfiles.Count > 0)
                {
                    return audioProfiles[0];
                }

                return null;
            }
        }

        static readonly string[] AudioSubTabLabels = { "Events & Design", "Mixer", "Live Monitor" };
        static readonly string[] AudioStatusFilterLabels = { "All status", "Assigned", "Missing", "Disabled", "Layered", "Looping" };
        static readonly string[] MonitorOutcomeLabels = { "All outcomes", "Played / Loop", "Skipped" };

        static readonly ClimbAudioEventId[] AllBrowserAudioEvents =
        {
            ClimbAudioEventId.Land,
            ClimbAudioEventId.PlayerKnockback,
            ClimbAudioEventId.PlayerDeath,
            ClimbAudioEventId.BranchBreak,
            ClimbAudioEventId.Spring,
            ClimbAudioEventId.RocketStart,
            ClimbAudioEventId.RocketLoop,
            ClimbAudioEventId.RocketEnd,
            ClimbAudioEventId.FreezeStart,
            ClimbAudioEventId.FreezeLoop,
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

        static readonly ClimbAudioEventGroup[] AllEventGroups =
        {
            ClimbAudioEventGroup.Player,
            ClimbAudioEventGroup.Platforms,
            ClimbAudioEventGroup.Powerups,
            ClimbAudioEventGroup.Enemies,
            ClimbAudioEventGroup.DeathPresentation,
            ClimbAudioEventGroup.ProceduralPatterns
        };

        static readonly ClimbAudioCategory[] EventOutputCategories =
        {
            ClimbAudioCategory.Player,
            ClimbAudioCategory.Platforms,
            ClimbAudioCategory.Enemies,
            ClimbAudioCategory.Powerups,
            ClimbAudioCategory.DeathAndCinematics,
            ClimbAudioCategory.UI,
            ClimbAudioCategory.Ambience,
            ClimbAudioCategory.Music,
            ClimbAudioCategory.SFX
        };


        // --- Lifecycle & Cache Hooks ---

        void RefreshAudioProjectCache()
        {
            audioProfiles.Clear();

            string[] guids = AssetDatabase.FindAssets("t:ClimbAudioProfile", new[] { Root, Local });

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                ClimbAudioProfile profile = AssetDatabase.LoadAssetAtPath<ClimbAudioProfile>(path);

                if (profile != null)
                {
                    audioProfiles.Add(profile);
                }
            }

            audioProfiles.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
        }

        void RefreshAudioSceneCache(GameObject[] roots)
        {
            audioController = null;

            for (int i = 0; i < roots.Length; i++)
            {
                ClimbAudioController found = roots[i].GetComponentInChildren<ClimbAudioController>(true);

                if (found != null)
                {
                    audioController = found;
                    break;
                }
            }
        }

        void HandleAudioPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode)
            {
                CapturePendingPlayModeMixBeforeExit();
            }

            ClimbAudioEditorPreview.CleanupAll();
        }

        void CapturePendingPlayModeMixBeforeExit()
        {
            if (audioController == null || !audioController.HasUnsavedMixChanges || audioController.audioProfile == null)
            {
                return;
            }

            int channelCount = ClimbAudioProfile.AllMixerCategories.Length;
            pendingPostPlayMixSnapshot = new ClimbAudioController.LiveMixChannelState[channelCount];

            for (int i = 0; i < channelCount; i++)
            {
                ClimbAudioCategory category = ClimbAudioProfile.AllMixerCategories[i];
                pendingPostPlayMixSnapshot[i] = audioController.GetLiveMixState(category);
            }

            pendingPostPlayMixTarget = audioController.audioProfile;
            hasPendingPostPlayMix = true;
        }

        void ApplyPendingPostPlayMixToProfile()
        {
            if (!hasPendingPostPlayMix || pendingPostPlayMixTarget == null || pendingPostPlayMixSnapshot == null)
            {
                hasPendingPostPlayMix = false;
                return;
            }

            Undo.RecordObject(pendingPostPlayMixTarget, "Save Play Mode Audio Mix");
            pendingPostPlayMixTarget.EnsureDefaults();

            for (int i = 0; i < pendingPostPlayMixSnapshot.Length; i++)
            {
                ClimbAudioController.LiveMixChannelState state = pendingPostPlayMixSnapshot[i];
                ClimbAudioCategoryMix targetMix = pendingPostPlayMixTarget.GetCategoryMix(state.category);

                if (targetMix != null)
                {
                    targetMix.gainDb = state.gainDb;
                    targetMix.muted = state.muted;
                    targetMix.solo = state.solo;
                }
            }

            ClimbAudioAssetUtility.SaveProfile(pendingPostPlayMixTarget);
            hasPendingPostPlayMix = false;
            pendingPostPlayMixSnapshot = null;
            pendingPostPlayMixTarget = null;
        }

        void DiscardPendingPostPlayMix()
        {
            hasPendingPostPlayMix = false;
            pendingPostPlayMixSnapshot = null;
            pendingPostPlayMixTarget = null;
        }


        // --- Main Audio Page Entry Point ---

        void AudioPage()
        {
            ClimbAudioProfile profile = ActiveAudioProfile;

            DrawPendingPostPlayMixBanner();
            DrawAudioOverviewHeader(profile);

            GUILayout.Space(4f);

            int nextSubTab = GUILayout.Toolbar((int)audioSubTab, AudioSubTabLabels, GUILayout.Height(24f));

            if (nextSubTab != (int)audioSubTab)
            {
                audioSubTab = (AudioSubTab)nextSubTab;
                GUI.FocusControl(null);
            }

            GUILayout.Space(6f);

            if (audioSubTab == AudioSubTab.Events)
            {
                DrawAudioEventsWorkspace(profile);
            }
            else if (audioSubTab == AudioSubTab.Mixer)
            {
                DrawAudioMixerWorkspace(profile);
            }
            else
            {
                DrawAudioLiveMonitorWorkspace();
            }
        }

        void DrawPendingPostPlayMixBanner()
        {
            if (Application.isPlaying || !hasPendingPostPlayMix || pendingPostPlayMixTarget == null)
            {
                return;
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.HelpBox(
                    "Unsaved Play Mode mix adjustments were captured for '" +
                    pendingPostPlayMixTarget.name +
                    "'. Save them to the profile or discard.",
                    MessageType.Warning
                );

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Save Captured Mix to Profile", GUILayout.Height(24f)))
                    {
                        ApplyPendingPostPlayMixToProfile();
                    }

                    if (GUILayout.Button("Discard", GUILayout.Width(84f), GUILayout.Height(24f)))
                    {
                        DiscardPendingPostPlayMix();
                    }
                }
            }

            GUILayout.Space(4f);
        }

        void DrawAudioOverviewHeader(ClimbAudioProfile profile)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    showAudioOverviewDetails = EditorGUILayout.Foldout(
                        showAudioOverviewDetails,
                        "Audio workspace overview",
                        true,
                        EditorStyles.foldoutHeader
                    );

                    GUILayout.FlexibleSpace();

                    if (profile != null)
                    {
                        profile.CountAssignmentCoverage(
                            out int total,
                            out int assigned,
                            out int missing,
                            out int disabled
                        );

                        string summary = assigned + "/" + total + " assigned";

                        if (missing > 0)
                        {
                            summary += " · " + missing + " missing";
                        }

                        if (disabled > 0)
                        {
                            summary += " · " + disabled + " disabled";
                        }

                        GUILayout.Label(summary, caption);
                    }
                }

                if (!showAudioOverviewDetails)
                {
                    return;
                }

                GUILayout.Space(4f);


                // Active profile selection row

                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("Audio Profile", EditorStyles.miniBoldLabel, GUILayout.Width(90f));

                    EditorGUI.BeginChangeCheck();
                    ClimbAudioProfile chosen = (ClimbAudioProfile)EditorGUILayout.ObjectField(
                        profile,
                        typeof(ClimbAudioProfile),
                        false
                    );

                    if (EditorGUI.EndChangeCheck() && chosen != profile)
                    {
                        AssignAudioProfileToScene(chosen);
                        profile = ActiveAudioProfile;
                    }

                    if (audioProfiles.Count > 1 && GUILayout.Button("Switch", GUILayout.Width(58f)))
                    {
                        ShowAudioProfileSwitchMenu(profile);
                    }

                    if (profile != null && GUILayout.Button("Ping", GUILayout.Width(46f)))
                    {
                        Select(profile);
                    }
                }

                if (canRestoreAudioProfile &&
                    audioRestoreTarget != null &&
                    audioRestoreTarget == audioController &&
                    audioController.audioProfile != audioRestoreProfile)
                {
                    string restoreLabel = audioRestoreProfile != null
                        ? "Restore " + audioRestoreProfile.name
                        : "Restore unassigned profile";

                    if (GUILayout.Button(restoreLabel, GUILayout.Height(22f)))
                    {
                        AssignAudioProfileToScene(audioRestoreProfile);
                        profile = ActiveAudioProfile;
                    }
                }


                // Controller, AudioMixer, and Play Mode status

                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("Controller", EditorStyles.miniBoldLabel, GUILayout.Width(90f));

                    if (audioController != null)
                    {
                        string controllerStatus = Application.isPlaying
                            ? (audioController.IsSubscribed ? "Active & Subscribed" : "Present (Not Subscribed)")
                            : "Ready in Scene";

                        GUILayout.Label(controllerStatus, caption);
                        GUILayout.FlexibleSpace();

                        if (GUILayout.Button("Select", GUILayout.Width(58f)))
                        {
                            Select(audioController.gameObject);
                        }
                    }
                    else
                    {
                        GUILayout.Label("Not in active scene", caption);
                        GUILayout.FlexibleSpace();

                        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                        {
                            if (GUILayout.Button("Add to Scene", GUILayout.Width(100f)))
                            {
                                audioController = ClimbAudioAssetUtility.EnsureSceneAudioSetup(false);
                                OnProjectChange();
                            }
                        }
                    }
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("AudioMixer", EditorStyles.miniBoldLabel, GUILayout.Width(90f));

                    if (profile != null)
                    {
                        EditorGUI.BeginChangeCheck();
                        AudioMixer mixer = (AudioMixer)EditorGUILayout.ObjectField(
                            profile.audioMixer,
                            typeof(AudioMixer),
                            false
                        );

                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(profile, "Assign TreeClimb AudioMixer");
                            profile.audioMixer = mixer;
                            EditorUtility.SetDirty(profile);

                            if (Application.isPlaying && audioController != null)
                            {
                                audioController.ApplyProfile(profile, true);
                            }
                        }

                        if (profile.audioMixer == null && GUILayout.Button("Create", GUILayout.Width(58f)))
                        {
                            AudioMixer createdMixer = ClimbAudioAssetUtility.EnsureDefaultAudioMixer();

                            if (createdMixer != null)
                            {
                                Undo.RecordObject(profile, "Assign Default AudioMixer");
                                profile.audioMixer = createdMixer;
                                EditorUtility.SetDirty(profile);
                            }
                        }
                    }
                    else
                    {
                        GUILayout.Label("Create or assign a ClimbAudioProfile first.", caption);
                    }
                }

                if (Application.isPlaying && audioController != null)
                {
                    ClimbAudioRuntimeStats stats = audioController.GetRuntimeStats();
                    string loopState = "Loops: ";

                    if (stats.rocketLoopActive && stats.freezeLoopActive)
                    {
                        loopState += "Rocket + Freeze";
                    }
                    else if (stats.rocketLoopActive)
                    {
                        loopState += "Rocket";
                    }
                    else if (stats.freezeLoopActive)
                    {
                        loopState += "Freeze";
                    }
                    else
                    {
                        loopState += "Idle";
                    }

                    GUILayout.Label(
                        "Play Mode   /   Voices: " + stats.activeOneShotVoices + " / " + stats.totalVoicePoolSize +
                        "   ·   " + loopState,
                        caption
                    );
                }

                GUILayout.Space(4f);


                // Action buttons

                Grid(7, 112f, 4, index =>
                {
                    switch (index)
                    {
                        case 0:
                            if (GUILayout.Button("Create Profile", GUILayout.Height(22f)))
                            {
                                ClimbAudioProfile created = ClimbAudioAssetUtility.CreateNewProfile();

                                if (created != null)
                                {
                                    AssignAudioProfileToScene(created);
                                    OnProjectChange();
                                }
                            }
                            break;

                        case 1:
                            using (new EditorGUI.DisabledScope(profile == null))
                            {
                                if (GUILayout.Button("Duplicate", GUILayout.Height(22f)))
                                {
                                    ClimbAudioProfile copy = ClimbAudioAssetUtility.DuplicateProfile(profile);

                                    if (copy != null)
                                    {
                                        AssignAudioProfileToScene(copy);
                                        OnProjectChange();
                                    }
                                }
                            }
                            break;

                        case 2:
                            using (new EditorGUI.DisabledScope(profile == null))
                            {
                                if (GUILayout.Button("Select Profile", GUILayout.Height(22f)))
                                {
                                    Select(profile);
                                }
                            }
                            break;

                        case 3:
                            using (new EditorGUI.DisabledScope(profile == null))
                            {
                                bool dirty = profile != null && EditorUtility.IsDirty(profile);
                                string saveLabel = dirty ? "Save Profile *" : "Save Profile";

                                if (GUILayout.Button(saveLabel, GUILayout.Height(22f)))
                                {
                                    ClimbAudioAssetUtility.SaveProfile(profile);
                                }
                            }
                            break;

                        case 4:
                            if (GUILayout.Button("Open Mixer", GUILayout.Height(22f)))
                            {
                                ClimbAudioAssetUtility.OpenAudioMixerWindow(profile != null ? profile.audioMixer : null);
                            }
                            break;

                        case 5:
                            if (GUILayout.Button("Locate Audio", GUILayout.Height(22f)))
                            {
                                ClimbAudioAssetUtility.EnsureAndLocateAudioFolder();
                            }
                            break;

                        case 6:
                            if (GUILayout.Button("Audio Guide", GUILayout.Height(22f)))
                            {
                                OpenGuide(ClimbAudioAssetUtility.AudioGuidePath);
                            }
                            break;
                    }
                });
            }
        }

        void ShowAudioProfileSwitchMenu(ClimbAudioProfile current)
        {
            var menu = new GenericMenu();

            for (int i = 0; i < audioProfiles.Count; i++)
            {
                ClimbAudioProfile candidate = audioProfiles[i];

                if (candidate == null)
                {
                    continue;
                }

                menu.AddItem(
                    new GUIContent(candidate.name),
                    candidate == current,
                    () => AssignAudioProfileToScene(candidate)
                );
            }

            menu.ShowAsContext();
        }

        void AssignAudioProfileToScene(ClimbAudioProfile nextProfile)
        {
            if (audioController == null)
            {
                if (!Application.isPlaying)
                {
                    audioController = ClimbAudioAssetUtility.EnsureSceneAudioSetup(false);
                }

                if (audioController == null)
                {
                    return;
                }
            }

            if (!Application.isPlaying && nextProfile != null &&
                AssetDatabase.GetAssetPath(nextProfile).StartsWith("Assets/") &&
                audioController.gameObject.scene.path.StartsWith(Root + "/"))
            {
                EditorUtility.DisplayDialog("Local audio", "Enter Play Mode to audition local profiles.", "OK");
                return;
            }

            if (audioController.audioProfile == nextProfile)
            {
                return;
            }

            if (!canRestoreAudioProfile || audioRestoreTarget != audioController)
            {
                audioRestoreTarget = audioController;
                audioRestoreProfile = audioController.audioProfile;
                canRestoreAudioProfile = true;
            }

            Undo.RecordObject(audioController, "Assign TreeClimb Audio Profile");
            audioController.audioProfile = nextProfile;

            if (Application.isPlaying)
            {
                audioController.ApplyProfile(nextProfile, false);
            }
            else
            {
                EditorSceneManager.MarkSceneDirty(audioController.gameObject.scene);
            }

            RefreshScene();
        }


        // --- Sub-Tab 1: Events Browser & Event Editor ---

        void DrawAudioEventsWorkspace(ClimbAudioProfile profile)
        {
            if (profile == null)
            {
                EditorGUILayout.HelpBox(
                    "No ClimbAudioProfile is available yet. Click 'Create Profile' above or run " +
                    "'Tree Climb > Audio > Initialize Audio Assets & Scene' to create the default profile.",
                    MessageType.Info
                );

                if (GUILayout.Button("Initialize Default Audio Profile & Mixer", GUILayout.Height(26f)))
                {
                    ClimbAudioAssetUtility.InitializeAudioAssetsAndScene();
                    OnProjectChange();
                }

                return;
            }

            profile.EnsureDefaults();

            bool wideLayout = position.width >= 680f;

            if (wideLayout)
            {
                float browserWidth = Mathf.Clamp(position.width * 0.32f, 210f, 275f);

                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(browserWidth)))
                    {
                        DrawAudioEventBrowser(profile, true);
                    }

                    GUILayout.Space(6f);

                    using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
                    {
                        DrawSelectedAudioEventEditor(profile);
                    }
                }
            }
            else
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    DrawAudioEventBrowser(profile, false);
                }

                GUILayout.Space(6f);
                DrawSelectedAudioEventEditor(profile);
            }
        }

        void DrawAudioEventBrowser(ClimbAudioProfile profile, bool useInternalScroll)
        {
            GUILayout.Label("Gameplay Audio Events", strong);


            // Search and filter controls

            using (new EditorGUILayout.HorizontalScope())
            {
                audioSearchQuery = EditorGUILayout.TextField(audioSearchQuery, EditorStyles.toolbarSearchField);

                if (!string.IsNullOrEmpty(audioSearchQuery) && GUILayout.Button("×", EditorStyles.miniButton, GUILayout.Width(20f)))
                {
                    audioSearchQuery = string.Empty;
                    GUI.FocusControl(null);
                }
            }

            string[] groupOptions = new string[AllEventGroups.Length + 1];
            groupOptions[0] = "All groups";

            for (int i = 0; i < AllEventGroups.Length; i++)
            {
                groupOptions[i + 1] = ClimbAudioMath.GetEventGroupDisplayName(AllEventGroups[i]);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                int currentGroupIndex = audioGroupFilter + 1;
                int nextGroupIndex = EditorGUILayout.Popup(currentGroupIndex, groupOptions);
                audioGroupFilter = nextGroupIndex - 1;

                audioStatusFilter = (AudioStatusFilter)EditorGUILayout.Popup(
                    (int)audioStatusFilter,
                    AudioStatusFilterLabels
                );
            }

            GUILayout.Space(4f);

            if (useInternalScroll)
            {
                float maxHeight = Mathf.Max(260f, position.height - 260f);

                using (var scrollScope = new EditorGUILayout.ScrollViewScope(audioBrowserScroll, GUILayout.Height(maxHeight)))
                {
                    audioBrowserScroll = scrollScope.scrollPosition;
                    DrawFilteredEventBrowserList(profile);
                }
            }
            else
            {
                using (var scrollScope = new EditorGUILayout.ScrollViewScope(audioBrowserScroll, GUILayout.MaxHeight(200f)))
                {
                    audioBrowserScroll = scrollScope.scrollPosition;
                    DrawFilteredEventBrowserList(profile);
                }
            }
        }

        void DrawFilteredEventBrowserList(ClimbAudioProfile profile)
        {
            string query = audioSearchQuery != null ? audioSearchQuery.Trim() : string.Empty;
            int shownCount = 0;

            for (int g = 0; g < AllEventGroups.Length; g++)
            {
                ClimbAudioEventGroup group = AllEventGroups[g];

                if (audioGroupFilter >= 0 && audioGroupFilter != (int)group)
                {
                    continue;
                }

                bool drewGroupHeader = false;

                for (int e = 0; e < AllBrowserAudioEvents.Length; e++)
                {
                    ClimbAudioEventId eventId = AllBrowserAudioEvents[e];

                    if (ClimbAudioMath.GetEventGroup(eventId) != group)
                    {
                        continue;
                    }

                    if (!MatchesEventBrowserFilters(profile, eventId, query))
                    {
                        continue;
                    }

                    if (!drewGroupHeader)
                    {
                        GUILayout.Space(4f);
                        GUILayout.Label(ClimbAudioMath.GetEventGroupDisplayName(group), EditorStyles.miniBoldLabel);
                        drewGroupHeader = true;
                    }

                    DrawEventBrowserRow(profile, eventId);
                    shownCount++;
                }
            }

            if (shownCount == 0)
            {
                GUILayout.Label("No events match the current filter.", caption);
            }
        }

        bool MatchesEventBrowserFilters(ClimbAudioProfile profile, ClimbAudioEventId eventId, string query)
        {
            bool isLoop = ClimbAudioMath.IsPersistentLoop(eventId);
            bool assigned;
            bool enabled;
            bool layered = false;
            string name = ClimbAudioMath.GetDefaultDisplayName(eventId);

            if (isLoop)
            {
                ClimbAudioLoopConfig loop = profile.GetLoopConfig(eventId);
                assigned = loop != null && loop.HasValidClip;
                enabled = loop != null && loop.enabled;

                if (loop != null && !string.IsNullOrEmpty(loop.displayName))
                {
                    name = loop.displayName;
                }
            }
            else
            {
                ClimbAudioEventEntry entry = profile.GetEventEntry(eventId);
                assigned = entry != null && entry.HasAnyAssignedClip;
                enabled = entry != null && entry.enabled;
                layered = entry != null && entry.IsLayered;

                if (entry != null && !string.IsNullOrEmpty(entry.displayName))
                {
                    name = entry.displayName;
                }
            }

            switch (audioStatusFilter)
            {
                case AudioStatusFilter.Assigned:
                    if (!assigned)
                    {
                        return false;
                    }
                    break;

                case AudioStatusFilter.Missing:
                    if (assigned)
                    {
                        return false;
                    }
                    break;

                case AudioStatusFilter.Disabled:
                    if (enabled)
                    {
                        return false;
                    }
                    break;

                case AudioStatusFilter.Layered:
                    if (!layered)
                    {
                        return false;
                    }
                    break;

                case AudioStatusFilter.Looping:
                    if (!isLoop)
                    {
                        return false;
                    }
                    break;
            }

            if (string.IsNullOrEmpty(query))
            {
                return true;
            }

            if (name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                eventId.ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            return false;
        }

        void DrawEventBrowserRow(ClimbAudioProfile profile, ClimbAudioEventId eventId)
        {
            bool isSelected = selectedAudioEvent == eventId;
            bool isLoop = ClimbAudioMath.IsPersistentLoop(eventId);

            string displayName = ClimbAudioMath.GetDefaultDisplayName(eventId);
            string badge;
            Color badgeColor;

            if (isLoop)
            {
                ClimbAudioLoopConfig loop = profile.GetLoopConfig(eventId);
                bool enabled = loop != null && loop.enabled;
                bool assigned = loop != null && loop.HasValidClip;

                if (loop != null && !string.IsNullOrEmpty(loop.displayName))
                {
                    displayName = loop.displayName;
                }

                if (!enabled)
                {
                    badge = "Off";
                    badgeColor = new Color(0.6f, 0.6f, 0.6f);
                }
                else if (assigned)
                {
                    badge = "Loop";
                    badgeColor = new Color(0.35f, 0.82f, 0.92f);
                }
                else
                {
                    badge = "Missing";
                    badgeColor = new Color(0.92f, 0.66f, 0.28f);
                }
            }
            else
            {
                ClimbAudioEventEntry entry = profile.GetEventEntry(eventId);
                bool enabled = entry != null && entry.enabled;
                bool assigned = entry != null && entry.HasAnyAssignedClip;
                int variationCount = entry != null ? entry.TotalVariationCount : 0;
                bool layered = entry != null && entry.IsLayered;

                if (entry != null && !string.IsNullOrEmpty(entry.displayName))
                {
                    displayName = entry.displayName;
                }

                if (!enabled)
                {
                    badge = "Off";
                    badgeColor = new Color(0.6f, 0.6f, 0.6f);
                }
                else if (!assigned)
                {
                    badge = "Missing";
                    badgeColor = new Color(0.92f, 0.66f, 0.28f);
                }
                else if (layered)
                {
                    badge = "L" + entry.layers.Count + " · x" + variationCount;
                    badgeColor = new Color(0.45f, 0.85f, 0.55f);
                }
                else if (variationCount > 1)
                {
                    badge = "x" + variationCount;
                    badgeColor = new Color(0.45f, 0.85f, 0.55f);
                }
                else
                {
                    badge = "Ready";
                    badgeColor = new Color(0.45f, 0.85f, 0.55f);
                }
            }

            Color prevBg = GUI.backgroundColor;

            if (isSelected)
            {
                GUI.backgroundColor = new Color(0.35f, 0.62f, 0.86f);
            }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                GUI.backgroundColor = prevBg;

                if (GUILayout.Button(displayName, EditorStyles.label, GUILayout.ExpandWidth(true)))
                {
                    selectedAudioEvent = eventId;
                    GUI.FocusControl(null);
                    Repaint();
                }

                Color prevContent = GUI.contentColor;
                GUI.contentColor = badgeColor;
                GUILayout.Label(badge, EditorStyles.miniBoldLabel, GUILayout.Width(58f));
                GUI.contentColor = prevContent;
            }
        }


        // --- Selected Event / Loop Editor ---

        void DrawSelectedAudioEventEditor(ClimbAudioProfile profile)
        {
            if (ClimbAudioMath.IsPersistentLoop(selectedAudioEvent))
            {
                ClimbAudioLoopConfig loop = profile.GetLoopConfig(selectedAudioEvent);

                if (loop != null)
                {
                    DrawLoopConfigEditor(profile, loop);
                }

                return;
            }

            ClimbAudioEventEntry entry = profile.GetEventEntry(selectedAudioEvent);

            if (entry == null)
            {
                EditorGUILayout.HelpBox("Selected event was not found in the active profile.", MessageType.Warning);
                return;
            }

            DrawOneShotEventEditor(profile, entry);
        }

        void DrawOneShotEventEditor(ClimbAudioProfile profile, ClimbAudioEventEntry entry)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                // Header & Audition Controls

                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUILayout.VerticalScope())
                    {
                        GUILayout.Label(entry.displayName.ToUpperInvariant(), heading);
                        GUILayout.Label(
                            "Event ID: " + entry.eventId +
                            "   ·   Group: " + ClimbAudioMath.GetEventGroupDisplayName(ClimbAudioMath.GetEventGroup(entry.eventId)),
                            caption
                        );
                    }

                    GUILayout.FlexibleSpace();

                    using (new EditorGUI.DisabledScope(!entry.HasAnyAssignedClip))
                    {
                        if (GUILayout.Button("Audition Event", GUILayout.Width(104f), GUILayout.Height(26f)))
                        {
                            ClimbAudioPlayContext previewContext = BuildSimulatedAuditionContext(entry.eventId);
                            ClimbAudioEditorPreview.AuditionEvent(profile, entry, in previewContext);
                        }
                    }

                    if (GUILayout.Button("Stop", GUILayout.Width(54f), GUILayout.Height(26f)))
                    {
                        ClimbAudioEditorPreview.StopAll();
                    }
                }

                string routingBanner = ClimbAudioEditorPreview.IsPlayModeRouted
                    ? "Play Mode auditioning: routed through TreeClimb AudioMixer with live category mix and +12 dB headroom."
                    : "Edit Mode preview: direct clip/layer playback (unmixed, clamped at 0 dB). Enter Play Mode for final AudioMixer routing.";

                GUILayout.Label(routingBanner, caption);

                if (!entry.HasAnyAssignedClip)
                {
                    EditorGUILayout.HelpBox(
                        "No AudioClip assigned yet. Drag one or more AudioClips into the drop zone below.",
                        MessageType.Info
                    );
                }

                GUILayout.Space(6f);


                // Core Event Settings

                EditorGUI.BeginChangeCheck();

                bool nextEnabled = entry.enabled;
                bool nextMute = entry.mute;
                ClimbAudioCategory nextCategory = entry.category;
                float nextGainDb = entry.gainDb;
                float nextRandGainMin = entry.randomGainMinDb;
                float nextRandGainMax = entry.randomGainMaxDb;
                float nextPitchSt = entry.pitchSemitones;
                float nextRandPitchMin = entry.randomPitchMinSemitones;
                float nextRandPitchMax = entry.randomPitchMaxSemitones;
                float nextProb = entry.probability;
                float nextDelay = entry.delaySeconds;

                using (new EditorGUILayout.HorizontalScope())
                {
                    nextEnabled = EditorGUILayout.ToggleLeft("Enabled", nextEnabled, GUILayout.Width(84f));
                    nextMute = EditorGUILayout.ToggleLeft("Mute", nextMute, GUILayout.Width(68f));
                    GUILayout.FlexibleSpace();
                    GUILayout.Label("Output", EditorStyles.miniLabel, GUILayout.Width(44f));
                    nextCategory = DrawOutputCategoryPopup(nextCategory, 140f);
                }

                GUILayout.Space(4f);

                nextGainDb = EditorGUILayout.Slider("Gain (dB)", nextGainDb, ClimbAudioMath.MinEventGainDb, ClimbAudioMath.MaxEventGainDb);

                if (nextGainDb > 0.01f && profile.audioMixer == null)
                {
                    EditorGUILayout.HelpBox(
                        "Positive gain above 0 dB requires an assigned TreeClimb AudioMixer for headroom makeup.",
                        MessageType.Warning
                    );
                }

                DrawMinMaxRow("Random Gain (dB)", ref nextRandGainMin, ref nextRandGainMax, -12f, 12f);

                float pitchRatio = ClimbAudioMath.SemitonesToPitchRatio(nextPitchSt);
                nextPitchSt = EditorGUILayout.Slider(
                    new GUIContent("Pitch (st)  [" + pitchRatio.ToString("0.00") + "x]", "Base pitch offset in semitones."),
                    nextPitchSt,
                    ClimbAudioMath.MinPitchSemitones,
                    ClimbAudioMath.MaxPitchSemitones
                );

                DrawMinMaxRow("Random Pitch (st)", ref nextRandPitchMin, ref nextRandPitchMax, -12f, 12f);

                using (new EditorGUILayout.HorizontalScope())
                {
                    nextProb = EditorGUILayout.Slider("Probability", nextProb, 0f, 1f);
                }

                nextDelay = Mathf.Max(0f, EditorGUILayout.FloatField("Playback Delay (s)", nextDelay));

                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(profile, "Edit Audio Event Settings");
                    entry.enabled = nextEnabled;
                    entry.mute = nextMute;
                    entry.category = nextCategory;
                    entry.gainDb = nextGainDb;
                    entry.randomGainMinDb = Mathf.Min(nextRandGainMin, nextRandGainMax);
                    entry.randomGainMaxDb = Mathf.Max(nextRandGainMin, nextRandGainMax);
                    entry.pitchSemitones = nextPitchSt;
                    entry.randomPitchMinSemitones = Mathf.Min(nextRandPitchMin, nextRandPitchMax);
                    entry.randomPitchMaxSemitones = Mathf.Max(nextRandPitchMin, nextRandPitchMax);
                    entry.probability = nextProb;
                    entry.delaySeconds = nextDelay;
                    EditorUtility.SetDirty(profile);
                }


                // Advanced Playback Controls Foldout

                GUILayout.Space(4f);
                showAdvancedPlayback = EditorGUILayout.Foldout(showAdvancedPlayback, "Advanced playback & voice controls", true);

                if (showAdvancedPlayback)
                {
                    EditorGUI.indentLevel++;
                    EditorGUI.BeginChangeCheck();

                    float nextRetrigger = Mathf.Max(0f, EditorGUILayout.FloatField("Min Retrigger Interval (s)", entry.minRetriggerInterval));
                    int nextMaxVoices = EditorGUILayout.IntSlider("Max Simultaneous Voices", entry.maxSimultaneousVoices, 1, 16);
                    int nextPriority = EditorGUILayout.IntSlider(
                        new GUIContent("Voice Priority", "0 = Highest priority (e.g. Death), 256 = Lowest priority."),
                        entry.priority,
                        0,
                        256
                    );
                    ClimbAudioVoiceStealing nextStealing = (ClimbAudioVoiceStealing)EditorGUILayout.EnumPopup("Voice Stealing", entry.voiceStealing);
                    bool nextSpatial = EditorGUILayout.Toggle("Spatialize (3D Position)", entry.spatialize);
                    float nextBlend = entry.spatialBlend;

                    if (nextSpatial)
                    {
                        nextBlend = EditorGUILayout.Slider("Spatial Blend", entry.spatialBlend, 0f, 1f);
                    }

                    float nextPan = EditorGUILayout.Slider("Stereo Pan", entry.stereoPan, -1f, 1f);

                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(profile, "Edit Advanced Audio Playback");
                        entry.minRetriggerInterval = nextRetrigger;
                        entry.maxSimultaneousVoices = nextMaxVoices;
                        entry.priority = nextPriority;
                        entry.voiceStealing = nextStealing;
                        entry.spatialize = nextSpatial;
                        entry.spatialBlend = nextBlend;
                        entry.stereoPan = nextPan;
                        EditorUtility.SetDirty(profile);
                    }

                    EditorGUI.indentLevel--;
                }
            }

            GUILayout.Space(6f);


            // Layers & Sound Variations Section

            DrawLayersSection(profile, entry, entry.layers, "SOUND VARIATIONS & LAYERS", false);


            // Contextual Parameters & Overrides Section

            if (HasContextualFeatures(entry.eventId))
            {
                GUILayout.Space(6f);
                DrawContextualSection(profile, entry);
            }
        }

        void DrawLayersSection(
            ClimbAudioProfile profile,
            ClimbAudioEventEntry ownerEntry,
            List<ClimbAudioLayerConfig> layers,
            string sectionHeading,
            bool isOverrideLayers)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(sectionHeading, strong);
                    GUILayout.FlexibleSpace();

                    if (GUILayout.Button("+ Add Layer", GUILayout.Width(92f), GUILayout.Height(20f)))
                    {
                        Undo.RecordObject(profile, "Add Audio Layer");
                        layers.Add(new ClimbAudioLayerConfig
                        {
                            layerName = "Layer " + (layers.Count + 1)
                        });
                        EditorUtility.SetDirty(profile);
                    }
                }

                bool multiLayer = layers.Count > 1;

                if (multiLayer)
                {
                    GUILayout.Label(
                        "Multiple layers play simultaneously. Variations inside each layer choose one alternative clip.",
                        caption
                    );
                }
                else
                {
                    GUILayout.Label(
                        "Assign one or more AudioClip variations below. Use '+ Add Layer' to layer simultaneous sounds.",
                        caption
                    );
                }

                GUILayout.Space(4f);

                int removeLayerIndex = -1;

                for (int layerIdx = 0; layerIdx < layers.Count; layerIdx++)
                {
                    ClimbAudioLayerConfig layer = layers[layerIdx];

                    if (layer == null)
                    {
                        continue;
                    }

                    if (multiLayer)
                    {
                        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                        {
                            if (DrawLayerHeaderAndControls(profile, ownerEntry, layer, layerIdx, layers.Count, out bool wantsRemove))
                            {
                                DrawVariationListAndDropZone(profile, ownerEntry, layer);
                            }

                            if (wantsRemove)
                            {
                                removeLayerIndex = layerIdx;
                            }
                        }
                    }
                    else
                    {
                        DrawVariationListAndDropZone(profile, ownerEntry, layer);
                    }
                }

                if (removeLayerIndex >= 0 && layers.Count > 1)
                {
                    Undo.RecordObject(profile, "Remove Audio Layer");
                    layers.RemoveAt(removeLayerIndex);
                    EditorUtility.SetDirty(profile);
                }
            }
        }

        bool DrawLayerHeaderAndControls(
            ClimbAudioProfile profile,
            ClimbAudioEventEntry ownerEntry,
            ClimbAudioLayerConfig layer,
            int layerIdx,
            int totalLayers,
            out bool removeRequested)
        {
            removeRequested = false;
            int collapseKey = ((int)ownerEntry.eventId << 8) + layerIdx;
            bool expanded = !collapsedAudioLayers.Contains(collapseKey);

            using (new EditorGUILayout.HorizontalScope())
            {
                bool nextExpanded = EditorGUILayout.Foldout(
                    expanded,
                    "Layer " + (layerIdx + 1) + " — " + (string.IsNullOrEmpty(layer.layerName) ? "Unnamed" : layer.layerName),
                    true
                );

                if (nextExpanded != expanded)
                {
                    if (nextExpanded)
                    {
                        collapsedAudioLayers.Remove(collapseKey);
                    }
                    else
                    {
                        collapsedAudioLayers.Add(collapseKey);
                    }
                }

                GUILayout.FlexibleSpace();

                using (new EditorGUI.DisabledScope(!layer.HasValidVariation))
                {
                    if (GUILayout.Button("▶", GUILayout.Width(24f), GUILayout.Height(18f)))
                    {
                        ClimbAudioPlayContext ctx = BuildSimulatedAuditionContext(ownerEntry.eventId);
                        ClimbAudioEditorPreview.AuditionLayer(ownerEntry, layer, in ctx);
                    }
                }

                if (totalLayers > 1 && GUILayout.Button("Remove", GUILayout.Width(60f), GUILayout.Height(18f)))
                {
                    removeRequested = true;
                }
            }

            if (!expanded)
            {
                return false;
            }

            EditorGUI.BeginChangeCheck();
            string nextName = EditorGUILayout.TextField("Layer Name", layer.layerName);
            bool nextEnabled = EditorGUILayout.Toggle("Layer Enabled", layer.enabled);
            float nextGain = EditorGUILayout.Slider("Layer Gain (dB)", layer.gainDb, ClimbAudioMath.MinEventGainDb, ClimbAudioMath.MaxEventGainDb);
            float nextRandGainMin = layer.randomGainMinDb;
            float nextRandGainMax = layer.randomGainMaxDb;
            DrawMinMaxRow("Layer Random Gain (dB)", ref nextRandGainMin, ref nextRandGainMax, -12f, 12f);

            float nextPitch = EditorGUILayout.Slider("Layer Pitch (st)", layer.pitchSemitones, ClimbAudioMath.MinPitchSemitones, ClimbAudioMath.MaxPitchSemitones);
            float nextRandPitchMin = layer.randomPitchMinSemitones;
            float nextRandPitchMax = layer.randomPitchMaxSemitones;
            DrawMinMaxRow("Layer Random Pitch (st)", ref nextRandPitchMin, ref nextRandPitchMax, -12f, 12f);

            float nextProb = EditorGUILayout.Slider("Layer Probability", layer.probability, 0f, 1f);
            float nextDelay = Mathf.Max(0f, EditorGUILayout.FloatField("Layer Delay (s)", layer.delaySeconds));

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(profile, "Edit Audio Layer");
                layer.layerName = nextName;
                layer.enabled = nextEnabled;
                layer.gainDb = nextGain;
                layer.randomGainMinDb = Mathf.Min(nextRandGainMin, nextRandGainMax);
                layer.randomGainMaxDb = Mathf.Max(nextRandGainMin, nextRandGainMax);
                layer.pitchSemitones = nextPitch;
                layer.randomPitchMinSemitones = Mathf.Min(nextRandPitchMin, nextRandPitchMax);
                layer.randomPitchMaxSemitones = Mathf.Max(nextRandPitchMin, nextRandPitchMax);
                layer.probability = nextProb;
                layer.delaySeconds = nextDelay;
                EditorUtility.SetDirty(profile);
            }

            GUILayout.Space(4f);
            return true;
        }

        void DrawVariationListAndDropZone(
            ClimbAudioProfile profile,
            ClimbAudioEventEntry ownerEntry,
            ClimbAudioLayerConfig layer)
        {
            if (layer.variations == null)
            {
                layer.variations = new List<ClimbAudioClipVariation>();
            }

            int removeIndex = -1;
            int moveUpIndex = -1;
            int moveDownIndex = -1;

            for (int i = 0; i < layer.variations.Count; i++)
            {
                ClimbAudioClipVariation variation = layer.variations[i];

                if (variation == null)
                {
                    continue;
                }

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUI.BeginChangeCheck();
                        bool nextEnabled = EditorGUILayout.Toggle(variation.enabled, GUILayout.Width(16f));
                        AudioClip nextClip = (AudioClip)EditorGUILayout.ObjectField(
                            variation.clip,
                            typeof(AudioClip),
                            false
                        );

                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(profile, "Modify Audio Variation");
                            variation.enabled = nextEnabled;
                            variation.clip = nextClip;
                            EditorUtility.SetDirty(profile);
                        }

                        using (new EditorGUI.DisabledScope(variation.clip == null))
                        {
                            if (GUILayout.Button(new GUIContent("▶", "Preview this AudioClip"), GUILayout.Width(24f)))
                            {
                                ClimbAudioEditorPreview.AuditionSingleClip(
                                    variation.clip,
                                    ownerEntry.category,
                                    ownerEntry.gainDb + layer.gainDb + variation.gainOffsetDb,
                                    ownerEntry.pitchSemitones + layer.pitchSemitones + variation.pitchOffsetSemitones
                                );
                            }

                            if (GUILayout.Button(new GUIContent("◎", "Locate clip in Project window"), GUILayout.Width(24f)))
                            {
                                Select(variation.clip);
                            }
                        }

                        using (new EditorGUI.DisabledScope(i == 0))
                        {
                            if (GUILayout.Button("▲", GUILayout.Width(22f)))
                            {
                                moveUpIndex = i;
                            }
                        }

                        using (new EditorGUI.DisabledScope(i >= layer.variations.Count - 1))
                        {
                            if (GUILayout.Button("▼", GUILayout.Width(22f)))
                            {
                                moveDownIndex = i;
                            }
                        }

                        if (GUILayout.Button(new GUIContent("×", "Remove from event (keeps source asset)"), GUILayout.Width(22f)))
                        {
                            removeIndex = i;
                        }
                    }

                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUI.BeginChangeCheck();
                        float nextWeight = variation.weight;

                        if (layer.selectionMode == ClimbAudioSelectionMode.WeightedRandom)
                        {
                            GUILayout.Label("Weight", EditorStyles.miniLabel, GUILayout.Width(42f));
                            nextWeight = Mathf.Max(0.01f, EditorGUILayout.FloatField(variation.weight, GUILayout.Width(44f)));
                        }

                        GUILayout.Label("Gain dB", EditorStyles.miniLabel, GUILayout.Width(46f));
                        float nextGain = Mathf.Clamp(
                            EditorGUILayout.FloatField(variation.gainOffsetDb, GUILayout.Width(44f)),
                            ClimbAudioMath.MinEventGainDb,
                            ClimbAudioMath.MaxEventGainDb
                        );

                        GUILayout.Label("Pitch st", EditorStyles.miniLabel, GUILayout.Width(46f));
                        float nextPitch = Mathf.Clamp(
                            EditorGUILayout.FloatField(variation.pitchOffsetSemitones, GUILayout.Width(44f)),
                            ClimbAudioMath.MinPitchSemitones,
                            ClimbAudioMath.MaxPitchSemitones
                        );

                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(profile, "Edit Variation Offsets");
                            variation.weight = nextWeight;
                            variation.gainOffsetDb = nextGain;
                            variation.pitchOffsetSemitones = nextPitch;
                            EditorUtility.SetDirty(profile);
                        }

                        GUILayout.FlexibleSpace();

                        if (variation.clip != null)
                        {
                            GUILayout.Label(variation.clip.length.ToString("0.00") + " s", caption);
                        }
                    }
                }
            }

            if (removeIndex >= 0)
            {
                Undo.RecordObject(profile, "Remove Audio Variation");
                layer.variations.RemoveAt(removeIndex);
                EditorUtility.SetDirty(profile);
            }
            else if (moveUpIndex > 0)
            {
                Undo.RecordObject(profile, "Reorder Audio Variation");
                ClimbAudioClipVariation item = layer.variations[moveUpIndex];
                layer.variations.RemoveAt(moveUpIndex);
                layer.variations.Insert(moveUpIndex - 1, item);
                EditorUtility.SetDirty(profile);
            }
            else if (moveDownIndex >= 0 && moveDownIndex < layer.variations.Count - 1)
            {
                Undo.RecordObject(profile, "Reorder Audio Variation");
                ClimbAudioClipVariation item = layer.variations[moveDownIndex];
                layer.variations.RemoveAt(moveDownIndex);
                layer.variations.Insert(moveDownIndex + 1, item);
                EditorUtility.SetDirty(profile);
            }


            // Drag-and-drop AudioClip & external audio file drop zone

            DrawAudioClipDropZone(
                "Drop AudioClips here (or drag WAV/OGG/MP3 from Explorer)",
                ownerEntry.category,
                droppedClips =>
                {
                    if (droppedClips == null || droppedClips.Count == 0)
                    {
                        return;
                    }

                    Undo.RecordObject(profile, "Add Dropped AudioClips");

                    for (int c = 0; c < droppedClips.Count; c++)
                    {
                        if (droppedClips[c] != null)
                        {
                            layer.variations.Add(new ClimbAudioClipVariation
                            {
                                clip = droppedClips[c],
                                weight = 1f,
                                enabled = true
                            });
                        }
                    }

                    EditorUtility.SetDirty(profile);
                }
            );


            // Selection mode and quick add row

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                ClimbAudioSelectionMode nextMode = (ClimbAudioSelectionMode)EditorGUILayout.EnumPopup(
                    "Selection",
                    layer.selectionMode
                );
                bool nextPreventRepeat = EditorGUILayout.ToggleLeft(
                    "Prevent Repeats",
                    layer.preventImmediateRepeat,
                    GUILayout.Width(116f)
                );

                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(profile, "Edit Variation Selection");
                    layer.selectionMode = nextMode;
                    layer.preventImmediateRepeat = nextPreventRepeat;
                    EditorUtility.SetDirty(profile);
                }

                if (GUILayout.Button("+ Slot", GUILayout.Width(54f)))
                {
                    Undo.RecordObject(profile, "Add Empty Clip Slot");
                    layer.variations.Add(new ClimbAudioClipVariation());
                    EditorUtility.SetDirty(profile);
                }
            }
        }

        void DrawAudioClipDropZone(string label, ClimbAudioCategory importCategory, Action<List<AudioClip>> onClipsDropped)
        {
            Rect dropRect = GUILayoutUtility.GetRect(0f, 38f, GUILayout.ExpandWidth(true));
            Event evt = Event.current;
            bool isHovering = dropRect.Contains(evt.mousePosition);
            bool hasValidDrag = isHovering && HasDraggableAudioPayload();

            Color prevColor = GUI.backgroundColor;
            GUI.backgroundColor = hasValidDrag
                ? new Color(0.4f, 0.78f, 0.55f)
                : new Color(0.75f, 0.78f, 0.82f);

            GUI.Box(dropRect, label, EditorStyles.helpBox);
            GUI.backgroundColor = prevColor;

            if (!isHovering)
            {
                return;
            }

            if (evt.type == EventType.DragUpdated && hasValidDrag)
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                evt.Use();
            }
            else if (evt.type == EventType.DragPerform && hasValidDrag)
            {
                DragAndDrop.AcceptDrag();
                List<AudioClip> collected = ExtractDroppedAudioClips(importCategory);

                if (collected.Count > 0)
                {
                    onClipsDropped?.Invoke(collected);
                }

                evt.Use();
                Repaint();
            }
        }

        static bool HasDraggableAudioPayload()
        {
            Object[] refs = DragAndDrop.objectReferences;

            if (refs != null)
            {
                for (int i = 0; i < refs.Length; i++)
                {
                    if (refs[i] is AudioClip)
                    {
                        return true;
                    }
                }
            }

            string[] paths = DragAndDrop.paths;

            if (paths != null)
            {
                for (int i = 0; i < paths.Length; i++)
                {
                    if (ClimbAudioAssetUtility.IsSupportedAudioFilePath(paths[i]))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        static List<AudioClip> ExtractDroppedAudioClips(ClimbAudioCategory importCategory)
        {
            var clips = new List<AudioClip>();
            Object[] refs = DragAndDrop.objectReferences;

            if (refs != null)
            {
                for (int i = 0; i < refs.Length; i++)
                {
                    if (refs[i] is AudioClip clip)
                    {
                        clips.Add(clip);
                    }
                }
            }

            if (clips.Count == 0 && DragAndDrop.paths != null && DragAndDrop.paths.Length > 0)
            {
                List<AudioClip> imported = ClimbAudioAssetUtility.ImportExternalAudioFiles(
                    DragAndDrop.paths,
                    importCategory
                );

                for (int i = 0; i < imported.Count; i++)
                {
                    clips.Add(imported[i]);
                }
            }

            return clips;
        }


        // --- Contextual Parameters & Overrides ---

        static bool HasContextualFeatures(ClimbAudioEventId eventId)
        {
            switch (eventId)
            {
                case ClimbAudioEventId.Land:
                case ClimbAudioEventId.EnemyStomp:
                case ClimbAudioEventId.FreezeStart:
                case ClimbAudioEventId.PlayerDeath:
                case ClimbAudioEventId.DeathImpact:
                case ClimbAudioEventId.DeathCauseRevealed:
                case ClimbAudioEventId.DeathResultsPresented:
                case ClimbAudioEventId.PatternEntered:
                    return true;
                default:
                    return false;
            }
        }

        static bool SupportsParameterMapping(ClimbAudioEventId eventId)
        {
            return eventId == ClimbAudioEventId.Land ||
                eventId == ClimbAudioEventId.FreezeStart ||
                eventId == ClimbAudioEventId.PatternEntered;
        }

        void DrawContextualSection(ClimbAudioProfile profile, ClimbAudioEventEntry entry)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                showContextSection = EditorGUILayout.Foldout(
                    showContextSection,
                    "CONTEXT PARAMETERS & OVERRIDES",
                    true,
                    EditorStyles.foldoutHeader
                );

                if (!showContextSection)
                {
                    return;
                }

                GUILayout.Space(4f);


                // Parameter response curve mapping

                if (SupportsParameterMapping(entry.eventId) && entry.parameterMapping != null)
                {
                    DrawParameterMappingEditor(profile, entry.parameterMapping);
                    GUILayout.Space(6f);
                }


                // Context override list

                if (entry.eventId == ClimbAudioEventId.PatternEntered)
                {
                    DrawAddPatternArchetypeOverrideRow(profile, entry);
                }

                if (entry.contextOverrides != null && entry.contextOverrides.Count > 0)
                {
                    GUILayout.Label("Context-Specific Sound Overrides", EditorStyles.miniBoldLabel);
                    GUILayout.Label(
                        "Enable an override and assign clips to play specialized audio for that gameplay context. Disabled or empty overrides automatically fall back to the base event layers.",
                        caption
                    );

                    int removeOverrideIdx = -1;

                    for (int i = 0; i < entry.contextOverrides.Count; i++)
                    {
                        ClimbAudioContextOverride ctxOverride = entry.contextOverrides[i];

                        if (ctxOverride == null)
                        {
                            continue;
                        }

                        ctxOverride.EnsureDefaultLayer();
                        string expandKey = entry.eventId + ":" + ctxOverride.contextKey;
                        bool expanded = expandedAudioOverrides.Contains(expandKey);

                        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                        {
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                EditorGUI.BeginChangeCheck();
                                bool nextEnabled = EditorGUILayout.Toggle(ctxOverride.enabled, GUILayout.Width(16f));

                                if (EditorGUI.EndChangeCheck())
                                {
                                    Undo.RecordObject(profile, "Toggle Context Override");
                                    ctxOverride.enabled = nextEnabled;
                                    EditorUtility.SetDirty(profile);
                                }

                                string statusSuffix = ctxOverride.HasValidAudio ? "  [Assigned]" : "  [Fallback]";
                                bool nextExpanded = EditorGUILayout.Foldout(
                                    expanded,
                                    ctxOverride.displayLabel + statusSuffix,
                                    true
                                );

                                if (nextExpanded != expanded)
                                {
                                    if (nextExpanded)
                                    {
                                        expandedAudioOverrides.Add(expandKey);
                                    }
                                    else
                                    {
                                        expandedAudioOverrides.Remove(expandKey);
                                    }
                                }

                                if (entry.eventId == ClimbAudioEventId.PatternEntered &&
                                    GUILayout.Button("×", GUILayout.Width(22f)))
                                {
                                    removeOverrideIdx = i;
                                }
                            }

                            if (expanded)
                            {
                                EditorGUI.BeginChangeCheck();
                                float nextGainOffset = EditorGUILayout.Slider("Override Gain Offset (dB)", ctxOverride.gainOffsetDb, -24f, 12f);
                                float nextPitchOffset = EditorGUILayout.Slider("Override Pitch Offset (st)", ctxOverride.pitchOffsetSemitones, -12f, 12f);

                                if (EditorGUI.EndChangeCheck())
                                {
                                    Undo.RecordObject(profile, "Edit Context Override Offsets");
                                    ctxOverride.gainOffsetDb = nextGainOffset;
                                    ctxOverride.pitchOffsetSemitones = nextPitchOffset;
                                    EditorUtility.SetDirty(profile);
                                }

                                DrawLayersSection(profile, entry, ctxOverride.layers, "Override Variations & Layers", true);
                            }
                        }
                    }

                    if (removeOverrideIdx >= 0)
                    {
                        Undo.RecordObject(profile, "Remove Pattern Archetype Override");
                        entry.contextOverrides.RemoveAt(removeOverrideIdx);
                        EditorUtility.SetDirty(profile);
                    }
                }


                // Audition parameter simulator

                GUILayout.Space(6f);
                DrawSimulatedAuditionParameters(entry.eventId);
            }
        }

        void DrawParameterMappingEditor(ClimbAudioProfile profile, ClimbAudioParameterMapping mapping)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUI.BeginChangeCheck();
                string title = mapping.parameterLabel + " Mapping";

                if (!string.IsNullOrEmpty(mapping.unitsLabel))
                {
                    title += " (" + mapping.unitsLabel + ")";
                }

                bool nextEnabled = EditorGUILayout.ToggleLeft(title, mapping.enabled, EditorStyles.boldLabel);

                float nextInputMin = mapping.inputMin;
                float nextInputMax = mapping.inputMax;
                AnimationCurve nextCurve = mapping.responseCurve;
                bool nextAffectGain = mapping.affectGain;
                float nextMinGain = mapping.minGainDb;
                float nextMaxGain = mapping.maxGainDb;
                bool nextAffectPitch = mapping.affectPitch;
                float nextMinPitch = mapping.minPitchSemitones;
                float nextMaxPitch = mapping.maxPitchSemitones;

                if (nextEnabled)
                {
                    DrawMinMaxRow("Input Range", ref nextInputMin, ref nextInputMax, 0f, 100f);
                    nextCurve = EditorGUILayout.CurveField(
                        "Response Curve",
                        mapping.responseCurve ?? AnimationCurve.Linear(0f, 0f, 1f, 1f),
                        Color.cyan,
                        new Rect(0f, 0f, 1f, 1f)
                    );

                    nextAffectGain = EditorGUILayout.Toggle("Map to Gain (dB)", mapping.affectGain);

                    if (nextAffectGain)
                    {
                        DrawMinMaxRow("Gain Output (dB)", ref nextMinGain, ref nextMaxGain, -36f, 12f);
                    }

                    nextAffectPitch = EditorGUILayout.Toggle("Map to Pitch (st)", mapping.affectPitch);

                    if (nextAffectPitch)
                    {
                        DrawMinMaxRow("Pitch Output (st)", ref nextMinPitch, ref nextMaxPitch, -12f, 12f);
                    }
                }

                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(profile, "Edit Parameter Mapping");
                    mapping.enabled = nextEnabled;
                    mapping.inputMin = nextInputMin;
                    mapping.inputMax = Mathf.Max(nextInputMin + 0.01f, nextInputMax);
                    mapping.responseCurve = nextCurve;
                    mapping.affectGain = nextAffectGain;
                    mapping.minGainDb = nextMinGain;
                    mapping.maxGainDb = nextMaxGain;
                    mapping.affectPitch = nextAffectPitch;
                    mapping.minPitchSemitones = nextMinPitch;
                    mapping.maxPitchSemitones = nextMaxPitch;
                    EditorUtility.SetDirty(profile);
                }
            }
        }

        void DrawAddPatternArchetypeOverrideRow(ClimbAudioProfile profile, ClimbAudioEventEntry entry)
        {
            string[] archetypeNames = Enum.GetNames(typeof(PatternArchetype));

            using (new EditorGUILayout.HorizontalScope())
            {
                pendingPatternOverrideChoice = EditorGUILayout.Popup(
                    "Archetype Override",
                    Mathf.Clamp(pendingPatternOverrideChoice, 0, archetypeNames.Length - 1),
                    archetypeNames
                );

                if (GUILayout.Button("Add", GUILayout.Width(52f)))
                {
                    string key = archetypeNames[pendingPatternOverrideChoice];

                    if (entry.FindContextOverride(key) == null)
                    {
                        Undo.RecordObject(profile, "Add Pattern Archetype Override");
                        var added = new ClimbAudioContextOverride
                        {
                            contextKey = key,
                            displayLabel = ObjectNames.NicifyVariableName(key),
                            enabled = true
                        };
                        added.EnsureDefaultLayer();
                        entry.contextOverrides.Add(added);
                        expandedAudioOverrides.Add(entry.eventId + ":" + key);
                        EditorUtility.SetDirty(profile);
                    }
                }
            }
        }

        void DrawSimulatedAuditionParameters(ClimbAudioEventId eventId)
        {
            showAuditionParameters = EditorGUILayout.Foldout(showAuditionParameters, "Audition Simulator Parameters", true);

            if (!showAuditionParameters)
            {
                return;
            }

            switch (eventId)
            {
                case ClimbAudioEventId.Land:
                    auditionImpactVelocity = EditorGUILayout.Slider("Test Impact Velocity (u/s)", auditionImpactVelocity, 0f, 30f);
                    auditionBreakableLanding = EditorGUILayout.Toggle("Test Breakable Branch", auditionBreakableLanding);
                    break;

                case ClimbAudioEventId.EnemyStomp:
                    auditionEnemyType = (PlatformEnemyType)EditorGUILayout.EnumPopup("Test Enemy Type", auditionEnemyType);
                    break;

                case ClimbAudioEventId.FreezeStart:
                    auditionFreezeRadius = EditorGUILayout.Slider("Test Freeze Radius (u)", auditionFreezeRadius, 1f, 12f);
                    break;

                case ClimbAudioEventId.PlayerDeath:
                case ClimbAudioEventId.DeathImpact:
                case ClimbAudioEventId.DeathCauseRevealed:
                case ClimbAudioEventId.DeathResultsPresented:
                    auditionDeathReason = (ClimbDeathReason)EditorGUILayout.EnumPopup("Test Death Cause", auditionDeathReason);
                    break;

                case ClimbAudioEventId.PatternEntered:
                    auditionPatternArchetype = (PatternArchetype)EditorGUILayout.EnumPopup("Test Archetype", auditionPatternArchetype);
                    auditionPatternIntensity = EditorGUILayout.Slider("Test Intensity", auditionPatternIntensity, 0f, 1f);
                    break;
            }
        }

        ClimbAudioPlayContext BuildSimulatedAuditionContext(ClimbAudioEventId eventId)
        {
            var context = new ClimbAudioPlayContext
            {
                worldPosition = Vector2.zero,
                impactVelocity = auditionImpactVelocity,
                isBreakable = auditionBreakableLanding,
                enemyType = auditionEnemyType,
                stompReward = 50,
                freezeRadius = auditionFreezeRadius,
                patternId = "AuditionPattern",
                patternArchetype = auditionPatternArchetype,
                patternIntensity = auditionPatternIntensity,
                scoreAtDeath = 1200,
                maxHeightAtDeath = 12f
            };

            if (eventId == ClimbAudioEventId.PlayerDeath ||
                eventId == ClimbAudioEventId.DeathImpact ||
                eventId == ClimbAudioEventId.DeathCauseRevealed ||
                eventId == ClimbAudioEventId.DeathResultsPresented)
            {
                context.hasDeathContext = true;
                context.deathContext = new ClimbDeathContext
                {
                    reason = auditionDeathReason,
                    headline = ClimbDeathContext.FormatHeadline(auditionDeathReason)
                };
            }

            return context;
        }


        // --- Persistent Loop Editor ---

        void DrawLoopConfigEditor(ClimbAudioProfile profile, ClimbAudioLoopConfig loop)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUILayout.VerticalScope())
                    {
                        GUILayout.Label(loop.displayName.ToUpperInvariant(), heading);
                        string triggerInfo = loop.loopId == ClimbAudioEventId.RocketLoop
                            ? "Lifecycle: starts on OnRocketStart, stops on OnRocketEnd / Death / Reset / Pause."
                            : "Lifecycle: starts on OnFreezeStart, stops on OnFreezeEnd / Death / Reset / Pause.";
                        GUILayout.Label(triggerInfo, caption);
                    }

                    GUILayout.FlexibleSpace();

                    using (new EditorGUI.DisabledScope(loop.clip == null))
                    {
                        if (GUILayout.Button("Audition Loop", GUILayout.Width(100f), GUILayout.Height(26f)))
                        {
                            ClimbAudioEditorPreview.AuditionLoop(loop);
                        }
                    }

                    if (GUILayout.Button("Stop", GUILayout.Width(54f), GUILayout.Height(26f)))
                    {
                        ClimbAudioEditorPreview.StopAll();
                    }
                }

                GUILayout.Space(6f);

                EditorGUI.BeginChangeCheck();

                bool nextEnabled = loop.enabled;
                bool nextMute = loop.mute;
                ClimbAudioCategory nextCategory = loop.category;
                AudioClip nextClip = loop.clip;
                float nextGain = loop.gainDb;
                float nextPitch = loop.pitchSemitones;
                float nextFadeIn = loop.fadeInSeconds;
                float nextFadeOut = loop.fadeOutSeconds;
                ClimbAudioLoopPauseBehavior nextPauseBehavior = loop.pauseBehavior;
                bool nextRestartOnRetrigger = loop.restartOnRetrigger;
                float nextPan = loop.stereoPan;

                using (new EditorGUILayout.HorizontalScope())
                {
                    nextEnabled = EditorGUILayout.ToggleLeft("Enabled", nextEnabled, GUILayout.Width(84f));
                    nextMute = EditorGUILayout.ToggleLeft("Mute", nextMute, GUILayout.Width(68f));
                    GUILayout.FlexibleSpace();
                    GUILayout.Label("Output", EditorStyles.miniLabel, GUILayout.Width(44f));
                    nextCategory = DrawOutputCategoryPopup(nextCategory, 140f);
                }

                GUILayout.Space(4f);

                using (new EditorGUILayout.HorizontalScope())
                {
                    nextClip = (AudioClip)EditorGUILayout.ObjectField("Loop Clip", nextClip, typeof(AudioClip), false);

                    using (new EditorGUI.DisabledScope(nextClip == null))
                    {
                        if (GUILayout.Button("◎", GUILayout.Width(24f)))
                        {
                            Select(nextClip);
                        }

                        if (GUILayout.Button("×", GUILayout.Width(22f)))
                        {
                            nextClip = null;
                        }
                    }
                }

                DrawAudioClipDropZone(
                    "Drop looping AudioClip here (or audio file from Explorer)",
                    loop.category,
                    dropped =>
                    {
                        if (dropped.Count > 0 && dropped[0] != null)
                        {
                            Undo.RecordObject(profile, "Assign Loop AudioClip");
                            loop.clip = dropped[0];
                            EditorUtility.SetDirty(profile);
                        }
                    }
                );

                GUILayout.Space(4f);

                nextGain = EditorGUILayout.Slider("Loop Gain (dB)", nextGain, ClimbAudioMath.MinEventGainDb, ClimbAudioMath.MaxEventGainDb);
                float pitchRatio = ClimbAudioMath.SemitonesToPitchRatio(nextPitch);
                nextPitch = EditorGUILayout.Slider(
                    "Pitch (st)  [" + pitchRatio.ToString("0.00") + "x]",
                    nextPitch,
                    ClimbAudioMath.MinPitchSemitones,
                    ClimbAudioMath.MaxPitchSemitones
                );
                nextFadeIn = Mathf.Max(0f, EditorGUILayout.FloatField("Fade-In Duration (s)", nextFadeIn));
                nextFadeOut = Mathf.Max(0f, EditorGUILayout.FloatField("Fade-Out Duration (s)", nextFadeOut));
                nextPauseBehavior = (ClimbAudioLoopPauseBehavior)EditorGUILayout.EnumPopup("Pause Behavior", nextPauseBehavior);
                nextRestartOnRetrigger = EditorGUILayout.Toggle(
                    new GUIContent("Restart on Extension", "When off, collecting another rocket/freeze while active seamlessly continues the existing loop."),
                    nextRestartOnRetrigger
                );
                nextPan = EditorGUILayout.Slider("Stereo Pan", nextPan, -1f, 1f);

                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(profile, "Edit Persistent Loop Settings");
                    loop.enabled = nextEnabled;
                    loop.mute = nextMute;
                    loop.category = nextCategory;
                    loop.clip = nextClip;
                    loop.gainDb = nextGain;
                    loop.pitchSemitones = nextPitch;
                    loop.fadeInSeconds = nextFadeIn;
                    loop.fadeOutSeconds = nextFadeOut;
                    loop.pauseBehavior = nextPauseBehavior;
                    loop.restartOnRetrigger = nextRestartOnRetrigger;
                    loop.stereoPan = nextPan;
                    EditorUtility.SetDirty(profile);
                }
            }
        }


        // --- Sub-Tab 2: Audio Mixer ---

        void DrawAudioMixerWorkspace(ClimbAudioProfile profile)
        {
            if (profile == null)
            {
                EditorGUILayout.HelpBox("Assign or create a ClimbAudioProfile to configure category mixing.", MessageType.Info);
                return;
            }

            profile.EnsureDefaults();
            bool livePlayMode = Application.isPlaying && audioController != null;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("TREECLIMB AUDIO MIXER", heading);
                    GUILayout.FlexibleSpace();

                    if (livePlayMode)
                    {
                        string modeText = audioController.HasUnsavedMixChanges
                            ? "Live Play Mode Mix (Unsaved)"
                            : "Live Play Mode Mix";
                        GUILayout.Label(modeText, EditorStyles.miniBoldLabel);
                    }
                    else
                    {
                        GUILayout.Label("Profile Persistent Mix (Edit Mode)", caption);
                    }
                }

                if (profile.audioMixer == null)
                {
                    EditorGUILayout.HelpBox(
                        "No Unity AudioMixer is assigned to this profile. Assign TreeClimbAudioMixer.mixer so category faders, mute/solo, and +12 dB event headroom operate at runtime.",
                        MessageType.Warning
                    );
                }
                else
                {
                    GUILayout.Label(
                        "Gain range: -60 dB to +6 dB per bus (with +12 dB internal DSP headroom for positive event gain).",
                        caption
                    );
                }

                if (livePlayMode && audioController.HasUnsavedMixChanges)
                {
                    GUILayout.Space(4f);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("Save Live Mix to Profile", GUILayout.Height(24f)))
                        {
                            Undo.RecordObject(profile, "Save Live Audio Mix to Profile");
                            audioController.CopyLiveMixToProfile(profile);
                            ClimbAudioAssetUtility.SaveProfile(profile);
                        }

                        if (GUILayout.Button("Revert to Profile", GUILayout.Width(120f), GUILayout.Height(24f)))
                        {
                            audioController.RevertLiveMixToProfile();
                        }
                    }
                }

                if (livePlayMode)
                {
                    GUILayout.Space(6f);
                    DrawRealMasterOutputMeter();
                }

                GUILayout.Space(6f);


                // Mixer channel strips

                for (int i = 0; i < ClimbAudioProfile.AllMixerCategories.Length; i++)
                {
                    ClimbAudioCategory category = ClimbAudioProfile.AllMixerCategories[i];
                    DrawMixerChannelStrip(profile, category, livePlayMode);
                }

                GUILayout.Space(6f);

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Reset Mix", GUILayout.Height(24f)))
                    {
                        if (livePlayMode)
                        {
                            audioController.ResetLiveMixToDefaults();
                        }
                        else
                        {
                            Undo.RecordObject(profile, "Reset Audio Mix to Defaults");
                            profile.ResetMixToDefaults();
                            EditorUtility.SetDirty(profile);
                        }
                    }

                    if (!livePlayMode && GUILayout.Button("Save Profile", GUILayout.Height(24f)))
                    {
                        ClimbAudioAssetUtility.SaveProfile(profile);
                    }

                    if (GUILayout.Button("Open Unity AudioMixer", GUILayout.Height(24f)))
                    {
                        ClimbAudioAssetUtility.OpenAudioMixerWindow(profile.audioMixer);
                    }
                }
            }
        }

        void DrawRealMasterOutputMeter()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    audioController.MeteringEnabled = EditorGUILayout.ToggleLeft(
                        "Master Output Meter (Measured)",
                        audioController.MeteringEnabled,
                        EditorStyles.boldLabel,
                        GUILayout.Width(220f)
                    );

                    GUILayout.FlexibleSpace();

                    if (audioController.MeteringEnabled && GUILayout.Button("Reset Peak", GUILayout.Width(82f), GUILayout.Height(18f)))
                    {
                        audioController.ResetPeakHoldAndClip();
                    }
                }

                if (!audioController.MeteringEnabled)
                {
                    GUILayout.Label("Enable to measure live AudioListener output peak/RMS dBFS during Play Mode.", caption);
                    return;
                }

                ClimbAudioRuntimeStats stats = audioController.GetRuntimeStats();

                Rect meterRect = GUILayoutUtility.GetRect(0f, 18f, GUILayout.ExpandWidth(true));
                EditorGUI.DrawRect(meterRect, new Color(0.12f, 0.13f, 0.15f));

                float rmsNorm = Mathf.InverseLerp(-60f, 0f, stats.masterRmsDb);
                float peakNorm = Mathf.InverseLerp(-60f, 0f, stats.masterPeakDb);
                float holdNorm = Mathf.InverseLerp(-60f, 0f, stats.masterPeakHoldDb);

                Rect peakFill = new Rect(meterRect.x, meterRect.y, meterRect.width * peakNorm, meterRect.height);
                Color peakColor = stats.masterPeakDb > -3f
                    ? new Color(0.9f, 0.3f, 0.25f)
                    : stats.masterPeakDb > -12f
                        ? new Color(0.92f, 0.78f, 0.25f)
                        : new Color(0.28f, 0.76f, 0.45f);

                EditorGUI.DrawRect(peakFill, new Color(peakColor.r, peakColor.g, peakColor.b, 0.45f));

                Rect rmsFill = new Rect(meterRect.x, meterRect.y + 3f, meterRect.width * rmsNorm, meterRect.height - 6f);
                EditorGUI.DrawRect(rmsFill, peakColor);

                if (holdNorm > 0.005f)
                {
                    float holdX = meterRect.x + meterRect.width * holdNorm;
                    EditorGUI.DrawRect(new Rect(holdX - 1f, meterRect.y, 2f, meterRect.height), Color.white);
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    string peakText = stats.masterPeakDb <= -79f ? "-inf dB" : stats.masterPeakDb.ToString("0.0") + " dB";
                    string holdText = stats.masterPeakHoldDb <= -79f ? "-inf dB" : stats.masterPeakHoldDb.ToString("0.0") + " dB";

                    GUILayout.Label("Peak: " + peakText + "   ·   Hold: " + holdText, caption);
                    GUILayout.FlexibleSpace();

                    if (stats.masterClipped)
                    {
                        Color prev = GUI.contentColor;
                        GUI.contentColor = new Color(1f, 0.35f, 0.3f);
                        GUILayout.Label("CLIP", EditorStyles.miniBoldLabel);
                        GUI.contentColor = prev;
                    }

                    GUILayout.Label("Voices: " + stats.activeOneShotVoices + "/" + stats.totalVoicePoolSize, caption);
                }
            }
        }

        void DrawMixerChannelStrip(ClimbAudioProfile profile, ClimbAudioCategory category, bool livePlayMode)
        {
            float currentGain;
            bool currentMute;
            bool currentSolo;

            if (livePlayMode)
            {
                ClimbAudioController.LiveMixChannelState state = audioController.GetLiveMixState(category);
                currentGain = state.gainDb;
                currentMute = state.muted;
                currentSolo = state.solo;
            }
            else
            {
                ClimbAudioCategoryMix mix = profile.GetCategoryMix(category);
                currentGain = mix != null ? mix.gainDb : 0f;
                currentMute = mix != null && mix.muted;
                currentSolo = mix != null && mix.solo;
            }

            string channelLabel = ClimbAudioMath.GetMixerGroupName(category);

            if (ClimbAudioMath.IsSfxChildCategory(category))
            {
                channelLabel = "    " + channelLabel;
            }
            else if (category != ClimbAudioCategory.Master)
            {
                channelLabel = "  " + channelLabel;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                GUIStyle labelStyle = category == ClimbAudioCategory.Master || category == ClimbAudioCategory.SFX
                    ? EditorStyles.boldLabel
                    : EditorStyles.label;

                GUILayout.Label(channelLabel, labelStyle, GUILayout.Width(Compact ? 112f : 148f));

                EditorGUI.BeginChangeCheck();
                float nextGain = EditorGUILayout.Slider(
                    currentGain,
                    ClimbAudioMath.MinMixerGainDb,
                    ClimbAudioMath.MaxMixerGainDb
                );

                if (EditorGUI.EndChangeCheck())
                {
                    if (livePlayMode)
                    {
                        audioController.SetLiveCategoryGain(category, nextGain);
                    }
                    else
                    {
                        ClimbAudioCategoryMix mix = profile.GetCategoryMix(category);

                        if (mix != null)
                        {
                            Undo.RecordObject(profile, "Adjust Mixer Category Gain");
                            mix.gainDb = nextGain;
                            EditorUtility.SetDirty(profile);
                        }
                    }
                }

                GUILayout.Label("dB", caption, GUILayout.Width(18f));

                Color prevBg = GUI.backgroundColor;

                if (currentMute)
                {
                    GUI.backgroundColor = new Color(0.9f, 0.35f, 0.32f);
                }

                if (GUILayout.Button(new GUIContent("M", "Mute " + ClimbAudioMath.GetMixerGroupName(category)), GUILayout.Width(24f)))
                {
                    bool nextMute = !currentMute;

                    if (livePlayMode)
                    {
                        audioController.SetLiveCategoryMute(category, nextMute);
                    }
                    else
                    {
                        ClimbAudioCategoryMix mix = profile.GetCategoryMix(category);

                        if (mix != null)
                        {
                            Undo.RecordObject(profile, "Toggle Mixer Mute");
                            mix.muted = nextMute;
                            EditorUtility.SetDirty(profile);
                        }
                    }
                }

                GUI.backgroundColor = currentSolo ? new Color(0.95f, 0.78f, 0.25f) : prevBg;

                using (new EditorGUI.DisabledScope(category == ClimbAudioCategory.Master))
                {
                    if (GUILayout.Button(new GUIContent("S", "Solo " + ClimbAudioMath.GetMixerGroupName(category)), GUILayout.Width(24f)))
                    {
                        bool nextSolo = !currentSolo;

                        if (livePlayMode)
                        {
                            audioController.SetLiveCategorySolo(category, nextSolo);
                        }
                        else
                        {
                            ClimbAudioCategoryMix mix = profile.GetCategoryMix(category);

                            if (mix != null)
                            {
                                Undo.RecordObject(profile, "Toggle Mixer Solo");
                                mix.solo = nextSolo;
                                EditorUtility.SetDirty(profile);
                            }
                        }
                    }
                }

                GUI.backgroundColor = prevBg;

                if (GUILayout.Button(new GUIContent("0", "Reset gain to default"), GUILayout.Width(22f)))
                {
                    float defaultGain = category == ClimbAudioCategory.Master ? -2f : 0f;

                    if (livePlayMode)
                    {
                        audioController.SetLiveCategoryGain(category, defaultGain);
                        audioController.SetLiveCategoryMute(category, false);
                        audioController.SetLiveCategorySolo(category, false);
                    }
                    else
                    {
                        ClimbAudioCategoryMix mix = profile.GetCategoryMix(category);

                        if (mix != null)
                        {
                            Undo.RecordObject(profile, "Reset Channel Gain");
                            mix.gainDb = defaultGain;
                            mix.muted = false;
                            mix.solo = false;
                            EditorUtility.SetDirty(profile);
                        }
                    }
                }

                if (livePlayMode)
                {
                    int voices = audioController.GetActiveVoiceCountForCategory(category);
                    GUILayout.Label(voices > 0 ? voices + "v" : "", caption, GUILayout.Width(22f));
                }
            }
        }


        // --- Sub-Tab 3: Live Audio Event Monitor ---

        void DrawAudioLiveMonitorWorkspace()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("LIVE AUDIO EVENT MONITOR", heading);

                if (audioController == null)
                {
                    EditorGUILayout.HelpBox(
                        "No ClimbAudioController found in the active scene. Add one from the Overview header above, then enter Play Mode to monitor incoming gameplay audio events.",
                        MessageType.Info
                    );
                    return;
                }


                // Controls toolbar

                using (new EditorGUILayout.HorizontalScope())
                {
                    bool nextMonitoring = EditorGUILayout.ToggleLeft(
                        "Enable Monitoring",
                        audioController.MonitoringEnabled,
                        GUILayout.Width(130f)
                    );

                    if (nextMonitoring != audioController.MonitoringEnabled)
                    {
                        audioController.MonitoringEnabled = nextMonitoring;
                    }

                    audioController.MonitoringPaused = EditorGUILayout.ToggleLeft(
                        "Pause",
                        audioController.MonitoringPaused,
                        GUILayout.Width(64f)
                    );

                    monitorAutoScroll = EditorGUILayout.ToggleLeft(
                        "Auto-Scroll",
                        monitorAutoScroll,
                        GUILayout.Width(86f)
                    );

                    monitorShowTriggerCounts = EditorGUILayout.ToggleLeft(
                        "Counts",
                        monitorShowTriggerCounts,
                        GUILayout.Width(64f)
                    );

                    GUILayout.FlexibleSpace();

                    if (GUILayout.Button("Clear", GUILayout.Width(58f)))
                    {
                        audioController.ClearMonitorHistory();
                    }
                }

                string[] eventFilterLabels = new string[AllBrowserAudioEvents.Length + 1];
                eventFilterLabels[0] = "All events";

                for (int i = 0; i < AllBrowserAudioEvents.Length; i++)
                {
                    eventFilterLabels[i + 1] = ClimbAudioMath.GetDefaultDisplayName(AllBrowserAudioEvents[i]);
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    int nextEventIdx = EditorGUILayout.Popup(monitorEventFilter + 1, eventFilterLabels);
                    monitorEventFilter = nextEventIdx - 1;

                    monitorOutcomeFilter = (MonitorOutcomeFilter)EditorGUILayout.Popup(
                        (int)monitorOutcomeFilter,
                        MonitorOutcomeLabels,
                        GUILayout.Width(130f)
                    );
                }

                if (!Application.isPlaying)
                {
                    EditorGUILayout.HelpBox(
                        "Enter Play Mode with 'Enable Monitoring' checked to capture real-time gameplay audio events (including unassigned events).",
                        MessageType.Info
                    );
                }
                else if (!audioController.MonitoringEnabled)
                {
                    EditorGUILayout.HelpBox(
                        "Monitoring is disabled (zero runtime diagnostic overhead). Enable monitoring above to inspect incoming events.",
                        MessageType.None
                    );
                }

                if (monitorShowTriggerCounts)
                {
                    DrawMonitorTriggerCounts();
                }

                GUILayout.Space(4f);


                // History table

                using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
                {
                    GUILayout.Label("TIME", EditorStyles.miniBoldLabel, GUILayout.Width(58f));
                    GUILayout.Label("EVENT", EditorStyles.miniBoldLabel, GUILayout.Width(124f));
                    GUILayout.Label("PARAMETERS", EditorStyles.miniBoldLabel, GUILayout.MinWidth(110f));
                    GUILayout.Label("AUDIO / RESULT", EditorStyles.miniBoldLabel, GUILayout.MinWidth(130f));
                }

                if (monitorAutoScroll && audioController.MonitorRevision != lastMonitorRevision)
                {
                    lastMonitorRevision = audioController.MonitorRevision;
                    audioMonitorScroll.y = float.MaxValue;
                }

                float tableHeight = Mathf.Max(220f, position.height - 320f);

                using (var scrollScope = new EditorGUILayout.ScrollViewScope(audioMonitorScroll, GUILayout.Height(tableHeight)))
                {
                    audioMonitorScroll = scrollScope.scrollPosition;
                    int totalEntries = audioController.MonitorEntryCount;
                    int shown = 0;

                    for (int i = 0; i < totalEntries; i++)
                    {
                        if (!audioController.TryGetMonitorEntry(i, out ClimbAudioMonitorEntry item))
                        {
                            continue;
                        }

                        if (!MatchesMonitorFilter(in item))
                        {
                            continue;
                        }

                        DrawMonitorRow(in item);
                        shown++;
                    }

                    if (shown == 0)
                    {
                        GUILayout.Label("No monitored events captured yet.", caption);
                    }
                }
            }
        }

        void DrawMonitorTriggerCounts()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("Event Trigger Counts (This Session)", EditorStyles.miniBoldLabel);

                Grid(AllBrowserAudioEvents.Length, 150f, 4, index =>
                {
                    ClimbAudioEventId id = AllBrowserAudioEvents[index];
                    int count = audioController.GetEventTriggerCount(id);
                    GUILayout.Label(ClimbAudioMath.GetDefaultDisplayName(id) + ": " + count, caption);
                });
            }
        }

        bool MatchesMonitorFilter(in ClimbAudioMonitorEntry item)
        {
            if (monitorEventFilter >= 0 && monitorEventFilter < AllBrowserAudioEvents.Length)
            {
                if (item.eventId != AllBrowserAudioEvents[monitorEventFilter])
                {
                    return false;
                }
            }

            if (monitorOutcomeFilter == MonitorOutcomeFilter.PlayedOnly)
            {
                bool isPlayed =
                    item.outcome == ClimbAudioPlaybackOutcome.Played ||
                    item.outcome == ClimbAudioPlaybackOutcome.LoopStarted ||
                    item.outcome == ClimbAudioPlaybackOutcome.LoopUpdated ||
                    item.outcome == ClimbAudioPlaybackOutcome.LoopStopped;

                if (!isPlayed)
                {
                    return false;
                }
            }
            else if (monitorOutcomeFilter == MonitorOutcomeFilter.SkippedOnly)
            {
                bool isSkipped =
                    item.outcome != ClimbAudioPlaybackOutcome.Played &&
                    item.outcome != ClimbAudioPlaybackOutcome.LoopStarted &&
                    item.outcome != ClimbAudioPlaybackOutcome.LoopUpdated &&
                    item.outcome != ClimbAudioPlaybackOutcome.LoopStopped;

                if (!isSkipped)
                {
                    return false;
                }
            }

            return true;
        }

        void DrawMonitorRow(in ClimbAudioMonitorEntry item)
        {
            bool isPlayed = item.outcome == ClimbAudioPlaybackOutcome.Played;
            bool isLoop =
                item.outcome == ClimbAudioPlaybackOutcome.LoopStarted ||
                item.outcome == ClimbAudioPlaybackOutcome.LoopUpdated ||
                item.outcome == ClimbAudioPlaybackOutcome.LoopStopped;

            Color outcomeColor = isPlayed
                ? new Color(0.45f, 0.88f, 0.55f)
                : isLoop
                    ? new Color(0.42f, 0.84f, 0.95f)
                    : new Color(0.92f, 0.72f, 0.35f);

            string resultText;

            if (isPlayed || isLoop)
            {
                string clipText = string.IsNullOrEmpty(item.resolvedAudioSummary) ? "(none)" : item.resolvedAudioSummary;
                resultText =
                    clipText +
                    "  [" + item.appliedGainDb.ToString("+0.0;-0.0;0.0") + " dB, " +
                    item.appliedPitchSemitones.ToString("+0.0;-0.0;0.0") + " st]";

                if (!string.IsNullOrEmpty(item.detail))
                {
                    resultText += " · " + item.detail;
                }
            }
            else
            {
                resultText = ClimbAudioMath.GetOutcomeLabel(item.outcome);

                if (!string.IsNullOrEmpty(item.detail))
                {
                    resultText += " (" + item.detail + ")";
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(item.timestamp.ToString("0.000"), caption, GUILayout.Width(58f));

                string eventTitle = item.isAudition ? item.eventName + " [Aud]" : item.eventName;
                GUILayout.Label(eventTitle, EditorStyles.miniBoldLabel, GUILayout.Width(124f));
                GUILayout.Label(item.parametersSummary ?? string.Empty, caption, GUILayout.MinWidth(110f));

                Color prev = GUI.contentColor;
                GUI.contentColor = outcomeColor;
                GUILayout.Label(resultText, caption, GUILayout.MinWidth(130f));
                GUI.contentColor = prev;
            }
        }


        // --- Small Shared Audio GUI Helpers ---

        static ClimbAudioCategory DrawOutputCategoryPopup(ClimbAudioCategory current, float width)
        {
            string[] names = new string[EventOutputCategories.Length];
            int currentIdx = 0;

            for (int i = 0; i < EventOutputCategories.Length; i++)
            {
                names[i] = ClimbAudioMath.GetMixerGroupName(EventOutputCategories[i]);

                if (EventOutputCategories[i] == current)
                {
                    currentIdx = i;
                }
            }

            int nextIdx = EditorGUILayout.Popup(currentIdx, names, GUILayout.Width(width));
            return EventOutputCategories[Mathf.Clamp(nextIdx, 0, EventOutputCategories.Length - 1)];
        }

        static void DrawMinMaxRow(string label, ref float minValue, ref float maxValue, float clampMin, float clampMax)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(label);
                GUILayout.Label("Min", EditorStyles.miniLabel, GUILayout.Width(26f));
                minValue = Mathf.Clamp(EditorGUILayout.FloatField(minValue, GUILayout.Width(52f)), clampMin, clampMax);
                GUILayout.Space(6f);
                GUILayout.Label("Max", EditorStyles.miniLabel, GUILayout.Width(28f));
                maxValue = Mathf.Clamp(EditorGUILayout.FloatField(maxValue, GUILayout.Width(52f)), clampMin, clampMax);
                GUILayout.FlexibleSpace();
            }
        }
    }
}
