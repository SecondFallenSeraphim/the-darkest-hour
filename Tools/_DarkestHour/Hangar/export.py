"""Original TDH hangar art, drawn in 128 px/m master coordinates. Python 3, numpy, Pillow."""

import argparse
import json
from pathlib import Path
from random import Random

import numpy as np
from PIL import Image, ImageDraw

PACK = Path(__file__).resolve().parent / "pack"
INK, STEEL, EDGE, GOLD = "#121a21", "#52606a", "#a3b0af", "#e5a736"
OLIVE, RIM = "#525e4f", "#899580"


def panel(d, box, fill, rim=EDGE, bevel=4):
    x, y, r, b = box
    d.rounded_rectangle(box, bevel, fill, INK, 2)
    d.line((x + 2, b - bevel, x + 2, y + bevel, x + bevel, y + 2, r - bevel, y + 2), rim, 2)
    d.line((x + bevel, b - 2, r - bevel, b - 2), "#293136", 2)


def bolt(d, x, y):
    d.ellipse((x - 4, y - 4, x + 4, y + 4), INK)
    d.ellipse((x - 2, y - 2, x + 2, y + 2), EDGE)
    d.line((x - 1, y + 1, x + 1, y - 1), STEEL)


def stripe(d, x, y, w, count):
    for i in range(count):
        a = x + i * w * 2
        d.polygon([(a, y + w), (a + w, y), (a + 2 * w, y), (a + w, y + w)], GOLD)


