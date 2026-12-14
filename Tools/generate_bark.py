"""Reproduce the TreeClimb study textures in a fresh directory. Requires NumPy and Pillow.

All five bark variation textures share a common underlying vertical bark groove skeleton,
flow field, mean brightness, and harmonized contrast range so transitions across sections
read as one continuous living trunk rather than unrelated stacked textures.
"""
from pathlib import Path
import sys
import numpy as np
from PIL import Image

out = Path(sys.argv[1])
for folder in ("Variations", "Details"):
    (out / folder).mkdir(parents=True, exist_ok=False)

tau = 2 * np.pi
sin, cos, exp = np.sin, np.cos, np.exp


def pixels(a):
    return np.uint8(np.clip(a * 255 + .5, 0, 255))


# Integer spatial frequencies and wrapped grids make both axes seamlessly periodic.
y, x = np.mgrid[0:1024, 0:512] / np.array([1024.0, 512.0])[:, None, None]
u, v = x * tau, y * tau


def tile_noise(gx, gy, seed):
    rng = np.random.default_rng(seed)
    grid = rng.uniform(-1.0, 1.0, size=(gy, gx)).astype(np.float32)
    fx, fy = x * gx, y * gy
    ix0 = np.floor(fx).astype(np.int32) % gx
    iy0 = np.floor(fy).astype(np.int32) % gy
    ix1, iy1 = (ix0 + 1) % gx, (iy0 + 1) % gy
    tx, ty = fx - np.floor(fx), fy - np.floor(fy)
    sx = tx * tx * tx * (tx * (tx * 6.0 - 15.0) + 10.0)
    sy = ty * ty * ty * (ty * (ty * 6.0 - 15.0) + 10.0)
    v00, v10 = grid[iy0, ix0], grid[iy0, ix1]
    v01, v11 = grid[iy1, ix0], grid[iy1, ix1]
    return (v00 * (1.0 - sx) + v10 * sx) * (1.0 - sy) + (v01 * (1.0 - sx) + v11 * sx) * sy


def fbm_aniso(seed, base_gx=12, base_gy=6, octaves=4):
    acc = np.zeros_like(x, dtype=np.float32)
    amp, norm = 0.55, 0.0
    for k in range(octaves):
        acc += amp * tile_noise(base_gx * (2 ** k), base_gy * (2 ** k), seed + k * 97)
        norm += amp
        amp *= 0.52
    return acc / norm


# Shared primary vertical groove skeleton across all five variations.
shared_flow = (
    0.024 * sin(v * 2.0 + 0.8 * sin(u * 2.0))
    + 0.013 * sin(u * 3.0 - v + 0.4)
    + 0.007 * sin(5.0 * v + u * 2.0 - 0.7)
    + 0.004 * cos(4.0 * u - 3.0 * v + 1.1)
)
base_count = 10.0
shared_warp = (
    0.72 * sin(4.0 * u + 0.85 * sin(v) + 0.3)
    + 0.38 * sin(7.0 * u - v + 1.2)
    + 0.22 * cos(3.0 * u + 2.0 * v)
)
shared_micro = fbm_aniso(101, base_gx=14, base_gy=7, octaves=4)

specs = [
    # name, local_flow_amp, groove_depth, groove_pow, sub_amp, sub_freq, ridge_light, target_std
    ("Standard",  0.000, 0.30, 3.2, 0.052, 2.0, 0.085, 0.130),
    ("FineGrain", 0.003, 0.24, 3.8, 0.088, 3.0, 0.068, 0.120),
    ("Rough",     0.008, 0.36, 2.2, 0.065, 2.0, 0.100, 0.146),
    ("Knotty",    0.004, 0.29, 3.0, 0.054, 2.0, 0.085, 0.134),
    ("Aged",      0.007, 0.32, 2.6, 0.064, 2.0, 0.082, 0.138),
]

