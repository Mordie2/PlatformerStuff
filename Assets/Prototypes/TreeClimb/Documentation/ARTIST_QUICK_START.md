# TreeClimb — Artist Quick Start Guide

Welcome to **TreeClimb**! This guide covers where all visual assets live, which Unity tools to use, and how to replace temporary or existing artwork safely without breaking gameplay.

---

## 1. Getting Started

- **Required Unity Version**: `6000.3.25f1` (open via Unity Hub).
- **Main Scene**: `Assets/Prototypes/TreeClimb/Scenes/TreeClimb.unity`.
  - Quick shortcut in Unity's top menu bar: **`Tree Climb > Open TreeClimb Scene`** (`Ctrl+Shift+T`).
- **Play Mode**: Press Unity's **Play** button (`Ctrl+P`) to test the game immediately in portrait aspect (`9:16` / `720×1280` recommended in the Game view).
- **Your Main Hub**: Open **`Tree Climb > Artist Tools`**.
  - When the window is narrow, use the page menu at the top. Widen it to show the tabs.

### Find and replace artwork

1. **Overview** shows the active scene, scenery and gameplay profiles, quality, bark features and placeholder count. Click a profile to inspect it. Open the TreeClimb scene if scene links are unavailable.
2. **Artwork** groups the assets by use. Pick a category or search **All artwork** by name, file, type or status. Try `placeholder` or `missing`. An assignment describes a specific slot or prefab. A file can still be used elsewhere. Placeholder labels follow known source paths, so replacing a PNG in place can leave that label visible.
3. Expand **Location and import** for the path and texture settings. **Ping** highlights the file, **Select** opens it in the Inspector and **Folder** selects its directory. The last button selects the object, prefab or profile that uses the artwork. Use **Refresh** to rescan after importing files.
4. **Environment** opens Scenery View at the lower forest, transition, canopy or open sky. Set transition heights under **Canopy** and change the horizon texture under **Sky > Distant Canopy**.
5. **Audio** opens the sound design, drag-and-drop variation/layer editor, category mixer, and live event monitor. See [Audio Guide](AUDIO_GUIDE.md) for importing, auditioning, and Play Mode mixing.
6. **Guides** links to the artwork, audio, project, branch and performance notes. **Project folders** is also available on Overview.

### Try bark without changing the scene

In Edit Mode, choose **Bark > Organic Bark Demo > Preview**. Compare the trunk at several heights, then choose **End preview**. **Select** simply highlights the profile. **Activate** assigns the entire scenery profile to the scene. To switch back, use **Restore** in the same window or Unity Undo. Save the scene only to keep a changed assignment.

**Open Bark Designer** edits the assigned profile. Duplicate it before making custom artwork changes. Restoring an assignment does not undo edits to shared assets. See the [bark artwork guide](BARK_ARTWORK_GUIDE.md) for tile and detail specifications, height rules and preview controls.

---

## 2. Where Everything Is

All TreeClimb files live inside **`Assets/Prototypes/TreeClimb/`**:

| Folder | What's Inside | Who Edits It |
|---|---|---|
| **`Art/`** | All source textures, sprites, fonts, and visual materials (`Enemies/`, `Platforms/`, `Powerups/`, `Environment/Forest/`, `Environment/Canopy/`, `Environment/Sky/`, `UI/`, `VFX/`, `Shared/`). | **Artist primary workspace** |
| **`Prefabs/`** | Reusable game objects (`Platforms/`, `Enemies/`, `UI/`, `VFX/`). | **Artist** (visuals/particles) & Developer |
| **`Audio/`** | Audio assets and `Audio/Mixers/TreeClimbAudioMixer.mixer` (SFX subfolders created on demand). | **Sound Designer / Artist** |
| **`Configuration/Audio/`** | Audio profiles (`DefaultAudioProfile.asset` maps gameplay events, layers, loops, and category mix levels). | **Sound Designer** (via Artist Tools > Audio) |
| **`Configuration/Environment/`** | Environment & atmosphere profiles (`Test.asset` is the **active** live scenery profile; `Init.asset` is an automated test fixture). | **Artist** (via Scenery View) |
| **`Configuration/Gameplay/`** | Gameplay balance & difficulty profiles (`DefaultGameplay.asset` is active production; `SandboxGameplay.asset`, `Test.asset`, `BaselineOriginalGameplay.asset`, `Candidates/` are reference/test presets). | **Developer** (coordinate before editing) |
| **`Configuration/LegacyPresets/`** | Old `ClimbEnvironment` presets (`test.preset`, `test2.preset`, `test3.preset`) kept only for legacy import. | Read-only / legacy |
| **`Scenes/`** | `TreeClimb.unity` — the main playable scene. | Shared (save carefully) |
| **`Shaders/`** | `TreeScenery.shader`, `SkyAtmosphere.cginc`, and `TreeScenery_Test.mat` (preview material). | **Developer** |
| **`Scripts/`** & **`Editor/`** | C# gameplay code and custom Unity Editor tools. | **Developer** |
| **`Playtesting/`** | Automated AI playtesting agent profiles (`Agents/*.asset`). | **Developer / QA** |
| **`Documentation/`** | This guide plus technical architecture and balance notes. | Shared |

