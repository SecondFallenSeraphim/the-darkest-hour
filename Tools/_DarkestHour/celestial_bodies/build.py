#!/usr/bin/env python3
"""Monolith-style celestial body disks for in-world space overlays (DarkestHour).

Circular planet/star/moon/gas-giant plates on transparent backgrounds — analogous to
SS14/Monolith non-tiled parallax planet plates, but positioned per body in star-system space.

Walden sector bodies (VAL-18 / VAL-7 / VAL-24) get unique LARGE character disks.

Run from repo root:
    python3 Tools/_DarkestHour/celestial_bodies/build.py
    python3 Tools/_DarkestHour/celestial_bodies/build.py --concepts /path/to/media/space-planets
    python3 Tools/_DarkestHour/celestial_bodies/build.py --walden /path/to/media/walden-systems
"""
from __future__ import annotations

import argparse
import json
import os

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

SIZE = 256
OUT_RSI = "Resources/Textures/_DarkestHour/Effects/celestial_bodies.rsi"
rng = np.random.default_rng(4217)


def noise(size: int, power: float, stretch=(1.0, 1.0), seed: int | None = None) -> np.ndarray:
    local = np.random.default_rng(seed) if seed is not None else rng
    fy = np.fft.fftfreq(size)[:, None] * stretch[1]
    fx = np.fft.fftfreq(size)[None, :] * stretch[0]
    f = np.sqrt(fx * fx + fy * fy)
    f[0, 0] = 1.0
    spectrum = (local.normal(size=(size, size)) + 1j * local.normal(size=(size, size))) / f**power
    spectrum[0, 0] = 0
    n = np.real(np.fft.ifft2(spectrum))
    n -= n.min()
    return n / max(n.max(), 1e-6)


def disk_mask(size: int, radius_frac: float = 0.42) -> np.ndarray:
    y, x = np.ogrid[:size, :size]
    cx = cy = (size - 1) / 2.0
    r = radius_frac * size
    d = np.sqrt((x - cx) ** 2 + (y - cy) ** 2)
    edge = 1.5
    return np.clip((r + edge - d) / (2 * edge), 0, 1)


def sphere_shade(size: int, light=(-0.45, -0.55), radius_frac: float = 0.42) -> np.ndarray:
    y, x = np.ogrid[:size, :size]
    cx = cy = (size - 1) / 2.0
    r = radius_frac * size
    nx = (x - cx) / r
    ny = (y - cy) / r
    nz = np.sqrt(np.clip(1 - nx * nx - ny * ny, 0, 1))
    lx, ly = light
    lz = np.sqrt(max(0.0, 1 - lx * lx - ly * ly))
    shade = np.clip(nx * lx + ny * ly + nz * lz, 0, 1)
    return shade


def glow_ring(size: int, color, strength=0.55, radius_frac: float = 0.42) -> Image.Image:
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = cy = size // 2
    r = int(radius_frac * size)
    for i in range(18, 0, -1):
        a = int(strength * 255 * (i / 18) ** 2)
        pad = int(6 + (18 - i) * 1.4)
        draw.ellipse(
            (cx - r - pad, cy - r - pad, cx + r + pad, cy + r + pad),
            fill=(*color, a),
        )
    return img.filter(ImageFilter.GaussianBlur(radius=3.5))


def compose(
    surface: np.ndarray,
    mask: np.ndarray,
    shade: np.ndarray,
    glow_color,
    glow_strength: float = 0.55,
    radius_frac: float = 0.42,
) -> Image.Image:
    """surface RGB float 0..1 → RGBA disk with soft limb and outer glow."""
    shaded = surface * (0.22 + 0.78 * shade[..., None])
    rgb = np.clip(shaded * 255, 0, 255).astype(np.uint8)
    alpha = np.clip(mask * 255, 0, 255).astype(np.uint8)
    rgba = np.dstack([rgb, alpha])
    disk = Image.fromarray(rgba, "RGBA")
    glow = glow_ring(surface.shape[0], glow_color, strength=glow_strength, radius_frac=radius_frac)
    return Image.alpha_composite(glow, disk)


