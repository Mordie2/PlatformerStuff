using System;
using TreeClimb;
using UnityEditor;
using UnityEngine;

public partial class ClimbEnvironmentEditor
{
    internal SceneryViewWindow previewWindow;
    internal void SelectTab(SceneryViewWindow.Section section) => selectedTab = (int)section;
    bool baseOpen = true, tilesOpen, detailsOpen, regionsOpen, diagnosticsOpen;
    const string Profiles = "Assets/Prototypes/TreeClimb/Configuration/Environment/";
    static readonly string[] Examples = { "Test", "Bark Variation Demo", "Organic Bark Demo", "Height-Based Bark Demo" };

    void DrawBarkPanel(SerializedObject data)
    {
        // Quick profile / demo switcher

        int selected = Array.IndexOf(Examples, data.targetObject.name);

        if (selected >= 0 && AssetDatabase.GetAssetPath(data.targetObject) != Profiles + Examples[selected] + ".asset")
        {
            selected = -1;
        }

        GUIContent switcherLabel = new GUIContent(
            "Switch profile",
            "Assign a demo to this scene or restore Test. Undo restores the previous assignment."
        );

        int choice = EditorGUILayout.Popup(switcherLabel, selected, Examples);

        if (choice >= 0 && choice != selected)
        {
            SceneryProfile profile = AssetDatabase.LoadAssetAtPath<SceneryProfile>(Profiles + Examples[choice] + ".asset");

            if (profile)
            {
                serializedObject.FindProperty("sceneryProfile").objectReferenceValue = profile;
                serializedObject.ApplyModifiedProperties();
                RefreshPreview();
                return;
            }
        }


        // Base bark appearance

        if (Section(ref baseOpen, "Base Appearance"))
        {
            DrawBark(data);
        }

        SerializedProperty barkProperty = data.FindProperty("barkVariation");

        if (barkProperty == null)
        {
            EditorGUILayout.HelpBox("Create or assign a profile to configure bark variation.", MessageType.Info);
            return;
        }


        // Texture variation section

        if (Section(ref tilesOpen, "Texture Variation"))
        {
            Field(barkProperty, "enabled", "Enable variation");
            Seed(barkProperty, "seed");
            Field(barkProperty, "variationMode", "Variation mode");

            bool isContinuousGrain =
                barkProperty.FindPropertyRelative("variationMode").enumValueIndex ==
                (int)BarkVariationMode.ContinuousGrain;

            if (isContinuousGrain)
            {
                Field(barkProperty, "baseGrainStrength", "Base grain strength");
            }

            Field(barkProperty, "length", "Average length");
            Field(barkProperty, "randomness", "Length randomness");
            Field(barkProperty, "blendDistance", "Blend distance");
            Field(barkProperty, "transitionSoftness", "Transition softness");
            Field(barkProperty, "organicBoundaryStrength", "Organic boundary");

            if (barkProperty.FindPropertyRelative("organicBoundaryStrength").floatValue > 0.001f)
            {
                Field(barkProperty, "transitionNoiseScale", "Transition noise scale");
            }

            Field(barkProperty, "offsetRandomness", "Horizontal jitter");
            Field(barkProperty, "repeatRandomness", "Repeat jitter");
            Field(barkProperty, "colourVariation", "Colour variation");
            Field(barkProperty, "preventImmediateRepeats", "Prevent repeats");

            EditorGUILayout.HelpBox(
                "For seamless transitions, match brightness, contrast and vertical groove scale across bark textures, keep Horizontal jitter low, or switch to Continuous Grain when mixing contrasting artwork.",
                MessageType.None
            );

            Entries(barkProperty.FindPropertyRelative("tiles"), "texture");
        }


        // Detail overlays section

        if (Section(ref detailsOpen, "Detail Overlays"))
        {
            Field(barkProperty, "details", "Enable details");
            Seed(barkProperty, "detailSeed");
            Field(barkProperty, "density");
            Field(barkProperty, "minimumSpacing", "Min. spacing");
            Field(barkProperty, "horizontalDistribution", "Horizontal spread");
            Field(barkProperty, "scaleRange");
            Field(barkProperty, "opacityRange");
            Field(barkProperty, "rotationRange");
            Field(barkProperty, "maxVisible", "Maximum visible");
            Field(barkProperty, "edgePadding");
            Field(barkProperty, "fadeDistance");

            Entries(barkProperty.FindPropertyRelative("overlays"), "detail");
        }


        // Height variation regions section

        if (Section(ref regionsOpen, "Height Variation"))
        {
            Field(barkProperty, "heightVariation", "Enable regions");

            EditorGUILayout.HelpBox(
                "Values multiply the base settings. White and 1 inherit the base. Starts are sorted by height. Scores exclude bonuses.",
                MessageType.Info
            );

            Entries(barkProperty.FindPropertyRelative("regions"), "region");
        }


        // Preview and diagnostics

        if (previewWindow && Section(ref diagnosticsOpen, "Preview and Diagnostics"))
        {
            previewWindow.DrawBarkPreview(((SceneryProfile)data.targetObject).barkVariation);
        }
    }

    enum ListAction { None, MoveUp, MoveDown, Duplicate, Remove }

    static bool Section(ref bool open, string label)
    {
        EditorGUILayout.Space(4);
        return open = EditorGUILayout.Foldout(open, label, true, EditorStyles.foldoutHeader);
    }

    static void Field(SerializedProperty entry, string name, string label = null)
    {
        var property = entry.FindPropertyRelative(name);
        EditorGUILayout.PropertyField(property, new GUIContent(label ?? property.displayName, property.tooltip), true);
    }

