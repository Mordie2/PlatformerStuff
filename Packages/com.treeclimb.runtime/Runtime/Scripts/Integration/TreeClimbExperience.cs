using UnityEngine;

namespace TreeClimb
{
    [CreateAssetMenu(menuName = "Tree Climb/Experience")]
    public sealed class TreeClimbExperience : ScriptableObject
    {
        public string experienceId;
        public string displayTitle;
        public GameplayProfile gameplayProfile;
        public SceneryProfile sceneryProfile;
        public ClimbAudioProfile audioProfile;
        public bool overrideWind;
        public float windStrength;
        public bool overrideControls;
        public PlatformerControlMode controlMode;
    }
}
