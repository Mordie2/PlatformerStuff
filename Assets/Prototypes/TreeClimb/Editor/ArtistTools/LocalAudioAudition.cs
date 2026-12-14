using UnityEditor;
using UnityEngine;

namespace TreeClimb.Editor
{
    internal static class LocalAudioAudition
    {
        [MenuItem("Tree Climb/Audio/Audition AgentSoundDesign in Play Mode", true)]
        static bool CanAudition() => EditorApplication.isPlaying && ClimbAudioController.ActiveInstance != null;

        [MenuItem("Tree Climb/Audio/Audition AgentSoundDesign in Play Mode")]
        static void Audition()
        {
            var profile = AssetDatabase.LoadAssetAtPath<ClimbAudioProfile>(ClimbAgentAudioProfileBuilder.AgentProfilePath);
            if (profile == null)
            {
                Debug.LogError("Local audition profile is missing.");
                return;
            }
            ClimbAudioController.ActiveInstance.ApplyProfile(profile);
        }
    }
}
