using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TreeClimb.Editor
{
    public static class PrototypeSetup
    {
        public const string ScenePath = "Packages/com.treeclimb.runtime/Runtime/Scenes/TreeClimb.unity";
        [MenuItem("Tree Climb/Open TreeClimb Scene %#t", false, 10)]
        public static void CreateOrOpen()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
            { Debug.LogError("The existing TreeClimb scene is missing: " + ScenePath); return; }
            EditorSceneManager.OpenScene(ScenePath);
        }
    }
}
