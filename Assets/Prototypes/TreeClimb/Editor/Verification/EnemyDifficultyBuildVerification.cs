using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Player;
using UnityEngine;

namespace TreeClimb.Editor
{
    public static class EnemyDifficultyBuildVerification
    {
        [MenuItem("Tree Climb/Verification/Build & Release/Verify Difficulty Release Isolation", false, 420)]
        public static void Run()
        {
            if (EditorApplication.isPlaying) return;
            string folder = Path.GetFullPath("Logs/EnemyDifficultyReview/ReleaseScripts");
            Directory.CreateDirectory(folder);
            var target = EditorUserBuildSettings.activeBuildTarget;
            var result = PlayerBuildInterface.CompilePlayerScripts(new ScriptCompilationSettings
            {
                target = target, group = BuildPipeline.GetBuildTargetGroup(target), options = ScriptCompilationOptions.None
            }, folder);
            if (result.assemblies == null || result.assemblies.Count == 0) throw new Exception("Release script compilation did not produce assemblies.");
            string assembly = Path.Combine(folder, "TreeClimb.Runtime.dll");
            string metadata = Encoding.UTF8.GetString(File.ReadAllBytes(assembly));
            if (!metadata.Contains("EnemyDifficultyStage") || metadata.Contains("overrideEnemyDifficultyScore") ||
                metadata.Contains("enemyDebugDifficultyScore") || metadata.Contains("showEnemyDifficultyDebug"))
                throw new Exception("Enemy difficulty debug state leaked into release script metadata.");
            File.WriteAllText("Logs/EnemyDifficultyReview/ReleaseIsolation.txt",
                "PASS: Non-development " + target + " player scripts compile. EnemyDifficultyStage exists; Editor-only override score/toggle/log fields are absent from TreeClimb.Runtime.dll. No APK built or device test performed.");
            Debug.Log("Difficulty release isolation passed: Editor override fields absent from compiled player scripts.");
        }
    }
}

