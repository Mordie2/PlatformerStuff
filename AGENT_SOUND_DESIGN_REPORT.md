# TreeClimb — Autonomous Sound Design Experiment Report

**Experiment Profile**: `AgentSoundDesign` (`Assets/Prototypes/TreeClimb/Configuration/Audio/AgentSoundDesign.asset`)  
**Engine**: Unity `6000.3.25f1` (`Assets/Prototypes/TreeClimb/`)  
**Audio Source**: Official Epidemic Sound Developer API (`https://api.epidemicsound.com`, Free Developer Plan)  
**Date**: 2026-12-14  

> **Epistemic & Evaluation Transparency**  
> No audio files were audibly listened to by the agent during this experiment. Every sound selection, trim point, EQ curve, loop blend, and mix offset was derived from:
> 1. **Epidemic Sound semantic search ranking & UCS title metadata** (`metadata_and_semantic_rank`), and  
> 2. **Deterministic DSP waveform, envelope, spectral-band, and loop-seam analysis** via FFmpeg + NumPy (`technical_audio_analysis`).  
>
> Technical waveform analysis is **not** equivalent to critical human listening or aesthetic judgment. This report documents every decision transparently so a technical sound designer can audit, audition, and critique the pass directly inside TreeClimb's **Artist Tools → Audio** workspace.

---

## 1. Sonic Direction & Cohesion Philosophy

From inspecting `DefaultGameplay.asset`, `ClimbAudioProfile.cs`, `ClimbAudioController.cs`, `EnemyDeathCinematic.cs`, `PatternData.cs`, and the hand-drawn storybook 2D sprite art (lush green healthy branches, autumnal golden weak branches, fluffy orange bumblebee, red segmented caterpillar, yellow dart-shooting wasp, soft pastel powerup orbs), TreeClimb's sonic identity was anchored to **warm, tactile, organic treetop foley enhanced with subtle playful/whimsical elements**:

- **Acoustic Wood & Foliage Foundation**: Hollow acoustic wood taps (sliced from acoustic guitar body finger taps + light wood knocks), dry twig stress creaks, snapping branches, dried leaf rustles, hollow bamboo windchimes, and warm wooden marimba/mallet punctuation.
- **Playful Character Without Stock-Cartoon Cliché**: Stylized elastic springs, tactile plops, and whimsical descent cues are grounded by organic textures (fruit squish foley for the caterpillar, real bee wing buzzes for aerial insects, real ice crackle + cold wind for freeze, smooth gas/air textures for rocket).
- **Audience & Fatigue Discipline**: Designed for a younger audience and high-cadence vertical climbing (~1.2–2.0 landings per second). No gore, no harsh metallic screeches, no trailer sub-bass impacts, and gentle low-pass shaping (`5.2–9.5 kHz`) to keep mobile speakers comfortable.

---

## 2. Sound Sourcing Strategy & Queries Used

All discovery used strictly free (0-credit) `/v0/sound-effects/search` (`sort=best-match&order=desc`) and `/v0/sound-effects/categories` endpoints via the reusable local toolkit (`Tools/SoundSourcing/`). Across **61 search requests** (of 200 max) and **1 category browse**, **1,029+ unique sound effects** were indexed and ranked before committing credits.

### Representative Semantic Queries Used
- **Landing (Normal)**: *"short soft hollow wooden impact on a small tree branch with subtle natural resonance"*, *"light wooden tap with a soft transient and minimal room ambience"*, *"wood block light tap soft hollow wood knock single hit"*, *"soft wooden block marimba single light tap hollow acoustic"*
- **Landing (Breakable Override)**: *"short dry wooden twig creaking under light weight"*, *"small wood creak short bend stress dry twig"*
- **Branch Break**: *"dry thin tree branch snapping suddenly with a sharp wooden crack"*, *"brief light leaf rustle from a shaken small tree branch"*
- **Spring**: *"playful short cartoon spring bounce with an upward tonal pitch movement"*, *"soft elastic boing with a clean transient and cheerful whimsical character"*
- **Rocket**: *"short compressed air burst followed by playful upward rocket launch propulsion"*, *"steady continuous soft gas flame jet hiss burner loop"*, *"short compressed air release puff as a small rocket powers down"*
- **Freeze**: *"short delicate ice crystallization with a crisp frost crackle"*, *"delicate magical ice sparkle chime bright whimsical twinkling tail"*, *"gentle cold winter breeze soft icy air wind loop subtle"*, *"short delicate ice thawing release gentle glassy chime fade"*
- **Enemies**: *"short soft organic fruit or moss squish gentle tactile pop"*, *"short rising insect wasp wing buzz quick warning cue"*, *"short light organic dart projectile whoosh with a fast attack"*
- **Player Damage & Death**: *"playful soft cartoon bonk or rubbery bump non-violent knockback"*, *"playful short cartoon falling slide whistle descending gently"*, *"short comic insect sting sharp playful cartoon poke and buzz"*, *"short playful wooden marimba descending accent quirky cartoon reveal"*, *"warm gentle wooden marimba or kalimba soft score screen chime"*
- **Patterns**: *"soft wooden block marimba single light tap hollow acoustic"* (surfaced hollow bamboo windchime), *"short cheerful organic wooden marimba chime bright positive reward"*

