using System;
using UnityEngine;

namespace TreeClimb
{
    [Serializable]
    public class BarkArtwork
    {
        public string displayName = "New artwork";
        public bool enabled = true;
        public Texture2D texture;
        [Min(0), Tooltip("Relative chance among enabled, assigned textures. Zero excludes this entry.")]
        public float weight = 1;
        [ColorUsage(false, true)] public Color tint = Color.white;
        public bool Valid => enabled && texture && weight > 0 && float.IsFinite(weight);
    }

    [Serializable]
    public sealed class BarkTile : BarkArtwork
    {
        [Range(-1, 1)] public float horizontalOffset;
        [Range(.5f, 2)] public float repeatMultiplier = 1;
        [Range(0, 2)] public float grainMultiplier = 1;
    }

    [Serializable]
    public sealed class BarkDetail : BarkArtwork
    {
        [Tooltip("Width in world units before global and regional scaling.")]
        public Vector2 scale = new Vector2(.6f, 1.1f);
        public Vector2 opacity = new Vector2(.5f, .85f);
        public bool limitHeight;
        public Vector2 heightRange = new Vector2(0, 500);
    }

    [Serializable]
    public sealed class BarkWeight
    {
        [Tooltip("Applies to any tile or detail using this artwork. Unlisted textures keep their base weight.")]
        public Texture2D texture;
        [Range(0, 5)] public float multiplier = 1;
    }

    [Serializable]
    public sealed class BarkRegion
    {
        public string displayName = "New region";
        public bool enabled = true;
        [Tooltip("World height where the transition from the previous region starts.")]
        public float startHeight;
        [Min(.01f), Tooltip("World units to blend, limited by the next region start.")]
        public float transition = 30;
        [ColorUsage(false, true)] public Color tint = Color.white;
        [Range(0, 2)] public float grain = 1;
        [Range(0, 3)] public float density = 1;
        [Range(.2f, 2)] public float scale = 1;
        public BarkWeight[] weights = Array.Empty<BarkWeight>();

        internal float Weight(Texture2D texture)
        {
            if (weights != null)
                foreach (var w in weights)
                    if (w != null && w.texture == texture) return Mathf.Clamp(w.multiplier, 0, 5);
            return 1;
        }
    }

    public enum BarkVariationMode
    {
        [InspectorName("Full Texture Blend")]
        FullTextureBlend = 0,
        [InspectorName("Continuous Grain")]
        ContinuousGrain = 1
    }

    [Serializable]
    public sealed class BarkVariation
    {
        public bool enabled;
        public int seed = 431;
        [Tooltip("Full Texture Blend transitions between complete bark textures along organic grain boundaries. Continuous Grain keeps the base bark texture as a persistent underlying grain while secondary textures add roughness and surface variation.")]
        public BarkVariationMode variationMode = BarkVariationMode.FullTextureBlend;
        [Range(0, .9f), Tooltip("In Continuous Grain mode, how strongly the persistent base bark texture anchors the primary vertical grooves.")]
        public float baseGrainStrength = .52f;
        [Range(2, 64), Tooltip("Average distance between texture transitions in world units. Longer lengths (24–48) feel more natural; keep Blend distance around 25–50% of this value.")]
        public float length = 28;
        [Range(0, .7f), Tooltip("Maximum fractional change in the distance between neighbours (0.1–0.3 recommended for steady pacing).")]
        public float randomness = .22f;
        [Range(.1f, 24), Tooltip("World units to transition between neighbouring textures, capped to fit the shortest neighbouring section. Aim for roughly 25–50% of Average length; long blends between mismatched artwork can cause ghosting.")]
        public float blendDistance = 10;
        [Range(.15f, 1), Tooltip("Controls how gradual each local column's crossfade is inside the blend region. Lower values reduce ghosting between dissimilar textures; higher values soften the transition.")]
        public float transitionSoftness = .65f;
        [Range(0, 1), Tooltip("Breaks up horizontal seams using world-space vertically elongated noise and bark grain alignment. Zero produces a pure horizontal crossfade.")]
        public float organicBoundaryStrength = .65f;
        [Range(.25f, 3), Tooltip("Vertical frequency of the world-space organic transition mask. Lower values create longer vertical tongues along the bark grain.")]
        public float transitionNoiseScale = 1;
        [Range(0, .5f), Tooltip("Random horizontal UV shift per section. Keep small (0.02–0.08) so vertical bark grooves stay aligned across transitions; large shifts misalign grain and can cause doubled grooves.")]
        public float offsetRandomness = .04f;
        [Range(0, .3f), Tooltip("Random vertical repeat-scale variation per section. Keep small (0–0.03) to preserve consistent bark grain scale.")]
        public float repeatRandomness = .02f;
        [Range(0, .2f), Tooltip("Subtle per-section brightness variation (0.01–0.03 recommended) to avoid noticeable horizontal colour bands.")]
        public float colourVariation = .02f;
        [Tooltip("Retry once if the preceding raw choice matches. Slightly favours rare textures.")]
        public bool preventImmediateRepeats = true;
        public BarkTile[] tiles = Array.Empty<BarkTile>();

