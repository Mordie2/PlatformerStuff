using UnityEngine;

namespace TreeClimb
{
    public class FPSCounter : MonoBehaviour
    {
        float elapsed;
        int frames;
        float fps;
        float frameTime;
        GUIStyle cachedStyle;
        int cachedFontSize;
        string cachedText = "FPS: 0.0\nFrame: 0.0 ms\nTarget: Default";

        void Update()
        {
            elapsed += Time.unscaledDeltaTime;
            frames++;

            if (elapsed >= 0.5f)
            {
                fps = frames / elapsed;
                frameTime = elapsed / frames * 1000f;
                elapsed = 0f;
                frames = 0;
                cachedText = $"FPS: {fps:F1}\nFrame: {frameTime:F1} ms\nTarget: {Application.targetFrameRate}";
            }
        }

        void OnGUI()
        {
            int fontSize = Mathf.Max(20, Screen.width / 30);
            if (cachedStyle == null || cachedFontSize != fontSize)
            {
                cachedStyle = new GUIStyle(GUI.skin.label) { fontSize = fontSize };
                cachedStyle.normal.textColor = Color.white;
                cachedFontSize = fontSize;
            }

            GUI.Label(
                new Rect(15, Screen.height * 0.1f, Screen.width - 30, 150),
                cachedText,
                cachedStyle
            );
        }
    }
}
