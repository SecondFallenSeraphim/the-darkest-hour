#!/usr/bin/env python3
"""
Shared helpers for Siege planet sector generators (MilitaryBase / Spaceport patterns).

Tunnel mouths are 10 tiles wide on Z0 only. Markers use DHSectorTunnelStub with
MetaData name tunnel:<Sector>:<Neighbor>:<Edge>:10[:approach] for the sector graph.
"""
from __future__ import annotations

import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import terminus_build as tb  # noqa: E402
import terminus3_build as t3  # noqa: E402

ROOT = tb.ROOT
SECTORS_OUT = os.path.join(ROOT, 'Resources/Maps/_DarkestHour/Assault/Sectors')
TUNNEL_W = 10
TUNNEL_DEPTH = 14
ASPHALT = 'RMCFloorAsphalt'
CONCRETE = 'FloorConcrete'


def setup_bounds(w: int, h: int):
    tb.X0, tb.X1 = -w // 2, w // 2 - 1
    tb.Y0, tb.Y1 = -h // 2, h // 2 - 1


def tunnel_comps(neighbor: str, direction: str, width: int = TUNNEL_W):
    return [
        '    - type: DHSectorTunnelStub',
        f'      neighbor: {neighbor}',
        f'      direction: {direction}',
        f'      width: {width}',
    ]


def write_level(lv, path, name, underground):
    """Grid-level writer (MilitaryBase / terminus3 pattern) that keeps MetaData names."""
    tb.TILE_IDS.clear()
    tb.tile_id('Space')
    ch = tb.encode_chunks(lv.tiles)
    L = ['meta:', '  format: 7', '  category: Grid', '  engineVersion: 293.0.1', '  forkId: ""', '  forkVersion: ""',
         '  time: 12/10/2026 12:00:00', '  entityCount: ENTITY_COUNT', 'maps: []', 'grids:', '- 1', 'orphans:', '- 1',
         'nullspace: []', 'tilemap:']
    for tname, idx in sorted(tb.TILE_IDS.items(), key=lambda kv: kv[1]):
        L.append(f'  {idx}: {tname}')
    L += ['entities:', '- proto: ""', '  entities:', '  - uid: 1', '    components:', '    - type: MetaData',
          f'      name: {name}', '    - type: Transform', '      parent: invalid', '    - type: MapGrid',
          '      canSplit: False', '      chunks:']
    for cx, cy, data in ch:
        L += [f'        {cx},{cy}:', f'          ind: {cx},{cy}', f'          tiles: {data}', '          version: 7']
    L += ['    - type: Broadphase', '    - type: Physics', '      bodyStatus: InAir', '      angularDamping: 0.05',
          '      linearDamping: 0.05', '      fixedRotation: False', '      bodyType: Dynamic', '    - type: Fixtures',
          '      fixtures: {}', '    - type: OccluderTree', '    - type: GridPathfinding', '    - type: DecalGrid',
          '      chunkCollection:', '        version: 2', '        nodes: []', '    - type: SpreaderGrid']
    L += tb.roof_data(set(lv.tiles) if underground else getattr(lv, 'roof', set()))
    groups = {}
    for e in tb.rmc_ents(lv.ents):
        proto, x, y, rot = e[:4]
        ename, comps = (e[4], e[5]) if len(e) > 5 else (None, None)
        if float(x).is_integer() and float(y).is_integer() and (int(x), int(y)) in lv.tiles:
            x, y = x + 0.5, y + 0.5
        if (math.floor(x), math.floor(y)) in lv.tiles:
            groups.setdefault(proto, []).append((x, y, rot, ename, comps))
    uid = 2
    for proto in sorted(groups):
        L += [f'- proto: {proto}', '  entities:']
        for x, y, rot, ename, comps in groups[proto]:
            L += [f'  - uid: {uid}', '    components:']
            uid += 1
            if ename:
                L += ['    - type: MetaData', f'      name: {ename}']
            L += ['    - type: Transform', '      parent: 1', f'      pos: {tb.fmt(x)},{tb.fmt(y)}']
            if rot:
                L.append(f'      rot: {rot!r} rad')
            L += comps or []
    L.append('...')
    os.makedirs(os.path.dirname(path) or '.', exist_ok=True)
    open(path, 'w', encoding='utf-8', newline='\n').write('\n'.join(L).replace('ENTITY_COUNT', str(uid - 1)) + '\n')
    print(f'{os.path.relpath(path, ROOT)}: tiles {len(lv.tiles)}, ents {uid - 1}')
    return set(groups), set(tb.TILE_IDS)


