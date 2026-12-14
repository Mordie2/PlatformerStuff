"""Build validated unity_audio_manifest.json for AgentSoundDesign profile and run DSP mix simulation."""

from __future__ import annotations

import json
import math
import sys
from pathlib import Path
from typing import Any, Dict, List, Tuple

import numpy as np

TOOLKIT_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(TOOLKIT_DIR))

from audio_analysis import decode_to_float32, find_ffmpeg
from unity_manifest import write_unity_manifest


EXP_ROOT = "Assets/Prototypes/TreeClimb/Audio/AgentExperiment"


def clip_path(rel: str) -> str:
    return f"{EXP_ROOT}/{rel}"


def var(rel: str, weight: float = 1.0, gain_db: float = 0.0, pitch_st: float = 0.0) -> Dict[str, Any]:
    return {
        "clip_path": clip_path(rel),
        "weight": weight,
        "gain_offset_db": gain_db,
        "pitch_offset_semitones": pitch_st,
        "enabled": True,
    }


def layer(
    name: str,
    variations: List[Dict[str, Any]],
    gain_db: float = 0.0,
    rand_gain: Tuple[float, float] = (0.0, 0.0),
    pitch_st: float = 0.0,
    rand_pitch: Tuple[float, float] = (0.0, 0.0),
    probability: float = 1.0,
    delay_s: float = 0.0,
    selection_mode: str = "WeightedRandom",
    prevent_repeat: bool = True,
) -> Dict[str, Any]:
    return {
        "layer_name": name,
        "enabled": True,
        "selection_mode": selection_mode,
        "prevent_immediate_repeat": prevent_repeat,
        "gain_db": gain_db,
        "random_gain_min_db": rand_gain[0],
        "random_gain_max_db": rand_gain[1],
        "pitch_semitones": pitch_st,
        "random_pitch_min_semitones": rand_pitch[0],
        "random_pitch_max_semitones": rand_pitch[1],
        "probability": probability,
        "delay_seconds": delay_s,
        "variations": variations,
    }


def ctx_override(
    key: str,
    label: str,
    layers: List[Dict[str, Any]],
    gain_offset_db: float = 0.0,
    pitch_offset_st: float = 0.0,
) -> Dict[str, Any]:
    return {
        "context_key": key,
        "display_label": label,
        "enabled": True,
        "gain_offset_db": gain_offset_db,
        "pitch_offset_semitones": pitch_offset_st,
        "layers": layers,
    }