---

## 3. Selected Sound Assets (50 Unique Downloads) & Reserve Replacements

All 50 assets were downloaded once at the highest officially offered API quality (**320 kbps MP3**, `format=mp3&quality=high`, 100 credits each). Raw masters are preserved untouched in `Tools/SoundSourcing/local_state/raw_downloads/`.

### Reserve Replacements Executed (6/6 Reserve Slots Used)
Following DSP analysis of the initial 44 downloads, 6 targeted organic upgrades/replacements were downloaded:
1. **`66d23571`** (`Swooshes, Swish, Stick, Fast Swipe Through Air 02`) — Replaced `93505bfe` (`Short, Bright, Fast, Flyby`), which DSP analysis flagged as having a shrill `11,087 Hz` spectral centroid (`92%` energy > 4 kHz) and `200 ms` leading silence. Forms a tight organic dart-swish pair with `0777d9b6` (`382 Hz` / `376 Hz`).
2. **`274fb7da`** (`Musical, Plucked, Guitar, Acoustic, Finger Taps On Body 02`) — Replaced `928e8d99` (`-41.1 dBFS` noisy 4-burst knock) and `4abb6a5a` (`4,896 Hz` bright centroid, `185 ms` lag) as the foundation of `Land`. Provided 4 clean, warm (`279 Hz` centroid), identically-mic'd hollow wood body taps.
3. **`1d6f9513`** (`Food & Drink, Cooking, Vegetable, Fruit, Pineapple, Squish`) — Added authentic non-violent organic foley squish slices for Caterpillar (`Static`) `EnemyStomp` so enemies do not rely solely on generic cartoon pops.
4. **`c2f9df13`** (`Wind, General, Steady Wind, Light Movement, Cold`) — Added a rock-steady (`LStd = 0.65 dB`, `412 Hz` centroid) organic cold-air bed to layer under `cd8ee6ee` (`9,856 Hz`, `98%` > 4 kHz shimmer) for a balanced `FreezeLoop`.
5. **`4777652a`** (`Ice, Movement, Ice Crackle, Squeeze, Whoosh 15`) — Added authentic organic ice crackle gestures as Layer 1 of `FreezeStart` beneath the magical freeze layers.
6. **`241b3d7b`** (`Musical, Chime, Windchime, Wood, Bamboo, Coconut, Hollow, Isolated`) — Added warm hollow bamboo windchime tones (`899 Hz` centroid) for subtle treetop `PatternEntered` cues.

### Full Asset Selection & Reasoning

