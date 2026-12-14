using System;
using UnityEditor;
using UnityEngine;

namespace TreeClimb.Editor
{
    /// <summary>
    /// Offline visual preview renderer for PatternDesignerTab in GameplayDesignerWindow.
    /// Uses its own PatternPlanner, TrunkProfile, and hash cache so previewing patterns
    /// never mutates live runtime state or advances PlatformGenerator PRNG streams.
    /// </summary>
    public sealed class PatternPreviewRenderer
    {
        readonly PatternPlanner planner = new PatternPlanner();
        readonly PlannedSequence previewSequence = new PlannedSequence();
        readonly TrunkProfile previewTrunk = new TrunkProfile();

        int previewSeed = 12345;
        int previewScore = 15000;
        float zoom = 26f;
        Vector2 pan = new Vector2(0f, 1.5f);
        bool showGrid = true;
        bool showTrunk = true;
        bool showEnvelopes = true;
        bool showReachability = true;
        bool showArrows = true;

        int lastHash;
        GameplayProfile lastProfile;
        string lastPatternId = string.Empty;
        bool forceRegenerate = true;

        public void DrawPreview(GameplayProfile profile, PatternDefinition def)
        {
            if (profile == null || def == null) return;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Visual Pattern Preview", EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                int nextSeed = EditorGUILayout.IntField("Preview Seed", previewSeed);
                if (nextSeed != previewSeed) { previewSeed = nextSeed; forceRegenerate = true; }
                if (GUILayout.Button("Randomize", GUILayout.Width(85)))
                {
                    previewSeed = UnityEngine.Random.Range(1, 999999);
                    forceRegenerate = true;
                }
                if (GUILayout.Button("Regenerate", GUILayout.Width(88)))
                {
                    forceRegenerate = true;
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                int minScore = Mathf.Max(0, def.minimumScore);
                int nextScore = Mathf.Max(0, EditorGUILayout.IntField("Preview Score", previewScore));
                if (nextScore != previewScore) { previewScore = nextScore; forceRegenerate = true; }
                if (GUILayout.Button($"Unlock ({minScore:N0})", GUILayout.Width(105)))
                {
                    previewScore = minScore;
                    forceRegenerate = true;
                }
                if (GUILayout.Button("Reset View", GUILayout.Width(85)))
                {
                    zoom = 26f;
                    pan = new Vector2(0f, 1.5f);
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                showGrid = GUILayout.Toggle(showGrid, "Grid", "Button");
                showTrunk = GUILayout.Toggle(showTrunk, "Trunk", "Button");
                showEnvelopes = GUILayout.Toggle(showEnvelopes, "Envelopes", "Button");
                showReachability = GUILayout.Toggle(showReachability, "Reachability", "Button");
                showArrows = GUILayout.Toggle(showArrows, "Path", "Button");
            }

            int hash = ComputePreviewHash(profile, def);
            if (forceRegenerate || lastProfile != profile || lastPatternId != def.id || hash != lastHash)
            {
                Regenerate(profile, def);
                lastHash = hash;
                lastProfile = profile;
                lastPatternId = def.id;
                forceRegenerate = false;
            }

            Rect canvas = GUILayoutUtility.GetRect(100f, 340f, GUILayout.ExpandWidth(true));
            HandleCanvasInput(canvas);
            DrawCanvas(canvas, profile, def);

            DrawStatistics(def);
            EditorGUILayout.EndVertical();
        }

        int ComputePreviewHash(GameplayProfile profile, PatternDefinition definition)
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + profile.GetInstanceID();
                hash = hash * 31 + (definition.id != null ? definition.id.GetHashCode() : 0);
                hash = hash * 31 + previewSeed;
                hash = hash * 31 + previewScore;
                hash = hash * 31 + (int)definition.archetype;
                hash = hash * 31 + definition.minLength;
                hash = hash * 31 + definition.maxLength;
                hash = hash * 31 + definition.geometricJitter.GetHashCode();
                hash = hash * 31 + definition.verticalSpacingMultiplier.GetHashCode();
                hash = hash * 31 + definition.verticalSpacingOverride.GetHashCode();
                hash = hash * 31 + definition.horizontalOffsetMultiplier.GetHashCode();
                hash = hash * 31 + definition.branchWidthMultiplier.GetHashCode();
                hash = hash * 31 + (int)definition.allowedPlatforms;
                hash = hash * 31 + (int)definition.directionPreference;
                hash = hash * 31 + (definition.customSteps != null ? definition.customSteps.Count : 0);
                hash = hash * 31 + profile.platforms.branchLength.GetHashCode();
                hash = hash * 31 + profile.platforms.minimumVerticalSpacing.GetHashCode();
                hash = hash * 31 + profile.platforms.maximumVerticalSpacing.GetHashCode();
                hash = hash * 31 + (int)profile.platforms.movementMode;
                hash = hash * 31 + profile.player.bounceSpeed.GetHashCode();
                hash = hash * 31 + profile.player.gravityScale.GetHashCode();
                if (GUI.changed) hash ^= Environment.TickCount;
                return hash;
            }
        }

