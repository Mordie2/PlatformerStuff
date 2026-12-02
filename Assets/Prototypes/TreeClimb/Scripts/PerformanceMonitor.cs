
using UnityEngine;
using UnityEngine.UI;

namespace TreeClimb
{
    [RequireComponent(typeof(GameManager))]
    public class PerformanceMonitor : MonoBehaviour
    {
        [Header("UI References")]
        public Toggle performanceToggle;
        public Text performanceLabel;

        [Header("Settings")]
        [Min(0.1f)]
        public float refreshInterval = 0.5f;

        [Min(1)]
        public int referenceFPS = 60;

        private GameManager gameManager;

        private readonly FrameTiming[] timings =
            new FrameTiming[1];

        private bool sampling;

        private float elapsed;
        private int frameCount;
        private float worstFrame;

        private double cpuMainTotal;
        private double cpuRenderTotal;
        private double gpuTotal;

        private int cpuMainSamples;
        private int cpuRenderSamples;
        private int gpuSamples;

        private void Awake()
        {
            gameManager = GetComponent<GameManager>();

            if (performanceLabel != null)
                performanceLabel.enabled = false;
        }

        private void Update()
        {
            if (performanceToggle == null ||
                performanceLabel == null ||
                gameManager == null)
                return;

            bool shouldDisplay =
                performanceToggle.isOn &&
                gameManager.DebugControlsAvailable &&
                gameManager.State == PlatformerRunState.Playing &&
                !gameManager.IsPaused;

            performanceLabel.enabled = shouldDisplay;

            // Do not collect statistics when disabled
            // or when the minigame is paused.
            if (!shouldDisplay)
            {
                if (sampling)
                    ResetSamples();

                sampling = false;
                return;
            }

            if (!sampling)
            {
                sampling = true;
                ResetSamples();

                performanceLabel.text =
                    "Collecting performance data...";
            }

            CollectSamples();

            if (elapsed >= refreshInterval)
            {
                UpdateDisplay();
                ResetSamples();
            }
        }

        private void CollectSamples()
        {
            float delta = Time.unscaledDeltaTime;

            if (delta <= 0f)
                return;

            elapsed += delta;
            frameCount++;

            worstFrame = Mathf.Max(
                worstFrame,
                delta * 1000f
            );

            FrameTimingManager.CaptureFrameTimings();

            uint count =
                FrameTimingManager.GetLatestTimings(
                    1,
                    timings
                );

            if (count == 0)
                return;

            FrameTiming timing = timings[0];

            AddSample(
                timing.cpuMainThreadFrameTime,
                ref cpuMainTotal,
                ref cpuMainSamples
            );

            AddSample(
                timing.cpuRenderThreadFrameTime,
                ref cpuRenderTotal,
                ref cpuRenderSamples
            );

            AddSample(
                timing.gpuFrameTime,
                ref gpuTotal,
                ref gpuSamples
            );
        }

        private void UpdateDisplay()
        {
            if (elapsed <= 0f || frameCount == 0)
                return;

            float fps = frameCount / elapsed;

            float frameTime =
                elapsed / frameCount * 1000f;

            double budget =
                1000.0 / Mathf.Max(1, referenceFPS);

            int target = Application.targetFrameRate;

            string targetText = target > 0
                ? target.ToString()
                : "Default";

            string fpsColor =
                fps >= referenceFPS * 0.95f ? "#9FE4A9" :
                fps >= referenceFPS * 0.75f ? "#FFD166" :
                "#FF7777";

            performanceLabel.text =
                $"<color={fpsColor}>FPS: {fps:F1}</color>\n" +
                $"Target: {targetText}\n" +
                $"Frame: {frameTime:F1} ms\n" +
                $"Worst: {worstFrame:F1} ms\n\n" +

                $"CPU Main: {FormatTiming(cpuMainTotal, cpuMainSamples)}\n" +
                $"CPU Render: {FormatTiming(cpuRenderTotal, cpuRenderSamples)}\n" +
                $"GPU: {FormatTiming(gpuTotal, gpuSamples)}\n\n" +

                $"{referenceFPS} FPS budget: {budget:F1} ms\n" +
                $"CPU budget: {FormatCPUBudget(budget)}\n" +
                $"GPU budget: {FormatBudget(gpuTotal, gpuSamples, budget)}";
        }

        private static void AddSample(
            double value,
            ref double total,
            ref int count)
        {
            if (value <= 0 ||
                double.IsNaN(value) ||
                double.IsInfinity(value))
                return;

            total += value;
            count++;
        }

        private static string FormatTiming(
            double total,
            int samples)
        {
            if (samples == 0)
                return "N/A";

            return $"{total / samples:F1} ms";
        }

        private static string FormatBudget(
            double total,
            int samples,
            double budget)
        {
            if (samples == 0)
                return "N/A";

            double average = total / samples;
            double percentage = average / budget * 100.0;

            return $"{percentage:F0}%";
        }

        private string FormatCPUBudget(double budget)
        {
            if (cpuMainSamples == 0 &&
                cpuRenderSamples == 0)
                return "N/A";

            double main = cpuMainSamples > 0
                ? cpuMainTotal / cpuMainSamples
                : 0;

            double render = cpuRenderSamples > 0
                ? cpuRenderTotal / cpuRenderSamples
                : 0;

            // Main and render threads can overlap.
            // Use the larger timing, not their sum.
            double cpuTime =
                System.Math.Max(main, render);

            return $"{cpuTime / budget * 100.0:F0}%";
        }

        private void ResetSamples()
        {
            elapsed = 0f;
            frameCount = 0;
            worstFrame = 0f;

            cpuMainTotal = 0;
            cpuRenderTotal = 0;
            gpuTotal = 0;

            cpuMainSamples = 0;
            cpuRenderSamples = 0;
            gpuSamples = 0;
        }

        private void OnDisable()
        {
            sampling = false;
            ResetSamples();

            if (performanceLabel != null)
                performanceLabel.enabled = false;
        }
    }
}
