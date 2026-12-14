"""Non-destructive audio preparation pipeline for TreeClimb AgentSoundDesign.

Reads immutable 320 kbps MP3 masters from Tools/SoundSourcing/local_state/raw_downloads/,
performs documented DSP preparation (trimming, short fades, subtle EQ via FFmpeg filters,
equal-power loop crossfading, mono/stereo channel formatting, and intentional layering),
writes clean 44.1 kHz 16-bit PCM WAV files to a local processed folder, verifies every
output clip via audio_analysis.py, and updates provenance_manifest.json.
"""

from __future__ import annotations

import json
import math
import subprocess
import sys
from pathlib import Path
from typing import Any, Dict, List, Optional, Tuple

import numpy as np

TOOLKIT_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(TOOLKIT_DIR))

from audio_analysis import (
    analyze_audio_file,
    decode_to_float32,
    find_ffmpeg,
    make_seamless_loop,
    save_pcm_wav,
)
from provenance import ProvenanceStore


STATE_DIR = TOOLKIT_DIR / "local_state"
RAW_DIR = STATE_DIR / "raw_downloads"
PROC_DIR = STATE_DIR / "processed"
UNITY_EXP_ROOT = Path("Assets/Prototypes/TreeClimb/Audio/AgentExperiment")
SR = 44100