def scuff(image, seed, amount):
    """Short chips and correlated grain; no light source baked into the albedo."""
    rng = Random(seed)
    pixels = np.array(image, dtype=np.int16)
    noise = np.random.default_rng(seed)
    w, h = image.size
    grain = noise.normal(0, amount, (h, w)) + noise.normal(0, amount * .45, (h, 1))
    for _ in range(w * h // 175):
        x, y = rng.randrange(w), rng.randrange(h)
        grain[y, x:x + rng.randrange(1, 8)] += rng.choice((-39, 37))
    pixels[:, :, :3] += grain.astype(np.int16)[:, :, None]
    return Image.fromarray(pixels.clip(0, 255).astype("uint8"))


def floor(metal, index):
    """One metre. Masks use independent height and material channels throughout."""
    rng = Random(400 * metal + index)
    base = Image.new("RGB", (128, 128), "#5c6872" if metal else "#8d8980")
    d = ImageDraw.Draw(base)
    height = Image.new("L", base.size, 100)
    h = ImageDraw.Draw(height)
    surface = Image.new("L", base.size, 0 if metal else 2)
    s = ImageDraw.Draw(surface)
    if metal:
        panel(d, (0, 0, 127, 127), "#5b6771", "#89939a", 8)
        h.rounded_rectangle((0, 0, 127, 127), 8, outline=32, width=2)
        for x in (11, 116):
            for y in (11, 116):
                bolt(d, x, y)
                h.ellipse((x - 4, y - 4, x + 4, y + 4), 56)
                h.ellipse((x - 2, y - 2, x + 2, y + 2), 117)
        if index == 3:
            for y in range(12, 120, 15):
                box = (21, y, 106, y + 6)
                d.rounded_rectangle(box, 3, "#303941", "#87929a")
                h.rounded_rectangle(box, 3, 44)
                s.rounded_rectangle(box, 3, 3)
                for x in range(24, 101, 6):
                    d.line((x, y + 4, x + 2, y + 2), "#49525a")
        else:
            panel(d, (21, 20, 106, 107), "#56626b", "#77828a")
            h.rounded_rectangle((21, 20, 106, 107), 4, outline=74, width=2)
            for y in (27, 94):
                for x in (30, 75):
                    d.rounded_rectangle((x, y, x + 22, y + 5), 2, "#2f3a42")
                    h.rectangle((x, y, x + 22, y + 5), 60)
        if index in (1, 2):
            # Continuous warning track, chipped through to the steel underneath.
            for canvas, color in ((d, "#242d35"), (h, 105), (s, 1)):
                canvas.rectangle((78, 0, 110, 127), color)
            for y in range(-32, 128, 32):
                d.polygon([(79, y), (79, y + 15), (109, y + 32), (109, y + 17)], GOLD)
            d.rectangle((115, 0, 121, 127), GOLD)
            s.rectangle((115, 0, 121, 127), 1)
            for _ in range(65):
                x, y = rng.randint(78, 121), rng.randrange(128)
                d.line((x, y, x + 2, y - 1), "#66727a")
                s.line((x, y, x + 2, y - 1), 0)
    else:
        d.rectangle((0, 0, 127, 127), outline="#686761", width=2)
        h.rectangle((0, 0, 127, 127), outline=66, width=2)
        for _ in range(145):
            x, y = rng.randrange(128), rng.randrange(128)
            d.line((x, y, x + 1, y), rng.choice(("#605f57", "#ada79c")))
        if index == 1:
            d.rectangle((0, 0, 10, 127), "#343b40")
            s.rectangle((0, 0, 10, 127), 3)
            h.rectangle((0, 0, 10, 127), 59)
            for y in range(0, 128, 8):
                d.line((0, y, 10, y), "#75808a", 3)
                h.line((0, y, 10, y), 100, 3)
        if index >= 2:
            for canvas, value in ((d, "#e1d9bd"), (s, 1)):
                if index == 2:
                    canvas.rounded_rectangle((50, 15, 116, 110), 16, outline=value, width=16)
                    canvas.rectangle((81, 14, 86, 111), "#88857d" if canvas is d else 2)
                else:
                    canvas.polygon([(8, 15), (77, 15), (77, 32), (40, 110),
                                    (21, 110), (58, 32), (8, 32)], value)

    albedo = scuff(base, 20 * metal + index, 6 if metal else 10)
    if metal and index == 2:
        albedo, height, surface = (im.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
                                   for im in (albedo, height, surface))
    z = np.asarray(height.resize((64, 64), Image.Resampling.BOX), dtype=np.float32)
    dy, dx = np.gradient(z)
    normal = np.stack((-dx, dy), axis=2).clip(-42, 42) + 128
    pairs = np.array([(60, 170), (125, 80), (205, 24), (225, 10)], dtype=np.uint8)
    response = pairs[np.asarray(surface.resize((64, 64), Image.Resampling.NEAREST))]
    return albedo, np.dstack((normal, response)).astype("uint8")


def tiles(root, density):
    target = root / "Textures/Tiles/_DarkestHour"
    target.mkdir(parents=True, exist_ok=True)
    for name in ("steel", "concrete"):
        frames, channels = zip(*(floor(name == "steel", i) for i in range(4)))
        for size, suffix in ((32, ""), (density, f".{density}")):
            image = Image.new("RGB", (size * 4, size))
            for i, frame in enumerate(frames):
                image.paste(frame.resize((size, size), Image.Resampling.LANCZOS), (size * i, 0))
            image.save(target / f"hangar_{name}{suffix}.png")
            if suffix:
                (target / f"hangar_{name}{suffix}.png.yml").write_text("preload: false\n")
        if density == 64:
            # Never resize or composite the packed RGBA: A is specular strength, not opacity.
            output = target / f"hangar_{name}.material.png"
            raw = np.concatenate(channels, axis=1)
            Image.fromarray(raw).save(output)
            # Only the fork's native material loader needs this non-colour data.
            output.with_suffix(".png.yml").write_text("preload: false\nsrgb: false\n")
            with Image.open(output) as restored:
                assert restored.mode == "RGBA" and restored.size == (256, 64)
                np.testing.assert_array_equal(np.asarray(restored), raw)
                expected = {10, 80, 170} if name == "steel" else {10, 24, 80}
                assert set(np.unique(np.asarray(restored.getchannel("A")))) == expected


def rover():
    im = Image.new("RGBA", (384, 384))
    d = ImageDraw.Draw(im)
    for x in (76, 264):
        for y in (49, 250):
            panel(d, (x, y, x + 43, y + 86), "#1f2529", "#383e41", 9)
            for tread in range(y + 6, y + 84, 7):
                d.line((x + 3, tread, x + 19, tread - 3, x + 40, tread), "#414747", 3)
    panel(d, (98, 22, 285, 359), OLIVE, RIM, 19)
    for x in (88, 257):
        for y in (39, 239):
            panel(d, (x, y, x + 38, y + 95), "#626e5b", RIM, 7)
            for t in (y + 10, y + 84):
                bolt(d, x + 18, t)
        panel(d, (x + 6, 133, x + 31, 239), "#303937", RIM)
        for y in range(142, 235, 10):
            d.line((x + 10, y, x + 25, y), "#667066", 3)
    panel(d, (119, 14, 264, 48), "#363e39", RIM)
    stripe(d, 130, 23, 10, 6)
    panel(d, (117, 48, 266, 203), "#68725e", RIM, 10)
    for x in (129, 241):
        panel(d, (x, 61, x + 12, 187), "#424c48")
        for y in range(71, 184, 16):
            d.line((x + 1, y, x + 10, y), INK, 3)
    for r, color in ((59, INK), (55, RIM), (51, "#333937"), (44, OLIVE)):
        d.ellipse((192 - r, 139 - r, 192 + r, 139 + r), color)
    panel(d, (167, 98, 216, 165), "#64705c", RIM, 8)
    panel(d, (177, 129, 205, 228), "#36403e", EDGE)
    panel(d, (187, 178, 197, 261), "#252d33", STEEL)
    panel(d, (205, 147, 230, 175), "#827453", "#c2b285")
    for x in (113, 202):
        panel(d, (x, 204, x + 69, 245), "#182b34", "#596765")
        d.polygon([(x + 5, 208), (x + 63, 208), (x + 44, 222), (x + 6, 233)], "#415560")
        d.line((x + 5, 238, x + 60, 228), INK, 3)
    panel(d, (120, 248, 263, 331), "#646f5c", RIM, 8)
    panel(d, (152, 257, 231, 299), "#313b3b", RIM)
    for y in range(265, 299, 7):
        d.line((159, y, 224, y), "#657066", 3)
    for x in (106, 240):
        panel(d, (x, 322, x + 38, 347), "#272e30")
        d.rectangle((x + 5, 327, x + 32, 337), "#e8d7aa")
        d.rectangle((x + 9, 338, x + 22, 341), "#cb6229")
    panel(d, (109, 347, 275, 365), "#303638", STEEL)
    for x in (125, 148, 235, 258):
        bolt(d, x, 356)
    for x in (132, 245):
        d.rectangle((x, 255, x + 5, 313), "#d3bf87")
    return scuff(im, 73, 6)


def case():
    im = Image.new("RGBA", (128, 128))
    d = ImageDraw.Draw(im)
    panel(d, (4, 11, 123, 116), "#484e4d", EDGE, 10)
    panel(d, (8, 9, 119, 80), "#7a806f", "#aeb5a0", 9)
    panel(d, (28, 18, 99, 68), "#515b53", RIM)
    for x in (15, 99):
        panel(d, (x, 9, x + 12, 113), "#363c3c", RIM)
        panel(d, (x - 1, 74, x + 13, 96), "#ad7640", GOLD)
        bolt(d, x + 6, 82)
    d.rectangle((37, 29, 89, 54), INK)
    stripe(d, 40, 35, 8, 3)
    panel(d, (40, 86, 86, 104), INK, RIM)
    d.rectangle((49, 89, 78, 94), EDGE)
    return scuff(im, 7, 7)


def lamp():
    im = Image.new("RGBA", (128, 128))
    d = ImageDraw.Draw(im)
    for x, y in ((19, 113), (106, 113), (65, 122)):
        d.line((64, 74, x, y), INK, 10)
        d.line((64, 74, x, y), GOLD, 4)
    panel(d, (55, 27, 72, 91), STEEL)
    panel(d, (9, 13, 118, 62), "#a56b2c", GOLD, 8)
    for x in (16, 67):
        panel(d, (x, 19, x + 43, 54), "#ceb986", "#eee2be")
        for i in range(9, 41, 8):
            d.line((x + i, 20, x + i, 52), "#4b4a40", 2)
    return scuff(im, 12, 4)


def gate(step):
    im = Image.new("RGBA", (128, 128))
    d = ImageDraw.Draw(im)
    for y in (0, 111):
        panel(d, (0, y, 127, y + 16), "#3d464c")
        for x in (12, 114):
            bolt(d, x, y + 8)
    for y in (-step * 7 + 11, step * 7 + 64):
        panel(d, (-2, y, 129, y + 52), "#69747c", EDGE, 5)
        panel(d, (10, y + 6, 117, y + 45), "#394149")
        stripe(d, 16, y + 16, 12, 4)
        d.line((19, y + 36, 107, y + 36), "#adb4a9", 2)
    return scuff(im, 5, 5)


def marine(piece, direction):
    """Separate inventory layers. The underlying uniform, limbs and step cycle stay live."""
    im = Image.new("RGBA", (128, 128))
    d = ImageDraw.Draw(im)
    side = direction >= 2
    back = direction == 1
    if piece == "helmet":
        panel(d, (42, 1, 85, 45), "#323e37", RIM, 14)
        panel(d, (43, 1, 84, 22), "#616f4d", RIM, 10)
        d.rectangle((58, 3, 65, 15), "#bdad74")
        if not back:
            panel(d, (42, 17, 82 if not side else 64, 32), "#142225", "#43574a")
            for x in ((46,) if side else (46, 66)):
                d.rectangle((x, 22, x + 12, 26), "#63bfb4")
                d.line((x, 22, x + 7, 22), "#c5ffda", 2)
            panel(d, (46 if side else 54, 31, 65 if side else 74, 46), "#2a3230", STEEL)
            for y in (36, 40):
                d.line((53 if side else 59, y, 61 if side else 69, y), "#89917b", 1)
        if side:
            panel(d, (67, 19, 83, 38), OLIVE, RIM)
    elif piece == "vest":
        panel(d, (46, 43, 81, 81), OLIVE, RIM, 7)
        for x in (37, 75):
            panel(d, (x, 46, x + 15, 60), "#60694d", RIM, 6)
        for x in (48, 60, 72):
            panel(d, (x, 61, x + 10, 78), "#717759", RIM)
        for y in (51, 56):
            d.line((53, y, 74, y), "#969377", 2)
        d.rectangle((39, 51, 49, 54), GOLD)
    else:
        panel(d, (14, 58, 53, 64), "#383e42", STEEL)
        panel(d, (40, 52, 86, 67), "#38433e", RIM)
        panel(d, (62, 47, 76, 53), INK, STEEL)
        panel(d, (53, 65, 65, 78), "#3b4139", RIM)
        panel(d, (85, 56, 105, 71), "#786b4f", "#968964")
        d.rectangle((43, 56, 51, 62), GOLD)
        if not side:
            im = im.rotate(24 if not back else -24, resample=Image.Resampling.BICUBIC)
            if piece == "rifle-left":
                im = im.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
    return im.transpose(Image.Transpose.FLIP_LEFT_RIGHT) if direction == 3 else im


def sprites(root, size):
    def write(name, states):
        target = root / f"Textures/_DarkestHour/Hangar/{name}.rsi"
        target.mkdir(parents=True, exist_ok=True)
        n = size * (3 if name == "rover" else 1)
        meta = dict(version=1, license="CC-BY-SA-3.0", size=dict(x=n, y=n), states=[],
                    copyright="Original procedural art by OpenAI for TDH; Tools/_DarkestHour/Hangar/export.py")
        for state, frames in states.items():
            sheet = Image.new("RGBA", (n * len(frames), n))
            for i, frame in enumerate(frames):
                sheet.paste(frame.resize((n, n), Image.Resampling.LANCZOS), (i * n, 0))
            sheet.save(target / f"{state}.png")
            entry = {"name": state}
            if len(frames) == 4:
                entry["directions"] = 4
            elif len(frames) > 1:
                entry["delays"] = [[.11] * len(frames)]
            meta["states"].append(entry)
        (target / "meta.json").write_text(json.dumps(meta, indent=2) + "\n")

    kit = {part: [marine(part, i) for i in range(4)]
           for part in ("helmet", "vest", "rifle-left", "rifle-right")}
    write("kit", dict(kit, case=[case()], lamp=[lamp()]))
    write("rover", {"parked": [rover()]})
    opening = [gate(i) for i in range(9)]
    write("gate", {"open": opening[-1:], "closed": opening[:1],
                   "opening": opening, "closing": opening[::-1]})


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--control", type=Path, help="new, separate output directory for the 128 comparison")
    args = parser.parse_args()
    root, size = PACK, 64
    if args.control:
        root, size = args.control.resolve(), 128
        if root.is_relative_to(PACK) or root.exists():
            parser.error("choose a new control directory outside pack/")
        proto = Path("Prototypes/_DarkestHour/hangar.yml")
        (root / proto).parent.mkdir(parents=True)
        (root / proto).write_text((PACK / proto).read_text().replace("scale: 0.5, 0.5", "scale: 0.25, 0.25"))
    tiles(root, size)
    sprites(root, size)
