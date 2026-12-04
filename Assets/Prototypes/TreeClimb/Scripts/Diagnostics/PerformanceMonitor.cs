using System;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UI;

namespace TreeClimb
{
    [RequireComponent(typeof(GameManager))]
    public class PerformanceMonitor : MonoBehaviour
    {
        const int WindowCapacity = 180;
        const float SpikeThresholdMs = 33.333f;

        [Header("UI References")]
        public Toggle performanceToggle;
        public Text performanceLabel;

        [Header("Settings")]
        [Min(0.1f)]
        public float refreshInterval = 0.5f;

        [Min(1)]
        public int referenceFPS = 60;

        GameManager gameManager;
        readonly FrameTiming[] timings = new FrameTiming[1];
        readonly float[] frameWindow = new float[WindowCapacity];
        readonly float[] sortScratch = new float[WindowCapacity];
        readonly StringBuilder sb = new StringBuilder(640);

        int windowCursor;
        int windowCount;
        bool sampling;
        float elapsed;
        int frameCount;
        float worstFrame;
        int spikeCount;
        int baseGc0;

        double cpuMainTotal;
        double cpuRenderTotal;
        double gpuTotal;
        int cpuMainSamples;
        int cpuRenderSamples;
        int gpuSamples;

        public float LastAvgFps { get; private set; }
        public float LastOnePercentLowFps { get; private set; }
        public float LastMedianMs { get; private set; }
        public float LastP95Ms { get; private set; }
        public float LastP99Ms { get; private set; }
        public int TotalSpikes => spikeCount;

        void Awake()
        {
            gameManager = GetComponent<GameManager>();
            if (performanceLabel != null)
                performanceLabel.enabled = false;
        }

        void Update()
        {
            if (performanceToggle == null || performanceLabel == null || gameManager == null)
                return;

            bool shouldDisplay =
                performanceToggle.isOn &&
                gameManager.DebugControlsAvailable &&
                gameManager.State == PlatformerRunState.Playing &&
                !gameManager.IsPaused;

            performanceLabel.enabled = shouldDisplay;

            // Do not collect statistics when disabled or paused.
            if (!shouldDisplay)
            {
                if (sampling) ResetMetrics();
                sampling = false;
                return;
            }

            if (!sampling)
            {
                sampling = true;
                ResetMetrics();
                performanceLabel.text = "Collecting performance data...";
            }

            CollectSamples();

            if (elapsed >= refreshInterval)
            {
                UpdateDisplay();
                ResetIntervalCounters();
            }
        }

        void CollectSamples()
        {
            float delta = Time.unscaledDeltaTime;
            if (delta <= 0f) return;

            float deltaMs = delta * 1000f;
            elapsed += delta;
            frameCount++;
            worstFrame = Mathf.Max(worstFrame, deltaMs);
            if (deltaMs > SpikeThresholdMs) spikeCount++;

            frameWindow[windowCursor] = deltaMs;
            windowCursor = (windowCursor + 1) % WindowCapacity;
            if (windowCount < WindowCapacity) windowCount++;

            FrameTimingManager.CaptureFrameTimings();
            uint count = FrameTimingManager.GetLatestTimings(1, timings);
            if (count == 0) return;

            FrameTiming timing = timings[0];
            AddSample(timing.cpuMainThreadFrameTime, ref cpuMainTotal, ref cpuMainSamples);
            AddSample(timing.cpuRenderThreadFrameTime, ref cpuRenderTotal, ref cpuRenderSamples);
            AddSample(timing.gpuFrameTime, ref gpuTotal, ref gpuSamples);
        }

        void ComputePercentiles(out float medianMs, out float p95Ms, out float p99Ms, out float onePercentLowFps)
        {
            if (windowCount == 0)
            {
                medianMs = p95Ms = p99Ms = onePercentLowFps = 0f;
                return;
            }
            Array.Copy(frameWindow, sortScratch, windowCount);
            Array.Sort(sortScratch, 0, windowCount);
            medianMs = sortScratch[windowCount / 2];
            p95Ms = sortScratch[Mathf.Clamp((int)(windowCount * 0.95f), 0, windowCount - 1)];
            p99Ms = sortScratch[Mathf.Clamp((int)(windowCount * 0.99f), 0, windowCount - 1)];
            onePercentLowFps = p99Ms > 0.001f ? 1000f / p99Ms : 0f;
        }

