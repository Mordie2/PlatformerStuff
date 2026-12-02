
using UnityEngine;

namespace TreeClimb
{
    public class FPSCounter : MonoBehaviour
    {
        private float elapsed;
        private int frames;
        private float fps;
        private float frameTime;

        private void Update()
        {
            elapsed += Time.unscaledDeltaTime;
            frames++;

            if (elapsed >= 0.5f)
            {
                fps = frames / elapsed;
                frameTime = elapsed / frames * 1000f;

                elapsed = 0f;
                frames = 0;
            }
        }

        private void OnGUI()
        {
            GUIStyle style = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(20, Screen.width / 30)
            };

            style.normal.textColor = Color.white;

            GUI.Label(
                new Rect(
                    15,
                    Screen.height * 0.1f,
                    Screen.width - 30,
                    150
                ),
                $"FPS: {fps:F1}\n" +
                $"Frame: {frameTime:F1} ms\n" +
                $"Target: {Application.targetFrameRate}",
                style
            );
        }
    }
}
