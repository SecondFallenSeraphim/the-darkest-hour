#!/usr/bin/env python3
"""
DarkestHour: remaining Siege planet sectors (playable stubs / solid generators).

Sectors: CoastDam, OilRig (ЗП-2), Forest, FieldVillage, DesertRls, FoothillsPko, Mountains (ЗП-1).
Patterns mirror MilitaryBase / Spaceport (terminus_build / terminus3 write helpers).

Run from repo root:
  python3 Tools/_DarkestHour/planet_map/remaining_sectors_build.py
  python3 Tools/_DarkestHour/planet_map/remaining_sectors_build.py --only Mountains
  python3 Tools/_DarkestHour/planet_map/remaining_sectors_build.py --preview /tmp/sectors
"""
from __future__ import annotations

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import terminus_build as tb  # noqa: E402
import terminus3_build as t3  # noqa: E402
import sector_common as sc  # noqa: E402

OUT = sc.SECTORS_OUT
SIZE = 256  # chunk-aligned 256×256 (ops-zone rebuild)
CONCRETE = sc.CONCRETE
ASPHALT = sc.ASPHALT

# Neighbor graph (pairs with MilitaryBase / Spaceport handoffs where known).
# MilitaryBase: S Spaceport, W Forest, E DesertRls, N FoothillsPko
# Spaceport: W Field(=FieldVillage), N Desert, E Mountains
GRAPH = {
    'CoastDam': [('E', 'Forest', 0), ('N', 'OilRig', 8), ('S', 'FieldVillage', -8)],
    'OilRig': [('S', 'CoastDam', 8), ('N', 'FieldVillage', 0), ('W', 'Forest', -4)],
    'Forest': [('E', 'MilitaryBase', 0), ('W', 'CoastDam', 0), ('S', 'FieldVillage', 8),
               ('N', 'FoothillsPko', -8)],
    'FieldVillage': [('E', 'Spaceport', 0), ('N', 'Forest', 8), ('S', 'OilRig', 0),
                     ('W', 'CoastDam', -8)],
    # DesertRls sits east of MilitaryBase; FoothillsPko north — they meet on the E/W axis.
    'DesertRls': [('W', 'MilitaryBase', 0), ('S', 'Spaceport', 8), ('E', 'Mountains', 0),
                  ('N', 'FoothillsPko', -8)],
    'FoothillsPko': [('S', 'MilitaryBase', 0), ('E', 'DesertRls', 0), ('W', 'Forest', -8),
                     ('N', 'Mountains', 8)],
    'Mountains': [('W', 'Spaceport', -8), ('S', 'DesertRls', 0), ('N', 'FoothillsPko', 0)],
}

EXTRA_KNOWN = {
    'DHSectorTunnelStub', 'DHSectorTunnelConnector',
    'DHWarpPointCoastDam', 'DHWarpPointOilRig', 'DHWarpPointForest',
    'DHWarpPointFieldVillage', 'DHWarpPointDesertRls', 'DHWarpPointFoothillsPko',
    'DHWarpPointMountains',
    'DHSectorCoastDam', 'DHSectorOilRig', 'DHSectorForest', 'DHSectorFieldVillage',
    'DHSectorDesertRls', 'DHSectorFoothillsPko', 'DHSectorMountains',
    'DHControlPointForest', 'DHControlPointMountains', 'DHControlPointOilRig',
}


