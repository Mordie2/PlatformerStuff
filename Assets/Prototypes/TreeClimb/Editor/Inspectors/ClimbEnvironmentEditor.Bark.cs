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
        int selected = Array.IndexOf(Examples, data.targetObject.name);
        if (selected >= 0 && AssetDatabase.GetAssetPath(data.targetObject) != Profiles + Examples[selected] + ".asset")
            selected = -1;
        int choice = EditorGUILayout.Popup(new GUIContent("Switch profile", "Assign a demo to this scene or restore Test. Undo restores the previous assignment."),
            selected, Examples);
        if (choice >= 0 && choice != selected)
        {
            var profile = AssetDatabase.LoadAssetAtPath<SceneryProfile>(Profiles + Examples[choice] + ".asset");
            if (profile)
            {
                serializedObject.FindProperty("sceneryProfile").objectReferenceValue = profile;
                serializedObject.ApplyModifiedProperties();
                RefreshPreview();
                return;
            }
        }

        if (Section(ref baseOpen, "Base Appearance")) DrawBark(data);
        var b = data.FindProperty("barkVariation");
        if (b == null)
        {
            EditorGUILayout.HelpBox("Create or assign a profile to configure bark variation.", MessageType.Info);
            return;
        }

        if (Section(ref tilesOpen, "Texture Variation"))
        {
            Field(b, "enabled", "Enable variation");
            Seed(b, "seed");
            Field(b, "variationMode", "Variation mode");
            if (b.FindPropertyRelative("variationMode").enumValueIndex == (int)BarkVariationMode.ContinuousGrain)
                Field(b, "baseGrainStrength", "Base grain strength");
            Field(b, "length", "Average length");
            Field(b, "randomness", "Length randomness");
            Field(b, "blendDistance", "Blend distance");
            Field(b, "transitionSoftness", "Transition softness");
            Field(b, "organicBoundaryStrength", "Organic boundary");
            if (b.FindPropertyRelative("organicBoundaryStrength").floatValue > 0.001f)
                Field(b, "transitionNoiseScale", "Transition noise scale");
            Field(b, "offsetRandomness", "Horizontal jitter");
            Field(b, "repeatRandomness", "Repeat jitter");
            Field(b, "colourVariation", "Colour variation");
            Field(b, "preventImmediateRepeats", "Prevent repeats");
            EditorGUILayout.HelpBox("For seamless transitions, match brightness, contrast and vertical groove scale across bark textures, keep Horizontal jitter low, or switch to Continuous Grain when mixing contrasting artwork.", MessageType.None);
            Entries(b.FindPropertyRelative("tiles"), "texture");
        }
        if (Section(ref detailsOpen, "Detail Overlays"))
        {
            Field(b, "details", "Enable details");
            Seed(b, "detailSeed");
            Field(b, "density");
            Field(b, "minimumSpacing", "Min. spacing");
            Field(b, "horizontalDistribution", "Horizontal spread");
            Field(b, "scaleRange");
            Field(b, "opacityRange");
            Field(b, "rotationRange");
            Field(b, "maxVisible", "Maximum visible");
            Field(b, "edgePadding");
            Field(b, "fadeDistance");
            Entries(b.FindPropertyRelative("overlays"), "detail");
        }
        if (Section(ref regionsOpen, "Height Variation"))
        {
            Field(b, "heightVariation", "Enable regions");
            EditorGUILayout.HelpBox("Values multiply the base settings. White and 1 inherit the base. Starts are sorted by height. Scores exclude bonuses.", MessageType.Info);
            Entries(b.FindPropertyRelative("regions"), "region");
        }
        if (previewWindow && Section(ref diagnosticsOpen, "Preview and Diagnostics"))
            previewWindow.DrawBarkPreview(((SceneryProfile)data.targetObject).barkVariation);
    }

    static bool Section(ref bool open, string label)
    {
        EditorGUILayout.Space(4);
        return open = EditorGUILayout.Foldout(open, label, true, EditorStyles.foldoutHeader);
    }

    static void Field(SerializedProperty entry, string name, string label = null)
    {
        var p = entry.FindPropertyRelative(name);
        EditorGUILayout.PropertyField(p, new GUIContent(label ?? p.displayName, p.tooltip), true);
    }

    static void Seed(SerializedProperty b, string name)
    {
        EditorGUILayout.BeginHorizontal();
        var p = b.FindPropertyRelative(name);
        EditorGUILayout.PropertyField(p, new GUIContent("Seed"));
        if (GUILayout.Button("Randomize", EditorStyles.miniButton, GUILayout.Width(76)))
            p.intValue = Guid.NewGuid().GetHashCode();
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
        bool region = kind == "region";
        float total = 0;
        if (!region)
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
            if (!region)
            {
                var tex = item.FindPropertyRelative("texture");
                tex.objectReferenceValue = EditorGUILayout.ObjectField(tex.objectReferenceValue, typeof(Texture2D), false,
                    GUILayout.Width(42), GUILayout.Height(42));
            }
            item.isExpanded = EditorGUILayout.Foldout(item.isExpanded, name.stringValue, true);
            if (!region)
            {
                float chance = total > 0 ? BaseWeight(item) / total : 0;
                GUILayout.Label(chance.ToString("P0"), EditorStyles.miniLabel, GUILayout.Width(42));
            }
            EditorGUILayout.EndHorizontal();
            if (item.isExpanded)
            {
                Field(item, "displayName", "Name");
                if (region)
                {
                    Field(item, "startHeight");
                    float y = item.FindPropertyRelative("startHeight").floatValue;
                    EditorGUILayout.LabelField($"Approx. {Mathf.Max(0, y) * 100:N0} height points at production scale", EditorStyles.miniLabel);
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
                int action = 0;
                using (new EditorGUI.DisabledScope(i == 0))
                    if (GUILayout.Button("Up", EditorStyles.miniButton)) action = -1;
                using (new EditorGUI.DisabledScope(i == list.arraySize - 1))
                    if (GUILayout.Button("Down", EditorStyles.miniButton)) action = 1;
                if (GUILayout.Button("Duplicate", EditorStyles.miniButton)) action = 2;
                if (GUILayout.Button("Remove", EditorStyles.miniButton)) action = 3;
                EditorGUILayout.EndHorizontal();
                if (action != 0)
                {
                    if (action == 2) list.InsertArrayElementAtIndex(i);
                    else if (action == 3) list.DeleteArrayElementAtIndex(i);
                    else list.MoveArrayElement(i, i + action);
                    EditorGUILayout.EndVertical();
                    return;
                }
            }
            if (!region && active.boolValue)
            {
                var tex = item.FindPropertyRelative("texture").objectReferenceValue as Texture2D;
                if (!tex) EditorGUILayout.HelpBox("Assign artwork to include this entry.", MessageType.Warning);
                else if (kind == "texture" && (tex.wrapModeU != TextureWrapMode.Repeat || tex.wrapModeV != TextureWrapMode.Repeat))
                    EditorGUILayout.HelpBox("Set both wrap axes to Repeat to avoid smeared edges.", MessageType.Warning);
            }
            EditorGUILayout.EndVertical();
        }
        if (GUILayout.Button("Add " + kind))
        {
            int index = list.arraySize++;
            var added = list.GetArrayElementAtIndex(index);
            if (region) added.boxedValue = new BarkRegion();
            else if (kind == "texture") added.boxedValue = new BarkTile();
            else added.boxedValue = new BarkDetail();
            added.isExpanded = true;
        }
    }
}
