#!/usr/bin/env python3
"""
DarkestHour: Siege sector «Military Base» (Republic home).

Large garrison base with approach roads, 10-tile tunnel connector stubs, Z levels
(surface / bunker −1 / sample vault −2 / towers +1), and Assault spawn points.

Reuses World helpers from terminus_build.py (Assault map patterns).

Run from repo root:
  python3 Tools/_DarkestHour/planet_map/military_base_sector_build.py
  python3 Tools/_DarkestHour/planet_map/military_base_sector_build.py --preview out.png
"""
from __future__ import annotations

import argparse
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import terminus_build as tb  # noqa: E402

ROOT = tb.ROOT
OUT = os.path.join(ROOT, 'Resources/Maps/_DarkestHour/Assault/Sectors/MilitaryBase')

# Chunk-aligned 256×256 sector (author: large base sector, not empty void).
tb.X0, tb.X1, tb.Y0, tb.Y1 = -128, 127, -128, 127

SAND = tb.SAND
DIRT = tb.DIRT
GRASS = tb.GRASS
ASPHALT = 'RMCFloorAsphalt'
CONCRETE = 'FloorConcrete'
TUNNEL_W = 10  # tile-wide connector stubs (planet-sectors proposals)

# HARD silhouette shift: compound deep SW; large N hospital apron (FloorWhite);
# hangars SE; asphalt only N/E spines.
BASE = (-72, -48, 8, 8)
CARGO = (-70, -46, -48, -28)
HANGARS = (-40, -46, -8, -28)
POWER = (-4, -46, 6, -32)
KOMEND = (-70, -20, -48, 0)
ARSENAL = (-40, -20, -16, 0)
BLOCKHOUSE = (-10, -20, 4, -4)
BUNKER = (-72, -47, 8, 7)
BASE_ROAD_X = (-36, -32)   # N spine only (→ Foothills)
BASE_ROAD_Y = (-28, -24)   # E spine only (→ Spaceport)
BUNKER_CORRIDOR = (-24, -16)

# Road/tunnel policy (ZERO exceptions): ONLY N→Foothills, E→Spaceport, E→DesertRls.
# NO south spur (Coast). NO west spur (Forest).
TUNNELS = [
    ('N', 'FoothillsPko', -34, tb.Y1 - 1),
    ('E', 'Spaceport', tb.X1 - 1, -26),
    ('E', 'DesertRls', tb.X1 - 1, 56),
]


def apply_layout():
    tb.BASE = BASE
    tb.CARGO = CARGO
    tb.HANGARS = HANGARS
    tb.POWER = POWER
    tb.KOMEND = KOMEND
    tb.ARSENAL = ARSENAL
    tb.BLOCKHOUSE = BLOCKHOUSE
    tb.BUNKER = BUNKER
    tb.BASE_ROAD_X = BASE_ROAD_X
    tb.BASE_ROAD_Y = BASE_ROAD_Y
    tb.BUNKER_CORRIDOR = BUNKER_CORRIDOR


class Level:
    def __init__(self):
        self.tiles = {}
        self.ents = []
        self.roof = set()


def write_level(lv, path, name, underground):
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
    L += tb.roof_data(set(lv.tiles) if underground else lv.roof)
    groups = {}
    for e in tb.rmc_ents(lv.ents):
        proto, x, y, rot = e[:4]
        ename, comps = (e[4], e[5]) if len(e) > 5 else (None, None)
        # Accept tile ints (towers) or already-centered floats (bunker).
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
    os.makedirs(os.path.dirname(path), exist_ok=True)
    open(path, 'w', encoding='utf-8', newline='\n').write('\n'.join(L).replace('ENTITY_COUNT', str(uid - 1)) + '\n')
    print(f'{os.path.relpath(path, ROOT)}: tiles {len(lv.tiles)}, ents {uid - 1}')
    return set(groups), set(tb.TILE_IDS)