    static void Seed(SerializedProperty barkProperty, string name)
    {
        EditorGUILayout.BeginHorizontal();
        var property = barkProperty.FindPropertyRelative(name);
        EditorGUILayout.PropertyField(property, new GUIContent("Seed"));
        if (GUILayout.Button("Randomize", EditorStyles.miniButton, GUILayout.Width(76)))
            property.intValue = Guid.NewGuid().GetHashCode();
        EditorGUILayout.EndHorizontal();
    }

    static float BaseWeight(SerializedProperty entry)
    {
        if (!entry.FindPropertyRelative("enabled").boolValue ||
            !entry.FindPropertyRelative("texture").objectReferenceValue) return 0;
        return Mathf.Max(0, entry.FindPropertyRelative("weight").floatValue);
    }

    static void Entries(SerializedProperty list, string kind)
    {
        bool isRegion = kind == "region";
        float total = 0;
        if (!isRegion)
        {
            for (int i = 0; i < list.arraySize; i++) total += BaseWeight(list.GetArrayElementAtIndex(i));
            if (total <= 0)
                EditorGUILayout.HelpBox(kind == "texture" ? "No usable textures. Using base artwork." : "No usable details.", MessageType.Warning);
            else EditorGUILayout.LabelField("Base chances before height rules and repeat prevention", EditorStyles.wordWrappedMiniLabel);
        }
        for (int i = 0; i < list.arraySize; i++)
        {
            var item = list.GetArrayElementAtIndex(i);
            var active = item.FindPropertyRelative("enabled");
            var name = item.FindPropertyRelative("displayName");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            active.boolValue = EditorGUILayout.Toggle(active.boolValue, GUILayout.Width(16));
            if (!isRegion)
            {
                var tex = item.FindPropertyRelative("texture");
                tex.objectReferenceValue = EditorGUILayout.ObjectField(tex.objectReferenceValue, typeof(Texture2D), false,
                    GUILayout.Width(42), GUILayout.Height(42));
            }
            item.isExpanded = EditorGUILayout.Foldout(item.isExpanded, name.stringValue, true);
            if (!isRegion)
            {
                float chance = total > 0 ? BaseWeight(item) / total : 0;
                GUILayout.Label(chance.ToString("P0"), EditorStyles.miniLabel, GUILayout.Width(42));
            }
            EditorGUILayout.EndHorizontal();
            if (item.isExpanded)
            {
                Field(item, "displayName", "Name");
                if (isRegion)
                {
                    Field(item, "startHeight");
                    float startHeight = item.FindPropertyRelative("startHeight").floatValue;
                    EditorGUILayout.LabelField($"Approx. {Mathf.Max(0, startHeight) * 100:N0} height points at production scale", EditorStyles.miniLabel);
                    Field(item, "transition", "Blend distance");
                    Field(item, "tint");
                    Field(item, "grain");
                    Field(item, "density");
                    Field(item, "scale");
                    Field(item, "weights", "Weight multipliers");
                }
                else
                {
                    Field(item, "texture");
                    Field(item, "weight");
                    Field(item, "tint");
                    if (kind == "texture")
                    {
                        Field(item, "horizontalOffset", "Horizontal offset");
                        Field(item, "repeatMultiplier", "Repeat multiplier");
                        Field(item, "grainMultiplier", "Grain multiplier");
                    }
                    else
                    {
                        Field(item, "scale");
                        Field(item, "opacity");
                        Field(item, "limitHeight");
                        if (item.FindPropertyRelative("limitHeight").boolValue) Field(item, "heightRange");
                    }
                }
                EditorGUILayout.BeginHorizontal();
                var action = ListAction.None;
                using (new EditorGUI.DisabledScope(i == 0))
                    if (GUILayout.Button("Up", EditorStyles.miniButton)) action = ListAction.MoveUp;
                using (new EditorGUI.DisabledScope(i == list.arraySize - 1))
                    if (GUILayout.Button("Down", EditorStyles.miniButton)) action = ListAction.MoveDown;
                if (GUILayout.Button("Duplicate", EditorStyles.miniButton)) action = ListAction.Duplicate;
                if (GUILayout.Button("Remove", EditorStyles.miniButton)) action = ListAction.Remove;
                EditorGUILayout.EndHorizontal();
                if (action != ListAction.None)
                {
                    switch (action)
                    {
                        case ListAction.MoveUp: list.MoveArrayElement(i, i - 1); break;
                        case ListAction.MoveDown: list.MoveArrayElement(i, i + 1); break;
                        case ListAction.Duplicate: list.InsertArrayElementAtIndex(i); break;
                        case ListAction.Remove: list.DeleteArrayElementAtIndex(i); break;
                    }
                    EditorGUILayout.EndVertical();
                    return;
                }
            }
            if (!isRegion && active.boolValue)
            {
                var texture = item.FindPropertyRelative("texture").objectReferenceValue as Texture2D;
                if (!texture) EditorGUILayout.HelpBox("Assign artwork to include this entry.", MessageType.Warning);
                else if (kind == "texture" && (texture.wrapModeU != TextureWrapMode.Repeat || texture.wrapModeV != TextureWrapMode.Repeat))
                    EditorGUILayout.HelpBox("Set both wrap axes to Repeat to avoid smeared edges.", MessageType.Warning);
            }
            EditorGUILayout.EndVertical();
        }
        if (GUILayout.Button("Add " + kind))
        {
            int index = list.arraySize++;
            var added = list.GetArrayElementAtIndex(index);
            if (isRegion) added.boxedValue = new BarkRegion();
            else if (kind == "texture") added.boxedValue = new BarkTile();
            else added.boxedValue = new BarkDetail();
            added.isExpanded = true;
        }
    }
}
