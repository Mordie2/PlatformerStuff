"""Reproduce the TreeClimb study textures in a fresh directory. Requires NumPy and Pillow."""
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


# Integer spatial frequencies and wrapped distances make both axes periodic.
y, x = np.mgrid[0:1024, 0:512] / np.array([1024, 512])[:, None, None]
for i, (name, count, depth, bend) in enumerate([
        ("Standard", 11, .26, .022), ("FineGrain", 16, .18, .013),
        ("Rough", 10, .32, .029), ("Knotty", 12, .23, .019), ("Aged", 10, .25, .026)]):
    u, v = x * tau, y * tau + i * 1.73
    flow = bend * (sin(v * 2 + sin(u * 2)) + .5 * sin(u * 3 - v)
                   + .26 * sin(5 * v + u * 2) + .13 * cos(4 * u - 7 * v))
    marks = 0
    if name == "Knotty":
        for cx, cy, width in [(.21, .29, .046), (.72, .68, .06), (.42, .92, .03)]:
            dx, dy = ((x - cx + .5) % 1 - .5) / width, ((y - cy + .5) % 1 - .5) / width
            r = np.hypot(dx + .1 * sin(dy * 2), dy * .66)
            flow -= dx * width * exp(-.45 * r * r)
            marks -= .22 * exp(-r*r) * (1 + cos(r * 11))
    if name == "Aged":
        flow += .003 * sin(13*v + 5*u) + .002 * cos(9*u - 5*v)
        for cx, cy in [(.28, .27), (.76, .59), (.5, .82)]:
            dx = x - cx + .007 * sin(v * 12) + .002 * sin(v * 37)
            marks -= .4 * exp(-(dx / .003)**2 - ((y-cy)/.064)**4)
    phase = (x + flow) * count * tau + .65 * sin(4*u + sin(v)) + .32 * sin(7*u - v)
    groove = (.5 + .5 * cos(phase)) ** (4 if i != 2 else 2)
    fibres = sin(phase * 2 + .75 * sin(3*v + u)) + .45 * cos(phase * 3)
    grain = .585 - depth * groove + .081 * sin(phase) + .044 * fibres + .044 * sin(3*u + v) + marks
    Image.fromarray(pixels(grain)).save(out / "Variations" / f"Bark_{name}.png")

# Draw at 2x and downsample for softly antialiased silhouettes.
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
