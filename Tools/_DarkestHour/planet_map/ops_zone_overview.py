#!/usr/bin/env python3
"""
Compose Planet Siege 3×3 ops-zone surface overview PNGs.

Layout (OpsX → east, OpsY → north), MilitaryBase center:

  Mountains | FoothillsPko | DesertRls
  Forest    | MilitaryBase | Spaceport
  OilRig    | CoastDam     | FieldVillage

Run from repo root:
  python3 Tools/_DarkestHour/planet_map/ops_zone_overview.py \\
    --out /cursor/stores/.../media/ops-zone

Each run writes a uniquely named snapshot (never overwrite prior renders in chat):
  ops-zone-full-YYYYMMDD-HHMM[.tag].png
and also refreshes the stable alias ops-zone-full.png (latest only).
"""
from __future__ import annotations

import argparse
import math
import os
import re
import shutil
import sys
from datetime import datetime, timezone

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import terminus_build as tb  # noqa: E402
import sector_common as sc  # noqa: E402
import remaining_sectors_build as rem  # noqa: E402
import military_base_sector_build as mb  # noqa: E402
import spaceport_build as sp  # noqa: E402

CELL = [
    [('OilRig', 'OilRig'), ('CoastDam', 'CoastDam'), ('FieldVillage', 'FieldVillage')],
    [('Forest', 'Forest'), ('MilitaryBase', 'MilitaryBase'), ('Spaceport', 'Spaceport')],
    [('Mountains', 'Mountains'), ('FoothillsPko', 'FoothillsPko'), ('DesertRls', 'DesertRls')],
]

COLORS = {
    tb.SAND: (194, 168, 120), 'FloorDesert': (210, 176, 110), 'FloorLowDesert': (180, 150, 90),
    tb.DIRT: (120, 90, 60), tb.GRASS: (80, 120, 55), 'FloorDirt': (110, 85, 55),
    'RMCFloorAsphalt': (48, 48, 52), 'FloorConcrete': (120, 120, 128),
    'FloorConcreteMono': (110, 110, 118), 'FloorSteel': (100, 110, 120),
    'FloorDark': (40, 42, 48), 'FloorWood': (140, 100, 60), 'FloorSteelMono': (140, 145, 155),
    'FloorPlanetDirt': (100, 75, 50), 'FloorAsteroidSandRed': (160, 110, 80),
    'FloorAsteroidSand': (170, 140, 90), 'Plating': (70, 70, 78), 'FloorWhite': (220, 220, 225),
    'FloorWood': (150, 105, 55), 'Lattice': (90, 90, 95),
}


def render_surface(m, scale=2):
    from PIL import Image
    x0, y0, x1, y1 = tb.X0, tb.Y0, tb.X1, tb.Y1
    img = Image.new('RGB', ((x1 - x0 + 1) * scale, (y1 - y0 + 1) * scale), (16, 14, 12))
    px = img.load()

    def put(x, y, col):
        if not (x0 <= x <= x1 and y0 <= y <= y1):
            return
        bx, by = (x - x0) * scale, (y1 - y) * scale
        for i in range(scale):
            for j in range(scale):
                px[bx + i, by + j] = col

    water = getattr(m, 'water', {})
    for (x, y), t in m.tiles.items():
        put(x, y, COLORS.get(t, (90, 90, 90)))
    DEEP = (28, 55, 105)
    SHALLOW = (95, 165, 185)  # мелководье — distinct from deep
    for (x, y) in water:
        put(x, y, DEEP if water[x, y] else SHALLOW)
    for e in m.ents:
        proto, x, y = e[0], math.floor(e[1]), math.floor(e[2])
        if 'Wall' in proto or proto.startswith('DHWorldEdge') or proto == tb.ROCK:
            put(x, y, (35, 35, 40))
        elif 'Tunnel' in proto or 'Sector' in proto:
            put(x, y, (40, 200, 255))
        elif 'LandingZone' in proto or 'ControlPoint' in proto:
            put(x, y, (255, 50, 50))
        elif 'Ladder' in proto:
            put(x, y, (255, 220, 40))
        elif 'Water' in proto:
            # Keep deep/shallow distinction (do not flatten all water to deep).
            if 'Deep' in proto:
                put(x, y, DEEP)
            elif 'Shallow' in proto or 'Shore' in proto:
                put(x, y, SHALLOW)
            else:
                put(x, y, SHALLOW if water.get((x, y)) is False else DEEP)
    return img


