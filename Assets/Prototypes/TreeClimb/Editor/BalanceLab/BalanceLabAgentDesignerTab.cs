using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TreeClimb.Editor
{
    public sealed class BalanceLabAgentDesignerTab
    {
        int selectedIndex;
        int compareIndex = 1;
        ClimbAgentProfile editingTarget;
        SerializedObject serializedProfile;
        string renameBuffer = string.Empty;
        Vector2 scroll;

        public void Draw(ClimbBalanceLabWindow window)
        {
            EditorGUILayout.LabelField("Agent Profile Designer", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Agent profiles simulate configurable steering/perception/risk presets. They are approximations for playtesting and do not represent scientifically validated human behavior.", MessageType.None);

            var profiles = window.AgentProfiles;
            if (profiles.Count == 0)
            {
                if (GUILayout.Button("Create Default Agent Profiles"))
                {
                    ClimbAgentProfileAssets.EnsureDefaultAssets(false);
                    window.RefreshAssets();
                }
                return;
            }

            selectedIndex = Mathf.Clamp(selectedIndex, 0, profiles.Count - 1);
            var selected = profiles[selectedIndex];
            if (editingTarget != selected)
            {
                editingTarget = selected;
                serializedProfile = selected != null ? new SerializedObject(selected) : null;
                renameBuffer = selected != null ? selected.name : string.Empty;
            }

            // Selection & asset actions
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            string[] names = new string[profiles.Count];
            for (int i = 0; i < profiles.Count; i++) names[i] = $"{profiles[i].displayName} ({profiles[i].perceptionMode})";
            int nextSel = EditorGUILayout.Popup("Active Profile", selectedIndex, names);
            if (nextSel != selectedIndex)
            {
                selectedIndex = nextSel;
                editingTarget = null;
                return;
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("New Profile")) CreateProfile(window, AgentPresetKind.Expert, "CustomAgent");
            if (GUILayout.Button("Duplicate")) DuplicateProfile(window, selected);
            if (GUILayout.Button("Reset to Preset"))
            {
                Undo.RecordObject(selected, "Reset Agent Profile to Preset");
                selected.ApplyPreset(selected.presetKind);
                EditorUtility.SetDirty(selected);
                serializedProfile?.Update();
            }
            if (GUILayout.Button("Save Asset"))
            {
                EditorUtility.SetDirty(selected);
                AssetDatabase.SaveAssets();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            renameBuffer = EditorGUILayout.TextField("Asset Name", renameBuffer);
            if (GUILayout.Button("Rename", GUILayout.Width(80)) && !string.IsNullOrWhiteSpace(renameBuffer))
            {
                string path = AssetDatabase.GetAssetPath(selected);
                AssetDatabase.RenameAsset(path, renameBuffer.Trim());
                AssetDatabase.SaveAssets();
                window.RefreshAssets();
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();

            if (serializedProfile == null) return;
            serializedProfile.Update();

            scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.Height(280));
            EditorGUI.BeginChangeCheck();
            var prop = serializedProfile.GetIterator();
            bool enterChildren = true;
            while (prop.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (prop.name == "m_Script") continue;
                EditorGUILayout.PropertyField(prop, true);
            }
            if (EditorGUI.EndChangeCheck())
            {
                serializedProfile.ApplyModifiedProperties();
                EditorUtility.SetDirty(selected);
                if (Application.isPlaying && window.Runner != null && window.Runner.Agent != null &&
                    window.Runner.Agent.Profile == selected)
                {
                    window.Runner.Agent.NotifyDynamicProfileEdit();
                }
            }
            EditorGUILayout.EndScrollView();

            // Side-by-side comparison table
            EditorGUILayout.Space(4);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Side-by-Side Comparison", EditorStyles.boldLabel);
            compareIndex = EditorGUILayout.Popup("Compare With", Mathf.Clamp(compareIndex, 0, profiles.Count - 1), names);
            var other = profiles[Mathf.Clamp(compareIndex, 0, profiles.Count - 1)];
            if (other != null)
            {
                DrawCompareRow("Perception Mode", selected.perceptionMode.ToString(), other.perceptionMode.ToString());
                DrawCompareRow("Reaction Delay", selected.reactionDelay.ToString("F2") + "s", other.reactionDelay.ToString("F2") + "s");
                DrawCompareRow("Steering Accuracy", selected.steeringAccuracy.ToString("F2"), other.steeringAccuracy.ToString("F2"));
                DrawCompareRow("Steering Noise", selected.steeringNoise.ToString("F2"), other.steeringNoise.ToString("F2"));
                DrawCompareRow("Moving Pred Acc", selected.movingPredictionAccuracy.ToString("F2"), other.movingPredictionAccuracy.ToString("F2"));
                DrawCompareRow("Wrap Awareness", selected.wrapAwareness.ToString("F2"), other.wrapAwareness.ToString("F2"));
                DrawCompareRow("Hazard Avoidance Wt", selected.hazardAvoidanceWeight.ToString("F2"), other.hazardAvoidanceWeight.ToString("F2"));
                DrawCompareRow("Planning Horizon", selected.planningHorizon.ToString(), other.planningHorizon.ToString());
            }
            EditorGUILayout.EndVertical();
        }

        static void DrawCompareRow(string label, string a, string b)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(label, EditorStyles.miniLabel, GUILayout.Width(145));
            EditorGUILayout.LabelField(a, EditorStyles.miniLabel, GUILayout.Width(120));
            EditorGUILayout.LabelField(b, EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();
        }

        void CreateProfile(ClimbBalanceLabWindow window, AgentPresetKind kind, string baseName)
        {
            ClimbAgentProfileAssets.EnsureDefaultAssets(false);
            var asset = ScriptableObject.CreateInstance<ClimbAgentProfile>();
            asset.ApplyPreset(kind);
            asset.displayName = baseName;
            string path = AssetDatabase.GenerateUniqueAssetPath($"{ClimbAgentProfileAssets.AgentFolder}/{baseName}.asset");
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            window.RefreshAssets();
        }

        void DuplicateProfile(ClimbBalanceLabWindow window, ClimbAgentProfile source)
        {
            if (source == null) return;
            string srcPath = AssetDatabase.GetAssetPath(source);
            string dstPath = AssetDatabase.GenerateUniqueAssetPath(srcPath);
            AssetDatabase.CopyAsset(srcPath, dstPath);
            AssetDatabase.SaveAssets();
            window.RefreshAssets();
        }
    }
}