        public bool details;
        public int detailSeed = 927;
        [Range(0, 1), Tooltip("Probability of filling each available slot before region adjustments.")]
        public float density = .67f;
        [Range(.5f, 12), Tooltip("Minimum distance between detail centres in world units.")]
        public float minimumSpacing = 1.65f;
        [Range(0, 1), Tooltip("Zero centres the details. One uses the entire safe width.")]
        public float horizontalDistribution = .95f;
        public Vector2 scaleRange = new Vector2(.85f, 1.15f);
        public Vector2 opacityRange = new Vector2(.7f, 1);
        public Vector2 rotationRange = new Vector2(-12, 12);
        [Range(1, 48)] public int maxVisible = 16;
        [Range(0, .5f)] public float edgePadding = .07f;
        [Range(0, 4), Tooltip("Fade details near the top and bottom of the view. Zero disables fading.")]
        public float fadeDistance;
        public BarkDetail[] overlays = Array.Empty<BarkDetail>();

        public bool heightVariation;
        public BarkRegion[] regions = Array.Empty<BarkRegion>();

        // Independent, random-access streams. No UnityEngine.Random state or traversal history.
        static float Roll(int seed, int index, int stream)
        {
            unchecked
            {
                uint h = (uint)seed ^ (uint)index * 0x9e3779b9u ^ (uint)stream * 0x85ebca6bu;
                h = (h ^ (h >> 16)) * 0x7feb352du;
                h = (h ^ (h >> 15)) * 0x846ca68bu;
                return ((h ^ (h >> 16)) >> 8) * (1f / 16777216);
            }
        }

        public readonly struct RegionMix
        {
            public readonly BarkRegion from, to;
            public readonly float amount;
            public RegionMix(BarkRegion a, BarkRegion b, float t) { from = a; to = b; amount = t; }
            public Color Tint => Color.Lerp(from?.tint ?? Color.white, to?.tint ?? Color.white, amount);
            public float Grain => Mathf.Lerp(from?.grain ?? 1, to?.grain ?? 1, amount);
            public float Density => Mathf.Lerp(from?.density ?? 1, to?.density ?? 1, amount);
            public float Scale => Mathf.Lerp(from?.scale ?? 1, to?.scale ?? 1, amount);
            public float Weight(Texture2D tex) => Mathf.Lerp(from?.Weight(tex) ?? 1, to?.Weight(tex) ?? 1, amount);
        }

