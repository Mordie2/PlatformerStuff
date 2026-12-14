using UnityEngine;

namespace TreeClimb
{
    public sealed class TreeClimbGlobalStateScope : MonoBehaviour
    {
        bool active, portrait, frameRate;
        bool up, down, left, right;
        ScreenOrientation orientation;
        int previousRate;
        ClimbQualityLevel? quality;
        bool persist;

        internal void Enter(TreeClimbLaunchRequest request)
        {
            portrait = request.LockPortraitOrientation;
            frameRate = request.ManageFrameRate;
            quality = request.QualityOverride;
            persist = request.PersistQualityPreference;
            Capture();
        }

        void OnEnable()
        {
            if (!active && configured)
            {
                Capture();
            }
        }

        bool configured;
        void Capture()
        {
            configured = active = true;
            if (portrait)
            {
                orientation = Screen.orientation;
                up = Screen.autorotateToPortrait;
                down = Screen.autorotateToPortraitUpsideDown;
                left = Screen.autorotateToLandscapeLeft;
                right = Screen.autorotateToLandscapeRight;
                Screen.orientation = ScreenOrientation.Portrait;
            }

            if (frameRate)
            {
                previousRate = Application.targetFrameRate;
                GetComponent<MobileFrameRate>()?.Apply();
            }

            ClimbQualitySettings.ManageFrameRate = frameRate;
            ClimbQualitySettings.PersistPreference = persist;
            ClimbQualitySettings.EnsureInitialized();
            if (quality.HasValue)
            {
                ClimbQualitySettings.SetLevel(quality.Value, persist);
            }
            ClimbQualitySettings.ApplyActivePipelineSettings();
        }

        void OnDisable() => Restore();
        void OnDestroy() => Restore();

        void Restore()
        {
            if (!active)
            {
                return;
            }

            active = false;
            ClimbQualitySettings.EndScope();
            if (frameRate)
            {
                Application.targetFrameRate = previousRate;
            }
            if (portrait)
            {
                Screen.autorotateToPortrait = up;
                Screen.autorotateToPortraitUpsideDown = down;
                Screen.autorotateToLandscapeLeft = left;
                Screen.autorotateToLandscapeRight = right;
                Screen.orientation = orientation;
            }
        }
    }
}