def make_star(size: int = SIZE, tint=(1.0, 0.72, 0.28), glow=(255, 190, 90), seed: int = 1) -> Image.Image:
    mask = disk_mask(size, 0.40)
    shade = sphere_shade(size, light=(-0.2, -0.25), radius_frac=0.40)
    y, x = np.ogrid[:size, :size]
    cx = cy = (size - 1) / 2.0
    d = np.sqrt((x - cx) ** 2 + (y - cy) ** 2) / (0.40 * size)
    core = np.clip(1.15 - 0.55 * d**2, 0.35, 1.2)
    gran = 0.85 + 0.15 * noise(size, 1.6, seed=seed)
    surface = np.zeros((size, size, 3))
    surface[..., 0] = np.clip(core * gran * tint[0], 0, 1)
    surface[..., 1] = np.clip(core * gran * tint[1], 0, 1)
    surface[..., 2] = np.clip(core * gran * tint[2], 0, 1)
    return compose(surface, mask, np.maximum(shade, 0.55), glow, glow_strength=0.7, radius_frac=0.40)


def make_gas_giant(
    size: int = SIZE,
    c1=(0.35, 0.52, 0.72),
    c2=(0.78, 0.62, 0.42),
    c3=(0.22, 0.30, 0.48),
    glow=(110, 160, 210),
    seed: int = 2,
) -> Image.Image:
    mask = disk_mask(size)
    shade = sphere_shade(size)
    bands = noise(size, 2.0, stretch=(3.2, 0.55), seed=seed)
    swirl = noise(size, 1.7, stretch=(1.4, 1.0), seed=seed + 1)
    mix = 0.65 * bands + 0.35 * swirl
    t = mix
    surface = np.array(c1) * (1 - t)[..., None] + np.array(c2) * t[..., None]
    surface = surface * (0.85 + 0.15 * swirl[..., None])
    dark = t < 0.35
    surface[dark] = np.array(c3) * (0.7 + 0.3 * t[dark])[..., None]
    return compose(np.clip(surface, 0, 1), mask, shade, glow)


def make_planet(
    size: int = SIZE,
    sand=(0.78, 0.62, 0.38),
    rock=(0.45, 0.36, 0.28),
    dark=(0.28, 0.24, 0.22),
    glow=(200, 160, 90),
    seed: int = 3,
) -> Image.Image:
    mask = disk_mask(size)
    shade = sphere_shade(size)
    land = noise(size, 1.9, seed=seed)
    detail = noise(size, 2.4, seed=seed + 1)
    t = land
    surface = np.array(sand) * (1 - t)[..., None] + np.array(rock) * t[..., None]
    surface = surface * (0.88 + 0.12 * detail[..., None])
    craters = detail > 0.78
    surface[craters] = dark
    return compose(np.clip(surface, 0, 1), mask, shade, glow)


def make_moon(size: int = SIZE, seed: int = 4, glow=(180, 185, 190)) -> Image.Image:
    mask = disk_mask(size, 0.42)
    shade = sphere_shade(size)
    base = noise(size, 2.1, seed=seed)
    pits = noise(size, 1.5, seed=seed + 1)
    gray = 0.45 + 0.35 * base
    surface = np.dstack([gray, gray * 0.98, gray * 0.94])
    crater = pits > 0.72
    surface[crater] *= 0.55
    rim = (pits > 0.68) & (pits <= 0.72)
    surface[rim] = np.clip(surface[rim] * 1.25, 0, 1)
    return compose(np.clip(surface, 0, 1), mask, shade, glow)


def make_asteroid(size: int = SIZE, seed: int = 5) -> Image.Image:
    """Irregular rocky asteroid — not a perfect sphere."""
    y, x = np.ogrid[:size, :size]
    cx = cy = (size - 1) / 2.0
    ang = np.arctan2(y - cy, x - cx)
    # Lumpy radius
    lumps = 0.78 + 0.12 * np.sin(3 * ang + 0.4) + 0.08 * np.sin(5 * ang - 1.1)
    lumps += 0.05 * noise(size, 2.0, seed=seed) - 0.025
    r = 0.36 * size * lumps
    d = np.sqrt((x - cx) ** 2 + (y - cy) ** 2)
    mask = np.clip((r + 1.2 - d) / 2.4, 0, 1)
    shade = sphere_shade(size, radius_frac=0.36)
    rock = noise(size, 1.8, seed=seed + 1)
    base = 0.32 + 0.4 * rock
    surface = np.dstack([base * 1.05, base * 0.95, base * 0.82])
    pits = noise(size, 1.4, seed=seed + 2) > 0.7
    surface[pits] *= 0.55
    return compose(np.clip(surface, 0, 1), mask, shade, (140, 130, 110), glow_strength=0.28, radius_frac=0.36)


