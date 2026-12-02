using UnityEngine;

namespace TreeClimb
{
    public enum ClimbPowerup { Spring, Freeze, Rocket }

    [RequireComponent(typeof(BoxCollider2D))]
    public class LeafPowerup : MonoBehaviour
    {
        public ClimbPowerup Kind { get; private set; }
        PlatformGenerator generator;
        Sprite sprite;
        BoxCollider2D shape;
        bool spent;

        internal void Configure(ClimbPowerup kind, PlatformGenerator source, Sprite artwork)
        {
            Kind = kind;
            generator = source;
            sprite = artwork;
            shape = GetComponent<BoxCollider2D>();
            shape.isTrigger = true;
        }

        void OnTriggerEnter2D(Collider2D other) => TryCollect(other);
        void OnTriggerStay2D(Collider2D other) => TryCollect(other);
        internal void TryCollectDefence(Collider2D playerShape)
        {
            if (generator != null && Kind != ClimbPowerup.Spring) TryCollect(playerShape);
        }
        // A low jump can crest inside the artwork. A real landing on the pad's base still fires it.
        internal bool TryLandOnBase(PlayerController player)
        {
            if (spent || generator == null || Kind != ClimbPowerup.Spring || !generator.IsRunning) return false;
            Bounds feet = player.GetComponent<BoxCollider2D>().bounds;
            if (feet.max.x <= shape.bounds.min.x || feet.min.x >= shape.bounds.max.x) return false;
            player.BounceFromSpring();
            Consume();
            return true;
        }
        void TryCollect(Collider2D other)
        {
            var player = other.attachedRigidbody != null ? other.attachedRigidbody.GetComponent<PlayerController>() : null;
            if (spent || player == null || !player.IsAlive || player.IsPaused) return;
            if (generator == null) player.CollectBoost(); // Existing standalone leaf pickups.
            else
            {
                if (!generator.IsRunning || player != generator.player) return;
                switch (Kind)
                {
                    case ClimbPowerup.Spring:
                        // Springs are generated on stationary supports. Passing up through one leaves it armed.
                        if (player.IsFlying || !player.CrossesTop(shape.bounds, Vector2.zero)) return;
                        player.BounceFromSpring();
                        break;
                    case ClimbPowerup.Rocket:
                        player.StartRocket(sprite, generator);
                        break;
                    case ClimbPowerup.Freeze:
                        generator.ActivateFreeze(sprite);
                        break;
                }
            }
            Consume();
        }
        void Consume()
        {
            spent = true;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
