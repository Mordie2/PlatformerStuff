"""Deterministic DSP audio analysis and non-destructive preparation helpers.

Uses FFmpeg for decoding/encoding and NumPy for signal measurements only
(no machine-learning models or embeddings). Always preserves original raw
downloads untouched.
"""

from __future__ import annotations

import json
import math
import os
import shutil
import subprocess
import wave
from pathlib import Path
from typing import Any, Dict, List, Optional, Tuple

import numpy as np


KNOWN_FFMPEG_FALLBACKS = [
    r"C:\Users\csonk\AppData\Local\Programs\Stremio\ffmpeg.exe",
    r"C:\ffmpeg\bin\ffmpeg.exe",
    r"C:\Program Files\ffmpeg\bin\ffmpeg.exe",
]


def find_ffmpeg() -> str:
    env_bin = os.environ.get("FFMPEG_BINARY", "").strip()
    if env_bin and Path(env_bin).exists():
        return env_bin
    found = shutil.which("ffmpeg")
    if found:
        return found
    for candidate in KNOWN_FFMPEG_FALLBACKS:
        if Path(candidate).exists():
            return candidate
    raise FileNotFoundError(
        "FFmpeg executable not found on PATH or known local paths. "
        "Set FFMPEG_BINARY or add ffmpeg to PATH."
    )


def probe_stream_info(audio_path: Path, ffmpeg_bin: Optional[str] = None) -> Dict[str, Any]:
    """Read sample rate, channel count, and bitrate from FFmpeg stderr metadata."""
    ff = ffmpeg_bin or find_ffmpeg()
    proc = subprocess.run(
        [ff, "-hide_banner", "-i", str(audio_path)],
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        text=True,
        encoding="utf-8",
        errors="replace",
    )
    stderr = proc.stderr
    sample_rate = 44100
    channels = 2
    bitrate_kbps: Optional[int] = None
    codec = "unknown"

    import re

    m_audio = re.search(
        r"Audio:\s*([a-zA-Z0-9_]+).*?(\d+)\s*Hz,\s*(mono|stereo|\d+\s*channels)",
        stderr,
    )
    if m_audio:
        codec = m_audio.group(1)
        sample_rate = int(m_audio.group(2))
        ch_str = m_audio.group(3)
        if ch_str == "mono":
            channels = 1
        elif ch_str == "stereo":
            channels = 2
        else:
            ch_m = re.search(r"(\d+)", ch_str)
            if ch_m:
                channels = int(ch_m.group(1))
    m_br = re.search(r"bitrate:\s*(\d+)\s*kb/s", stderr)
    if m_br:
        bitrate_kbps = int(m_br.group(1))

    return {
        "codec": codec,
        "sample_rate": sample_rate,
        "channels": channels,
        "bitrate_kbps": bitrate_kbps,
    }