| # | Short ID | Original Epidemic Sound Title | Raw Dur | Status / Role |
|---:|---|---|---:|---|
| 1 | `274fb7da` | Musical, Plucked, Guitar, Acoustic, Finger Taps On Body 02 | 8.75s | **Reserve** — Sliced into `Land_WoodTap_01..04` (warm hollow wood) |
| 2 | `331aefcd` | Wood, Impact, Light Hit 01 | 0.32s | `Land_WoodTap_05` + `PlayerKnockback` wood accent |
| 3 | `135c886b` | Wood, Impact, Light Hit 02 | 0.27s | `Land_WoodTap_06` |
| 4 | `928e8d99` | Wood, Impact, Soft Knock On Tree Log | 1.62s | *Retired after DSP QA* (`-41 dBFS` RMS, 4 boomy knocks; superseded by `274fb7da`) |
| 5 | `4abb6a5a` | Vegetation, Tree, Branch, Impact, Log, Hit Others, Forest Floor | 0.82s | *Retired after DSP QA* (`4.9 kHz` bright centroid, `185 ms` lead; superseded by `274fb7da`) |
| 6 | `b915238b` | Wood, Impact, Plank, Small, Drop On Soft Ground | 0.63s | `BranchBreak_Body_01` (Layer 3 hollow wood body) |
| 7 | `04ec1b7a` | Wood, Friction, Creak, Old Wooden Furniture, Short, Dry 03 | 1.05s | `Land_Breakable_Creak_01` (`Land:BreakableBranch` var 1) |
| 8 | `e26b7e83` | Vegetation, Tree, Twig, Snap, Light 01 | 0.51s | `Land_Breakable_Hairline_02` (`Land:BreakableBranch` var 2; de-clipped) |
| 9 | `901cb3c2` | Vegetation, Tree, Stick, Thin, Snap, Break | 1.12s | `BranchBreak_Snap_01` (trimmed `515 ms` pre-snap handling noise!) |
| 10 | `55cbb479` | Stick, Thin, Snap, Break 02 | 0.84s | `BranchBreak_Snap_02` (Layer 1 var 2) |
| 11 | `5744fdc0` | Vegetation, Leaves, Dried, Rustle, Movement, Hand | 2.37s | Sliced into `BranchBreak_Foliage_01` + `Land_LeafBrush_01` |
| 12 | `02cdb2cf` | Cartoon, Boing, Spring Bounce, Jump | 1.17s | `Spring_Bounce_01` |
| 13 | `f3c94973` | Cartoon, Stretch, Elastic Or Boing | 0.60s | `Spring_Bounce_02` |
| 14 | `ae488c67` | Cartoon, Pluck, Spring, Twang | 1.86s | `Spring_Bounce_03` (trimmed `1.2s` empty tail) |
| 15 | `b3dacf5b` | Air, Burst, Compressed Air, Spray Burst, Short | 0.39s | `RocketStart_AirBurst` + subtle pitched `ProjectileFired` Layer 2 |
| 16 | `6ebdd805` | Cartoon, Swish, Rocket Launch | 1.18s | `RocketStart_LaunchSweep` (de-clipped `-3.5 dB`, trimmed to `0.72s`) |
| 17 | `097cec7e` | Air, Hiss, Gas Leak, Loop 01 | 2.92s | Blended `-11 dB` airy layer inside `Rocket_Loop_Seamless` |
| 18 | `893f4ca9` | Fire, Gas, Storm Kitchen, Primus, Steady Gas From Canister 01 | 24.02s | Primary smooth propulsion body inside `Rocket_Loop_Seamless` |
| 19 | `196129cb` | Air, Misc, Balloon, Air Release, Short Burst | 0.28s | `RocketEnd_AirRelease` |
| 20 | `4777652a` | Ice, Movement, Ice Crackle, Squeeze, Whoosh 15 | 5.37s | **Reserve** — Sliced into `FreezeStart_IceCrackle_01..02` (organic L1) |
| 21 | `a5eb85fd` | Magic, Elemental, Ice Magic, Freeze Spell, Cold, Singular | 2.68s | `FreezeStart_Spell_01` (Layer 2 var 1) |
| 22 | `5e577353` | Magic, Shimmer, Spell, Cast, Ice Magic, Short | 2.65s | `FreezeStart_Spell_02` (Layer 2 var 2; removed `255 ms` lead-in) |
| 23 | `ef38a193` | Magic, Shimmer, Spell, Cast, Dispel Magic, Cleanse, Twinkle, Glimmer, Short 02 | 3.85s | `FreezeStart_Sparkle` (Layer 3 delayed sparkle tail) |
| 24 | `c2f9df13` | Wind, General, Steady Wind, Light Movement, Cold | 146.27s | **Reserve** — Organic cold wind body inside `Freeze_Loop_Seamless` |
| 25 | `cd8ee6ee` | Magic, Shimmer, Spell, Pad, Ethereal, Calm, Idle 02 | 14.48s | Crystalline shimmer layer inside `Freeze_Loop_Seamless` |
| 26 | `2e0bfabd` | Ice, Misc, Designed, Ice Grains Fade Away | 2.19s | `FreezeEnd_IceThaw` |
| 27 | `1d6f9513` | Food & Drink, Cooking, Vegetable, Fruit, Pineapple, Squish | 9.13s | **Reserve** — Sliced into `Stomp_Caterpillar_Squish_01..02` |
| 28 | `7d87eb08` | Cartoon, Pop, Pull Out, Release, Plop | 0.08s | `Stomp_BouncePlop_01` (Caterpillar/Base Layer 2) |
| 29 | `2c8bca91` | Cartoon, Pop, Squeeze 04 | 0.39s | `Stomp_BounceSqueeze_02` (Caterpillar/Base Layer 2) |
| 30 | `5c5c3085` | Cartoon, Pop, Small Lid | 0.44s | `Stomp_Bee_Pop` (Bee stomp Layer 1) |
| 31 | `bd9f0f0b` | Cartoon, Pop, Pull, Suction, Release | 0.81s | `Stomp_Wasp_Pop` (Wasp stomp Layer 1) |
| 32 | `16ef9d93` | Animals, Insect, Bee, Wing Flap, Short, Pre Flight | 0.43s | `Wasp_Anticipation_01` + `Stomp_InsectBuzzTail_01` (Bee stomp L2) |
| 33 | `0c7c7320` | Animals, Insect, Bee, Buzz Against Window 03 | 0.52s | `Wasp_Anticipation_02` + Wasp stomp wing flutter L2 |
| 34 | `c4ca2132` | Cartoon, Animal, Fly, Bee, Wasp, Pass By | 1.16s | `Wasp_BuzzAccent` (Anticipation var 3 + Insect Death/Reveal accent) |
| 35 | `0777d9b6` | Swooshes, Swish, Stick, Fast Swipe Through Air 01 | 0.19s | `Wasp_Projectile_Swish_01` |
| 36 | `66d23571` | Swooshes, Swish, Stick, Fast Swipe Through Air 02 | 0.24s | **Reserve** — `Wasp_Projectile_Swish_02` (replaced shrill `93505bfe`) |
| 37 | `93505bfe` | Swooshes, Swish, Short, Bright, Fast, Flyby | 0.99s | *Retired after DSP QA* (`11.1 kHz` shrill centroid, `200 ms` lag) |
| 38 | `ad2d9221` | Cartoon, Boing, Jump, Bonk | 1.81s | `Player_Knockback_01` (sliced first `0.34s` hit, removed 1.2s gap) |
| 39 | `d14db2d4` | Cartoon, Boing, Fall, Bounce | 0.93s | `Player_Knockback_02` + subtle `KnockbackFall` layer |
| 40 | `c598a1f2` | Cartoon, Whistle, Descend, Slide, Fall Down | 1.90s | `Death_FallWhistle` (LPF `4.8 kHz`, trimmed to `0.92s`) |
| 41 | `39e06ad3` | Cartoon, Pluck, Poke, Pin, Prick | 0.14s | `Death_InsectSting` (Insect death overrides, distinct from `DeathImpact`) |
| 42 | `aaa36e82` | Cartoon, Impact, Wood Knocks, Fast | 0.45s | `Death_CaterpillarKnock` (`LethalCaterpillar` override) |
| 43 | `b5181a89` | Rubber, Impact, Balloon, Hit, Short, Deep | 0.54s | `Death_ImpactThump` (Frame 0 non-violent hit-stop, `145 Hz`) |
| 44 | `9474d308` | Cartoon, Musical, Descend, Fast, Marimba | 1.91s | `Death_CauseReveal_Marimba` (`0.71s` timed before Results screen) |
| 45 | `6b0a5cd7` | Mallet, Synth, Warm, Soft, Positive 02 | 2.88s | `Death_Results_Mallet` (resolving harmonic family with marimba) |
| 46 | `241b3d7b` | Musical, Chime, Windchime, Wood, Bamboo, Coconut, Hollow, Isolated | 30.13s | **Reserve** — Sliced into `Pattern_Enter_Bamboo_01..02` |
| 47 | `07381e8f` | Magic, Spell, Soft Airy, Chimes, Bells | 2.16s | `Pattern_Enter_RecoveryChime` (`Recovery`/`PowerupAssisted`) |
| 48 | `3eb43b90` | Designed, Whoosh, Soft Resonant | 0.57s | `Pattern_Enter_ChallengeAir` (`EnemyGauntlet`/`ShootingCorridor`) |
| 49 | `3b59d502` | Musical, Chime, Twinkle, Wood, Positive, Short 03 | 1.49s | `Pattern_Complete_Wood_01` + `Stomp_WaspRewardChime` |
| 50 | `fa5cf124` | Musical, Chime, Twinkle, Wood, Positive, Short 02 | 1.33s | `Pattern_Complete_Wood_02` |

