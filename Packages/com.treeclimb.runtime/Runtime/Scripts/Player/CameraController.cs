using UnityEngine;

namespace TreeClimb
{
    /// <summary>
    /// Smoothly follows the player vertically with dead-zone damping, keeps minimum world-space
    /// framing across portrait and landscape aspect ratios, supports fixed-step external driving
    /// for deterministic multi-speed simulations, and temporarily zooms for death cinematics.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CameraController : MonoBehaviour
    {
        public PlayerController player;
        [Min(0f)] public float lookAhead = 2f;
        [Min(0.01f)] public float smoothTime = 0.2f;
        [Min(0.01f)] public float downwardSmoothTime = 0.28f;
        [Min(0f)] public float verticalDeadZone = 0.6f;
        [Min(1f)] public float minimumHalfHeight = 7f;
        [Min(1f)] public float minimumHalfWidth = 5.5f;

        internal bool FixedFollowManagedExternally { get; set; }

        Camera viewCamera;
        Vector3 startingPosition;
        Vector3 focusStart;
        Vector3 focusEnd;
        float verticalVelocity;
        float cachedAspect = -1f;
        float cachedMinHeight = -1f;
        float cachedMinWidth = -1f;
        float originalSize;
        float closeSize;
        int lastFixedStepFrame = -1;
        bool capturedStart;
        bool focusing;

        void Awake()
        {
            viewCamera = GetComponent<Camera>();
        }

        void LateUpdate()
        {
            if (FixedFollowManagedExternally || lastFixedStepFrame == Time.frameCount)
            {
                return;
            }

            StepFollow(Time.deltaTime);
        }

        public void CaptureStart()
        {
            if (capturedStart)
            {
                return;
            }

            capturedStart = true;
            startingPosition = transform.position;
            viewCamera = GetComponent<Camera>();
        }

        public void ResetRun()
        {
            CaptureStart();
            EndDeathFocus();

            verticalVelocity = 0f;
            lastFixedStepFrame = -1;
            transform.position = startingPosition;

            SyncOrthoSize();
        }

        internal void BeginDeathFocus(Vector3 subject, float sizeFraction)
        {
            focusStart = transform.position;

            // Use the rendered side of the wrap boundary. Only the player wraps.
            focusEnd = focusStart + Vector3.ProjectOnPlane(subject - focusStart, transform.forward);

            originalSize = viewCamera.orthographicSize;
            closeSize = originalSize * Mathf.Clamp(sizeFraction, .15f, 1f);
            focusing = true;
        }

        internal void SetDeathFocus(float easedProgress)
        {
            transform.position = Vector3.Lerp(focusStart, focusEnd, easedProgress);
            viewCamera.orthographicSize = Mathf.Lerp(originalSize, closeSize, easedProgress);
        }

        internal void EndDeathFocus()
        {
            if (!focusing)
            {
                return;
            }

            focusing = false;
            transform.position = focusStart;
            viewCamera.orthographicSize = originalSize;

            SyncOrthoSize();
        }

        internal void StepFixedFollow(float deltaTime)
        {
            lastFixedStepFrame = Time.frameCount;
            StepFollow(deltaTime);
        }

        void SyncOrthoSize()
        {
            float aspect = viewCamera.aspect;

            bool framingChanged =
                !Mathf.Approximately(aspect, cachedAspect) ||
                !Mathf.Approximately(minimumHalfHeight, cachedMinHeight) ||
                !Mathf.Approximately(minimumHalfWidth, cachedMinWidth);

            if (framingChanged)
            {
                cachedAspect = aspect;
                cachedMinHeight = minimumHalfHeight;
                cachedMinWidth = minimumHalfWidth;

                float widthDrivenHalfHeight = minimumHalfWidth / Mathf.Max(0.01f, aspect);
                viewCamera.orthographicSize = Mathf.Max(minimumHalfHeight, widthDrivenHalfHeight);
            }
        }

        void StepFollow(float deltaTime)
        {
            if (focusing)
            {
                return;
            }

            using (ClimbProfilerMarkers.CameraUpdate.Auto())
            {
                SyncOrthoSize();

                if (!player.IsAlive || player.IsPaused)
                {
                    return;
                }


                // Compute dead-zone adjusted target height

                float currentY = transform.position.y;

                // Automated/batch runs read Rigidbody2D.position directly so interpolation lag
                // never creates frame-rate-dependent camera drift across 1x..8x timeScale.
                float playerY =
                    FixedFollowManagedExternally && player.Body != null
                        ? player.Body.position.y
                        : player.transform.position.y;

                float desiredY = playerY + lookAhead;
                float targetY = currentY;

                if (desiredY > currentY + verticalDeadZone)
                {
                    targetY = desiredY - verticalDeadZone;
                }
                else if (desiredY < currentY - verticalDeadZone)
                {
                    targetY = desiredY + verticalDeadZone;
                }


                // Smooth vertical camera movement

                float followTime = targetY < currentY ? downwardSmoothTime : smoothTime;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (player.DebugFlying)
                {
                    followTime = Mathf.Min(followTime, .05f);
                }
#endif

                float clampedDeltaTime = Mathf.Max(0.0001f, deltaTime);

                float nextY = Mathf.SmoothDamp(
                    currentY,
                    targetY,
                    ref verticalVelocity,
                    followTime,
                    float.PositiveInfinity,
                    clampedDeltaTime
                );

                transform.position = new Vector3(0f, nextY, -10f);
            }
        }
    }
}