def make_ocean(size: int = SIZE, seed: int = 6) -> Image.Image:
    """Deep-ocean world with sparse islands and cloud bands."""
    mask = disk_mask(size)
    shade = sphere_shade(size)
    sea = noise(size, 2.1, stretch=(1.5, 1.2), seed=seed)
    islands = noise(size, 1.7, seed=seed + 1)
    cloud = noise(size, 2.5, stretch=(2.2, 0.9), seed=seed + 2)
    deep = np.array([0.08, 0.22, 0.48])
    shallow = np.array([0.18, 0.45, 0.62])
    land = np.array([0.42, 0.48, 0.28])
    t = sea
    surface = deep * (1 - t)[..., None] + shallow * t[..., None]
    isle = islands > 0.78
    surface[isle] = land
    cloudy = cloud > 0.74
    surface[cloudy] = np.clip(surface[cloudy] * 0.45 + 0.6, 0, 1)
    return compose(np.clip(surface, 0, 1), mask, shade, (90, 160, 220), glow_strength=0.55)


def make_scorched(size: int = SIZE, seed: int = 7) -> Image.Image:
    """Inner scorched rock — cracked basalt and lava veins."""
    mask = disk_mask(size)
    shade = sphere_shade(size, light=(-0.3, -0.4))
    base = noise(size, 1.9, seed=seed)
    cracks = noise(size, 2.4, stretch=(2.6, 0.8), seed=seed + 1)
    rock = np.array([0.28, 0.18, 0.14])
    ash = np.array([0.45, 0.32, 0.22])
    lava = np.array([0.95, 0.35, 0.08])
    t = base
    surface = rock * (1 - t)[..., None] + ash * t[..., None]
    hot = cracks > 0.76
    surface[hot] = lava
    return compose(np.clip(surface, 0, 1), mask, shade, (220, 100, 40), glow_strength=0.45)


def make_ice_giant(size: int = SIZE, seed: int = 8) -> Image.Image:
    """Pale cyan ice giant with soft banding."""
    mask = disk_mask(size)
    shade = sphere_shade(size)
    bands = noise(size, 2.1, stretch=(3.0, 0.55), seed=seed)
    swirl = noise(size, 1.8, seed=seed + 1)
    c1 = np.array([0.55, 0.72, 0.82])
    c2 = np.array([0.35, 0.52, 0.68])
    c3 = np.array([0.72, 0.82, 0.88])
    t = 0.65 * bands + 0.35 * swirl
    surface = c1 * (1 - t)[..., None] + c2 * t[..., None]
    bright = t > 0.75
    surface[bright] = c3
    return compose(np.clip(surface, 0, 1), mask, shade, (140, 200, 230), glow_strength=0.5)


def make_volcanic(size: int = SIZE, seed: int = 9) -> Image.Image:
    """Ash-grey volcanic world with SO2 haze."""
    mask = disk_mask(size)
    shade = sphere_shade(size)
    land = noise(size, 1.85, seed=seed)
    vents = noise(size, 1.5, seed=seed + 1)
    ash = np.array([0.42, 0.38, 0.36])
    dark = np.array([0.22, 0.2, 0.2])
    sulfur = np.array([0.72, 0.62, 0.28])
    t = land
    surface = ash * (1 - t)[..., None] + dark * t[..., None]
    vent = vents > 0.74
    surface[vent] = sulfur
    y, x = np.ogrid[:size, :size]
    cx = cy = (size - 1) / 2.0
    d = np.sqrt((x - cx) ** 2 + (y - cy) ** 2) / (0.42 * size)
    limb = (d > 0.88) & (mask > 0.05)
    surface[limb] = np.clip(surface[limb] * 0.5 + np.array([0.7, 0.55, 0.25]) * 0.5, 0, 1)
    return compose(np.clip(surface, 0, 1), mask, shade, (200, 170, 80), glow_strength=0.4)