        void UpdateDisplay()
        {
            if (elapsed <= 0f || frameCount == 0) return;

            float fps = frameCount / elapsed;
            float frameTime = elapsed / frameCount * 1000f;
            ComputePercentiles(out float medianMs, out float p95Ms, out float p99Ms, out float low1Fps);

            LastAvgFps = fps;
            LastOnePercentLowFps = low1Fps;
            LastMedianMs = medianMs;
            LastP95Ms = p95Ms;
            LastP99Ms = p99Ms;

            double budget = 1000.0 / Mathf.Max(1, referenceFPS);
            int target = Application.targetFrameRate;
            string fpsColor =
                fps >= referenceFPS * 0.95f ? "#9FE4A9" :
                fps >= referenceFPS * 0.75f ? "#FFD166" : "#FF7777";

            sb.Clear();
            sb.Append("<color=").Append(fpsColor).Append(">FPS: ").Append(fps.ToString("F1"))
              .Append(" (1% Low: ").Append(low1Fps.ToString("F1")).Append(")</color>\n");
            sb.Append("Target: ").Append(target > 0 ? target.ToString() : "Default")
              .Append(" | Spikes(>33ms): ").Append(spikeCount).Append('\n');
            sb.Append("Frame: ").Append(frameTime.ToString("F1"))
              .Append(" ms | Med: ").Append(medianMs.ToString("F1"))
              .Append(" | P95: ").Append(p95Ms.ToString("F1"))
              .Append(" | P99: ").Append(p99Ms.ToString("F1")).Append('\n');
            sb.Append("Worst: ").Append(worstFrame.ToString("F1")).Append(" ms\n\n");

            sb.Append("CPU Main: "); AppendTiming(cpuMainTotal, cpuMainSamples); sb.Append('\n');
            sb.Append("CPU Render: "); AppendTiming(cpuRenderTotal, cpuRenderSamples); sb.Append('\n');
            sb.Append("GPU: "); AppendTiming(gpuTotal, gpuSamples); sb.Append("\n\n");

            sb.Append(referenceFPS).Append(" FPS budget: ").Append(budget.ToString("F1")).Append(" ms\n");
            sb.Append("CPU budget: "); AppendCpuBudget(budget); sb.Append('\n');
            sb.Append("GPU budget: "); AppendBudget(gpuTotal, gpuSamples, budget); sb.Append("\n\n");

            float managedMb = GC.GetTotalMemory(false) / (1024f * 1024f);
            float allocMb = Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f);
            int gc0 = Mathf.Max(0, GC.CollectionCount(0) - baseGc0);
            sb.Append("Managed: ").Append(managedMb.ToString("F1"))
              .Append(" MB | Alloc: ").Append(allocMb.ToString("F1"))
              .Append(" MB | GC0: ").Append(gc0).Append('\n');

            var gen = gameManager != null ? gameManager.platformGenerator : null;
            if (gen != null)
            {
                var pool = gen.ProjectilePool;
                sb.Append("Platforms: ").Append(gen.Platforms.Count)
                  .Append(" | ProjPool: ").Append(pool.ActiveCount).Append('/').Append(pool.Capacity)
                  .Append(" (Reused ").Append(pool.ReusedCount).Append(")\n");
                if (gen.PatternsActive)
                {
                    var stats = gen.PatternStats;
                    sb.Append("Patterns: ").Append(stats.PatternCoveragePercent.ToString("F0"))
                      .Append("% | Abort: ").Append(stats.patternsAborted);
                }
            }

            performanceLabel.text = sb.ToString();
        }

        void AppendTiming(double total, int samples)
        {
            if (samples == 0) { sb.Append("N/A"); return; }
            sb.Append((total / samples).ToString("F1")).Append(" ms");
        }

        void AppendBudget(double total, int samples, double budget)
        {
            if (samples == 0) { sb.Append("N/A"); return; }
            sb.Append(((total / samples) / budget * 100.0).ToString("F0")).Append('%');
        }

        void AppendCpuBudget(double budget)
        {
            if (cpuMainSamples == 0 && cpuRenderSamples == 0) { sb.Append("N/A"); return; }
            double main = cpuMainSamples > 0 ? cpuMainTotal / cpuMainSamples : 0.0;
            double render = cpuRenderSamples > 0 ? cpuRenderTotal / cpuRenderSamples : 0.0;
            sb.Append((Math.Max(main, render) / budget * 100.0).ToString("F0")).Append('%');
        }

        static void AddSample(double value, ref double total, ref int count)
        {
            if (value <= 0 || double.IsNaN(value) || double.IsInfinity(value)) return;
            total += value;
            count++;
        }

        public void ResetMetrics()
        {
            windowCursor = 0;
            windowCount = 0;
            spikeCount = 0;
            baseGc0 = GC.CollectionCount(0);
            ResetIntervalCounters();
        }

        void ResetIntervalCounters()
        {
            elapsed = 0f;
            frameCount = 0;
            worstFrame = 0f;
            cpuMainTotal = cpuRenderTotal = gpuTotal = 0;
            cpuMainSamples = cpuRenderSamples = gpuSamples = 0;
        }

        public bool ExportReport(string filePath)
        {
            try
            {
                ComputePercentiles(out float med, out float p95, out float p99, out float low1);
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                sb.Clear();
                sb.AppendLine("TreeClimb Runtime Performance Snapshot");
                sb.AppendLine($"Platform: {Application.platform} | Quality: {ClimbQualitySettings.CurrentLevel}");
                sb.AppendLine($"AvgFPS: {LastAvgFps:F1} | 1%LowFPS: {low1:F1} | Spikes(>33.3ms): {spikeCount}");
                sb.AppendLine($"FrameMs -> Median: {med:F2} | P95: {p95:F2} | P99: {p99:F2} | Worst: {worstFrame:F2}");
                sb.AppendLine($"Memory -> Managed: {GC.GetTotalMemory(false) / (1024f * 1024f):F2} MB | ProfilerAlloc: {Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f):F2} MB");
                File.WriteAllText(filePath, sb.ToString());
                return true;
            }
            catch { return false; }
        }

        void OnDisable()
        {
            sampling = false;
            ResetMetrics();
            if (performanceLabel != null)
                performanceLabel.enabled = false;
        }
    }
}