        void Regenerate(GameplayProfile profile, PatternDefinition def)
        {
            var ctx = PlannerContext.FromProfile(profile, previewTrunk, previewSeed);
            var stage = profile.AtScore(previewScore);
            var geoRng = new System.Random(previewSeed);
            var retryRng = new System.Random(unchecked(previewSeed ^ 0x51a7f3));
            float startY = Mathf.Max(6f, ctx.firstEncounterHeight + 2f);
            int targetLen = def.archetype == PatternArchetype.Custom && def.customSteps != null && def.customSteps.Count > 0
                ? def.customSteps.Count
                : Mathf.Clamp(geoRng.Next(Mathf.Min(def.minLength, def.maxLength), Mathf.Max(def.minLength, def.maxLength) + 1), 2, 12);

            planner.PlanSequence(
                ctx, def, stage, new Vector2(0f, startY), ctx.MinimumBranchWidth, 0f, 0f,
                1, 1, targetLen, Array.Empty<Bounds>(), geoRng, retryRng, 10f, previewSequence);
        }

        void HandleCanvasInput(Rect canvas)
        {
            Event e = Event.current;
            if (!canvas.Contains(e.mousePosition)) return;
            if (e.type == EventType.ScrollWheel)
            {
                zoom = Mathf.Clamp(zoom - e.delta.y * 1.4f, 12f, 60f);
                e.Use();
                GUI.changed = true;
            }
            else if (e.type == EventType.MouseDrag && (e.button == 0 || e.button == 2))
            {
                pan.x -= e.delta.x / zoom;
                pan.y += e.delta.y / zoom;
                e.Use();
                GUI.changed = true;
            }
        }