# --- Walden character bodies (large, distinct) ---------------------------------


def make_val18_e(size: int = SIZE) -> Image.Image:
    """Frontier Eden: lush greens, blue seas, soft atmosphere limb."""
    mask = disk_mask(size)
    shade = sphere_shade(size)
    land = noise(size, 1.85, seed=1818)
    sea = noise(size, 2.2, stretch=(1.6, 1.2), seed=1819)
    cloud = noise(size, 2.6, stretch=(2.4, 1.1), seed=1820)
    ocean = np.array([0.12, 0.28, 0.55])
    forest = np.array([0.18, 0.48, 0.22])
    meadow = np.array([0.35, 0.62, 0.28])
    t = land
    surface = meadow * (1 - t)[..., None] + forest * t[..., None]
    water = sea < 0.42
    surface[water] = ocean * (0.85 + 0.15 * sea[water])[..., None]
    # Soft cloud wisps
    cloudy = cloud > 0.72
    surface[cloudy] = np.clip(surface[cloudy] * 0.55 + 0.55, 0, 1)
    # Blue atmosphere limb
    y, x = np.ogrid[:size, :size]
    cx = cy = (size - 1) / 2.0
    d = np.sqrt((x - cx) ** 2 + (y - cy) ** 2) / (0.42 * size)
    limb = (d > 0.88) & (mask > 0.05)
    surface[limb] = np.clip(surface[limb] * 0.55 + np.array([0.35, 0.55, 0.95]) * 0.45, 0, 1)
    return compose(np.clip(surface, 0, 1), mask, shade, (120, 200, 160), glow_strength=0.62)


def make_val7_b(size: int = SIZE) -> Image.Image:
    """Snow research world: ice sheets, dark rock ridges, cold blue limb."""
    mask = disk_mask(size)
    shade = sphere_shade(size, light=(-0.35, -0.5))
    ice = noise(size, 2.0, seed=707)
    rock = noise(size, 1.7, seed=708)
    cracks = noise(size, 2.5, stretch=(2.8, 0.7), seed=709)
    snow = np.array([0.88, 0.93, 0.98])
    glacier = np.array([0.55, 0.72, 0.88])
    basalt = np.array([0.22, 0.24, 0.28])
    t = ice
    surface = snow * (1 - t)[..., None] + glacier * t[..., None]
    ridges = rock > 0.68
    surface[ridges] = basalt
    fissure = cracks > 0.78
    surface[fissure] *= 0.65
    # Research-site dark scar (lab complex silhouette hint)
    y, x = np.ogrid[:size, :size]
    scar = ((x - size * 0.58) ** 2 + (y - size * 0.42) ** 2) < (size * 0.045) ** 2
    surface[scar] = np.array([0.35, 0.38, 0.42])
    return compose(np.clip(surface, 0, 1), mask, shade, (160, 200, 230), glow_strength=0.5)


def make_val24_2(size: int = SIZE) -> Image.Image:
    """Radiation-band gas giant: bruised ochre/violet belts."""
    mask = disk_mask(size)
    shade = sphere_shade(size)
    bands = noise(size, 2.0, stretch=(3.4, 0.5), seed=2424)
    swirl = noise(size, 1.65, seed=2425)
    mix = 0.7 * bands + 0.3 * swirl
    c1 = np.array([0.55, 0.38, 0.22])
    c2 = np.array([0.42, 0.28, 0.48])
    c3 = np.array([0.18, 0.14, 0.22])
    c4 = np.array([0.72, 0.55, 0.28])
    t = mix
    surface = c1 * (1 - t)[..., None] + c2 * t[..., None]
    surface = surface * (0.82 + 0.18 * swirl[..., None])
    dark = t < 0.32
    surface[dark] = c3 * (0.75 + 0.25 * t[dark])[..., None]
    bright = t > 0.78
    surface[bright] = c4
    return compose(np.clip(surface, 0, 1), mask, shade, (200, 140, 90), glow_strength=0.58)