        public RegionMix Region(float y)
        {
            if (!heightVariation || regions == null) return default;
            BarkRegion a = null, b = null;
            float next = float.PositiveInfinity;
            foreach (var r in regions)
            {
                if (r == null || !r.enabled || !float.IsFinite(r.startHeight)) continue;
                if (r.startHeight > y) next = Mathf.Min(next, r.startHeight);
                else if (b == null || r.startHeight >= b.startHeight)
                {
                    if (b != null && r.startHeight > b.startHeight) a = b;
                    b = r;
                }
                else if (a == null || r.startHeight >= a.startHeight) a = r;
            }
            if (b == null) return default;
            float transition = float.IsFinite(b.transition) ? Mathf.Max(.01f, b.transition) : .01f;
            float duration = Mathf.Min(transition, next - b.startHeight);
            return new RegionMix(a, b, Mathf.SmoothStep(0, 1, (y - b.startHeight) / duration));
        }

        static float Weight(BarkArtwork art, float y, RegionMix region)
        {
            if (art == null || !art.Valid) return 0;
            if (art is BarkDetail d && d.limitHeight &&
                (y < Mathf.Min(d.heightRange.x, d.heightRange.y) || y > Mathf.Max(d.heightRange.x, d.heightRange.y))) return 0;
            return Mathf.Min(art.weight, 1e12f) * region.Weight(art.texture);
        }

        static T Pick<T>(T[] items, float y, RegionMix region, float roll) where T : BarkArtwork
        {
            if (items == null) return null;
            float total = 0;
            foreach (var entry in items) total += Weight(entry, y, region);
            if (!(total > 0)) return null;
            float target = total * roll;
            T last = null;
            foreach (var entry in items)
            {
                float w = Weight(entry, y, region);
                if (w <= 0) continue;
                last = entry;
                if ((target -= w) < 0) return entry;
            }
            return last;
        }

        public bool HasTiles
        {
            get
            {
                if (enabled && tiles != null)
                    foreach (var t in tiles) if (t != null && t.Valid) return true;
                return false;
            }
        }

        // Snap each band start to an existing silhouette row. Jitter stays below half a cell.
        int Rows(float step) => Mathf.Max(4, Mathf.RoundToInt((float.IsFinite(length) ? Mathf.Clamp(length, 2, 64) : 13) / step));
        public int StartRow(int index, float step)
        {
            int rows = Rows(step);
            int spread = Mathf.FloorToInt(rows * Mathf.Clamp(randomness, 0, .7f) * .5f);
            return index * rows + Mathf.RoundToInt((2 * Roll(seed, index, 1) - 1) * spread);
        }

        public int Band(float y, float step)
        {
            int n = Mathf.FloorToInt(y / (step * Rows(step)));
            if (y < StartRow(n, step) * step) return n - 1;
            return y >= StartRow(n + 1, step) * step ? n + 1 : n;
        }

        public float BandMidpoint(int n, float step) => (StartRow(n, step) + StartRow(n + 1, step)) * (.5f * step);

        public float BlendLength(int n, float step) => Mathf.Clamp(float.IsFinite(blendDistance) ? blendDistance : 10, .1f,
            (StartRow(n + 1, step) - StartRow(n, step)) * step);

        public static float SmootherStep(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }

        public Vector4 BlendParameters()
        {
            float softness = float.IsFinite(transitionSoftness) ? Mathf.Clamp(transitionSoftness, .15f, 1f) : .65f;
            float organic = float.IsFinite(organicBoundaryStrength) ? Mathf.Clamp01(organicBoundaryStrength) : .65f;
            float noiseScale = float.IsFinite(transitionNoiseScale) ? Mathf.Clamp(transitionNoiseScale, .25f, 3f) : 1f;
            float baseStrength = variationMode == BarkVariationMode.ContinuousGrain && float.IsFinite(baseGrainStrength)
                ? Mathf.Clamp(baseGrainStrength, 0f, .9f)
                : 0f;
            return new Vector4(softness, organic, noiseScale, baseStrength);
        }

        public struct Sample
        {
            public BarkTile tile;
            public Vector4 uv;
            public Color tint;
        }

        BarkTile Choose(int n, float step, int stream)
        {
            float y = BandMidpoint(n, step);
            return Pick(tiles, y, Region(y), Roll(seed, n, stream));
        }

