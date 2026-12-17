#!/usr/bin/env python3
"""Monolith-style celestial body disks for in-world space overlays (DarkestHour).

Circular planet/star/moon/gas-giant plates on transparent backgrounds — analogous to
SS14/Monolith non-tiled parallax planet plates, but positioned per body in star-system space.

Run from repo root:
    python3 Tools/_DarkestHour/celestial_bodies/build.py
    python3 Tools/_DarkestHour/celestial_bodies/build.py --concepts /path/to/media/space-planets
"""
from __future__ import annotations

import argparse
import json
import os
import shutil

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

SIZE = 256
OUT_RSI = "Resources/Textures/_DarkestHour/Effects/celestial_bodies.rsi"
rng = np.random.default_rng(4217)


def noise(size: int, power: float, stretch=(1.0, 1.0)) -> np.ndarray:
    fy = np.fft.fftfreq(size)[:, None] * stretch[1]
    fx = np.fft.fftfreq(size)[None, :] * stretch[0]
    f = np.sqrt(fx * fx + fy * fy)
    f[0, 0] = 1.0
    spectrum = (rng.normal(size=(size, size)) + 1j * rng.normal(size=(size, size))) / f**power
    spectrum[0, 0] = 0
    n = np.real(np.fft.ifft2(spectrum))
    n -= n.min()
    return n / max(n.max(), 1e-6)


def disk_mask(size: int, radius_frac: float = 0.42) -> np.ndarray:
    y, x = np.ogrid[:size, :size]
    cx = cy = (size - 1) / 2.0
    r = radius_frac * size
    d = np.sqrt((x - cx) ** 2 + (y - cy) ** 2)
    # Soft edge for anti-alias
    edge = 1.5
    return np.clip((r + edge - d) / (2 * edge), 0, 1)


def sphere_shade(size: int, light=(-0.45, -0.55)) -> np.ndarray:
    y, x = np.ogrid[:size, :size]
    cx = cy = (size - 1) / 2.0
    r = 0.42 * size
    nx = (x - cx) / r
    ny = (y - cy) / r
    nz = np.sqrt(np.clip(1 - nx * nx - ny * ny, 0, 1))
    lx, ly = light
    lz = np.sqrt(max(0.0, 1 - lx * lx - ly * ly))
    shade = np.clip(nx * lx + ny * ly + nz * lz, 0, 1)
    return shade


def glow_ring(size: int, color, strength=0.55) -> Image.Image:
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = cy = size // 2
    r = int(0.42 * size)
    for i in range(18, 0, -1):
        a = int(strength * 255 * (i / 18) ** 2)
        pad = int(6 + (18 - i) * 1.4)
        draw.ellipse(
            (cx - r - pad, cy - r - pad, cx + r + pad, cy + r + pad),
            fill=(*color, a),
        )
    return img.filter(ImageFilter.GaussianBlur(radius=3.5))


def compose(surface: np.ndarray, mask: np.ndarray, shade: np.ndarray, glow_color) -> Image.Image:
    """surface RGB float 0..1 → RGBA disk with soft limb and outer glow."""
    shaded = surface * (0.22 + 0.78 * shade[..., None])
    rgb = np.clip(shaded * 255, 0, 255).astype(np.uint8)
    alpha = np.clip(mask * 255, 0, 255).astype(np.uint8)
    rgba = np.dstack([rgb, alpha])
    disk = Image.fromarray(rgba, "RGBA")
    glow = glow_ring(surface.shape[0], glow_color)
    out = Image.alpha_composite(glow, disk)
    return out


def make_star(size: int = SIZE) -> Image.Image:
    mask = disk_mask(size, 0.40)
    shade = sphere_shade(size, light=(-0.2, -0.25))
    # Hot core + limb brightening
    y, x = np.ogrid[:size, :size]
    cx = cy = (size - 1) / 2.0
    d = np.sqrt((x - cx) ** 2 + (y - cy) ** 2) / (0.40 * size)
    core = np.clip(1.15 - 0.55 * d**2, 0.35, 1.2)
    gran = 0.85 + 0.15 * noise(size, 1.6)
    surface = np.zeros((size, size, 3))
    surface[..., 0] = np.clip(core * gran, 0, 1)
    surface[..., 1] = np.clip(core * gran * 0.72, 0, 1)
    surface[..., 2] = np.clip(core * gran * 0.28 + 0.08, 0, 1)
    # Soft corona-ish outer via stronger glow
    img = compose(surface, mask, np.maximum(shade, 0.55), (255, 190, 90))
    return img