        void DrawCanvas(Rect rect, GameplayProfile profile, PatternDefinition def)
        {
            EditorGUI.DrawRect(rect, new Color(0.11f, 0.14f, 0.16f));
            GUI.BeginClip(rect);
            Rect local = new Rect(0, 0, rect.width, rect.height);

            float startY = Mathf.Max(6f, profile.advanced.firstEncounterHeight + 2f);
            float viewCenterY = startY + 5f + pan.y;
            Vector2 ToPixel(Vector2 world)
            {
                float px = local.width * 0.5f + (world.x - pan.x) * zoom;
                float py = local.height * 0.5f - (world.y - viewCenterY) * zoom;
                return new Vector2(px, py);
            }

            if (showGrid)
            {
                Handles.color = new Color(1f, 1f, 1f, 0.06f);
                int minX = Mathf.FloorToInt(pan.x - local.width / (2f * zoom)) - 1;
                int maxX = Mathf.CeilToInt(pan.x + local.width / (2f * zoom)) + 1;
                int minY = Mathf.FloorToInt(viewCenterY - local.height / (2f * zoom)) - 1;
                int maxY = Mathf.CeilToInt(viewCenterY + local.height / (2f * zoom)) + 1;
                for (int x = minX; x <= maxX; x++)
                {
                    var a = ToPixel(new Vector2(x, minY));
                    var b = ToPixel(new Vector2(x, maxY));
                    Handles.DrawLine(a, b);
                }
                for (int y = minY; y <= maxY; y++)
                {
                    var a = ToPixel(new Vector2(minX, y));
                    var b = ToPixel(new Vector2(maxX, y));
                    Handles.DrawLine(a, b);
                }
            }

            // Play bounds
            float hl = profile.player.horizontalLimit;
            var leftTop = ToPixel(new Vector2(-hl, startY + 40f));
            var leftBot = ToPixel(new Vector2(-hl, startY - 20f));
            var rightTop = ToPixel(new Vector2(hl, startY + 40f));
            var rightBot = ToPixel(new Vector2(hl, startY - 20f));
            Handles.color = new Color(1f, 0.4f, 0.4f, 0.35f);
            Handles.DrawLine(leftTop, leftBot);
            Handles.DrawLine(rightTop, rightBot);

            // Trunk outline
            if (showTrunk)
            {
                Handles.color = new Color(0.45f, 0.31f, 0.21f, 0.38f);
                for (float y = startY - 4f; y <= startY + 24f; y += 0.5f)
                {
                    var e0 = previewTrunk.Edges(y);
                    var e1 = previewTrunk.Edges(y + 0.5f);
                    var p0 = ToPixel(new Vector2(e0.x, y));
                    var p1 = ToPixel(new Vector2(e1.x, y + 0.5f));
                    var q0 = ToPixel(new Vector2(e0.y, y));
                    var q1 = ToPixel(new Vector2(e1.y, y + 0.5f));
                    Handles.DrawLine(p0, p1);
                    Handles.DrawLine(q0, q1);
                }
            }

            // Entrance platform
            Vector2 entPos = new Vector2(0f, startY);
            float entW = Mathf.Min(profile.platforms.branchLength.x, profile.platforms.branchLength.y);
            DrawPlatformRect(ToPixel, entPos, entW, 0.25f, new Color(0.65f, 0.65f, 0.72f), "IN");

            Vector2 prevPos = entPos;
            for (int i = 0; i < previewSequence.slots.Count; i++)
            {
                var s = previewSequence.slots[i];
                if (showArrows)
                {
                    Handles.color = new Color(1f, 0.92f, 0.45f, 0.55f);
                    Handles.DrawLine(ToPixel(prevPos), ToPixel(s.position));
                }
                if (showEnvelopes && s.kind == PlannedPlatformKind.Moving)
                {
                    var envMin = ToPixel(s.sweptEnvelope.min);
                    var envMax = ToPixel(s.sweptEnvelope.max);
                    Rect envRect = Rect.MinMaxRect(envMin.x, envMax.y, envMax.x, envMin.y);
                    EditorGUI.DrawRect(envRect, new Color(0.2f, 0.8f, 0.95f, 0.16f));
                    Handles.color = new Color(0.2f, 0.85f, 1f, 0.6f);
                    Handles.DrawWireCube(envRect.center, envRect.size);
                }
                Color c = s.kind == PlannedPlatformKind.Moving ? new Color(0.25f, 0.82f, 0.95f)
                    : s.kind == PlannedPlatformKind.Breakable ? new Color(0.95f, 0.65f, 0.25f)
                    : new Color(0.45f, 0.86f, 0.48f);
                if (s.validationStatus == SlotValidationStatus.Relaxed)
                    c = Color.Lerp(c, Color.yellow, 0.35f);

                string badge = BuildBadge(i, s);
                DrawPlatformRect(ToPixel, s.position, s.branchWidth, s.branchHeight, c, badge);

                if (showReachability && s.landingInterval.isValid)
                {
                    float rLo = Mathf.Max(s.position.x - s.HalfWidth, s.landingInterval.minX);
                    float rHi = Mathf.Min(s.position.x + s.HalfWidth, s.landingInterval.maxX);
                    if (rHi > rLo)
                    {
                        var a = ToPixel(new Vector2(rLo, s.position.y + s.HalfHeight + 0.04f));
                        var b = ToPixel(new Vector2(rHi, s.position.y + s.HalfHeight + 0.04f));
                        Handles.color = Color.green;
                        Handles.DrawLine(a, b);
                    }
                }
                prevPos = s.position;
            }

            // Optional branch slots
            for (int i = 0; i < previewSequence.optionalBranchSlots.Count; i++)
            {
                var opt = previewSequence.optionalBranchSlots[i];
                if (showArrows && i == 0)
                {
                    Handles.color = new Color(0.95f, 0.45f, 0.9f, 0.55f);
                    Handles.DrawLine(ToPixel(entPos), ToPixel(opt.position));
                }
                DrawPlatformRect(ToPixel, opt.position, opt.branchWidth, opt.branchHeight, new Color(0.88f, 0.45f, 0.92f), "OPT");
            }

            GUI.EndClip();

            void DrawPlatformRect(Func<Vector2, Vector2> map, Vector2 pos, float w, float h, Color col, string label)
            {
                Vector2 pMin = map(new Vector2(pos.x - w * 0.5f, pos.y - h * 0.5f));
                Vector2 pMax = map(new Vector2(pos.x + w * 0.5f, pos.y + h * 0.5f));
                Rect r = Rect.MinMaxRect(pMin.x, pMax.y, pMax.x, pMin.y);
                if (r.height < 6f) { r.y -= (6f - r.height) * 0.5f; r.height = 6f; }
                EditorGUI.DrawRect(r, col);
                var style = EditorStyles.miniBoldLabel;
                var prevCol = GUI.contentColor;
                GUI.contentColor = Color.white;
                GUI.Label(new Rect(r.xMax + 4f, r.y - 4f, 140f, 18f), label, style);
                GUI.contentColor = prevCol;
            }
        }