> **Root `Assets/` note**: `Assets/Settings/` (URP render pipelines) and `Assets/InputSystem_Actions.inputactions` are project-wide technical assets — leave them untouched. `Assets/_Recovery/` holds local Unity crash-recovery data (ignored by Git) and `Assets/Resources/` is a retained empty folder.

---

## 3. Replacing Artwork Safely

You can replace almost all visual artwork through Inspector slots or by replacing source PNGs in `Art/` — no coding is needed.

### Golden Rule: Preserve Sprite Bounds & Pivot
Gameplay jump spacing, branch attachment to the trunk, and enemy hitboxes rely on each sprite's **world-space bounds** (`Pixels Per Unit` + image dimensions) and **normalized Pivot**.
- Keep the same **aspect ratio**, **Pixels Per Unit**, and **Pivot** when replacing an existing PNG in place, **or** verify the sprite's size in the prefab/scene without resizing `BoxCollider2D`.
- Never resize `BoxCollider2D` components when swapping artwork unless coordinated with a developer.

### Concrete Replacement Workflows

1. **Enemies (Caterpillar, Bee, Wasp)**
   - **Artwork**: `Art/Enemies/PlatformEnemy.png` (Caterpillar), `FlyingEnemy.png` (Bee), `ShootingEnemy.png` (Wasp).
   - **Prefabs**: `Prefabs/Enemies/StaticEnemy.prefab`, `MovingEnemy.prefab`, `ShootingEnemy.prefab`.
   - **How to replace**: Replace the PNG in `Art/Enemies/` (keeping pivot & PPU), **or** import a new PNG into `Art/Enemies/`, open the enemy prefab, and assign the new sprite to its `SpriteRenderer > Sprite` field. Do not alter the `BoxCollider2D` or `PlatformEnemy` tuning fields.
   - *Note*: The Wasp (`ShootingEnemy`) temporarily tints `SpriteRenderer.color` yellow/white as a telegraph right before firing, and all enemies tint cyan when frozen.

2. **Platforms / Branches**
   - **Artwork**: `Art/Platforms/Branch platform normal.png`, `Branch platform weak.png`, `Branch platform broken.png`, and `moving platform sketch.png` (placeholder sketch).
   - **Where assigned**:
     - Base prefab: `Prefabs/Platforms/Branch.prefab`.
     - Runtime variant sprites: Select **`PlatformGenerator`** in `TreeClimb.unity` (or click **Generator** under **Artwork > Platforms**) -> expand **Branch Sprites (`Art/Platforms/`)** to assign `normalPlatformSprite`, `movingPlatformSprite`, `weakPlatformSprite`, and `brokenPlatformSprite`.
   - **Important**: Keep the wood-socket pivot aligned so branches visually connect cleanly to the trunk (`branchRoot` / `movingRoot`).

3. **Powerups (Spring, Freeze, Rocket)**
   - **Artwork**: `Art/Powerups/Spring powerup.png`, `Freeze powerup.png`, `Rocket powerup.png`.
   - **Where assigned**: Select **`PlatformGenerator`** in `TreeClimb.unity` -> **Powerup Sprites (`Art/Powerups/`)** (`springPowerupSprite`, `freezePowerupSprite`, `rocketPowerupSprite`).

4. **Player & Enemy Projectile (Current Placeholders)**
   - Both currently use `Art/Shared/Square.png` (`FlatSprite.mat` is the shared unlit material).
   - **Player**: Click **Player** on the **Artwork > Player** card to select the player's visual child `SpriteRenderer` and assign your character sprite without touching the parent `PlayerController` or `BoxCollider2D`.
   - **Enemy Projectile**: Open `Prefabs/Enemies/EnemyProjectile.prefab` and assign a dedicated projectile sprite on its `SpriteRenderer`.

5. **Environment (Trunk, Forest, Canopy, Sky)**
   - **Artwork**:
     - `Art/Environment/Forest/`: `Bark.png`, `DistantWoods.png`, `ForestTrunks.png`, `CanopyFronds.png`.
     - `Art/Environment/Bark/` contains tileable `Variations/` and transparent `Details/`.
     - `Art/Environment/Canopy/`: `testcanopy2.png` (**active**), plus two unused alternatives (`testcanopy.png`, `Layered Misty Forest Canopy.png`).
     - `Art/Environment/Sky/`: `cloud day.png`.
   - **Where assigned**: Open **`Tree Climb > Scenery View`** (see Section 4 below).