def build_military(known):
    mb.apply_layout()
    tb.X0, tb.X1, tb.Y0, tb.Y1 = -128, 127, -128, 127
    w = mb.SectorWorld(known)
    w.build()
    return w


def build_spaceport(known):
    sp.setup_bounds()
    return sp.build(known)


def build_remaining(name, known):
    sc.setup_bounds(rem.SIZE, rem.SIZE)
    m = rem.BUILDERS[name](known)
    m.build()
    return m


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('--out', required=True, help='Output directory for ops-zone-full*.png + sector-*.png')
    ap.add_argument('--scale', type=int, default=2)
    ap.add_argument('--gap', type=int, default=8, help='Pixel gap between cells')
    ap.add_argument('--tag', default='', help='Optional suffix for unique snapshot (e.g. sp-mb)')
    args = ap.parse_args()

    from PIL import Image, ImageDraw, ImageFont

    known, tiles = tb.known_protos()
    known |= rem.EXTRA_KNOWN
    known |= {
        'DHSectorTunnelStub', 'DHSectorMilitaryBase', 'DHControlPointMilitaryBase',
        'DHWarpPointMilitaryBase', 'SpawnPointAnyJob', 'DHWarpPointSpaceport',
    }
    tb.KNOWN_TILES.update(tiles)

    os.makedirs(args.out, exist_ok=True)
    tiles_img = {}
    for row in CELL:
        for _builder, sid in row:
            if sid == 'MilitaryBase':
                m = build_military(known)
            elif sid == 'Spaceport':
                m = build_spaceport(known)
            else:
                m = build_remaining(sid, known)
            img = render_surface(m, args.scale)
            path = os.path.join(args.out, f'sector-{sid}.png')
            img.save(path)
            print('wrote', path, img.size)
            tiles_img[sid] = img

    gap = args.gap
    sample = next(iter(tiles_img.values()))
    cw, ch = sample.size
    label_h = 28
    full_w = 3 * cw + 2 * gap
    full_h = 3 * (ch + label_h) + 2 * gap
    full = Image.new('RGB', (full_w, full_h), (12, 10, 9))
    draw = ImageDraw.Draw(full)
    try:
        font = ImageFont.load_default()
    except Exception:
        font = None

    for iy, row in enumerate(reversed(CELL)):  # row0 = south drawn at bottom
        for ix, (_b, sid) in enumerate(row):
            x = ix * (cw + gap)
            y = iy * (ch + label_h + gap)
            draw.text((x + 4, y + 4), sid, fill=(230, 220, 200), font=font)
            full.paste(tiles_img[sid], (x, y + label_h))

    # Unique snapshot first (chat/history must not collide on the same path),
    # then refresh stable alias ops-zone-full.png = latest.
    stamp = datetime.now(timezone.utc).strftime('%Y%m%d-%H%M')
    tag = re.sub(r'[^A-Za-z0-9._-]+', '-', (args.tag or '').strip()).strip('-')
    unique_name = f'ops-zone-full-{stamp}' + (f'-{tag}' if tag else '') + '.png'
    out_unique = os.path.join(args.out, unique_name)
    out_latest = os.path.join(args.out, 'ops-zone-full.png')
    full.save(out_unique)
    # Atomic-ish refresh of latest alias
    tmp = out_latest + '.new.png'
    full.save(tmp)
    os.replace(tmp, out_latest)
    print('wrote', out_unique, full.size)
    print('wrote', out_latest, '(latest alias)', full.size)


if __name__ == '__main__':
    main()