def apply_ffmpeg_filter(
    raw_path: Path,
    af_chain: str,
    channels: int,
    ffmpeg_bin: str,
) -> np.ndarray:
    """Decode and apply deterministic FFmpeg linear filters (HPF/LPF/etc.) into float32."""
    cmd = [
        ffmpeg_bin,
        "-v",
        "error",
        "-i",
        str(raw_path),
    ]
    if af_chain:
        cmd += ["-af", af_chain]
    cmd += [
        "-f",
        "f32le",
        "-acodec",
        "pcm_f32le",
        "-ar",
        str(SR),
        "-ac",
        str(channels),
        "pipe:1",
    ]
    proc = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE, check=True)
    raw = np.frombuffer(proc.stdout, dtype=np.float32)
    usable = (raw.size // channels) * channels
    return raw[:usable].reshape(-1, channels)


def slice_and_fade(
    samples: np.ndarray,
    start_s: float,
    end_s: Optional[float],
    fade_in_ms: float = 4.0,
    fade_out_ms: float = 20.0,
    gain_db: float = 0.0,
    peak_ceiling_db: float = -1.2,
) -> np.ndarray:
    """Slice [start_s, end_s], apply smooth fades, optional gain, and safety peak ceiling."""
    i0 = max(0, int(round(start_s * SR)))
    i1 = samples.shape[0] if end_s is None else min(samples.shape[0], int(round(end_s * SR)))
    if i1 <= i0 + 64:
        raise ValueError(f"Invalid slice [{start_s}, {end_s}] on length {samples.shape[0]/SR:.3f}s")

    seg = samples[i0:i1].copy()

    # Remove DC offset cleanly
    seg -= np.mean(seg, axis=0, keepdims=True)

    # Apply requested gain
    if abs(gain_db) > 1e-4:
        seg *= float(10.0 ** (gain_db / 20.0))

    # Apply smooth half-cosine fades to prevent clicks
    n_in = min(seg.shape[0] // 3, int(round(fade_in_ms * 0.001 * SR)))
    if n_in > 1:
        t_in = np.linspace(0.0, math.pi, n_in, dtype=np.float32)[:, None]
        seg[:n_in] *= 0.5 * (1.0 - np.cos(t_in))

    n_out = min(seg.shape[0] // 2, int(round(fade_out_ms * 0.001 * SR)))
    if n_out > 1:
        t_out = np.linspace(0.0, math.pi, n_out, dtype=np.float32)[:, None]
        seg[-n_out:] *= 0.5 * (1.0 + np.cos(t_out))

    # Safety ceiling ONLY if exceeding peak_ceiling_db (never blanket-normalizes quiet sounds!)
    peak = float(np.max(np.abs(seg)))
    ceiling_lin = float(10.0 ** (peak_ceiling_db / 20.0))
    if peak > ceiling_lin:
        seg *= ceiling_lin / peak

    return seg


def resolve_raw_by_prefix(prov_assets: Dict[str, Any], prefix: str) -> Tuple[str, Path]:
    for sid, rec in prov_assets.items():
        if sid.startswith(prefix):
            return sid, Path(rec["local_raw_path"])
    raise KeyError(f"No downloaded asset matching prefix: {prefix}")


def main() -> None:
    ff = find_ffmpeg()
    prov = ProvenanceStore(STATE_DIR / "provenance_manifest.json")
    assets = prov.all_assets()

    if PROC_DIR.exists():
        # Clean previous processed outputs cleanly without touching raw_downloads
        for f in PROC_DIR.rglob("*.wav"):
            f.unlink()
    PROC_DIR.mkdir(parents=True, exist_ok=True)

    # Clip preparation recipes:
    # (output_rel_path, source_prefix, channels, af_chain, start_s, end_s, fade_in_ms, fade_out_ms, gain_db, processing_notes)
    single_recipes: List[Tuple[str, str, int, str, float, Optional[float], float, float, float, List[str]]] = [
        # --- LANDING (Normal: 6 cohesive warm hollow wood taps, mono, < 220ms) ---
        ("SFX/Player/Land_WoodTap_01.wav", "274fb7da", 1, "highpass=f=70,lowpass=f=5500", 0.37, 0.56, 3.0, 25.0, 2.0,
         ["mono fold-down", "HPF 70 Hz / LPF 5.5 kHz warmth", "sliced single acoustic wood tap [0.37-0.56s]", "3ms/25ms fades", "+2.0 dB working level"]),
        ("SFX/Player/Land_WoodTap_02.wav", "274fb7da", 1, "highpass=f=70,lowpass=f=5500", 1.33, 1.54, 3.0, 25.0, 1.5,
         ["mono fold-down", "HPF 70 Hz / LPF 5.5 kHz warmth", "sliced single acoustic wood tap [1.33-1.54s]", "3ms/25ms fades", "+1.5 dB working level"]),
        ("SFX/Player/Land_WoodTap_03.wav", "274fb7da", 1, "highpass=f=70,lowpass=f=5500", 3.05, 3.27, 3.0, 25.0, 1.5,
         ["mono fold-down", "HPF 70 Hz / LPF 5.5 kHz warmth", "sliced single acoustic wood tap [3.05-3.27s]", "3ms/25ms fades", "+1.5 dB working level"]),
        ("SFX/Player/Land_WoodTap_04.wav", "274fb7da", 1, "highpass=f=70,lowpass=f=5500", 4.47, 4.66, 3.0, 25.0, 2.0,
         ["mono fold-down", "HPF 70 Hz / LPF 5.5 kHz warmth", "sliced single acoustic wood tap [4.47-4.66s]", "3ms/25ms fades", "+2.0 dB working level"]),
        ("SFX/Player/Land_WoodTap_05.wav", "331aefcd", 1, "highpass=f=75,lowpass=f=5200", 0.008, 0.21, 2.0, 28.0, -1.5,
         ["mono fold-down", "HPF 75 Hz / LPF 5.2 kHz", "trimmed leading silence (8ms)", "2ms/28ms fades", "-1.5 dB match"]),
        ("SFX/Player/Land_WoodTap_06.wav", "135c886b", 1, "highpass=f=75,lowpass=f=5200", 0.012, 0.21, 2.0, 28.0, -1.5,
         ["mono fold-down", "HPF 75 Hz / LPF 5.2 kHz", "trimmed leading silence (12ms)", "2ms/28ms fades", "-1.5 dB match"]),

        # Subtle leaf brush accent for low-probability Layer 2 on Land
        ("SFX/Player/Land_LeafBrush_01.wav", "5744fdc0", 1, "highpass=f=450,lowpass=f=7000", 1.82, 2.16, 12.0, 60.0, -3.0,
         ["mono fold-down", "HPF 450 Hz / LPF 7.0 kHz soft foliage", "sliced short gentle leaf brush [1.82-2.16s]", "12ms/60ms fades"]),

        # --- LANDING OVERRIDE: Breakable Weak Branch (fragile dry stress, mono, short so it complements BranchBreak) ---
        ("SFX/Player/Land_Breakable_Creak_01.wav", "04ec1b7a", 1, "highpass=f=180,lowpass=f=6800", 0.048, 0.24, 3.0, 30.0, -2.5,
         ["mono fold-down", "HPF 180 Hz / LPF 6.8 kHz dry wood creak", "trimmed to initial fragile stress gesture [0.048-0.24s]", "3ms/30ms fades"]),
        ("SFX/Player/Land_Breakable_Hairline_02.wav", "e26b7e83", 1, "highpass=f=220,lowpass=f=7200", 0.068, 0.27, 2.0, 30.0, -3.5,
         ["mono fold-down", "HPF 220 Hz / LPF 7.2 kHz", "trimmed 68ms leading silence", "-3.5 dB attenuation to remove source clipping"]),

        # --- BRANCH BREAK (Layer 1: Crisp dry snap; Layer 2: Dried foliage rustle; Layer 3: Subtle wood drop body) ---
        ("SFX/Platforms/BranchBreak_Snap_01.wav", "901cb3c2", 1, "highpass=f=120,lowpass=f=8500", 0.515, 0.94, 2.0, 45.0, -1.0,
         ["mono fold-down", "HPF 120 Hz / LPF 8.5 kHz", "trimmed 515ms pre-snap handling noise to place sharp snap at onset [0.515-0.94s]", "2ms/45ms fades"]),
        ("SFX/Platforms/BranchBreak_Snap_02.wav", "55cbb479", 1, "highpass=f=120,lowpass=f=8500", 0.100, 0.56, 2.0, 45.0, -1.0,
         ["mono fold-down", "HPF 120 Hz / LPF 8.5 kHz", "trimmed 100ms leading silence and excess tail", "2ms/45ms fades"]),
        ("SFX/Platforms/BranchBreak_Foliage_01.wav", "5744fdc0", 1, "highpass=f=350,lowpass=f=8200", 0.25, 0.78, 10.0, 80.0, -2.0,
         ["mono fold-down", "HPF 350 Hz / LPF 8.2 kHz", "sliced brisk dry foliage burst [0.25-0.78s]", "10ms/80ms fades"]),
        ("SFX/Platforms/BranchBreak_Body_01.wav", "b915238b", 1, "highpass=f=90,lowpass=f=3200", 0.165, 0.42, 3.0, 45.0, -3.5,
         ["mono fold-down", "HPF 90 Hz / LPF 3.2 kHz warm wood body", "sliced main hollow wood drop [0.165-0.42s]", "3ms/45ms fades"]),

        # --- SPRING (3 cohesive elastic bounce variations, mono, tight start) ---
        ("SFX/Powerups/Spring_Bounce_01.wav", "02cdb2cf", 1, "highpass=f=80,lowpass=f=7500", 0.068, 0.78, 3.0, 60.0, -2.5,
         ["mono fold-down", "HPF 80 Hz / LPF 7.5 kHz", "trimmed 68ms leading silence and tail", "3ms/60ms fades"]),
        ("SFX/Powerups/Spring_Bounce_02.wav", "f3c94973", 1, "highpass=f=80,lowpass=f=7500", 0.00, 0.55, 2.0, 45.0, -1.0,
         ["mono fold-down", "HPF 80 Hz / LPF 7.5 kHz", "trimmed tail cleanly", "2ms/45ms fades"]),
        ("SFX/Powerups/Spring_Bounce_03.wav", "ae488c67", 1, "highpass=f=80,lowpass=f=7500", 0.004, 0.62, 2.0, 65.0, -2.0,
         ["mono fold-down", "HPF 80 Hz / LPF 7.5 kHz", "trimmed 1.2s empty tail", "2ms/65ms fades"]),

        # --- ROCKET START & END ---
        ("SFX/Powerups/RocketStart_AirBurst.wav", "b3dacf5b", 1, "highpass=f=180,lowpass=f=7800", 0.008, 0.30, 2.0, 35.0, -2.5,
         ["mono fold-down", "HPF 180 Hz / LPF 7.8 kHz softened high air burst", "trimmed 8ms lead", "2ms/35ms fades"]),
        ("SFX/Powerups/RocketStart_LaunchSweep.wav", "6ebdd805", 2, "highpass=f=90,lowpass=f=8500", 0.00, 0.72, 3.0, 75.0, -3.5,
         ["stereo preserved", "HPF 90 Hz / LPF 8.5 kHz", "-3.5 dB attenuation to eliminate 15 clipped source samples", "trimmed to 0.72s for smooth RocketLoop handoff"]),
        ("SFX/Powerups/RocketEnd_AirRelease.wav", "196129cb", 1, "highpass=f=140,lowpass=f=7200", 0.025, 0.23, 3.0, 30.0, -1.5,
         ["mono fold-down", "HPF 140 Hz / LPF 7.2 kHz", "trimmed 25ms lead", "3ms/30ms fades"]),

        # --- FREEZE START (Layer 1: Organic ice crackle x2; Layer 2: Crystalline spell x2; Layer 3: Magical sparkle) & END ---
        ("SFX/Powerups/FreezeStart_IceCrackle_01.wav", "4777652a", 1, "highpass=f=220,lowpass=f=9500", 0.82, 1.32, 4.0, 65.0, 3.5,
         ["mono fold-down", "HPF 220 Hz / LPF 9.5 kHz crisp real ice", "sliced organic ice crackle gesture 1 [0.82-1.32s]", "+3.5 dB working level"]),
        ("SFX/Powerups/FreezeStart_IceCrackle_02.wav", "4777652a", 1, "highpass=f=220,lowpass=f=9500", 2.64, 3.12, 4.0, 65.0, 4.0,
         ["mono fold-down", "HPF 220 Hz / LPF 9.5 kHz crisp real ice", "sliced organic ice crackle gesture 2 [2.64-3.12s]", "+4.0 dB working level"]),
        ("SFX/Powerups/FreezeStart_Spell_01.wav", "a5eb85fd", 2, "highpass=f=110,lowpass=f=10000", 0.02, 1.35, 6.0, 140.0, 5.5,
         ["stereo preserved", "HPF 110 Hz / LPF 10 kHz", "trimmed 20ms lead and long tail to 1.33s", "+5.5 dB working level"]),
        ("SFX/Powerups/FreezeStart_Spell_02.wav", "5e577353", 2, "highpass=f=140,lowpass=f=9500", 0.255, 1.55, 6.0, 140.0, 6.5,
         ["stereo preserved", "HPF 140 Hz / LPF 9.5 kHz", "removed 255ms dead lead-in", "+6.5 dB working level"]),
        ("SFX/Powerups/FreezeStart_Sparkle.wav", "ef38a193", 2, "highpass=f=400,lowpass=f=10500", 0.005, 1.45, 10.0, 180.0, 6.0,
         ["stereo preserved", "HPF 400 Hz / LPF 10.5 kHz crystalline shimmer", "trimmed 2.4s silent tail", "+6.0 dB working level"]),
        ("SFX/Powerups/FreezeEnd_IceThaw.wav", "2e0bfabd", 2, "highpass=f=200,lowpass=f=9500", 0.00, 1.15, 6.0, 150.0, 2.5,
         ["stereo preserved", "HPF 200 Hz / LPF 9.5 kHz", "trimmed to 1.15s gentle thaw fade", "+2.5 dB working level"]),

        # --- ENEMIES: Distinct Caterpillar / Bee / Wasp Stomp Layers + Wasp Anticipation + Projectile ---
        # Caterpillar organic fruit squish layer (2 slices from pineapple squish foley)
        ("SFX/Enemies/Stomp_Caterpillar_Squish_01.wav", "1d6f9513", 1, "highpass=f=220,lowpass=f=5800", 2.31, 2.48, 4.0, 30.0, 12.0,
         ["mono fold-down", "HPF 220 Hz / LPF 5.8 kHz organic foley squish", "sliced tactile fruit squish 1 [2.31-2.48s]", "+12 dB working level (quiet raw foley)"]),
        ("SFX/Enemies/Stomp_Caterpillar_Squish_02.wav", "1d6f9513", 1, "highpass=f=220,lowpass=f=5800", 3.04, 3.26, 4.0, 35.0, 11.0,
         ["mono fold-down", "HPF 220 Hz / LPF 5.8 kHz organic foley squish", "sliced tactile fruit squish 2 [3.04-3.26s]", "+11 dB working level (quiet raw foley)"]),
        # Tactile bounce/pop cores
        ("SFX/Enemies/Stomp_BouncePlop_01.wav", "7d87eb08", 1, "highpass=f=90,lowpass=f=6500", 0.00, 0.08, 1.5, 12.0, -2.0,
         ["mono fold-down", "HPF 90 Hz / LPF 6.5 kHz", "clean 80ms tactile plop transient"]),
        ("SFX/Enemies/Stomp_BounceSqueeze_02.wav", "2c8bca91", 1, "highpass=f=90,lowpass=f=6500", 0.022, 0.30, 2.0, 35.0, -1.5,
         ["mono fold-down", "HPF 90 Hz / LPF 6.5 kHz", "trimmed 22ms lead", "2ms/35ms fades"]),
        ("SFX/Enemies/Stomp_Bee_Pop.wav", "5c5c3085", 1, "highpass=f=110,lowpass=f=6500", 0.048, 0.19, 2.0, 22.0, -2.0,
         ["mono fold-down", "HPF 110 Hz / LPF 6.5 kHz", "trimmed 48ms lead and trailing silence"]),
        ("SFX/Enemies/Stomp_Wasp_Pop.wav", "bd9f0f0b", 1, "highpass=f=100,lowpass=f=7200", 0.075, 0.38, 2.0, 35.0, -1.5,
         ["mono fold-down", "HPF 100 Hz / LPF 7.2 kHz", "trimmed 75ms lead and tail"]),
        # Short organic insect buzz-off tails for Bee & Wasp stomp distinction
        ("SFX/Enemies/Stomp_InsectBuzzTail_01.wav", "16ef9d93", 1, "highpass=f=220,lowpass=f=7200", 0.018, 0.20, 3.0, 40.0, -1.5,
         ["mono fold-down", "HPF 220 Hz / LPF 7.2 kHz", "short 180ms organic wing flutter cutoff for Bee stomp layer"]),
        ("SFX/Enemies/Stomp_WaspRewardChime.wav", "3b59d502", 1, "highpass=f=350,lowpass=f=7500", 0.00, 0.30, 3.0, 55.0, 2.0,
         ["mono fold-down", "HPF 350 Hz / LPF 7.5 kHz", "short 300ms bright wood twinkle accent for high-value Wasp stomp"]),

        # Enemy Anticipation (Wasp shot telegraph — immediate attack, high clarity!)
        ("SFX/Enemies/Wasp_Anticipation_01.wav", "16ef9d93", 1, "highpass=f=240,lowpass=f=8000", 0.018, 0.31, 2.0, 35.0, 0.0,
         ["mono fold-down", "HPF 240 Hz / LPF 8.0 kHz", "trimmed 18ms lead for zero-lag warning telegraph"]),
        ("SFX/Enemies/Wasp_Anticipation_02.wav", "0c7c7320", 1, "highpass=f=240,lowpass=f=7800", 0.018, 0.36, 2.0, 40.0, 1.0,
         ["mono fold-down", "HPF 240 Hz / LPF 7.8 kHz", "trimmed 18ms lead for zero-lag warning telegraph"]),
        ("SFX/Enemies/Wasp_BuzzAccent.wav", "c4ca2132", 1, "highpass=f=260,lowpass=f=7800", 0.135, 0.56, 6.0, 60.0, 0.5,
         ["mono fold-down", "HPF 260 Hz / LPF 7.8 kHz", "trimmed 135ms lead; playful wasp buzz for anticipation/reveal accent"]),

        # Projectile Fired (Matched organic dart swish pair — replaced shrill 93505bfe with 66d23571!)
        ("SFX/Enemies/Wasp_Projectile_Swish_01.wav", "0777d9b6", 1, "highpass=f=140,lowpass=f=7000", 0.025, 0.16, 2.0, 22.0, -2.0,
         ["mono fold-down", "HPF 140 Hz / LPF 7.0 kHz", "trimmed 25ms lead for crisp 135ms dart launch"]),
        ("SFX/Enemies/Wasp_Projectile_Swish_02.wav", "66d23571", 1, "highpass=f=140,lowpass=f=7000", 0.020, 0.17, 2.0, 22.0, -2.0,
         ["mono fold-down", "HPF 140 Hz / LPF 7.0 kHz", "trimmed 20ms lead; sibling variation replacing shrill 93505bfe"]),

        # --- PLAYER KNOCKBACK (Non-lethal caterpillar bump — crisp single gesture) ---
        ("SFX/Player/Player_Knockback_01.wav", "ad2d9221", 1, "highpass=f=75,lowpass=f=5500", 0.00, 0.34, 2.0, 40.0, -2.5,
         ["mono fold-down", "HPF 75 Hz / LPF 5.5 kHz", "sliced first crisp bonk [0.00-0.34s], removed 1.2s gap + second hit"]),
        ("SFX/Player/Player_Knockback_02.wav", "d14db2d4", 1, "highpass=f=75,lowpass=f=5500", 0.008, 0.48, 2.0, 45.0, -1.5,
         ["mono fold-down", "HPF 75 Hz / LPF 5.5 kHz", "trimmed 8ms lead and trailing bounce tail"]),

        # --- DEATH PRESENTATION (Coherent 4-phase organic/wood/mallet arc) ---
        ("SFX/Death/Death_FallWhistle.wav", "c598a1f2", 1, "highpass=f=180,lowpass=f=4800", 0.060, 0.98, 6.0, 90.0, -2.5,
         ["mono fold-down", "HPF 180 Hz / LPF 4.8 kHz softened whimsical whistle", "trimmed 60ms lead and shortened cleanly to 0.92s"]),
        ("SFX/Death/Death_InsectSting.wav", "39e06ad3", 1, "highpass=f=160,lowpass=f=6800", 0.004, 0.13, 2.0, 18.0, -2.0,
         ["mono fold-down", "HPF 160 Hz / LPF 6.8 kHz", "crisp playful sting transient (distinct from DeathImpact)"]),
        ("SFX/Death/Death_CaterpillarKnock.wav", "aaa36e82", 1, "highpass=f=120,lowpass=f=6000", 0.004, 0.38, 2.0, 35.0, -1.5,
         ["mono fold-down", "HPF 120 Hz / LPF 6.0 kHz", "trimmed organic wood knock for caterpillar death override"]),
        ("SFX/Death/Death_ImpactThump.wav", "b5181a89", 1, "highpass=f=55,lowpass=f=2200", 0.00, 0.29, 2.0, 45.0, 2.0,
         ["mono fold-down", "HPF 55 Hz / LPF 2.2 kHz warm stylized thump (no harsh sub boom)", "trimmed to 290ms hit-stop"]),
        ("SFX/Death/Death_CauseReveal_Marimba.wav", "9474d308", 2, "highpass=f=110,lowpass=f=6500", 0.012, 0.72, 4.0, 85.0, -2.0,
         ["stereo preserved", "HPF 110 Hz / LPF 6.5 kHz warm wooden marimba", "trimmed to 0.71s descending reveal timed to finish before Results screen"]),
        ("SFX/Death/Death_Results_Mallet.wav", "6b0a5cd7", 2, "highpass=f=80,lowpass=f=6500", 0.004, 1.48, 5.0, 140.0, -1.5,
         ["stereo preserved", "HPF 80 Hz / LPF 6.5 kHz warm soft mallet cadence", "trimmed 1.4s empty tail"]),

        # --- PATTERN PROGRESSION (Subtle organic bamboo windchime & wood twinkle) ---
        ("SFX/Platforms/Pattern_Enter_Bamboo_01.wav", "241b3d7b", 2, "highpass=f=180,lowpass=f=6500", 0.59, 1.18, 10.0, 120.0, 1.0,
         ["stereo preserved", "HPF 180 Hz / LPF 6.5 kHz hollow bamboo windchime", "sliced gentle bamboo chime 1 [0.59-1.18s]"]),
        ("SFX/Platforms/Pattern_Enter_Bamboo_02.wav", "241b3d7b", 2, "highpass=f=180,lowpass=f=6500", 1.44, 2.04, 12.0, 120.0, 2.0,
         ["stereo preserved", "HPF 180 Hz / LPF 6.5 kHz hollow bamboo windchime", "sliced gentle bamboo chime 2 [1.44-2.04s]"]),
        ("SFX/Platforms/Pattern_Enter_RecoveryChime.wav", "07381e8f", 2, "highpass=f=220,lowpass=f=7500", 0.22, 1.18, 15.0, 160.0, 4.5,
         ["stereo preserved", "HPF 220 Hz / LPF 7.5 kHz", "removed 220ms lead-in; warm recovery section chime"]),
        ("SFX/Platforms/Pattern_Enter_ChallengeAir.wav", "3eb43b90", 2, "highpass=f=160,lowpass=f=5200", 0.022, 0.54, 12.0, 80.0, 5.0,
         ["stereo preserved", "HPF 160 Hz / LPF 5.2 kHz softened airy swoosh", "subtle combat/challenge pattern entry cue"]),
        ("SFX/Platforms/Pattern_Complete_Wood_01.wav", "3b59d502", 2, "highpass=f=240,lowpass=f=7500", 0.00, 0.90, 4.0, 110.0, 2.0,
         ["stereo preserved", "HPF 240 Hz / LPF 7.5 kHz organic wood twinkle", "trimmed trailing silence to 0.90s"]),
        ("SFX/Platforms/Pattern_Complete_Wood_02.wav", "fa5cf124", 2, "highpass=f=240,lowpass=f=7500", 0.00, 0.88, 4.0, 110.0, 0.0,
         ["stereo preserved", "HPF 240 Hz / LPF 7.5 kHz organic wood twinkle", "trimmed trailing silence to 0.88s"]),
    ]

    prepared_records: List[Dict[str, Any]] = []

    for rel_out, prefix, ch, af, t0, t1, fi, fo, gdb, notes in single_recipes:
        sid, raw_path = resolve_raw_by_prefix(assets, prefix)
        filtered = apply_ffmpeg_filter(raw_path, af, ch, ff)
        processed = slice_and_fade(filtered, t0, t1, fade_in_ms=fi, fade_out_ms=fo, gain_db=gdb)
        out_path = PROC_DIR / rel_out
        save_pcm_wav(processed, SR, out_path)
        metrics = analyze_audio_file(out_path, ff)

        unity_rel = (UNITY_EXP_ROOT / rel_out).as_posix()
        prov.update_processing(
            sound_effect_id=sid,
            local_destination=unity_rel,
            processing_performed=notes,
            assessment_basis="technical_audio_analysis",
            technical_metrics=metrics,
        )
        prepared_records.append(
            {
                "output_rel": rel_out,
                "unity_path": unity_rel,
                "source_ids": [sid],
                "notes": notes,
                "metrics": metrics,
            }
        )

    # --- COMPOSITE SEAMLESS PERSISTENT LOOPS (Equal-power crossfade + spectral blend) ---

    # 1. RocketLoop (4.0s stereo seamless loop):
    #    Warm smooth gas thrust (893f4ca9, 90Hz..3.8kHz) + airy speed hiss (097cec7e, 1.5k..7.2kHz at -11 dB)
    r_body_id, r_body_path = resolve_raw_by_prefix(assets, "893f4ca9")
    r_air_id, r_air_path = resolve_raw_by_prefix(assets, "097cec7e")
    r_body_raw = apply_ffmpeg_filter(r_body_path, "highpass=f=95,lowpass=f=3800", 2, ff)
    r_air_raw = apply_ffmpeg_filter(r_air_path, "highpass=f=1400,lowpass=f=7200", 2, ff)

    r_body_loop = make_seamless_loop(r_body_raw, SR, start_s=2.0, loop_duration_s=4.0, crossfade_s=0.45)
    # Tile 2.9s air loop seamlessly to match 4.0s length
    r_air_unit = make_seamless_loop(r_air_raw, SR, start_s=0.1, loop_duration_s=2.0, crossfade_s=0.25)
    r_air_loop = np.concatenate([r_air_unit, r_air_unit], axis=0)[: r_body_loop.shape[0]]

    # Match air layer -11 dB below body layer RMS
    body_rms = float(np.sqrt(np.mean(r_body_loop ** 2))) + 1e-9
    air_rms = float(np.sqrt(np.mean(r_air_loop ** 2))) + 1e-9
    rocket_mix = r_body_loop * (0.14 / body_rms) + r_air_loop * ((0.14 * 10.0 ** (-11.0 / 20.0)) / air_rms)
    # Final safety peak ceiling (-3.0 dBFS for steady loop headroom)
    pk = float(np.max(np.abs(rocket_mix)))
    if pk > 10.0 ** (-3.0 / 20.0):
        rocket_mix *= (10.0 ** (-3.0 / 20.0)) / pk

    rocket_rel = "SFX/Powerups/Rocket_Loop_Seamless.wav"
    rocket_out = PROC_DIR / rocket_rel
    save_pcm_wav(rocket_mix, SR, rocket_out)
    rocket_metrics = analyze_audio_file(rocket_out, ff)
    # Measure loop seam discontinuity (last sample vs first sample RMS delta)
    seam_jump_r = float(np.max(np.abs(rocket_mix[-1] - rocket_mix[0])))
    rocket_metrics["loop_seam_delta"] = round(seam_jump_r, 5)
    rocket_notes = [
        "composite stereo seamless 4.0s equal-power crossfade loop (0.45s crossfade)",
        "layer A: steady warm gas thrust (893f4ca9, HPF 95 Hz / LPF 3.8 kHz)",
        "layer B: airy wind hiss (097cec7e, BPF 1.4-7.2 kHz at -11 dB relative)",
        "calibrated to ~-17 dBFS steady RMS with -3 dBFS ceiling for clean start/end handoff",
    ]
    for sid in (r_body_id, r_air_id):
        prov.update_processing(
            sound_effect_id=sid,
            local_destination=(UNITY_EXP_ROOT / rocket_rel).as_posix(),
            processing_performed=rocket_notes,
            assessment_basis="technical_audio_analysis",
            technical_metrics=rocket_metrics,
        )
    prepared_records.append(
        {
            "output_rel": rocket_rel,
            "unity_path": (UNITY_EXP_ROOT / rocket_rel).as_posix(),
            "source_ids": [r_body_id, r_air_id],
            "notes": rocket_notes,
            "metrics": rocket_metrics,
        }
    )

    # 2. FreezeLoop (5.0s stereo seamless loop):
    #    Organic cold wind bed (c2f9df13, 120Hz..3.2kHz) + ethereal icy shimmer (cd8ee6ee, 1.2k..8.5kHz at -5 dB)
    f_wind_id, f_wind_path = resolve_raw_by_prefix(assets, "c2f9df13")
    f_shim_id, f_shim_path = resolve_raw_by_prefix(assets, "cd8ee6ee")
    f_wind_raw = apply_ffmpeg_filter(f_wind_path, "highpass=f=120,lowpass=f=3200", 2, ff)
    f_shim_raw = apply_ffmpeg_filter(f_shim_path, "highpass=f=1200,lowpass=f=8500", 2, ff)

    f_wind_loop = make_seamless_loop(f_wind_raw, SR, start_s=10.0, loop_duration_s=5.0, crossfade_s=0.60)
    f_shim_loop = make_seamless_loop(f_shim_raw, SR, start_s=4.5, loop_duration_s=5.0, crossfade_s=0.60)

    w_rms = float(np.sqrt(np.mean(f_wind_loop ** 2))) + 1e-9
    s_rms = float(np.sqrt(np.mean(f_shim_loop ** 2))) + 1e-9
    freeze_mix = f_wind_loop * (0.085 / w_rms) + f_shim_loop * ((0.085 * 10.0 ** (-4.5 / 20.0)) / s_rms)
    pk_f = float(np.max(np.abs(freeze_mix)))
    if pk_f > 10.0 ** (-4.0 / 20.0):
        freeze_mix *= (10.0 ** (-4.0 / 20.0)) / pk_f

    freeze_rel = "SFX/Powerups/Freeze_Loop_Seamless.wav"
    freeze_out = PROC_DIR / freeze_rel
    save_pcm_wav(freeze_mix, SR, freeze_out)
    freeze_metrics = analyze_audio_file(freeze_out, ff)
    seam_jump_f = float(np.max(np.abs(freeze_mix[-1] - freeze_mix[0])))
    freeze_metrics["loop_seam_delta"] = round(seam_jump_f, 5)
    freeze_notes = [
        "composite stereo seamless 5.0s equal-power crossfade loop (0.60s crossfade)",
        "layer A: steady organic cold wind bed (c2f9df13, HPF 120 Hz / LPF 3.2 kHz)",
        "layer B: delicate crystalline shimmer (cd8ee6ee, BPF 1.2-8.5 kHz at -4.5 dB relative)",
        "calibrated to ~-20 dBFS gentle ambience RMS so gameplay warnings stay clear",
    ]
    for sid in (f_wind_id, f_shim_id):
        prov.update_processing(
            sound_effect_id=sid,
            local_destination=(UNITY_EXP_ROOT / freeze_rel).as_posix(),
            processing_performed=freeze_notes,
            assessment_basis="technical_audio_analysis",
            technical_metrics=freeze_metrics,
        )
    prepared_records.append(
        {
            "output_rel": freeze_rel,
            "unity_path": (UNITY_EXP_ROOT / freeze_rel).as_posix(),
            "source_ids": [f_wind_id, f_shim_id],
            "notes": freeze_notes,
            "metrics": freeze_metrics,
        }
    )

    # Mark superseded raw files explicitly in provenance (preserved untouched, not imported)
    superseded = {
        "93505bfe": "superseded by 66d23571 due to shrill 11.1 kHz spectral centroid and 200ms leading silence",
        "928e8d99": "superseded by 274fb7da acoustic wood body taps due to quiet -41 dBFS RMS and 4-burst boomy knocking",
        "4abb6a5a": "superseded by 274fb7da acoustic wood body taps due to bright 4.9 kHz centroid and 185ms lead-in",
    }
    for prefix, reason in superseded.items():
        sid, _ = resolve_raw_by_prefix(assets, prefix)
        prov.update_processing(
            sound_effect_id=sid,
            local_destination="(unused - raw master preserved locally outside Unity Assets)",
            processing_performed=[f"analyzed and retired: {reason}"],
            assessment_basis="technical_audio_analysis",
        )

    summary_path = STATE_DIR / "prepared_audio_summary.json"
    with summary_path.open("w", encoding="utf-8") as handle:
        json.dump(prepared_records, handle, indent=2, ensure_ascii=False)

    print(f"{'Prepared Clip':44} | {'Ch':2} | {'Dur':5} | {'Lead':4} | {'Peak':6} | {'RMS':6} | {'Clip':4} | {'CentHz':6}")
    print("-" * 100)
    for rec in prepared_records:
        m = rec["metrics"]
        print(
            f"{rec['output_rel']:44} | {m['channels']:2d} | {m['duration_s']:5.2f} | "
            f"{m['leading_silence_ms']:4.0f} | {m['peak_dbfs']:6.1f} | {m['active_rms_dbfs']:6.1f} | "
            f"{m['clipped_samples']:4d} | {m['spectral_centroid_hz']:6.0f}"
        )
    print(f"\nPrepared {len(prepared_records)} Unity-ready clips -> {PROC_DIR}")


if __name__ == "__main__":
    main()