6. **UI & Fonts**
   - **Artwork**: `Art/UI/LeafButton.png`, `Outlined.png`, `Surface.png` (all 9-sliced sprites). Preserve 9-slice borders in Unity's Sprite Editor when replacing.
   - **Prefabs**: `Prefabs/UI/TreeClimb Interface.prefab`, `Primary Button.prefab`, `Secondary Button.prefab`.
   - **Fonts**: Active UI uses `Art/UI/Nunito-Regular.ttf` and `Nunito-ExtraBold.ttf` with legacy `UnityEngine.UI.Text` (do **not** migrate UI text to TextMeshPro without developer coordination). `Numans-Regular.ttf` is an unused alternative font kept with its license.

7. **Visual Effects (VFX)**
   - **Texture & Material**: `Art/VFX/Fleck.png` and `Art/VFX/Flecks.mat`.
   - **Prefabs**: `Prefabs/VFX/` contains 8 gameplay emitters (`Landing`, `Splinters`, `Spring`, `Rocket`, `Slipstream`, `Frost`, `Stomp`, `Muzzle`) and 4 unscaled death emitters (`DeathBeeSting`, `DeathWaspBurst`, `DeathCaterpillarLeaves`, `DeathFallLeaves`).
   - **Where assigned**: Select **ClimbFeedback** under **Artwork > VFX**. *(Note: the 4 death particle slots on `ClimbFeedback` are currently unassigned in the scene; check with a developer before wiring them.)*

---

## 4. Using the Scenery Tools (`Scenery View`)

1. Open **`Tree Climb > Scenery View`** (in Edit Mode).
2. Ensure **Active Profile** shows **`Test`** (`Configuration/Environment/Test.asset` — despite the name, this is the active production scenery profile; do not delete it or `Init.asset`).
3. Use the **Height** slider in the preview pane to scrub cleanly from the Forest Floor (`0m`) through the Canopy (`500m–600m`) and up into the open Sky (`600m+`).
4. Toggle **Portrait** mode to inspect exact `9:16` mobile framing.
5. Edit textures, colors, parallax, clouds, haze, and sunlight across the **`Bark`**, **`Forest`**, **`Sky`**, and **`Canopy`** tabs.
   - *Coordinate before changing `Canopy Heights`*: the `canopyHeights` values (`500..600m` in `Test.asset`) also control the altitude where Sky-biome shooting enemies unlock in gameplay!
6. Click **Save** in the Scenery Designer bar (or `Ctrl+S`) to persist changes to the profile asset. Use **Duplicate Profile** if you want to experiment without affecting the live profile.

---

## 5. Testing Artwork In-Game

1. Open `Scenes/TreeClimb.unity` and press **Play**.
2. Click **Start** and steer with **`A` / `D`** or **Left / Right Arrow keys** (auto-bounce is always on).
3. **Quickly inspect Canopy & Sky environments**:
   - Open the **Pause Menu** (`Esc` or Pause button) and use the Debug controls (**`+10k` Rocket Skip**, or press **`F8`** in Editor/Development builds) to rocket rapidly into higher altitudes (`Canopy` and `Sky`).
   - Debug skips automatically put the run into **Practice mode** (`0 XP`, no high score saved), so your testing never pollutes progression records.
4. **Preview specific encounters, patterns, enemies, and powerups**:
   - Press **`F9`** during Play Mode to open **TreeClimb Pattern Diagnostics** — you can force specific pattern archetypes (such as `enemy_gauntlet`, `shooting_corridor`, `powerup_assisted`, `breakable_rush`, or `horizontal_moving`) in Practice mode to inspect your art live.

---

## 6. Working Safely (Git & Team Workflow)

- **Safe for artists to edit freely**:
  - Source artwork under `Art/`
  - Visual properties on `Prefabs/` (SpriteRenderers, Colors, ParticleSystems, UI visuals)
  - Visual/atmosphere settings on `Configuration/Environment/Test.asset` (via `Scenery View`)
- **Coordinate with a developer before editing**:
  - `Configuration/Gameplay/DefaultGameplay.asset` (production balance & difficulty)
  - `Canopy Heights` on `Configuration/Environment/Test.asset` (affects Sky shooter biome unlock)
  - `Scripts/`, `Editor/`, `Shaders/`, `ProjectSettings/`, `Assets/Settings/`
  - Any `BoxCollider2D`, `Rigidbody2D`, or `PlayerController` physics field
- **Protect `.meta` files**:
  - Always **move or rename assets inside Unity's Project window**, never in Windows File Explorer. Moving files outside Unity breaks `.meta` references and causes missing sprites/prefabs.
  - When replacing an image in place (same filename in `Art/`), overwriting the `.png` file keeps its `.meta` file and all Unity references intact!
- **GitHub Desktop tips**:
  - Review your changed files in GitHub Desktop before committing. If you accidentally modified `DefaultGameplay.asset` or a script, discard that file before committing your art changes.
  - For Android texture compression updates after adding brand-new textures, ask a developer (or run `Tree Climb > Build > Apply Recommended Android Texture Settings` only when coordinated).
