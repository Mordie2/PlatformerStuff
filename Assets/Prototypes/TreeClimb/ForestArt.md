# TreeClimb forest art

Open **TreeClimb.unity** in portrait. Select **Climb Environment** to preview the trunk and forest in the Game view. Change **Trunk → Seed**, or use **Preview Next Forest Seed** in the component menu. The generator on **Platforms** has its own layout seed. Set both seeds to fixed values to reproduce a shot.

| To change | Where to edit |
| --- | --- |
| Trunk width, taper, bends and edge detail | **Climb Environment → Trunk**. Width and segment height use world units. The width approaches the lower bound as height increases. |
| Bark | Replace **Bark Texture** with a seamless grayscale tile. Vertical grain runs along texture Y. Dark pixels form grooves and warm highlights come from **Bark Light**. |
| Forest and canopy | Assign repeating grayscale textures to **Far Forest**, **Middle Forest** and **Near Forest**. White shows the layer colour, black reveals the sky. Use Repeat wrapping on both axes, linear sampling and mipmaps. The three parallax values control vertical scrolling from far to near. |
| Altitude and atmosphere | Adjust **Canopy Heights**, sky colours and layer colours. Height blends continuously over the configured range. |
| Playable branches | **Platforms → Platform Visuals** controls generated landing width, art thickness, preferred bark overlap and directional bias. Narrow or hard-to-reach placements can use a deeper attachment. |
| Landing and attachment | Put the sprite pivot at the center of the landing line. Set Pixels Per Unit to the visible width in pixels. Enter the signed root offset from this pivot as a fraction of visible width. The wooden art has its bare end on the right. The moving art has its narrow end on the left. Weak and broken sprites should use matching root conventions. |

**Show Generation Gizmos** draws sampled trunk edges, centerline and segment boundaries in Scene view. In Play Mode it also shows attachment points, collision tops and moving envelopes. The thin wooden support behind a moving platform extends when its root travels beyond the bark. Its collider stays on the moving surface.

**Tree Climb → Verify Forest and Capture** exercises three seeded runs, rapid ascent, a downward camera jump and cleanup. It writes portrait screenshots and results to `Logs/TreeClimbForest/`. **Verify in Play Mode** runs the existing gameplay regression.
