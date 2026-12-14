using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    /// <summary>
    /// Drives periodic aimed shots for shooting enemies (Wasps) using pooled EnemyProjectiles.
    /// Executes at order -30 (after PlatformEnemy) and remains silent while the player is below
    /// SkyEntryY so lookahead shooters cannot fire into the forest or canopy biomes.
    /// </summary>
    [DefaultExecutionOrder(-30), DisallowMultipleComponent, RequireComponent(typeof(PlatformEnemy))]
    public class PlatformEnemyShooter : MonoBehaviour
    {
        public EnemyProjectile projectilePrefab;
        [Min(0.1f), Tooltip("Seconds of eligible visible play between shots. Pauses without resetting or catch-up bursts.")]
        public float fireInterval = 5f;
        [Min(0f)] public float anticipation = 0.65f;
        [Min(0.1f)] public float projectileSpeed = 3f;
        [Min(0.1f)] public float projectileLifetime = 6f;
        [Min(0.05f), Tooltip("Projectile square width/height in world units.")]
        public float projectileSize = 0.18f;
        [Min(0f), Tooltip("Maximum world distance to the player; both shooter and player must also be on screen.")]
        public float maximumShootingDistance = 7f;
        public float TimeUntilNextShot => remaining;
        public int ShotsFired { get; private set; }
        public int ActiveProjectileCount => projectiles.Count;
        readonly HashSet<EnemyProjectile> projectiles = new HashSet<EnemyProjectile>();
        readonly List<EnemyProjectile> clearScratch = new List<EnemyProjectile>(8);
        PlatformEnemy enemy;
        PlatformGenerator generator;
        float remaining;
        bool initialized, stopped, anticipationRaised;

        void Awake() => enemy = GetComponent<PlatformEnemy>();
        void Start() { if (!initialized) Initialize(); }
        void Initialize()
        {
            if (enemy == null)
                enemy = GetComponent<PlatformEnemy>();

            generator = GetComponentInParent<PlatformGenerator>();

            remaining = Mathf.Max(0.1f, anticipation);
            anticipationRaised = false;

            initialized = true;
        }
        public void Configure(EnemyProjectile prefab, float interval, float speed, float lifetime, float size, float distance)
        {
            projectilePrefab = prefab;
            fireInterval = Mathf.Max(0.1f, interval);
            projectileSpeed = Mathf.Max(0.1f, speed);
            projectileLifetime = Mathf.Max(0.1f, lifetime);
            projectileSize = Mathf.Max(0.05f, size);
            maximumShootingDistance = Mathf.Max(0f, distance);
            stopped = false;
            ShotsFired = 0;
            Initialize();
        }
        void FixedUpdate()
        {
            if (!initialized)
            {
                Initialize();
            }

            bool shooterInactive =
                stopped ||
                !enemy.IsAlive ||
                enemy.IsFrozen ||
                enemy.Type != PlatformEnemyType.Shooting ||
                generator == null ||
                !generator.IsRunning;

            if (shooterInactive)
            {
                return;
            }

            GameManager manager = generator.gameManager;

            if (manager == null || manager.State != PlatformerRunState.Playing || manager.IsPaused)
            {
                return;
            }

            PlayerController target = manager.player;

            if (target == null || !target.IsAlive || !target.gameObject.activeInHierarchy || projectilePrefab == null)
            {
                return;
            }


            // Enforce Sky-biome silence while player is below SkyEntryY

            if (!generator.AllowDiagnosticShooterOverride)
            {
                ClimbBiomeSnapshot biome = generator.CurrentBiomeSnapshot;

                bool playerBelowSky =
                    biome.requireSkyForShooters &&
                    target.Body != null &&
                    target.Body.position.y < biome.skyEntryY;

                if (playerBelowSky)
                {
                    enemy.SetShotWarning(false);
                    return;
                }
            }


            // Verify shooting range and mutual screen visibility

            Vector2 origin = enemy.CurrentPhysicsBounds.center;
            Vector2 aim = target.Body.position - origin;
            float maxDistanceSqr = maximumShootingDistance * maximumShootingDistance;

            bool cannotTargetPlayer =
                aim.sqrMagnitude < 0.0001f ||
                aim.sqrMagnitude > maxDistanceSqr ||
                !Visible(manager.viewCamera, origin) ||
                !Visible(manager.viewCamera, target.Body.position);

            if (cannotTargetPlayer)
            {
                enemy.SetShotWarning(false);
                return;
            }


            // Advance shot countdown and telegraph anticipation

            remaining -= Time.fixedDeltaTime;

            ClimbFeedback feedback = target.Feedback;

            bool shouldPulse = feedback != null && feedback.Active && feedback.pulseShooters;
            float pulse = shouldPulse
                ? Mathf.PingPong((anticipation - remaining) * 7f, 1f)
                : 0f;

            bool isWarning = remaining > 0f && remaining <= anticipation;
            enemy.SetShotWarning(isWarning, pulse);

            if (isWarning && !anticipationRaised)
            {
                anticipationRaised = true;
                ClimbAudioEvents.RaiseEnemyAnticipation(origin);
            }

            if (remaining > 0f)
            {
                return;
            }


            // Fire pooled projectile toward player

            anticipationRaised = false;
            remaining = Mathf.Max(0.1f, fireInterval);

            Vector2 direction = aim.normalized;

            float muzzleOffset = Mathf.Min(
                enemy.CurrentPhysicsBounds.extents.magnitude + projectileSize * 0.5f + 0.025f,
                aim.magnitude * 0.5f
            );

            Vector3 spawnPosition = origin + direction * muzzleOffset;
            EnemyProjectile projectile = generator.AcquireProjectile(projectilePrefab, spawnPosition);

            projectile.Configure(
                this,
                enemy,
                generator,
                direction * projectileSpeed,
                projectileLifetime,
                projectileSize
            );

            ClimbAudioEvents.RaiseProjectileFired(projectile.transform.position);
            feedback?.Fire(projectile.transform.position);
            ShotsFired++;
        }
        static bool Visible(Camera camera, Vector3 point)
        {
            if (camera == null) return false;
            Vector3 viewport = camera.WorldToViewportPoint(point);
            return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f;
        }
        internal void Track(EnemyProjectile projectile) => projectiles.Add(projectile);
        internal void CancelPendingShot() { remaining = Mathf.Max(0.1f, fireInterval); anticipationRaised = false; }
        internal void Forget(EnemyProjectile projectile) => projectiles.Remove(projectile);
        public void StopAttacking() { stopped = true; ClearProjectiles(); }
        void ClearProjectiles()
        {
            if (projectiles.Count == 0) return;
            clearScratch.Clear();
            foreach (var projectile in projectiles) clearScratch.Add(projectile);
            for (int i = 0; i < clearScratch.Count; i++)
                if (clearScratch[i] != null) clearScratch[i].Despawn();
            clearScratch.Clear();
            projectiles.Clear();
        }
        void OnDisable() => ClearProjectiles();
    }
}
