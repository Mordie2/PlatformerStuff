# Bark artwork guide

Open **Tree Climb > Artist Tools > Bark** with `Scenes/TreeClimb.unity` open in Edit Mode. The active bark panel shows the base texture, colour mode and valid entry counts. Scroll to **Bark library** to check assigned tiles, weights, overlays and alternatives. **Open Bark Designer** opens the Bark tab in Scenery View.

## Try a tree

1. Click **Preview** on a demo to inspect it without changing the scene. Choose **End preview** to return. **Bark Variation Demo** shows grain changes alone. **Organic Bark Demo** adds marks. **Height-Based Bark Demo** gradually changes colour, texture weights and growth with altitude.
2. Open **Preview and Diagnostics**. Click **Next blend** to centre a transition. **Mark blend limits** draws its start in turquoise and end in amber. Hide details to compare. Try the 40k through 200k shortcuts or enter an exact world height in **Jump to height**. Zoom in on the trunk.
3. To use a demo in the scene, choose **Activate** on its card. This changes the whole scenery assignment. **Restore** returns to the previous profile, and Unity Undo steps back one assignment. Save the scene only if you intend to keep the change.
4. Open **Bark Designer** and choose **Duplicate Profile** before customising a tree. Use **Active Profile** to select a custom asset. Keep Live Update on while adjusting it. **Save** writes the shared profile, affecting every scene using it.

## Build the surface

- **Base Appearance** sets the fallback texture and the shared palette. Grayscale uses shadow, highlight and grain contrast. Full Color uses the artwork tint and edge shading. Repeat height is the distance covered by one tile. Start at 16 units.
- **Texture Variation** enables a separate seed and a weighted list. Add a texture or expand its thumbnail row to rename, duplicate, move, remove or tune it. Weights of 3 and 1 give base chances of 75% and 25%. Empty, disabled and zero-weight entries are skipped. With no valid choices the base texture returns.
- Average length controls when the next texture arrives. Start around 12 units with a 4–5 unit blend. Boundaries snap to existing trunk rows and blends stop by the next boundary. Randomness varies the spacing. Keep repeat jitter small to preserve the grain scale. Horizontal jitter needs a tileable left and right edge.
- **Prevent repeats** makes one extra weighted draw when the previous raw choice matches. This slightly favours less frequent artwork and still allows repeats. Keep the seed fixed to compare edits at the same heights.
- **Detail Overlays** has an independent seed. Density controls the chance of filling each slot. Start with 0.6–0.75 density, 1.65 spacing and marks 0.6–1.2 units wide. Global and per-entry scale and opacity multiply. Limit height restricts the centre of a mark. Edge padding keeps rotated details inside the trunk. Fade distance softens marks near the viewport edges.
- **Height Variation** works independently. Each region blends from the preceding region starting at its world height. The first blends from base. Regions sort by height, the last equal start wins, and an overlapping blend ends at the next start. The final region continues upward. White tint and multipliers of 1 inherit base values. Under **Weight multipliers**, assign a texture and set 0 to exclude it or 2 to double its weight. Match the exact texture reference. Texture choices use band midpoints, details use their centre, and tint and grain follow the trunk rows.
- The production scale is approximately 100 points per world unit before bonuses and camera offset. For example, 500 units is about 50,000 points. Bark regions leave gameplay and biome thresholds alone.

## Replace the studies

The original `Art/Environment/Forest/Bark.png` stays in place. Drop new files alongside the studies in `Art/Environment/Bark/`, set the import options below, then drag them into the profile. Update any region weight references too. No atlas, array or rebuild is required.

| Asset | Suggested import |
| --- | --- |
| Variations | 512 × 1024 PNG, upward grain, seamless in both axes, Default 2D, Repeat, bilinear, mipmaps, Android ASTC 6×6 |
| Details | 128 or 256 px square PNG, soft transparent border, input alpha, Alpha Is Transparency, Clamp, bilinear, mipmaps, Android ASTC 5×5 |

Use linear masks (sRGB off) for grayscale. In Full Color use sRGB colour art, including any coloured detail artwork. Keep Read/Write off. The trunk samples one width across the silhouette. Match the base artwork's scale and contrast.

The five tile studies and eight marks are AI-assisted procedural placeholders. The repository script `Tools/generate_bark.py` uses NumPy and Pillow to draw periodic grain, grooves, knots and alpha masks. Run `python Tools/generate_bark.py Logs/BarkStudies` from the repository root with a fresh output folder to reproduce them. Unity never runs the generator during play.

## Cost and troubleshooting

Low uses the original single texture. Medium and High blend two samples per pixel on the existing trunk outline. A pooled mesh spans each visible band. Each visible mark uses a shared quad and one extra draw before batching. Medium caps marks at 8 and High at 48, with a lower profile limit available. Zooming out can thin the visible subset. Low still retains textures referenced by the loaded profile. The 13 extra textures need roughly 1.6 MiB including mipmaps with the suggested ASTC formats. Editor memory can be higher.

| Symptom | Check |
| --- | --- |
| Horizontal seam or sideways grain | Verify both edges tile, rotate the source to vertical grain and increase blend distance. |
| Recognisable repeats | Reduce the dominant weight, enable repeat prevention or increase horizontal jitter. |
| Off-trunk mark | Check transparent margins and edge padding. Use the same trunk settings as gameplay. |
| Washed out or too dark | Check sRGB, texture mode, regional tint and grain strength. |
| Missing texture or marks | Check assignment, weight, height limits, preview quality and Hide details. |
| Too many marks | Reduce density, increase spacing or lower Maximum visible. |
