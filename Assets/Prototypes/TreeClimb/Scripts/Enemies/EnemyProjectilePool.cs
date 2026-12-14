using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    /// <summary>
    /// Bounded stack pool for EnemyProjectile instances (default capacity 24).
    /// Excess projectiles returned past capacity are destroyed rather than growing unboundedly.
    /// </summary>
    public sealed class EnemyProjectilePool
    {
        public const int DefaultMaxCapacity = 24;
        readonly Stack<EnemyProjectile> inactive;
        readonly List<EnemyProjectile> activeList;
        readonly int maxCapacity;
        Transform poolRoot;

        public int Capacity => maxCapacity;
        public int CreatedCount { get; private set; }
        public int ReusedCount { get; private set; }
        public int PoolMisses { get; private set; }
        public int ActiveCount { get; private set; }
        public int PeakActiveCount { get; private set; }
        public int InactiveCount => inactive.Count;
        public IReadOnlyList<EnemyProjectile> ActiveProjectiles => activeList;

        public EnemyProjectilePool(int capacity = DefaultMaxCapacity)
        {
            maxCapacity = Mathf.Max(4, capacity);
            inactive = new Stack<EnemyProjectile>(maxCapacity);
            activeList = new List<EnemyProjectile>(maxCapacity);
        }

        public EnemyProjectile Acquire(EnemyProjectile prefab, Vector3 position, Transform parent)
        {
            if (prefab == null) return null;
            if (poolRoot == null) poolRoot = parent;

            EnemyProjectile instance = null;
            while (inactive.Count > 0 && instance == null)
                instance = inactive.Pop();

            if (instance != null)
            {
                ReusedCount++;
                Transform projectileTransform = instance.transform;
                if (projectileTransform.parent != parent) projectileTransform.SetParent(parent, false);
                projectileTransform.SetPositionAndRotation(position, Quaternion.identity);
                instance.gameObject.SetActive(true);
            }
            else
            {
                PoolMisses++;
                CreatedCount++;
                instance = Object.Instantiate(prefab, position, Quaternion.identity, parent);
                instance.AssignPool(this);
            }

            activeList.Add(instance);
            ActiveCount++;
            if (ActiveCount > PeakActiveCount) PeakActiveCount = ActiveCount;
            return instance;
        }

        internal void Release(EnemyProjectile projectile)
        {
            if (projectile == null) return;
            activeList.Remove(projectile);
            ActiveCount = Mathf.Max(0, ActiveCount - 1);
            projectile.gameObject.SetActive(false);

            if (inactive.Count < maxCapacity)
            {
                if (poolRoot != null && projectile.transform.parent != poolRoot)
                    projectile.transform.SetParent(poolRoot, false);
                inactive.Push(projectile);
            }
            else
            {
                Object.Destroy(projectile.gameObject);
            }
        }

        public void ClearAll()
        {
            activeList.Clear();
            while (inactive.Count > 0)
            {
                var item = inactive.Pop();
                if (item != null) Object.Destroy(item.gameObject);
            }
            ActiveCount = 0;
        }

        public void ResetStats()
        {
            CreatedCount = 0;
            ReusedCount = 0;
            PoolMisses = 0;
            ActiveCount = 0;
            PeakActiveCount = 0;
        }
    }
}
