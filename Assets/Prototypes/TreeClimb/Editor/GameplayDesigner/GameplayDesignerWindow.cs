using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TreeClimb.Editor
{
    public sealed class GameplayDesignerWindow : EditorWindow
    {
        const string DefaultPath = "Packages/com.treeclimb.runtime/Runtime/Configuration/Gameplay/DefaultGameplay.asset";
        static readonly string[] Tabs = { "Overview", "Platforms", "Enemies", "Powerups", "Patterns", "Player", "Progression", "Rewards", "Advanced" };
        static readonly string[] PlatformNames = { "Static", "Moving", "Breakable" };
        static readonly string[] EnemyNames = { "Static", "Moving", "Shooting" };
        static readonly string[] PickupNames = { "Spring", "Freeze", "Rocket" };
        [SerializeField] GameplayProfile selected;
        [SerializeField] int tab, stageIndex, previewScore;
        [SerializeField] bool movingSurface;
        readonly PatternDesignerTab patternTab = new PatternDesignerTab();
        GameManager manager;
        GameplayProfile draft;
        SerializedObject settings;
        Vector2 scroll;
        GameplayProfile Target => Application.isPlaying ? draft : selected;
        GameplayProfile Default => AssetDatabase.LoadAssetAtPath<GameplayProfile>(DefaultPath);

        [MenuItem("Tree Climb/Gameplay Designer", false, 40)]
        public static void Open()
        {
            var window = GetWindow<GameplayDesignerWindow>("Gameplay Designer");
            window.minSize = new Vector2(620, 400);
        }
        public static void OpenProfile(GameplayProfile profile)
        {
            Open();
            GetWindow<GameplayDesignerWindow>().SelectProfile(profile);
        }

        void OnEnable()
        {
            Undo.undoRedoPerformed += Repaint;
            EditorApplication.playModeStateChanged += ModeChanged;
        }
        void OnDisable()
        {
            Undo.undoRedoPerformed -= Repaint;
            EditorApplication.playModeStateChanged -= ModeChanged;
            ReleaseDraft();
        }
        void ModeChanged(PlayModeStateChange state)
        {
            ReleaseDraft();
            settings = null;
            manager = null;
            Repaint();
        }
        void ReleaseDraft()
        {
            if (draft != null) DestroyImmediate(draft);
            draft = null;
        }
        void SelectProfile(GameplayProfile profile)
        {
            selected = profile;
            ReleaseDraft();
            settings = null;
            stageIndex = 0;
        }
        void OnGUI()
        {
            if (manager == null)
            {
                manager = FindFirstObjectByType<GameManager>();
            }

            if (selected == null)
            {
                selected =
                    manager != null && manager.gameplayProfile != null
                        ? manager.gameplayProfile
                        : Default;
            }


            // Window header and quick tool links

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Gameplay Designer", EditorStyles.boldLabel);

                GUIContent sceneryButton = new GUIContent(
                    "Scenery View",
                    "Open live environment & atmosphere designer"
                );

                if (GUILayout.Button(sceneryButton, EditorStyles.miniButton, GUILayout.Width(92)))
                {
                    SceneryViewWindow.Open();
                }

                GUIContent artistToolsButton = new GUIContent(
                    "Artist Tools",
                    "Open Artist Tools asset navigation hub"
                );

                if (GUILayout.Button(artistToolsButton, EditorStyles.miniButton, GUILayout.Width(82)))
                {
                    TreeClimbArtistToolsWindow.Open();
                }
            }


            // Scene manager and profile selection

            manager = (GameManager)EditorGUILayout.ObjectField(
                "Scene game manager",
                manager,
                typeof(GameManager),
                true
            );

            GameplayProfile choice = (GameplayProfile)EditorGUILayout.ObjectField(
                "Profile",
                selected,
                typeof(GameplayProfile),
                false
            );

            if (choice != selected)
            {
                SelectProfile(choice);
            }

            if (Application.isPlaying && draft == null && selected != null)
            {
                draft = Instantiate(selected);
                draft.hideFlags = HideFlags.HideAndDontSave;
            }

            ProfileBar();

            if (Target == null)
            {
                return;
            }


            // Active profile tabs and body

            if (settings == null || settings.targetObject != Target)
            {
                settings = new SerializedObject(Target);
            }

            settings.Update();

            int nextTab = GUILayout.Toolbar(tab, Tabs);

            if (nextTab != tab)
            {
                tab = nextTab;
                scroll = Vector2.zero;
            }

            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.Space();

            switch (tab)
            {
                case 0:
                    Overview();
                    break;
                case 1:
                    Platforms();
                    break;
                case 2:
                    Enemies();
                    break;
                case 3:
                    Powerups();
                    break;
                case 4:
                    patternTab.Draw(Target, settings, manager);
                    break;
                case 5:
                    Player();
                    break;
                case 6:
                    Progression();
                    break;
                case 7:
                    Rewards();
                    break;
                case 8:
                    Advanced();
                    break;
            }

            if (tab > 0)
            {
                ResetSection();
            }

            EditorGUILayout.EndScrollView();
            settings.ApplyModifiedProperties();
        }

        void ProfileBar()
        {
            bool isPlaying = Application.isPlaying;


            // Asset creation, duplication, capture, and save actions

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("New from default"))
                {
                    SaveCopy(Default, "NewGameplay");
                }

                using (new EditorGUI.DisabledScope(Target == null))
                {
                    string copyLabel = isPlaying ? "Save draft as…" : "Duplicate…";

                    if (GUILayout.Button(copyLabel))
                    {
                        SaveCopy(Target, "GameplayCopy");
                    }
                }

                bool cannotCaptureScene =
                    manager == null ||
                    manager.player == null ||
                    manager.platformGenerator == null ||
                    manager.viewCamera == null;

                using (new EditorGUI.DisabledScope(cannotCaptureScene))
                {
                    if (GUILayout.Button("Capture effective…"))
                    {
                        Capture();
                    }
                }

                using (new EditorGUI.DisabledScope(selected == null))
                {
                    if (GUILayout.Button("Locate"))
                    {
                        EditorGUIUtility.PingObject(selected);
                    }

                    using (new EditorGUI.DisabledScope(isPlaying))
                    {
                        if (GUILayout.Button("Save asset"))
                        {
                            AssetDatabase.SaveAssetIfDirty(selected);
                        }
                    }
                }
            }


            // Active scene binding and Play Mode preview controls

            using (new EditorGUILayout.HorizontalScope())
            {
                string sceneProfileName =
                    manager != null && manager.gameplayProfile != null
                        ? manager.gameplayProfile.name
                        : "Component fallback";

                EditorGUILayout.LabelField("Scene profile", sceneProfileName);

                using (new EditorGUI.DisabledScope(manager == null || Target == null))
                {
                    if (isPlaying)
                    {
                        if (GUILayout.Button("Restart with draft"))
                        {
                            manager.RestartPreview(draft);
                        }

                        if (GUILayout.Button("Restart assigned"))
                        {
                            manager.RestartAssigned();
                        }
                    }
                    else if (GUILayout.Button("Assign to scene"))
                    {
                        Undo.RecordObject(manager, "Assign gameplay profile");
                        manager.gameplayProfile = selected;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(manager);
                        EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
                    }
                }
            }


            // Role warning / status banner

            string selectedPath = selected != null ? AssetDatabase.GetAssetPath(selected) : string.Empty;
            bool isProduction = string.Equals(selectedPath, DefaultPath, StringComparison.OrdinalIgnoreCase);
            bool isSceneActive = manager != null && selected != null && manager.gameplayProfile == selected;

            string roleNote;

            if (isPlaying)
            {
                roleNote = "Temporary Play Mode draft. Restart with draft applies edits for a practice run. Save draft as… keeps a separate asset.";
            }
            else if (isProduction && isSceneActive)
            {
                roleNote = "[PRODUCTION PROFILE — Active in Scene] Changes here affect the live game. Coordinate gameplay tuning edits with a developer.";
            }
            else if (isProduction)
            {
                roleNote = "[PRODUCTION PROFILE] Standard game tuning asset.";
            }
            else
            {
                roleNote = "[SANDBOX / EXPERIMENTAL / REFERENCE PROFILE] Safe for testing or comparison; does not affect the live scene unless assigned.";
            }

            MessageType bannerType = isProduction && !isPlaying ? MessageType.Warning : MessageType.Info;
            EditorGUILayout.HelpBox(roleNote, bannerType);
        }
        void Capture()
        {
            bool runningSnapshot = Application.isPlaying && manager.RunProfile != null;
            var source = runningSnapshot ? manager.RunProfile : manager.gameplayProfile;
            var copy = source != null ? Instantiate(source) : CreateInstance<GameplayProfile>();
            if (source == null || runningSnapshot) copy.CaptureComponents(manager, source == null);
            if (runningSnapshot)
            {
                copy.player.keepCurrentControls = false;
                copy.player.controlMode = manager.player.controlMode;
            }
            try { SaveCopy(copy, "CapturedGameplay"); }
            finally { DestroyImmediate(copy); }
        }
        void SaveCopy(GameplayProfile source, string suggested)
        {
            if (source == null) return;
            string path = EditorUtility.SaveFilePanelInProject("Create gameplay profile", suggested, "asset", "Choose a new asset name.", "Assets/Prototypes/TreeClimb/Configuration/Gameplay");
            if (string.IsNullOrEmpty(path)) return;
            if (AssetDatabase.LoadMainAssetAtPath(path) != null)
            {
                ShowNotification(new GUIContent("Choose an unused asset name."));
                return;
            }
            var asset = Instantiate(source);
            asset.hideFlags = HideFlags.None;
            asset.name = System.IO.Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssetIfDirty(asset);
            SelectProfile(asset);
            EditorGUIUtility.PingObject(asset);
            GUIUtility.ExitGUI();
        }

        static void Heading(string label) { EditorGUILayout.Space(5); EditorGUILayout.LabelField(label, EditorStyles.boldLabel); }
        void Field(string path, string label = null, string tip = null)
        {
            var property = settings.FindProperty(path);
            EditorGUILayout.PropertyField(property, new GUIContent(label ?? property.displayName, tip ?? property.tooltip), true);
        }
        void Fields(string group, params string[] names)
        {
            foreach (var name in names) Field(group + "." + name);
        }
        void Platforms()
        {
            Heading("Generation");
            Field("platforms.generate", "Generate procedural platforms");
            Field("platforms.useStartingLayout", "Use full starting layout", "When disabled, keep only the lowest authored launch branch.");
            Field("platforms.enabledTypes", "Allowed procedural types");
            Heading("Placement and branch dimensions");
            Fields("platforms", "branchLength", "branchThickness", "attachmentOverlap", "rightBranchChance",
                "minimumVerticalSpacing", "maximumVerticalSpacing", "horizontalSpawnRange", "minimumHorizontalOffset",
                "maximumHorizontalStep", "horizontalDirectionPersistence");
            Heading("Moving platforms");
            using (new EditorGUI.DisabledScope((Target.platforms.enabledTypes & PlatformTypes.Moving) == 0))
            {
                Field("platforms.horizontalMovementChance", "Horizontal movement chance", "The remaining platforms move vertically.");
                Fields("platforms", "preventPlatformOverlap", "minimumMovementClearance", "maximumPlacementAttempts");
                Field("platforms.movementMode", "Reachability mode");
                Field("platforms.platformMovementSpeed", "Speed (world units/s)");
                Field("platforms.horizontalTravelRange", "Horizontal travel (world units)");
                Field("platforms.verticalTravelRange", "Vertical travel (world units)");
                EditorGUILayout.LabelField("Travel is the full endpoint-to-endpoint distance. Timing Based waits at the reachable spawn point once per cycle. Unrestricted passes through without waiting.", EditorStyles.wordWrappedMiniLabel);
            }
            Heading("Breakable platforms");
            Field("platforms.platformBreakDelay", "Break delay (s)");
            Heading("Breakable fairness policy");
            Target.platforms.breakableFairness.EnsureDefaults();
            Field("platforms.breakableFairness.enabled", "Enable fairness protection");
            using (new EditorGUI.DisabledScope(!Target.platforms.breakableFairness.enabled))
            {
                Field("platforms.breakableFairness.strictStageEndScore", "Strict early threshold (Tier A <)");
                Field("platforms.breakableFairness.developmentStageEndScore", "Development threshold (Tier B <)");
                Field("platforms.breakableFairness.challengeStageEndScore", "Challenge threshold (Tier C <)");
                Field("platforms.breakableFairness.earlyMinSafeLandingMargin", "Early min safe landing margin (u)");
                Field("platforms.breakableFairness.earlyHorizontalReachReserve", "Early horizontal reach reserve");
                Field("platforms.breakableFairness.earlyVerticalReachReserve", "Early vertical reach reserve");
                Field("platforms.breakableFairness.earlyMaxConsecutiveBreakables", "Tier A max consecutive breakables");
                Field("platforms.breakableFairness.developmentMaxConsecutiveBreakables", "Tier B max consecutive breakables");
                Field("platforms.breakableFairness.challengeMaxConsecutiveBreakables", "Tier C max consecutive breakables");
                Field("platforms.breakableFairness.advancedMaxConsecutiveBreakables", "Tier D max consecutive breakables");
                Field("platforms.breakableFairness.requireEarlyStableContinuation", "Require early stable continuation");
                Field("platforms.breakableFairness.requireEarlyBypassOrRecovery", "Require early bypass or recovery");
                Field("platforms.breakableFairness.allowEarlyBreakableEnemies", "Allow early enemies on breakables");
                Field("platforms.breakableFairness.allowEarlyBreakableToMoving", "Allow early breakable -> moving");
                Field("platforms.breakableFairness.allowNaturalStableAlternative", "Allow pre-planned stable alternative");
                Field("platforms.breakableFairness.maxFairnessRetries", "Max bounded fairness retries");
            }
        }
        void Enemies()
        {
            Field("enemies.spawn", "Spawn enemies");
            using (new EditorGUI.DisabledScope(!Target.enemies.spawn))
            {
                Field("enemies.enabledTypes", "Allowed enemy types");
                Fields("enemies", "clearBranchesBetweenEnemies", "minimumSafePlatformsBetweenLethalEnemies");
                Heading("Biome progression (Sky-only shooters)");
                Target.enemies.biomeProgression.EnsureDefaults();
                Field("enemies.biomeProgression.requireSkyBiomeForShooters", "Require Sky biome for shooting enemies");
                using (new EditorGUI.DisabledScope(!Target.enemies.biomeProgression.requireSkyBiomeForShooters))
                {
                    Field("enemies.biomeProgression.skyEntryThresholdFraction", "Sky threshold fraction");
                    Field("enemies.biomeProgression.shooterGraceAltitude", "Sky shooter grace buffer (m)");
                    Field("enemies.biomeProgression.shooterRampAltitude", "Sky shooter ramp span (m)");
                    Field("enemies.biomeProgression.initialSkyShooterScale", "Initial sky shooter weight scale");
                    Field("enemies.biomeProgression.enforceShootingCorridorSkyOnly", "Enforce Shooting Corridor sky-only");
                    Field("enemies.biomeProgression.preserveLowerBiomeEnemyDensity", "Preserve lower-biome Bee/Static density");
                }
                Heading("Static · contact knockback");
                Fields("enemies", "horizontalKnockback", "verticalKnockback", "enemyKnockbackCooldown", "enemySteeringSuppression");
                Heading("Moving · single-axis patrol");
                Fields("enemies", "enemyHorizontalMovementChance", "enemyMovementSpeed", "enemyHorizontalTravelRange", "enemyVerticalTravelRange");
                Field("enemies.enemyStompBounceStrength", "Static and moving stomp bounce");
                Heading("Shooting · aimed projectile");
                Fields("enemies", "enemyFireInterval", "anticipation", "enemyShootingRange", "enemyProjectileSpeed",
                    "enemyProjectileLifetime", "enemyProjectileSize", "shootingEnemyStompBounce");
            }
        }
        void Powerups()
        {
            Field("powerups.spawn", "Spawn powerups");
            using (new EditorGUI.DisabledScope(!Target.powerups.spawn))
            {
                Field("powerups.enabledTypes", "Allowed pickups");
                Field("powerups.clearBranchesBetweenPickups", "Clear branches between pickups");
                Heading("Spring · stationary branches");
                Field("powerups.springSpeedMultiplier", "Takeoff speed multiplier", "Jump height varies with the square of this multiplier.");
                Heading("Freeze · player aura");
                Fields("powerups", "freezeRadius", "freezeDuration");
                Heading("Rocket · protected flight");
                Fields("powerups", "rocketSpeed", "rocketDuration", "rocketSteeringMultiplier", "rocketExitProtection");
            }
        }
        void Player()
        {
            Heading("Movement and bounce");
            EditorGUILayout.HelpBox("Speed, gravity, steering and bounce also determine which platform gaps are reachable.", MessageType.Info);
            Fields("player", "moveSpeed", "acceleration", "deceleration", "bounceSpeed", "boostedBounceSpeed", "gravityScale",
                "horizontalLimit", "screenWrapping", "windStrength");
            Heading("Controls");
            Field("player.keepCurrentControls", "Keep current input mode", "Preserve the device default and the player's current control selection.");
            using (new EditorGUI.DisabledScope(Target.player.keepCurrentControls)) Field("player.controlMode", "Run input mode");
            Fields("player", "tiltSensitivity", "tiltDeadZone", "invertTilt", "tiltSmoothing");
        }
        void Rewards()
        {
            Fields("rewards", "practice", "scoreScale");
            Heading("Stomp score");
            Fields("rewards", "staticEnemyKillScore", "movingEnemyKillScore", "shootingEnemyKillScore");
            Heading("XP thresholds");
            Field("rewards.xp", "Score tiers", "Highest eligible score threshold determines the XP award.");
            if (GUILayout.Button("Order XP tiers by score", GUILayout.ExpandWidth(false)))
            {
                settings.ApplyModifiedProperties();
                Undo.RecordObject(Target, "Order XP tiers");
                Target.rewards.xp = Target.rewards.xp.OrderBy(t => t?.minimumScore ?? int.MaxValue).ToArray();
                EditorUtility.SetDirty(Target);
                settings.Update();
            }
            Heading("Collectible drops");
            Fields("rewards.collectibles", "scoreMilestones", "firstMilestoneChance", "repeatMilestoneChance", "collectibles");
        }
        void Advanced()
        {
            Heading("Generator");
            Field("advanced.seed", "Layout seed", "Zero randomizes each run.");
            Fields("advanced", "firstEncounterHeight", "platformsAhead", "generationDistanceAhead", "platformCleanupDistance");
            Heading("Reachability and fall death");
            Fields("advanced", "jumpHeightSafety", "minimumJumpHeightFraction", "horizontalReachSafety", "minimumPlatformClearance", "deathFallDistance");
            Heading("Camera");
            Fields("advanced", "lookAhead", "smoothTime", "downwardSmoothTime", "verticalDeadZone", "minimumHalfHeight", "minimumHalfWidth");
        }

        void Overview()
        {
            Heading("Preview a score");
            Preview();
            Heading("Configuration checks");
            ValidateProfile();
        }
        void Progression()
        {
            var stages = Target.stages;
            var ordered = stages.Select((value, index) => new { value, index }).Where(x => x.value != null)
                .OrderBy(x => x.value.minimumScore).ToArray();
            if (ordered.Length > 0)
            {
                int position = Mathf.Max(0, Array.FindIndex(ordered, x => x.index == stageIndex));
                position = EditorGUILayout.Popup("Difficulty stage", position, ordered.Select(x => x.value.minimumScore + "+   " + x.value.displayName).ToArray());
                stageIndex = ordered[position].index;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Add stage"))
                    EditStages(() => { stages.Add(new GameplayStage { minimumScore = NextThreshold() }); stageIndex = stages.Count - 1; });
                using (new EditorGUI.DisabledScope(ordered.Length == 0))
                {
                    if (GUILayout.Button("Duplicate stage"))
                        EditStages(() => { var copy = JsonUtility.FromJson<GameplayStage>(JsonUtility.ToJson(stages[stageIndex]));
                            copy.displayName += " copy"; copy.minimumScore = NextThreshold(); stages.Add(copy); stageIndex = stages.Count - 1; });
                    if (GUILayout.Button("Remove stage")) EditStages(() => { stages.RemoveAt(stageIndex); stageIndex = 0; });
                }
            }
            if (ordered.Length != 0)
            {
                var stage = settings.FindProperty("stages").GetArrayElementAtIndex(stageIndex);
                EditorGUILayout.PropertyField(stage.FindPropertyRelative("displayName"));
                var threshold = stage.FindPropertyRelative("minimumScore");
                int score = EditorGUILayout.DelayedIntField("Minimum score", threshold.intValue);
                if (score != threshold.intValue)
                {
                    var current = stages[stageIndex];
                    EditStages(() => { current.minimumScore = Mathf.Max(0, score); stages.Sort((a,b) => a.minimumScore.CompareTo(b.minimumScore)); stageIndex = stages.IndexOf(current); });
                }

                Heading("Moving platform overrides");
                var modeOverride = stage.FindPropertyRelative("overrideMovementMode");
                EditorGUILayout.PropertyField(modeOverride);
                if (modeOverride.boolValue) EditorGUILayout.PropertyField(stage.FindPropertyRelative("movementMode"));
                var motionOverride = stage.FindPropertyRelative("overrideMovementTuning");
                EditorGUILayout.PropertyField(motionOverride);
                if (motionOverride.boolValue)
                {
                    EditorGUILayout.PropertyField(stage.FindPropertyRelative("movementSpeed"), new GUIContent("Speed (world units/s)"));
                    EditorGUILayout.PropertyField(stage.FindPropertyRelative("horizontalTravel"), new GUIContent("Horizontal travel (world units)"));
                    EditorGUILayout.PropertyField(stage.FindPropertyRelative("verticalTravel"), new GUIContent("Vertical travel (world units)"));
                }
                Heading("Platforms");
                StageWeights(
                    stage,
                    "platforms",
                    "platformWeights",
                    PlatformNames
                );

                Heading("Platform Density");

                var spacingOverride =
                    stage.FindPropertyRelative("overrideVerticalSpacing");

                var minSpacing =
                    stage.FindPropertyRelative("minimumVerticalSpacing");

                var maxSpacing =
                    stage.FindPropertyRelative("maximumVerticalSpacing");

                EditorGUILayout.PropertyField(
                    spacingOverride,
                    new GUIContent("Override Vertical Spacing")
                );

                using (new EditorGUI.DisabledScope(!spacingOverride.boolValue))
                {
                    EditorGUILayout.PropertyField(
                        minSpacing,
                        new GUIContent("Minimum Gap (u)")
                    );

                    EditorGUILayout.PropertyField(
                        maxSpacing,
                        new GUIContent("Maximum Gap (u)")
                    );
                }

                if (spacingOverride.boolValue)
                {
                    float min = Mathf.Max(0.1f, minSpacing.floatValue);
                    float max = Mathf.Max(min, maxSpacing.floatValue);
                    float average = (min + max) * 0.5f;

                    EditorGUILayout.LabelField(
                        "Average Requested Gap",
                        average.ToString("F2") + " u"
                    );

                    EditorGUILayout.LabelField(
                        "Estimated Platforms / 10u",
                        (10f / average).ToString("F2")
                    );

                    if (minSpacing.floatValue > maxSpacing.floatValue)
                    {
                        Warn("Minimum gap exceeds maximum gap.");
                    }

                    if (maxSpacing.floatValue >
                        Target.platforms.maximumVerticalSpacing)
                    {
                        Warn(
                            "Stage maximum exceeds the global spacing " +
                            "ceiling and will be clamped."
                        );
                    }

                    EditorGUILayout.HelpBox(
                        "Applies to newly generated branches. " +
                        "Existing branches remain unchanged. " +
                        "Reachability restrictions may reduce the actual gaps.",
                        MessageType.Info
                    );
                }
                else
                {
                    EditorGUILayout.LabelField(
                        "Using global platform spacing.",
                        EditorStyles.wordWrappedMiniLabel
                    );
                }

                Heading("Enemies");

                Chance(stage, "enemyChance");
                StageWeights(stage, "enemies", "enemyWeights", EnemyNames);
                Heading("Powerups");
                Chance(stage, "pickupChance");
                StageWeights(stage, "pickups", "pickupWeights", PickupNames);

                Heading("Pattern Pacing");
                var patProp = stage.FindPropertyRelative("patternSettings");
                if (patProp != null)
                {
                    var overridePat = patProp.FindPropertyRelative("overridePatternSettings");
                    EditorGUILayout.PropertyField(overridePat, new GUIContent("Override Pattern Pacing"));
                    if (overridePat.boolValue)
                    {
                        var sc = patProp.FindPropertyRelative("patternStartChance");
                        sc.floatValue = EditorGUILayout.Slider("Pattern Start Chance (%)", sc.floatValue * 100f, 0f, 100f) / 100f;
                        var rp = patProp.FindPropertyRelative("recoveryPreference");
                        rp.floatValue = EditorGUILayout.Slider("Recovery Preference (%)", rp.floatValue * 100f, 0f, 100f) / 100f;
                        EditorGUILayout.PropertyField(patProp.FindPropertyRelative("allowedCategories"), new GUIContent("Allowed Categories"));
                        EditorGUILayout.PropertyField(patProp.FindPropertyRelative("maxChallengeIntensity"), new GUIContent("Max Challenge Intensity (0-1)"));
                        EditorGUILayout.PropertyField(patProp.FindPropertyRelative("lengthScale"), new GUIContent("Length Scale (x)"));
                        EditorGUILayout.PropertyField(patProp.FindPropertyRelative("geometryScale"), new GUIContent("Geometry Scale (x)"));
                        EditorGUILayout.PropertyField(patProp.FindPropertyRelative("patternWeightOverrides"), new GUIContent("Pattern Weight Multipliers"), true);
                    }
                    else
                    {
                        EncounterDirector.GetPacingForScore(Target.patterns, null, Target.stages[stageIndex].minimumScore, out float autoStart, out float autoRec);
                        EditorGUILayout.LabelField("Using default pacing curve", $"Start {autoStart * 100f:F0}% | Recovery {autoRec * 100f:F0}%", EditorStyles.miniLabel);
                    }
                }
            }
            Heading("Progression & Pattern Presets");

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Apply Progressive Platform Density"))
                {
                    ApplySuggestedDensity();
                }
                if (GUILayout.Button("Apply Default Pattern Pacing"))
                {
                    EditStages(() => PatternPresets.ApplyDefaultStagePacing(Target));
                }
            }

            DrawProgressionVisualization();

            Heading("Score preview");
            Preview();
            ValidateProfile(false);
        }

        void DrawProgressionVisualization()
        {
            if (Target == null || Target.stages == null || Target.stages.Count == 0) return;
            Heading("Progression Overview (Pattern % / Recovery % / Enemy %)");
            var ordered = Target.stages.Where(s => s != null).OrderBy(s => s.minimumScore).ToList();
            for (int i = 0; i < ordered.Count; i++)
            {
                var st = ordered[i];
                EncounterDirector.GetPacingForScore(Target.patterns, st, st.minimumScore, out float patStart, out float recPref);
                Rect row = GUILayoutUtility.GetRect(100f, 18f, GUILayout.ExpandWidth(true));
                Rect labelRect = new Rect(row.x, row.y, 130f, row.height);
                GUI.Label(labelRect, $"{st.minimumScore,6:N0}+ {st.displayName}", EditorStyles.miniLabel);
                float barAreaX = row.x + 135f;
                float barAreaW = Mathf.Max(60f, row.width - 255f);
                Rect bg = new Rect(barAreaX, row.y + 3f, barAreaW, row.height - 6f);
                EditorGUI.DrawRect(bg, new Color(0.16f, 0.16f, 0.18f));
                if (Target.patterns != null && Target.patterns.enabled)
                    EditorGUI.DrawRect(new Rect(bg.x, bg.y, bg.width * Mathf.Clamp01(patStart), bg.height * 0.5f), new Color(0.32f, 0.78f, 0.96f));
                EditorGUI.DrawRect(new Rect(bg.x, bg.y + bg.height * 0.5f, bg.width * Mathf.Clamp01(st.enemyChance), bg.height * 0.5f), new Color(0.92f, 0.42f, 0.35f));
                Rect statRect = new Rect(barAreaX + barAreaW + 6f, row.y, 114f, row.height);
                GUI.Label(statRect, $"P:{patStart * 100f:0}% R:{recPref * 100f:0}% E:{st.enemyChance * 100f:0}%", EditorStyles.miniLabel);
            }
        }
        int NextThreshold()
        {
            int highest = Target.stages.Where(s => s != null).Select(s => s.minimumScore).DefaultIfEmpty(-100).Max();
            return (int)Math.Min(int.MaxValue, (long)highest + 100);
        }
        void EditStages(Action edit)
        {
            settings.ApplyModifiedProperties();
            Undo.RecordObject(Target, "Edit gameplay stages");
            edit();
            EditorUtility.SetDirty(Target);
            GUIUtility.ExitGUI();
        }
        static void Chance(SerializedProperty stage, string field)
        {
            var p = stage.FindPropertyRelative(field);
            p.floatValue = EditorGUILayout.Slider("Spawn probability (%)", p.floatValue * 100f, 0f, 100f) / 100f;
        }
        static void StageWeights(SerializedProperty stage, string maskName, string weightsName, string[] names)
        {
            var mask = stage.FindPropertyRelative(maskName);
            var weights = stage.FindPropertyRelative(weightsName);
            Vector3 w = weights.vector3Value;
            for (int i = 0; i < 3; i++)
            {
                int bit = 1 << i;
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool enabled = EditorGUILayout.ToggleLeft(names[i], (mask.intValue & bit) != 0, GUILayout.Width(150));
                    mask.intValue = enabled ? mask.intValue | bit : mask.intValue & ~bit;
                    using (new EditorGUI.DisabledScope(!enabled)) w[i] = Mathf.Max(0, EditorGUILayout.FloatField("Relative weight", w[i]));
                }
            }
            weights.vector3Value = w;
        }
        void Preview()
        {
            previewScore = Mathf.Max(0, EditorGUILayout.IntField("Preview score", previewScore));
            movingSurface = EditorGUILayout.Toggle("Moving support for pickups", movingSurface);
            var p = Target;
            var stage = p.AtScore(previewScore);
            if (stage == null) { Warn("No stage at this score. The generator uses a fallback branch and skips encounters."); return; }
            EditorGUILayout.LabelField(stage.displayName + "   ·   " + stage.minimumScore + "+", EditorStyles.boldLabel);
            var platform = stage.Platforms(p);
            if (GameplayStage.Total(platform) == 0) platform[p.FallbackPlatform(stage)] = 1;
            var rate = stage.PickupRate(stage.Pickups(p), movingSurface, out var pickups);
            Mix("Platforms", PlatformNames, platform, p.platforms.generate && p.platforms.enabledTypes != 0 ? 1f : 0f);
            Mix("Powerups", PickupNames, pickups, rate);
            Mix("Enemies", EnemyNames, stage.Enemies(p), stage.enemyChance);
            if (p.patterns != null && p.patterns.enabled)
            {
                p.patterns.EnsureInitialized();
                EncounterDirector.GetPacingForScore(p.patterns, stage, previewScore, out float patStart, out float recPref);
                var ctx = PlannerContext.FromProfile(p);
                var dir = new EncounterDirector();
                int eligibleCount = 0;
                foreach (var def in p.patterns.definitions)
                    if (dir.IsPatternEligible(ctx, p.patterns, stage, def, previewScore, null, true, out _, out _))
                        eligibleCount++;
                EditorGUILayout.LabelField("Patterns", $"Start {patStart:P0} · Recovery bias {recPref:P0} · {eligibleCount} eligible patterns");
            }
            else
            {
                EditorGUILayout.LabelField("Patterns", "Disabled (pure ordinary generation)");
            }
            EditorGUILayout.LabelField("Per eligible branch, before fit and spacing checks. A successful pickup takes the branch's encounter slot first.", EditorStyles.wordWrappedMiniLabel);
            if (Application.isPlaying && manager != null && manager.State == PlatformerRunState.Playing)
            {
                var g = manager.platformGenerator;
                bool active = EditorGUILayout.Toggle("Override run difficulty", g.overrideEnemyDifficultyScore);
                int score = active ? EditorGUILayout.IntField("Run difficulty score", g.enemyDebugDifficultyScore) : g.enemyDebugDifficultyScore;
                if (active != g.overrideEnemyDifficultyScore || score != g.enemyDebugDifficultyScore)
                    manager.SetDesignerDifficulty(active, score);
            }
        }
        static void Mix(string label, string[] names, Vector3 weights, float rate)
        {
            float total = GameplayStage.Total(weights);
            if (total <= 0 || rate <= 0) { EditorGUILayout.LabelField(label, "None"); return; }
            EditorGUILayout.LabelField(label + "   " + rate.ToString("P1"), EditorStyles.boldLabel);
            for (int i = 0; i < 3; i++)
            {
                if (weights[i] <= 0) continue;
                float share = weights[i] / total;
                EditorGUILayout.LabelField("    " + names[i], $"{share:P1} of selections     {rate * share:P1} per eligible branch");
            }
        }

        static void Warn(string message) => EditorGUILayout.HelpBox(message, MessageType.Warning);
        void ValidateProfile(bool includeScene = true)
        {
            var p = Target;
            int count = 0;
            void Warning(string message) { Warn(message); count++; }
            if (!p.stages.Any(s => s != null && s.minimumScore == 0)) Warning("Add a stage at score zero.");
            var seen = new HashSet<int>();
            foreach (var s in p.stages)
            {
                if (s == null) { Warning("A difficulty stage is empty."); continue; }
                if (!seen.Add(s.minimumScore) || s.minimumScore < 0) Warning("Duplicate or negative threshold at " + s.minimumScore + ".");
                if (GameplayStage.Total(s.Platforms(p)) <= 0) Warning(s.displayName + " has no weighted platform. An allowed fallback type is used.");
                if (s.enemyChance > 0 && p.enemies.spawn && GameplayStage.Total(s.Enemies(p)) <= 0) Warning(s.displayName + " has an enemy chance but no eligible enemies.");
                if (s.pickupChance > 0 && p.powerups.spawn && GameplayStage.Total(s.Pickups(p)) <= 0) Warning(s.displayName + " has a pickup chance but no eligible pickups.");
                if (s.enemyChance < 0 || s.enemyChance > 1 || s.pickupChance < 0 || s.pickupChance > 1) Warning(s.displayName + " contains a probability outside 0–100%.");
                var lowest = Vector3.Min(Vector3.Min(s.platformWeights, s.enemyWeights), s.pickupWeights);
                if (lowest.x < 0 || lowest.y < 0 || lowest.z < 0) Warning(s.displayName + " contains a negative weight.");
            }
            if (!p.platforms.generate || p.platforms.enabledTypes == 0) Warning("Procedural platform generation is off. Only the starting layout is available.");
            if (p.platforms.minimumVerticalSpacing > p.platforms.maximumVerticalSpacing || p.platforms.branchLength.x > p.platforms.branchLength.y ||
                p.platforms.minimumHorizontalOffset > p.platforms.maximumHorizontalStep) Warning("A minimum spacing or branch width exceeds its maximum.");
            float gravity = Mathf.Max(0.1f, Mathf.Abs(Physics2D.gravity.y) * p.player.gravityScale);
            if (p.platforms.minimumVerticalSpacing > p.player.bounceSpeed * p.player.bounceSpeed / (2f * gravity) * p.advanced.jumpHeightSafety)
                Warning("Requested vertical spacing exceeds the safe jump height. The generator will shorten it.");
            if (p.advanced.platformCleanupDistance <= p.advanced.deathFallDistance) Warning("Cleanup can remove branches before the player's recovery window ends.");
            var bf = p.platforms.breakableFairness;
            if (bf.enabled && (bf.strictStageEndScore > bf.developmentStageEndScore || bf.developmentStageEndScore > bf.challengeStageEndScore))
                Warning("Breakable fairness score thresholds should be ascending (Strict <= Development <= Challenge).");
            if (p.enemies.biomeProgression.requireSkyBiomeForShooters && p.stages != null)
            {
                foreach (var st in p.stages)
                {
                    if (st != null && st.minimumScore < 50000 && st.enemyWeights.z > 0f && (st.enemies & EnemyTypes.Shooting) != 0)
                    {
                        Warning($"Stage '{st.displayName}' ({st.minimumScore:N0}+) configures Shooting weight ({st.enemyWeights.z:0.#}), which is gated until Sky biome when 'Require Sky biome for shooting enemies' is enabled.");
                        break;
                    }
                }
            }
            var xpThresholds = new HashSet<int>();
            foreach (var tier in p.rewards.xp)
                if (tier == null || tier.minimumScore < 0 || !xpThresholds.Add(tier.minimumScore))
                { Warning("XP tiers need distinct, non-negative score thresholds."); break; }
            if (includeScene && manager != null)
            {
                var g = manager.platformGenerator;
                if (g == null || manager.player == null || manager.viewCamera == null || g.platformPrefab == null) Warning("The scene is missing a player, camera, generator or branch prefab.");
                else
                {
                    if (p.enemies.spawn && (g.staticEnemyPrefab == null || g.movingEnemyPrefab == null || g.shootingEnemyPrefab == null || g.enemyProjectilePrefab == null))
                        Warning("Check the enemy and projectile prefab references on Platforms.");
                    if (p.powerups.spawn)
                    {
                        var generator = new SerializedObject(g);
                        foreach (var field in new[] { "springPowerupSprite", "freezePowerupSprite", "rocketPowerupSprite" })
                            if (generator.FindProperty(field).objectReferenceValue == null) Warning("Platforms is missing " + ObjectNames.NicifyVariableName(field) + ".");
                    }
                }
            }
            if (p.patterns != null && p.patterns.enabled && p.patterns.definitions != null)
            {
                var seenIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var d in p.patterns.definitions)
                {
                    if (d == null) continue;
                    if (string.IsNullOrWhiteSpace(d.id) || !seenIds.Add(d.id))
                        Warning("Pattern library contains an empty or duplicate ID: '" + d.id + "'.");
                    if (d.minLength > d.maxLength)
                        Warning("Pattern '" + d.displayName + "' has minLength > maxLength.");
                    if (d.maximumScore > 0 && d.maximumScore < d.minimumScore)
                        Warning("Pattern '" + d.displayName + "' has maximumScore < minimumScore.");
                }
            }
            if (includeScene && count == 0) EditorGUILayout.LabelField("No configuration warnings.");
        }
        void ResetSection()
        {
            using (new EditorGUI.DisabledScope(Default == null || Target == Default))
            {
                if (!GUILayout.Button("Restore this tab from DefaultGameplay", GUILayout.ExpandWidth(false))) return;
                if (!EditorUtility.DisplayDialog("Restore " + Tabs[tab] + "?", "Replace this section with the saved default values?", "Restore", "Cancel")) return;
                var source = new SerializedObject(Default);
                string key = Tabs[tab] == "Progression" ? "stages" : Tabs[tab].ToLowerInvariant();
                settings.CopyFromSerializedProperty(source.FindProperty(key));
                settings.ApplyModifiedProperties();
                stageIndex = 0;
            }
        }


        void ApplySuggestedDensity()
        {
            int[] thresholds =
            {
                0,
                1000,
                2500,
                5000,
                10000,
                15000,
                25000,
                35000,
                50000
            };

            Vector2[] ranges =
            {
        new Vector2(1.80f, 2.20f),
        new Vector2(2.00f, 2.40f),
        new Vector2(2.20f, 2.70f),
        new Vector2(2.50f, 2.90f),
        new Vector2(2.80f, 3.20f),
        new Vector2(3.00f, 3.40f),
        new Vector2(3.10f, 3.50f),
        new Vector2(3.20f, 3.50f),
        new Vector2(3.30f, 3.55f)
    };

            if (!EditorUtility.DisplayDialog(
                "Apply Platform Density?",
                "Replace the vertical spacing settings for " +
                "the matching difficulty stages?\n\n" +
                "Enemy, powerup and platform type weights " +
                "will remain unchanged.",
                "Apply",
                "Cancel"))
            {
                return;
            }

            EditStages(() =>
            {
                foreach (var stage in Target.stages)
                {
                    if (stage == null)
                        continue;

                    int index = Array.IndexOf(
                        thresholds,
                        stage.minimumScore
                    );

                    if (index < 0)
                        continue;

                    stage.overrideVerticalSpacing = true;
                    stage.minimumVerticalSpacing = ranges[index].x;
                    stage.maximumVerticalSpacing = ranges[index].y;
                }
            });
        }
    }



    [CustomEditor(typeof(GameplayProfile))]
    public sealed class GameplayProfileInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var profile = (GameplayProfile)target;
            EditorGUILayout.LabelField("Difficulty stages", profile.stages.Count.ToString());
            if (GUILayout.Button("Open in Gameplay Designer")) GameplayDesignerWindow.OpenProfile(profile);
        }
    }
}