def tunnel_comps(neighbor, direction):
    return [
        '    - type: DHSectorTunnelStub',
        f'      neighbor: {neighbor}',
        f'      direction: {direction}',
        f'      width: {TUNNEL_W}',
    ]


class SectorWorld(tb.World):
    def __init__(self, known):
        super().__init__(known)
        self.levels = {-2: Level(), -1: Level(), 1: Level()}
        self.rng = random.Random(20261231)  # bump: overview-visible terrain + SE pool

    def terrain(self):
        """Solid ground — diagonal dirt bands (overview-distinct from old isotropic fbm)."""
        for x in range(tb.X0, tb.X1 + 1):
            for y in range(tb.Y0, tb.Y1 + 1):
                n = tb.fbm(x, y, 3)
                # NW–SE dirt stripes so MB cell reads differently at overview scale
                if (x + y + 40) % 37 < 7:
                    self.tiles[(x, y)] = DIRT
                elif n > 0.58:
                    self.tiles[(x, y)] = 'FloorDesert'
                elif n < 0.22:
                    self.tiles[(x, y)] = 'FloorLowDesert'
                else:
                    self.tiles[(x, y)] = SAND
                self.temperate_edge[y] = tb.X0
        # Rock ridge along EAST edge (was NE hills) — silhouette change toward Spaceport
        for x in range(tb.X1 - 22, tb.X1 - 2):
            for y in range(tb.Y0 + 10, tb.Y1 - 10):
                if tb.fbm(x, y, 19) > 0.5 and (x, y) not in self.occ:
                    self.ent('WallRockSand' if 'WallRockSand' in self.known else 'AsteroidRock', x, y)

    def approach_roads(self):
        # ONLY N→Foothills + E→Spaceport + NE→Desert. Never S or W asphalt.
        rx0, rx1 = BASE_ROAD_X
        ry0, ry1 = BASE_ROAD_Y
        self.rect(rx0, BASE[3], rx1, tb.Y1 - 16, ASPHALT)            # north → Foothills
        self.rect(BASE[2], ry0, tb.X1 - 16, ry1, ASPHALT)             # east → Spaceport
        self.rect(BASE[2] - 2, 52, tb.X1 - 16, 60, ASPHALT)           # NE → Desert only
        # Large motor-pool / hospital apron N of compound (overview: FloorWhite mass)
        self.rect(BASE[0] + 4, BASE[3] + 6, BASE[2] + 50, BASE[3] + 40, CONCRETE)
        self.rect(BASE[0] + 8, BASE[3] + 10, BASE[2] + 46, BASE[3] + 36, 'FloorWhite')
        # SE vehicle park — dark chevron apron (overview-visible new mass SE of compound)
        self.rect(BASE[2] + 4, BASE[1] - 8, BASE[2] + 70, BASE[3] - 4, CONCRETE)
        self.rect(BASE[2] + 8, BASE[1] - 4, BASE[2] + 66, BASE[3] - 8, 'FloorDark')
        for i in range(0, 56, 8):
            self.rect(BASE[2] + 10 + i, BASE[1], BASE[2] + 14 + i, BASE[3] - 10, 'FloorSteelMono')
        self.reserve(rx0 - 2, BASE[3], rx1 + 2, tb.Y1 - 16)
        self.reserve(BASE[2], ry0 - 2, tb.X1 - 16, 60)

    def strip_forbidden_asphalt(self):
        """Hard kill: no asphalt south of south wall or west of west wall (Coast/Forest)."""
        bx0, by0, bx1, by1 = BASE
        for (x, y), t in list(self.tiles.items()):
            if t != ASPHALT:
                continue
            if y < by0 or x < bx0:
                # LZ dirt pad south of gate; sand elsewhere
                if by0 - 36 <= y < by0 and bx0 - 4 <= x <= bx1 + 4:
                    self.tiles[(x, y)] = DIRT
                else:
                    self.tiles[(x, y)] = SAND

    def tunnel_stub(self, direction, neighbor, cx, cy):
        """10-tile-wide stub corridor into the map edge with connector markers."""
        half = TUNNEL_W // 2
        wall = 'WallReinforced'
        floor = 'FloorSteel'
        if direction == 'S':
            x0, x1 = cx - half, cx - half + TUNNEL_W - 1
            y0, y1 = tb.Y0 + 1, tb.Y0 + 14
            road_to = (BASE_ROAD_X[0], BASE[1])
            self.rect(x0, y0, x1, y1, floor)
            for x in (x0 - 1, x1 + 1):
                for y in range(y0, y1 + 1):
                    self.ent(wall, x, y, free=True)
            self.rect(BASE_ROAD_X[0], y1, BASE_ROAD_X[1], BASE[1], ASPHALT)
            mx, my = (x0 + x1) // 2, y0 + 2
        elif direction == 'N':
            x0, x1 = cx - half, cx - half + TUNNEL_W - 1
            y0, y1 = tb.Y1 - 14, tb.Y1 - 1
            self.rect(x0, y0, x1, y1, floor)
            for x in (x0 - 1, x1 + 1):
                for y in range(y0, y1 + 1):
                    self.ent(wall, x, y, free=True)
            self.rect(BASE_ROAD_X[0], BASE[3], BASE_ROAD_X[1], y0, ASPHALT)
            mx, my = (x0 + x1) // 2, y1 - 2
        elif direction == 'W':
            y0, y1 = cy - half, cy - half + TUNNEL_W - 1
            x0, x1 = tb.X0 + 1, tb.X0 + 14
            self.rect(x0, y0, x1, y1, floor)
            for y in (y0 - 1, y1 + 1):
                for x in range(x0, x1 + 1):
                    self.ent(wall, x, y, free=True)
            self.rect(x1, BASE_ROAD_Y[0], BASE[0], BASE_ROAD_Y[1], ASPHALT)
            mx, my = x0 + 2, (y0 + y1) // 2
        else:  # E
            y0, y1 = cy - half, cy - half + TUNNEL_W - 1
            x0, x1 = tb.X1 - 14, tb.X1 - 1
            self.rect(x0, y0, x1, y1, floor)
            for y in (y0 - 1, y1 + 1):
                for x in range(x0, x1 + 1):
                    self.ent(wall, x, y, free=True)
            # Short asphalt to this mouth only (not full E–W highway)
            self.rect(BASE[2], y0, x0, y1, ASPHALT)
            mx, my = x1 - 2, (y0 + y1) // 2
        self.reserve(x0 - 2, y0 - 2, x1 + 2, y1 + 2)
        # Pairable stub + approach (same Neighbor/Direction as Desert/Foothills/Spaceport).
        # Approach sits inward so LinkTunnelPairs prefers the edge mouth when both exist.
        if direction == 'N':
            ax, ay = mx, y0 + 2
        elif direction == 'S':
            ax, ay = mx, y1 - 2
        elif direction == 'W':
            ax, ay = x1 - 2, my
        else:
            ax, ay = x0 + 2, my

        def place_stub(x, y, approach=False):
            label = f'tunnel:MilitaryBase:{neighbor}:{direction}:{TUNNEL_W}' + (
                ':approach' if approach else '')
            self.ent('DHSectorTunnelStub', x, y, name=label,
                     comps=tunnel_comps(neighbor, direction), free=True)

        place_stub(mx, my)
        place_stub(ax, ay, approach=True)
        # Signage / sandbags at the mouth toward the base
        if direction in ('S', 'N'):
            for x in range(x0, x1 + 1):
                if x % 2 == 0:
                    self.ent('DHSandbagBarricade', x, y1 if direction == 'S' else y0, free=True)
        else:
            for y in range(y0, y1 + 1):
                if y % 2 == 0:
                    self.ent('DHSandbagBarricade', x1 if direction == 'W' else x0, y, free=True)

    def expand_north_yard(self):
        """Hybrisa barracks + medical wing with real RuCM bunk/seat interiors."""
        X0, Y0, X1, Y1 = BASE
        outer_x1 = X1 + 48
        ny0 = Y1 + 4
        wall = 'RMCWallHybrisaOffice' if 'RMCWallHybrisaOffice' in self.known else 'WallSolid'
        med_wall = 'RMCWallHybrisaMedical' if 'RMCWallHybrisaMedical' in self.known else 'WallSolid'
        self.rect(X0 + 2, Y1 + 1, outer_x1 - 2, ny0 + 28, CONCRETE, reserve=False)
        self.rect(X0 + 4, ny0, outer_x1 - 4, ny0 + 26, 'FloorWhite')
        for i, bx in enumerate(range(X0 + 6, X0 + 90, 24)):
            if bx + 20 > outer_x1 - 4:
                break
            self.building(bx, ny0 + 2, bx + 20, ny0 + 16, wall, 'FloorWood',
                          doors=[(bx + 10, ny0 + 2, 'DHAirlockRepublic')],
                          windows=[(bx + 4, ny0 + 16), (bx + 16, ny0 + 16)])
            for x in range(bx + 2, bx + 19, 3):
                bed = 'RMCBedBunk' if 'RMCBedBunk' in self.known else 'Bed'
                self.ent(bed, x, ny0 + 14)
                self.ent(bed, x, ny0 + 11)
                if 'CMChair' in self.known:
                    self.ent('CMChair', x, ny0 + 8)
                if i == 0:
                    self.spawns('DHSpawnPointRepublicInfantry', [(x, ny0 + 12)])
            if 'RMCWaterCooler' in self.known:
                self.ent('RMCWaterCooler', bx + 3, ny0 + 4)
        hx0 = X1 + 6
        self.building(hx0, ny0 + 2, hx0 + 34, ny0 + 24, med_wall, 'FloorWhite',
                      doors=[(hx0 + 17, ny0 + 2, 'AirlockGlass')],
                      windows=[(hx0 + 8, ny0 + 24), (hx0 + 17, ny0 + 24), (hx0 + 26, ny0 + 24)])
        for x in range(hx0 + 3, hx0 + 32, 3):
            bed = 'RMCBedPsych' if 'RMCBedPsych' in self.known else (
                'RMCMedicalBed' if 'RMCMedicalBed' in self.known else 'MedicalBed')
            self.ent(bed, x, ny0 + 20)
            if 'CMChair' in self.known:
                self.ent('CMChair', x, ny0 + 16)
        self.ent('CrateMedicalSupplies', hx0 + 2, ny0 + 4)
        if 'RMCMachinePropBig1' in self.known:
            self.ent('RMCMachinePropBig1', hx0 + 28, ny0 + 6)
        self.spawns('DHSpawnPointRepublicMedic', [(hx0 + 4, ny0 + 5), (hx0 + 6, ny0 + 5),
                                                  (hx0 + 8, ny0 + 5), (hx0 + 10, ny0 + 5)])
        gate_s = {(x, Y0) for x in range(BASE_ROAD_X[0], BASE_ROAD_X[1] + 1)}
        gate_e = {(outer_x1, y) for y in range(BASE_ROAD_Y[0], BASE_ROAD_Y[1] + 1)}
        gate_n = {(x, ny0 + 28) for x in range(BASE_ROAD_X[0], BASE_ROAD_X[1] + 1)}
        for x in range(X0, outer_x1 + 1):
            for y in (Y0, ny0 + 28):
                if (x, y) not in gate_s | gate_n:
                    self.ent('WallReinforced', x, y, free=True)
        for y in range(Y0 + 1, ny0 + 28):
            for x in (X0, outer_x1):
                if (x, y) not in gate_e:
                    self.ent('WallReinforced', x, y, free=True)
        for x, y in ((X0 + 1, Y0 + 1), (outer_x1 - 3, Y0 + 1), (X0 + 1, ny0 + 24), (outer_x1 - 3, ny0 + 24)):
            self.tower(x, y)
        self.reserve(X0 - 3, Y0 - 8, outer_x1 + 6, ny0 + 30)

    def furnish_compound_rmc(self):
        """Pack RuCM furniture into classic compound rooms (hangars/cargo/komend/arsenal)."""
        kits = {
            HANGARS: ['RMCMachinePropBig1', 'RMCMachinePropBig2', 'RMCBarrelBlack', 'RMCBarrelYellow',
                      'RMCRackBrown', 'RMCPropFactoryConveyer'],
            CARGO: ['RMCBarrelBlack', 'RMCBarrelBrown', 'RMCRackBrown', 'CrateGenericSteel',
                    'RMCMachinePropBig3'],
            KOMEND: ['CMChair', 'CMChairComfy', 'RMCSofa', 'RMCWaterCooler', 'RMCPlanter', 'ChairOfficeDark'],
            ARSENAL: ['RMCRackBrown', 'RMCBarrelBlack', 'CrateGenericSteel', 'RMCMachinePropBig4'],
            BLOCKHOUSE: ['RMCBedBunk', 'CMChair', 'RMCWaterCooler', 'RMCBedBunkBlue', 'RMCStool'],
        }
        for (x0, y0, x1, y1), kit in kits.items():
            have = [p for p in kit if p in self.known]
            if have:
                self.scatter(have, x0 + 2, y0 + 2, x1 - 2, y1 - 2,
                             max(8, (x1 - x0) * (y1 - y0) // 14))

    def sector_markers(self):
        bx0, by0, bx1, by1 = BASE
        cx, cy = (bx0 + bx1) // 2, (by0 + by1) // 2
        self.ent('DHSectorMilitaryBase', cx, cy - 8, free=True)
        self.ent('DHControlPointMilitaryBase', cx, by0 - 10, free=True)
        self.ent('DHFlagRepublicPlanted', cx + 1, by0 - 10, free=True)
        # LZ south of the compound on the approach road
        self.lz(BASE_ROAD_X[0] + 8, by0 - 28, 'LZ Military Base', clear=10)
        self.lz(BASE_ROAD_X[0] - 20, by0 - 28, 'LZ Motor Pool', clear=8)
        self.ent('DHWarpPointMilitaryBase', (BLOCKHOUSE[0] + BLOCKHOUSE[2]) // 2, BLOCKHOUSE[1] - 2, free=True)
        # Fallback latejoin near blockhouse if bunker missing some
        self.spawns('SpawnPointLatejoin', [(BLOCKHOUSE[0] + 3, BLOCKHOUSE[1] + 2),
                                          (BLOCKHOUSE[2] - 3, BLOCKHOUSE[1] + 2)])
        self.spawns('SpawnPointAnyJob', [(KOMEND[0] + 4, KOMEND[1] + 4), (KOMEND[0] + 5, KOMEND[1] + 4)])
        # Republic reinforcement trucks (map-edge asphalt approaches).
        east_rot = -math.pi / 2
        self.ent('DHReinforcementEntryRepublicEast', 120, 55, rot=east_rot, free=True)
        self.ent('DHReinforcementEntryRepublicEast', 120, -26, rot=east_rot, free=True)
        self.ent('DHReinforcementEntryRepublicNorth', -34, 118, rot=0.0, free=True)

    def move_sample_to_m2(self):
        b = self.bunker
        sample = [e for e in b.ents if e[0] == 'DHExperimentalSample']
        b.ents = [e for e in b.ents if e[0] != 'DHExperimentalSample']
        self.levels[-1].tiles.update(b.tiles)
        self.levels[-1].ents.extend(b.ents)
        self.levels[-1].roof.update(getattr(b, 'roof', set()) or set(b.tiles))
        if not sample:
            return
        sx, sy = math.floor(sample[0][1]), math.floor(sample[0][2])
        lv = self.levels[-2]
        vx0, vy0, vx1, vy1 = sx - 7, sy - 10, sx + 7, sy + 2
        for x in range(vx0, vx1 + 1):
            for y in range(vy0 - 8, vy1 + 1):
                lv.tiles[(x, y)] = 'FloorDark' if y >= vy0 else 'FloorSteel'
                lv.roof.add((x, y))
        for x in range(vx0, vx1 + 1):
            for y in (vy0 - 8, vy1, vy0):
                lv.ents.append(('WallReinforced', x + 0.5, y + 0.5, 0.0, None, None))
        for y in range(vy0 - 8, vy1 + 1):
            for x in (vx0, vx1):
                lv.ents.append(('WallReinforced', x + 0.5, y + 0.5, 0.0, None, None))
        lv.ents.append(('DHAirlockRepublicCommandLocked', sx + 0.5, vy0 + 0.5, 0.0, None, None))
        lv.ents.append(('DHExperimentalSample', sx + 0.5, sy - 4 + 0.5, 0.0, None, None))
        # Ladder pair −2 ↔ −1
        for proto, x, y in (('DHZLadder', sx - 3, vy0 - 4),):
            lv.ents.append((proto, x + 0.5, y + 0.5, 0.0, None, None))
            self.levels[-1].tiles.setdefault((x, y), 'FloorDark')
            self.levels[-1].ents.append((proto, x + 0.5, y + 0.5, 0.0, None, None))
        for x, y in ((vx0 + 2, sy - 2), (vx1 - 2, sy - 2)):
            lv.ents.append(('DHSandbagBarricade', x + 0.5, y + 0.5, 0.0, None, None))

    def copy_towers_to_p1(self):
        """World.tower already wrote to self.p1; copy into levels[1]."""
        self.levels[1].tiles.update(self.p1.tiles)
        self.levels[1].roof.update(self.p1.roof)
        fixed = []
        for e in self.p1.ents:
            proto = e[0]
            x, y = e[1], e[2]
            rot = e[3] if len(e) > 3 else 0.0
            fixed.append((proto, x, y, rot, None, None))
        self.levels[1].ents = fixed

    def scrub(self):
        desert = [p for p in ('FloraCactus1', 'FloraCactus2', 'FloraRockSolid1', 'FloraRockSolid2',
                              'FloraRockSolid3') if p in self.known]
        for _ in range(220):
            x = self.rng.randint(tb.X0 + 3, tb.X1 - 3)
            y = self.rng.randint(tb.Y0 + 3, tb.Y1 - 3)
            if (x, y) in self.res or (x, y) in self.occ:
                continue
            if desert and self.rng.random() < 0.4:
                self.ent(self.rng.choice(desert), x, y)
            elif self.rng.random() < 0.5:
                self.decal(self.rng.choice(['Rock01', 'Rock02', 'Rock04', 'RMCDecalRock3']), x, y)

    def build(self):
        apply_layout()
        self.terrain()
        self.approach_roads()
        for direction, neighbor, cx, cy in TUNNELS:
            self.tunnel_stub(direction, neighbor, cx, cy)
        self.base()  # compound + bunker + spawns
        self.expand_north_yard()
        self.furnish_compound_rmc()
        self.sector_markers()
        self.strip_forbidden_asphalt()  # ZERO S/W asphalt after all draws
        self.scrub()
        self.edge()
        self.move_sample_to_m2()
        self.copy_towers_to_p1()


def preview(w, path, scale=2):
    try:
        from PIL import Image
    except ImportError:
        print('preview skipped: Pillow (PIL) not installed')
        return
    x0, y0, x1, y1 = tb.X0, tb.Y0, tb.X1, tb.Y1
    img = Image.new('RGB', ((x1 - x0 + 1) * scale, (y1 - y0 + 1) * scale), (18, 16, 14))
    px = img.load()
    colors = {
        SAND: (194, 168, 120), 'FloorDesert': (210, 176, 110), DIRT: (120, 90, 60),
        ASPHALT: (55, 55, 58), CONCRETE: (140, 140, 145), 'FloorSteel': (90, 100, 110),
        'FloorReinforced': (70, 80, 90), 'FloorDark': (40, 42, 48), 'FloorWhite': (220, 220, 225),
    }

    def put(x, y, col):
        if not (x0 <= x <= x1 and y0 <= y <= y1):
            return
        bx, by = (x - x0) * scale, (y1 - y) * scale
        for i in range(scale):
            for j in range(scale):
                px[bx + i, by + j] = col

    for (x, y), t in w.tiles.items():
        put(x, y, colors.get(t, (100, 100, 105)))
    for e in w.ents:
        proto, x, y = e[0], math.floor(e[1]), math.floor(e[2])
        if 'Wall' in proto or proto.startswith('DHWorldEdge'):
            put(x, y, (35, 35, 40))
        elif 'Tunnel' in proto or 'Sector' in proto:
            put(x, y, (40, 200, 255))
        elif 'Spawn' in proto:
            put(x, y, (40, 220, 80))
        elif 'ControlPoint' in proto or 'LandingZone' in proto:
            put(x, y, (255, 50, 50))
        elif 'Airlock' in proto:
            put(x, y, (60, 200, 90))
    img.save(path)
    print('preview:', path, img.size)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('--preview', help='PNG overview of surface')
    ap.add_argument('--check', action='store_true', help='build in memory only (no write)')
    args = ap.parse_args()

    known, tiles = tb.known_protos()
    tb.KNOWN_TILES.update(tiles)
    # Ensure new sector entities are accepted even before YAML is scanned twice
    known |= {
        'DHSectorTunnelStub', 'DHSectorMilitaryBase', 'DHControlPointMilitaryBase',
        'DHWarpPointMilitaryBase', 'SpawnPointAnyJob',
        'DHReinforcementEntryRepublicEast', 'DHReinforcementEntryRepublicNorth',
        'RMCWallHybrisaOffice', 'RMCWallHybrisaMedical', 'RMCBedBunk', 'RMCBedBunkBlue',
        'RMCBedPsych', 'CMChair', 'CMChairComfy', 'RMCSofa', 'RMCWaterCooler', 'RMCPlanter',
        'RMCStool', 'RMCRackBrown', 'RMCBarrelBlack', 'RMCBarrelYellow', 'RMCBarrelBrown',
        'RMCMachinePropBig1', 'RMCMachinePropBig2', 'RMCMachinePropBig3', 'RMCMachinePropBig4',
        'RMCPropFactoryConveyer',
    }

    w = SectorWorld(known)
    w.build()
    if w.missing:
        print('MISSING PROTOS (skipped):', sorted(w.missing))

    if args.preview:
        preview(w, args.preview)

    if args.check:
        print(f'OK check: tiles={len(w.tiles)} ents={len(w.ents)} bunker={len(w.levels[-1].tiles)} '
              f'vault={len(w.levels[-2].tiles)} p1={len(w.levels[1].tiles)}')
        return

    os.makedirs(OUT, exist_ok=True)
    surface = os.path.join(OUT, 'military_base.yml')
    protos, used = tb.write_surface(w, surface, station_id='MilitaryBase', fill=SAND,
                                    ambient_light='#D8B059FF')
    for z, (fname, title) in ((-2, ('military_base_m2.yml', 'Military Base −2')),
                              (-1, ('military_base_m1.yml', 'Military Base −1')),
                              (1, ('military_base_p1.yml', 'Military Base +1'))):
        pz, tz = write_level(w.levels[z], os.path.join(OUT, fname), title, z < 0)
        protos |= pz
        used |= tz

    bad = sorted(p for p in protos if p not in known)
    badt = sorted(t for t in used if t not in tiles and t != 'Space')
    if bad or badt:
        print('ERRORS: protos', bad, 'tiles', badt)
        sys.exit(1)
    print('Military Base sector written to', os.path.relpath(OUT, ROOT))


if __name__ == '__main__':
    main()
