using UnityEngine;

namespace TreeClimb
{
    [DefaultExecutionOrder(-200), RequireComponent(typeof(AudioListener))]
    public sealed class PlatformerAudioListenerScope : MonoBehaviour
    {
        void Awake()
        {
            var local = GetComponent<AudioListener>();
            foreach (var other in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
            {
                if (other != local && other.isActiveAndEnabled)
                {
                    local.enabled = false;
                    break;
                }
            }
        }
    }
}