        public Sample Evaluate(int n, float step)
        {
            var tile = enabled ? Choose(n, step, 2) : null;
            if (tile != null && preventImmediateRepeats && Choose(n - 1, step, 2)?.texture == tile.texture)
                tile = Choose(n, step, 3);
            if (tile == null) return new Sample { uv = new Vector4(0, 1, 1, 0), tint = Color.white };
            float shift = tile.horizontalOffset + (Roll(seed, n, 4) * 2 - 1) * Mathf.Clamp(offsetRandomness, 0, .5f);
            float repeat = Mathf.Clamp(tile.repeatMultiplier, .5f, 2) *
                (1 + (Roll(seed, n, 5) * 2 - 1) * Mathf.Clamp(repeatRandomness, 0, .3f));
            return new Sample
            {
                tile = tile,
                uv = new Vector4(shift, 1 / repeat, Mathf.Clamp(tile.grainMultiplier, 0, 2), 0),
                tint = tile.tint * (1 + (Roll(seed, n, 6) * 2 - 1) * Mathf.Clamp(colourVariation, 0, .2f))
            };
        }

        public float Pitch => 1.5f * (float.IsFinite(minimumSpacing) ? Mathf.Clamp(minimumSpacing, .5f, 12) : 1.65f);
        public struct Placement
        {
            public BarkDetail art;
            public Vector2 position, size;
            public float angle, radiusY;
            public Color colour;
        }

        float Range(Vector2 limits, int n, int stream) => Mathf.Lerp(limits.x, limits.y, Roll(detailSeed, n, stream));

        public bool Place(int n, TrunkProfile trunk, out Placement p)
        {
            p = default;
            if (!details) return false;
            float y = (n + .5f + (Roll(detailSeed, n, 1) - .5f) / 3) * Pitch;
            var region = Region(y);
            if (Roll(detailSeed, n, 2) >= Mathf.Clamp01(density * region.Density)) return false;
            var d = Pick(overlays, y, region, Roll(detailSeed, n, 3));
            if (d == null) return false;
            float w = Mathf.Clamp(Range(scaleRange, n, 4) * Range(d.scale, n, 5) * region.Scale, .05f, 4);
            float h = w * d.texture.height / d.texture.width;
            float angle = Range(rotationRange, n, 6);
            if (!float.IsFinite(w) || !float.IsFinite(angle)) return false;
            float c = Mathf.Abs(Mathf.Cos(angle * Mathf.Deg2Rad)), s = Mathf.Abs(Mathf.Sin(angle * Mathf.Deg2Rad));
            float rx = (w * c + h * s) * .5f, ry = (h * c + w * s) * .5f;
            float fit = Mathf.Min(1, Pitch * .33f / ry);
            ry *= fit;
            // Intersect all piecewise-linear trunk rows touched by the rotated rectangle.
            float left = float.NegativeInfinity, right = float.PositiveInfinity;
            int last = Mathf.CeilToInt((y + ry) / trunk.RowHeight);
            for (int i = Mathf.FloorToInt((y - ry) / trunk.RowHeight); i <= last; i++)
            {
                var e = trunk.Row(i);
                left = Mathf.Max(left, e.x);
                right = Mathf.Min(right, e.y);
            }
            float half = (right - left) * .5f - Mathf.Clamp(edgePadding, 0, .5f);
            if (half <= .025f) return false;
            fit = Mathf.Min(fit, half / rx);
            float x = (left + right) * .5f + (Roll(detailSeed, n, 7) * 2 - 1) *
                (half - rx * fit) * Mathf.Clamp01(horizontalDistribution);
            Color tint = d.tint * region.Tint;
            tint.a = Mathf.Clamp01(d.tint.a * Range(opacityRange, n, 8) * Range(d.opacity, n, 9));
            p = new Placement { art = d, position = new Vector2(x, y), angle = angle,
                size = new Vector2(w, h) * fit, radiusY = ry, colour = tint };
            return tint.a > 0;
        }
    }
}
