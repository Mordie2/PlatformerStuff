using UnityEditor;
using UnityEngine;

namespace TreeClimb.Editor
{
    [CustomEditor(typeof(PlatformGenerator)), CanEditMultipleObjects]
    public class PlatformGeneratorEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var owner = ((PlatformGenerator)target).gameManager;
            if (owner != null && owner.gameplayProfile != null)
            {
                EditorGUILayout.HelpBox("The assigned gameplay profile supplies balancing values at run start. Scene references and artwork are configured here.", MessageType.Info);
                if (GUILayout.Button("Edit " + owner.gameplayProfile.name)) GameplayDesignerWindow.OpenProfile(owner.gameplayProfile);
            }
            float oldLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = Mathf.Clamp(EditorGUIUtility.currentViewWidth * 0.44f, 125f, 165f);
            if (Begin("References", false))
            {
                Field("player", "Player"); Field("viewCamera", "Camera");
                Field("platformPrefab", "Branch Prefab"); Field("gameManager", "Run Manager");
            }
            End();
            if (Begin("Platform Visuals", false))
            {
                Field("environment", "Climb Environment");
                Field("branchLength", "Branch Length (u)");
                Field("branchThickness", "Art Thickness");
                Field("attachmentOverlap", "Root Overlap (u)");
                Percent("rightBranchChance", "Rightward Bias", "Direction preference when choosing a new sweep.");
                Field("branchRoot", "Wood Root Offset");
                Field("movingRoot", "Moving Root Offset");
                const string fit = "Set the sprite pivot to the center of the landing line. Use the visible pixel width as Pixels Per Unit.";
                Field("normalPlatformSprite", "Normal Platform Sprite", fit);
                Field("movingPlatformSprite", "Moving Platform Sprite", fit);
                Field("weakPlatformSprite", "Weak Platform Sprite", fit);
                Field("brokenPlatformSprite", "Broken Platform Sprite", fit);
            }
            End();
            if (Begin("Layout & Spacing", true))
            {
                Field("minimumVerticalSpacing", "Min Y Gap (u)", "Shared minimum initial spawn gap for every type, in world units. Only normal-jump reachability can reduce contradictory settings.");
                Field("maximumVerticalSpacing", "Max Y Gap (u)", "Requested maximum vertical gap in world units, limited by normal bounce height.");
                Field("horizontalSpawnRange", "X Spawn Range (u)", "Maximum branch-center distance from the tree center. Full branch width and travel must also fit the playable bounds.");
                Field("minimumHorizontalOffset", "Min X Offset (u)", "Preferred minimum displacement between consecutive branch centers. Relaxed only when no safe interval fits.");
                Field("maximumHorizontalStep", "Max X Offset (u)", "Maximum requested horizontal displacement. Actual jumps must also fit available airtime and reversal acceleration.");
                Percent("horizontalDirectionPersistence", "Direction Bias", "Chance to continue sweeping in the same horizontal direction instead of doubling back.");
                Field("platformsAhead", "Platforms Ahead", "Forward-generation count used with the maximum safe gap. The camera's visible top is always covered.");
                Field("generationDistanceAhead", "Ahead Distance (u)", "Additional world-space distance generated above the player.");
                Field("platformCleanupDistance", "Cleanup Below Max (u)", "Remove branches below the highest run height minus this distance. Keep greater than the allowed death fall to permit recovery.");
            }
            End();
            if (Begin("Platform Progression", true))
            {
                Field("staticPlatformMinimumScore", "Static Unlock Score", "Minimum run score for static weighted selection. All-zero eligible weights fall back to static.");
                Field("breakablePlatformMinimumScore", "Breakable Unlock Score", "Minimum highest score this run before breakables are eligible. Existing branches are not replaced.");
                Field("movingPlatformMinimumScore", "Moving Unlock Score", "Minimum highest score this run before movers are eligible. Falling never relocks a type.");
                EditorGUILayout.Space(3);
                string weights = "Relative selection weight, not a percentage. Locked types are excluded; eligible weights normalize automatically. Each selected type replaces one shared generation slot; no recovery rows are inserted.";
                Field("staticPlatformWeight", "Static Weight", weights);
                Field("breakablePlatformWeight", "Breakable Weight", weights);
                Field("movingPlatformWeight", "Moving Weight", weights);
            }
            End();
            if (Begin("Moving Platforms", true))
            {
                Percent("horizontalMovementChance", "Horizontal Chance", "Percentage of moving selections that use the horizontal axis; the rest move vertically.");
                Field("platformMovementSpeed", "Speed (u/s)", "Requested travel speed in world units per second. Generated speed is capped relative to normal bounce speed.");
                TotalRange("platformMovementDistance", "Horizontal Travel (u)", 2f);
                TotalRange("verticalTravelRange", "Vertical Travel (u)", 1f);
                var limits = (PlatformGenerator)target;
                EditorGUILayout.LabelField(new GUIContent("Strict H Upper (u)", "Upper bound on total horizontal travel with shared spacing. Actual Travel is further fitted to both neighboring positions and playable bounds."), new GUIContent(limits.HorizontalTravelLimit.ToString("F2")));
                EditorGUILayout.LabelField(new GUIContent("Strict V Upper (u)", "Upper bound on total vertical travel with shared spacing. Actual Travel may be shorter depending on both neighbors."), new GUIContent(limits.VerticalTravelLimit.ToString("F2")));
                if (limits.HorizontalTravelRange > limits.HorizontalTravelLimit + 0.001f || limits.VerticalTravelRange > limits.VerticalTravelLimit + 0.001f)
                    EditorGUILayout.HelpBox("In Strict mode the requested range exceeds the shared spacing budget. Requests stay saved; Actual Travel fits each branch between its neighbors. Travel never inserts rows or changes initial spacing.", MessageType.Warning);
                EditorGUILayout.HelpBox("Travel is TOTAL endpoint-to-endpoint distance. Actual Travel can be shorter for local clearance/reachability. Changes affect NEW platforms; Replay applies a fresh layout.", MessageType.Info);
            }
            End();
            if (Begin("Breakable Platforms", false))
            {
                Field("platformBreakDelay", "Break Delay (s)", "Seconds the consumed branch remains visible after a successful bounce; its collider becomes non-solid immediately.");
            }
            End();
            if (Begin("Enemy Generation", true))
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("enemyDifficultyStages"), new GUIContent("Difficulty Stages", "Single source for enemy availability, chance and relative weights. Highest eligible minimum wins; zero weights are unavailable."), true);
#if UNITY_EDITOR
                Field("overrideEnemyDifficultyScore", "Override Difficulty Score", "Editor-only: tests enemy stage selection without changing actual score, height, XP, platform unlocks or events. Excluded from player builds.");
                if (serializedObject.FindProperty("overrideEnemyDifficultyScore").boolValue)
                    Field("enemyDebugDifficultyScore", "Test Difficulty Score");
                Field("showEnemyDifficultyDebug", "Log Enemy Difficulty", "Editor-only per-attempt diagnostics; disabled by default.");
