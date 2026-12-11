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

# Road/tunnel policy (user lock): nearly roadless.
# Allowed links ONLY: MB↔Spaceport, MB↔DesertRls, MB↔FoothillsPko.
# OilRig: NO road/tunnel (shuttle LZ only). Coast/Village/Forest/Mountains: no edge tunnels.
GRAPH = {
    'CoastDam': [],
    'OilRig': [],
    'Forest': [],
    'FieldVillage': [],
    # Desert — W mouth pairs MB E Desert spur (y=56). Dirt approach only, no asphalt.
    'DesertRls': [('W', 'MilitaryBase', 56)],
    # Foothills — S mouth pairs MB N spine (x=-34). Dirt only.
    'FoothillsPko': [('S', 'MilitaryBase', -34)],
    'Mountains': [],
}

EXTRA_KNOWN = {
    'DHSectorTunnelStub', 'DHSectorTunnelConnector',
    'DHWarpPointCoastDam', 'DHWarpPointOilRig', 'DHWarpPointForest',
    'DHWarpPointFieldVillage', 'DHWarpPointDesertRls', 'DHWarpPointFoothillsPko',
    'DHWarpPointMountains',
    'DHSectorCoastDam', 'DHSectorOilRig', 'DHSectorForest', 'DHSectorFieldVillage',
    'DHSectorDesertRls', 'DHSectorFoothillsPko', 'DHSectorMountains',
    'DHControlPointForest', 'DHControlPointMountains', 'DHControlPointOilRig',
    # RuCM / RMC14 props (ported into abandoned / industrial sectors)
    'RMCPropPowerTransformer', 'RMCPropFireHydrantRed', 'RMCPropFireHydrantGrey',
    'RMCPropTurbine', 'RMCPropVehicleCargoCrane', 'RMCPropDropshipdamage',
    'RMCFiltrationMachineSoloTankWaste', 'RMCFiltrationMachineSoloTankEmpty',
    'RMCFiltrationMachineBroken', 'RMCFiltrationMachineABroken', 'RMCFiltrationMachineBBroken',
    'RMCFiltrationSedimentationTankBroken', 'RMCFiltrationDistributionDamaged',
    'RMCBarrelYellow', 'RMCBarrelFire', 'RMCBarrelBlack', 'RMCBarrelRed', 'RMCBarrelBrown',
    'RMCBarrelPileYard', 'RMCContainerBlueLeft', 'RMCContainerBlueMiddle', 'RMCContainerRedLeft',
    'RMCPropVehicleBoxVanMining', 'RMCPropVehicleLongTruckMining', 'RMCPropVehicleLongTruckBrown',
    'RMCPropVehicleCargoCrane', 'RMCPropDropshipdamage', 'RMCBedBunk',
    # Hybrisa / RuCM structure shells (already in _RMC14, CC-BY-SA lineage) — used as walls/props
    'RMCWallHybrisa', 'RMCWallHybrisaReinforced', 'RMCWallHybrisaEngi', 'RMCWallHybrisaEngiReinforced',
    'RMCWallHybrisaOffice', 'RMCWallHybrisaMedical', 'RMCWallHybrisaSpacePort', 'RMCWallHybrisaSpacePortReinforced',
    'RMCWallHybrisaResearch', 'RMCWallHybrisaHull', 'RMCWallEngineer',
    'RMCWindowHybrisa', 'RMCWindowHybrisaReinforced', 'RMCWindowHybrisaEngiReinforced',
    'RMCWindowHybrisaOfficeReinforced', 'RMCWindowHybrisaSpacePort', 'RMCWindowHybrisaMedicalReinforced',
    'RMCMachinePropBig1', 'RMCMachinePropBig2', 'RMCMachinePropBig3', 'RMCMachinePropBig4',
    'RMCMachinePropBig5', 'RMCMachinePropBig6', 'RMCMachinePropBig7', 'RMCMachinePropBig8',
    'RMCPropFactoryConveyer', 'RMCPropFactoryRoboticArm', 'RMCPropHybrisaPole', 'RMCConcreteStatue',
    'RMCPropSlotmachinebroken',
    # Interior furniture (real room contents, not wall shells)
    'CMChair', 'CMChairComfy', 'CMChairComfyBlue', 'CMChairOfficeDark', 'RMCStool',
    'RMCBenchLeft', 'RMCBenchRight', 'RMCSofa', 'RMCSofaBlack', 'RMCCouchMid', 'RMCCouchEnd',
    'RMCBedBunkBlue', 'RMCWaterCooler', 'RMCPlanter', 'RMCBeerCooler', 'RMCRackBrown',
    'RMCCarpetBlue1', 'RMCCarpetBeige1',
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

    def rmc_building(self, x0, y0, x1, y1, wall, floor, *, doors=(), windows=(), window=None, roof=True, interior=None):
        """Build with Hybrisa/RMC walls + optional dense RuCM interior props (license: repo _RMC14).

        Roofs always on: default matches terminus_build.building(roof=True) so every footprint
        gets a RoofComponent bitmap (weather / OB / IsCovered) even before SyncRoofs.
        """
        window = window or ('RMCWindowHybrisaReinforced' if 'Reinforced' in wall or 'Engi' in wall
                            else 'RMCWindowHybrisa')
        if wall not in self.known:
            wall = 'WallReinforced' if 'Reinforced' in wall or 'Hull' in wall else 'WallSolid'
        if window not in self.known:
            window = 'ReinforcedWindow' if 'Reinforced' in str(window) else 'Window'
        self.building(x0, y0, x1, y1, wall, floor, doors=doors, windows=windows, window=window, roof=roof)
        if interior:
            self.scatter(interior, x0 + 1, y0 + 1, x1 - 1, y1 - 1, max(4, (x1 - x0) * (y1 - y0) // 12))


# --------------------------------------------------------------------------- CoastDam
class CoastDam(BaseSector):
    sector_id = 'CoastDam'
    folder = 'CoastDam'
    surface_name = 'coast_dam.yml'
    levels_meta = {1: ('coast_dam_p1.yml', 'Coast Dam +1')}
    seed = 202612218  # bump: rmc_building roofs default on

    def ground(self):
        # MUST read clearly: deep → wide мелководье → кромка → land (also south bay).
        # Bands are deliberately wide so overview / in-game shore is obvious.
        shore = -14

        def classify(x, y):
            # wavy shoreline
            edge = shore + int(4 * math.sin(y * 0.07) + 3 * tb.noise(x, y, 9, 2))
            dist = x - edge
            if dist < -36:
                return 'deep'
            if dist < -2:
                return 'shallow'  # ~34-tile мелководье shelf
            if dist < 8:
                return 'kromka'  # dry sand/pebble bank edge
            n = tb.noise(x, y, 16, 9)
            if n > 0.7:
                return 'FloorDirt'
            if n < 0.2:
                return tb.DIRT
            return tb.GRASS if dist > 16 else 'FloorDirt'

        for x in range(tb.X0 + 1, tb.X1):
            for y in range(tb.Y0 + 1, tb.Y1):
                # south bay: deep west → shallow shelf → sand кромка → land east
                if y < -48 and x < 20:
                    if x < -20:
                        self.water[(x, y)] = True
                        self.tiles[(x, y)] = tb.DIRT
                    elif x < 2:
                        self.water[(x, y)] = False
                        self.tiles[(x, y)] = 'FloorAsteroidSand' if (x + y) % 2 else 'FloorDirt'
                    elif x < 10:
                        self.tiles[(x, y)] = 'FloorAsteroidSand'
                        if self.rng.random() < 0.3:
                            self.decal(self.rng.choice(['Rock01', 'DirtMedium']), x, y)
                    else:
                        self.tiles[(x, y)] = tb.GRASS if tb.noise(x, y, 11, 3) > 0.4 else 'FloorDirt'
                    continue
                kind = classify(x, y)
                if kind == 'deep':
                    self.water[(x, y)] = True
                    self.tiles[(x, y)] = tb.DIRT
                elif kind == 'shallow':
                    self.water[(x, y)] = False  # мелководье
                    self.tiles[(x, y)] = 'FloorAsteroidSand' if (x + y) % 2 else 'FloorDirt'
                elif kind == 'kromka':
                    self.tiles[(x, y)] = 'FloorAsteroidSand'
                    if self.rng.random() < 0.45:
                        self.decal(self.rng.choice(['DirtLight', 'DirtMedium', 'Rock01', 'Rock02']), x, y)
                else:
                    self.tiles[(x, y)] = kind
        # Extra кромка props / pebbles along the bank (visible edge belt)
        for y in range(tb.Y0 + 2, tb.Y1 - 2):
            edge = shore + int(4 * math.sin(y * 0.07))
            for dx in range(0, 9):
                x = edge + dx
                if (x, y) in self.water or (x, y) not in self.tiles:
                    continue
                if self.tiles.get((x, y)) in ('FloorAsteroidSand', 'FloorDirt', tb.DIRT):
                    if self.rng.random() < 0.5:
                        self.decal(self.rng.choice(['Rock01', 'Rock02', 'DirtMedium', 'DirtLight']), x, y)
        for y in range(tb.Y0, tb.Y1 + 1):
            self.temperate_edge[y] = shore + 10

    def dam(self):
        # NEW silhouette: N–S dam wall along shore + inland L hydro plant (NO asphalt).
        # Crest is concrete only — zero paved roads in this sector.
        x_wall = -10
        self.dry(x_wall - 4, -70, x_wall + 6, 70)
        self.rect(x_wall - 2, -68, x_wall + 4, 68, CONCRETE)
        for y in range(-66, 67, 2):
            self.ent('Railing', x_wall - 2, y)
            self.ent('Railing', x_wall + 4, y, tb.R180)
        # Spillway gaps + turbines along crest
        for y in range(-50, 55, 18):
            self.ent('RMCPropTurbine', x_wall + 1, y, foot=[(x_wall, y), (x_wall + 1, y), (x_wall + 2, y)])
            for dy in range(-2, 3):
                self.decal('WarnLineGreyscaleE', x_wall + 1, y + dy, '#C8C8C8A0')
        # LARGE inland Hybrisa engi plant (overview: wide FloorDark block E of crest)
        self.rect(x_wall + 6, -28, 72, 36, CONCRETE)
        self.rect(x_wall + 8, -24, 68, 32, 'FloorDark')
        self.rmc_building(x_wall + 10, -20, 40, 12, 'RMCWallHybrisaEngiReinforced', 'FloorDark',
                          doors=[(18, -20, 'AirlockEngineeringGlass'), (26, -20, 'AirlockEngineeringGlass')],
                          windows=[(14, 12), (22, 12), (30, 12), (36, 12)],
                          interior=['RMCMachinePropBig1', 'RMCMachinePropBig2', 'RMCMachinePropBig3',
                                    'RMCPropPowerTransformer', 'RMCBarrelYellow', 'RMCBarrelBlack',
                                    'RMCFiltrationMachineSoloTankWaste', 'ChairOfficeDark'])
        self.rmc_building(44, -20, 66, 28, 'RMCWallHybrisaEngi', 'FloorSteel',
                          doors=[(44, 0, 'AirlockEngineeringGlass')],
                          windows=[(66, -12), (66, -4), (66, 4), (66, 12), (66, 20)],
                          interior=['RMCMachinePropBig4', 'RMCMachinePropBig5', 'RMCMachinePropBig6',
                                    'RMCFiltrationMachineSoloTankEmpty', 'RMCPropFactoryConveyer',
                                    'RMCPropFactoryRoboticArm', 'RMCBarrelFire'])
        self.grid('ComputerPowerMonitoring', 16, 4)
        self.ent('RMCConcreteStatue', 50, 30, free=True)
        self.ent('DHControlPointDam', x_wall + 1, 0)
        self.reserve(x_wall - 4, -70, 72, 70)

    def coast_outpost(self):
        # Large wood barracks block NE (overview: brown FloorWood mass)
        self.rect(40, 40, 90, 90, 'FloorDirt')
        self.rmc_building(48, 48, 84, 84, 'RMCWallHybrisaOffice', 'FloorWood',
                          doors=[(66, 48, 'AirlockGlass')],
                          windows=[(54, 84), (66, 84), (78, 84)], roof=True,
                          interior=['RMCBedBunk', 'Chair', 'RMCPropFireHydrantRed', 'CrateGenericSteel'])
        self.house_roofs([(48, 48, 84, 84)], z1=1, z2=1)
        self.ent('DHSpawnPointRepublicInfantry', 56, 60, free=True)
        self.ent('DHSpawnPointRepublicInfantry', 64, 60, free=True)
        self.ent('DHSpawnPointRepublicInfantry', 72, 60, free=True)
        self.lz(96, 56, 'LZ Coast Dam', clear=8)
        # Filtration yard — big dirt scar S of plant
        self.rect(12, -70, 64, -36, tb.DIRT)
        self.scatter(['RMCBarrelBlack', 'RMCBarrelYellow', 'Girder', 'RMCBarrelFire',
                      'RMCMachinePropBig7', 'RMCMachinePropBig8'], 14, -68, 62, -38, 28)
        self.ent('RMCFiltrationMachineBroken', 24, -52, free=True)
        self.ent('RMCFiltrationSedimentationTankBroken', 40, -50, free=True)
        self.ent('RMCFiltrationDistributionDamaged', 52, -48, free=True)

    def build(self):
        self.ground()
        # ZERO paved roads / edge tunnels — concrete dam crest only.
        self.dam()
        self.coast_outpost()
        self.markers_common('DHWarpPointCoastDam', 'DHSectorCoastDam', 18, 8)
        self.scrub_forest(n=360)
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
    seed = 202612218  # bump: rmc_building roofs default on
    ambient = '#C8A060FF'
    fill_tile = tb.SAND

    def ground(self):
        # Mid-ocean ONLY: deep water everywhere. Platforms + thin shallows/кромка come later.
        # NO mainland, NO NE islet, NO desert hinterland.
        for x in range(tb.X0 + 1, tb.X1):
            for y in range(tb.Y0 + 1, tb.Y1):
                self.water[(x, y)] = True  # deep
                self.tiles[(x, y)] = tb.SAND

    def shore_rings(self, boxes, shallow=7, kromka=2):
        """мелководье + thin sand кромка around steel footprints only (not a landmass)."""
        for x in range(tb.X0 + 1, tb.X1):
            for y in range(tb.Y0 + 1, tb.Y1):
                if (x, y) not in self.water:
                    continue  # already dry under steel
                best = 10**9
                for x0, y0, x1, y1 in boxes:
                    if x0 <= x <= x1:
                        dx = 0
                    elif x < x0:
                        dx = x0 - x
                    else:
                        dx = x - x1
                    if y0 <= y <= y1:
                        dy = 0
                    elif y < y0:
                        dy = y0 - y
                    else:
                        dy = y - y1
                    best = min(best, max(dx, dy) if (dx or dy) else 0)
                if best == 0:
                    continue
                if best <= kromka:
                    self.water.pop((x, y), None)
                    self.tiles[(x, y)] = 'FloorAsteroidSand'
                    if self.rng.random() < 0.2:
                        self.decal(self.rng.choice(['Rock01', 'DirtLight', 'Rock02']), x, y)
                elif best <= shallow:
                    self.water[(x, y)] = False  # мелководье
                    self.tiles[(x, y)] = 'FloorAsteroidSand' if (x + y) % 2 else tb.SAND

    def platform_and_tanker(self):
        # Cross-shaped main deck + tanker pontoon in open ocean (no islet / mainland).
        px0, py0, px1, py1 = -52, -18, -4, 12
        wall = 'RMCWallHybrisaEngiReinforced'
        hull = 'RMCWallHybrisaHull'
        self.dry(px0 - 1, py0 - 1, px1 + 1, py1 + 1)
        self.rect(px0, py0, px1, py1, 'FloorSteel')
        self.dry(-38, -44, -18, py0)
        self.rect(-36, -42, -20, py0, 'FloorSteel')
        for x in range(px0, px1 + 1):
            for y in (py0, py1):
                self.ent('WallReinforced', x, y, free=True)
        for y in range(py0 + 1, py1):
            for x in (px0, px1):
                self.ent('WallReinforced', x, y, free=True)
        # Deck plant building — partitioned process / control / locker rooms
        bx0, by0, bx1, by1 = px0 + 2, py0 + 2, px1 - 2, py1 - 2
        self.rmc_building(bx0, by0, bx1, by1, wall, 'FloorDark',
                          doors=[((bx0 + bx1) // 2, by0, 'AirlockEngineeringGlass')],
                          windows=[(bx0 + 8, by1), (bx0 + 20, by1), (bx0 + 32, by1)],
                          window='RMCWindowHybrisaEngiReinforced')
        mid_x = (bx0 + bx1) // 2
        mid_y = (by0 + by1) // 2
        for y in range(by0 + 1, by1):
            if y not in (mid_y, mid_y + 1):
                self.ent(wall, mid_x, y, free=True)
        for x in range(bx0 + 1, bx1):
            if x not in (mid_x - 1, mid_x, mid_x + 1):
                self.ent(wall, x, mid_y, free=True)
        self.rect(bx0 + 1, by0 + 1, mid_x - 1, mid_y - 1, 'FloorSteelMono')   # process
        self.rect(mid_x + 1, by0 + 1, bx1 - 1, mid_y - 1, 'FloorDark')         # control
        self.rect(bx0 + 1, mid_y + 1, mid_x - 1, by1 - 1, 'FloorSteel')        # pumps
        self.rect(mid_x + 1, mid_y + 1, bx1 - 1, by1 - 1, 'FloorWood')         # locker
        self.scatter(['RMCMachinePropBig1', 'RMCMachinePropBig2', 'RMCMachinePropBig5',
                      'RMCFiltrationMachineSoloTankWaste', 'RMCBarrelYellow', 'RMCPropFactoryConveyer'],
                     bx0 + 2, by0 + 2, mid_x - 2, mid_y - 2, 28)
        self.scatter(['ComputerPowerMonitoring', 'ComputerAlert', 'ChairOfficeDark', 'CMChairOfficeDark',
                      'RMCMachinePropBig3', 'RMCStool'],
                     mid_x + 2, by0 + 2, bx1 - 2, mid_y - 2, 18)
        self.scatter(['RMCFiltrationMachineSoloTankEmpty', 'RMCBarrelRed', 'RMCBarrelBlack',
                      'RMCMachinePropBig6', 'RMCPropFactoryRoboticArm'],
                     bx0 + 2, mid_y + 2, mid_x - 2, by1 - 2, 22)
        self.scatter(['RMCBedBunk', 'CMChair', 'RMCWaterCooler', 'RMCSofa', 'RMCRackBrown', 'CrateGenericSteel'],
                     mid_x + 2, mid_y + 2, bx1 - 2, by1 - 2, 20)
        for x in range(px0 + 4, px1 - 4, 4):
            self.decal('RMCDecalOilBase', x, py0 + 1, '#FFFFFFC0')
        self.rect(-36, -40, -20, -32, 'FloorSteelMono')
        self.ent('DHControlPointTerminal', (px0 + px1) // 2, py0 - 2, free=True)
        self.lz(-28, -8, 'ЗП-2 Oil Rig (shuttle only)', clear=7)
        # Tanker pontoon EAST — multi-room ops cabin
        tx0, ty0, tx1, ty1 = 4, -22, 44, 2
        self.dry(tx0 - 2, ty0 - 2, tx1 + 2, ty1 + 2)
        self.rect(tx0, ty0, tx1, ty1, 'FloorSteel')
        for x in range(tx0, tx1 + 1):
            for y in (ty0, ty1):
                self.ent('WallReinforced', x, y, free=True)
        for y in range(ty0 + 1, ty1):
            for x in (tx0, tx1):
                self.ent('WallReinforced', x, y, free=True)
        for x in range(px1, tx0):
            self.dry(x, -4, x, -1)
            self.tile(x, -3, 'FloorWood')
            self.tile(x, -2, 'FloorWood')
        sx, sy0, sx1, sy1 = tx0 + 2, ty0 + 2, tx1 - 2, ty1 - 2
        self.rmc_building(sx, sy0, sx1, sy1, hull, 'FloorDark',
                          doors=[(sx, (sy0 + sy1) // 2, 'AirlockGlass')],
                          windows=[(sx + 8, sy1), (sx + 20, sy1), (sx + 30, sy1)])
        split = sx + 18
        for y in range(sy0 + 1, sy1):
            if y not in ((sy0 + sy1) // 2, (sy0 + sy1) // 2 + 1):
                self.ent(hull, split, y, free=True)
        self.rect(sx + 1, sy0 + 1, split - 1, sy1 - 1, 'FloorSteelMono')
        self.rect(split + 1, sy0 + 1, sx1 - 1, sy1 - 1, 'FloorDark')
        self.scatter(['RMCFiltrationMachineSoloTankEmpty', 'RMCBarrelBlack', 'RMCMachinePropBig4',
                      'RMCMachinePropBig7', 'RMCBarrelYellow'],
                     sx + 2, sy0 + 2, split - 2, sy1 - 2, 24)
        self.scatter(['ComputerRadar', 'ChairOfficeDark', 'CMChairOfficeDark', 'RMCMachinePropBig3', 'RMCStool'],
                     split + 2, sy0 + 2, sx1 - 2, sy1 - 2, 16)
        self.ladder(sx + 4, (sy0 + sy1) // 2, 0, 1)
        self.lv_building(1, sx, sy0, sx1, sy1, hull, 'FloorDark',
                         windows=[(sx + 8, sy1), (sx + 20, sy1)])
        for i, proto in enumerate(('ComputerRadar', 'ComputerBroken', 'ComputerRadar', 'ComputerAlert')):
            self.lv_ent(1, proto, sx + 3 + i * 3, sy1 - 3)
            self.lv_ent(1, 'ChairOfficeDark', sx + 3 + i * 3, sy1 - 4)
        # −1 under-platform plant rooms
        self.ladder(px0 + 10, py0 + 4, -1, 0)
        self.lv_building(-1, px0 + 2, py0 + 2, px1 - 2, py1 - 2, 'WallReinforced', 'Plating',
                         lights='Poweredlight')
        mx = (px0 + px1) // 2
        for y in range(py0 + 3, py1 - 2):
            if y % 5:
                self.lv_ent(-1, 'WallReinforced', mx, y)
        for x in range(px0 + 4, mx - 2, 4):
            self.lv_ent(-1, 'RMCFiltrationMachineSoloTankWaste', x, py0 + 5)
            self.lv_ent(-1, 'RMCBarrelBlack', x, py1 - 4)
            self.lv_ent(-1, 'RMCMachinePropBig6', x, (py0 + py1) // 2)
        for x in range(mx + 3, px1 - 3, 4):
            self.lv_ent(-1, 'RMCFiltrationMachineBroken', x, py0 + 6)
            self.lv_ent(-1, 'RMCBarrelYellow', x, py1 - 4)
            self.lv_ent(-1, 'ComputerBroken', x, (py0 + py1) // 2)
        # +2 helideck
        hx0, hy0, hx1, hy1 = -36, -40, -20, -26
        self.ladder(-28, -22, 0, 2)
        self.lv_rect(2, hx0, hy0, hx1, hy1, 'FloorSteelMono')
        for x in range(hx0, hx1 + 1):
            for y in (hy0, hy1):
                self.lv_ent(2, 'Railing', x, y)
        for y in range(hy0 + 1, hy1):
            for x in (hx0, hx1):
                self.lv_ent(2, 'Railing', x, y)
        crane = 'RMCPropVehicleCargoCrane'
        self.lv_ent(2, crane if crane in self.known else 'MachineFrame', -28, -33)
        # Crew bunks stay ON the main deck locker room (no islet / mainland).
        self.ent('DHSpawnPointRepublicInfantry', mid_x + 4, mid_y + 4, free=True)
        self.ent('DHSpawnPointRepublicInfantry', mid_x + 8, mid_y + 4, free=True)
        # Thin shallows + кромка only around steel (still mid-ocean).
        self.shore_rings([
            (px0, py0, px1, py1),
            (-36, -42, -20, py0),
            (tx0, ty0, tx1, ty1),
        ], shallow=8, kromka=2)

    def build(self):
        self.ground()
        # NO roads, NO tunnels — shuttle LZ only. Mid-ocean platform(s) only.
        self.platform_and_tanker()
        self.markers_common('DHWarpPointOilRig', 'DHSectorOilRig', -20, -10)
        self.place_water()
        self.edge()


# --------------------------------------------------------------------------- Forest
class Forest(BaseSector):
    sector_id = 'Forest'
    folder = 'Forest'
    surface_name = 'forest.yml'
    # Surface + cabin/mine roofs (+1); abandoned mine = 2 levels down (−1 / −2).
    levels_meta = {
        1: ('forest_p1.yml', 'Forest Roofs +1'),
        -1: ('forest_m1.yml', 'Forest Mine −1'),
        -2: ('forest_m2.yml', 'Forest Mine −2'),
    }
    seed = 202612214  # bump: walkable roofs + ladder access on outpost/mine
    fill_tile = tb.GRASS
    ambient = '#A8C070FF'

    def ground(self):
        for y in range(tb.Y0, tb.Y1 + 1):
            self.temperate_edge[y] = tb.X1
        for x in range(tb.X0 + 1, tb.X1):
            for y in range(tb.Y0 + 1, tb.Y1):
                n = tb.noise(x, y, 14, 33)
                # Diagonal clearcut scar (overview-visible dirt band SW→NE)
                if abs((x + 40) - (y + 20)) < 10:
                    self.tiles[(x, y)] = tb.DIRT
                elif n > 0.72:
                    self.tiles[(x, y)] = tb.DIRT
                elif n < 0.12:
                    self.tiles[(x, y)] = 'FloorDirt'
                else:
                    self.tiles[(x, y)] = tb.GRASS

    def outpost(self):
        # LARGE abandoned camp NW — Hybrisa office shells + wood floors (brown blobs on overview)
        cabins = [(-90, 10, -60, 40), (-55, 45, -25, 75), (-100, -20, -70, 5)]
        for hx0, hy0, hx1, hy1 in cabins:
            self.rect(hx0 - 2, hy0 - 2, hx1 + 2, hy1 + 2, tb.DIRT)
            self.rmc_building(hx0, hy0, hx1, hy1, 'RMCWallHybrisaOffice', 'FloorWood',
                              doors=[((hx0 + hx1) // 2, hy0, 'AirlockGlass')],
                              windows=[(hx0 + 4, hy1), (hx1 - 4, hy1)], roof=True,
                              interior=['RMCBedBunk', 'RMCBarrelBlack', 'Girder', 'CrateGenericSteel',
                                        'RMCBarrelFire', 'ComputerBroken', 'RMCPropSlotmachinebroken'])
        # Walkable roofs + ladder access (Terminus / village pattern; roofs always on buildings).
        self.house_roofs(cabins, z1=1, z2=None)
        self.ent('DHControlPointForest', -72, 20, free=True)
        self.ent('DHFlagRepublicPlanted', -71, 20, free=True)
        self.lz(-110, 55, 'LZ Forest Clearing', clear=8)
        self.ent('DHSpawnPointRepublicInfantry', -80, 25, free=True)
        self.ent('DHSpawnPointRepublicInfantry', -75, 25, free=True)
        self.ent('DHSpawnPointRepublicInfantry', -85, -5, free=True)
        # Huge logging yard — plating + dirt so overview shows grey/brown scar mid-map
        self.rect(-10, -30, 70, 40, tb.DIRT)
        self.rect(0, -20, 60, 30, 'Plating')
        self.scatter(['RMCBarrelBlack', 'RMCBarrelYellow', 'RMCBarrelBrown', 'CrateGenericSteel',
                      'Girder', 'RMCBarrelFire', 'RMCMachinePropBig1', 'RMCMachinePropBig2'],
                     2, -18, 58, 28, 48)
        for proto, dx, dy in (
            ('ComputerBroken', 10, 0), ('RMCPropPowerTransformer', 28, 4),
            ('RMCFiltrationMachineBroken', 20, 10), ('RMCFiltrationMachineABroken', 40, 8),
            ('RMCFiltrationSedimentationTankBroken', 50, 14), ('RMCBarrelPileYard', 18, 16),
            ('RMCContainerBlueLeft', 8, 4), ('RMCContainerRedLeft', 52, 0),
            ('FloraTreeStumpConifer', 55, -10), ('RMCPropDropshipdamage', 30, -15),
            ('RMCFiltrationDistributionDamaged', 24, 18), ('RMCPropVehicleBoxVanMining', 12, -8),
            ('RMCPropFactoryRoboticArm', 35, 5), ('RMCMachinePropBig5', 45, -5),
        ):
            self.ent(proto, dx, dy, free=True)

    def abandoned_mine(self):
        # Mine complex SE — large headframe + long −1/−2 workings (more abandoned).
        mx, my = 56, -48
        self.rect(mx - 24, my - 20, mx + 28, my + 22, tb.DIRT)
        self.rect(mx - 18, my - 14, mx + 22, my + 16, 'Plating')
        self.rmc_building(mx - 10, my - 10, mx + 10, my + 10, 'RMCWallHybrisaEngi', 'Plating',
                          doors=[(mx, my - 10, 'AirlockGlass')], roof=True,
                          interior=['RMCMachinePropBig3', 'RMCMachinePropBig4', 'RMCBarrelBlack',
                                    'RMCPropPowerTransformer', 'ComputerBroken'])
        self.rmc_building(mx + 14, my - 8, mx + 28, my + 14, 'RMCWallHybrisaEngiReinforced', 'Plating',
                          doors=[(mx + 14, my + 3, 'AirlockGlass')], roof=True,
                          interior=['RMCFiltrationMachineSoloTankWaste', 'Girder', 'RMCBarrelYellow'])
        # Roof decks on headframe + shop (ladder access like Terminus towers).
        self.house_roofs([(mx - 10, my - 10, mx + 10, my + 10), (mx + 14, my - 8, mx + 28, my + 14)],
                         z1=1, z2=None)
        self.ent('SignDanger', mx + 5, my - 11, free=True)
        self.scatter(['RMCBarrelBlack', 'RMCBarrelYellow', 'Girder', 'CrateGenericSteel',
                      'RMCBarrelFire'], mx - 22, my - 18, mx + 26, my + 20, 28)
        for proto, dx, dy in (('RMCPropPowerTransformer', 8, -2), ('ComputerBroken', -3, 3),
                              ('RMCFiltrationMachineSoloTankWaste', 6, 4),
                              ('RMCPropVehicleLongTruckMining', -10, 8)):
            self.ent(proto, mx + dx, my + dy, free=True)
        self.ladder(mx, my, -2, 0)
        # −1: long gallery + west drift + ore bay
        self.lv_building(-1, mx - 22, my - 14, mx + 22, my + 16, 'WallRock', 'FloorAsteroidSand',
                         doors=[(mx, my - 14, 'AirlockGlass')], lights='AlwaysPoweredWallLight')
        for i in range(18):
            self.lv_ent(-1, self.rng.choice(['RMCBarrelBlack', 'CrateGenericSteel', 'Girder',
                                            'RMCBarrelYellow', 'RMCBarrelFire']),
                        mx - 18 + (i % 6) * 6, my - 8 + (i // 6) * 6)
        for x in range(mx - 18, mx + 18, 3):
            self.lv_ent(-1, 'Rack', x, my + 14)
        self.lv_ent(-1, 'ComputerBroken', mx - 10, my + 4)
        self.lv_ent(-1, 'RMCPropPowerTransformer', mx + 12, my - 4)
        self.lv_building(-1, mx - 44, my - 6, mx - 24, my + 10, 'WallRock', 'FloorAsteroidSand',
                         doors=[(mx - 24, my + 2, 'AirlockGlass')], lights='AlwaysPoweredWallLight')
        self.scatter(['RMCBarrelBlack', 'Girder', 'CrateGenericSteel'], mx - 42, my - 4, mx - 26, my + 8, 12)
        # −2: deeper twin chambers + collapsed spur
        self.lv_building(-2, mx - 16, my - 10, mx + 16, my + 12, 'WallRockSand', 'FloorAsteroidSand',
                         doors=[(mx, my - 10, 'AirlockGlass')], lights='AlwaysPoweredWallLight')
        for proto, dx, dy in (('Girder', -8, 0), ('Girder', 8, 2), ('RMCBarrelFire', 2, -2),
                              ('CrateGenericSteel', -2, 4), ('RMCBoulderLarge', 4, 0),
                              ('RMCBarrelBlack', -10, 2), ('Girder', 10, -4), ('RMCBarrelYellow', 0, 6),
                              ('RMCFiltrationMachineABroken', -4, 6), ('ComputerBroken', 6, 8)):
            self.lv_ent(-2, proto, mx + dx, my + dy)
        self.lv_building(-2, mx + 18, my - 6, mx + 36, my + 10, 'WallRockSand', 'FloorAsteroidSand',
                         doors=[(mx + 18, my + 2, 'AirlockGlass')], lights='AlwaysPoweredWallLight')
        self.scatter(['Girder', 'RMCBarrelBlack', 'CrateGenericSteel', 'RMCBoulderLarge'],
                     mx + 20, my - 4, mx + 34, my + 8, 14)
        self.lv_building(-2, mx - 36, my - 4, mx - 18, my + 8, 'WallRockSand', 'FloorAsteroidSand',
                         doors=[(mx - 18, my + 2, 'AirlockGlass')], lights='AlwaysPoweredWallLight')
        self.scatter(['Girder', 'RMCBarrelFire', 'CrateGenericSteel'], mx - 34, my - 2, mx - 20, my + 6, 10)

    def build(self):
        self.ground()
        # ZERO paved roads / tunnels — dirt footpads only.
        self.rect(-62, 22, -44, 24, tb.DIRT)
        self.rect(48, -52, 64, -50, tb.DIRT)
        self.outpost()
        self.abandoned_mine()
        self.markers_common('DHWarpPointForest', 'DHSectorForest', -52, 30)
        self.scrub_forest(n=1400)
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
    seed = 202612214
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
        # Linear street village along E–W dirt lane + farm plots S. Roofs on EVERY house.
        # Church (taller +2) west, barn east, cottages along street — not a U of grey boxes.
        street_y = 4
        self.rect(-70, street_y - 1, 70, street_y + 2, tb.DIRT)
        self.rect(-4, -50, 0, street_y, tb.DIRT)  # lane to southern fields
        # Farm plots (dirt rectangles) — distinct overview texture
        for fx0, fy0, fx1, fy1 in ((-60, -48, -20, -20), (10, -52, 50, -24), (-30, -70, 10, -54)):
            self.rect(fx0, fy0, fx1, fy1, 'FloorDirt')
            for x in range(fx0 + 2, fx1 - 1, 4):
                for y in range(fy0 + 2, fy1 - 1, 3):
                    if self.rng.random() < 0.35:
                        self.decal('DirtLight', x, y)
        # Bigger houses (overview: clear brown FloorWood blocks along street)
        houses = [
            (-80, 12, -56, 32), (-48, 14, -24, 34), (-16, 12, 8, 32), (16, 14, 40, 36),
            (48, 12, 72, 34), (80, 14, 104, 36),
            (-72, -28, -48, -8), (-40, -30, -16, -10), (0, -28, 24, -8), (40, -30, 64, -10),
            (72, -28, 96, -6),
        ]
        church = (-20, 40, 20, 72)   # FloorWhite — overview bright block
        barn = (70, -40, 110, -8)
        for hx0, hy0, hx1, hy1 in houses:
            self.rmc_building(hx0, hy0, hx1, hy1, 'RMCWallHybrisaOffice', 'FloorWood',
                              doors=[((hx0 + hx1) // 2, hy0 if hy0 > street_y else hy1, 'AirlockGlass')],
                              windows=[(hx0 + 3, hy1), (hx1 - 3, hy1)], roof=True,
                              interior=['RMCBedBunk', 'Chair', 'RMCPropFireHydrantRed', 'CrateGenericSteel'])
        self.rmc_building(*church, 'RMCWallHybrisa', 'FloorWhite',
                          doors=[(0, 40, 'AirlockGlass')],
                          windows=[(-10, 72), (0, 72), (10, 72)], roof=True,
                          interior=['Chair', 'RMCBedBunk', 'RMCConcreteStatue'])
        self.rmc_building(*barn, 'RMCWallHybrisaEngi', 'FloorPlanetDirt',
                          doors=[(70, -20, 'AirlockGlass'), (70, -21, 'AirlockGlass')],
                          windows=[(110, -30), (110, -16)], roof=True,
                          interior=['RMCPropVehicleLongTruckBrown', 'RMCBarrelYellow', 'CrateGenericSteel',
                                    'RMCMachinePropBig1'])
        self.ent('RMCPropVehicleLongTruckBrown', 88, -24, free=True)
        self.ent('RMCPropHybrisaPole', 0, 8, free=True)
        self.ent('RMCPropHybrisaPole', 40, 8, free=True)
        # Church first so +2 steeple deck lands on it
        self.house_roofs([church] + houses + [barn], z1=1, z2=2)
        self.ent('DHControlPointVillage', 0, 36, free=True)
        self.ent('DHSpawnPointRepublicInfantry', -58, 14, free=True)
        self.ent('DHSpawnPointRepublicInfantry', 12, 14, free=True)
        self.lz(-40, 56, 'LZ Village Field', clear=8)

    def crash(self):
        # Crash scar SE of village — burnt furrow, not a second grey box cluster.
        cx, cy = 40, -64
        for x in range(cx - 8, cx + 28):
            for y in range(cy - 3, cy + 4):
                self.tile(x, y, 'FloorPlanetDirt')
                self.res.add((x, y))
                if self.rng.random() < 0.4:
                    self.decal('burnt' + str(self.rng.randint(1, 4)), x, y, '#FFFFFFC0')
        for proto, dx, dy in (('ComputerBroken', 0, 0), ('Girder', 4, 1), ('Girder', 8, -1),
                              ('RMCBarrelFire', -2, 2), ('CrateGenericSteel', 12, 0),
                              ('CrateFoodMRE', 14, 1), ('RMCPropDropshipdamage', 6, 0)):
            self.ent(proto, cx + dx, cy + dy, free=True)

    def build(self):
        self.ground()
        # Dirt tracks only — ZERO paved roads / edge tunnels.
        self.village()
        self.crash()
        self.markers_common('DHWarpPointFieldVillage', 'DHSectorFieldVillage', 0, 40)
        self.scrub_forest(n=400)
        self.edge()


# --------------------------------------------------------------------------- DesertRls
class DesertRls(BaseSector):
    sector_id = 'DesertRls'
    folder = 'DesertRls'
    surface_name = 'desert_rls.yml'
    levels_meta = {1: ('desert_rls_p1.yml', 'Desert RLS +1')}
    seed = 202612215

    def ground(self):
        for x in range(tb.X0 + 1, tb.X1):
            for y in range(tb.Y0 + 1, tb.Y1):
                n = tb.noise(x, y, 18, 55)
                # Dune stripes (overview-visible banding)
                if (x + y * 2) % 37 < 6:
                    self.tiles[(x, y)] = 'FloorLowDesert'
                elif n > 0.72:
                    self.tiles[(x, y)] = 'FloorDesert'
                elif n < 0.18:
                    self.tiles[(x, y)] = 'FloorLowDesert'
                else:
                    self.tiles[(x, y)] = tb.SAND
                if n > 0.88 and x > 40:
                    self.ent(tb.ROCK, x, y)

    def rls_site(self):
        # LARGE SE research compound + big dish pads (overview: dark block + bright mono rings)
        x0, y0, x1, y1 = 20, -50, 90, 10
        self.fence_rect(x0 - 2, y0 - 2, x1 + 2, y1 + 2,
                        gates=[(x0 - 2, -20), (x0 - 2, -19)])
        self.rect(x0, y0, x1, y1, CONCRETE)
        self.rect(x0 + 2, y0 + 2, x1 - 2, y1 - 2, 'FloorDark')
        self.rmc_building(x0 + 4, y0 + 4, x0 + 40, y1 - 4, 'RMCWallHybrisaResearch', 'FloorDark',
                          doors=[(x0 + 20, y0 + 4, 'DHAirlockRepublicGlassLocked')],
                          windows=[(x0 + 12, y1 - 4), (x0 + 24, y1 - 4), (x0 + 32, y1 - 4)],
                          interior=['ComputerRadar', 'ComputerAlert', 'ChairOfficeDark',
                                    'RMCMachinePropBig1', 'RMCMachinePropBig2', 'RMCBarrelBlack'])
        for i, p in enumerate(('ComputerRadar', 'ComputerRadar', 'ComputerAlert', 'ComputerBroken')):
            self.grid(p, x0 + 8 + i * 4, y1 - 8)
            self.ent('ChairOfficeDark', x0 + 8 + i * 4, y1 - 9)
        self.ent('DHControlPointRadar', x0 + 10, y0 + 10)
        self.ent('DHCommsRelayRepublic', x1 - 12, y0 + 8, free=True)
        self.rect(x1 - 16, y1 - 16, x1 - 4, y1 - 4, 'FloorSteelMono')
        self.ent('DHLightPostGrid', x1 - 10, y1 - 10, name='comms_mast_predeploy:DesertRls', free=True)
        # Huge dish ring (overview: bright FloorSteelMono circles W of compound)
        cx, cy = -20, -20
        for i in range(10):
            ang = i * math.pi / 5
            dx, dy = int(32 * math.cos(ang)), int(24 * math.sin(ang))
            self.rect(cx + dx - 4, cy + dy - 4, cx + dx + 4, cy + dy + 4, 'FloorSteelMono')
            self.ent('ComputerRadar', cx + dx, cy + dy, free=True)
            self.ent('RMCPropHybrisaPole', cx + dx + 2, cy + dy + 2, free=True)
        self.ladder(x0 + 10, y0 + 12, 0, 1)
        self.lv_building(1, x0 + 8, y0 + 8, x0 + 36, y1 - 8, 'RMCWallHybrisaResearch', 'FloorDark',
                         windows=[(x0 + 16, y1 - 8), (x0 + 28, y1 - 8)])
        self.lv_ent(1, 'ComputerRadar', x0 + 16, y1 - 10)
        self.lz(50, -70, 'LZ Desert Approach', clear=8)
        self.ent('DHSpawnPointRepublicInfantry', x0 + 12, y0 + 12, free=True)
        self.ent('DHSpawnPointRepublicInfantry', x0 + 18, y0 + 12, free=True)

    def build(self):
        self.ground()
        # Approach ONLY from MB via W tunnel mouth. Dirt track to SE site — NOT a paved
        # Foothills↔Desert highway (west edge faces Foothills; keep grey pavement tiny).
        self.rect(tb.X0 + 16, 54, tb.X0 + 28, 58, tb.SAND)  # clear only
        self.rect(tb.X0 + 28, -24, 22, -16, tb.DIRT)  # dirt toward SE compound
        self.rls_site()
        self.tunnels(GRAPH['DesertRls'], approach_tile=tb.DIRT, approach_len=6)
        self.markers_common('DHWarpPointDesertRls', 'DHSectorDesertRls', 40, -20)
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
    seed = 202612217  # bump: partitioned RuCM battery interiors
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
        # Long E–W gallery with real RuCM multi-room interiors (gun / CIC / ammo / barracks).
        x0, y0, x1, y1 = -60, 36, 80, 90
        wall = 'RMCWallHybrisaHull'
        self.rect(x0 - 4, y0 - 6, x1 + 4, y0 - 1, tb.DIRT)
        self.rect(x0, y0, x1, y1, 'FloorSteel')
        self.rmc_building(x0, y0, x1, y1, wall, 'FloorSteel',
                          doors=[(-18, y0, 'DHAirlockRepublicGlassLocked'),
                                 (-17, y0, 'DHAirlockRepublicGlassLocked'),
                                 (40, y0, 'DHAirlockRepublicGlassLocked')],
                          windows=[(x0 + 20, y1), (0, y1), (40, y1), (x1 - 20, y1)],
                          window='RMCWindowHybrisaReinforced')
        # Vertical partitions → four rooms
        for px in (-10, 20, 50):
            for y in range(y0 + 1, y1):
                if y not in (y0 + 8, y0 + 9):
                    self.ent(wall, px, y, free=True)
        # Floors per room (overview-readable)
        self.rect(x0 + 1, y0 + 1, -11, y1 - 1, 'FloorSteelMono')   # west guns
        self.rect(-9, y0 + 1, 19, y1 - 1, 'FloorDark')             # CIC
        self.rect(21, y0 + 1, 49, y1 - 1, 'FloorSteel')            # ammo
        self.rect(51, y0 + 1, x1 - 1, y1 - 1, 'FloorWood')         # barracks
        # Gun room interiors
        self.scatter(['RMCMachinePropBig1', 'RMCMachinePropBig2', 'RMCBarrelBlack', 'RMCRackBrown',
                      'CMChair', 'RMCStool'],
                     x0 + 2, y0 + 2, -12, y1 - 2, 36)
        for gx in (-40, -28):
            self.ent('DHHeavyGunBreech400', gx, y0 + 14, tb.R90)
            self.ent('DHHeavyGunBarrel400', gx - 1, y0 + 14, tb.R90)
        # CIC
        self.scatter(['ComputerRadar', 'ComputerAlert', 'ChairOfficeDark', 'CMChairOfficeDark',
                      'RMCMachinePropBig3', 'RMCWaterCooler', 'Table'],
                     -8, y0 + 2, 18, y1 - 2, 28)
        self.ent('DHComputerAntiOrbital', 8, y0 + 20, tb.R180,
                 comps=['    - type: ApcPowerReceiver', '      powerLoad: 50',
                        '    - type: DHControlPointPowered', '      point: pko'])
        self.ent('ChairOfficeDark', 8, y0 + 21)
        self.ent('DHControlPointAntiOrbital', -4, y0 + 24)
        self.ent('DHCommsRelayRepublic', -6, y0 + 6, free=True)
        # Ammo magazine
        self.scatter(['RMCBarrelYellow', 'RMCBarrelRed', 'RMCRackBrown', 'CrateGenericSteel',
                      'RMCMachinePropBig4', 'RMCBarrelBlack'],
                     22, y0 + 2, 48, y1 - 2, 34)
        for i, s in enumerate(['HighExplosive', 'ArmorPiercing', 'Incendiary']):
            self.ent('DHHeavyShell400' + s, 28 + i, y0 + 10)
            self.ent('DHHeavyShell400' + s, 36 + i, y0 + 10)
            self.ent('DHHeavyShell400' + s, 28 + i, y0 + 30)
        # Barracks / lounge
        self.scatter(['RMCBedBunk', 'RMCBedBunkBlue', 'CMChair', 'CMChairComfy', 'RMCSofa',
                      'RMCCouchMid', 'RMCWaterCooler', 'RMCPlanter', 'RMCBeerCooler'],
                     52, y0 + 2, x1 - 2, y1 - 2, 40)
        self.rect(x1 + 4, y0 + 2, x1 + 14, y0 + 12, 'FloorSteelMono')
        self.ent('DHLightPostGrid', x1 + 9, y0 + 7, name='comms_mast_predeploy:FoothillsPko', free=True)
        self.ladder(-28, y0 + 6, -1, 0)
        self.lv_building(-1, -40, y0 + 2, -8, y0 + 22, 'WallReinforced', 'FloorDark',
                         lights='Poweredlight')
        for x in range(-38, -10, 3):
            self.lv_ent(-1, 'RMCRackBrown' if 'RMCRackBrown' in self.known else 'Rack', x, y0 + 18)
            self.lv_ent(-1, 'RMCBarrelBlack', x, y0 + 8)
            self.lv_ent(-1, 'CrateGenericSteel', x, y0 + 12)
        self.ladder(0, y0 + 6, 0, 1)
        self.lv_building(1, x0 + 2, y0 + 2, x1 - 2, y1 - 2, wall, 'FloorDark',
                         windows=[(x0 + 12, y1 - 2), (0, y1 - 2), (40, y1 - 2), (x1 - 12, y1 - 2)])
        for x in range(x0 + 8, x1 - 8, 8):
            self.lv_ent(1, 'ComputerRadar', x, y1 - 4)
            self.lv_ent(1, 'ChairOfficeDark', x, y1 - 5)
        self.lv_ent(1, 'DHHeavyGunBreech400', 12, y0 + 12, tb.R90)
        self.lz(-48, 20, 'LZ Foothills', clear=8)
        self.ent('DHSpawnPointRepublicAntiAir', -24, y0 + 4, free=True)
        self.ent('DHSpawnPointRepublicInfantry', -20, y0 + 4, free=True)
        self.ent('DHSpawnPointRepublicInfantry', 56, y0 + 10, free=True)

    def build(self):
        self.ground()
        # ONLY S→MilitaryBase. Dirt spur + tiny tunnel mouth — NO asphalt, NO E Desert link.
        self.rect(-38, tb.Y0 + 16, -30, 36, tb.DIRT)
        self.pko_battery()
        self.tunnels(GRAPH['FoothillsPko'], approach_tile=tb.DIRT, approach_len=6)
        self.markers_common('DHWarpPointFoothillsPko', 'DHSectorFoothillsPko', -34, 50)
        self.scrub_desert(n=360)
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
    seed = 202612217
    ambient = '#A89888FF'
    fill_tile = tb.DIRT

    def ground(self):
        for x in range(tb.X0 + 1, tb.X1):
            for y in range(tb.Y0 + 1, tb.Y1):
                n = tb.fbm(x, y, 77)
                # Thick red ridge bands (overview-visible red stripes)
                if abs(y - 40) < 12 and x > -20:
                    self.tiles[(x, y)] = 'FloorAsteroidSandRed'
                elif abs(x + 40) < 14 and y < 30:
                    self.tiles[(x, y)] = 'FloorAsteroidSandRed'
                elif n > 0.55:
                    self.tiles[(x, y)] = 'FloorAsteroidSandRed'
                elif n > 0.35:
                    self.tiles[(x, y)] = tb.DIRT
                else:
                    self.tiles[(x, y)] = tb.SAND
                if n > 0.62 and abs(x) > 6 and abs(y) > 6:
                    if self.rng.random() < 0.55:
                        self.ent(tb.ROCK, x, y)

    def paths_and_zp1(self):
        # Snake dirt trails + saddle ЗП-1 NW of center + caves both flanks. ZERO asphalt/tunnels.
        self.mountain_trails(width=3)
        # Extra ridge trail toward NW saddle
        self.rect(-60, 20, -8, 22, tb.DIRT)
        self.rect(-48, 22, -46, 56, tb.DIRT)
        kept = []
        for e in self.ents:
            ex, ey = math.floor(e[1]), math.floor(e[2])
            if e[0] == tb.ROCK and self.tiles.get((ex, ey)) == tb.DIRT:
                self.occ.discard((ex, ey))
                continue
            kept.append(e)
        self.ents = kept

        # LARGE NW saddle pad (overview: big concrete/dark block)
        self.rect(-80, 40, -20, 88, CONCRETE)
        self.rect(-72, 48, -28, 80, 'FloorDark')
        self.lz(-50, 64, 'ЗП-1 Горный перевал', clear=7)
        self.ent('DHControlPointMountains', -50, 84, free=True)
        # Observation bunker — Hybrisa hull
        self.rmc_building(-70, 90, -30, 118, 'RMCWallHybrisaHull', 'FloorSteel',
                          doors=[(-50, 90, 'AirlockGlass')],
                          windows=[(-64, 118), (-50, 118), (-36, 118)],
                          interior=['ComputerRadar', 'ChairOfficeDark', 'RMCMachinePropBig1'])
        self.ladder(-66, 100, 0, 2)
        for z in (1, 2):
            self.lv_building(z, -70, 90, -30, 118, 'RMCWallHybrisaHull', 'FloorDark',
                             windows=[(-64, 118), (-50, 118), (-36, 118)])
        self.lv_ent(2, 'ComputerRadar', -40, 114)
        self.lv_ent(2, 'ChairOfficeDark', -40, 113)
        # Cave system −1/−2: west mouth under saddle + east ridge cave
        self.ladder(-40, 54, -2, 0)
        self.lv_building(-1, -60, 40, -28, 66, 'WallRockSand', 'FloorAsteroidSand',
                         doors=[(-44, 40, 'AirlockGlass')], lights='AlwaysPoweredWallLight')
        self.scatter(['RMCBarrelBlack', 'RMCBarrelYellow', 'CrateGenericSteel', 'Girder'],
                     -58, 42, -30, 64, 20)
        self.lv_ent(-1, 'RMCFiltrationMachineBroken', -48, 52)
        self.lv_building(-1, 20, -20, 48, 8, 'WallRock', 'FloorAsteroidSand',
                         doors=[(20, -6, 'AirlockGlass')], lights='AlwaysPoweredWallLight')
        self.ladder(28, -6, -1, 0)
        self.lv_building(-2, -52, 44, -24, 62, 'WallRockSand', 'FloorAsteroidSand',
                         doors=[(-38, 44, 'AirlockGlass')], lights='AlwaysPoweredWallLight')
        for proto, dx, dy in (('Girder', -4, 0), ('Girder', 4, 2), ('RMCBarrelFire', 0, 2),
                              ('RMCBoulderLarge', 6, -2), ('CrateGenericSteel', -6, 2),
                              ('RMCBarrelBlack', 2, -2), ('RMCFiltrationMachineABroken', -2, 2),
                              ('ComputerBroken', 4, 4)):
            self.lv_ent(-2, proto, -38 + dx, 52 + dy)
        # Second −2 pocket under east cave
        self.lv_building(-2, 24, -16, 44, 4, 'WallRockSand', 'FloorAsteroidSand',
                         doors=[(24, -6, 'AirlockGlass')], lights='AlwaysPoweredWallLight')
        self.scatter(['Girder', 'RMCBarrelBlack', 'RMCBoulderLarge'], 26, -14, 42, 2, 10)
        self.ent('DHSpawnPointRepublicInfantry', -48, 78, free=True)
        self.ent('DHSpawnPointRepublicInfantry', -42, 78, free=True)

    def build(self):
        self.ground()
        # Trails + caves only — ZERO paved roads / edge tunnels.
        self.paths_and_zp1()
        self.markers_common('DHWarpPointMountains', 'DHSectorMountains', -44, 64)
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

    deep, shallow = (28, 55, 105), (95, 165, 185)
    for (x, y), t in m.tiles.items():
        put(x, y, colors.get(t, (90, 90, 90)))
    for (x, y) in m.water:
        put(x, y, deep if m.water[x, y] else shallow)
    for e in m.ents:
        proto, x, y = e[0], math.floor(e[1]), math.floor(e[2])
        if 'Wall' in proto or proto.startswith('DHWorldEdge') or proto == tb.ROCK:
            put(x, y, (35, 35, 40))
        elif 'Tunnel' in proto or 'Sector' in proto:
            put(x, y, (40, 200, 255))
        elif 'LandingZone' in proto or 'ControlPoint' in proto:
            put(x, y, (255, 50, 50))
        elif 'Water' in proto:
            if 'Deep' in proto:
                put(x, y, deep)
            else:
                put(x, y, shallow if m.water.get((x, y)) is False or 'Shallow' in proto or 'Shore' in proto else deep)
    img.save(path)
    print('preview:', path, img.size)


def build_one(name, known, tiles, preview_dir=None):
    cls = BUILDERS[name]
    sc.setup_bounds(SIZE, SIZE)
    m = cls(known)
    m.build()
    # Terminus-style walkable decks + exterior ladders when +1 and +2 exist (game_roofs needs levels[2]).
    if 1 in m.levels_meta and 2 in m.levels_meta and hasattr(m, 'game_roofs'):
        m.game_roofs()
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