def make_gas_giant(size: int = SIZE) -> Image.Image:
    mask = disk_mask(size)
    shade = sphere_shade(size)
    bands = noise(size, 2.0, stretch=(3.2, 0.55))
    swirl = noise(size, 1.7, stretch=(1.4, 1.0))
    mix = 0.65 * bands + 0.35 * swirl
    # Blue-grey gas giant with warm belt accents
    c1 = np.array([0.35, 0.52, 0.72])
    c2 = np.array([0.78, 0.62, 0.42])
    c3 = np.array([0.22, 0.30, 0.48])
    t = mix
    surface = c1 * (1 - t)[..., None] + c2 * t[..., None]
    surface = surface * (0.85 + 0.15 * swirl[..., None])
    dark = t < 0.35
    surface[dark] = c3 * (0.7 + 0.3 * t[dark])[..., None]
    return compose(np.clip(surface, 0, 1), mask, shade, (110, 160, 210))


def make_planet(size: int = SIZE) -> Image.Image:
    mask = disk_mask(size)
    shade = sphere_shade(size)
    land = noise(size, 1.9)
    detail = noise(size, 2.4)
    # Desert / rocky with darker highland patches
    sand = np.array([0.78, 0.62, 0.38])
    rock = np.array([0.45, 0.36, 0.28])
    dark = np.array([0.28, 0.24, 0.22])
    t = land
    surface = sand * (1 - t)[..., None] + rock * t[..., None]
    surface = surface * (0.88 + 0.12 * detail[..., None])
    craters = detail > 0.78
    surface[craters] = dark
    # Thin atmosphere limb hint baked into edge via slight blue in shade falloff
    return compose(np.clip(surface, 0, 1), mask, shade, (200, 160, 90))


def make_moon(size: int = SIZE) -> Image.Image:
    mask = disk_mask(size, 0.42)
    shade = sphere_shade(size)
    base = noise(size, 2.1)
    pits = noise(size, 1.5)
    gray = 0.45 + 0.35 * base
    surface = np.dstack([gray, gray * 0.98, gray * 0.94])
    crater = pits > 0.72
    surface[crater] *= 0.55
    rim = (pits > 0.68) & (pits <= 0.72)
    surface[rim] = np.clip(surface[rim] * 1.25, 0, 1)
    return compose(np.clip(surface, 0, 1), mask, shade, (180, 185, 190))


def make_overview(states: dict[str, Image.Image], path: str) -> None:
    """Showcase strip on void-black for media concepts."""
    pad = 24
    cell = SIZE + pad
    w = pad + cell * len(states)
    h = SIZE + pad * 2 + 36
    canvas = Image.new("RGBA", (w, h), (4, 5, 8, 255))
    # sparse stars
    stars = rng.integers(0, w * h, size=120)
    px = canvas.load()
    for s in stars:
        x, y = s % w, s // w
        if 0 <= x < w and 0 <= y < h:
            a = int(rng.integers(80, 220))
            px[x, y] = (220, 230, 255, a)
    draw = ImageDraw.Draw(canvas)
    for i, (name, img) in enumerate(states.items()):
        x = pad + i * cell
        canvas.alpha_composite(img, (x, pad))
        draw.text((x + 8, SIZE + pad + 8), name, fill=(200, 210, 220, 255))
    canvas.convert("RGB").save(path, optimize=True)


def write_rsi(states: dict[str, Image.Image], out_dir: str) -> None:
    os.makedirs(out_dir, exist_ok=True)
    for name, img in states.items():
        img.save(os.path.join(out_dir, f"{name}.png"), optimize=True)
    meta = {
        "version": 1,
        "license": "CC-BY-SA-3.0",
        "copyright": "DarkestHour, generated by Tools/_DarkestHour/celestial_bodies/build.py",
        "size": {"x": SIZE, "y": SIZE},
        "states": [{"name": name} for name in states],
    }
    with open(os.path.join(out_dir, "meta.json"), "w", encoding="utf-8") as f:
        json.dump(meta, f, indent=2)
        f.write("\n")


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument(
        "--concepts",
        default=None,
        help="Also write concept copies / overview into this directory",
    )
    args = ap.parse_args()

    states = {
        "star": make_star(),
        "gas_giant": make_gas_giant(),
        "planet": make_planet(),
        "moon": make_moon(),
    }
    write_rsi(states, OUT_RSI)
    print(f"RSI → {OUT_RSI}")

    if args.concepts:
        os.makedirs(args.concepts, exist_ok=True)
        for name, img in states.items():
            dest = os.path.join(args.concepts, f"{name}.png")
            img.save(dest, optimize=True)
            print(dest)
        overview = os.path.join(args.concepts, "overview.png")
        make_overview(states, overview)
        print(overview)
        # Reference note beside concepts
        readme = os.path.join(args.concepts, "README.md")
        with open(readme, "w", encoding="utf-8") as f:
            f.write(
                "# Space planet concepts (Monolith-analog)\n\n"
                "Circular body disks for in-world star-system visuals "
                "(not radar/system-map only). Baked into "
                "`Resources/Textures/_DarkestHour/Effects/celestial_bodies.rsi`.\n\n"
                "Regenerate: `python3 Tools/_DarkestHour/celestial_bodies/build.py "
                "--concepts <this-dir>`\n"
            )


if __name__ == "__main__":
    main()