### Notable Alternative Candidates Considered (Not Downloaded)
- `Land`: `Wooden Pole, Hit Wood 02/03`, `Wood, Impact, Wooden Stick, Hit Log, Hard` (rejected as harder/clackier than acoustic guitar body taps).
- `Spring`: `Cartoon, Boing, Bounce, Spring, Trampoline, Fast, Ascend, Whistle` (rejected to avoid overly noisy cartoon whistle fatigue).
- `RocketLoop`: `Aircraft, Rocket, Blastoff` and `Fire, Turbulent, Inferno` (rejected as too aggressive/cinematic for a younger audience).
- `DeathImpact`: `Cartoon, Impact, Thud, Anvil Hit, Goofy, Meme Redesign` (rejected as overly meme/slapstick).
- `DeathResultsPresented`: `Musical, Misc, Celestial Chimes, Kalimba 01/02` (4s duration; `Mallet, Synth, Warm, Soft, Positive 02` fit tighter screen timing better).

---

## 4. Non-Destructive Audio Processing Summary

All processing was executed reproducibly by `Tools/SoundSourcing/prepare_treeclimb_audio.py` into `Assets/Prototypes/TreeClimb/Audio/AgentExperiment/` (54 clips total):

- **Format Preservation & Honesty**: Original Epidemic Sound masters are **320 kbps MP3** and remain untouched outside Unity. Prepared edits were exported as **44.1 kHz 16-bit PCM WAV** strictly to avoid a second lossy MP3 transcode before Unity's `AudioImporter` encodes platform-native `ADPCM` (short SFX < 1s) and `Vorbis 70%` (medium SFX & loops >= 1s). This does **not** restore fidelity lost in the source MP3.
- **No Blanket Peak Normalization**: Individual clips keep natural perceived intensity differences. Clipping was eliminated on 2 hot sources (`e26b7e83` had 12 clipped samples; `6ebdd805` had 15 clipped samples), and very quiet raw foley (`1d6f9513` at `-16 dBFS` peak / `-51 dBFS` RMS) was lifted to usable working headroom. All 54 prepared outputs measure **0 clipped samples**.
- **Surgical Onset Trimming & Fades**: Leading silence was trimmed to `0–20 ms` across gameplay-critical sounds (notably removing `515 ms` of pre-snap noise on `BranchBreak_Snap_01`, `255 ms` on `FreezeStart_Spell_02`, `220 ms` on `Pattern_Enter_RecoveryChime`, and `1.2 s` dead gap + duplicate hit on `Player_Knockback_01`). Half-cosine fade-ins (`1.5–15 ms`) and fade-outs (`12–180 ms`) prevent zero-crossing clicks.
- **Gentle Spectral Cohesion**: High-pass filtering (`55–450 Hz`) cleared mud/rumble, and gentle low-pass shaping (`4.8–10.5 kHz`) prevented harshness on small mobile speakers.
- **Channel Discipline**: Mono for 41 crisp one-shot gameplay SFX; Stereo preserved for 13 spacious loops, freeze sparkles, bamboo chimes, and musical stingers.
- **Equal-Power Seamless Loops**:
  - `Rocket_Loop_Seamless.wav` (`4.00 s`, stereo, `0.45 s` equal-power sin/cos crossfade, seam delta `0.000`, `-16.7 dBFS` RMS, `782 Hz` centroid): blends warm steady gas thrust (`893f4ca9`, `95 Hz–3.8 kHz`) + airy speed hiss (`097cec7e`, `1.4–7.2 kHz` at `-11 dB` relative).
  - `Freeze_Loop_Seamless.wav` (`5.00 s`, stereo, `0.60 s` equal-power crossfade, `-20.5 dBFS` RMS, `2,666 Hz` centroid): blends steady organic cold wind (`c2f9df13`, `120 Hz–3.2 kHz`) + ethereal shimmer (`cd8ee6ee`, `1.2–8.5 kHz` at `-4.5 dB` relative).

