
using UnityEditor;
using UnityEngine;

public class TreeSceneryShaderGUI : ShaderGUI
{
    private bool barkOpen = true;
    private bool atmosphereOpen = true;
    private bool farOpen = false;
    private bool middleOpen = false;
    private bool nearOpen = false;

    private MaterialEditor materialEditor;
    private MaterialProperty[] properties;

    public override void OnGUI(
        MaterialEditor editor,
        MaterialProperty[] props)
    {
        materialEditor = editor;
        properties = props;

        EditorGUILayout.Space(8);

        EditorGUILayout.LabelField(
            "Tree Scenery Designer",
            EditorStyles.boldLabel
        );

        EditorGUILayout.HelpBox(
            "Configure the appearance of the procedural tree " +
            "and forest environment.",
            MessageType.Info
        );

        DrawBark();
        DrawAtmosphere();

        DrawLayer(
            "Far Forest",
            ref farOpen,
            "_Far",
            "_FarMode",
            "_FarColor"
        );

        DrawLayer(
            "Middle Forest",
            ref middleOpen,
            "_Middle",
            "_MiddleMode",
            "_MidColor"
        );

        DrawLayer(
            "Near Forest",
            ref nearOpen,
            "_Near",
            "_NearMode",
            "_NearColor"
        );
    }

    private void DrawBark()
    {
        barkOpen = EditorGUILayout.BeginFoldoutHeaderGroup(
            barkOpen, "Bark"
        );

        if (barkOpen)
        {
            DrawTexture("_MainTex");
            DrawProperty("_BarkMode");

            if (IsFullColor("_BarkMode"))
            {
                DrawProperty("_BarkTint");
                DrawProperty("_BarkShadeStrength");
            }
            else
            {
                DrawProperty("_BarkDark");
                DrawProperty("_BarkLight");
                DrawProperty("_Detail");
            }
        }

        EditorGUILayout.EndFoldoutHeaderGroup();
        EditorGUILayout.Space(4);
    }

    private void DrawAtmosphere()
    {
        atmosphereOpen =
            EditorGUILayout.BeginFoldoutHeaderGroup(
                atmosphereOpen, "Atmosphere"
            );

        if (atmosphereOpen)
        {
            DrawProperty("_LowSky");
            DrawProperty("_HighSky");
            DrawProperty("_Sun");
            DrawProperty("_Density");
            DrawProperty("_ForestTintStrength");
        }

        EditorGUILayout.EndFoldoutHeaderGroup();
        EditorGUILayout.Space(4);
    }

    private void DrawLayer(
        string title,
        ref bool expanded,
        string texture,
        string mode,
        string color)
    {
        expanded = EditorGUILayout.BeginFoldoutHeaderGroup(
            expanded, title
        );

        if (expanded)
        {
            DrawTexture(texture);
            DrawProperty(mode);
            DrawProperty(color);

            if (IsFullColor(mode))
            {
                EditorGUILayout.HelpBox(
                    "Use a seamless RGBA texture with " +
                    "a transparent background.",
                    MessageType.None
                );
            }
        }

        EditorGUILayout.EndFoldoutHeaderGroup();
        EditorGUILayout.Space(4);
    }

    private bool IsFullColor(string name)
    {
        var property = FindProperty(
            name, properties, false
        );

        return property != null && property.floatValue > 0.5f;
    }

    private void DrawProperty(string name)
    {
        var property = FindProperty(
            name, properties, false
        );

        if (property != null)
        {
            materialEditor.ShaderProperty(
                property,
                property.displayName
            );
        }
    }

    private void DrawTexture(string name)
    {
        var property = FindProperty(
            name, properties, false
        );

        if (property != null)
        {
            materialEditor.TexturePropertySingleLine(
                new GUIContent(property.displayName),
                property
            );
        }
    }
}
