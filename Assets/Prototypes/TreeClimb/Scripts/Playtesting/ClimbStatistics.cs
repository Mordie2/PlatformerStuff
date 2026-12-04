using System;
using System.Collections.Generic;
using UnityEngine;

namespace TreeClimb
{
    public struct DescriptiveStats
    {
        public int count;
        public float mean;
        public float median;
        public float stdDev;
        public float min;
        public float max;
        public float p10;
        public float p25;
        public float p75;
        public float p90;
        public bool isAdequateSample;
    }

    public struct ConfidenceInterval
    {
        public float estimate;
        public float lower;
        public float upper;
        public int sampleCount;
    }

    public static class ClimbStatistics
    {
        public const int DefaultMinAdequateSamples = 10;

        public static DescriptiveStats ComputeDescriptive(List<float> values, int minAdequateSamples = DefaultMinAdequateSamples)
        {
            DescriptiveStats s = default;
            if (values == null || values.Count == 0) return s;

            int n = values.Count;
            s.count = n;
            s.isAdequateSample = n >= minAdequateSamples;

            var sorted = new List<float>(values);
            sorted.Sort();

            s.min = sorted[0];
            s.max = sorted[n - 1];
            double sum = 0.0;
            for (int i = 0; i < n; i++) sum += sorted[i];
            s.mean = (float)(sum / n);

            double sq = 0.0;
            for (int i = 0; i < n; i++)
            {
                double d = sorted[i] - s.mean;
                sq += d * d;
            }
            s.stdDev = n > 1 ? (float)Math.Sqrt(sq / (n - 1)) : 0f;

            s.p10 = PercentileSorted(sorted, 0.10f);
            s.p25 = PercentileSorted(sorted, 0.25f);
            s.median = PercentileSorted(sorted, 0.50f);
            s.p75 = PercentileSorted(sorted, 0.75f);
            s.p90 = PercentileSorted(sorted, 0.90f);
            return s;
        }

        public static float PercentileSorted(List<float> sorted, float q)
        {
            int n = sorted.Count;
            if (n == 0) return 0f;
            if (n == 1) return sorted[0];
            float pos = Mathf.Clamp01(q) * (n - 1);
            int lo = Mathf.FloorToInt(pos);
            int hi = Mathf.Min(n - 1, lo + 1);
            return Mathf.Lerp(sorted[lo], sorted[hi], pos - lo);
        }

        public static ConfidenceInterval ComputeWilsonInterval(int successes, int total, float z = 1.96f)
        {
            if (total <= 0)
                return new ConfidenceInterval { estimate = 0f, lower = 0f, upper = 0f, sampleCount = 0 };

            float n = total;
            float p = Mathf.Clamp01(successes / n);
            float z2 = z * z;
            float denom = 1f + z2 / n;
            float center = (p + z2 / (2f * n)) / denom;
            float half = z * Mathf.Sqrt((p * (1f - p) + z2 / (4f * n)) / n) / denom;
            return new ConfidenceInterval
            {
                estimate = p,
                lower = Mathf.Clamp01(center - half),
                upper = Mathf.Clamp01(center + half),
                sampleCount = total
            };
        }

        public static ConfidenceInterval ComputeMedianBootstrapCI(List<float> values, int seed = 1337, int iterations = 200)
        {
            if (values == null || values.Count == 0)
                return default;
            if (values.Count == 1)
                return new ConfidenceInterval { estimate = values[0], lower = values[0], upper = values[0], sampleCount = 1 };

            var sorted = new List<float>(values);
            sorted.Sort();
            float pointMedian = PercentileSorted(sorted, 0.5f);

            int n = values.Count;
            int reps = Mathf.Clamp(iterations, 20, 500);
            var bootMedians = new List<float>(reps);
            var sample = new List<float>(n);
            var rng = new System.Random(seed);

            for (int r = 0; r < reps; r++)
            {
                sample.Clear();
                for (int i = 0; i < n; i++)
                    sample.Add(values[rng.Next(n)]);
                sample.Sort();
                bootMedians.Add(PercentileSorted(sample, 0.5f));
            }
            bootMedians.Sort();

            return new ConfidenceInterval
            {
                estimate = pointMedian,
                lower = PercentileSorted(bootMedians, 0.025f),
                upper = PercentileSorted(bootMedians, 0.975f),
                sampleCount = n
            };
        }
    }
}