---

## 5. Event Coverage Table (`AgentSoundDesign` — 19/19 Slots Assigned)

| Event / Loop | Mixer Bus | Priority / Cooldown / MaxV | Layers & Variations | Curves & Contextual Overrides |
|---|---|---|---|---|
| **Landing** (`Land`) | `Player` | `170` / `0.05s` / `3` | L1 `Wood Tap` (6 weighted vars, no repeat); L2 `Subtle Canopy Brush` (`p=0.32`, `-5 dB`, `+14 ms`) | **Impact Velocity** (`0..25 u/s` -> `-7..+0.5 dB` & `-0.8..+0.8 st`); Override **`BreakableBranch`** (2 fragile dry creak/crack vars, `+1.5 dB`) |
| **Branch Break** (`BranchBreak`) | `Platforms` | `96` / `0.04s` / `3` | L1 `Wood Crack` (2 vars, `+22 ms` offset); L2 `Foliage Rustle` (`+55 ms`, `p=0.90`); L3 `Hollow Wood Body` (`+28 ms`, `p=0.70`) | `22 ms` onset stagger lets `Land:BreakableBranch` speak cleanly right before the snap |
| **Spring** (`Spring`) | `Powerups` | `60` / `0.06s` / `2` | L1 `Elastic Bounce` (3 weighted vars); L2 `Leaf Launch Rustle` (`+3 st`, `p=0.75`, `+12 ms`) | — |
| **Rocket Start** (`RocketStart`) | `Powerups` | `52` / `0.08s` / `2` | L1 `Compressed Air Burst`; L2 `Upward Launch Sweep` (`+20 ms`, `0.72s`) | Hands off into `RocketLoop` (`0.10s` fade-in) |
| **Rocket Loop** (`RocketLoop`) | `Powerups` | Persistent Loop | `Rocket_Loop_Seamless.wav` (`4.00s` stereo composite) | `-5.5 dB`, `0.10s` fade-in, `0.16s` fade-out, `FadeOutAndPause` |
| **Rocket End** (`RocketEnd`) | `Powerups` | `60` / `0.05s` / `2` | L1 `Air Pressure Release` (`0.20s`, `-1.5..+1.0 st`) | — |
| **Freeze Start** (`FreezeStart`) | `Powerups` | `52` / `0.08s` / `2` | L1 `Organic Ice Crackle` (2 vars); L2 `Crystalline Freeze` (2 vars, `+30 ms`); L3 `Magical Sparkle Tail` (`+80 ms`) | **Freeze Radius** (`1..10 u` -> `-3..+1.5 dB` & `+1.5..-1.0 st`) |
| **Freeze Loop** (`FreezeLoop`) | `Powerups` | Persistent Loop | `Freeze_Loop_Seamless.wav` (`5.00s` stereo composite) | `-7.0 dB`, `0.25s` fade-in, `0.30s` fade-out, `FadeOutAndPause` |
| **Freeze End** (`FreezeEnd`) | `Powerups` | `64` / `0.05s` / `2` | L1 `Ice Thaw Release` (`1.15s` stereo) | — |
| **Enemy Stomp** (`EnemyStomp`) | `Enemies` | `68` / `0.04s` / `3` | Base: L1 `Organic Squish` (2 vars) + L2 `Elastic Bounce` (2 vars) | **`Static` (Caterpillar)**: organic fruit squish + warm rubbery plop (`-1 st`)<br>**`Moving` (Bee)**: crisp pop + pitched wing buzz cutoff<br>**`Shooting` (Wasp)**: punchy pop + wasp flutter + bright wood twinkle reward |
| **Enemy Anticipation** (`EnemyAnticipation`) | `Enemies` | `40` / `0.08s` / `3` | L1 `Wasp Telegraph Buzz` (3 weighted insect buzz vars, `+1.5 dB`) | High priority (`40`, `StealLowestPriority`) ensures warning cuts through landings & loops |
| **Projectile Fired** (`ProjectileFired`) | `Enemies` | `64` / `0.05s` / `4` | L1 `Organic Dart Swish` (2 matched stick-swish vars); L2 `Air Spit Transient` (`+6 st`, `p=0.65`, `-9.5 dB`) | — |
| **Player Knockback** (`PlayerKnockback`) | `Player` | `44` / `0.10s` / `2` | L1 `Comic Bump` (2 trimmed vars); L2 `Hollow Wood Accent` (`-3 st`, `-5 dB`) | — |
| **Player Death** (`PlayerDeath`) | `DeathAndCinematics` | `12` / `0.00s` / `2` | Base: `Death_FallWhistle` (`0.92s`) | All 7 real `ClimbDeathReason` overrides assigned: `BeeSting`, `WaspContact`, `WaspProjectile`, `LethalCaterpillar`, `BreakableBranchFall`, `KnockbackFall`, `OrdinaryFall` |
| **Death Impact** (`DeathImpact`) | `DeathAndCinematics` | `12` / `0.00s` / `2` | L1 `Stylized Hit-Stop Thump` (`145 Hz`, `0.29s`) | Distinct clip from all `PlayerDeath` overrides so Frame 0 layers cleanly without triggering duplicate-clip suppression |
| **Cause Revealed** (`DeathCauseRevealed`) | `DeathAndCinematics` | `16` / `0.00s` / `2` | L1 `Descending Marimba Reveal` (`0.71s`, timed to end before Results screen) | Overrides for `BeeSting`, `WaspContact`, `WaspProjectile` add subtle `-8.5 dB` insect buzz tail (`+80 ms`); non-insect causes inherit clean marimba |
| **Results Presented** (`DeathResultsPresented`) | `DeathAndCinematics` | `16` / `0.00s` / `2` | L1 `Warm Mallet Cadence` (`1.48s` stereo) | Shares wooden mallet timbre with `DeathCauseRevealed` for one cohesive musical arc |
| **Pattern Entered** (`PatternEntered`) | `Platforms` | `196` / `0.25s` / `2` | L1 `Hollow Bamboo Chime` (2 vars, `-8.5 dB`) | **Pattern Intensity** (`0..1` -> `-3.5..+1.5 dB` & `-1..+1.5 st`); Overrides for `Recovery`, `PowerupAssisted` (soft chime) and `EnemyGauntlet`, `ShootingCorridor` (subtle tension air) |
| **Pattern Completed** (`PatternCompleted`) | `Platforms` | `192` / `0.20s` / `2` | L1 `Organic Wood Twinkle` (2 vars, `-7.0 dB`) | — |

