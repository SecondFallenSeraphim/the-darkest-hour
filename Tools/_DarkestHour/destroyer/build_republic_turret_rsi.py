"""Republic RAO turret RSI = recolor of good Imperial IG-570/IG-300 sheets.

Keeps silhouette/barrels identical; shifts grey hull into Republic olive-drab
(spptank palette). Does not modify Imperial RSI.

Run from repo root::

    python3 Tools/_DarkestHour/destroyer/build_republic_turret_rsi.py
"""
from __future__ import annotations

import json
import os
import shutil

import numpy as np
from PIL import Image

ROOT = "Resources/Textures/_DarkestHour/Structures/HeavyGuns"
MEDIA = "/cursor/stores/bc-3d9201c7-a773-4196-8995-8cea85d383d9/media/siege-turrets"

# Imperial sources (unchanged).
IMP_HEAVY = f"{ROOT}/space_turret_medium.rsi"
IMP_LIGHT = f"{ROOT}/space_turret_light.rsi"

# Republic outputs.
REP_HEAVY = f"{ROOT}/space_turret_republic_heavy.rsi"
REP_LIGHT = f"{ROOT}/space_turret_republic_light.rsi"

# Olive-drab ramp sampled from Republic spptank hull (dark → light).
OLIVE = np.array(
    [
        [36, 40, 28],
        [58, 66, 44],
        [82, 92, 58],
        [108, 118, 78],
        [132, 142, 98],
        [158, 166, 122],
    ],
    dtype=np.float64,
)

# Keep near-black barrel / outline pixels mostly steel-dark (slight olive cast).
STEEL_DARK = np.array(
    [
        [18, 20, 18],
        [32, 34, 30],
        [48, 50, 44],
        [64, 66, 58],
    ],
    dtype=np.float64,
)


def ramp_pick(ramp: np.ndarray, t: float) -> np.ndarray:
    """t in [0,1] → RGB along ramp."""
    t = float(np.clip(t, 0.0, 1.0))
    x = t * (len(ramp) - 1)
    i = int(np.floor(x))
    j = min(i + 1, len(ramp) - 1)
    f = x - i
    return ramp[i] * (1 - f) + ramp[j] * f


def recolor(img: Image.Image) -> Image.Image:
    a = np.array(img.convert("RGBA"), dtype=np.float64)
    rgb = a[:, :, :3]
    alpha = a[:, :, 3]
    out = a.copy()

    opaque = alpha > 10
    if not np.any(opaque):
        return img

    # Luminance (Rec. 601).
    lum = 0.299 * rgb[:, :, 0] + 0.587 * rgb[:, :, 1] + 0.114 * rgb[:, :, 2]
    # Saturation proxy: max-min channel spread.
    cmax = rgb.max(axis=2)
    cmin = rgb.min(axis=2)
    sat = cmax - cmin

    # Red accent pixels on Imperial hull (sensor lights) — keep, slight dim.
    redish = opaque & (rgb[:, :, 0] > rgb[:, :, 1] + 30) & (rgb[:, :, 0] > rgb[:, :, 2] + 30) & (sat > 40)

    # Very dark / near-black → barrel & outlines.
    dark = opaque & ~redish & (lum < 70)
    # Mid/light greys → olive hull.
    hull = opaque & ~redish & ~dark

    # Dark: map lum 0..70 → steel-dark ramp.
    if np.any(dark):
        t = np.clip(lum[dark] / 70.0, 0, 1)
        for idx, ti in zip(np.argwhere(dark), t):
            y, x = idx
            out[y, x, :3] = ramp_pick(STEEL_DARK, float(ti))

    # Hull: map lum across olive ramp (stretch imperial greys into drab).
    if np.any(hull):
        # Imperial hull lum roughly 80..220; normalize per-pixel.
        t = np.clip((lum[hull] - 40.0) / 200.0, 0, 1)
        coords = np.argwhere(hull)
        for (y, x), ti in zip(coords, t):
            out[y, x, :3] = ramp_pick(OLIVE, float(ti))

    # Red accents stay reddish but slightly muted.
    if np.any(redish):
        out[:, :, 0][redish] = np.clip(rgb[:, :, 0][redish] * 0.85, 0, 255)
        out[:, :, 1][redish] = np.clip(rgb[:, :, 1][redish] * 0.7, 0, 255)
        out[:, :, 2][redish] = np.clip(rgb[:, :, 2][redish] * 0.55, 0, 255)

    out[:, :, 3] = alpha
    return Image.fromarray(np.clip(out, 0, 255).astype(np.uint8), "RGBA")


def write_rsi(src_rsi: str, dst_rsi: str, size: int, copyright: str) -> Image.Image:
    os.makedirs(dst_rsi, exist_ok=True)
    src_png = os.path.join(src_rsi, "turret.png")
    sheet = recolor(Image.open(src_png))
    assert sheet.size == (size * 2, size * 2), (sheet.size, size)
    sheet.save(os.path.join(dst_rsi, "turret.png"))
    meta = {
        "version": 1,
        "license": "CC-BY-SA-3.0",
        "copyright": copyright,
        "size": {"x": size, "y": size},
        "states": [{"name": "turret", "directions": 4}],
    }
    with open(os.path.join(dst_rsi, "meta.json"), "w", encoding="utf-8") as f:
        json.dump(meta, f, indent=4)
        f.write("\n")
    print("wrote", dst_rsi, sheet.size)
    return sheet


def preview(name: str, sheet: Image.Image, size: int) -> None:
    os.makedirs(MEDIA, exist_ok=True)
    south = sheet.crop((0, 0, size, size))
    south.save(f"{MEDIA}/{name}-south.png")
    sheet.save(f"{MEDIA}/{name}-sheet.png")
    print("preview", f"{MEDIA}/{name}-{{south,sheet}}.png")


def main() -> None:
    # Sanity: do not touch imperial files.
    heavy = write_rsi(
        IMP_HEAVY,
        REP_HEAVY,
        208,
        "RAO-700 twin: recolor of Imperial IG-570 space turret into Republic olive-drab for The Darkest Hour (Siege)",
    )
    preview("space_turret_republic_heavy", heavy, 208)

    light = write_rsi(
        IMP_LIGHT,
        REP_LIGHT,
        160,
        "RAO-400 twin: recolor of Imperial IG-300 space turret into Republic olive-drab for The Darkest Hour (Siege)",
    )
    preview("space_turret_republic_light", light, 160)


if __name__ == "__main__":
    main()