def make_val24_2f(size: int = SIZE) -> Image.Image:
    """Chronite/uranium moon: ash grey with toxic green veins + radiation glow."""
    mask = disk_mask(size)
    shade = sphere_shade(size)
    base = noise(size, 2.05, seed=2426)
    veins = noise(size, 1.55, stretch=(1.2, 2.6), seed=2427)
    pits = noise(size, 2.3, seed=2428)
    ash = 0.38 + 0.28 * base
    surface = np.dstack([ash * 0.95, ash, ash * 0.88])
    # Uranium/chronite veins
    vein = veins > 0.62
    surface[vein] = np.clip(
        surface[vein] * 0.35 + np.array([0.35, 0.85, 0.28]) * (0.55 + 0.45 * veins[vein])[..., None],
        0,
        1,
    )
    crater = pits > 0.74
    surface[crater] *= 0.5
    # Soft green radiation haze on limb
    y, x = np.ogrid[:size, :size]
    cx = cy = (size - 1) / 2.0
    d = np.sqrt((x - cx) ** 2 + (y - cy) ** 2) / (0.42 * size)
    limb = (d > 0.86) & (mask > 0.05)
    surface[limb] = np.clip(surface[limb] * 0.5 + np.array([0.25, 0.75, 0.35]) * 0.5, 0, 1)
    return compose(np.clip(surface, 0, 1), mask, shade, (90, 210, 110), glow_strength=0.72)


def make_overview(states: dict[str, Image.Image], path: str, title: str | None = None) -> None:
    """Showcase strip on void-black for media concepts."""
    pad = 24
    cell = SIZE + pad
    w = pad + cell * len(states)
    h = SIZE + pad * 2 + 36 + (28 if title else 0)
    canvas = Image.new("RGBA", (w, h), (4, 5, 8, 255))
    stars = rng.integers(0, w * h, size=160)
    px = canvas.load()
    for s in stars:
        x, y = s % w, s // w
        if 0 <= x < w and 0 <= y < h:
            a = int(rng.integers(80, 220))
            px[x, y] = (220, 230, 255, a)
    draw = ImageDraw.Draw(canvas)
    y0 = pad + (28 if title else 0)
    if title:
        draw.text((pad, 10), title, fill=(220, 230, 240, 255))
    for i, (name, img) in enumerate(states.items()):
        x = pad + i * cell
        canvas.alpha_composite(img, (x, y0))
        draw.text((x + 8, y0 + SIZE + 8), name, fill=(200, 210, 220, 255))
    canvas.convert("RGB").save(path, optimize=True)


def _font(size: int = 18):
    for path in (
        "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
        "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
        "/usr/share/fonts/TTF/DejaVuSans.ttf",
    ):
        if os.path.isfile(path):
            return ImageFont.truetype(path, size)
    return ImageFont.load_default()


def make_system_preview(
    path: str,
    title: str,
    subtitle: str,
    bodies: list[tuple[str, Image.Image, float, tuple[float, float], str]],
) -> None:
    """System-map style preview: large disks laid out by relative position.

    bodies: (label, image, visual_scale, (nx, ny) in -1..1, caption)
    """
    w, h = 1280, 820
    canvas = Image.new("RGBA", (w, h), (3, 4, 7, 255))
    px = canvas.load()
    # Void-black starfield
    for _ in range(520):
        x = int(rng.integers(0, w))
        y = int(rng.integers(0, h))
        a = int(rng.integers(60, 210))
        px[x, y] = (210, 220, 240, a)
    draw = ImageDraw.Draw(canvas)
    font_title = _font(28)
    font_sub = _font(15)
    font_label = _font(13)
    draw.text((28, 18), title, fill=(235, 240, 245, 255), font=font_title)
    draw.text((28, 52), subtitle, fill=(160, 175, 190, 255), font=font_sub)

    cx, cy = w // 2, h // 2 + 28
    span = min(w, h) * 0.42

    # Orbit rings (faint)
    for r in (0.22, 0.4, 0.58, 0.78, 0.98):
        rr = int(span * r)
        draw.ellipse((cx - rr, cy - rr, cx + rr, cy + rr), outline=(40, 55, 70, 160))

    for label, img, scale, (nx, ny), caption in bodies:
        # scale is relative disk diameter in preview (0.15..0.55 of span)
        diam = int(span * 2 * scale)
        diam = max(64, min(diam, 420))
        disk = img.resize((diam, diam), Image.Resampling.LANCZOS)
        x = int(cx + nx * span - diam / 2)
        y = int(cy + ny * span - diam / 2)
        canvas.alpha_composite(disk, (x, y))
        lx = x + diam // 2 - 40
        ly = y + diam + 6
        draw.text((lx, ly), label, fill=(210, 220, 230, 255), font=font_label)
        if caption:
            draw.text((lx, ly + 18), caption, fill=(130, 150, 165, 255), font=font_label)

    canvas.convert("RGB").save(path, optimize=True)
    print(path)