def build_manifest() -> Dict[str, Any]:
    return {
        "profile_name": "AgentSoundDesign",
        "profile_asset_path": "Assets/Prototypes/TreeClimb/Configuration/Audio/AgentSoundDesign.asset",
        "mixer_asset_path": "Assets/Prototypes/TreeClimb/Audio/Mixers/TreeClimbAudioMixer.mixer",
        "audio_root_folder": EXP_ROOT,
        "one_shot_voice_pool_size": 16,
        "category_mixes": [
            {"category": "Master", "gain_db": -2.0, "muted": False, "solo": False},
            {"category": "SFX", "gain_db": 0.0, "muted": False, "solo": False},
            {"category": "Player", "gain_db": -3.5, "muted": False, "solo": False},
            {"category": "Platforms", "gain_db": -1.5, "muted": False, "solo": False},
            {"category": "Enemies", "gain_db": 0.5, "muted": False, "solo": False},
            {"category": "Powerups", "gain_db": -1.0, "muted": False, "solo": False},
            {"category": "DeathAndCinematics", "gain_db": 0.5, "muted": False, "solo": False},
            {"category": "UI", "gain_db": 0.0, "muted": False, "solo": False},
            {"category": "Ambience", "gain_db": -2.0, "muted": False, "solo": False},
            {"category": "Music", "gain_db": -2.0, "muted": False, "solo": False},
        ],
        "events": [
            {
                "event_id": "Land",
                "display_name": "Landing",
                "category": "Player",
                "gain_db": -5.5,
                "random_gain_min_db": -0.9,
                "random_gain_max_db": 0.7,
                "pitch_semitones": 0.0,
                "random_pitch_min_semitones": -1.2,
                "random_pitch_max_semitones": 1.2,
                "probability": 1.0,
                "delay_seconds": 0.0,
                "min_retrigger_interval": 0.05,
                "max_simultaneous_voices": 3,
                "priority": 170,
                "voice_stealing": "StealOldest",
                "parameter_mapping": {
                    "enabled": True,
                    "parameter_label": "Impact Velocity",
                    "units_label": "u/s",
                    "input_min": 0.0,
                    "input_max": 25.0,
                    "affect_gain": True,
                    "min_gain_db": -7.0,
                    "max_gain_db": 0.5,
                    "affect_pitch": True,
                    "min_pitch_semitones": -0.8,
                    "max_pitch_semitones": 0.8,
                },
                "layers": [
                    layer(
                        "Wood Tap",
                        [
                            var("SFX/Player/Land_WoodTap_01.wav", weight=1.35, gain_db=0.0, pitch_st=0.0),
                            var("SFX/Player/Land_WoodTap_02.wav", weight=1.35, gain_db=0.5, pitch_st=0.2),
                            var("SFX/Player/Land_WoodTap_03.wav", weight=1.25, gain_db=0.3, pitch_st=-0.3),
                            var("SFX/Player/Land_WoodTap_04.wav", weight=1.10, gain_db=0.5, pitch_st=0.0),
                            var("SFX/Player/Land_WoodTap_05.wav", weight=0.85, gain_db=-0.5, pitch_st=-0.5),
                            var("SFX/Player/Land_WoodTap_06.wav", weight=0.85, gain_db=0.8, pitch_st=0.4),
                        ],
                    ),
                    layer(
                        "Subtle Canopy Brush",
                        [var("SFX/Player/Land_LeafBrush_01.wav", weight=1.0)],
                        gain_db=-5.0,
                        rand_pitch=(-2.0, 2.0),
                        probability=0.32,
                        delay_s=0.014,
                    ),
                ],
                "context_overrides": [
                    ctx_override(
                        "BreakableBranch",
                        "Breakable Branch",
                        [
                            layer(
                                "Fragile Stress",
                                [
                                    var("SFX/Player/Land_Breakable_Creak_01.wav", weight=1.2, gain_db=0.0),
                                    var("SFX/Player/Land_Breakable_Hairline_02.wav", weight=1.0, gain_db=1.0),
                                ],
                                rand_pitch=(-1.5, 1.5),
                            )
                        ],
                        gain_offset_db=1.5,
                    )
                ],
            },
            {
                "event_id": "BranchBreak",
                "display_name": "Branch Break",
                "category": "Platforms",
                "gain_db": -1.5,
                "random_gain_min_db": -0.6,
                "random_gain_max_db": 0.6,
                "pitch_semitones": 0.0,
                "random_pitch_min_semitones": -1.2,
                "random_pitch_max_semitones": 1.2,
                "probability": 1.0,
                "delay_seconds": 0.0,
                "min_retrigger_interval": 0.04,
                "max_simultaneous_voices": 3,
                "priority": 96,
                "voice_stealing": "StealOldest",
                "layers": [
                    layer(
                        "Wood Crack",
                        [
                            var("SFX/Platforms/BranchBreak_Snap_01.wav", weight=1.25, gain_db=0.5),
                            var("SFX/Platforms/BranchBreak_Snap_02.wav", weight=1.0, gain_db=2.0),
                        ],
                        delay_s=0.022,
                        rand_pitch=(-1.6, 1.6),
                    ),
                    layer(
                        "Foliage Rustle",
                        [var("SFX/Platforms/BranchBreak_Foliage_01.wav", weight=1.0)],
                        gain_db=-4.5,
                        delay_s=0.055,
                        probability=0.90,
                        rand_pitch=(-2.0, 2.0),
                    ),
                    layer(
                        "Hollow Wood Body",
                        [var("SFX/Platforms/BranchBreak_Body_01.wav", weight=1.0)],
                        gain_db=-7.0,
                        delay_s=0.028,
                        probability=0.70,
                        rand_pitch=(-2.5, 1.0),
                    ),
                ],
            },
            {
                "event_id": "Spring",
                "display_name": "Spring",
                "category": "Powerups",
                "gain_db": -2.5,
                "random_gain_min_db": -0.6,
                "random_gain_max_db": 0.5,
                "pitch_semitones": 0.0,
                "random_pitch_min_semitones": -1.0,
                "random_pitch_max_semitones": 1.5,
                "probability": 1.0,
                "delay_seconds": 0.0,
                "min_retrigger_interval": 0.06,
                "max_simultaneous_voices": 2,
                "priority": 60,
                "voice_stealing": "StealOldest",
                "layers": [
                    layer(
                        "Elastic Bounce",
                        [
                            var("SFX/Powerups/Spring_Bounce_01.wav", weight=1.15, gain_db=-1.5),
                            var("SFX/Powerups/Spring_Bounce_02.wav", weight=1.15, gain_db=0.0),
                            var("SFX/Powerups/Spring_Bounce_03.wav", weight=0.90, gain_db=-0.5),
                        ],
                    ),
                    layer(
                        "Leaf Launch Rustle",
                        [var("SFX/Player/Land_LeafBrush_01.wav", weight=1.0)],
                        gain_db=-6.5,
                        pitch_st=3.0,
                        delay_s=0.012,
                        probability=0.75,
                        rand_pitch=(-1.5, 1.5),
                    ),
                ],
            },
            {
                "event_id": "RocketStart",
                "display_name": "Rocket Start",
                "category": "Powerups",
                "gain_db": -1.5,
                "random_gain_min_db": -0.5,
                "random_gain_max_db": 0.5,
                "pitch_semitones": 0.0,
                "random_pitch_min_semitones": -0.8,
                "random_pitch_max_semitones": 0.8,
                "probability": 1.0,
                "delay_seconds": 0.0,
                "min_retrigger_interval": 0.08,
                "max_simultaneous_voices": 2,
                "priority": 52,
                "voice_stealing": "StealOldest",
                "layers": [
                    layer(
                        "Compressed Air Burst",
                        [var("SFX/Powerups/RocketStart_AirBurst.wav", weight=1.0)],
                        gain_db=-1.0,
                        rand_pitch=(-1.0, 1.0),
                    ),
                    layer(
                        "Upward Launch Sweep",
                        [var("SFX/Powerups/RocketStart_LaunchSweep.wav", weight=1.0)],
                        gain_db=-1.0,
                        delay_s=0.02,
                        rand_pitch=(-0.8, 0.8),
                    ),
                ],
            },
            {
                "event_id": "RocketEnd",
                "display_name": "Rocket End",
                "category": "Powerups",
                "gain_db": -2.5,
                "random_gain_min_db": -0.5,
                "random_gain_max_db": 0.5,
                "pitch_semitones": 0.0,
                "random_pitch_min_semitones": -1.5,
                "random_pitch_max_semitones": 1.0,
                "probability": 1.0,
                "delay_seconds": 0.0,
                "min_retrigger_interval": 0.05,
                "max_simultaneous_voices": 2,
                "priority": 60,
                "voice_stealing": "StealOldest",
                "layers": [
                    layer(
                        "Air Pressure Release",
                        [var("SFX/Powerups/RocketEnd_AirRelease.wav", weight=1.0)],
                    )
                ],
            },
            {
                "event_id": "FreezeStart",
                "display_name": "Freeze Start",
                "category": "Powerups",
                "gain_db": -1.0,
                "random_gain_min_db": -0.4,
                "random_gain_max_db": 0.4,
                "pitch_semitones": 0.0,
                "random_pitch_min_semitones": -0.6,
                "random_pitch_max_semitones": 0.6,
                "probability": 1.0,
                "delay_seconds": 0.0,
                "min_retrigger_interval": 0.08,
                "max_simultaneous_voices": 2,
                "priority": 52,
                "voice_stealing": "StealOldest",
                "parameter_mapping": {
                    "enabled": True,
                    "parameter_label": "Freeze Radius",
                    "units_label": "u",
                    "input_min": 1.0,
                    "input_max": 10.0,
                    "affect_gain": True,
                    "min_gain_db": -3.0,
                    "max_gain_db": 1.5,
                    "affect_pitch": True,
                    "min_pitch_semitones": 1.5,
                    "max_pitch_semitones": -1.0,
                },
                "layers": [
                    layer(
                        "Organic Ice Crackle",
                        [
                            var("SFX/Powerups/FreezeStart_IceCrackle_01.wav", weight=1.0),
                            var("SFX/Powerups/FreezeStart_IceCrackle_02.wav", weight=1.0),
                        ],
                        gain_db=1.0,
                        rand_pitch=(-1.2, 1.2),
                    ),
                    layer(
                        "Crystalline Freeze",
                        [
                            var("SFX/Powerups/FreezeStart_Spell_01.wav", weight=1.0),
                            var("SFX/Powerups/FreezeStart_Spell_02.wav", weight=1.0),
                        ],
                        gain_db=-1.5,
                        delay_s=0.03,
                        rand_pitch=(-0.8, 0.8),
                    ),
                    layer(
                        "Magical Sparkle Tail",
                        [var("SFX/Powerups/FreezeStart_Sparkle.wav", weight=1.0)],
                        gain_db=-4.0,
                        delay_s=0.08,
                        rand_pitch=(-1.0, 1.5),
                    ),
                ],
            },
            {
                "event_id": "FreezeEnd",
                "display_name": "Freeze End",
                "category": "Powerups",
                "gain_db": -3.0,
                "random_gain_min_db": -0.5,
                "random_gain_max_db": 0.5,
                "pitch_semitones": 0.0,
                "random_pitch_min_semitones": -1.0,
                "random_pitch_max_semitones": 1.0,
                "probability": 1.0,
                "delay_seconds": 0.0,
                "min_retrigger_interval": 0.05,
                "max_simultaneous_voices": 2,
                "priority": 64,
                "voice_stealing": "StealOldest",
                "layers": [
                    layer("Ice Thaw Release", [var("SFX/Powerups/FreezeEnd_IceThaw.wav", weight=1.0)])
                ],
            },
            {
                "event_id": "EnemyStomp",
                "display_name": "Enemy Stomp",
                "category": "Enemies",
                "gain_db": -1.5,
                "random_gain_min_db": -0.5,
                "random_gain_max_db": 0.5,
                "pitch_semitones": 0.0,
                "random_pitch_min_semitones": -1.0,
                "random_pitch_max_semitones": 1.0,
                "probability": 1.0,
                "delay_seconds": 0.0,
                "min_retrigger_interval": 0.04,
                "max_simultaneous_voices": 3,
                "priority": 68,
                "voice_stealing": "StealOldest",
                "layers": [
                    layer(
                        "Organic Squish",
                        [
                            var("SFX/Enemies/Stomp_Caterpillar_Squish_01.wav", weight=1.0),
                            var("SFX/Enemies/Stomp_Caterpillar_Squish_02.wav", weight=1.0),
                        ],
                        gain_db=2.0,
                    ),
                    layer(
                        "Elastic Bounce",
                        [
                            var("SFX/Enemies/Stomp_BouncePlop_01.wav", weight=1.1, gain_db=-2.5),
                            var("SFX/Enemies/Stomp_BounceSqueeze_02.wav", weight=1.0, gain_db=-1.5),
                        ],
                        delay_s=0.012,
                    ),
                ],
                "context_overrides": [
                    ctx_override(
                        "Static",
                        "Caterpillar (Static)",
                        [
                            layer(
                                "Organic Caterpillar Squish",
                                [
                                    var("SFX/Enemies/Stomp_Caterpillar_Squish_01.wav", weight=1.0, gain_db=1.5),
                                    var("SFX/Enemies/Stomp_Caterpillar_Squish_02.wav", weight=1.1, gain_db=1.0),
                                ],
                                gain_db=2.0,
                                rand_pitch=(-1.5, 1.5),
                            ),
                            layer(
                                "Soft Rubbery Plop",
                                [
                                    var("SFX/Enemies/Stomp_BouncePlop_01.wav", weight=1.1, gain_db=-3.0),
                                    var("SFX/Enemies/Stomp_BounceSqueeze_02.wav", weight=1.0, gain_db=-2.0),
                                ],
                                delay_s=0.015,
                                rand_pitch=(-1.5, 0.5),
                            ),
                        ],
                        gain_offset_db=0.0,
                        pitch_offset_st=-1.0,
                    ),
                    ctx_override(
                        "Moving",
                        "Bee (Moving)",
                        [
                            layer(
                                "Crisp Bee Bounce",
                                [var("SFX/Enemies/Stomp_Bee_Pop.wav", weight=1.0)],
                                gain_db=-2.0,
                                rand_pitch=(-1.0, 2.0),
                            ),
                            layer(
                                "Bee Wing Buzz Cutoff",
                                [var("SFX/Enemies/Stomp_InsectBuzzTail_01.wav", weight=1.0)],
                                gain_db=-1.5,
                                pitch_st=2.0,
                                delay_s=0.01,
                                rand_pitch=(-1.5, 1.5),
                            ),
                        ],
                        gain_offset_db=0.5,
                    ),
                    ctx_override(
                        "Shooting",
                        "Wasp (Shooting)",
                        [
                            layer(
                                "Punchy Wasp Pop",
                                [var("SFX/Enemies/Stomp_Wasp_Pop.wav", weight=1.0)],
                                gain_db=-0.5,
                                rand_pitch=(-1.0, 1.5),
                            ),
                            layer(
                                "Wasp Wing Flutter",
                                [var("SFX/Enemies/Wasp_Anticipation_02.wav", weight=1.0)],
                                gain_db=-5.5,
                                pitch_st=3.0,
                                delay_s=0.01,
                            ),
                            layer(
                                "High-Value Wood Twinkle",
                                [var("SFX/Enemies/Stomp_WaspRewardChime.wav", weight=1.0)],
                                gain_db=-4.5,
                                pitch_st=2.0,
                                delay_s=0.035,
                            ),
                        ],
                        gain_offset_db=1.5,
                    ),
                ],
            },
            {
                "event_id": "EnemyAnticipation",
                "display_name": "Enemy Anticipation",
                "category": "Enemies",
                "gain_db": 1.5,
                "random_gain_min_db": -0.4,
                "random_gain_max_db": 0.4,
                "pitch_semitones": 0.5,
                "random_pitch_min_semitones": -1.0,
                "random_pitch_max_semitones": 1.5,
                "probability": 1.0,
                "delay_seconds": 0.0,
                "min_retrigger_interval": 0.08,
                "max_simultaneous_voices": 3,
                "priority": 40,
                "voice_stealing": "StealLowestPriority",
                "layers": [
                    layer(
                        "Wasp Telegraph Buzz",
                        [
                            var("SFX/Enemies/Wasp_Anticipation_01.wav", weight=1.25, gain_db=0.5),
                            var("SFX/Enemies/Wasp_Anticipation_02.wav", weight=1.25, gain_db=0.0),
                            var("SFX/Enemies/Wasp_BuzzAccent.wav", weight=0.65, gain_db=-1.0),
                        ],
                    )
                ],
            },
            {
                "event_id": "ProjectileFired",
                "display_name": "Projectile Fired",
                "category": "Enemies",
                "gain_db": -1.5,
                "random_gain_min_db": -0.5,
                "random_gain_max_db": 0.5,
                "pitch_semitones": 0.0,
                "random_pitch_min_semitones": -1.5,
                "random_pitch_max_semitones": 2.0,
                "probability": 1.0,
                "delay_seconds": 0.0,
                "min_retrigger_interval": 0.05,
                "max_simultaneous_voices": 4,
                "priority": 64,
                "voice_stealing": "StealOldest",
                "layers": [
                    layer(
                        "Organic Dart Swish",
                        [
                            var("SFX/Enemies/Wasp_Projectile_Swish_01.wav", weight=1.0, gain_db=-1.0),
                            var("SFX/Enemies/Wasp_Projectile_Swish_02.wav", weight=1.0, gain_db=0.5),
                        ],
                    ),
                    layer(
                        "Air Spit Transient",
                        [var("SFX/Powerups/RocketStart_AirBurst.wav", weight=1.0)],
                        gain_db=-9.5,
                        pitch_st=6.0,
                        probability=0.65,
                    ),
                ],
            },
            {
                "event_id": "PlayerKnockback",
                "display_name": "Player Knockback",
                "category": "Player",
                "gain_db": 0.5,
                "random_gain_min_db": -0.4,
                "random_gain_max_db": 0.4,
                "pitch_semitones": 0.0,
                "random_pitch_min_semitones": -1.2,
                "random_pitch_max_semitones": 1.2,
                "probability": 1.0,
                "delay_seconds": 0.0,
                "min_retrigger_interval": 0.10,
                "max_simultaneous_voices": 2,
                "priority": 44,
                "voice_stealing": "StealOldest",
                "layers": [
                    layer(
                        "Comic Bump",
                        [
                            var("SFX/Player/Player_Knockback_01.wav", weight=1.1, gain_db=-1.0),
                            var("SFX/Player/Player_Knockback_02.wav", weight=1.0, gain_db=0.0),
                        ],
                    ),
                    layer(
                        "Hollow Wood Accent",
                        [var("SFX/Player/Land_WoodTap_05.wav", weight=1.0)],
                        gain_db=-5.0,
                        pitch_st=-3.0,
                    ),
                ],
            },
            {
                "event_id": "PlayerDeath",
                "display_name": "Player Death",
                "category": "DeathAndCinematics",
                "gain_db": -0.5,
                "random_gain_min_db": 0.0,
                "random_gain_max_db": 0.0,
                "pitch_semitones": 0.0,
                "random_pitch_min_semitones": -0.5,
                "random_pitch_max_semitones": 0.5,
                "probability": 1.0,
                "delay_seconds": 0.0,
                "min_retrigger_interval": 0.0,
                "max_simultaneous_voices": 2,
                "priority": 12,
                "voice_stealing": "StealLowestPriority",
                "layers": [
                    layer("Fall Whistle", [var("SFX/Death/Death_FallWhistle.wav", weight=1.0)], gain_db=-2.5)
                ],
                "context_overrides": [
                    ctx_override(
                        "BeeSting",
                        "Bee Sting (Moving Enemy)",
                        [
                            layer("Sting Prick", [var("SFX/Death/Death_InsectSting.wav", weight=1.0)], gain_db=-1.5),
                            layer("Bee Buzz", [var("SFX/Enemies/Wasp_BuzzAccent.wav", weight=1.0)], gain_db=-3.0, delay_s=0.03),
                        ],
                    ),
                    ctx_override(
                        "WaspContact",
                        "Wasp Contact (Shooting Enemy)",
                        [
                            layer("Wasp Sting", [var("SFX/Death/Death_InsectSting.wav", weight=1.0)], gain_db=-1.0, pitch_st=-1.5),
                            layer("Wasp Buzz", [var("SFX/Enemies/Wasp_BuzzAccent.wav", weight=1.0)], gain_db=-2.0, pitch_st=-1.5, delay_s=0.025),
                        ],
                    ),
                    ctx_override(
                        "WaspProjectile",
                        "Wasp Projectile Impact",
                        [
                            layer("Dart Sting", [var("SFX/Death/Death_InsectSting.wav", weight=1.0)], gain_db=-1.0, pitch_st=2.0),
                            layer("Dart Swish Tail", [var("SFX/Enemies/Wasp_Projectile_Swish_01.wav", weight=1.0)], gain_db=-4.5),
                        ],
                    ),
                    ctx_override(
                        "LethalCaterpillar",
                        "Caterpillar (Static Enemy)",
                        [
                            layer("Wood Knock Catch", [var("SFX/Death/Death_CaterpillarKnock.wav", weight=1.0)], gain_db=-1.0),
                            layer("Organic Squish", [var("SFX/Enemies/Stomp_Caterpillar_Squish_02.wav", weight=1.0)], gain_db=-3.0, pitch_st=-3.0),
                        ],
                    ),
                    ctx_override(
                        "BreakableBranchFall",
                        "Breakable Branch Fall",
                        [
                            layer("Fall Whistle", [var("SFX/Death/Death_FallWhistle.wav", weight=1.0)], gain_db=-2.5),
                            layer("Echoing Twig Snap", [var("SFX/Platforms/BranchBreak_Snap_02.wav", weight=1.0)], gain_db=-5.0),
                        ],
                    ),
                    ctx_override(
                        "KnockbackFall",
                        "Knockback Fall",
                        [
                            layer("Fall Whistle", [var("SFX/Death/Death_FallWhistle.wav", weight=1.0)], gain_db=-2.5, pitch_st=-1.0),
                            layer("Tumble Bounce", [var("SFX/Player/Player_Knockback_02.wav", weight=1.0)], gain_db=-6.0),
                        ],
                    ),
                    ctx_override(
                        "OrdinaryFall",
                        "Ordinary Fall",
                        [
                            layer("Fall Whistle", [var("SFX/Death/Death_FallWhistle.wav", weight=1.0)], gain_db=-2.5),
                        ],
                    ),
                ],
            },
            {
                "event_id": "DeathImpact",
                "display_name": "Death Impact",
                "category": "DeathAndCinematics",
                "gain_db": -1.0,
                "random_gain_min_db": 0.0,
                "random_gain_max_db": 0.0,
                "pitch_semitones": 0.0,
                "random_pitch_min_semitones": -0.5,
                "random_pitch_max_semitones": 0.5,
                "probability": 1.0,
                "delay_seconds": 0.0,
                "min_retrigger_interval": 0.0,
                "max_simultaneous_voices": 2,
                "priority": 12,
                "voice_stealing": "StealLowestPriority",
                "layers": [
                    layer("Stylized Hit-Stop Thump", [var("SFX/Death/Death_ImpactThump.wav", weight=1.0)])
                ],
            },
            {
                "event_id": "DeathCauseRevealed",
                "display_name": "Cause Revealed",
                "category": "DeathAndCinematics",
                "gain_db": -1.5,
                "random_gain_min_db": 0.0,
                "random_gain_max_db": 0.0,
                "pitch_semitones": 0.0,
                "random_pitch_min_semitones": 0.0,
                "random_pitch_max_semitones": 0.0,
                "probability": 1.0,
                "delay_seconds": 0.0,
                "min_retrigger_interval": 0.0,
                "max_simultaneous_voices": 2,
                "priority": 16,
                "voice_stealing": "StealLowestPriority",
                "layers": [
                    layer("Descending Marimba Reveal", [var("SFX/Death/Death_CauseReveal_Marimba.wav", weight=1.0)])
                ],
                "context_overrides": [
                    ctx_override(
                        "BeeSting",
                        "Bee Sting (Moving Enemy)",
                        [
                            layer("Descending Marimba Reveal", [var("SFX/Death/Death_CauseReveal_Marimba.wav", weight=1.0)]),
                            layer("Subtle Bee Buzz", [var("SFX/Enemies/Wasp_BuzzAccent.wav", weight=1.0)], gain_db=-8.5, pitch_st=2.0, delay_s=0.08),
                        ],
                    ),
                    ctx_override(
                        "WaspContact",
                        "Wasp Contact (Shooting Enemy)",
                        [
                            layer("Descending Marimba Reveal", [var("SFX/Death/Death_CauseReveal_Marimba.wav", weight=1.0)]),
                            layer("Subtle Wasp Buzz", [var("SFX/Enemies/Wasp_BuzzAccent.wav", weight=1.0)], gain_db=-8.0, delay_s=0.08),
                        ],
                    ),
                    ctx_override(
                        "WaspProjectile",
                        "Wasp Projectile Impact",
                        [
                            layer("Descending Marimba Reveal", [var("SFX/Death/Death_CauseReveal_Marimba.wav", weight=1.0)]),
                            layer("Subtle Wasp Buzz", [var("SFX/Enemies/Wasp_BuzzAccent.wav", weight=1.0)], gain_db=-8.5, pitch_st=1.0, delay_s=0.08),
                        ],
                    ),
                ],
            },
            {
                "event_id": "DeathResultsPresented",
                "display_name": "Results Presented",
                "category": "DeathAndCinematics",
                "gain_db": -2.5,
                "random_gain_min_db": 0.0,
                "random_gain_max_db": 0.0,
                "pitch_semitones": 0.0,
                "random_pitch_min_semitones": 0.0,
                "random_pitch_max_semitones": 0.0,
                "probability": 1.0,
                "delay_seconds": 0.0,
                "min_retrigger_interval": 0.0,
                "max_simultaneous_voices": 2,
                "priority": 16,
                "voice_stealing": "StealLowestPriority",
                "layers": [
                    layer("Warm Mallet Cadence", [var("SFX/Death/Death_Results_Mallet.wav", weight=1.0)])
                ],
            },
            {
                "event_id": "PatternEntered",
                "display_name": "Pattern Entered",
                "category": "Platforms",
                "gain_db": -8.5,
                "random_gain_min_db": -0.5,
                "random_gain_max_db": 0.5,
                "pitch_semitones": 0.0,
                "random_pitch_min_semitones": -0.8,
                "random_pitch_max_semitones": 0.8,
                "probability": 1.0,
                "delay_seconds": 0.0,
                "min_retrigger_interval": 0.25,
                "max_simultaneous_voices": 2,
                "priority": 196,
                "voice_stealing": "StealOldest",
                "parameter_mapping": {
                    "enabled": True,
                    "parameter_label": "Pattern Intensity",
                    "units_label": "",
                    "input_min": 0.0,
                    "input_max": 1.0,
                    "affect_gain": True,
                    "min_gain_db": -3.5,
                    "max_gain_db": 1.5,
                    "affect_pitch": True,
                    "min_pitch_semitones": -1.0,
                    "max_pitch_semitones": 1.5,
                },
                "layers": [
                    layer(
                        "Hollow Bamboo Chime",
                        [
                            var("SFX/Platforms/Pattern_Enter_Bamboo_01.wav", weight=1.0),
                            var("SFX/Platforms/Pattern_Enter_Bamboo_02.wav", weight=1.0, gain_db=1.0),
                        ],
                    )
                ],
                "context_overrides": [
                    ctx_override(
                        "Recovery",
                        "Recovery",
                        [layer("Welcoming Chime", [var("SFX/Platforms/Pattern_Enter_RecoveryChime.wav", weight=1.0)])],
                        gain_offset_db=1.5,
                    ),
                    ctx_override(
                        "PowerupAssisted",
                        "PowerupAssisted",
                        [layer("Welcoming Chime", [var("SFX/Platforms/Pattern_Enter_RecoveryChime.wav", weight=1.0)])],
                        gain_offset_db=1.5,
                        pitch_offset_st=1.0,
                    ),
                    ctx_override(
                        "EnemyGauntlet",
                        "EnemyGauntlet",
                        [layer("Subtle Tension Air", [var("SFX/Platforms/Pattern_Enter_ChallengeAir.wav", weight=1.0)])],
                        gain_offset_db=2.0,
                    ),
                    ctx_override(
                        "ShootingCorridor",
                        "ShootingCorridor",
                        [layer("Subtle Tension Air", [var("SFX/Platforms/Pattern_Enter_ChallengeAir.wav", weight=1.0)])],
                        gain_offset_db=2.0,
                        pitch_offset_st=1.0,
                    ),
                ],
            },
            {
                "event_id": "PatternCompleted",
                "display_name": "Pattern Completed",
                "category": "Platforms",
                "gain_db": -7.0,
                "random_gain_min_db": -0.4,
                "random_gain_max_db": 0.4,
                "pitch_semitones": 0.0,
                "random_pitch_min_semitones": -0.6,
                "random_pitch_max_semitones": 1.0,
                "probability": 1.0,
                "delay_seconds": 0.0,
                "min_retrigger_interval": 0.20,
                "max_simultaneous_voices": 2,
                "priority": 192,
                "voice_stealing": "StealOldest",
                "layers": [
                    layer(
                        "Organic Wood Twinkle",
                        [
                            var("SFX/Platforms/Pattern_Complete_Wood_01.wav", weight=1.0, gain_db=1.0),
                            var("SFX/Platforms/Pattern_Complete_Wood_02.wav", weight=1.0, gain_db=0.0),
                        ],
                    )
                ],
            },
        ],
        "loops": [
            {
                "loop_id": "RocketLoop",
                "display_name": "Rocket Loop",
                "category": "Powerups",
                "clip_path": clip_path("SFX/Powerups/Rocket_Loop_Seamless.wav"),
                "gain_db": -5.5,
                "pitch_semitones": 0.0,
                "fade_in_seconds": 0.10,
                "fade_out_seconds": 0.16,
                "pause_behavior": "FadeOutAndPause",
                "restart_on_retrigger": False,
                "stereo_pan": 0.0,
            },
            {
                "loop_id": "FreezeLoop",
                "display_name": "Freeze Loop",
                "category": "Powerups",
                "clip_path": clip_path("SFX/Powerups/Freeze_Loop_Seamless.wav"),
                "gain_db": -7.0,
                "pitch_semitones": 0.0,
                "fade_in_seconds": 0.25,
                "fade_out_seconds": 0.30,
                "pause_behavior": "FadeOutAndPause",
                "restart_on_retrigger": False,
                "stereo_pan": 0.0,
            },
        ],
    }


