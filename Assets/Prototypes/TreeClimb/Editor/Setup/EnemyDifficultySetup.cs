using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TreeClimb.Editor
{
    public static class EnemyDifficultySetup
    {
        [MenuItem("Tree Climb/Setup & Migration/Upgrade Enemy Difficulty Stages", false, 290)]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) return;
            if (!Application.isBatchMode && !EditorUtility.DisplayDialog(
                "Upgrade Enemy Difficulty Stages",
                "Runs the one-time legacy enemy difficulty stage migration on TreeClimb.unity and saves the scene if legacy fields are found.\n\nContinue?",
                "Continue", "Cancel"))
                return;
            if (EditorSceneManager.GetActiveScene().path != PrototypeSetup.ScenePath) PrototypeSetup.CreateOrOpen();
            var generator = Object.FindFirstObjectByType<PlatformGenerator>();
            string yaml = File.ReadAllText(PrototypeSetup.ScenePath);
            if (!Regex.IsMatch(yaml, @"^  enemySpawnChance:", RegexOptions.Multiline))
            { Debug.Log("Enemy difficulty stages are already installed; existing stage edits preserved."); return; }
            float chance = Read(yaml, "enemySpawnChance", 0.12f);
            int a = ReadScore(yaml, "staticEnemyMinimumScore", 1000), b = ReadScore(yaml, "movingEnemyMinimumScore", 2000), c = ReadScore(yaml, "shootingEnemyMinimumScore", 3000);
            float x = Read(yaml, "staticEnemyWeight", 60), y = Read(yaml, "movingEnemyWeight", 40), z = Read(yaml, "shootingEnemyWeight", 20);
            bool previousDefaults = Mathf.Approximately(chance, 0.12f) && a == 1000 && b == 2000 && c == 3000 && x == 60 && y == 40 && z == 20;
            if (previousDefaults) generator.enemyDifficultyStages = EnemyDifficultyStage.Defaults();
            else
            {
                generator.enemyDifficultyStages = new List<EnemyDifficultyStage>();
                foreach (int score in new SortedSet<int> { 0, a, b, c })
                    generator.enemyDifficultyStages.Add(new EnemyDifficultyStage(score, chance, score >= a ? x : 0, score >= b ? y : 0, score >= c ? z : 0));
            }
            generator.overrideEnemyDifficultyScore = false; generator.showEnemyDifficultyDebug = false;
            EditorUtility.SetDirty(generator); EditorSceneManager.MarkSceneDirty(generator.gameObject.scene);
            EditorSceneManager.SaveScene(generator.gameObject.scene);
            Directory.CreateDirectory("Logs/EnemyDifficultyReview");
            File.WriteAllText("Logs/EnemyDifficultyReview/Migration.txt", previousDefaults ?
                "Previous global defaults replaced by the requested five stages. Old duplicated chance/weight/unlock fields removed; all other settings/references preserved." :
                "Custom legacy tuning detected and represented as equivalent stage milestones, preserving custom probabilities/weights/unlock scores. No second configuration source retained.");
            Debug.Log("Enemy stage migration complete; existing non-enemy tuning and prefab references preserved.");
        }
        static int ReadScore(string yaml, string field, int fallback)
        {
            var match = Regex.Match(yaml, "^  " + field + @": ([^\r\n]+)", RegexOptions.Multiline);
            return match.Success && int.TryParse(match.Groups[1].Value.Trim(), out int value) ? Mathf.Max(0, value) : fallback;
        }
        static float Read(string yaml, string field, float fallback)
        {
            var match = Regex.Match(yaml, "^  " + field + @": ([^\r\n]+)", RegexOptions.Multiline);
            return match.Success && float.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float value) ? value : fallback;
        }
    }
}
