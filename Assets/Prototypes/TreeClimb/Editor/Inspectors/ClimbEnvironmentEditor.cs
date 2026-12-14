
using System;
using UnityEditor;
using UnityEditor.Presets;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using TreeClimb;

[CustomEditor(typeof(ClimbEnvironment))]
public partial class ClimbEnvironmentEditor : Editor
{
    private int selectedTab;
    private int selectedLayer;
    private bool migrationOpen;
    private Preset legacyPreset;

    private ClimbEnvironment Environment =>
        (ClimbEnvironment)target;

    private static readonly string[] Tabs =
    {
        "Bark", "Forest", "Sky", "Canopy", "Scene"
    };

    private static readonly string[] Layers =
    {
        "Far", "Middle", "Near"
    };

    // Only these fields may be transferred between
    // scene settings, legacy presets and profiles.
    private static readonly string[] VisualProperties =
    {
        "barkTexture",
        "barkMode",
        "barkShadow",
        "barkLight",
        "barkTint",
        "barkRepeatHeight",
        "barkDetail",
        "barkShadeStrength",

        "farForest",
        "middleForest",
        "nearForest",

        "farMode",
        "middleMode",
        "nearMode",

        "farColor",
        "middleColor",
        "nearColor",

        "parallax",
        "layerRepeatHeight",
        "vegetationDensity",
        "forestTintStrength",
        "forestDistortion",
        "nearLayerFade",

        "lowerSky",
        "canopySky",
        "sunlight",

        "sunlightIntensity",
        "topShading",
        "skyGradientStrength",

        "canopyHeights",
        "lowerLayerOpacity",
        "canopyLayerOpacity",

        "useCanopyPalette",
        "canopyFarColor",
        "canopyMiddleColor",
        "canopyNearColor"
    };

    private void OnEnable()
    {
        Undo.undoRedoPerformed += RefreshPreview;
    }

    private void OnDisable()
    {
        Undo.undoRedoPerformed -= RefreshPreview;
    }

    public override void OnInspectorGUI()
    {
        DrawDesignerGUI(false);
    }

    public void DrawDesignerGUI(bool embedded)
    {
        if (target == null)
            return;

        serializedObject.Update();

        EditorGUILayout.Space(4);

        EditorGUILayout.LabelField(
            "Tree Scenery Designer",
            EditorStyles.boldLabel
        );

        using (new EditorGUI.DisabledScope(
            EditorApplication.isPlayingOrWillChangePlaymode))
        {
            Draw(
                serializedObject,
                "sceneryProfile",
                "Active Profile"
            );

            if (serializedObject.ApplyModifiedProperties())
                RefreshPreview();

            if (DrawProfileActions())
                return;

            EditorGUILayout.Space(8);

            selectedTab = GUILayout.Toolbar(
                selectedTab,
                Tabs
            );

            EditorGUILayout.Space(8);

            // Edit the actual profile when one is assigned.
            // Otherwise edit the original scene settings.
            SerializedObject visuals =
                Environment.sceneryProfile != null
                    ? new SerializedObject(
                        Environment.sceneryProfile)
                    : serializedObject;

            visuals.Update();

            switch (selectedTab)
            {
                case 0:
                    DrawBarkPanel(visuals);
                    break;

                case 1:
                    DrawForest(visuals);
                    break;

                case 2:
                    DrawSky(visuals);
                    break;

                case 3:
                    DrawCanopy(visuals);
                    break;

                case 4:
                    DrawSceneSettings();
                    break;
            }

            bool changed =
                visuals.ApplyModifiedProperties();

            if (visuals != serializedObject)
            {
                changed |=
                    serializedObject.ApplyModifiedProperties();
            }

            if (changed)
                RefreshPreview();
        }

        if (!embedded)
        {
            EditorGUILayout.Space(8);

            if (GUILayout.Button("Open Scenery View"))
                SceneryViewWindow.Open();
        }
    }

    // --------------------------------------------------
    // Profile management
    // --------------------------------------------------