### Intentionally Unassigned Optional Override Slots
All **19/19** primary event and loop slots are assigned (`0` missing). Within optional contextual override sub-lists:
- `DeathImpact` and `DeathResultsPresented` leave per-`ClimbDeathReason` overrides disabled (falling back cleanly to their base hit-stop thump and warm mallet cadence) because cause differentiation is carried clearly by `PlayerDeath` (all 7 causes) and `DeathCauseRevealed` (insect buzz accents), avoiding disjointed death aesthetics.
- `PatternEntered` assigns overrides only to the 4 gameplay-distinct archetypes (`Recovery`, `PowerupAssisted`, `EnemyGauntlet`, `ShootingCorridor`); standard navigation archetypes (`Staircase`, `Zigzag`, `VerticalLadder`, `BreakableRush`, `PrecisionClimb`, moving/mixed) intentionally inherit the subtle bamboo chime scaled by the `Pattern Intensity` curve to prevent UI/audio clutter.

---

## 6. Mixing Decisions & Simulated Mix Validation

### AudioMixer Bus Levels (`TreeClimbAudioMixer.mixer`)
- `Master`: **`-2.0 dB`** (headroom preserved) · `SFX`: `0.0 dB`
- `Player`: **`-3.5 dB`** (keeps frequent landings subordinate while `PlayerKnockback` sits at `+0.5 dB` event gain)
- `Platforms`: **`-1.5 dB`** (`BranchBreak` prominent, `PatternEntered/Completed` tucked `-7.0` to `-8.5 dB`)
- `Enemies`: **`+0.5 dB`** (foregrounds `EnemyAnticipation` warning cues and combat clarity)
- `Powerups`: **`-1.0 dB`** (energetic launches, controlled persistent loops)
- `DeathAndCinematics`: **`+0.5 dB`** (clear emotional focus once loops halt)

### Deterministic 26-Second Gameplay Mix Simulation (`mix_simulation_report.json`)
A Python DSP mix simulation rendered a representative 26-second TreeClimb timeline (landings, breakables, spring, rocket flight, freeze + overlapping wasp combat, pattern shifts, and 4-phase death) using the exact mixer and event dB settings:
- **Master Peak**: **`-4.99 dBFS`** (`4.99 dB` clean headroom; **`0` clipped samples**)
- **Master RMS**: `-26.78 dBFS` (wide, comfortable dynamic range)
- **Verified Loudness Hierarchy (mean event peaks at Master)**:
  - `EnemyStomp:Shooting` (`-5.44 dBFS`) · `EnemyAnticipation` (`-7.24 dBFS`) · `PlayerDeath:WaspProjectile` (`-7.31 dBFS`) · `DeathResultsPresented` (`-7.99 dBFS`) · `ProjectileFired` (`-8.67 dBFS`) · `EnemyStomp:Moving` (`-8.71 dBFS`)
  - `RocketEnd` (`-9.71 dBFS`) · `RocketStart` (`-9.76 dBFS`) · `BranchBreak` (`-9.85 dBFS`) · `EnemyStomp:Static` (`-10.18 dBFS`) · `PlayerKnockback` (`-10.20 dBFS`) · `FreezeEnd` (`-11.07 dBFS`) · `FreezeStart` (`-11.16 dBFS`) · `Spring` (`-11.26 dBFS`)
  - `RocketLoop` (`-11.93 dBFS`) · `FreezeLoop` (`-14.00 dBFS`)
  - `PatternEntered` (`-15.34 dBFS`) · `PatternCompleted` (`-16.19 dBFS`) · `Land:BreakableBranch` (`-16.20 dBFS`) · **`Land` (Normal)** (`-20.17 dBFS`, **12.9 dB below Wasp Anticipation**!)

