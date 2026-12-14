using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace TreeClimb.Editor
{
    public static class TreeClimbDistribution
    {
        const string Root = "Packages/com.treeclimb.runtime/";
        const string ScenePath = PrototypeSetup.ScenePath;

        [MenuItem("Tree Climb/Distribution/Build & Validate Runtime Package (.tgz)")]
        public static void Build()
        {
            Validate();
            var start = new ProcessStartInfo("python", "Tools/Distribution/pack.py")
            {
                WorkingDirectory = Path.GetFullPath("."),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var process = Process.Start(start);
            var errors = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                throw new InvalidDataException(errors.Result);
            }
            Debug.Log(output);
        }

        [MenuItem("Tree Climb/Distribution/Validate Runtime Assets")]
        public static void Validate()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException("Exit Play Mode before exporting.");
            }

            var assets = AssetDatabase.GetAllAssetPaths()
                .Where(path => path.StartsWith(Root, StringComparison.Ordinal) && !AssetDatabase.IsValidFolder(path))
                .ToArray();
            foreach (string path in AssetDatabase.GetDependencies(assets, true))
            {
                if (!path.StartsWith(Root, StringComparison.Ordinal) &&
                    !path.StartsWith("Packages/com.unity.", StringComparison.Ordinal) &&
                    !path.StartsWith("Resources/unity_builtin_extra", StringComparison.Ordinal) &&
                    !path.StartsWith("Library/unity default resources", StringComparison.Ordinal))
                {
                    throw new InvalidDataException("External dependency: " + path);
                }
            }

            var prefabs = assets.Where(path => path.EndsWith(".prefab")).ToArray();
            if (prefabs.Length != 20)
            {
                throw new InvalidDataException("Expected 20 runtime prefabs.");
            }
            foreach (string path in prefabs)
            {
                CheckScripts(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            }

            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.isLoaded;
            if (opened)
            {
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            }

            try
            {
                if (scene.isDirty)
                {
                    throw new InvalidOperationException("Review unsaved scene changes before exporting.");
                }

                var roots = scene.GetRootGameObjects();
                foreach (var root in roots)
                {
                    CheckScripts(root);
                }

                var controller = roots.SelectMany(root => root.GetComponentsInChildren<ClimbAudioController>(true)).Single();
                if (AssetDatabase.GetAssetPath(controller.audioProfile) != ClimbAudioAssetUtility.DefaultProfilePath)
                {
                    throw new InvalidDataException("The scene must use DefaultAudioProfile.");
                }

                controller.audioProfile.CountAssignmentCoverage(out int total, out int assigned, out _, out _);
                if (total != 19 || assigned != 0 || !controller.audioProfile.audioMixer)
                {
                    throw new InvalidDataException("Expected a routed default profile with 0/19 assignments.");
                }
            }
            finally
            {
                if (opened)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }

            File.WriteAllText("Logs/TreeClimbDistribution.txt", "PASS: scene, 20 prefabs, zero missing scripts, 0/19 assignments and internal or Unity dependencies.");
            Debug.Log("TreeClimb validation passed. Scene and 20 prefabs have no missing scripts. " +
                "Default mixer profile is silent and all dependencies are internal or Unity packages.");
        }

        static void CheckScripts(GameObject root)
        {
            if (!root)
            {
                throw new InvalidDataException("Missing prefab.");
            }
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
            {
                if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(child.gameObject) != 0)
                {
                    throw new InvalidDataException("Missing script on " + child.name);
                }
            }
        }
    }
}
