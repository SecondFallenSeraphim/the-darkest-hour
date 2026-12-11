#!/usr/bin/env python3
"""Bake approved spore / space / atmosphere concept textures into game assets.

Source plates (Project store, not in git):
  media/texture-concepts/approved/{spore,space,atmo}-approved.png

Outputs:
  Resources/Textures/_DarkestHour/Effects/rastar_spores.rsi/
  Resources/Textures/_DarkestHour/Rastar/spore_cloud.rsi/smoke.png
  Resources/Textures/_DarkestHour/Parallaxes/rift_*.png
  Resources/Textures/_DarkestHour/Parallaxes/sky_desert_*.png

Run from repo root (Pillow + numpy required):
  python3 Tools/_DarkestHour/texture_concepts/integrate_approved.py \\
    /path/to/media/texture-concepts/approved
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

ROOT = Path(__file__).resolve().parents[3]
PARA = ROOT / "Resources/Textures/_DarkestHour/Parallaxes"
FX = ROOT / "Resources/Textures/_DarkestHour/Effects/rastar_spores.rsi"
CLOUD = ROOT / "Resources/Textures/_DarkestHour/Rastar/spore_cloud.rsi"


def luminance(rgb: np.ndarray) -> np.ndarray:
    return 0.2126 * rgb[..., 0] + 0.7152 * rgb[..., 1] + 0.0722 * rgb[..., 2]


def sample_tile(arr: np.ndarray, ox: int, oy: int, src_size: int = 96, out: int = 32) -> Image.Image:
    h, w = arr.shape[:2]
    big = np.tile(arr, (3, 3, 1))
    x = w + (ox % w)
    y = h + (oy % h)
    tile = big[y : y + src_size, x : x + src_size]
    return Image.fromarray(tile, "RGBA").resize((out, out), Image.Resampling.LANCZOS)


def build_spore(approved: Path) -> None:
    src = np.array(Image.open(approved / "spore-approved.png").convert("RGB")).astype(np.float32)
    lum = luminance(src)
    lum_n = (lum - np.percentile(lum, 5)) / max(1.0, np.percentile(lum, 98) - np.percentile(lum, 5))
    lum_n = np.clip(lum_n, 0, 1)

    amber = np.array([210.0, 190.0, 70.0])
    olive = np.array([120.0, 150.0, 55.0])
    w = lum_n[..., None]
    rgb = olive * (1 - w) + amber * w
    rgb = rgb * 0.72 + src * 0.28
    rgb[..., 0] = np.clip(rgb[..., 0] * 0.95, 0, 255)
    rgb[..., 1] = np.clip(rgb[..., 1] * 1.05, 0, 255)
    rgb[..., 2] = np.clip(rgb[..., 2] * 0.55, 0, 255)

    base_mist = 0.22 + 0.35 * (lum_n ** 0.7)
    spore_hot = np.clip((lum_n - 0.45) / 0.4, 0, 1) ** 1.2
    alpha = np.clip(base_mist + spore_hot * 0.55, 0, 1) * 175

    full = Image.fromarray(np.dstack([rgb.astype(np.uint8), alpha.astype(np.uint8)]), "RGBA")
    full = full.filter(ImageFilter.GaussianBlur(0.6))
    fs = np.array(full.resize((384, 384), Image.Resampling.LANCZOS))

    offsets = [(20, 20), (80, 40), (140, 70), (200, 100), (40, 160), (100, 200), (160, 240), (220, 40)]
    frames = [sample_tile(fs, ox, oy, 110, 32) for ox, oy in offsets]
    for i, fr in enumerate(frames):
        a = np.array(fr)
        mean = a[..., 3].mean()
        if mean < 45:
            a[..., 3] = np.clip(a[..., 3].astype(np.float32) * (55 / max(1, mean)), 0, 200).astype(np.uint8)
            frames[i] = Image.fromarray(a, "RGBA")

    FX.mkdir(parents=True, exist_ok=True)
    sheet = Image.new("RGBA", (128, 64), (0, 0, 0, 0))
    for i, fr in enumerate(frames):
        sheet.paste(fr, ((i % 4) * 32, (i // 4) * 32), fr)
    sheet.save(FX / "rastar_spores.png", "PNG", optimize=True)
    (FX / "meta.json").write_text(
        json.dumps(
            {
                "version": 1,
                "license": "CC-BY-SA-3.0",
                "copyright": (
                    "The Darkest Hour — Rastar spore gas overlay from approved concept "
                    "texture (media/texture-concepts/approved/spore-approved.png)"
                ),
                "size": {"x": 32, "y": 32},
                "states": [{"name": "rastar_spores", "delays": [[0.15] * 8]}],
            },
            indent=2,
        )
        + "\n"
    )

    cloud_plate = full.resize((512, 512), Image.Resampling.LANCZOS)
    cp = np.array(cloud_plate)
    cp[..., 3] = np.clip(cp[..., 3].astype(np.float32) * 1.25 + 25, 0, 220).astype(np.uint8)
    cloud_arr = cp

    def puff(ox: int, oy: int, size: int = 120) -> Image.Image:
        im = sample_tile(cloud_arr, ox, oy, size, 32)
        arr = np.array(im).astype(np.float32)
        yy, xx = np.mgrid[0:32, 0:32]
        dist = np.sqrt((xx - 15.5) ** 2 + (yy - 15.5) ** 2) / 17.0
        fall = np.clip(1.0 - dist ** 1.35, 0, 1)
        noise = np.random.default_rng(ox * 17 + oy).random((32, 32)) * 0.15
        fall = np.clip(fall - noise * (1 - fall), 0, 1)
        arr[..., 3] *= fall
        m = arr[..., 3] > 10
        arr[m, 0] = np.clip(arr[m, 0] * 0.85 + 210 * 0.15, 0, 255)
        arr[m, 1] = np.clip(arr[m, 1] * 0.85 + 185 * 0.15, 0, 255)
        arr[m, 2] = np.clip(arr[m, 2] * 0.5, 0, 255)
        return Image.fromarray(arr.astype(np.uint8), "RGBA")

    smoke = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    for i, args in enumerate([(40, 40, 130), (180, 70, 140), (90, 200, 125), (220, 180, 135)]):
        fr = puff(*args)
        smoke.paste(fr, ((i % 2) * 32, (i // 2) * 32), fr)
    CLOUD.mkdir(parents=True, exist_ok=True)
    smoke.save(CLOUD / "smoke.png", "PNG", optimize=True)
    meta_path = CLOUD / "meta.json"
    meta = json.loads(meta_path.read_text()) if meta_path.exists() else {
        "version": 1,
        "license": "CC-BY-SA-3.0",
        "size": {"x": 32, "y": 32},
        "states": [{"name": "smoke", "delays": [[0.2, 0.2, 0.2, 0.2]]}],
    }
    meta["copyright"] = (
        "The Darkest Hour — DHRastarSporeCloud from approved spore concept "
        "(media/texture-concepts/approved/spore-approved.png)"
    )
    meta_path.write_text(json.dumps(meta, indent=2) + "\n")
    print("spore overlay + cloud OK")


def build_space(approved: Path) -> None:
    PARA.mkdir(parents=True, exist_ok=True)
    space_full = Image.open(approved / "space-approved.png").convert("RGB")
    # Default / FastSpace / DHRiftSpace base (carrier + ops view).
    space_full.save(PARA / "space_base.png", "PNG", optimize=True)
    space_full.resize((512, 512), Image.Resampling.LANCZOS).save(PARA / "rift_base.png", "PNG", optimize=True)

    rng = np.random.default_rng(2741)

    def noise(size, power, stretch=(1.0, 1.0)):
        h, w = size
        fy = np.fft.fftfreq(h)[:, None] * stretch[1]
        fx = np.fft.fftfreq(w)[None, :] * stretch[0]
        f = np.sqrt(fx * fx + fy * fy)
        f[0, 0] = 1.0
        spectrum = (rng.normal(size=(h, w)) + 1j * rng.normal(size=(h, w))) / f ** power
        spectrum[0, 0] = 0
        n = np.real(np.fft.ifft2(spectrum))
        n -= n.min()
        return n / n.max()

    def streaks(name, density, length, color, alpha_max):
        size = (1024, 512)
        n = noise(size, 1.0, stretch=(1.0, length))
        n2 = noise(size, 0.8, stretch=(1.0, length * 0.5))
        v = n * 0.7 + n2 * 0.3
        q = np.percentile(v, 100 * (1 - density))
        m = np.clip((v - q) / (v.max() - q), 0, 1) ** 1.4
        rgba = np.zeros(size + (4,))
        rgba[..., :3] = np.array(color)[None, None, :] * (0.6 + 0.4 * m[..., None])
        rgba[..., 3] = m * alpha_max
        Image.fromarray(np.clip(rgba, 0, 255).astype(np.uint8), "RGBA").save(PARA / name, "PNG", optimize=True)

    streaks("rift_streaks_far.png", 0.18, 10.0, (170, 200, 235), 140)
    streaks("rift_streaks_near.png", 0.10, 18.0, (220, 230, 245), 180)
    print("space parallax OK")


def build_atmo(approved: Path) -> None:
    atmo = Image.open(approved / "atmo-approved.png").convert("RGBA").resize((512, 512), Image.Resampling.LANCZOS)
    a = np.array(atmo)
    a[..., 3] = 255
    Image.fromarray(a, "RGBA").save(PARA / "sky_desert_base.png", "PNG", optimize=True)

    for name, alpha_scale in [("sky_desert_clouds_far.png", 0.85), ("sky_desert_clouds_near.png", 0.9)]:
        path = PARA / name
        if not path.exists():
            continue
        clouds = np.array(Image.open(path).convert("RGBA")).astype(np.float32)
        clouds[..., :3] = np.clip(clouds[..., :3] * 0.55 + np.array([245, 248, 252]) * 0.45, 0, 255)
        clouds[..., 3] = np.clip(clouds[..., 3] * alpha_scale, 0, 255)
        Image.fromarray(clouds.astype(np.uint8), "RGBA").save(path, "PNG", optimize=True)
    print("atmosphere sky OK")


def write_attributions() -> None:
    (PARA / "attributions.yml").write_text(
        """- files: ["space_base.png"]
  license: "CC-BY-SA-3.0"
  copyright: "The Darkest Hour — default/carrier space parallax from approved concept (media/texture-concepts/approved/space-approved.png)"
  source: "https://github.com/Fallen-Seraphim/the-darkest-hour"