def simulate_gameplay_mix(manifest: Dict[str, Any]) -> Dict[str, Any]:
    """Deterministically mix a representative 26-second TreeClimb gameplay sequence to check
    headroom, clipping, overlapping bursts, and relative event loudness hierarchy.

    NOTE: Purely technical DSP verification, NOT human critical listening.
    """
    ff = find_ffmpeg()
    sr = 44100
    total_s = 26.0
    bus = np.zeros((int(sr * total_s), 2), dtype=np.float64)

    cat_gains = {m["category"]: float(m["gain_db"]) for m in manifest["category_mixes"]}
    master_db = cat_gains.get("Master", -2.0)
    sfx_db = cat_gains.get("SFX", 0.0)
    events_by_id = {e["event_id"]: e for e in manifest["events"]}
    loops_by_id = {l["loop_id"]: l for l in manifest["loops"]}

    cache: Dict[str, np.ndarray] = {}

    def load_stereo(unity_clip_path: str) -> np.ndarray:
        if unity_clip_path not in cache:
            samples, _ = decode_to_float32(Path(unity_clip_path), sample_rate=sr, channels=2, ffmpeg_bin=ff)
            cache[unity_clip_path] = samples.astype(np.float64)
        return cache[unity_clip_path]

    def db_to_lin(db: float) -> float:
        return 10.0 ** (db / 20.0)

    event_peaks_db: Dict[str, List[float]] = {}

    def mix_event(t_s: float, event_id: str, override_key: str | None = None, param_norm: float = 0.5, var_idx: int = 0):
        ev = events_by_id[event_id]
        cat_db = cat_gains.get(ev["category"], 0.0)
        base_db = float(ev["gain_db"]) + cat_db + sfx_db + master_db
        pm = ev.get("parameter_mapping") or {}
        if pm.get("enabled") and pm.get("affect_gain"):
            base_db += pm["min_gain_db"] + (pm["max_gain_db"] - pm["min_gain_db"]) * param_norm

        layers = ev["layers"]
        if override_key:
            for ov in ev.get("context_overrides") or []:
                if ov["context_key"] == override_key and ov["enabled"]:
                    layers = ov["layers"]
                    base_db += float(ov.get("gain_offset_db", 0.0))
                    break

        rendered = np.zeros((int(sr * 2.5), 2), dtype=np.float64)
        max_len = 0
        for ly in layers:
            if not ly.get("enabled", True):
                continue
            vars_list = ly.get("variations") or []
            if not vars_list:
                continue
            v = vars_list[var_idx % len(vars_list)]
            clip = load_stereo(v["clip_path"])
            g_db = base_db + float(ly.get("gain_db", 0.0)) + float(v.get("gain_offset_db", 0.0))
            delay_frames = int(round((float(ev.get("delay_seconds", 0.0)) + float(ly.get("delay_seconds", 0.0))) * sr))
            end_f = min(rendered.shape[0], delay_frames + clip.shape[0])
            n_copy = end_f - delay_frames
            if n_copy > 0:
                rendered[delay_frames:end_f] += clip[:n_copy] * db_to_lin(g_db)
                max_len = max(max_len, end_f)

        if max_len > 0:
            seg = rendered[:max_len]
            pk = float(np.max(np.abs(seg)))
            pk_db = 20.0 * math.log10(pk + 1e-12)
            label = f"{event_id}:{override_key}" if override_key else event_id
            event_peaks_db.setdefault(label, []).append(round(pk_db, 2))
            i0 = int(round(t_s * sr))
            i1 = min(bus.shape[0], i0 + max_len)
            bus[i0:i1] += seg[: i1 - i0]

    def mix_loop(t_start: float, t_end: float, loop_id: str):
        lp = loops_by_id[loop_id]
        clip = load_stereo(lp["clip_path"])
        g_db = float(lp["gain_db"]) + cat_gains.get(lp["category"], 0.0) + sfx_db + master_db
        n_total = int(round((t_end - t_start) * sr))
        tiled = np.tile(clip, (math.ceil(n_total / clip.shape[0]) + 1, 1))[:n_total].copy()
        n_fi = min(n_total // 2, int(round(float(lp["fade_in_seconds"]) * sr)))
        n_fo = min(n_total // 2, int(round(float(lp["fade_out_seconds"]) * sr)))
        if n_fi > 1:
            tiled[:n_fi] *= np.linspace(0.0, 1.0, n_fi)[:, None]
        if n_fo > 1:
            tiled[-n_fo:] *= np.linspace(1.0, 0.0, n_fo)[:, None]
        tiled *= db_to_lin(g_db)
        event_peaks_db.setdefault(loop_id, []).append(round(20.0 * math.log10(float(np.max(np.abs(tiled))) + 1e-12), 2))
        i0 = int(round(t_start * sr))
        i1 = min(bus.shape[0], i0 + n_total)
        bus[i0:i1] += tiled[: i1 - i0]

    # Representative 26s TreeClimb gameplay sequence:
    # 0.5-3.5s: Normal landings + PatternEntered + Breakable land + BranchBreak
    for idx, t in enumerate([0.5, 1.15, 1.8, 2.45]):
        mix_event(t, "Land", param_norm=0.55, var_idx=idx)
    mix_event(2.0, "PatternEntered", param_norm=0.4)
    mix_event(3.1, "Land", override_key="BreakableBranch", param_norm=0.6)
    mix_event(3.1, "BranchBreak", var_idx=0)
    mix_event(3.75, "Land", param_norm=0.7, var_idx=4)

    # 4.4s: Spring bounce -> high velocity landing
    mix_event(4.4, "Spring", var_idx=0)
    mix_event(5.45, "Land", param_norm=0.9, var_idx=5)
    mix_event(5.6, "PatternCompleted", var_idx=0)

    # 6.2s: Rocket powerup (start + 1.4s loop + end)
    mix_event(6.2, "RocketStart")
    mix_loop(6.2, 7.6, "RocketLoop")
    mix_event(7.6, "RocketEnd")
    mix_event(8.4, "Land", param_norm=0.6, var_idx=1)

    # 9.2s: Enemies — Caterpillar knockback, Caterpillar stomp, Bee stomp
    mix_event(9.2, "PlayerKnockback", var_idx=0)
    mix_event(10.0, "EnemyStomp", override_key="Static", var_idx=0)
    mix_event(10.8, "EnemyStomp", override_key="Moving", var_idx=0)

    # 11.8s: Freeze powerup (start + 5s loop + overlapping landings & Wasp anticipation/shot/stomp + end)
    mix_event(11.8, "FreezeStart", param_norm=0.5)
    mix_loop(11.8, 16.8, "FreezeLoop")
    mix_event(12.6, "Land", param_norm=0.5, var_idx=2)
    mix_event(13.4, "EnemyAnticipation", var_idx=0)
    mix_event(13.75, "ProjectileFired", var_idx=0)
    mix_event(14.3, "EnemyStomp", override_key="Shooting", var_idx=0)
    mix_event(15.2, "Land", override_key="BreakableBranch", param_norm=0.55, var_idx=1)
    mix_event(15.2, "BranchBreak", var_idx=1)
    mix_event(16.8, "FreezeEnd")

    # 18.0s: Sky-biome Wasp encounter (high-priority warning + shot + landing overlap)
    mix_event(18.0, "PatternEntered", override_key="ShootingCorridor", param_norm=0.85)
    mix_event(18.5, "Land", param_norm=0.55, var_idx=3)
    mix_event(18.55, "EnemyAnticipation", var_idx=1)
    mix_event(18.85, "ProjectileFired", var_idx=1)

    # 20.0s: Full 4-phase Enemy Death Sequence (WaspProjectile)
    mix_event(20.0, "PlayerDeath", override_key="WaspProjectile")
    mix_event(20.0, "DeathImpact")
    mix_event(20.63, "DeathCauseRevealed", override_key="WaspProjectile")
    mix_event(21.30, "DeathResultsPresented")

    # 23.5s: Ordinary Fall Death
    mix_event(23.5, "PlayerDeath", override_key="OrdinaryFall")
    mix_event(23.8, "DeathResultsPresented")

    master_peak = float(np.max(np.abs(bus)))
    master_peak_db = round(20.0 * math.log10(master_peak + 1e-12), 2)
    master_rms_db = round(20.0 * math.log10(float(np.sqrt(np.mean(bus ** 2))) + 1e-12), 2)
    clipped = int(np.sum(np.abs(bus) >= 0.999))

    # Max overlapping peak in 100ms windows
    win = int(sr * 0.1)
    n_w = bus.shape[0] // win
    w_peaks = [float(np.max(np.abs(bus[i*win:(i+1)*win]))) for i in range(n_w)]
    hot_moment_s = round(int(np.argmax(w_peaks)) * 0.1, 2)

    hierarchy = {k: round(float(np.mean(v)), 2) for k, v in sorted(event_peaks_db.items())}
    return {
        "simulation_duration_s": total_s,
        "master_peak_dbfs": master_peak_db,
        "master_rms_dbfs": master_rms_db,
        "clipped_samples": clipped,
        "headroom_remaining_db": round(-master_peak_db, 2),
        "loudest_moment_seconds": hot_moment_s,
        "event_mean_peak_dbfs": hierarchy,
        "disclaimer": "Deterministic DSP mix simulation only; not equivalent to human critical listening.",
    }


def main() -> None:
    manifest = build_manifest()
    out_path = TOOLKIT_DIR / "local_state" / "unity_audio_manifest.json"
    write_unity_manifest(manifest, out_path)
    print(f"Wrote validated Unity audio manifest -> {out_path}")

    sim = simulate_gameplay_mix(manifest)
    sim_path = TOOLKIT_DIR / "local_state" / "mix_simulation_report.json"
    with sim_path.open("w", encoding="utf-8") as handle:
        json.dump(sim, handle, indent=2)
    print(json.dumps(sim, indent=2))


if __name__ == "__main__":
    main()
