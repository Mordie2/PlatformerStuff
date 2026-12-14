using UnityEditor;
using UnityEngine;

/// <summary>
/// Custom Material inspector for Shaders/TreeScenery.shader.
/// Kept in the global namespace because TreeScenery.shader references it via CustomEditor "TreeSceneryShaderGUI".
/// </summary>
public class TreeSceneryShaderGUI : ShaderGUI
{
    bool barkOpen = true;
    bool atmosphereOpen = true;
    bool farOpen;
    bool middleOpen;
    bool nearOpen;

    MaterialEditor materialEditor;
    MaterialProperty[] properties;

    public override void OnGUI(MaterialEditor editor, MaterialProperty[] props)
    {
        materialEditor = editor;
        properties = props;

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("Tree Scenery Designer", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Configure the appearance of the procedural tree and forest environment.",
            MessageType.Info);

        DrawBark();
        DrawAtmosphere();
        DrawLayer("Far Forest", ref farOpen, "_Far", "_FarMode", "_FarColor");
        DrawLayer("Middle Forest", ref middleOpen, "_Middle", "_MiddleMode", "_MidColor");
        DrawLayer("Near Forest", ref nearOpen, "_Near", "_NearMode", "_NearColor");
    }

    void DrawBark()
    {
        barkOpen = EditorGUILayout.BeginFoldoutHeaderGroup(barkOpen, "Bark");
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

    void DrawAtmosphere()
    {
        atmosphereOpen = EditorGUILayout.BeginFoldoutHeaderGroup(atmosphereOpen, "Atmosphere");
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

    void DrawLayer(string title, ref bool expanded, string textureProperty, string modeProperty, string colorProperty)
    {
        expanded = EditorGUILayout.BeginFoldoutHeaderGroup(expanded, title);
        if (expanded)
        {
            DrawTexture(textureProperty);
            DrawProperty(modeProperty);
            DrawProperty(colorProperty);

            if (IsFullColor(modeProperty))
            {
                EditorGUILayout.HelpBox(
                    "Use a seamless RGBA texture with a transparent background.",
                    MessageType.None);
            }
        }

        EditorGUILayout.EndFoldoutHeaderGroup();
        EditorGUILayout.Space(4);
    }

    bool IsFullColor(string propertyName)
    {
        var property = FindProperty(propertyName, properties, false);
        return property != null && property.floatValue > 0.5f;
    }

    void DrawProperty(string propertyName)
    {
        var property = FindProperty(propertyName, properties, false);
        if (property != null)
            materialEditor.ShaderProperty(property, property.displayName);
    }

    void DrawTexture(string propertyName)
    {
        var property = FindProperty(propertyName, properties, false);
        if (property != null)
            materialEditor.TexturePropertySingleLine(new GUIContent(property.displayName), property);
    }
}
