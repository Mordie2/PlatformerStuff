using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TreeClimb.Editor
{
    public static class PrototypeSetup
    {
        public const string ScenePath = "Assets/Prototypes/TreeClimb/TreeClimb.unity";
        [MenuItem("Tree Climb/Create or Open Prototype %#t")]
        public static void CreateOrOpen()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
            { Debug.LogError("The existing TreeClimb scene is missing: " + ScenePath); return; }
            EditorSceneManager.OpenScene(ScenePath);
        }
    }
}
