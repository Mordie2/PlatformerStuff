# TreeClimb — Artist Quick Start Guide

Welcome to **TreeClimb**! This guide covers where all visual assets live, which Unity tools to use, and how to replace temporary or existing artwork safely without breaking gameplay.

---

## 1. Getting Started

- **Required Unity Version**: `6000.3.25f1` (open via Unity Hub).
- **Main Scene**: `Assets/Prototypes/TreeClimb/Scenes/TreeClimb.unity`.
  - Quick shortcut in Unity's top menu bar: **`Tree Climb > Open TreeClimb Scene`** (`Ctrl+Shift+T`).
- **Play Mode**: Press Unity's **Play** button (`Ctrl+P`) to test the game immediately in portrait aspect (`9:16` / `720×1280` recommended in the Game view).
- **Your Main Hub**: Open **`Tree Climb > Artist Tools`**.
  - This window gives you one-click buttons to open the scene, launch **Scenery View**, jump directly to any art or prefab folder, and preview every replaceable sprite/texture with its target prefab or component.

---

For a new trunk, start with **Artist Tools → Bark settings → Switch profile → Organic Bark Demo**. Duplicate the profile before customising it. See the [bark artwork guide](BARK_ARTWORK_GUIDE.md) for tile and detail specifications, height rules and preview controls. Return to **Test** after trying demos.

## 2. Where Everything Is

All TreeClimb files live inside **`Assets/Prototypes/TreeClimb/`**:

| Folder | What's Inside | Who Edits It |
|---|---|---|
| **`Art/`** | All source textures, sprites, fonts, and visual materials (`Enemies/`, `Platforms/`, `Powerups/`, `Environment/Forest/`, `Environment/Canopy/`, `Environment/Sky/`, `UI/`, `VFX/`, `Shared/`). | **Artist primary workspace** |
| **`Prefabs/`** | Reusable game objects (`Platforms/`, `Enemies/`, `UI/`, `VFX/`). | **Artist** (visuals/particles) & Developer |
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
     - Runtime variant sprites: Select **`PlatformGenerator`** in `TreeClimb.unity` (or click **PlatformGenerator** in `Artist Tools`) -> expand **Branch Sprites (`Art/Platforms/`)** to assign `normalPlatformSprite`, `movingPlatformSprite`, `weakPlatformSprite`, and `brokenPlatformSprite`.
   - **Important**: Keep the wood-socket pivot aligned so branches visually connect cleanly to the trunk (`branchRoot` / `movingRoot`).

3. **Powerups (Spring, Freeze, Rocket)**
   - **Artwork**: `Art/Powerups/Spring powerup.png`, `Freeze powerup.png`, `Rocket powerup.png`.
   - **Where assigned**: Select **`PlatformGenerator`** in `TreeClimb.unity` -> **Powerup Sprites (`Art/Powerups/`)** (`springPowerupSprite`, `freezePowerupSprite`, `rocketPowerupSprite`).

4. **Player & Enemy Projectile (Current Placeholders)**
   - Both currently use `Art/Shared/Square.png` (`FlatSprite.mat` is the shared unlit material).
   - **Player**: Click **Select Player** in `Artist Tools` to select the player's visual child `SpriteRenderer` and assign your character sprite without touching the parent `PlayerController` or `BoxCollider2D`.
   - **Enemy Projectile**: Open `Prefabs/Enemies/EnemyProjectile.prefab` and assign a dedicated projectile sprite on its `SpriteRenderer`.

5. **Environment (Trunk, Forest, Canopy, Sky)**
   - **Artwork**:
     - `Art/Environment/Forest/`: `Bark.png`, `DistantWoods.png`, `ForestTrunks.png`, `CanopyFronds.png`.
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
   - **Where assigned**: Select **`ClimbFeedback`** in `TreeClimb.unity` (via `Artist Tools`). *(Note: the 4 death particle slots on `ClimbFeedback` are currently unassigned in the scene; check with a developer before wiring them.)*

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