def write_rsi(states: dict[str, Image.Image], out_dir: str) -> None:
    os.makedirs(out_dir, exist_ok=True)
    # Drop orphan PNGs from previous runs that are no longer states
    keep = {f"{name}.png" for name in states} | {"meta.json"}
    for existing in os.listdir(out_dir):
        if existing not in keep and existing.endswith(".png"):
            os.remove(os.path.join(out_dir, existing))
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


def build_base_states() -> dict[str, Image.Image]:
    return {
        "star": make_star(),
        "gas_giant": make_gas_giant(),
        "planet": make_planet(),
        "moon": make_moon(),
        "asteroid": make_asteroid(),
        "ocean": make_ocean(),
        "scorched": make_scorched(),
        "ice_giant": make_ice_giant(),
        "volcanic": make_volcanic(),
        # Walden unique LARGE character disks
        "val18_star": make_star(tint=(1.0, 0.82, 0.45), glow=(255, 210, 120), seed=1801),
        "val18_e": make_val18_e(),
        "val18_f": make_gas_giant(
            c1=(0.42, 0.58, 0.48),
            c2=(0.72, 0.68, 0.38),
            c3=(0.25, 0.35, 0.32),
            glow=(140, 190, 150),
            seed=1810,
        ),
        "val7_star": make_star(tint=(0.85, 0.9, 1.0), glow=(180, 210, 255), seed=701),
        "val7_b": make_val7_b(),
        "val7_d": make_ice_giant(seed=710),
        "val24_star": make_star(tint=(1.0, 0.55, 0.35), glow=(255, 140, 80), seed=2401),
        "val24_2": make_val24_2(),
        "val24_2f": make_val24_2f(),
        "val24_3": make_ice_giant(seed=2430),
    }