---

## 7. Credit Expenditure & Licensing Compliance

| Resource | Actual Used | Approved Cap | Remaining of Cap |
|---|---:|---:|---:|
| Search requests (`0 cr`) | 61 | 200 | 139 |
| Free category browse (`0 cr`) | 1 | — | — |
| Paid previews (`100 cr` on Free) | 0 | 0 | 0 |
| Paid downloads (`320 kbps MP3`, `100 cr`) | **50** (44 planned + 6 reserves) | 50 | 0 |
| Ambiguous / failed charges | 0 | — | — |
| **Total Credits Spent** | **5,000** | **5,000** | **0** |

- **Remaining Workspace Allowance**: Approximately **20,000 credits** remaining out of the initial 25,000 Free Developer Plan allowance (exact live balance is only verifiable in the Epidemic Sound Developer Portal Overview card; no balance-query API endpoint exists).
- **Provenance**: Complete per-asset audit trail saved locally in `Tools/SoundSourcing/local_state/provenance_manifest.json` (no API keys, no signed URLs).
- **Licensing & Git Hygiene Verified**:
  - Free Developer Plan restricts all downloaded audio strictly to local development, prototyping, and evaluation (no commercial release or public redistribution).
  - Verified via `git check-ignore -v` and `git status -s` that `/Assets/Prototypes/TreeClimb/Audio/AgentExperiment/`, `/Assets/Prototypes/TreeClimb/Configuration/Audio/AgentSoundDesign.asset`, and `/Tools/SoundSourcing/local_state/` are excluded from Git.
  - Verified zero API credentials (`epidemic_live_`) or signed CDN URLs exist in any workspace file.
  - `DefaultAudioProfile.asset` has zero Git diff (100% untouched).

---

## 8. Technical Validation Results (Unity `6000.3.25f1`)

1. **Edit Mode Build & Verification (`ClimbAgentAudioProfileBuilder.RunBatchBuildAndVerify`)**: **14/14 PASSED**
   - `54/54` clips imported with `ADPCM`/`Vorbis` settings; `19/19` profile slots assigned; `0` missing references; `DefaultAudioProfile` untouched (`0/19`); `PlayerDeath` and `DeathImpact` share zero clips; Artist Tools discovers both profiles and opens/closes with zero leaked preview hosts.
2. **Play Mode Verification (`ClimbAgentAudioProfileBuilder.RunBatchPlayModeAgentVerification`)**: **26/26 PASSED**
   - Confirmed `TreeClimb.unity` still defaults to untouched `DefaultAudioProfile`; switching to `AgentSoundDesign` in Play Mode successfully played all 17 gameplay events, contextual overrides (`BreakableBranch`, `Static`/`Moving`/`Shooting`, `Recovery`/`ShootingCorridor`, `WaspProjectile`), persistent loops (`RocketLoop`, `FreezeLoop`), intentional `PlayerDeath + DeathImpact` frame-0 layering, and clean loop shutdown on death.
   - *Bonus insight caught in Play Mode*: Firing all 19 multi-layer events on the exact same frame filled the 16-voice pool and proved that our voice priority hierarchy (`40–170` vs `192–196`) genuinely protects combat and powerup voices over pattern progression cues!

---

## 9. Critical Self-Assessment for Human Review

### Five Sound Design Decisions I Am Most Confident About
1. **Landing Foundation (`274fb7da` Acoustic Guitar Body Taps + Velocity Curve + Low-Prob Leaf Brush)**: Slicing 4 warm, hollow, identically-mic'd wooden taps (`184–558 Hz` centroid) combined with 2 light wood hits, an Impact Velocity curve, and a quiet `32%`-probability leaf rustle gives high-frequency landings organic warmth and tactile variation without listener fatigue.
2. **Breakable Branch Stagger (`Land:BreakableBranch` -> `+22 ms` `BranchBreak` 3-Layer Cascade)**: Separating fragile dry creak/hairline stress on `Land` from a `22 ms`-staggered dry snap + `55 ms` foliage rustle + hollow wood body on `BranchBreak` keeps two back-to-back events readable rather than masking each other.
3. **Dual-Layer Equal-Power Composite Loops (`RocketLoop` & `FreezeLoop`)**: Combining rock-steady low-mid beds (`LStd = 0.60–0.65 dB`) with spectrally complementary upper-band textures (`097cec7e` air hiss and `cd8ee6ee` shimmer) through sin/cos crossfades solved thinness/harshness issues visible in raw single-file FFTs.
4. **Enemy Audio Identity & Wasp Warning Priority**: Distinct organic layers per enemy (fruit squish for Caterpillar, wing buzz cutoff for Bee, flutter + bright wood twinkle for 100-pt Wasp) plus priority `40` (`+12.9 dB` over normal landing) on `EnemyAnticipation` directly serves gameplay readability.
5. **Cohesive 4-Phase Death Arc Without Duplicate-Clip Collisions**: Distinct cause-specific Frame 0 transients (`PlayerDeath`) layered intentionally with a warm `145 Hz` non-violent thump (`DeathImpact`), followed by a `0.71 s` descending wooden marimba (`DeathCauseRevealed`) timed to resolve right into the warm mallet cadence (`DeathResultsPresented`).