for idx, (name, lf_amp, g_depth, g_pow, sub_amp, sub_freq, ridge_l, target_std) in enumerate(specs):
    local_flow = lf_amp * tile_noise(6, 5, 200 + idx * 31)
    flow = shared_flow + local_flow
    marks = np.zeros_like(x, dtype=np.float32)

    if name == "Knotty":
        for cx, cy, wx, wy, strength in [
            (0.24, 0.27, 0.052, 0.038, 0.20),
            (0.71, 0.65, 0.062, 0.044, 0.22),
            (0.46, 0.89, 0.040, 0.029, 0.16),
        ]:
            dx = ((x - cx + 0.5) % 1.0 - 0.5) / wx
            dy = ((y - cy + 0.5) % 1.0 - 0.5) / wy
            r = np.hypot(dx + 0.12 * sin(dy * 2.5 + cx * 10.0), dy)
            env = exp(-0.68 * r * r)
            flow = flow - dx * wx * 0.48 * env
            core = exp(-(r * 1.65) ** 2)
            collar = exp(-((r - 1.10) / 0.45) ** 2)
            marks += -strength * core + 0.075 * collar * (0.75 + 0.25 * sin(dx * 2.5))

    if name == "Rough":
        crag = fbm_aniso(311, base_gx=10, base_gy=6, octaves=4)
        scales = fbm_aniso(353, base_gx=16, base_gy=10, octaves=3)
        crevice = np.clip((-scales - 0.18) / 0.45, 0.0, 1.0) ** 1.6
        marks += 0.085 * crag - 0.13 * crevice

    if name == "Aged":
        flow = flow + 0.005 * tile_noise(12, 10, 419)
        weather = fbm_aniso(461, base_gx=14, base_gy=9, octaves=4)
        flaky = np.clip((np.abs(weather) - 0.22) / 0.45, 0.0, 1.0)
        marks += 0.055 * weather - 0.075 * flaky
        for cx, cy, hlen, width in [
            (0.28, 0.24, 0.085, 0.0055),
            (0.73, 0.56, 0.095, 0.0060),
            (0.51, 0.81, 0.070, 0.0050),
            (0.14, 0.67, 0.060, 0.0045),
        ]:
            dy = (y - cy + 0.5) % 1.0 - 0.5
            wiggle = 0.0055 * sin(v * 9.0 + cx * 20.0) + 0.0022 * sin(v * 23.0 + cy * 15.0)
            dx = ((x - cx + 0.5) % 1.0 - 0.5) + wiggle
            taper = np.clip(1.0 - (dy / hlen) ** 2, 0.0, 1.0)
            crack = exp(-(dx / (width * (0.35 + 0.65 * taper))) ** 2) * (taper ** 1.4)
            marks -= 0.24 * crack

    if name == "FineGrain":
        fine_fibres = sin((x + flow) * base_count * 3.0 * tau + 0.85 * sin(4.0 * v + 2.0 * u))
        fine_noise = fbm_aniso(521, base_gx=24, base_gy=8, octaves=3)
        marks += 0.044 * fine_fibres + 0.045 * fine_noise

    phase = (x + flow) * base_count * tau + shared_warp
    groove = (0.5 + 0.5 * cos(phase)) ** g_pow
    fibres = sin(phase * sub_freq + 0.7 * sin(3.0 * v + u + idx * 0.35)) + 0.42 * cos(phase * (sub_freq + 1.0))
    var_micro = fbm_aniso(701 + idx * 43, base_gx=18, base_gy=8, octaves=3)
    micro = 0.55 * shared_micro + 0.45 * var_micro

    grain = (
        0.58 - g_depth * groove
        + ridge_l * sin(phase)
        + sub_amp * fibres
        + 0.055 * micro
        + 0.028 * sin(3.0 * u + v)
        + marks
    )
    # Harmonize mean brightness and contrast across variations so transitions avoid lightness bands.
    grain = (grain - grain.mean()) * (target_std / max(1e-5, grain.std())) + 0.525
    grain = np.clip(grain, 0.08, 0.92)
    Image.fromarray(pixels(grain)).save(out / "Variations" / f"Bark_{name}.png")

# Draw detail overlays at 2x and downsample for softly antialiased silhouettes.
y, x = np.mgrid[-1:1:256j, -1:1:256j]
rng = np.random.default_rng(431)
for i, name in enumerate(["Knot_Small", "Knot_Large", "Knot_Elongated", "Crack", "Scar", "Cavity", "Moss", "Lichen"]):
    if i < 3 or i == 5:
        dx = (x + .038 * sin(y * 6 + i) + .045*y) / [.39, .59, .25, 1, 1, .41][i]
        r = np.hypot(dx, y / .76) * (1 + .058 * sin(8*y + 4*x))
        g = .12 + .72 * (.5 - .5 * cos((r**1.25) * (16 if i == 1 else 12))) * np.minimum(1, r * 2)
        if i == 5:
            g = .03 + .71 * exp(-((r - .83)/.14)**2)
        a = np.clip((1.12 - r) * 3, 0, 1)
    elif i < 5:
        line = x + .085 * sin(7*y) + .04 * abs(sin(21*y)) + .017 * cos(38*y)
        if i == 3:
            line = np.minimum(abs(line), abs(line - .42 * (y + .24)) + 1.9 * np.maximum(0, abs(y - .06) - .3))
        r = np.hypot(line / (.045 if i == 3 else .15), y / .84)
        a = np.clip((1.25 - r) * 3, 0, 1)
        g = .05 + .76 * exp(-((r - .87)/.19)**2)
    else:
        a, g = np.zeros_like(x), np.zeros_like(y)
        for j in range(110 if i == 6 else 42):
            cx, cy = rng.normal(0, [.27, .33])
            size = rng.uniform(.048, .23)
            r = np.hypot(x - cx, (y - cy) * 1.22) / size + .062 * sin(62*x + 34*y)
            blob = np.clip((1 - r) * 6, 0, 1)
            g = g * (1 - blob) + blob * (rng.uniform(.24, .76) + .19 * exp(-((r-.7)/.16)**2))
            a = np.maximum(a, blob)
    a *= np.clip((.97 - np.maximum(abs(x), abs(y))) * 6, 0, 1)
    image = Image.fromarray(pixels(np.stack((g, g, g, a), axis=-1)))
    image.resize((128, 128), Image.Resampling.LANCZOS).save(out / "Details" / f"BarkDetail_{name}.png")