#endif
                var source = (PlatformGenerator)target;
                var active = source.CurrentEnemyStage;
                EditorGUILayout.LabelField("Active Enemy Stage", active != null ? active.minimumScore + "+" : "None");
                if (active != null)
                {
                    EditorGUILayout.LabelField("Effective Chance", (Mathf.Clamp01(active.enemyChance) * 100).ToString("0.#") + "%");
                    EditorGUILayout.LabelField("Static / Moving / Shooting", active.staticWeight + " / " + active.movingWeight + " / " + active.shootingWeight);
                }
                if (Application.isPlaying)
                {
                    EditorGUILayout.LabelField("Generated S / M / Sh", source.StaticEnemiesGenerated + " / " + source.MovingEnemiesGenerated + " / " + source.ShootingEnemiesGenerated);
                    EditorGUILayout.LabelField("Skipped Fit / Safety", source.EnemyPlacementSkips + " / " + source.EnemySafetySkips);
                }
                Percent("enemyHorizontalMovementChance", "Horizontal Chance", "Moving enemies: percentage using horizontal motion; the rest use vertical motion.");
            }
            End();
            if (Begin("Spawn Safety", true))
            {
                Field("minimumSafePlatformsBetweenLethalEnemies", "Min Safe Between Lethals", "Minimum Safe Platforms Between Lethal Enemies. Counts generated sequence slots, including static-enemy platforms; skips encounters without inserting platforms.");
                EditorGUILayout.HelpBox("Full movement sweeps, playable bounds, an achievable landing strip, one enemy per branch and powerup clearance remain enforced. Shared platform spacing stays under Layout & Spacing.", MessageType.Info);
            }
            End();
            if (Begin("Static Enemy", false))
            {
                Field("staticEnemyPrefab", "Static Enemy Prefab");
                Field("staticEnemyKillScore", "Kill Score Reward");
                Field("horizontalKnockback", "Knockback X", "Minimum outward speed after contact, so incoming velocity cannot cancel the hit. Zero leaves X unchanged.");
                Field("verticalKnockback", "Knockback Y", "Downward velocity change. A supporting platform may still apply its normal recovery bounce.");
                Field("enemySteeringSuppression", "Steering Suppression (s)", "Seconds before steering resumes after a horizontal hit; does not block platform bouncing.");
                Field("enemyKnockbackCooldown", "Cooldown (s)", "Shared static-enemy knockback interval per player, frozen during local pause. Does not protect from lethal enemies.");
            }
            End();
            if (Begin("Moving Enemy", true))
            {
                Field("movingEnemyPrefab", "Moving Enemy Prefab");
                Field("enemyMovementSpeed", "Speed (u/s)", "Independent speed relative to the platform. The supported sweep is fitted to leave a safe landing strip.");
                Field("enemyHorizontalTravelRange", "Horizontal Travel (u)", "Total horizontal endpoint distance, fitted inside the supporting branch.");
                Field("enemyVerticalTravelRange", "Vertical Travel (u)", "Total rise above the branch; clamped below the next row's movement envelope.");
                Field("enemyStompBounceStrength", "Stomp Bounce", "Independent upward velocity for a successful stomp; shares the player's normal bounce writer.");
                Field("movingEnemyKillScore", "Kill Score Reward", "Bonus score once per successful stomp. No reward for cleanup, break, replay or lethal contact.");
            }
            End();
            if (Begin("Shooting Enemy", true))
            {
                Field("shootingEnemyPrefab", "Shooting Enemy Prefab");
                Field("enemyProjectilePrefab", "Projectile Prefab");
                Field("enemyFireInterval", "Fire Interval (s)", "Eligible on-screen play time between shots. Pauses when paused, out of range or off screen; no catch-up bursts.");
                Field("enemyShootingRange", "Shooting Range (u)", "Maximum target distance; both shooter and player must be visible.");
                Field("enemyProjectileSpeed", "Projectile Speed (u/s)", "Constant aimed velocity fixed when fired; never homes.");
                Field("enemyProjectileLifetime", "Projectile Lifetime (s)", "Active play time before removal. Pauses with the minigame.");
                Field("enemyProjectileSize", "Projectile Size (u)", "World width and height of the projectile square.");
                Field("shootingEnemyStompBounce", "Stomp Bounce");
                Field("shootingEnemyKillScore", "Kill Reward");
            }
            End();
            if (Begin("Powerups", false))
            {
                Percent("powerupSpawnChance", "Combined Chance Cap", "Individual chances scale proportionally when their total exceeds this cap. At least one branch separates pickups.");
                Percent("springChance", "Spring Chance", "Chance per stationary branch from 500 score.");
                Percent("freezeChance", "Freeze Chance", "Chance per branch from 1000 score.");
                Percent("rocketChance", "Rocket Chance", "Chance per branch from 3000 score.");
                Field("freezeRadius", "Freeze Radius (u)");
                Field("freezeDuration", "Freeze Duration (s)");
                Field("springPowerupSprite", "Spring Powerup Sprite");
                Field("freezePowerupSprite", "Freeze Powerup Sprite");
                Field("rocketPowerupSprite", "Rocket Powerup Sprite");
            }
            End();
            if (Begin("Advanced Generation / Reachability", false))
            {
                Field("jumpHeightSafety", "Jump Height Factor", "Maximum fraction of the normal ballistic jump height used by generation. Higher allows larger gaps with less vertical headroom; lower is more forgiving and denser.");
                Field("minimumJumpHeightFraction", "Min Height Factor", "Preferred minimum gap as a fraction of normal jump height. Higher favors sparser rows; actual safety and movement constraints still take priority.");
                Field("horizontalReachSafety", "X Reach Factor", "Fraction of horizontal travel allowed after reserving reversal time. Higher permits wider jumps with less margin; lower is easier but can reduce offsets or gaps.");
                Field("minimumPlatformClearance", "Min Clearance (u)", "Minimum empty vertical space between full platform movement envelopes, including their physical thickness.");
                Field("showGenerationDebug", "Show Generation Debug", "Log the procedural index, selected type, initial spawn position and vertical gap. Disabled by default.");
                Field("seed", "Random Seed", "Zero uses a fresh layout; another value repeats a layout with the same settings.");
                var generator = (PlatformGenerator)target;
                if (generator.player != null)
                    EditorGUILayout.LabelField("Normal Jump Height", generator.player.JumpHeight.ToString("F2") + " u");
            }
            End();
            EditorGUIUtility.labelWidth = oldLabelWidth;
            serializedObject.ApplyModifiedProperties();
        }
        bool Begin(string title, bool defaultOpen)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            string key = "TreeClimb.GeneratorInspector." + title;
            bool open = SessionState.GetBool(key, defaultOpen);
            bool next = EditorGUILayout.Foldout(open, title, true, EditorStyles.foldoutHeader);
            if (next != open) SessionState.SetBool(key, next);
            return next;
        }
        static void End() => EditorGUILayout.EndVertical();
        void Field(string name, string label, string tooltip = null)
        {
            var property = serializedObject.FindProperty(name);
            if (property != null) EditorGUILayout.PropertyField(property, new GUIContent(label, tooltip ?? property.tooltip));
        }
        void Percent(string name, string label, string tooltip)
        {
            var property = serializedObject.FindProperty(name);
            var rect = EditorGUILayout.GetControlRect();
            using (new EditorGUI.PropertyScope(rect, new GUIContent(label + " (%)", tooltip), property))
            {
                EditorGUI.showMixedValue = property.hasMultipleDifferentValues;
                EditorGUI.BeginChangeCheck();
                float value = EditorGUI.Slider(rect, new GUIContent(label + " (%)", tooltip), property.floatValue * 100f, 0f, 100f);
                if (EditorGUI.EndChangeCheck()) property.floatValue = value / 100f;
                EditorGUI.showMixedValue = false;
            }
        }
        void TotalRange(string name, string label, float multiplier)
        {
            var property = serializedObject.FindProperty(name);
            float current = property.floatValue < 0f ? serializedObject.FindProperty("platformMovementDistance").floatValue * 2f : property.floatValue * multiplier;
            var rect = EditorGUILayout.GetControlRect();
            var content = new GUIContent(label, "TOTAL world-space distance between the two endpoints. Each endpoint is half this distance from the spawn center. Generation may shorten actual travel for safety.");
            using (new EditorGUI.PropertyScope(rect, content, property))
            {
                EditorGUI.showMixedValue = property.hasMultipleDifferentValues;
                EditorGUI.BeginChangeCheck();
                float value = EditorGUI.FloatField(rect, content, current);
                if (EditorGUI.EndChangeCheck()) property.floatValue = Mathf.Max(0f, value) / multiplier;
                EditorGUI.showMixedValue = false;
            }
        }
    }

    [CustomEditor(typeof(PlatformerMovingPlatform)), CanEditMultipleObjects]
    public class PlatformerMovingPlatformEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("axis"), new GUIContent("Movement Axis"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("movementSpeed"), new GUIContent("Speed (u/s)"));
            var distance = serializedObject.FindProperty("movementDistance");
            var rect = EditorGUILayout.GetControlRect();
            var content = new GUIContent("Travel Range (u)", "Total distance between endpoints, centered on the spawn position. Existing half-range data is shown multiplied by two.");
            using (new EditorGUI.PropertyScope(rect, content, distance))
            {
                EditorGUI.showMixedValue = distance.hasMultipleDifferentValues;
                EditorGUI.BeginChangeCheck();
                float value = EditorGUI.FloatField(rect, content, distance.floatValue * 2f);
                if (EditorGUI.EndChangeCheck()) distance.floatValue = Mathf.Max(0f, value) * 0.5f;
                EditorGUI.showMixedValue = false;
            }
            EditorGUILayout.PropertyField(serializedObject.FindProperty("horizontalBoundary"), new GUIContent("X Boundary (u)"));
            if (Application.isPlaying)
            {
                var mover = (PlatformerMovingPlatform)target;
                EditorGUILayout.LabelField("Reachability mode", mover.Mode.ToString());
                EditorGUILayout.LabelField("Range · requested / actual (u)", $"{mover.RequestedRange:F2} / {mover.ActualTravelRange:F2}");
                EditorGUILayout.LabelField("Speed · requested / actual (u/s)", $"{mover.RequestedSpeed:F2} / {mover.ActualSpeed:F2}");
                EditorGUILayout.LabelField("Full cycle (s)", mover.CycleSeconds.ToString("F2"));
                EditorGUILayout.LabelField("Range constraint", mover.RangeConstraint);
                EditorGUILayout.HelpBox("This branch keeps the travel reserved when it spawned. To enlarge its reserved range, edit the generator and Replay.", MessageType.Info);
            }
            serializedObject.ApplyModifiedProperties();
        }
    }
}