class BaseSector(sc.SectorMap):
    folder: str = ''
    surface_name: str = 'surface.yml'
    levels_meta: dict = {}  # z -> (filename, title)
    fill_tile = tb.SAND
    ambient = '#D8B059FF'

    def out_dir(self):
        return os.path.join(OUT, self.folder)

    def markers_common(self, warp_proto, sector_marker, cx=0, cy=0):
        self.ent(sector_marker, cx, cy, free=True)
        self.ent(warp_proto, cx, cy + 6, free=True)

    def scrub_desert(self, n=420):
        flora = [p for p in ('RMCGrassDesert', 'RMCCacti1', 'RMCCactus', 'RMCTreeJoshua',
                             'RMCBoulderLarge', 'FloraRockSolid1') if p in self.known]
        for _ in range(n):
            x = self.rng.randint(tb.X0 + 4, tb.X1 - 4)
            y = self.rng.randint(tb.Y0 + 4, tb.Y1 - 4)
            if (x, y) in self.res or (x, y) in self.occ or (x, y) in self.water:
                continue
            if flora and self.rng.random() < 0.45:
                self.ent(self.rng.choice(flora), x, y)
            else:
                self.decal(self.rng.choice(['Rock01', 'Rock02', 'Rock04', 'DirtMedium']), x, y)

    def scrub_forest(self, n=980):
        trees = [p for p in ('FloraTreeConifer', 'FloraTree', 'FloraTreeStumpConifer',
                             'RMCBoulderLarge') if p in self.known]
        for _ in range(n):
            x = self.rng.randint(tb.X0 + 3, tb.X1 - 3)
            y = self.rng.randint(tb.Y0 + 3, tb.Y1 - 3)
            if (x, y) in self.res or (x, y) in self.occ:
                continue
            if trees and self.rng.random() < 0.7:
                self.ent(self.rng.choice(trees), x, y)
            elif self.rng.random() < 0.4:
                self.decal('DirtLight', x, y)

    def house_roofs(self, houses, z1=1, z2=None):
        """Walkable roof decks above village/outpost buildings (roofs always present)."""
        for hx0, hy0, hx1, hy1 in houses:
            self.lv_rect(z1, hx0, hy0, hx1, hy1, 'FloorWood')
            for x in range(hx0, hx1 + 1):
                for y in (hy0, hy1):
                    self.lv_ent(z1, 'Railing', x, y)
            for y in range(hy0 + 1, hy1):
                for x in (hx0, hx1):
                    self.lv_ent(z1, 'Railing', x, y)
            # surface ladder up to roof
            lx, ly = (hx0 + hx1) // 2, hy0 + 1
            self.ladder(lx, ly, 0, z1)
        if z2 is None:
            return
        # One taller structure gets a second roof deck
        hx0, hy0, hx1, hy1 = houses[0]
        self.lv_rect(z2, hx0 + 1, hy0 + 1, hx1 - 1, hy1 - 1, 'FloorWood')
        for x in range(hx0 + 1, hx1):
            for y in (hy0 + 1, hy1 - 1):
                self.lv_ent(z2, 'Railing', x, y)
        self.ladder((hx0 + hx1) // 2, hy0 + 2, z1, z2)


# --------------------------------------------------------------------------- CoastDam
class CoastDam(BaseSector):
    sector_id = 'CoastDam'
    folder = 'CoastDam'
    surface_name = 'coast_dam.yml'
    seed = 202612101

    def ground(self):
        # West/south coast water, east land, dam across river mouth.
        shore = -20

        def tile(x, y):
            if x < shore - 8 or (x < shore and y < 10 and tb.noise(x, y, 12, 3) > 0.35):
                return None  # water later
            n = tb.noise(x, y, 16, 9)
            if n > 0.7:
                return 'FloorDirt'
            if n < 0.2:
                return tb.DIRT
            return tb.GRASS if x > shore + 10 else 'FloorDirt'

        for x in range(tb.X0 + 1, tb.X1):
            for y in range(tb.Y0 + 1, tb.Y1):
                t = tile(x, y)
                if t is None:
                    self.water[(x, y)] = x < shore - 18 or y < -40
                    self.tiles[(x, y)] = tb.DIRT  # under water placeholder until place_water
                else:
                    self.tiles[(x, y)] = t
        # temperate west of inland
        for y in range(tb.Y0, tb.Y1 + 1):
            self.temperate_edge[y] = shore + 4

    def dam(self):
        x0, y0, x1, y1 = -36, -6, 24, 8
        self.dry(x0, y0, x1, y1)
        self.rect(x0, y0, x1, y1, CONCRETE)
        self.rect(x0, y0 + 5, x1, y1, ASPHALT)
        for x in range(x0, x1 + 1):
            self.ent('Railing', x, y1, tb.R180)
            if x % 11 not in (4, 5, 6):
                self.ent('Railing', x, y0)
            if x % 4 < 2:
                self.decal('WarnLineGreyscaleN', x, y0 + 6, '#C8C8C8A0')
        for x in range(x0 + 6, x1 - 4, 10):
            self.ent('RMCPropTurbine', x, y0 + 2, foot=[(x, y0 + 1), (x, y0 + 2), (x, y0 + 3)])
        bx = x0 + 2
        self.building(bx, y0 + 1, bx + 8, y0 + 5, 'WallReinforced', 'FloorSteel',
                      doors=[(bx + 4, y0 + 5, 'AirlockEngineeringGlass')],
                      windows=[(bx + 2, y0 + 1), (bx + 6, y0 + 1)], window='ReinforcedWindow')
        self.grid('ComputerPowerMonitoring', bx + 2, y0 + 4)
        self.ent('ChairOfficeDark', bx + 2, y0 + 3)
        self.ent('DHControlPointDam', (x0 + x1) // 2, y0 + 3)
        self.reserve(x0 - 2, y0 - 2, x1 + 2, y1 + 2)

    def coast_outpost(self):
        self.building(-8, 16, 10, 28, 'WallSolid', 'FloorSteel',
                      doors=[(1, 16, 'AirlockGlass')],
                      windows=[(-4, 28), (0, 28), (4, 28)])
        self.ent('DHSpawnPointRepublicInfantry', -4, 20, free=True)
        self.ent('DHSpawnPointRepublicInfantry', 0, 20, free=True)
        self.lz(18, 18, 'LZ Coast Dam', clear=8)

    def build(self):
        self.ground()
        self.cross_roads(hub=(-8, 0, 8, 8))
        self.dam()
        self.coast_outpost()
        self.tunnels(GRAPH['CoastDam'])
        self.markers_common('DHWarpPointCoastDam', 'DHSectorCoastDam', 0, 12)
        self.scrub_forest(n=280)
        self.place_water()
        self.edge()


# --------------------------------------------------------------------------- OilRig
class OilRig(BaseSector):
    sector_id = 'OilRig'
    folder = 'OilRig'
    surface_name = 'oil_rig.yml'
    # 4 Z: −1 under-platform plant, 0 deck, +1 bridge, +2 helideck
    levels_meta = {
        -1: ('oil_rig_m1.yml', 'Oil Rig −1'),
        1: ('oil_rig_p1.yml', 'Oil Rig +1'),
        2: ('oil_rig_p2.yml', 'Oil Rig +2'),
    }
    seed = 202612102
    ambient = '#C8A060FF'

    def ground(self):
        for x in range(tb.X0 + 1, tb.X1):
            for y in range(tb.Y0 + 1, tb.Y1):
                # mostly water; NE shore pad
                if x > 20 and y > 10:
                    n = tb.noise(x, y, 14, 21)
                    self.tiles[(x, y)] = 'FloorDesert' if n > 0.55 else tb.SAND
                else:
                    self.water[(x, y)] = y < 0 or x < 10
                    self.tiles[(x, y)] = tb.SAND

    def platform_and_tanker(self):
        # Platform
        px0, py0, px1, py1 = -28, -18, 8, 10
        self.dry(px0 - 2, py0 - 2, px1 + 2, py1 + 2)
        self.rect(px0, py0, px1, py1, 'FloorSteel')
        for x in range(px0, px1 + 1):
            for y in (py0, py1):
                self.ent('WallReinforced', x, y, free=True)
        for y in range(py0 + 1, py1):
            for x in (px0, px1):
                self.ent('WallReinforced', x, y, free=True)
        # derrick / tanks
        for x in range(px0 + 4, px1 - 4, 6):
            self.ent('RMCFiltrationMachineSoloTankWaste', x, py0 + 4)
            self.decal('RMCDecalOilBase', x, py0 + 3, '#FFFFFFC0')
        self.scatter(['RMCBarrelRed', 'RMCBarrelYellow', 'RMCBarrelBlack'],
                     px0 + 2, py0 + 6, px1 - 2, py1 - 2, 14)
        self.building(px0 + 2, py1 - 8, px0 + 14, py1 - 2, 'WallReinforced', 'FloorDark',
                      doors=[(px0 + 8, py1 - 8, 'AirlockGlass')],
                      windows=[(px0 + 4, py1 - 2), (px0 + 10, py1 - 2)])
        self.grid('ComputerPowerMonitoring', px0 + 4, py1 - 3)
        self.ent('DHControlPointTerminal', (px0 + px1) // 2, py0 - 3, free=True)
        # ЗП-2 on platform
        self.lz((px0 + px1) // 2, (py0 + py1) // 2, 'ЗП-2 Танкер / платформа', clear=6)
        # Tanker hull east of platform
        tx0, ty0, tx1, ty1 = 12, -10, 48, 6
        self.dry(tx0 - 1, ty0 - 1, tx1 + 1, ty1 + 1)
        for x in range(tx0, tx1 + 1):
            for y in range(ty0, ty1 + 1):
                nose = x - (tx1 - 6)
                if nose > 0 and abs(y - (ty0 + ty1) / 2) > (ty1 - ty0) / 2 - nose * 0.8:
                    continue
                self.tile(x, y, 'FloorSteel')
                edge = x == tx0 or y in (ty0, ty1)
                if edge:
                    self.ent('WallReinforced', x, y, free=True)
        cy = (ty0 + ty1) // 2
        for x in range(tx0 + 4, tx1 - 8, 6):
            self.ent('RMCFiltrationMachineSoloTankEmpty', x, cy + 2)
            self.ent('RMCFiltrationMachineSoloTankEmpty', x, cy - 2)
        # bridge +1
        sx = tx0 + 1
        self.building(sx, ty0 + 1, sx + 8, ty1 - 1, 'WallReinforced', 'FloorDark',
                      doors=[(sx + 8, cy, 'AirlockGlass')],
                      windows=[(sx + 3, ty1 - 1), (sx + 6, ty1 - 1)])
        self.ladder(sx + 2, cy, 0, 1)
        self.lv_building(1, sx, ty0 + 1, sx + 8, ty1 - 1, 'WallReinforced', 'FloorDark',
                         windows=[(sx + 3, ty1 - 1), (sx + 6, ty1 - 1)])
        for i, p in enumerate(('ComputerRadar', 'ComputerBroken', 'ComputerRadar')):
            self.lv_ent(1, p, sx + 2 + i * 2, ty1 - 2)
        # −1 under-platform plant (pumps / waste tanks)
        self.ladder(px0 + 6, py0 + 6, -1, 0)
        self.lv_building(-1, px0 + 2, py0 + 2, px1 - 2, py1 - 2, 'WallReinforced', 'Plating',
                         lights='Poweredlight')
        for x in range(px0 + 6, px1 - 4, 5):
            self.lv_ent(-1, 'RMCFiltrationMachineSoloTankWaste', x, py0 + 6)
            self.lv_ent(-1, 'RMCBarrelBlack', x, py1 - 4)
        self.lv_ent(-1, 'ComputerBroken', px0 + 8, py1 - 5)
        # +2 helideck / crane pad over platform center (ladder 0↔1↔2 with mid landing)
        hx0, hy0 = px0 + 6, py0 + 4
        hx1, hy1 = px1 - 6, py1 - 4
        lx, ly = (hx0 + hx1) // 2, hy0 + 2
        self.lv_rect(1, lx - 1, ly - 1, lx + 1, ly + 1, 'FloorSteel')
        self.ladder(lx, ly, 0, 2)
        self.lv_rect(2, hx0, hy0, hx1, hy1, 'FloorSteelMono')
        for x in range(hx0, hx1 + 1):
            for y in (hy0, hy1):
                self.lv_ent(2, 'Railing', x, y)
        for y in range(hy0 + 1, hy1):
            for x in (hx0, hx1):
                self.lv_ent(2, 'Railing', x, y)
        crane = 'RMCPropVehicleCargoCrane'
        if crane in self.known:
            self.lv_ent(2, crane, (hx0 + hx1) // 2, (hy0 + hy1) // 2)
        else:
            self.lv_ent(2, 'MachineFrame', (hx0 + hx1) // 2, (hy0 + hy1) // 2)
        # pier to NE shore
        for y in range(py1, 24):
            for x in range(0, 4):
                self.dry(x, y, x, y)
                self.tile(x, y, 'FloorWood')
            self.ent('Railing', -1, y, tb.R270)
            self.ent('Railing', 4, y, tb.R90)
        self.rect(0, 24, 36, 40, CONCRETE)
        self.building(8, 28, 22, 38, 'WallSolid', 'FloorSteel',
                      doors=[(15, 28, 'AirlockCargoGlass')])
        self.ent('DHSpawnPointRepublicInfantry', 12, 32, free=True)

    def build(self):
        self.ground()
        self.cross_roads(hub=(24, 28, 36, 36))
        self.platform_and_tanker()
        self.tunnels(GRAPH['OilRig'])
        self.markers_common('DHWarpPointOilRig', 'DHSectorOilRig', 24, 32)
        self.scrub_desert(n=80)
        self.place_water()
        self.edge()


# --------------------------------------------------------------------------- Forest
class Forest(BaseSector):
    sector_id = 'Forest'
    folder = 'Forest'
    surface_name = 'forest.yml'
    # Surface = 1 Z; abandoned mine = 2 levels down (−1 / −2).
    levels_meta = {
        -1: ('forest_m1.yml', 'Forest Mine −1'),
        -2: ('forest_m2.yml', 'Forest Mine −2'),
    }
    seed = 202612103
    fill_tile = tb.GRASS
    ambient = '#A8C070FF'

    def ground(self):
        for y in range(tb.Y0, tb.Y1 + 1):
            self.temperate_edge[y] = tb.X1
        for x in range(tb.X0 + 1, tb.X1):
            for y in range(tb.Y0 + 1, tb.Y1):
                n = tb.noise(x, y, 14, 33)
                if n > 0.75:
                    self.tiles[(x, y)] = tb.DIRT
                elif n < 0.15:
                    self.tiles[(x, y)] = 'FloorDirt'
                else:
                    self.tiles[(x, y)] = tb.GRASS

    def outpost(self):
        self.building(-14, -10, 10, 12, 'WallSolid', 'FloorWood',
                      doors=[(-2, -10, 'AirlockGlass'), (2, -10, 'AirlockGlass')],
                      windows=[(-8, 12), (-2, 12), (4, 12)])
        for x in range(-10, 8, 3):
            self.ent('Chair', x, 6)
        self.ent('DHControlPointForest', -2, -14, free=True)
        self.ent('DHFlagRepublicPlanted', -1, -14, free=True)
        self.lz(20, -20, 'LZ Forest Road', clear=8)
        self.ent('DHSpawnPointRepublicInfantry', -8, 0, free=True)
        self.ent('DHSpawnPointRepublicInfantry', -4, 0, free=True)
        self.ent('DHSpawnPointRepublicInfantry', 0, 0, free=True)
        # logging yard
        self.rect(16, 8, 36, 24, tb.DIRT)
        self.scatter(['RMCBarrelBlack', 'CrateGenericSteel'], 18, 10, 34, 22, 8)

    def abandoned_mine(self):
        # Surface headframe / shaft collar SE of outpost
        mx, my = 40, 36
        self.rect(mx - 6, my - 6, mx + 6, my + 6, tb.DIRT)
        self.building(mx - 4, my - 4, mx + 4, my + 4, 'WallSolid', 'Plating',
                      doors=[(mx, my - 4, 'AirlockGlass')], roof=True)
        self.ent('SignDanger', mx + 3, my - 5, free=True)
        self.ladder(mx, my, -2, 0)
        # −1 gallery
        self.lv_building(-1, mx - 14, my - 8, mx + 14, my + 10, 'WallRock', 'FloorAsteroidSand',
                         doors=[(mx, my - 8, 'AirlockGlass')], lights='AlwaysPoweredWallLight')
        for i, proto in enumerate(('RMCBarrelBlack', 'CrateGenericSteel', 'Girder',
                                   'RMCBarrelBlack', 'CrateGenericSteel', 'Girder',
                                   'RMCBarrelFire', 'CrateGenericSteel')):
            self.lv_ent(-1, proto, mx - 10 + (i % 4) * 5, my - 2 + (i // 4) * 4)
        for x in range(mx - 10, mx + 10, 4):
            self.lv_ent(-1, 'Rack', x, my + 8)
        # −2 deeper chamber (ore cache / collapsed spur)
        self.lv_building(-2, mx - 10, my - 6, mx + 10, my + 8, 'WallRockSand', 'FloorAsteroidSand',
                         doors=[(mx, my - 6, 'AirlockGlass')], lights='AlwaysPoweredWallLight')
        self.lv_ent(-2, 'ComputerBroken', mx - 4, my + 4)
        for proto, dx, dy in (('Girder', -6, 0), ('Girder', 6, 2), ('RMCBarrelFire', 2, -2),
                              ('CrateGenericSteel', -2, 4), ('RMCBoulderLarge', 4, 0)):
            self.lv_ent(-2, proto, mx + dx, my + dy)

    def build(self):
        self.ground()
        self.cross_roads()
        self.outpost()
        self.abandoned_mine()
        self.tunnels(GRAPH['Forest'])
        self.markers_common('DHWarpPointForest', 'DHSectorForest')
        self.scrub_forest()
        self.edge()


# --------------------------------------------------------------------------- FieldVillage
class FieldVillage(BaseSector):
    sector_id = 'FieldVillage'
    folder = 'FieldVillage'
    surface_name = 'field_village.yml'
    # 3 Z: surface + house roofs +1, taller roof +2 (roofs always present)
    levels_meta = {
        1: ('field_village_p1.yml', 'Field Village +1'),
        2: ('field_village_p2.yml', 'Field Village +2'),
    }
    seed = 202612104
    fill_tile = tb.GRASS
    ambient = '#B8C878FF'

    def ground(self):
        for y in range(tb.Y0, tb.Y1 + 1):
            self.temperate_edge[y] = tb.X1
        for x in range(tb.X0 + 1, tb.X1):
            for y in range(tb.Y0 + 1, tb.Y1):
                n = tb.noise(x, y, 20, 44)
                if abs(x) < 56 and y < 18:
                    self.tiles[(x, y)] = 'FloorDirt' if n > 0.55 else tb.DIRT  # fields
                else:
                    self.tiles[(x, y)] = tb.GRASS if n < 0.7 else tb.DIRT

    def village(self):
        # dirt street
        self.rect(-56, -4, 56, 0, tb.DIRT)
        self.rect(-4, -40, 0, 40, tb.DIRT)
        houses = [(-36, 4, -24, 14), (-20, 4, -8, 14), (8, 4, 20, 14), (24, 4, 36, 14),
                  (-36, -18, -24, -8), (-12, -18, 0, -8), (12, -18, 24, -8),
                  (-52, 4, -40, 14), (40, 4, 52, 14)]
        for hx0, hy0, hx1, hy1 in houses:
            self.building(hx0, hy0, hx1, hy1, 'WallSolid', 'FloorWood',
                          doors=[((hx0 + hx1) // 2, hy0, 'AirlockGlass')],
                          windows=[(hx0 + 2, hy1), (hx1 - 2, hy1)], roof=True)
            bed = 'RMCBedBunk' if 'RMCBedBunk' in self.known else 'Bed'
            self.ent(bed, hx0 + 2, hy0 + 2)
        self.house_roofs(houses, z1=1, z2=2)
        self.ent('DHControlPointVillage', 0, 8, free=True)
        self.ent('DHSpawnPointRepublicInfantry', -28, 8, free=True)
        self.ent('DHSpawnPointRepublicInfantry', 14, 8, free=True)
        self.lz(-24, 24, 'LZ Village Field', clear=8)

    def crash(self):
        # Simplified crash scar (no shuttle YAML dependency) — burnt furrow + debris.
        cx, cy = 28, -28
        for x in range(cx - 10, cx + 22):
            for y in range(cy - 3, cy + 4):
                self.tile(x, y, 'FloorPlanetDirt')
                self.res.add((x, y))
                if self.rng.random() < 0.35:
                    self.decal('burnt' + str(self.rng.randint(1, 4)), x, y, '#FFFFFFC0')
        for proto, dx, dy in (('ComputerBroken', 0, 0), ('Girder', 3, 1), ('Girder', 6, -1),
                              ('RMCBarrelFire', -2, 2), ('CrateGenericSteel', 8, 0),
                              ('CrateFoodMRE', 10, 1)):
            self.ent(proto, cx + dx, cy + dy, free=True)
        self.building(cx - 4, cy + 6, cx + 6, cy + 14, 'WallSolid', 'Plating',
                      doors=[(cx, cy + 6, 'AirlockGlass')], roof=False)
        for x in range(cx - 3, cx + 5):
            for y in range(cy + 7, cy + 13):
                if self.rng.random() < 0.2:
                    self.tile(x, y, 'Lattice')

    def build(self):
        self.ground()
        self.cross_roads(hub=(-4, -4, 4, 4))
        self.village()
        self.crash()
        self.tunnels(GRAPH['FieldVillage'])
        self.markers_common('DHWarpPointFieldVillage', 'DHSectorFieldVillage', 0, 12)
        self.scrub_forest(n=360)
        self.edge()


# --------------------------------------------------------------------------- DesertRls
class DesertRls(BaseSector):
    sector_id = 'DesertRls'
    folder = 'DesertRls'
    surface_name = 'desert_rls.yml'
    levels_meta = {1: ('desert_rls_p1.yml', 'Desert RLS +1')}
    seed = 202612105

    def ground(self):
        for x in range(tb.X0 + 1, tb.X1):
            for y in range(tb.Y0 + 1, tb.Y1):
                n = tb.noise(x, y, 18, 55)
                if n > 0.72:
                    self.tiles[(x, y)] = 'FloorDesert'
                elif n < 0.18:
                    self.tiles[(x, y)] = 'FloorLowDesert'
                else:
                    self.tiles[(x, y)] = tb.SAND
                if n > 0.88 and x > 40:
                    self.ent(tb.ROCK, x, y)

    def rls_site(self):
        x0, y0, x1, y1 = -18, -12, 22, 16
        self.fence_rect(x0 - 2, y0 - 2, x1 + 2, y1 + 2,
                        gates=[(0, y0 - 2), (1, y0 - 2)])
        self.rect(x0, y0, x1, y1, CONCRETE)
        self.building(x0 + 2, y0 + 2, x0 + 18, y1 - 2, 'WallReinforced', 'FloorDark',
                      doors=[(x0 + 10, y0 + 2, 'DHAirlockRepublicGlassLocked')],
                      windows=[(x0 + 6, y1 - 2), (x0 + 14, y1 - 2)], window='ReinforcedWindow')
        for i, p in enumerate(('ComputerRadar', 'ComputerRadar', 'ComputerAlert', 'ComputerBroken')):
            self.grid(p, x0 + 4 + i * 3, y1 - 4)
            self.ent('ChairOfficeDark', x0 + 4 + i * 3, y1 - 5)
        self.ent('DHControlPointRadar', x0 + 4, y0 + 4)
        self.ent('DHCommsRelayRepublic', x1 - 6, y0 + 4, free=True)
        # mast pre-deploy pad (Republic RLS already has a live mast; pad for spare / empire capture)
        self.rect(x1 - 4, y1 - 8, x1 + 2, y1 - 2, 'FloorSteelMono')
        self.ent('DHLightPostGrid', x1 - 1, y1 - 5, name='comms_mast_predeploy:DesertRls', free=True)
        self.ladder(x0 + 4, y0 + 8, 0, 1)
        self.lv_building(1, x0 + 4, y0 + 4, x0 + 16, y1 - 4, 'WallReinforced', 'FloorDark',
                         windows=[(x0 + 8, y1 - 4), (x0 + 12, y1 - 4)])
        self.lv_ent(1, 'ComputerRadar', x0 + 8, y1 - 6)
        self.lz(-30, -30, 'LZ Desert Approach', clear=8)
        self.ent('DHSpawnPointRepublicInfantry', x0 + 6, y0 + 6, free=True)
        self.ent('DHSpawnPointRepublicInfantry', x0 + 10, y0 + 6, free=True)

    def build(self):
        self.ground()
        self.cross_roads()
        self.rls_site()
        self.tunnels(GRAPH['DesertRls'])
        self.markers_common('DHWarpPointDesertRls', 'DHSectorDesertRls', 0, 0)
        self.scrub_desert()
        self.edge()


# --------------------------------------------------------------------------- FoothillsPko
class FoothillsPko(BaseSector):
    sector_id = 'FoothillsPko'
    folder = 'FoothillsPko'
    surface_name = 'foothills_pko.yml'
    # 3 Z: ammo bunker −1, battery 0, observation / AA deck +1
    levels_meta = {
        -1: ('foothills_pko_m1.yml', 'Foothills PKO −1'),
        1: ('foothills_pko_p1.yml', 'Foothills PKO +1'),
    }
    seed = 202612106
    ambient = '#C0A878FF'

    def ground(self):
        for x in range(tb.X0 + 1, tb.X1):
            for y in range(tb.Y0 + 1, tb.Y1):
                n = tb.fbm(x, y, 61)
                if n > 0.6:
                    self.tiles[(x, y)] = 'FloorDesert'
                elif n > 0.4:
                    self.tiles[(x, y)] = tb.DIRT
                else:
                    self.tiles[(x, y)] = tb.SAND
                if n > 0.78 and y > 20:
                    self.ent(tb.ROCK, x, y)

    def pko_battery(self):
        x0, y0, x1, y1 = -10, 8, 28, 36
        self.rect(x0 - 2, y0 - 6, x1 + 2, y0 - 1, CONCRETE)
        self.building(x0, y0, x1, y1, 'WallPlastitanium', 'FloorSteel',
                      doors=[(x0 + 8, y0, 'DHAirlockRepublicGlassLocked'),
                             (x0 + 9, y0, 'DHAirlockRepublicGlassLocked')],
                      windows=[], lights='AlwaysPoweredWallLight')
        # simplified galleries
        self.ent('DHHeavyGunBreech400', x0 + 20, y0 + 12, tb.R90)
        self.ent('DHHeavyGunBarrel400', x0 + 19, y0 + 12, tb.R90)
        self.ent('DHComputerAntiOrbital', x0 + 24, y0 + 12, tb.R180,
                 comps=['    - type: ApcPowerReceiver', '      powerLoad: 50',
                        '    - type: DHControlPointPowered', '      point: pko'])
        self.ent('Chair', x0 + 24, y0 + 13)
        for i, s in enumerate(['HighExplosive', 'ArmorPiercing', 'Incendiary']):
            self.ent('DHHeavyShell400' + s, x0 + 22 + i, y0 + 8)
        self.ent('DHControlPointAntiOrbital', x0 + 3, y0 + 20)
        self.ent('DHCommsRelayRepublic', x0 + 3, y0 + 4, free=True)
        # mast pre-deploy
        self.rect(x1 + 4, y0, x1 + 12, y0 + 8, 'FloorSteelMono')
        self.ent('DHLightPostGrid', x1 + 8, y0 + 4, name='comms_mast_predeploy:FoothillsPko', free=True)
        # bunker −1 ammo
        self.ladder(x0 + 4, y0 + 6, -1, 0)
        self.lv_building(-1, x0 + 2, y0 + 2, x0 + 16, y0 + 14, 'WallReinforced', 'FloorDark',
                         lights='Poweredlight')
        for x in range(x0 + 4, x0 + 14, 3):
            self.lv_ent(-1, 'Rack', x, y0 + 12)
        # +1 observation / AA gallery over battery roof
        self.ladder(x0 + 12, y0 + 6, 0, 1)
        self.lv_building(1, x0 + 2, y0 + 2, x1 - 2, y1 - 2, 'WallReinforced', 'FloorDark',
                         windows=[(x0 + 8, y1 - 2), (x0 + 16, y1 - 2), (x0 + 24, y1 - 2)])
        self.lv_ent(1, 'ComputerRadar', x0 + 10, y1 - 4)
        self.lv_ent(1, 'ChairOfficeDark', x0 + 10, y1 - 5)
        self.lv_ent(1, 'DHHeavyGunBreech400', x0 + 20, y0 + 10, tb.R90)
        self.lz(-28, -20, 'LZ Foothills', clear=8)
        self.ent('DHSpawnPointRepublicAntiAir', x0 + 6, y0 + 4, free=True)
        self.ent('DHSpawnPointRepublicInfantry', x0 + 10, y0 + 4, free=True)

    def build(self):
        self.ground()
        self.cross_roads(hub=(-4, -4, 4, 4))
        self.pko_battery()
        self.tunnels(GRAPH['FoothillsPko'])
        self.markers_common('DHWarpPointFoothillsPko', 'DHSectorFoothillsPko', 0, 0)
        self.scrub_desert(n=320)
        self.edge()


# --------------------------------------------------------------------------- Mountains
class Mountains(BaseSector):
    sector_id = 'Mountains'
    folder = 'Mountains'
    surface_name = 'mountains.yml'
    # 5 Z: cave −2/−1, surface 0, observation +1/+2
    levels_meta = {
        -2: ('mountains_m2.yml', 'Mountains −2'),
        -1: ('mountains_m1.yml', 'Mountains −1'),
        1: ('mountains_p1.yml', 'Mountains +1'),
        2: ('mountains_p2.yml', 'Mountains +2'),
    }
    seed = 202612107
    ambient = '#A89888FF'
    fill_tile = tb.DIRT

    def ground(self):
        for x in range(tb.X0 + 1, tb.X1):
            for y in range(tb.Y0 + 1, tb.Y1):
                n = tb.fbm(x, y, 77)
                if n > 0.55:
                    self.tiles[(x, y)] = 'FloorAsteroidSandRed'
                elif n > 0.35:
                    self.tiles[(x, y)] = tb.DIRT
                else:
                    self.tiles[(x, y)] = tb.SAND
                # dense rock ridges — leave path corridors clear later
                if n > 0.62 and abs(x) > 6 and abs(y) > 6:
                    if self.rng.random() < 0.55:
                        self.ent(tb.ROCK, x, y)

    def paths_and_zp1(self):
        # narrow mountain paths (dirt) along spines
        self.rect(-3, tb.Y0 + 2, 3, tb.Y1 - 2, tb.DIRT)  # N–S path
        self.rect(tb.X0 + 2, -3, tb.X1 - 2, 3, tb.DIRT)  # E–W path
        # clear rocks on paths
        for x in range(-3, 4):
            for y in range(tb.Y0 + 2, tb.Y1 - 1):
                self.occ.discard((x, y))
        for (x, y) in list(self.occ):
            if -3 <= x <= 3 or -3 <= y <= 3:
                # remove rock ents on path by not caring — rocks already placed; carve tiles
                pass
        # strip rock entities on path cells
        kept = []
        for e in self.ents:
            ex, ey = math.floor(e[1]), math.floor(e[2])
            if e[0] == tb.ROCK and ((-4 <= ex <= 4) or (-4 <= ey <= 4)):
                self.occ.discard((ex, ey))
                continue
            kept.append(e)
        self.ents = kept

        # ЗП-1 plateau
        self.rect(-16, -16, 16, 16, CONCRETE)
        self.rect(-10, -10, 10, 10, 'FloorDark')
        self.lz(0, 0, 'ЗП-1 Горный перевал', clear=9)
        self.ent('DHControlPointMountains', 0, 14, free=True)
        # observation bunker +1/+2
        self.building(-8, 20, 8, 32, 'WallReinforced', 'FloorSteel',
                      doors=[(0, 20, 'AirlockGlass')],
                      windows=[(-4, 32), (0, 32), (4, 32)])
        self.ladder(-6, 26, 0, 2)
        for z in (1, 2):
            self.lv_building(z, -8, 20, 8, 32, 'WallReinforced', 'FloorDark',
                             windows=[(-4, 32), (0, 32), (4, 32)])
        self.lv_ent(2, 'ComputerRadar', 4, 30)
        self.lv_ent(2, 'ChairOfficeDark', 4, 29)
        # cave −1 under plateau + deeper −2 grotto (5 Z total with +1/+2)
        self.ladder(6, -6, -2, 0)
        self.lv_building(-1, -16, -14, 16, 10, 'WallRockSand', 'FloorAsteroidSand',
                         doors=[(0, -14, 'AirlockGlass')], lights='AlwaysPoweredWallLight')
        self.scatter(['RMCBarrelBlack', 'CrateGenericSteel'], -10, -10, 10, 6, 10)
        # second cave mouth NE of plateau
        self.lv_building(-1, 20, 8, 40, 28, 'WallRock', 'FloorAsteroidSand',
                         doors=[(20, 18, 'AirlockGlass')], lights='AlwaysPoweredWallLight')
        self.ladder(24, 18, -1, 0)
        self.lv_building(-2, -10, -10, 10, 6, 'WallRockSand', 'FloorAsteroidSand',
                         doors=[(0, -10, 'AirlockGlass')], lights='AlwaysPoweredWallLight')
        for proto, dx, dy in (('Girder', -4, 0), ('Girder', 4, 2), ('RMCBarrelFire', 0, 2),
                              ('RMCBoulderLarge', 6, -2), ('CrateGenericSteel', -6, 2)):
            self.lv_ent(-2, proto, dx, dy)
        self.ent('DHSpawnPointRepublicInfantry', -4, 24, free=True)
        self.ent('DHSpawnPointRepublicInfantry', 4, 24, free=True)

    def build(self):
        self.ground()
        self.cross_roads(hub=(-4, -4, 4, 4))
        self.paths_and_zp1()
        self.tunnels(GRAPH['Mountains'])
        self.markers_common('DHWarpPointMountains', 'DHSectorMountains', 0, 18)
        self.edge()


BUILDERS = {
    'CoastDam': CoastDam,
    'OilRig': OilRig,
    'Forest': Forest,
    'FieldVillage': FieldVillage,
    'DesertRls': DesertRls,
    'FoothillsPko': FoothillsPko,
    'Mountains': Mountains,
}


def preview(m, path, scale=2):
    try:
        from PIL import Image
    except ImportError:
        print('preview skipped: Pillow not installed')
        return
    x0, y0, x1, y1 = tb.X0, tb.Y0, tb.X1, tb.Y1
    img = Image.new('RGB', ((x1 - x0 + 1) * scale, (y1 - y0 + 1) * scale), (16, 14, 12))
    px = img.load()
    colors = {
        tb.SAND: (194, 168, 120), 'FloorDesert': (210, 176, 110), 'FloorLowDesert': (180, 150, 90),
        tb.DIRT: (120, 90, 60), tb.GRASS: (80, 120, 55), 'FloorDirt': (110, 85, 55),
        sc.ASPHALT: (48, 48, 52), sc.CONCRETE: (120, 120, 128), 'FloorSteel': (100, 110, 120),
        'FloorDark': (40, 42, 48), 'FloorWood': (140, 100, 60), 'FloorConcreteMono': (110, 110, 118),
        'FloorSteelMono': (140, 145, 155), 'FloorPlanetDirt': (100, 75, 50),
        'FloorAsteroidSandRed': (160, 110, 80), 'Plating': (70, 70, 78),
    }

    def put(x, y, col):
        if not (x0 <= x <= x1 and y0 <= y <= y1):
            return
        bx, by = (x - x0) * scale, (y1 - y) * scale
        for i in range(scale):
            for j in range(scale):
                px[bx + i, by + j] = col

    for (x, y), t in m.tiles.items():
        put(x, y, colors.get(t, (90, 90, 90)))
    for (x, y) in m.water:
        put(x, y, (40, 70, 120) if m.water[x, y] else (60, 100, 140))
    for e in m.ents:
        proto, x, y = e[0], math.floor(e[1]), math.floor(e[2])
        if 'Wall' in proto or proto.startswith('DHWorldEdge') or proto == tb.ROCK:
            put(x, y, (35, 35, 40))
        elif 'Tunnel' in proto or 'Sector' in proto:
            put(x, y, (40, 200, 255))
        elif 'LandingZone' in proto or 'ControlPoint' in proto:
            put(x, y, (255, 50, 50))
        elif 'Water' in proto:
            put(x, y, (30, 60, 110))
    img.save(path)
    print('preview:', path, img.size)


def build_one(name, known, tiles, preview_dir=None):
    cls = BUILDERS[name]
    sc.setup_bounds(SIZE, SIZE)
    m = cls(known)
    m.build()
    if m.missing - EXTRA_KNOWN:
        print(f'{name}: missing protos skipped:', sorted(m.missing - EXTRA_KNOWN))
    if preview_dir:
        os.makedirs(preview_dir, exist_ok=True)
        preview(m, os.path.join(preview_dir, f'{name}.png'))
    out = m.out_dir()
    os.makedirs(out, exist_ok=True)
    surface = os.path.join(out, m.surface_name)
    protos, used = tb.write_surface(m, surface, station_id=name, fill=m.fill_tile,
                                    ambient_light=m.ambient)
    for z, (fname, title) in m.levels_meta.items():
        if z not in m.levels or not m.levels[z].tiles:
            # ensure empty level still has a tile so grid is valid
            m.lv_rect(z, -1, -1, 1, 1, 'FloorSteel' if z > 0 else 'FloorDark')
        pz, tz = sc.write_level(m.levels[z], os.path.join(out, fname), title, z < 0)
        protos |= pz
        used |= tz
    bad = sorted(p for p in protos if p not in known and p not in EXTRA_KNOWN)
    badt = sorted(t for t in used if t not in tiles and t != 'Space')
    if bad or badt:
        print(f'{name} ERRORS: protos {bad}, tiles {badt}')
        return False
    print(f'{name} OK → {os.path.relpath(out, sc.ROOT)}')
    return True


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('--only', nargs='+', choices=sorted(BUILDERS), help='Build subset of sectors')
    ap.add_argument('--preview', help='Directory for PNG previews')
    args = ap.parse_args()

    known, tiles = tb.known_protos()
    known |= EXTRA_KNOWN
    tb.KNOWN_TILES.update(tiles)

    names = args.only or list(BUILDERS)
    ok = True
    for name in names:
        if not build_one(name, known, tiles, args.preview):
            ok = False
    if not ok:
        sys.exit(1)
    print('Remaining Siege sectors written.')


if __name__ == '__main__':
    main()