    private bool DrawProfileActions()
    {
        SceneryProfile profile =
            Environment.sceneryProfile;

        if (profile == null)
        {
            EditorGUILayout.HelpBox(
                "Using scene-local visual settings. " +
                "Create a profile to make these settings reusable.",
                MessageType.Info
            );
        }
        else
        {
            EditorGUILayout.HelpBox(
                "Editing shared profile: " + profile.name +
                ". Changes affect every environment using it.",
                MessageType.Info
            );
        }

        EditorGUILayout.BeginHorizontal();

        bool create = GUILayout.Button(
            profile == null
                ? "Create From Scene"
                : "Duplicate Profile"
        );

        using (new EditorGUI.DisabledScope(profile == null))
        {
            if (GUILayout.Button("Save"))
            {
                AssetDatabase.SaveAssetIfDirty(profile);
                RefreshPreview();
            }

            if (GUILayout.Button("Ping"))
                EditorGUIUtility.PingObject(profile);
        }

        EditorGUILayout.EndHorizontal();

        if (create)
        {
            CreateProfile(null);
            return true;
        }

        migrationOpen = EditorGUILayout.Foldout(
            migrationOpen,
            "Import Legacy Preset",
            true
        );

        if (migrationOpen)
        {
            legacyPreset = (Preset)
                EditorGUILayout.ObjectField(
                    "Old Preset",
                    legacyPreset,
                    typeof(Preset),
                    false
                );

            using (new EditorGUI.DisabledScope(
                legacyPreset == null))
            {
                if (GUILayout.Button("Convert To Profile"))
                {
                    CreateProfile(legacyPreset);
                    return true;
                }
            }

            EditorGUILayout.HelpBox(
                "Creates a new profile without modifying " +
                "the original preset or trunk geometry.",
                MessageType.None
            );
        }

        return false;
    }

    private void CreateProfile(Preset preset)
    {
        string suggestedName =
            preset != null
                ? preset.name
                : Environment.sceneryProfile != null
                    ? Environment.sceneryProfile.name + "_Copy"
                    : "NewSceneryProfile";

        string path = EditorUtility.SaveFilePanelInProject(
            "Create Scenery Profile",
            suggestedName,
            "asset",
            "Choose a location for the scenery profile.",
            "Assets/Prototypes/TreeClimb/Configuration/Environment"
        );

        if (string.IsNullOrEmpty(path))
            return;

        if (AssetDatabase.LoadMainAssetAtPath(path) != null)
        {
            EditorUtility.DisplayDialog(
                "Asset Already Exists",
                "Choose a new filename.",
                "OK"
            );

            return;
        }

        SceneryProfile profile =
            ScriptableObject.CreateInstance<SceneryProfile>();

        try
        {
            UnityEngine.Object currentSource =
                Environment.sceneryProfile != null
                    ? (UnityEngine.Object)
                        Environment.sceneryProfile
                    : Environment;

            CopyVisualFields(currentSource, profile);
            if (currentSource is SceneryProfile sourceProfile)
            {
                var copy = new SerializedObject(profile);
                copy.CopyFromSerializedProperty(new SerializedObject(sourceProfile).FindProperty("atmosphere"));
                copy.CopyFromSerializedProperty(new SerializedObject(sourceProfile).FindProperty("barkVariation"));
                copy.ApplyModifiedPropertiesWithoutUndo();
            }

            if (preset != null)
                ImportPreset(preset, profile);

            AssetDatabase.CreateAsset(profile, path);
            AssetDatabase.SaveAssetIfDirty(profile);

            serializedObject.Update();

            serializedObject
                .FindProperty("sceneryProfile")
                .objectReferenceValue = profile;

            serializedObject.ApplyModifiedProperties();

            EditorGUIUtility.PingObject(profile);

            RefreshPreview();
        }
        catch (Exception exception)
        {
            if (!EditorUtility.IsPersistent(profile))
                DestroyImmediate(profile);

            Debug.LogException(exception);

            EditorUtility.DisplayDialog(
                "Profile Creation Failed",
                exception.Message,
                "OK"
            );
        }
    }

