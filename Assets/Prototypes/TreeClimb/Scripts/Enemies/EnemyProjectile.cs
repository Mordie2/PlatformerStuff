using UnityEngine;

namespace TreeClimb
{
    /// <summary>
    /// Pooled kinematic projectile fired by PlatformEnemyShooter.
    /// Binds to its owner's PlatformEnemy.Generation token so projectiles automatically despawn
    /// if their shooter is stomped, disabled, or recycled.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
    public class EnemyProjectile : MonoBehaviour
    {
        public Vector2 Velocity { get; private set; }
        public float RemainingLifetime => remaining;
        public Rigidbody2D Body { get; private set; }
        public PlatformEnemy Owner => owner;
        public bool HasValidOwner => owner != null && owner.IsAlive && owner.Generation == ownerGeneration;
        PlatformEnemyShooter shooter;
        PlatformEnemy owner;
        PlatformGenerator generator;
        EnemyProjectilePool pool;
        int ownerGeneration;
        float remaining;
        bool initialized, spent;
        void Awake()
        {
            Body = GetComponent<Rigidbody2D>();
            Body.bodyType = RigidbodyType2D.Kinematic;
            Body.gravityScale = 0; Body.freezeRotation = true;
            Body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            GetComponent<BoxCollider2D>().isTrigger = true;
        }
        internal void AssignPool(EnemyProjectilePool ownerPool) => pool = ownerPool;
        public void Configure(PlatformEnemyShooter source, PlatformEnemy enemy, PlatformGenerator run, Vector2 velocity, float lifetime, float size)
        {
            shooter = source;
            owner = enemy;
            generator = run;
            Velocity = velocity;
            ownerGeneration = enemy != null ? enemy.Generation : 0;
            remaining = Mathf.Max(0.1f, lifetime);
            spent = false;
            initialized = true;
            transform.localScale = Vector3.one * Mathf.Max(0.05f, size);
            Body.linearVelocity = Vector2.zero;
            Body.position = transform.position;
            if (shooter != null) shooter.Track(this);
        }
        void FixedUpdate()
        {
            if (!initialized || spent) return;
            using (ClimbProfilerMarkers.ProjectileUpdate.Auto())
            {
                var manager = generator != null ? generator.gameManager : null;
                if (owner == null || !owner.IsAlive || owner.Generation != ownerGeneration ||
                    manager == null || manager.State != PlatformerRunState.Playing) { Despawn(); return; }
                if (manager.IsPaused || !generator.IsRunning) { Body.linearVelocity = Vector2.zero; return; }
                remaining -= Time.fixedDeltaTime;
                if (remaining <= 0f || OutsideUsefulArea(manager)) { Despawn(); return; }
                Vector2 travel = Velocity * Time.fixedDeltaTime;
                if (generator.FreezeIntercepts(Body.position, travel)) { Despawn(); return; }
                Body.MovePosition(Body.position + travel);
            }
        }
        bool OutsideUsefulArea(GameManager manager)
        {
            var camera = manager.viewCamera;
            if (camera == null) return true;
            const float margin = 2f;
            return Mathf.Abs(Body.position.x) > manager.player.horizontalLimit + margin ||
                Mathf.Abs(Body.position.y - camera.transform.position.y) > camera.orthographicSize + margin;
        }
        void OnTriggerEnter2D(Collider2D other)
        {
            if (!initialized || spent) return;
            var player = other.attachedRigidbody != null ? other.attachedRigidbody.GetComponent<PlayerController>() : other.GetComponent<PlayerController>();
            var manager = generator != null ? generator.gameManager : null;
            if (player == null || !player.IsAlive || !player.Body.simulated || player.IsPaused || manager == null || manager.IsPaused || manager.State != PlatformerRunState.Playing) return;
            player.CollectOverlappingDefences();
            if (spent) return;
            if (player.ProtectedFromEnemies || generator.FreezeIntercepts(Body.position, Vector2.zero)) { Despawn(); return; }
            // A simultaneous stomp of this shot's owner retains the shared enemy resolver's priority.
            bool ownerValid = owner != null && owner.Generation == ownerGeneration;
            if (ownerValid) owner.ResolvePlatformContact(player);
            if (spent || !ownerValid || !owner.IsAlive || !player.IsAlive) { Despawn(); return; }
            // GameOver captures the owner and impact before recycling this shot.
            manager.GameOver(ClimbDeathOrigin.Projectile, Body.position, owner, this);
        }
        public void Despawn()
        {
            if (spent) return;
            spent = true;
            initialized = false;
            if (shooter != null) shooter.Forget(this);
            shooter = null;
            owner = null;
            Body.linearVelocity = Vector2.zero;
            if (pool != null) pool.Release(this);
            else
            {
                gameObject.SetActive(false);
                Destroy(gameObject);
            }
        }
        void OnDestroy() { if (shooter != null) shooter.Forget(this); }
    }
}
