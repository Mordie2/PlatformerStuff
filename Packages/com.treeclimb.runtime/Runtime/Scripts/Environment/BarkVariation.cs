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
            {
                foreach (var entry in weights)
                {
                    if (entry != null && entry.texture == texture)
                        return Mathf.Clamp(entry.multiplier, 0, 5);
                }
            }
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

    /// <summary>
    /// Deterministic, random-access procedural bark variation and detail overlay placement.
    /// Evaluates band boundaries, tile selection, regional tints, and surface details purely from
    /// world height and seed hashes so preview and runtime stay identical and independent of gameplay RNG.
    /// </summary>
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

        // Stateless hash-based PRNG (Murmur-style finalizer) returning [0, 1).
        // Independent of UnityEngine.Random and traversal history so any height can be sampled randomly.
        static float Roll(int seed, int index, int stream)
        {
            unchecked
            {
                uint hash = (uint)seed ^ (uint)index * 0x9e3779b9u ^ (uint)stream * 0x85ebca6bu;
                hash = (hash ^ (hash >> 16)) * 0x7feb352du;
                hash = (hash ^ (hash >> 15)) * 0x846ca68bu;
                return ((hash ^ (hash >> 16)) >> 8) * (1f / 16777216);
            }
        }

        public readonly struct RegionMix
        {
            public readonly BarkRegion from;
            public readonly BarkRegion to;
            public readonly float amount;

            public RegionMix(BarkRegion previousRegion, BarkRegion currentRegion, float blendAmount)
            {
                from = previousRegion;
                to = currentRegion;
                amount = blendAmount;
            }

            public Color Tint => Color.Lerp(from?.tint ?? Color.white, to?.tint ?? Color.white, amount);
            public float Grain => Mathf.Lerp(from?.grain ?? 1, to?.grain ?? 1, amount);
            public float Density => Mathf.Lerp(from?.density ?? 1, to?.density ?? 1, amount);
            public float Scale => Mathf.Lerp(from?.scale ?? 1, to?.scale ?? 1, amount);
            public float Weight(Texture2D texture) => Mathf.Lerp(from?.Weight(texture) ?? 1, to?.Weight(texture) ?? 1, amount);
        }

        public RegionMix Region(float worldY)
        {
            if (!heightVariation || regions == null)
            {
                return default;
            }

            BarkRegion previousRegion = null;
            BarkRegion activeRegion = null;
            float nextRegionStart = float.PositiveInfinity;

            foreach (BarkRegion region in regions)
            {
                if (region == null || !region.enabled || !float.IsFinite(region.startHeight))
                {
                    continue;
                }

                if (region.startHeight > worldY)
                {
                    nextRegionStart = Mathf.Min(nextRegionStart, region.startHeight);
                }
                else if (activeRegion == null || region.startHeight >= activeRegion.startHeight)
                {
                    if (activeRegion != null && region.startHeight > activeRegion.startHeight)
                    {
                        previousRegion = activeRegion;
                    }

                    activeRegion = region;
                }
                else if (previousRegion == null || region.startHeight >= previousRegion.startHeight)
                {
                    previousRegion = region;
                }
            }

            if (activeRegion == null)
            {
                return default;
            }

            float transitionHeight =
                float.IsFinite(activeRegion.transition)
                    ? Mathf.Max(.01f, activeRegion.transition)
                    : .01f;

            float clampedDuration = Mathf.Min(transitionHeight, nextRegionStart - activeRegion.startHeight);
            float blendProgress = Mathf.SmoothStep(0, 1, (worldY - activeRegion.startHeight) / clampedDuration);

            return new RegionMix(previousRegion, activeRegion, blendProgress);
        }

        static float Weight(BarkArtwork artwork, float worldY, RegionMix region)
        {
            if (artwork == null || !artwork.Valid) return 0;
            if (artwork is BarkDetail detail && detail.limitHeight &&
                (worldY < Mathf.Min(detail.heightRange.x, detail.heightRange.y) ||
                 worldY > Mathf.Max(detail.heightRange.x, detail.heightRange.y)))
                return 0;
            return Mathf.Min(artwork.weight, 1e12f) * region.Weight(artwork.texture);
        }

        static T Pick<T>(T[] items, float worldY, RegionMix region, float roll) where T : BarkArtwork
        {
            if (items == null) return null;
            float totalWeight = 0;
            foreach (var entry in items) totalWeight += Weight(entry, worldY, region);
            if (!(totalWeight > 0)) return null;
            float remaining = totalWeight * roll;
            T lastValid = null;
            foreach (var entry in items)
            {
                float entryWeight = Weight(entry, worldY, region);
                if (entryWeight <= 0) continue;
                lastValid = entry;
                if ((remaining -= entryWeight) < 0) return entry;
            }
            return lastValid;
        }

        public bool HasTiles
        {
            get
            {
                if (enabled && tiles != null)
                {
                    foreach (var tile in tiles)
                    {
                        if (tile != null && tile.Valid) return true;
                    }
                }
                return false;
            }
        }

        // Snap each band start to an existing trunk silhouette row. Jitter stays below half a cell.
        int RowsPerBand(float rowHeight) =>
            Mathf.Max(4, Mathf.RoundToInt((float.IsFinite(length) ? Mathf.Clamp(length, 2, 64) : 13) / rowHeight));

        public int StartRow(int bandIndex, float rowHeight)
        {
            int rowsPerBand = RowsPerBand(rowHeight);
            int maxJitterRows = Mathf.FloorToInt(rowsPerBand * Mathf.Clamp(randomness, 0, .7f) * .5f);
            return bandIndex * rowsPerBand + Mathf.RoundToInt((2 * Roll(seed, bandIndex, 1) - 1) * maxJitterRows);
        }

        public int Band(float worldY, float rowHeight)
        {
            int approximateBand = Mathf.FloorToInt(worldY / (rowHeight * RowsPerBand(rowHeight)));
            if (worldY < StartRow(approximateBand, rowHeight) * rowHeight) return approximateBand - 1;
            return worldY >= StartRow(approximateBand + 1, rowHeight) * rowHeight ? approximateBand + 1 : approximateBand;
        }

        public float BandMidpoint(int bandIndex, float rowHeight) =>
            (StartRow(bandIndex, rowHeight) + StartRow(bandIndex + 1, rowHeight)) * (.5f * rowHeight);

        public float BlendLength(int bandIndex, float rowHeight) =>
            Mathf.Clamp(
                float.IsFinite(blendDistance) ? blendDistance : 10,
                .1f,
                (StartRow(bandIndex + 1, rowHeight) - StartRow(bandIndex, rowHeight)) * rowHeight);

        public static float SmootherStep(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }

        // Packed into _BarkBlendParams: x=softness, y=organicBoundary, z=noiseScale, w=continuousBaseGrain.
        public Vector4 BlendParameters()
        {
            float softness = float.IsFinite(transitionSoftness) ? Mathf.Clamp(transitionSoftness, .15f, 1f) : .65f;
            float organicStrength = float.IsFinite(organicBoundaryStrength) ? Mathf.Clamp01(organicBoundaryStrength) : .65f;
            float noiseScale = float.IsFinite(transitionNoiseScale) ? Mathf.Clamp(transitionNoiseScale, .25f, 3f) : 1f;
            float baseStrength = variationMode == BarkVariationMode.ContinuousGrain && float.IsFinite(baseGrainStrength)
                ? Mathf.Clamp(baseGrainStrength, 0f, .9f)
                : 0f;
            return new Vector4(softness, organicStrength, noiseScale, baseStrength);
        }

        public struct Sample
        {
            public BarkTile tile;
            public Vector4 uv;
            public Color tint;
        }

        BarkTile ChooseTile(int bandIndex, float rowHeight, int stream)
        {
            float midpointY = BandMidpoint(bandIndex, rowHeight);
            return Pick(tiles, midpointY, Region(midpointY), Roll(seed, bandIndex, stream));
        }

        public Sample Evaluate(int bandIndex, float rowHeight)
        {
            var tile = enabled ? ChooseTile(bandIndex, rowHeight, 2) : null;
            if (tile != null && preventImmediateRepeats && ChooseTile(bandIndex - 1, rowHeight, 2)?.texture == tile.texture)
                tile = ChooseTile(bandIndex, rowHeight, 3);
            if (tile == null) return new Sample { uv = new Vector4(0, 1, 1, 0), tint = Color.white };
            float horizontalShift = tile.horizontalOffset + (Roll(seed, bandIndex, 4) * 2 - 1) * Mathf.Clamp(offsetRandomness, 0, .5f);
            float verticalRepeat = Mathf.Clamp(tile.repeatMultiplier, .5f, 2) *
                (1 + (Roll(seed, bandIndex, 5) * 2 - 1) * Mathf.Clamp(repeatRandomness, 0, .3f));
            return new Sample
            {
                tile = tile,
                uv = new Vector4(horizontalShift, 1 / verticalRepeat, Mathf.Clamp(tile.grainMultiplier, 0, 2), 0),
                tint = tile.tint * (1 + (Roll(seed, bandIndex, 6) * 2 - 1) * Mathf.Clamp(colourVariation, 0, .2f))
            };
        }

        public float Pitch => 1.5f * (float.IsFinite(minimumSpacing) ? Mathf.Clamp(minimumSpacing, .5f, 12) : 1.65f);

        public struct Placement
        {
            public BarkDetail art;
            public Vector2 position;
            public Vector2 size;
            public float angle;
            public float radiusY;
            public Color colour;
        }

        float RollRange(Vector2 limits, int slotIndex, int stream) =>
            Mathf.Lerp(limits.x, limits.y, Roll(detailSeed, slotIndex, stream));

        public bool Place(int slotIndex, TrunkProfile trunk, out Placement placement)
        {
            placement = default;

            if (!details)
            {
                return false;
            }


            // Determine vertical slot position and evaluate density + overlay choice

            float worldY = (slotIndex + .5f + (Roll(detailSeed, slotIndex, 1) - .5f) / 3) * Pitch;
            RegionMix region = Region(worldY);

            if (Roll(detailSeed, slotIndex, 2) >= Mathf.Clamp01(density * region.Density))
            {
                return false;
            }

            BarkDetail detail = Pick(overlays, worldY, region, Roll(detailSeed, slotIndex, 3));

            if (detail == null)
            {
                return false;
            }


            // Compute rotated bounding extents for this overlay

            float combinedScale =
                RollRange(scaleRange, slotIndex, 4) *
                RollRange(detail.scale, slotIndex, 5) *
                region.Scale;

            float width = Mathf.Clamp(combinedScale, .05f, 4);
            float height = width * detail.texture.height / detail.texture.width;
            float angleDegrees = RollRange(rotationRange, slotIndex, 6);

            if (!float.IsFinite(width) || !float.IsFinite(angleDegrees))
            {
                return false;
            }

            float cosAngle = Mathf.Abs(Mathf.Cos(angleDegrees * Mathf.Deg2Rad));
            float sinAngle = Mathf.Abs(Mathf.Sin(angleDegrees * Mathf.Deg2Rad));
            float halfExtentX = (width * cosAngle + height * sinAngle) * .5f;
            float halfExtentY = (height * cosAngle + width * sinAngle) * .5f;

            float fitScale = Mathf.Min(1, Pitch * .33f / halfExtentY);
            halfExtentY *= fitScale;


            // Intersect all piecewise-linear trunk rows touched by the rotated rectangle
            // so the overlay stays cleanly inside the bark silhouette.

            float trunkLeft = float.NegativeInfinity;
            float trunkRight = float.PositiveInfinity;
            int firstRow = Mathf.FloorToInt((worldY - halfExtentY) / trunk.RowHeight);
            int lastRow = Mathf.CeilToInt((worldY + halfExtentY) / trunk.RowHeight);

            for (int row = firstRow; row <= lastRow; row++)
            {
                Vector2 rowEdges = trunk.Row(row);
                trunkLeft = Mathf.Max(trunkLeft, rowEdges.x);
                trunkRight = Mathf.Min(trunkRight, rowEdges.y);
            }

            float availableHalfWidth = (trunkRight - trunkLeft) * .5f - Mathf.Clamp(edgePadding, 0, .5f);

            if (availableHalfWidth <= .025f)
            {
                return false;
            }


            // Place horizontally within the safe corridor and compute final tint/opacity

            fitScale = Mathf.Min(fitScale, availableHalfWidth / halfExtentX);

            float normalizedOffset = Roll(detailSeed, slotIndex, 7) * 2 - 1;
            float maxHorizontalTravel = availableHalfWidth - halfExtentX * fitScale;
            float worldX = (trunkLeft + trunkRight) * .5f + normalizedOffset * maxHorizontalTravel * Mathf.Clamp01(horizontalDistribution);

            Color tint = detail.tint * region.Tint;
            tint.a = Mathf.Clamp01(
                detail.tint.a *
                RollRange(opacityRange, slotIndex, 8) *
                RollRange(detail.opacity, slotIndex, 9)
            );

            placement = new Placement
            {
                art = detail,
                position = new Vector2(worldX, worldY),
                angle = angleDegrees,
                size = new Vector2(width, height) * fitScale,
                radiusY = halfExtentY,
                colour = tint
            };

            return tint.a > 0;
        }
    }
}
