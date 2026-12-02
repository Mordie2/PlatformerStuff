using System;
using UnityEngine;

namespace TreeClimb
{
    [Serializable]
    public class TrunkProfile
    {
        public int seed = 41;
        public Vector2 widthRange = new Vector2(3.35f, 3.95f);
        [Min(0)] public float curvature = 0.62f;
        [Min(0.001f)] public float curvatureFrequency = 0.045f;
        [Range(0, 0.5f)] public float edgeIrregularity = 0.12f;
        [Min(1)] public float taperHeight = 170f;
        [Min(2)] public float segmentHeight = 8f;
        public const int Subdivisions = 16;
        public float RowHeight => Mathf.Max(2, segmentHeight) / Subdivisions;

        // Both the mesh vertices and attachment queries use this exact piecewise-linear outline.
        public Vector2 Edges(float y)
        {
            float row = y / RowHeight;
            int index = Mathf.FloorToInt(row);
            return Vector2.Lerp(Row(index), Row(index + 1), row - index);
        }

        public float GetTrunkCenterX(float y) { var e = Edges(y); return (e.x + e.y) * 0.5f; }
        public float GetTrunkWidth(float y) { var e = Edges(y); return e.y - e.x; }

        public Vector2 Row(int index)
        {
            float y = index * RowHeight;
            float offset = (uint)seed % 10007 * 0.139f;
            float curve = Mathf.PerlinNoise(offset, y * curvatureFrequency + 101f) * 2f - 1f;
            float detail = Mathf.PerlinNoise(y * 0.56f + 36f, offset + 71f) * 2f - 1f;
            float min = Mathf.Max(0.5f, Mathf.Min(widthRange.x, widthRange.y));
            float max = Mathf.Max(min, Mathf.Max(widthRange.x, widthRange.y));
            float growth = 1f / (1f + Mathf.Max(0, y) / Mathf.Max(1f, taperHeight));
            float width = Mathf.Clamp(Mathf.Lerp(min, max, growth * 0.75f +
                Mathf.PerlinNoise(offset + 17f, y * 0.13f + 22f) * 0.25f) + detail * edgeIrregularity, min, max);
            float center = curve * curvature + detail * edgeIrregularity * 0.5f;
            return new Vector2(center - width * 0.5f, center + width * 0.5f);
        }
    }
}
