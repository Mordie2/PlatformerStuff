using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TreeClimb.Editor
{
    [CustomEditor(typeof(ClimbAudioProfile))]
    sealed class AudioProfileInspector : UnityEditor.Editor
    {
        void OnEnable()
        {
            var profile = (ClimbAudioProfile)target;
            if (profile == null || profile.audioMixer != null ||
                !AssetDatabase.GetAssetPath(profile).StartsWith("Assets/"))
            {
                return;
            }

            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(
                "Packages/com.treeclimb.runtime/Runtime/Audio/Mixers/TreeClimbAudioMixer.mixer");
            if (mixer != null)
            {
                Undo.RecordObject(profile, "Assign TreeClimb mixer");
                profile.audioMixer = mixer;
                EditorUtility.SetDirty(profile);
            }
        }

        public override void OnInspectorGUI() => DrawDefaultInspector();
    }

    [CustomEditor(typeof(TreeClimbExperience))]
    sealed class ExperienceInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var experience = (TreeClimbExperience)target;
            if (!experience.gameplayProfile || !experience.sceneryProfile || !experience.audioProfile)
            {
                EditorGUILayout.HelpBox("Empty profiles use the corresponding scene defaults.", MessageType.Info);
            }
            if (experience.gameplayProfile && experience.gameplayProfile.rewards.practice)
            {
                EditorGUILayout.HelpBox("Practice runs award no XP or collectibles.", MessageType.Warning);
            }
        }
    }
}