- files: ["sky_desert_base.png", "sky_desert_clouds_far.png", "sky_desert_clouds_near.png"]
  license: "CC-BY-SA-3.0"
  copyright: "The Darkest Hour — sky/atmosphere from approved concept (media/texture-concepts/approved/atmo-approved.png); cloud layers derived from Tools/_DarkestHour/sky/build.py"
  source: "https://github.com/Fallen-Seraphim/the-darkest-hour"

- files: ["rift_base.png", "rift_streaks_far.png", "rift_streaks_near.png"]
  license: "CC-BY-SA-3.0"
  copyright: "The Darkest Hour — space/rift parallax from approved concept (media/texture-concepts/approved/space-approved.png); streak layers regenerated for cool star trails"
  source: "https://github.com/Fallen-Seraphim/the-darkest-hour"
"""
    )


def main() -> None:
    if len(sys.argv) < 2:
        print(__doc__, file=sys.stderr)
        sys.exit(2)
    approved = Path(sys.argv[1])
    for name in ("spore-approved.png", "space-approved.png", "atmo-approved.png"):
        if not (approved / name).exists():
            raise SystemExit(f"missing {approved / name}")
    build_spore(approved)
    build_space(approved)
    build_atmo(approved)
    write_attributions()
    print("done")


if __name__ == "__main__":
    main()