def write_walden_previews(states: dict[str, Image.Image], out_dir: str) -> None:
    os.makedirs(out_dir, exist_ok=True)
    # Individual body plates (key + diversity types)
    for key in (
        "val18_star",
        "val18_e",
        "val18_f",
        "val7_star",
        "val7_b",
        "val7_d",
        "val24_star",
        "val24_2",
        "val24_2f",
        "val24_3",
        "asteroid",
        "ocean",
        "scorched",
        "ice_giant",
        "volcanic",
    ):
        dest = os.path.join(out_dir, f"{key}.png")
        states[key].save(dest, optimize=True)
        print(dest)

    make_overview(
        {
            "Eden": states["val18_e"],
            "Snow": states["val7_b"],
            "Giant": states["val24_2"],
            "Chronite": states["val24_2f"],
            "Asteroid": states["asteroid"],
            "Ocean": states["ocean"],
            "Ice giant": states["ice_giant"],
            "Scorched": states["scorched"],
        },
        os.path.join(out_dir, "bodies-overview.png"),
        title="Walden — diverse LARGE disks (planets / moons / belts / giants)",
    )
    print(os.path.join(out_dir, "bodies-overview.png"))

    # Dense per-system layouts — star always at orbital center (0,0)
    make_system_preview(
        os.path.join(out_dir, "val18-overview.png"),
        "VAL-18 — Frontier Eden (dense)",
        "Star at center · ONC Eden · asteroid belt · gas-giant moons · Coronada nearby",
        [
            ("VAL-18", states["val18_star"], 0.28, (0.0, 0.0), "star · center"),
            ("A", states["scorched"], 0.1, (0.32, 0.0), "scorched"),
            ("B", states["volcanic"], 0.12, (0.1, 0.42), "volcanic"),
            ("belt", states["asteroid"], 0.07, (0.48, 0.12), ""),
            ("", states["asteroid"], 0.06, (0.38, 0.35), ""),
            ("", states["asteroid"], 0.07, (0.18, 0.52), "belt"),
            ("", states["asteroid"], 0.05, (-0.08, 0.55), ""),
            ("D", states["ocean"], 0.16, (-0.42, 0.42), "ocean"),
            ("E", states["val18_e"], 0.32, (-0.62, 0.08), "eden LARGE"),
            ("E1", states["moon"], 0.07, (-0.52, -0.05), "moon"),
            ("E2", states["moon"], 0.06, (-0.72, 0.18), "moon"),
            ("F", states["val18_f"], 0.26, (-0.35, -0.58), "gas giant"),
            ("F1", states["moon"], 0.06, (-0.22, -0.48), ""),
            ("F2", states["moon"], 0.06, (-0.48, -0.48), "moons"),
            ("F3", states["moon"], 0.05, (-0.28, -0.7), ""),
            ("G", states["moon"], 0.09, (0.55, -0.62), "outer ice"),
        ],
    )
    make_system_preview(
        os.path.join(out_dir, "val7-overview.png"),
        "VAL-7 — Snow research (dense)",
        "Star at center · ice belt · snow+moons · ice giant moons · Coronada jump prep",
        [
            ("VAL-7", states["val7_star"], 0.26, (0.0, 0.0), "cool star · center"),
            ("A", states["moon"], 0.09, (0.3, 0.05), "barren"),
            ("belt", states["asteroid"], 0.06, (0.48, 0.15), ""),
            ("", states["asteroid"], 0.07, (0.38, 0.35), ""),
            ("", states["asteroid"], 0.06, (0.2, 0.5), "ice belt"),
            ("", states["asteroid"], 0.05, (-0.05, 0.52), ""),
            ("", states["asteroid"], 0.06, (-0.28, 0.45), ""),
            ("B", states["val7_b"], 0.34, (-0.55, 0.15), "snow LARGE"),
            ("B1", states["moon"], 0.07, (-0.45, 0.0), "moon"),
            ("B2", states["moon"], 0.06, (-0.65, 0.25), "moon"),
            ("C", states["moon"], 0.11, (-0.4, -0.45), "ice moon"),
            ("D", states["val7_d"], 0.28, (0.25, -0.58), "ice giant"),
            ("D1", states["moon"], 0.06, (0.4, -0.5), ""),
            ("D2", states["moon"], 0.05, (0.12, -0.5), "moons"),
            ("D3", states["moon"], 0.05, (0.38, -0.7), ""),
            ("E", states["moon"], 0.08, (0.72, 0.35), "kuiper"),
        ],
    )
    make_system_preview(
        os.path.join(out_dir, "val24-overview.png"),
        "VAL-24 — Radiation belts (dense)",
        "Star at center · chronite belt · gas giant+moons · ice giant · Buriy vs Rep on 2f",
        [
            ("VAL-24", states["val24_star"], 0.26, (0.0, 0.0), "hot star · center"),
            ("1", states["scorched"], 0.1, (0.32, 0.0), "scorched"),
            ("belt", states["asteroid"], 0.06, (0.5, 0.12), ""),
            ("", states["asteroid"], 0.07, (0.4, 0.35), ""),
            ("", states["asteroid"], 0.06, (0.2, 0.52), "chronite belt"),
            ("", states["asteroid"], 0.05, (-0.08, 0.55), ""),
            ("", states["asteroid"], 0.06, (-0.3, 0.48), ""),
            ("2", states["val24_2"], 0.36, (-0.55, 0.08), "gas giant"),
            ("2a", states["moon"], 0.05, (-0.68, 0.0), ""),
            ("2b", states["moon"], 0.06, (-0.42, 0.0), ""),
            ("2c", states["moon"], 0.05, (-0.48, 0.22), ""),
            ("2d", states["moon"], 0.06, (-0.7, 0.2), "moons"),
            ("2e", states["moon"], 0.05, (-0.4, 0.18), ""),
            ("2f", states["val24_2f"], 0.2, (-0.38, 0.22), "LARGE landable"),
            ("2g", states["moon"], 0.05, (-0.62, -0.12), ""),
            ("3", states["val24_3"], 0.22, (0.18, -0.62), "ice giant"),
            ("3a", states["moon"], 0.05, (0.32, -0.7), "moons"),
            ("3b", states["moon"], 0.05, (0.05, -0.52), ""),
            ("4", states["moon"], 0.08, (0.72, 0.38), "dwarf"),
        ],
    )

    # Sector strip overview (+ uniquely named copy so chat versions stay distinguishable)
    from datetime import datetime, timezone

    sector = Image.new("RGB", (1280, 520), (3, 4, 7))
    draw = ImageDraw.Draw(sector)
    font = _font(22)
    font_s = _font(14)
    draw.text((24, 16), "Walden sector — star-centered systems", fill=(235, 240, 245), font=font)
    panels = [
        ("val18-overview.png", "VAL-18", "star center · belt · giant moons"),
        ("val7-overview.png", "VAL-7", "star center · ice belt · moons"),
        ("val24-overview.png", "VAL-24", "star center · chronite belt"),
    ]
    for i, (fname, label, note) in enumerate(panels):
        img = Image.open(os.path.join(out_dir, fname)).convert("RGB")
        thumb = img.resize((400, 280), Image.Resampling.LANCZOS)
        x = 24 + i * (400 + 16)
        sector.paste(thumb, (x, 60))
        draw.text((x, 360), label, fill=(200, 210, 220), font=font)
        draw.text((x, 392), note, fill=(140, 155, 170), font=font_s)
    sector_path = os.path.join(out_dir, "overview.png")
    sector.save(sector_path, optimize=True)
    print(sector_path)
    stamp = datetime.now(timezone.utc).strftime("%Y%m%d-%H%M")
    unique = os.path.join(out_dir, f"overview-star-centered-{stamp}.png")
    sector.save(unique, optimize=True)
    print(unique)

    readme = os.path.join(out_dir, "README.md")
    with open(readme, "w", encoding="utf-8") as f:
        f.write(
            "# Walden sector star systems\n\n"
            "Dense Monolith-style **LARGE** in-world celestial disks for VAL-18 / VAL-7 / VAL-24 — "
            "many planets, gas-giant moon systems, and asteroid belts. "
            "**Star is always at the system / diagram center.**\n\n"
            "| File | Content |\n"
            "| --- | --- |\n"
            "| `overview.png` | Sector strip (all three systems) |\n"
            "| `overview-star-centered-*.png` | Timestamped copy of overview |\n"
            "| `val18-overview.png` | VAL-18 star-centered layout |\n"
            "| `val7-overview.png` | VAL-7 star-centered layout |\n"
            "| `val24-overview.png` | VAL-24 star-centered layout |\n"
            "| `bodies-overview.png` | Character + diversity body plates |\n\n"
            "Sprites bake into `Resources/Textures/_DarkestHour/Effects/celestial_bodies.rsi`.\n\n"
            "Regenerate: `python3 Tools/_DarkestHour/celestial_bodies/build.py "
            "--walden <this-dir>`\n"
        )


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument(
        "--concepts",
        default=None,
        help="Also write base concept copies / overview into this directory",
    )
    ap.add_argument(
        "--walden",
        default=None,
        help="Write Walden system preview images into this directory",
    )
    args = ap.parse_args()

    states = build_base_states()
    write_rsi(states, OUT_RSI)
    print(f"RSI → {OUT_RSI} ({len(states)} states)")

    if args.concepts:
        os.makedirs(args.concepts, exist_ok=True)
        base = {k: states[k] for k in ("star", "gas_giant", "planet", "moon")}
        for name, img in base.items():
            dest = os.path.join(args.concepts, f"{name}.png")
            img.save(dest, optimize=True)
            print(dest)
        overview = os.path.join(args.concepts, "overview.png")
        make_overview(base, overview)
        print(overview)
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

    if args.walden:
        write_walden_previews(states, args.walden)


if __name__ == "__main__":
    main()
