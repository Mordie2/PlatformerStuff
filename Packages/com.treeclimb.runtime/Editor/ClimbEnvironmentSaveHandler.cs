
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using TreeClimb;

[InitializeOnLoad]
public static class ClimbEnvironmentSaveHandler
{
    static ClimbEnvironmentSaveHandler()
    {
        EditorSceneManager.sceneSaved -= OnSceneSaved;
        EditorSceneManager.sceneSaved += OnSceneSaved;
    }

    private static void OnSceneSaved(Scene scene)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        EditorApplication.delayCall += () =>
        {
            if (!scene.IsValid() || !scene.isLoaded)
                return;

            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                var environments =
                    root.GetComponentsInChildren<ClimbEnvironment>(true);

                foreach (var environment in environments)
                {
                    if (environment == null ||
                        !environment.isActiveAndEnabled)
                        continue;

                    environment.InvalidateScenery();
                    environment.Refresh();
                }
            }

            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        };
    }
}
