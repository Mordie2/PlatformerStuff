using UnityEngine;

namespace TreeClimb
{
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
        float velocity;
        Camera viewCamera;
        float cachedAspect = -1f, cachedMinHeight = -1f, cachedMinWidth = -1f;

        Vector3 startingPosition;
        bool capturedStart;
        bool focusing;
        Vector3 focusStart, focusEnd;
        float originalSize, closeSize;
        int lastFixedStepFrame = -1;
        internal bool FixedFollowManagedExternally { get; set; }
        public void CaptureStart()
        {
            if (capturedStart) return;
            capturedStart = true;
            startingPosition = transform.position;
            viewCamera = GetComponent<Camera>();
        }
        public void ResetRun()
        {
            CaptureStart();
            EndDeathFocus();
            velocity = 0f;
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
            if (!focusing) return;
            focusing = false;
            transform.position = focusStart;
            viewCamera.orthographicSize = originalSize;
            SyncOrthoSize();
        }

        void Awake()
        {
            viewCamera = GetComponent<Camera>();
        }

        void SyncOrthoSize()
        {
            float aspect = viewCamera.aspect;
            if (!Mathf.Approximately(aspect, cachedAspect) ||
                !Mathf.Approximately(minimumHalfHeight, cachedMinHeight) ||
                !Mathf.Approximately(minimumHalfWidth, cachedMinWidth))
            {
                cachedAspect = aspect;
                cachedMinHeight = minimumHalfHeight;
                cachedMinWidth = minimumHalfWidth;
                viewCamera.orthographicSize = Mathf.Max(minimumHalfHeight, minimumHalfWidth / Mathf.Max(0.01f, aspect));
            }
        }

        internal void StepFixedFollow(float dt)
        {
            lastFixedStepFrame = Time.frameCount;
            StepFollow(dt);
        }

        void LateUpdate()
        {
            if (FixedFollowManagedExternally || lastFixedStepFrame == Time.frameCount) return;
            StepFollow(Time.deltaTime);
        }

        void StepFollow(float dt)
        {
            if (focusing) return;
            using (ClimbProfilerMarkers.CameraUpdate.Auto())
            {
                SyncOrthoSize();
                if (!player.IsAlive || player.IsPaused) return;
                float currentY = transform.position.y;
                float playerY = FixedFollowManagedExternally && player.Body != null
                    ? player.Body.position.y
                    : player.transform.position.y;
                float desiredY = playerY + lookAhead;
                float targetY = currentY;
                if (desiredY > currentY + verticalDeadZone) targetY = desiredY - verticalDeadZone;
                else if (desiredY < currentY - verticalDeadZone) targetY = desiredY + verticalDeadZone;
                float followTime = targetY < currentY ? downwardSmoothTime : smoothTime;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (player.DebugFlying) followTime = Mathf.Min(followTime, .05f);
#endif
                float y = Mathf.SmoothDamp(currentY, targetY, ref velocity, followTime, float.PositiveInfinity, Mathf.Max(0.0001f, dt));
                transform.position = new Vector3(0f, y, -10f);
            }
        }
    }
}