### Five Sound Design Decisions Most in Need of Human Listening & Review
1. **Caterpillar Stomp Organic Squish (`1d6f9513` Pineapple Squish)**: Slicing wet fruit foley and lifting it `+11–12 dB` looks great spectrally (`2.5–3.7 kHz`), but human ears must judge whether it reads as "cute tactile bug squish" vs. "wet food noise" or carries any background room hiss from the `+12 dB` lift.
2. **Composite Loop Realism & Blend Balance (`RocketLoop` & `FreezeLoop`)**: DSP metrics verify flat RMS and zero seam click, but only listening can verify whether the `-11 dB` gas-hiss blend in `RocketLoop` feels playfully airborne (rather than stove-like) and whether `FreezeLoop`'s `-4.5 dB` shimmer balance feels magical rather than synthetic.
3. **Death Whistle & Knockback Cartoon-Balance (`Death_FallWhistle` & `Player_Knockback_01/02`)**: Even after `4.8–5.5 kHz` low-pass shaping and tight trimming, `Cartoon, Whistle` and `Cartoon, Boing` sources risk feeling slightly too classic-slapstick compared to the organic wood/bamboo palette.
4. **Landing Variation Cohesion (`274fb7da` vs `331aefcd`/`135c886b`)**: Mixing 4 acoustic guitar body taps with 2 studio wood impacts (`Light Hit 01/02`) may reveal a subtle room-tone or timbre shift between variation 1–4 and variation 5–6 under rapid repetition.
5. **Wasp Anticipation vs. Wasp Stomp Flutter Differentiation**: Because `Wasp_Anticipation_02` is also reused pitched `+3 st` at `-5.5 dB` inside `EnemyStomp:Shooting`, human playtesting should confirm that stomping a wasp never briefly sounds like another incoming wasp shot warning.

### Sounds I Would Replace If Additional Credits Were Available
1. **`Death_FallWhistle` (`c598a1f2`)**: Replace or layer with an organic soft wind-whoosh + warm descending wooden flute/marimba slide so fall deaths stay 100% inside the organic treetop palette instead of using a traditional slide whistle.
2. **`Player_Knockback_01/02` (`ad2d9221`, `d14db2d4`)**: Replace with a warmer wooden/hollow-drum rubbery bump so knockback feels less like a spring boing and more distinct from the `Spring` powerup.
3. **`Land_WoodTap_05/06` (`331aefcd`, `135c886b`)**: Replace with 2 additional slices or another dry acoustic-wood/branch tap recording if human auditioning detects a timbre seam against the `274fb7da` body taps.
4. **`Stomp_Bee_Pop` & `Stomp_Wasp_Pop` (`5c5c3085`, `bd9f0f0b`)**: Test replacing the stylized pop cores with tighter organic muffled percussion/cork pops so enemy stomps sound completely bespoke.

### Limitations Encountered in Assessing Artistic Quality
- **No Audible Feedback Loop**: DSP numbers (centroid, RMS, crest factor, burst count) reliably prevent technical failures (clipping, laggy onsets, shrill 11 kHz hiss, missing snaps), but cannot perceive harmonic key clashes (e.g., whether `Death_CauseReveal_Marimba` and `Death_Results_Mallet` sit in compatible musical keys!), room reverb tails, subtle MP3 pre-echo, or emotional "charm."
- **Timing & Feel Under Live Movement**: Pitch randomization bounds, `Impact Velocity` curve responsiveness, and fatigue over a 5-minute run require real interactive Play Mode sessions in Unity.

---

## 10. Recommended Next Steps for Human Evaluation in Unity

1. Focus Unity Editor so it refreshes the newly generated `AgentSoundDesign.asset` and 54 clips.
2. Open **`Tree Climb → Artist Tools → Audio`**.
3. Click **`Switch`** in the Audio Overview header and select **`AgentSoundDesign`** (use **`Restore DefaultAudioProfile`** anytime to switch back).
4. Audition **`Landing`** with the **Audition Simulator** (normal vs. `BreakableBranch`, varying `Impact Velocity` `4..22 u/s`), **`EnemyStomp`** across Caterpillar/Bee/Wasp, **`RocketLoop`** / **`FreezeLoop`**, and the 4-phase death events.
5. Enter **Play Mode**, open **Mixer** + **Live Monitor**, and tweak faders or replace any flagged clips directly; use **`Save Live Mix to Profile`** to keep your adjustments.
