
using UnityEngine;

namespace TreeClimb
{
    public class MobileFrameRate : MonoBehaviour
    {
        [SerializeField]
        private int targetFPS = 60;

        private void Awake()
        {
#if UNITY_ANDROID || UNITY_IOS
            Application.targetFrameRate = targetFPS;
#endif
        }
    }
}