def decode_to_float32(
    audio_path: Path,
    sample_rate: Optional[int] = None,
    channels: Optional[int] = None,
    ffmpeg_bin: Optional[str] = None,
) -> Tuple[np.ndarray, int]:
    """Decode any FFmpeg-supported audio file to float32 numpy array (N, channels)."""
    ff = ffmpeg_bin or find_ffmpeg()
    info = probe_stream_info(audio_path, ff)
    sr = sample_rate or info["sample_rate"]
    ch = channels or info["channels"]

    cmd = [
        ff,
        "-v",
        "error",
        "-i",
        str(audio_path),
        "-f",
        "f32le",
        "-acodec",
        "pcm_f32le",
        "-ar",
        str(sr),
        "-ac",
        str(ch),
        "pipe:1",
    ]
    proc = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE, check=True)
    raw = np.frombuffer(proc.stdout, dtype=np.float32)
    if ch > 1:
        usable = (raw.size // ch) * ch
        samples = raw[:usable].reshape(-1, ch)
    else:
        samples = raw.reshape(-1, 1)
    return samples, sr


def _lin_to_db(val: float, floor_db: float = -120.0) -> float:
    if val <= 1e-12:
        return floor_db
    return max(floor_db, 20.0 * math.log10(val))


def analyze_audio_file(audio_path: Path, ffmpeg_bin: Optional[str] = None) -> Dict[str, Any]:
    """Measure technical waveform, silence, spectral balance, transients, and loop stability."""
    ff = ffmpeg_bin or find_ffmpeg()
    info = probe_stream_info(audio_path, ff)
    samples, sr = decode_to_float32(audio_path, info["sample_rate"], info["channels"], ff)
    num_frames, num_channels = samples.shape
    duration_s = num_frames / float(sr) if sr > 0 else 0.0

    if num_frames == 0:
        return {"path": str(audio_path), "error": "empty_audio"}

    mono = samples.mean(axis=1) if num_channels > 1 else samples[:, 0]
    abs_all = np.abs(samples)
    peak_lin = float(np.max(abs_all))
    peak_dbfs = _lin_to_db(peak_lin)
    clipped_samples = int(np.sum(abs_all >= 0.999))

    overall_rms = float(np.sqrt(np.mean(samples ** 2)))
    overall_rms_dbfs = _lin_to_db(overall_rms)

    # Envelope in 5 ms windows
    win_len = max(1, int(sr * 0.005))
    n_wins = max(1, num_frames // win_len)
    trimmed_mono = mono[: n_wins * win_len].reshape(n_wins, win_len)
    win_rms = np.sqrt(np.mean(trimmed_mono ** 2, axis=1))
    win_peak = np.max(np.abs(trimmed_mono), axis=1)

    # Active threshold: -48 dBFS or 38 dB below file peak (whichever is higher, capped at -28 dBFS)
    thresh_db = min(-28.0, max(-48.0, peak_dbfs - 38.0))
    thresh_lin = 10.0 ** (thresh_db / 20.0)

    active_idx = np.where(win_peak >= thresh_lin)[0]
    if active_idx.size > 0:
        first_active = int(active_idx[0])
        last_active = int(active_idx[-1])
        leading_silence_ms = round(first_active * 5.0, 1)
        trailing_silence_ms = round(max(0.0, (n_wins - 1 - last_active) * 5.0), 1)
        active_start_frame = first_active * win_len
        active_end_frame = min(num_frames, (last_active + 1) * win_len)
        active_seg = samples[active_start_frame:active_end_frame]
        active_rms = float(np.sqrt(np.mean(active_seg ** 2)))
        active_rms_dbfs = _lin_to_db(active_rms)
        active_duration_ms = round((active_end_frame - active_start_frame) / float(sr) * 1000.0, 1)
    else:
        leading_silence_ms = round(duration_s * 1000.0, 1)
        trailing_silence_ms = 0.0
        active_rms_dbfs = -120.0
        active_duration_ms = 0.0
        active_start_frame = 0
        active_end_frame = num_frames

    crest_factor_db = round(peak_dbfs - active_rms_dbfs, 2) if active_rms_dbfs > -110.0 else 0.0

    # Peak position & attack time
    peak_frame = int(np.argmax(np.abs(mono)))
    peak_time_ms = round(peak_frame / float(sr) * 1000.0, 1)
    attack_from_active_ms = round(max(0.0, peak_time_ms - leading_silence_ms), 1)

    # Distinct transient burst count (> 150 ms apart, > -18 dB relative to peak)
    burst_thresh = peak_lin * (10.0 ** (-18.0 / 20.0))
    burst_times_ms: List[float] = []
    min_gap_wins = max(1, int(150.0 / 5.0))
    last_burst_win = -min_gap_wins
    for idx in range(n_wins):
        if win_peak[idx] >= burst_thresh:
            if idx - last_burst_win >= min_gap_wins:
                burst_times_ms.append(round(idx * 5.0, 1))
                last_burst_win = idx

    # Spectral distribution over active segment via windowed FFT
    active_mono = mono[active_start_frame:active_end_frame]
    fft_size = 2048
    if active_mono.size < fft_size:
        padded = np.zeros(fft_size, dtype=np.float32)
        padded[: active_mono.size] = active_mono
        frames = padded.reshape(1, fft_size)
    else:
        hop = fft_size // 2
        count = max(1, (active_mono.size - fft_size) // hop + 1)
        # Cap frame count for long files
        step = max(1, count // 64)
        frame_list = [
            active_mono[i * hop : i * hop + fft_size]
            for i in range(0, count, step)
        ]
        frames = np.stack(frame_list, axis=0)

    window = np.hanning(fft_size).astype(np.float32)
    spec = np.abs(np.fft.rfft(frames * window, axis=1)) ** 2
    mean_power = np.mean(spec, axis=0)
    freqs = np.fft.rfftfreq(fft_size, d=1.0 / sr)
    total_power = float(np.sum(mean_power)) + 1e-18

    spectral_centroid_hz = round(float(np.sum(freqs * mean_power) / total_power), 1)

    def band_pct(lo: float, hi: float) -> float:
        mask = (freqs >= lo) & (freqs < hi)
        return round(float(np.sum(mean_power[mask]) / total_power) * 100.0, 1)

    bands = {
        "sub_20_80": band_pct(20.0, 80.0),
        "low_80_250": band_pct(80.0, 250.0),
        "low_mid_250_1000": band_pct(250.0, 1000.0),
        "upper_mid_1k_4k": band_pct(1000.0, 4000.0),
        "high_4k_16k": band_pct(4000.0, 16000.0),
    }

    # Stereo phase correlation
    stereo_correlation: Optional[float] = None
    if num_channels >= 2:
        l_ch = samples[:, 0]
        r_ch = samples[:, 1]
        denom = float(np.sqrt(np.sum(l_ch ** 2) * np.sum(r_ch ** 2))) + 1e-12
        stereo_correlation = round(float(np.sum(l_ch * r_ch) / denom), 3)

    # Loop steadiness metric (RMS std in dB across 200ms blocks inside middle 70%)
    loop_rms_std_db: Optional[float] = None
    if duration_s >= 1.5:
        s0 = int(num_frames * 0.15)
        s1 = int(num_frames * 0.85)
        mid = mono[s0:s1]
        blk = max(1, int(sr * 0.2))
        nb = mid.size // blk
        if nb >= 3:
            b_rms = np.sqrt(np.mean(mid[: nb * blk].reshape(nb, blk) ** 2, axis=1))
            b_db = np.array([_lin_to_db(float(x), -90.0) for x in b_rms])
            loop_rms_std_db = round(float(np.std(b_db)), 2)

    return {
        "path": str(audio_path),
        "codec": info["codec"],
        "bitrate_kbps": info["bitrate_kbps"],
        "sample_rate": sr,
        "channels": num_channels,
        "duration_s": round(duration_s, 3),
        "active_duration_ms": active_duration_ms,
        "leading_silence_ms": leading_silence_ms,
        "trailing_silence_ms": trailing_silence_ms,
        "peak_dbfs": round(peak_dbfs, 2),
        "overall_rms_dbfs": round(overall_rms_dbfs, 2),
        "active_rms_dbfs": round(active_rms_dbfs, 2),
        "crest_factor_db": crest_factor_db,
        "clipped_samples": clipped_samples,
        "peak_time_ms": peak_time_ms,
        "attack_from_active_ms": attack_from_active_ms,
        "burst_count": len(burst_times_ms),
        "burst_times_ms": burst_times_ms[:8],
        "spectral_centroid_hz": spectral_centroid_hz,
        "bands_pct": bands,
        "stereo_correlation": stereo_correlation,
        "loop_rms_std_db": loop_rms_std_db,
    }


def save_pcm_wav(samples: np.ndarray, sample_rate: int, output_path: Path) -> None:
    """Write float32 [-1, 1] array (N, ch) to 16-bit PCM WAV (lossless intermediate/Unity clip)."""
    output_path.parent.mkdir(parents=True, exist_ok=True)
    clipped = np.clip(samples, -1.0, 1.0)
    int16 = np.round(clipped * 32767.0).astype(np.int16)
    channels = int16.shape[1] if int16.ndim == 2 else 1
    with wave.open(str(output_path), "wb") as wf:
        wf.setnchannels(channels)
        wf.setsampwidth(2)
        wf.setframerate(sample_rate)
        wf.writeframes(int16.tobytes())


def encode_wav_to_ogg_or_mp3(
    wav_path: Path,
    dest_path: Path,
    ffmpeg_bin: Optional[str] = None,
) -> None:
    """Encode a temporary WAV into OGG Vorbis (Q7) or 320k MP3 via FFmpeg."""
    ff = ffmpeg_bin or find_ffmpeg()
    dest_path.parent.mkdir(parents=True, exist_ok=True)
    ext = dest_path.suffix.lower()
    if ext == ".ogg":
        cmd = [ff, "-v", "error", "-y", "-i", str(wav_path), "-c:a", "libvorbis", "-q:a", "7", str(dest_path)]
    elif ext == ".mp3":
        cmd = [ff, "-v", "error", "-y", "-i", str(wav_path), "-c:a", "libmp3lame", "-b:a", "320k", str(dest_path)]
    else:
        shutil.copy2(wav_path, dest_path)
        return
    subprocess.run(cmd, check=True)


def make_seamless_loop(
    samples: np.ndarray,
    sample_rate: int,
    start_s: float,
    loop_duration_s: float,
    crossfade_s: float = 0.35,
) -> np.ndarray:
    """Create a click-free seamless loop using equal-power crossfade overlap-add.

    Takes [start_s, start_s + loop_duration_s + crossfade_s] and crossfades the
    trailing crossfade_s into the leading crossfade_s with sin/cos equal-power curves.
    """
    n_start = int(round(start_s * sample_rate))
    n_loop = int(round(loop_duration_s * sample_rate))
    n_xf = int(round(crossfade_s * sample_rate))

    if n_start + n_loop + n_xf > samples.shape[0]:
        # Adjust gracefully if source is shorter
        n_xf = min(n_xf, max(int(0.05 * sample_rate), n_loop // 6))
        max_loop = samples.shape[0] - n_start - n_xf
        if max_loop <= n_xf:
            n_start = 0
            max_loop = max(n_xf + 1, samples.shape[0] - n_xf)
        n_loop = min(n_loop, max_loop)

    body = samples[n_start : n_start + n_loop].copy()
    tail = samples[n_start + n_loop : n_start + n_loop + n_xf].copy()

    t = np.linspace(0.0, math.pi * 0.5, n_xf, dtype=np.float32)[:, None]
    fade_in = np.sin(t)
    fade_out = np.cos(t)

    body[:n_xf] = body[:n_xf] * fade_in + tail * fade_out
    return body