        static string BuildBadge(int index, in PlannedPlatformSlot s)
        {
            string enc = string.Empty;
            if (s.requestedEncounter == PatternEncounterPreference.Spring) enc = " [SP]";
            else if (s.requestedEncounter == PatternEncounterPreference.Freeze) enc = " [FR]";
            else if (s.requestedEncounter == PatternEncounterPreference.Rocket) enc = " [RK]";
            else if (s.requestedEncounter == PatternEncounterPreference.AnyPickup) enc = " [PU]";
            else if (s.requestedEncounter == PatternEncounterPreference.ShootingEnemy) enc = " [SH]";
            else if (s.requestedEncounter == PatternEncounterPreference.MovingEnemy) enc = " [ME]";
            else if (s.requestedEncounter == PatternEncounterPreference.AnyEnemy) enc = " [E]";
            else if (s.allowEnemy && s.enemyChanceOverride > 0.35f) enc = " [e?]";
            return $"#{index + 1} w={s.branchWidth:F2}{enc}";
        }

        void DrawStatistics(PatternDefinition def)
        {
            if (previewSequence.committed)
            {
                string optText = previewSequence.optionalBranchSlots.Count > 0
                    ? $", Optional Branch={previewSequence.optionalBranchSlots.Count}" : string.Empty;
                EditorGUILayout.LabelField("Result",
                    $"Committed {previewSequence.slots.Count} slots{optText} | Retries={previewSequence.retriesUsed} | Relaxed={previewSequence.isRelaxed} | {previewSequence.planningTimeMs:F2} ms");
            }
            else
            {
                EditorGUILayout.HelpBox($"Preview failed to commit: {previewSequence.diagnosticReason}", MessageType.Warning);
            }

            if (previewSequence.warnings.Count > 0)
                EditorGUILayout.HelpBox(string.Join("\n", previewSequence.warnings), MessageType.Info);

            EditorGUILayout.LabelField(
                "Note: Preview runs the live PatternPlanner with a default TrunkProfile and no prior scene platforms.",
                EditorStyles.wordWrappedMiniLabel);
        }
    }
}
