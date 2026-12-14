
using UnityEngine;

namespace TreeClimb
{
    public class MobileFrameRate : MonoBehaviour
    {
        [SerializeField]
        private int targetFPS = 60;

        internal void Apply()
        {
#if UNITY_ANDROID || UNITY_IOS
            Application.targetFrameRate = targetFPS;
#endif
        }
    }
}
