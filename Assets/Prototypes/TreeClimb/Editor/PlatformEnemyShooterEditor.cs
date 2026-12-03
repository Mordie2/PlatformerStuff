
using UnityEditor;
using UnityEngine;

namespace TreeClimb.Editor
{
    [CustomEditor(typeof(PlatformEnemyShooter))]
    public class PlatformEnemyShooterEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var shooter = (PlatformEnemyShooter)target;

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField(
                "Runtime Diagnostics",
                EditorStyles.boldLabel
            );

            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox(
                    "Enter Play Mode to inspect shooting behaviour.",
                    MessageType.Info
                );

                return;
            }

            var enemy = shooter.GetComponent<PlatformEnemy>();
            var generator =
                shooter.GetComponentInParent<PlatformGenerator>();

            var manager = generator != null
                ? generator.gameManager
                : null;

            EditorGUILayout.LabelField(
                "Time Until Shot",
                shooter.TimeUntilNextShot.ToString("F2") + " s"
            );

            EditorGUILayout.LabelField(
                "Shots Fired",
                shooter.ShotsFired.ToString()
            );

            EditorGUILayout.LabelField(
                "Active Projectiles",
                shooter.ActiveProjectileCount.ToString()
            );

            EditorGUILayout.LabelField(
                "Enemy Alive",
                enemy != null && enemy.IsAlive ? "Yes" : "No"
            );

            EditorGUILayout.LabelField(
                "Enemy Frozen",
                enemy != null && enemy.IsFrozen ? "Yes" : "No"
            );

            EditorGUILayout.LabelField(
                "Projectile Assigned",
                shooter.projectilePrefab != null ? "Yes" : "No"
            );

            string status = "Ready";

            if (enemy == null)
                status = "Missing PlatformEnemy";
            else if (!enemy.IsAlive)
                status = "Enemy not alive";
            else if (enemy.IsFrozen)
                status = "Enemy frozen";
            else if (enemy.Type != PlatformEnemyType.Shooting)
                status = "Incorrect enemy type";
            else if (generator == null)
                status = "Missing PlatformGenerator";
            else if (manager == null)
                status = "Missing GameManager";
            else if (manager.IsPaused)
                status = "Game paused";
            else if (!generator.IsRunning ||
                     manager.State != PlatformerRunState.Playing)
                status = "Run not active";
            else if (shooter.projectilePrefab == null)
                status = "Missing projectile prefab";
            else if (manager.player == null ||
                     !manager.player.IsAlive)
                status = "Player unavailable";
            else
            {
                float distance = Vector2.Distance(
                    shooter.transform.position,
                    manager.player.Body.position
                );

                bool inRange =
                    distance <= shooter.maximumShootingDistance;

                EditorGUILayout.LabelField(
                    "Player Distance",
                    distance.ToString("F2") + " u"
                );

                EditorGUILayout.LabelField(
                    "Player In Range",
                    inRange ? "Yes" : "No"
                );

                bool enemyVisible = Visible(
                    manager.viewCamera,
                    shooter.transform.position
                );

                bool playerVisible = Visible(
                    manager.viewCamera,
                    manager.player.Body.position
                );

                EditorGUILayout.LabelField(
                    "Enemy On Screen",
                    enemyVisible ? "Yes" : "No"
                );

                EditorGUILayout.LabelField(
                    "Player On Screen",
                    playerVisible ? "Yes" : "No"
                );

                if (!inRange)
                    status = "Player outside shooting range";
                else if (!enemyVisible)
                    status = "Enemy outside camera";
                else if (!playerVisible)
                    status = "Player outside camera";
                else if (shooter.TimeUntilNextShot
                         <= shooter.anticipation)
                    status = "Preparing to fire";
                else
                    status = "Waiting for cooldown";
            }

            EditorGUILayout.Space();

            EditorGUILayout.HelpBox(
                status,
                MessageType.Info
            );

            float progress = 1f - Mathf.Clamp01(
                shooter.TimeUntilNextShot /
                Mathf.Max(0.1f, shooter.fireInterval)
            );

            EditorGUI.ProgressBar(
                EditorGUILayout.GetControlRect(),
                progress,
                "Firing progress"
            );

            Repaint();
        }

        static bool Visible(Camera camera, Vector3 point)
        {
            if (camera == null)
                return false;

            Vector3 viewport =
                camera.WorldToViewportPoint(point);

            return viewport.z > 0f &&
                   viewport.x >= 0f &&
                   viewport.x <= 1f &&
                   viewport.y >= 0f &&
                   viewport.y <= 1f;
        }
    }
}