    private static void CopyVisualFields(
        UnityEngine.Object from,
        UnityEngine.Object to)
    {
        var source = new SerializedObject(from);
        var destination = new SerializedObject(to);

        source.Update();
        destination.Update();

        foreach (string fieldName in VisualProperties)
        {
            SerializedProperty property =
                source.FindProperty(fieldName);

            if (property == null ||
                destination.FindProperty(fieldName) == null)
            {
                throw new InvalidOperationException(
                    "Missing scenery field: " + fieldName
                );
            }

            destination.CopyFromSerializedProperty(
                property
            );
        }

        destination.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void ImportPreset(
        Preset preset,
        SceneryProfile destination)
    {
        // Old presets target ClimbEnvironment, not
        // SceneryProfile. Use an isolated temporary
        // component to safely transfer their values.
        Scene temporaryScene =
            EditorSceneManager.NewPreviewScene();

        GameObject temporary = null;

        try
        {
            temporary = new GameObject(
                "Scenery Preset Migration"
            );

            temporary.hideFlags =
                HideFlags.HideAndDontSave;

            temporary.SetActive(false);

            SceneManager.MoveGameObjectToScene(
                temporary,
                temporaryScene
            );

            ClimbEnvironment component =
                temporary.AddComponent<ClimbEnvironment>();

            // Retain current values for settings that
            // did not exist when the old preset was saved.
            CopyVisualFields(destination, component);

            if (!preset.ApplyTo(
                component,
                VisualProperties))
            {
                throw new InvalidOperationException(
                    "This preset is not compatible " +
                    "with ClimbEnvironment."
                );
            }

            CopyVisualFields(component, destination);
        }
        finally
        {
            if (temporary != null)
                DestroyImmediate(temporary);

            EditorSceneManager.ClosePreviewScene(
                temporaryScene
            );
        }
    }

    // --------------------------------------------------
    // Bark tab
    // --------------------------------------------------

    private void DrawBark(SerializedObject data)
    {
        Draw(data, "barkTexture", "Artwork");
        Draw(data, "barkMode", "Texture Mode");

        if (FullColor(data, "barkMode"))
        {
            Draw(data, "barkTint", "Artwork Tint");
            Draw(data, "barkShadeStrength", "Edge Shading");
        }
        else
        {
            Draw(data, "barkShadow", "Shadow Color");
            Draw(data, "barkLight", "Highlight Color");
            Draw(data, "barkDetail", "Grain Detail");
        }

        Draw(data, "barkRepeatHeight", "Repeat Height");

        ValidateTexture(data, "barkTexture", false);
    }

    // --------------------------------------------------
    // Forest tab
    // --------------------------------------------------

    private void DrawForest(SerializedObject data)
    {
        selectedLayer = GUILayout.Toolbar(
            selectedLayer,
            Layers
        );

        EditorGUILayout.Space(5);

        string prefix = selectedLayer == 0
            ? "far"
            : selectedLayer == 1
                ? "middle"
                : "near";

        Heading(Layers[selectedLayer] + " Layer");

        Draw(data, prefix + "Forest", "Artwork");
        Draw(data, prefix + "Mode", "Texture Mode");

        bool fullColor =
            FullColor(data, prefix + "Mode");

        Draw(
            data,
            prefix + "Color",
            fullColor ? "Artwork Tint" : "Mask Color"
        );

        DrawAxis(
            data, "parallax", selectedLayer,
            "Parallax", 0f, 1f
        );

        DrawAxis(
            data, "layerRepeatHeight", selectedLayer,
            "Repeat Height", 2f, 150f
        );

        ValidateTexture(
            data,
            prefix + "Forest",
            fullColor
        );

        if (selectedLayer == 2)
        {
            Draw(
                data,
                "nearLayerFade",
                "Horizontal Fade Range"
            );
        }

        Heading("Global Forest Settings");

        Draw(data, "vegetationDensity", "Density");
        Draw(data, "forestTintStrength", "Tint Strength");
        Draw(data, "forestDistortion", "UV Distortion");
    }

    // --------------------------------------------------
    // Sky tab
    // --------------------------------------------------

    private void DrawSky(SerializedObject data)
    {
        Heading("Sky Palette");

        Draw(data, "lowerSky", "Lower Forest Sky");
        Draw(data, "canopySky", "Canopy Sky");
        Draw(data, "sunlight", "Sunlight Color");

        Heading("Lighting");

        Draw(data, "sunlightIntensity", "Sunlight");
        Draw(data, "skyGradientStrength", "Sky Gradient");
        Draw(data, "topShading", "Top Screen Shading");

        if (data.FindProperty("atmosphere") == null)
        {
            EditorGUILayout.HelpBox("Create a scenery profile to author the altitude layers.", MessageType.Info);
            return;
        }

        Heading("Altitude Layers");
        EditorGUILayout.HelpBox("Fade ranges use world units above the canopy start height. " +
            "A zero fade-out range keeps the layer visible.", MessageType.None);
        Draw(data, "atmosphere.gradients", "Sky and Gradients");
        Draw(data, "atmosphere.farClouds", "Far Clouds");
        Draw(data, "atmosphere.nearClouds", "Near Clouds");
        Draw(data, "atmosphere.haze", "Atmospheric Haze");
        Draw(data, "atmosphere.distantCanopy", "Distant Canopy");
        Draw(data, "atmosphere.sunlight", "Sunlight and Light Shafts");
        Draw(data, "atmosphere.ambientParticles", "Ambient Particles");
    }

    // --------------------------------------------------
    // Canopy tab
    // --------------------------------------------------

    private void DrawCanopy(SerializedObject data)
    {
        Heading("Height Progression");

        Draw(data, "canopyHeights", "Height Range");

        Vector2 heights = data
            .FindProperty("canopyHeights")
            .vector2Value;

        if (heights.y <= heights.x)
        {
            EditorGUILayout.HelpBox(
                "Canopy end height must be above its start height.",
                MessageType.Warning
            );
        }

        Heading("Layer Visibility");

        for (int i = 0; i < Layers.Length; i++)
        {
            EditorGUILayout.LabelField(
                Layers[i] + " Forest",
                EditorStyles.boldLabel
            );

            DrawAxis(
                data, "lowerLayerOpacity", i,
                "Lower Opacity", 0f, 1f
            );

            DrawAxis(
                data, "canopyLayerOpacity", i,
                "Canopy Opacity", 0f, 1f
            );

            EditorGUILayout.Space(5);
        }

        Heading("Canopy Palette");

        Draw(
            data,
            "useCanopyPalette",
            "Separate Palette"
        );

        if (data.FindProperty("useCanopyPalette").boolValue)
        {
            Draw(data, "canopyFarColor", "Far Color");
            Draw(data, "canopyMiddleColor", "Middle Color");
            Draw(data, "canopyNearColor", "Near Color");
        }
    }

    // --------------------------------------------------
    // Scene tab
    // --------------------------------------------------

    private void DrawSceneSettings()
    {
        EditorGUILayout.HelpBox(
            "These settings belong to the scene and are " +
            "not included in visual profiles.",
            MessageType.Info
        );

        Heading("References");

        Draw(serializedObject, "viewCamera");
        Draw(serializedObject, "sceneryShader");

        Heading("Trunk Geometry");

        EditorGUILayout.HelpBox(
            "Changing trunk geometry can affect " +
            "platform placement and reachability.",
            MessageType.Warning
        );

        Draw(serializedObject, "trunk");

        Heading("Debug");

        Draw(
            serializedObject,
            "showGenerationGizmos"
        );

        EditorGUILayout.LabelField(
            "Active Trunk Segments",
            Environment.ActiveSegmentCount.ToString()
        );

        if (GUILayout.Button("Refresh Scenery"))
            RefreshPreview();
    }

    // --------------------------------------------------
    // UI helpers
    // --------------------------------------------------

    private static void Heading(string label)
    {
        EditorGUILayout.Space(8);

        EditorGUILayout.LabelField(
            label,
            EditorStyles.boldLabel
        );

        EditorGUILayout.Space(2);
    }

    private static void Draw(
        SerializedObject data,
        string name,
        string label = null)
    {
        SerializedProperty property =
            data.FindProperty(name);

        if (property == null)
        {
            EditorGUILayout.HelpBox(
                "Missing property: " + name,
                MessageType.Warning
            );

            return;
        }

        EditorGUILayout.PropertyField(
            property,
            new GUIContent(label ?? property.displayName),
            true
        );
    }

    private static bool FullColor(
        SerializedObject data,
        string name)
    {
        SerializedProperty property =
            data.FindProperty(name);

        return property != null &&
               property.enumValueIndex == 1;
    }

    private static void DrawAxis(
        SerializedObject data,
        string name,
        int axis,
        string label,
        float min,
        float max)
    {
        SerializedProperty property =
            data.FindProperty(name);

        if (property == null)
            return;

        Vector3 value = property.vector3Value;

        EditorGUI.BeginChangeCheck();

        float result = EditorGUILayout.Slider(
            label,
            value[axis],
            min,
            Mathf.Max(max, value[axis])
        );

        if (EditorGUI.EndChangeCheck())
        {
            value[axis] = result;
            property.vector3Value = value;
        }
    }

    private static void ValidateTexture(
        SerializedObject data,
        string name,
        bool requiresAlpha)
    {
        SerializedProperty property =
            data.FindProperty(name);

        if (property == null)
            return;

        Texture2D texture =
            property.objectReferenceValue as Texture2D;

        if (texture == null)
        {
            EditorGUILayout.HelpBox(
                "No artwork assigned.",
                MessageType.Warning
            );

            return;
        }

        if (texture.wrapModeU != TextureWrapMode.Repeat ||
            texture.wrapModeV != TextureWrapMode.Repeat)
        {
            EditorGUILayout.HelpBox(
                "Texture Wrap Mode should be Repeat.",
                MessageType.Warning
            );
        }

        if (!requiresAlpha)
            return;

        TextureImporter importer =
            AssetImporter.GetAtPath(
                AssetDatabase.GetAssetPath(texture)
            ) as TextureImporter;

        if (importer != null &&
            (!importer.DoesSourceTextureHaveAlpha() ||
             importer.alphaSource ==
                TextureImporterAlphaSource.None))
        {
            EditorGUILayout.HelpBox(
                "Full Color mode requires an imported " +
                "alpha channel for forest artwork.",
                MessageType.Warning
            );
        }
    }

    private void RefreshPreview()
    {
        if (target == null)
            return;

        Environment.InvalidateScenery();

        if (!Application.isPlaying &&
            Environment.isActiveAndEnabled)
        {
            Environment.Refresh();
        }

        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
        Repaint();
    }
}
