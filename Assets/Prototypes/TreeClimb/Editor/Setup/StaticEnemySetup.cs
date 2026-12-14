using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TreeClimb.Editor
{
    public static class StaticEnemySetup
    {
        const string PrefabPath = "Packages/com.treeclimb.runtime/Runtime/Prefabs/Enemies/StaticEnemy.prefab";
        [MenuItem("Tree Climb/Setup & Migration/Set Up Enemy Prefabs", false, 250)]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) return;
            if (!Application.isBatchMode && !EditorUtility.DisplayDialog(
                "Set Up Enemy Prefabs",
                "Creates missing enemy/projectile prefabs under Prefabs/Enemies/, assigns any null enemy references on PlatformGenerator, and saves the TreeClimb scene.\n\nExisting prefabs are preserved. Continue?",
                "Continue", "Cancel"))
                return;
            if (EditorSceneManager.GetActiveScene().path != PrototypeSetup.ScenePath) PrototypeSetup.CreateOrOpen();
            var generator = Object.FindFirstObjectByType<PlatformGenerator>();
            var prefabRoot = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var prefab = prefabRoot != null ? prefabRoot.GetComponent<PlatformEnemy>() : null;
            if (prefab == null)
            {
                var obstacle = new GameObject("Static enemy", typeof(SpriteRenderer), typeof(BoxCollider2D), typeof(PlatformEnemy));
                obstacle.transform.localScale = new Vector3(0.45f, 0.35f, 1f);
                var renderer = obstacle.GetComponent<SpriteRenderer>();
                var branchRenderer = generator.platformPrefab.GetComponentInChildren<SpriteRenderer>();
                renderer.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Packages/com.treeclimb.runtime/Runtime/Art/Shared/Square.png");
                renderer.sharedMaterial = branchRenderer.sharedMaterial;
                renderer.color = new Color(0.9f, 0.25f, 0.3f);
                renderer.sortingOrder = 1;
                obstacle.GetComponent<BoxCollider2D>().isTrigger = true;
                obstacle.GetComponent<BoxCollider2D>().size = Vector2.one;
                var saved = PrefabUtility.SaveAsPrefabAsset(obstacle, PrefabPath);
                Object.DestroyImmediate(obstacle);
                prefab = saved.GetComponent<PlatformEnemy>();
            }
            if (generator.staticEnemyPrefab == null)
            {
                generator.staticEnemyPrefab = prefab;
                // Replace the old large velocity-reset hit with modest static impulses.
                generator.horizontalKnockback = 2f;
                generator.verticalKnockback = 1.5f;
                generator.enemyKnockbackCooldown = 0.8f;
            }
            const string movingPath = "Packages/com.treeclimb.runtime/Runtime/Prefabs/Enemies/MovingEnemy.prefab";
            var movingRoot = AssetDatabase.LoadAssetAtPath<GameObject>(movingPath);
            if (movingRoot == null)
            {
                var moving = (GameObject)PrefabUtility.InstantiatePrefab(prefab.gameObject);
                moving.GetComponent<PlatformEnemy>().enemyType = PlatformEnemyType.Moving;
                moving.GetComponent<SpriteRenderer>().color = new Color(0.65f, 0.25f, 0.9f);
                movingRoot = PrefabUtility.SaveAsPrefabAsset(moving, movingPath);
                Object.DestroyImmediate(moving);
            }
            if (generator.movingEnemyPrefab == null) generator.movingEnemyPrefab = movingRoot.GetComponent<PlatformEnemy>();
            const string projectilePath = "Packages/com.treeclimb.runtime/Runtime/Prefabs/Enemies/EnemyProjectile.prefab";
            var projectileRoot = AssetDatabase.LoadAssetAtPath<GameObject>(projectilePath);
            if (projectileRoot == null)
            {
                var projectile = new GameObject("Enemy projectile", typeof(SpriteRenderer), typeof(BoxCollider2D), typeof(Rigidbody2D), typeof(EnemyProjectile));
                projectile.transform.localScale = Vector3.one * 0.18f;
                var renderer = projectile.GetComponent<SpriteRenderer>();
                renderer.sprite = prefab.GetComponent<SpriteRenderer>().sprite;
                renderer.sharedMaterial = prefab.GetComponent<SpriteRenderer>().sharedMaterial;
                renderer.color = new Color(0.1f, 1f, 1f); renderer.sortingOrder = 2;
                projectile.GetComponent<BoxCollider2D>().size = Vector2.one;
                projectile.GetComponent<BoxCollider2D>().isTrigger = true;
                var body = projectile.GetComponent<Rigidbody2D>(); body.bodyType = RigidbodyType2D.Kinematic; body.gravityScale = 0; body.freezeRotation = true;
                body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
                projectileRoot = PrefabUtility.SaveAsPrefabAsset(projectile, projectilePath);
                Object.DestroyImmediate(projectile);
            }
            const string shootingPath = "Packages/com.treeclimb.runtime/Runtime/Prefabs/Enemies/ShootingEnemy.prefab";
            var shootingRoot = AssetDatabase.LoadAssetAtPath<GameObject>(shootingPath);
            if (shootingRoot == null)
            {
                var shooting = (GameObject)PrefabUtility.InstantiatePrefab(prefab.gameObject);
                var shared = shooting.GetComponent<PlatformEnemy>();
                shared.enemyType = PlatformEnemyType.Shooting; shared.killScoreReward = 100;
                shooting.GetComponent<SpriteRenderer>().color = new Color(1f, 0.5f, 0.05f);
                var shooter = shooting.AddComponent<PlatformEnemyShooter>(); shooter.projectilePrefab = projectileRoot.GetComponent<EnemyProjectile>();
                shootingRoot = PrefabUtility.SaveAsPrefabAsset(shooting, shootingPath);
                Object.DestroyImmediate(shooting);
            }
            if (generator.shootingEnemyPrefab == null)
            {
                generator.shootingEnemyPrefab = shootingRoot.GetComponent<PlatformEnemy>();
                // Migrate only the previous weak defaults, preserving intentional custom/zero values.
                if (Mathf.Approximately(generator.horizontalKnockback, 2f)) generator.horizontalKnockback = 6f;
                if (Mathf.Approximately(generator.verticalKnockback, 1.5f)) generator.verticalKnockback = 4f;
                if (Mathf.Approximately(prefab.horizontalKnockback, 2f)) prefab.horizontalKnockback = 6f;
                if (Mathf.Approximately(prefab.verticalKnockback, 1.5f)) prefab.verticalKnockback = 4f;
                EditorUtility.SetDirty(prefab);
            }
            if (generator.enemyProjectilePrefab == null) generator.enemyProjectilePrefab = projectileRoot.GetComponent<EnemyProjectile>();
            EditorUtility.SetDirty(generator);
            EditorSceneManager.MarkSceneDirty(generator.gameObject.scene);
            EditorSceneManager.SaveScene(generator.gameObject.scene);
            AssetDatabase.SaveAssets();
            Debug.Log("Enemy prefabs assigned. Existing static tuning and platform generation settings preserved.");
        }
    }
}