class SectorMap(t3.Map3):
    """Base sector map: roads, 10-tile tunnels, edge, optional Z levels."""

    sector_id = 'Sector'
    seed = 20261210

    def __init__(self, known):
        super().__init__(known)
        self.rng = __import__('random').Random(self.seed)
        self.temperate_edge = {y: tb.X0 for y in range(tb.Y0, tb.Y1 + 1)}

    def weather_free_areas(self):
        return []

    def fill_ground(self, tile_fn):
        for x in range(tb.X0 + 1, tb.X1):
            for y in range(tb.Y0 + 1, tb.Y1):
                self.tiles[(x, y)] = tile_fn(x, y)

    def cross_roads(self, hub=(-4, -4, 4, 4)):
        hx0, hy0, hx1, hy1 = hub
        self.rect(tb.X0 + 2, -2, tb.X1 - 2, 2, ASPHALT)
        self.rect(-2, tb.Y0 + 2, 2, tb.Y1 - 2, ASPHALT)
        self.rect(hx0 - 2, hy0 - 2, hx1 + 2, hy1 + 2, CONCRETE)
        self.reserve(tb.X0 + 2, -3, tb.X1 - 2, 3)
        self.reserve(-3, tb.Y0 + 2, 3, tb.Y1 - 2)

    def country_roads(self, hub=(-4, -4, 4, 4), arms=('E', 'W', 'N', 'S'), tile=None):
        """Sparse dirt country roads — not every arm, not always to map edge/center."""
        tile = tile or tb.DIRT
        hx0, hy0, hx1, hy1 = hub
        self.rect(hx0, hy0, hx1, hy1, tile)
        # Offset from true center so mouths aren't always dead-center.
        ox, oy = 6, -10
        if 'E' in arms:
            self.rect(hx1, hy0 + 1 + oy // 4, min(tb.X1 - 18, hx1 + 72), hy1 - 1 + oy // 4, tile)
        if 'W' in arms:
            self.rect(max(tb.X0 + 18, hx0 - 72), hy0 + 1 - oy // 6, hx0, hy1 - 1 - oy // 6, tile)
        if 'N' in arms:
            self.rect(hx0 + 1 + ox // 3, hy1, hx1 - 1 + ox // 3, min(tb.Y1 - 18, hy1 + 64), tile)
        if 'S' in arms:
            self.rect(hx0 + 1 - ox // 4, max(tb.Y0 + 18, hy0 - 64), hx1 - 1 - ox // 4, hy0, tile)
        self.reserve(hx0 - 2, hy0 - 2, hx1 + 2, hy1 + 2)

    def mountain_trails(self, width=2):
        """Short narrow dirt trails only — no full-map highways."""
        half = max(1, width // 2)
        # Local trails around ЗП-1 plateau (offset), plus short spurs E/S.
        self.rect(-10, -6, 16, -4, tb.DIRT)
        self.rect(2, -8, 4, 20, tb.DIRT)
        self.rect(4, 10, 48, 12, tb.DIRT)   # toward Foothills (E)
        self.rect(0, -48, 2, -6, tb.DIRT)   # toward Forest (S)
        self.reserve(-11, -9, 17, 21)

    def tunnel(self, edge, neighbor, center, approach_to=None, approach_tile=None, approach_len=None):
        half = TUNNEL_W // 2
        # Default approach is concrete pad — asphalt only where MilitaryBase / Spaceport explicitly pass it.
        road = approach_tile or CONCRETE
        if edge == 'W':
            x_end = tb.X0 + 1
            x_inner = x_end + TUNNEL_DEPTH
            y0, y1 = center - half, center + half - 1
            self.rect(x_end, y0, x_inner, y1, 'FloorConcreteMono')
            if approach_len is not None:
                ax1 = x_inner + approach_len
            else:
                ax1 = approach_to if approach_to is not None else -4
            self.rect(x_inner, y0, ax1, y1, road)
            for y in (y0 - 1, y1 + 1):
                for x in range(x_end, x_inner + 1):
                    self.ent('WallReinforced', x, y, free=True)
            mouth_x, mouth_y = x_end + 2, center
            sign_x, sign_y = x_inner - 1, center
        elif edge == 'E':
            x_end = tb.X1 - 1
            x_inner = x_end - TUNNEL_DEPTH
            y0, y1 = center - half, center + half - 1
            self.rect(x_inner, y0, x_end, y1, 'FloorConcreteMono')
            if approach_len is not None:
                ax0 = x_inner - approach_len
            else:
                ax0 = approach_to if approach_to is not None else 4
            self.rect(ax0, y0, x_inner, y1, road)
            for y in (y0 - 1, y1 + 1):
                for x in range(x_inner, x_end + 1):
                    self.ent('WallReinforced', x, y, free=True)
            mouth_x, mouth_y = x_end - 2, center
            sign_x, sign_y = x_inner + 1, center
        elif edge == 'N':
            y_end = tb.Y1 - 1
            y_inner = y_end - TUNNEL_DEPTH
            x0, x1 = center - half, center + half - 1
            self.rect(x0, y_inner, x1, y_end, 'FloorConcreteMono')
            if approach_len is not None:
                ay0 = y_inner - approach_len
            else:
                ay0 = approach_to if approach_to is not None else 4
            self.rect(x0, ay0, x1, y_inner, road)
            for x in (x0 - 1, x1 + 1):
                for y in range(y_inner, y_end + 1):
                    self.ent('WallReinforced', x, y, free=True)
            mouth_x, mouth_y = center, y_end - 2
            sign_x, sign_y = center, y_inner + 1
        else:  # S
            y_end = tb.Y0 + 1
            y_inner = y_end + TUNNEL_DEPTH
            x0, x1 = center - half, center + half - 1
            self.rect(x0, y_end, x1, y_inner, 'FloorConcreteMono')
            if approach_len is not None:
                ay1 = y_inner + approach_len
            else:
                ay1 = approach_to if approach_to is not None else -4
            self.rect(x0, y_inner, x1, ay1, road)
            for x in (x0 - 1, x1 + 1):
                for y in range(y_end, y_inner + 1):
                    self.ent('WallReinforced', x, y, free=True)
            mouth_x, mouth_y = center, y_end + 2
            sign_x, sign_y = center, y_inner - 1

        def place(x, y, approach=False):
            label = f'tunnel:{self.sector_id}:{neighbor}:{edge}:{TUNNEL_W}' + (':approach' if approach else '')
            self.ent('DHSectorTunnelStub', x, y, name=label,
                     comps=tunnel_comps(neighbor, edge), free=True)

        place(mouth_x, mouth_y)
        place(sign_x, sign_y, approach=True)
        self.ent('SignDanger', sign_x, sign_y + (1 if edge in ('W', 'E') else 0), free=True)

    def tunnels(self, specs, approach_tile=None, approach_len=None):
        for edge, neighbor, center in specs:
            self.tunnel(edge, neighbor, center, approach_tile=approach_tile, approach_len=approach_len)

    def edge(self):
        for x in range(tb.X0, tb.X1 + 1):
            for y in (tb.Y0, tb.Y1):
                self.ents.append((tb.EDGE, x + 0.5, y + 0.5, 0.0, None, None))
        for y in range(tb.Y0 + 1, tb.Y1):
            for x in (tb.X0, tb.X1):
                self.ents.append((tb.EDGE, x + 0.5, y + 0.5, 0.0, None, None))

    def place_water(self):
        if not self.water:
            return
        tb.World.place_water(self)
