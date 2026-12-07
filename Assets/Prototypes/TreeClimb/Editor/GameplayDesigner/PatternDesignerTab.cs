using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TreeClimb.Editor
{
    public sealed class PatternDesignerTab
    {
        readonly PatternPreviewRenderer preview = new PatternPreviewRenderer();
        int selectedIndex;
        bool showGlobal = true;
        bool showGeometry = true;
        bool showPlatform = true;
        bool showEncounter = true;
        bool showAdvanced = false;
        bool showCustomSteps = true;
        bool showPreview = true;

        public void Draw(GameplayProfile profile, SerializedObject settings, GameManager manager)
        {
            if (profile == null || settings == null) return;

            var patternsProp = settings.FindProperty("patterns");
            if (patternsProp == null) return;

            if (!profile.patterns.initialized || profile.patterns.definitions == null || profile.patterns.definitions.Count == 0)
            {
                settings.ApplyModifiedProperties();
                Undo.RecordObject(profile, "Initialize Pattern Library");
                profile.patterns.EnsureInitialized();
                EditorUtility.SetDirty(profile);
                settings.Update();
            }

            DrawPresetToolbar(profile, settings);
            EditorGUILayout.Space(4);
            DrawGlobalSettings(patternsProp, profile);
            EditorGUILayout.Space(4);
            DrawLibraryAndInspector(profile, settings, patternsProp);
        }

        void DrawPresetToolbar(GameplayProfile profile, SerializedObject settings)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Pattern-Only Presets", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Modifies pattern library and stage pattern pacing only. Player physics, rewards, and scenery stay untouched.", EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Patterns Disabled")) ApplyPresetWithUndo(profile, settings, PatternPresetKind.PatternsDisabled);
                if (GUILayout.Button("Beginner")) ApplyPresetWithUndo(profile, settings, PatternPresetKind.Beginner);
                if (GUILayout.Button("Balanced (Prod)")) ApplyPresetWithUndo(profile, settings, PatternPresetKind.Balanced);
                if (GUILayout.Button("Challenging")) ApplyPresetWithUndo(profile, settings, PatternPresetKind.Challenging);
                if (GUILayout.Button("Stress Test [Dev]")) ApplyPresetWithUndo(profile, settings, PatternPresetKind.StressTest);
            }
            EditorGUILayout.EndVertical();
        }

        static void ApplyPresetWithUndo(GameplayProfile profile, SerializedObject settings, PatternPresetKind kind)
        {
            if (!EditorUtility.DisplayDialog($"Apply {kind} Pattern Preset?",
                "Replace the pattern library and stage pattern pacing in this profile? Unrelated player, platform, enemy, powerup, and reward settings will not change.",
                "Apply", "Cancel")) return;
            settings.ApplyModifiedProperties();
            Undo.RecordObject(profile, $"Apply {kind} Pattern Preset");
            PatternPresets.ApplyPreset(profile, kind);
            EditorUtility.SetDirty(profile);
            settings.Update();
        }

        void DrawGlobalSettings(SerializedProperty patternsProp, GameplayProfile profile)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            showGlobal = EditorGUILayout.Foldout(showGlobal, "Global Pattern & Encounter Director Settings", true, EditorStyles.foldoutHeader);
            if (showGlobal)
            {
                Prop(patternsProp, "enabled", "Enable Procedural Patterns");
                using (new EditorGUI.DisabledScope(!profile.patterns.enabled))
                {
                    Prop(patternsProp, "frequencyMultiplier", "Pattern Frequency Multiplier (x)");
                    Prop(patternsProp, "minimumOrdinaryInterval", "Min Ordinary Platforms Between Patterns");
                    Prop(patternsProp, "repetitionHistorySize", "Repetition Prevention Window (patterns)");
                    Prop(patternsProp, "maxConsecutiveChallengingPatterns", "Max Consecutive Challenging Patterns");
                    Prop(patternsProp, "challengingIntensityThreshold", "Challenging Intensity Threshold (0-1)");
                    Prop(patternsProp, "recoveryFrequencyMultiplier", "Recovery Frequency Multiplier (x)");
                    Prop(patternsProp, "defaultRetryBudget", "Default Retry Budget");
                    Prop(patternsProp, "planningBudgetMs", "Max Planning Budget / Frame (ms)");
                    Prop(patternsProp, "highScoreLengthBonusStart", "High-Score Bonus Length Start (score)");
                    Prop(patternsProp, "highScoreMaxExtraLength", "High-Score Max Extra Length (slots)");
                    Prop(patternsProp, "stageTransitionPolicy", "Stage Transition Policy");
                    EditorGUILayout.Space(2);
                    Prop(patternsProp, "enableExperimentalBranching", "Experimental: Branching Risk/Reward Routes");
                    Prop(patternsProp, "enableExperimentalSkillAssist", "Experimental: Skill Assist (Practice Only)");
                    if (profile.patterns.enableExperimentalSkillAssist)
                        EditorGUILayout.HelpBox("Skill Assist marks every run as Practice (no ranked high scores, XP, or collectibles).", MessageType.Warning);
                }
            }
            EditorGUILayout.EndVertical();
        }

        void DrawLibraryAndInspector(GameplayProfile profile, SerializedObject settings, SerializedProperty patternsProp)
        {
            var defsProp = patternsProp.FindPropertyRelative("definitions");
            int count = defsProp != null ? defsProp.arraySize : 0;
            if (count == 0) return;

            selectedIndex = Mathf.Clamp(selectedIndex, 0, count - 1);

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Pattern Library", EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                string[] labels = new string[count];
                for (int i = 0; i < count; i++)
                {
                    var d = profile.patterns.definitions[i];
                    if (d == null) { labels[i] = $"#{i} <null>"; continue; }
                    string tag = d.enabled ? "ON" : "OFF";
                    string exp = d.experimental ? " [Exp]" : string.Empty;
                    labels[i] = $"[{tag}] {d.displayName}{exp}   (Score {d.minimumScore:N0}+, Wt {d.weight:0.#}, Len {d.minLength}-{d.maxLength})";
                }
                selectedIndex = EditorGUILayout.Popup("Selected Pattern", selectedIndex, labels);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Add Custom Pattern"))
                {
                    settings.ApplyModifiedProperties();
                    Undo.RecordObject(profile, "Add Custom Pattern");
                    var custom = PatternPresets.CreateDefaultDefinition(PatternArchetype.Custom);
                    custom.id = MakeUniqueId(profile, "custom_pattern");
                    custom.displayName = "Custom Pattern " + (profile.patterns.definitions.Count + 1);
                    profile.patterns.definitions.Add(custom);
                    selectedIndex = profile.patterns.definitions.Count - 1;
                    EditorUtility.SetDirty(profile);
                    settings.Update();
                    return;
                }

                if (GUILayout.Button("Duplicate Selected"))
                {
                    settings.ApplyModifiedProperties();
                    Undo.RecordObject(profile, "Duplicate Pattern");
                    var src = profile.patterns.definitions[selectedIndex];
                    var copy = src.Clone(MakeUniqueId(profile, src.id + "_copy"));
                    copy.displayName = src.displayName + " Copy";
                    profile.patterns.definitions.Insert(selectedIndex + 1, copy);
                    selectedIndex++;
                    EditorUtility.SetDirty(profile);
                    settings.Update();
                    return;
                }

                var currentDef = profile.patterns.definitions[selectedIndex];
                using (new EditorGUI.DisabledScope(currentDef == null || currentDef.archetype == PatternArchetype.Custom))
                {
                    if (GUILayout.Button("Reset to Default"))
                    {
                        settings.ApplyModifiedProperties();
                        Undo.RecordObject(profile, "Reset Pattern Definition");
                        string keepId = currentDef.id;
                        var reset = PatternPresets.CreateDefaultDefinition(currentDef.archetype);
                        reset.id = keepId;
                        profile.patterns.definitions[selectedIndex] = reset;
                        EditorUtility.SetDirty(profile);
                        settings.Update();
                        return;
                    }
                }

                using (new EditorGUI.DisabledScope(count <= 1))
                {
                    if (GUILayout.Button("Delete"))
                    {
                        settings.ApplyModifiedProperties();
                        Undo.RecordObject(profile, "Delete Pattern");
                        profile.patterns.definitions.RemoveAt(selectedIndex);
                        selectedIndex = Mathf.Clamp(selectedIndex, 0, profile.patterns.definitions.Count - 1);
                        EditorUtility.SetDirty(profile);
                        settings.Update();
                        return;
                    }
                }
            }

            var itemProp = defsProp.GetArrayElementAtIndex(selectedIndex);
            var def = profile.patterns.definitions[selectedIndex];
            if (def == null) { EditorGUILayout.EndVertical(); return; }

            EditorGUILayout.Space(4);
            DrawSelectedPatternWarnings(profile, def);

            EditorGUILayout.LabelField("General", EditorStyles.boldLabel);
            Prop(itemProp, "enabled", "Enabled");
            Prop(itemProp, "id", "Unique Identifier");
            Prop(itemProp, "displayName", "Display Name");
            Prop(itemProp, "description", "Description");
            Prop(itemProp, "archetype", "Archetype");
            Prop(itemProp, "category", "Category");
            Prop(itemProp, "minimumScore", "Unlock Score");
            Prop(itemProp, "maximumScore", "Max Score (0 = Unlimited)");
            Prop(itemProp, "weight", "Selection Weight (relative)");
            Prop(itemProp, "minLength", "Min Length (slots)");
            Prop(itemProp, "maxLength", "Max Length (slots)");
            Prop(itemProp, "challengeIntensity", "Challenge Intensity (0-1)");
            Prop(itemProp, "cooldownPatterns", "Repeat Cooldown (patterns)");
            Prop(itemProp, "requiresRecoveryAfter", "Require Recovery After");
            Prop(itemProp, "experimental", "Experimental");

            showGeometry = EditorGUILayout.Foldout(showGeometry, "Geometry Modifiers", true);
            if (showGeometry)
            {
                EditorGUI.indentLevel++;
                Prop(itemProp, "useVerticalSpacingOverride", "Override Vertical Spacing");
                Prop(itemProp, def.useVerticalSpacingOverride ? "verticalSpacingOverride" : "verticalSpacingMultiplier",
                    def.useVerticalSpacingOverride ? "Vertical Spacing Range (u)" : "Vertical Spacing Multiplier (x)");
                Prop(itemProp, "useHorizontalOffsetOverride", "Override Horizontal Offset");
                Prop(itemProp, def.useHorizontalOffsetOverride ? "horizontalOffsetOverride" : "horizontalOffsetMultiplier",
                    def.useHorizontalOffsetOverride ? "Horizontal Offset Range (u)" : "Horizontal Offset Multiplier (x)");
                Prop(itemProp, "useBranchWidthOverride", "Override Branch Width");
                Prop(itemProp, def.useBranchWidthOverride ? "branchWidthOverride" : "branchWidthMultiplier",
                    def.useBranchWidthOverride ? "Branch Width Range (u)" : "Branch Width Multiplier (x)");
                Prop(itemProp, "minBranchWidth", "Min Branch Width (u)");
                Prop(itemProp, "maxBranchWidth", "Max Branch Width (u)");
                Prop(itemProp, "directionPreference", "Direction Preference");
                Prop(itemProp, "directionPersistence", "Direction Persistence (0-1)");
                Prop(itemProp, "alternateDirection", "Alternate Direction");
                Prop(itemProp, "geometricJitter", "Geometric Variation (0-1)");
                EditorGUI.indentLevel--;
            }

            showPlatform = EditorGUILayout.Foldout(showPlatform, "Platform & Movement Preferences", true);
            if (showPlatform)
            {
                EditorGUI.indentLevel++;
                Prop(itemProp, "allowedPlatforms", "Allowed Platform Types");
                Prop(itemProp, "platformWeightBias", "Platform Weight Bias (S, M, B)");
                Prop(itemProp, "safeEntrance", "Safe Static Entrance");
                Prop(itemProp, "safeExit", "Safe Static Exit");
                Prop(itemProp, "movementAxisPreference", "Movement Axis Preference");
                Prop(itemProp, "movementSpeedMultiplier", "Moving Speed Multiplier (x)");
                Prop(itemProp, "movementTravelMultiplier", "Moving Travel Multiplier (x)");
                Prop(itemProp, "minMovingPlatforms", "Min Moving Platforms");
                Prop(itemProp, "maxConsecutiveBreakables", "Max Consecutive Breakables");
                EditorGUI.indentLevel--;
            }

            showEncounter = EditorGUILayout.Foldout(showEncounter, "Encounter Modifiers", true);
            if (showEncounter)
            {
                EditorGUI.indentLevel++;
                Prop(itemProp, "enemyChanceMultiplier", "Enemy Chance Multiplier (x)");
                Prop(itemProp, "enemyTypeBias", "Enemy Type Bias (St, Mv, Sh)");
                Prop(itemProp, "powerupChanceMultiplier", "Powerup Chance Multiplier (x)");
                Prop(itemProp, "powerupTypeBias", "Powerup Type Bias (Sp, Fr, Rk)");
                Prop(itemProp, "encounterSpacingOverride", "Encounter Spacing Override (-1=Default)");
                Prop(itemProp, "enemyFreeEntrance", "Enemy-Free Entrance");
                Prop(itemProp, "enemyFreeExit", "Enemy-Free Exit");
                Prop(itemProp, "guaranteeEncounter", "Guarantee Encounter Where Safe");
                if (def.guaranteeEncounter) Prop(itemProp, "guaranteedEncounter", "Guaranteed Encounter Type");
                Prop(itemProp, "maxConsecutiveHazardous", "Max Consecutive Hazardous Slots");
                EditorGUI.indentLevel--;
            }

            showAdvanced = EditorGUILayout.Foldout(showAdvanced, "Advanced & Sequence Transitions", true);
            if (showAdvanced)
            {
                EditorGUI.indentLevel++;
                Prop(itemProp, "allowMirroring", "Allow Mirroring");
                Prop(itemProp, "randomizeOrientation", "Randomize Orientation");
                Prop(itemProp, "difficultyScaling", "High-Score Difficulty Scaling (0-1)");
                Prop(itemProp, "retryBudget", "Placement Retry Budget");
                Prop(itemProp, "fallbackMode", "Fallback Behavior");
                Prop(itemProp, "allowedPredecessorIds", "Allowed Predecessor IDs", true);
                Prop(itemProp, "allowedSuccessorIds", "Allowed Successor IDs", true);
                if (def.archetype == PatternArchetype.BranchingRiskReward)
                {
                    Prop(itemProp, "branchingOptionalSlots", "Optional Route Slot Count");
                    Prop(itemProp, "branchingRewardPreference", "Optional Route Reward");
                }
                EditorGUI.indentLevel--;
            }

            if (def.archetype == PatternArchetype.Custom)
                DrawCustomStepsEditor(profile, settings, itemProp, def);

            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(4);
            showPreview = EditorGUILayout.Foldout(showPreview, "Visual Pattern Preview", true, EditorStyles.foldoutHeader);
            if (showPreview)
                preview.DrawPreview(profile, def);
        }

        void DrawCustomStepsEditor(GameplayProfile profile, SerializedObject settings, SerializedProperty itemProp, PatternDefinition def)
        {
            showCustomSteps = EditorGUILayout.Foldout(showCustomSteps, $"Custom Sequence Steps ({def.customSteps.Count})", true, EditorStyles.foldoutHeader);
            if (!showCustomSteps) return;

            var stepsProp = itemProp.FindPropertyRelative("customSteps");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            if (GUILayout.Button("+ Add Step", GUILayout.Width(100)))
            {
                settings.ApplyModifiedProperties();
                Undo.RecordObject(profile, "Add Custom Step");
                def.customSteps.Add(new CustomPatternStep());
                EditorUtility.SetDirty(profile);
                settings.Update();
                EditorGUILayout.EndVertical();
                return;
            }

            for (int i = 0; i < stepsProp.arraySize; i++)
            {
                var stepProp = stepsProp.GetArrayElementAtIndex(i);
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"Step {i + 1}", EditorStyles.boldLabel, GUILayout.Width(60));
                    using (new EditorGUI.DisabledScope(i == 0))
                        if (GUILayout.Button("Up", GUILayout.Width(34)))
                        {
                            stepsProp.MoveArrayElement(i, i - 1);
                            break;
                        }
                    using (new EditorGUI.DisabledScope(i >= stepsProp.arraySize - 1))
                        if (GUILayout.Button("Dn", GUILayout.Width(34)))
                        {
                            stepsProp.MoveArrayElement(i, i + 1);
                            break;
                        }
                    if (GUILayout.Button("Dup", GUILayout.Width(38)))
                    {
                        settings.ApplyModifiedProperties();
                        Undo.RecordObject(profile, "Duplicate Custom Step");
                        var src = def.customSteps[i];
                        var dup = JsonUtility.FromJson<CustomPatternStep>(JsonUtility.ToJson(src));
                        def.customSteps.Insert(i + 1, dup);
                        EditorUtility.SetDirty(profile);
                        settings.Update();
                        break;
                    }
                    using (new EditorGUI.DisabledScope(stepsProp.arraySize <= 1))
                        if (GUILayout.Button("Del", GUILayout.Width(36)))
                        {
                            stepsProp.DeleteArrayElementAtIndex(i);
                            break;
                        }
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("relativeHorizontalOffset"), new GUIContent("dX (u)"));
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("relativeVerticalOffset"), new GUIContent("dY (u)"));
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("widthMultiplier"), new GUIContent("Width (x)"));
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("platformRequirement"), new GUIContent("Type"));
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("movementAxis"), new GUIContent("Axis"));
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("encounterPreference"), new GUIContent("Encounter"));
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("horizontalJitter"), new GUIContent("X Jitter (u)"));
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("verticalJitter"), new GUIContent("Y Jitter (u)"));
                }
                EditorGUILayout.EndVertical();
            }
            EditorGUILayout.EndVertical();
        }

        static void DrawSelectedPatternWarnings(GameplayProfile profile, PatternDefinition def)
        {
            if (string.IsNullOrWhiteSpace(def.id))
                EditorGUILayout.HelpBox("Pattern ID cannot be empty.", MessageType.Error);
            int dupCount = profile.patterns.definitions.Count(d => d != null && string.Equals(d.id, def.id, StringComparison.Ordinal));
            if (dupCount > 1)
                EditorGUILayout.HelpBox($"Duplicate pattern ID '{def.id}'. Every pattern requires a unique ID.", MessageType.Error);
            if (def.minLength > def.maxLength)
                EditorGUILayout.HelpBox("Min Length exceeds Max Length.", MessageType.Warning);
            if (def.maximumScore > 0 && def.maximumScore < def.minimumScore)
                EditorGUILayout.HelpBox("Max Score is lower than Unlock Score; this pattern can never be selected.", MessageType.Warning);
            if (def.enabled && def.weight <= 0f)
                EditorGUILayout.HelpBox("Weight is 0; this pattern will never be selected naturally.", MessageType.Warning);
            if (def.experimental && !profile.patterns.enableExperimentalBranching)
                EditorGUILayout.HelpBox("This pattern is marked Experimental and requires enabling Experimental Branching globally.", MessageType.Info);
            if (def.archetype == PatternArchetype.Custom && def.customSteps != null && def.customSteps.Count > 0)
            {
                var fairness = profile.platforms.breakableFairness;
                fairness.EnsureDefaults();
                if (fairness.enabled && def.minimumScore < fairness.strictStageEndScore)
                {
                    int consec = 0;
                    bool consecViolation = false;
                    for (int i = 0; i < def.customSteps.Count; i++)
                    {
                        if (def.customSteps[i] != null && def.customSteps[i].platformRequirement == PatternSlotRequirement.Breakable)
                        {
                            consec++;
                            if (consec > fairness.earlyMaxConsecutiveBreakables) consecViolation = true;
                        }
                        else consec = 0;
                    }
                    if (consecViolation)
                        EditorGUILayout.HelpBox($"Custom pattern requests more than {fairness.earlyMaxConsecutiveBreakables} consecutive Breakable step(s) while Unlock Score ({def.minimumScore:N0}) is below Strict Early threshold ({fairness.strictStageEndScore:N0}); planner will enforce Static recovery.", MessageType.Warning);
                }
                profile.enemies.biomeProgression.EnsureDefaults();
                if (profile.enemies.biomeProgression.requireSkyBiomeForShooters &&
                    def.customSteps.Any(s => s != null && s.encounterPreference == PatternEncounterPreference.ShootingEnemy))
                {
                    EditorGUILayout.HelpBox("Custom pattern requests a ShootingEnemy step; Biome Progression will block it until Open Sky altitude.", MessageType.Info);
                }
            }
        }

        static string MakeUniqueId(GameplayProfile profile, string baseId)
        {
            string candidate = string.IsNullOrWhiteSpace(baseId) ? "pattern" : baseId;
            if (profile.patterns.FindById(candidate) == null) return candidate;
            for (int n = 2; n < 1000; n++)
            {
                string next = candidate + "_" + n;
                if (profile.patterns.FindById(next) == null) return next;
            }
            return candidate + "_" + Guid.NewGuid().ToString("N").Substring(0, 6);
        }

        static void Prop(SerializedProperty parent, string name, string label, bool includeChildren = false)
        {
            var p = parent.FindPropertyRelative(name);
            if (p != null) EditorGUILayout.PropertyField(p, new GUIContent(label, p.tooltip), includeChildren);
        }
    }
}
