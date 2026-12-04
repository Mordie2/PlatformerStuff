using UnityEngine;

namespace TreeClimb
{
    [RequireComponent(typeof(BoxCollider2D), typeof(PlatformEffector2D))]
    public class PlatformerBreakablePlatform : MonoBehaviour
    {
        [Min(0f), Tooltip("Seconds the consumed platform remains visible after the successful bounce.")]
        public float breakDelay = 0.12f;
        public bool IsBreaking { get; private set; }
        float remaining;
        PlatformGenerator generator;
        SpriteRenderer visual;
        Sprite brokenSprite;
        void Awake() => generator = GetComponentInParent<PlatformGenerator>();

        internal void SetBrokenVisual(SpriteRenderer renderer, Sprite sprite)
        {
            visual = renderer;
            brokenSprite = sprite;
        }

        // Called only by PlayerController AFTER it has applied a valid top-contact bounce.
        // Enemy/seed triggers and underside crossings never call this method.
        public void OnPlayerBounce()
        {
            if (IsBreaking) return;
            IsBreaking = true;
            ClimbAudioEvents.RaiseBranchBreak(transform.position);
            remaining = Mathf.Max(0f, breakDelay);
            GetComponent<BoxCollider2D>().enabled = false;
            if (visual != null && brokenSprite != null) visual.sprite = brokenSprite;
            if (remaining <= 0f) Break();
        }
        void FixedUpdate()
        {
            if (!IsBreaking || (generator != null && !generator.IsRunning)) return;
            remaining -= Time.fixedDeltaTime;
            if (remaining <= 0f) Break();
        }
        void Break()
        {
            gameObject.SetActive(false);
            Destroy(gameObject); // Attached enemies and seeds share this lifetime.
        }
    }
}
