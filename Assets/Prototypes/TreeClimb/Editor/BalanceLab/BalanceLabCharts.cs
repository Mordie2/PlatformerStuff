using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TreeClimb.Editor
{
    public struct BarChartEntry
    {
        public string label;
        public float value;
        public string valueText;
        public Color color;
        public string tooltip;
    }

    public static class BalanceLabCharts
    {
        static readonly Color PanelBg = new Color(0.14f, 0.15f, 0.17f, 1f);
        static readonly Color AxisColor = new Color(0.55f, 0.58f, 0.62f, 0.7f);
        static readonly Color GridColor = new Color(0.28f, 0.30f, 0.34f, 0.4f);

        public static void DrawEmptyState(string title, string message)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            EditorGUILayout.LabelField(message, EditorStyles.wordWrappedLabel);
            EditorGUILayout.EndVertical();
        }

        public static int DrawHorizontalBarChart(string title, string unitSuffix, IReadOnlyList<BarChartEntry> entries, float widthOverride = 0f)
        {
            int clicked = -1;
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField($"{title} ({unitSuffix})", EditorStyles.boldLabel);
            if (entries == null || entries.Count == 0)
            {
                EditorGUILayout.LabelField("No data in current filter.", EditorStyles.miniLabel);
                EditorGUILayout.EndVertical();
                return -1;
            }

            float maxVal = 0.0001f;
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].value > maxVal) maxVal = entries[i].value;

            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                Rect row = GUILayoutUtility.GetRect(widthOverride > 0f ? widthOverride : 200f, 20f, GUILayout.ExpandWidth(true));
                Rect labelR = new Rect(row.x, row.y, Mathf.Min(165f, row.width * 0.35f), row.height);
                Rect valR = new Rect(row.xMax - 85f, row.y, 85f, row.height);
                Rect barBg = new Rect(labelR.xMax + 4f, row.y + 3f, Mathf.Max(20f, valR.x - labelR.xMax - 8f), row.height - 6f);

                EditorGUI.LabelField(labelR, new GUIContent(e.label, e.tooltip), EditorStyles.miniLabel);
                EditorGUI.DrawRect(barBg, PanelBg);
                float frac = Mathf.Clamp01(e.value / maxVal);
                EditorGUI.DrawRect(new Rect(barBg.x, barBg.y, barBg.width * frac, barBg.height), e.color);
                EditorGUI.LabelField(valR, string.IsNullOrEmpty(e.valueText) ? e.value.ToString("F1") : e.valueText, EditorStyles.miniLabel);

                if (Event.current.type == EventType.MouseDown && row.Contains(Event.current.mousePosition))
                {
                    clicked = i;
                    Event.current.Use();
                }
            }
            EditorGUILayout.EndVertical();
            return clicked;
        }

        public static void DrawHistogram(string title, string unitX, List<float> values, int binCount, Color barColor)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField($"{title} (n={values?.Count ?? 0})", EditorStyles.boldLabel);
            if (values == null || values.Count == 0)
            {
                EditorGUILayout.LabelField("No data in current filter.", EditorStyles.miniLabel);
                EditorGUILayout.EndVertical();
                return;
            }

            float minV = float.PositiveInfinity, maxV = float.NegativeInfinity;
            for (int i = 0; i < values.Count; i++)
            {
                if (values[i] < minV) minV = values[i];
                if (values[i] > maxV) maxV = values[i];
            }
            if (Mathf.Approximately(minV, maxV)) maxV = minV + 1f;

            int bins = Mathf.Clamp(binCount, 4, 24);
            int[] counts = new int[bins];
            int maxC = 1;
            float span = maxV - minV;
            for (int i = 0; i < values.Count; i++)
            {
                int b = Mathf.Clamp(Mathf.FloorToInt((values[i] - minV) / span * (bins - 0.001f)), 0, bins - 1);
                counts[b]++;
                if (counts[b] > maxC) maxC = counts[b];
            }

            Rect rect = GUILayoutUtility.GetRect(220f, 110f, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(rect, PanelBg);
            float bw = rect.width / bins;
            for (int b = 0; b < bins; b++)
            {
                float h = (counts[b] / (float)maxC) * (rect.height - 20f);
                Rect br = new Rect(rect.x + b * bw + 1f, rect.yMax - 14f - h, Mathf.Max(2f, bw - 2f), h);
                EditorGUI.DrawRect(br, barColor);
            }
            EditorGUI.LabelField(new Rect(rect.x + 4f, rect.yMax - 14f, rect.width * 0.5f, 14f), $"{minV:F0} {unitX}", EditorStyles.miniLabel);
            var rightAlign = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
            EditorGUI.LabelField(new Rect(rect.x + rect.width * 0.5f, rect.yMax - 14f, rect.width * 0.5f - 4f, 14f), $"{maxV:F0} {unitX}", rightAlign);
            EditorGUILayout.EndVertical();
        }

        public static void DrawSurvivalCurve(string title, IReadOnlyList<float> orderedMilestones, IReadOnlyList<float> survivalRates)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            if (orderedMilestones == null || survivalRates == null || orderedMilestones.Count < 2)
            {
                EditorGUILayout.LabelField("Need at least 2 points to draw curve.", EditorStyles.miniLabel);
                EditorGUILayout.EndVertical();
                return;
            }

            Rect rect = GUILayoutUtility.GetRect(220f, 110f, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(rect, PanelBg);
            Handles.BeginGUI();
            Handles.color = GridColor;
            for (int g = 1; g <= 3; g++)
            {
                float y = Mathf.Lerp(rect.y + 8f, rect.yMax - 16f, g / 4f);
                Handles.DrawLine(new Vector3(rect.x, y), new Vector3(rect.xMax, y));
            }
            Handles.color = new Color(0.35f, 0.85f, 0.95f, 1f);
            float minX = orderedMilestones[0];
            float maxX = Mathf.Max(minX + 1f, orderedMilestones[orderedMilestones.Count - 1]);
            for (int i = 0; i < orderedMilestones.Count - 1; i++)
            {
                float x0 = Mathf.Lerp(rect.x + 8f, rect.xMax - 8f, Mathf.InverseLerp(minX, maxX, orderedMilestones[i]));
                float x1 = Mathf.Lerp(rect.x + 8f, rect.xMax - 8f, Mathf.InverseLerp(minX, maxX, orderedMilestones[i + 1]));
                float y0 = Mathf.Lerp(rect.yMax - 16f, rect.y + 8f, Mathf.Clamp01(survivalRates[i]));
                float y1 = Mathf.Lerp(rect.yMax - 16f, rect.y + 8f, Mathf.Clamp01(survivalRates[i + 1]));
                Handles.DrawLine(new Vector3(x0, y0), new Vector3(x1, y1));
            }
            Handles.EndGUI();
            EditorGUILayout.EndVertical();
        }

        public static void DrawSpatialHeatmap(string title, string xLabel, string yLabel, IReadOnlyList<Vector2> points, Vector2 minBounds, Vector2 maxBounds, int cols, int rows, Color hotColor)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField($"{title} (n={points?.Count ?? 0})", EditorStyles.boldLabel);
            if (points == null || points.Count == 0)
            {
                EditorGUILayout.LabelField("No spatial samples available.", EditorStyles.miniLabel);
                EditorGUILayout.EndVertical();
                return;
            }

            cols = Mathf.Clamp(cols, 4, 24);
            rows = Mathf.Clamp(rows, 4, 16);
            int[,] grid = new int[cols, rows];
            int maxCell = 1;
            for (int i = 0; i < points.Count; i++)
            {
                float nx = Mathf.InverseLerp(minBounds.x, maxBounds.x, points[i].x);
                float ny = Mathf.InverseLerp(minBounds.y, maxBounds.y, points[i].y);
                int cx = Mathf.Clamp(Mathf.FloorToInt(nx * (cols - 0.001f)), 0, cols - 1);
                int cy = Mathf.Clamp(Mathf.FloorToInt(ny * (rows - 0.001f)), 0, rows - 1);
                grid[cx, cy]++;
                if (grid[cx, cy] > maxCell) maxCell = grid[cx, cy];
            }

            Rect rect = GUILayoutUtility.GetRect(220f, 130f, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(rect, PanelBg);
            float cw = rect.width / cols;
            float ch = (rect.height - 16f) / rows;
            for (int x = 0; x < cols; x++)
            {
                for (int y = 0; y < rows; y++)
                {
                    int c = grid[x, y];
                    if (c == 0) continue;
                    Color cellCol = hotColor;
                    cellCol.a = Mathf.Lerp(0.18f, 0.95f, c / (float)maxCell);
                    EditorGUI.DrawRect(new Rect(rect.x + x * cw + 1f, rect.y + (rows - 1 - y) * ch + 1f, Mathf.Max(2f, cw - 2f), Mathf.Max(2f, ch - 2f)), cellCol);
                }
            }
            EditorGUI.LabelField(new Rect(rect.x + 4f, rect.yMax - 14f, rect.width - 8f, 14f), $"X: {xLabel} [{minBounds.x:F1}..{maxBounds.x:F1}] | Y: {yLabel} [{minBounds.y:F1}..{maxBounds.y:F1}]", EditorStyles.miniLabel);
            EditorGUILayout.EndVertical();
        }
    }
}
