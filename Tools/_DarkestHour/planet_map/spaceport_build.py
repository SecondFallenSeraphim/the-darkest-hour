#!/usr/bin/env python3
"""
DarkestHour: генератор секторной карты «Космопорт» (ЗП-3) для Осады multi-map.

Паттерн как у Terminus / terminus3: поверхность + Z (−1 топливный склад, +1 эстакада/ангары,
+2 диспетчерская). Дороги к краям и тоннели-порталы шириной 10 тайлов для стыковки с соседними
секторами (граф — отдельно). Фокус Империи: ЗП-3 на ВПП.

Запуск из корня репозитория:
  python3 Tools/_DarkestHour/planet_map/spaceport_build.py
  python3 Tools/_DarkestHour/planet_map/spaceport_build.py --preview /tmp/spaceport.png

Пишет Resources/Maps/_DarkestHour/Assault/Sectors/spaceport{,_m1,_p1,_p2}.yml.
Детерминирован: повторный запуск даёт ту же карту.
"""
from __future__ import annotations

import argparse
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import terminus_build as tb  # noqa: E402
import terminus3_build as t3  # noqa: E402

# 256×256, кратно чанкам 16×16; космодром в центре, тоннели на краях.
W, H = 256, 256
OUT = os.path.join(tb.ROOT, 'Resources/Maps/_DarkestHour/Assault/Sectors')

# HARD rebuild: E–W runway (was N–S) + multi-wing Hybrisa terminal north + hangars west.
# Overview must clearly differ from prior centered grey pad.
PAD = (-112, -40, 112, 16)        # very wide E–W runway (was N–S centered pad)
ZP3 = (0, -12)                    # ЗП-3 on runway centerline
TERMINAL = (-56, 22, 56, 88)      # large multi-room terminal N of runway
TOWER = (64, 28, 96, 70)          # tower NE of terminal
HANGAR_A = (-122, -28, -80, 18)
HANGAR_B = (-122, 26, -80, 78)
FUEL_YARD = (70, -90, 118, -50)
CARGO = (-60, -100, 48, -56)
FUEL_BUNKER = (76, -86, 112, -54)

# Road policy: ONLY Spaceport ↔ MilitaryBase (no N Desert / S Village tunnels).
TUNNELS = (
    ('W', 'MilitaryBase', -26),
)

# Vendored _RMC14 interior kit (CC-BY-SA lineage) — real room furniture, not wall-only.
RMC_INTERIOR = [
    'CMChair', 'CMChairComfy', 'CMChairComfyBlue', 'CMChairOfficeDark', 'RMCStool',
    'RMCBenchLeft', 'RMCBenchRight', 'RMCSofa', 'RMCSofaBlack', 'RMCCouchMid', 'RMCCouchEnd',
    'RMCBedBunk', 'RMCBedBunkBlue', 'RMCWaterCooler', 'RMCPlanter',
    'RMCMachinePropBig1', 'RMCMachinePropBig2', 'RMCMachinePropBig3', 'RMCMachinePropBig4',
    'RMCBarrelBlack', 'RMCBarrelYellow', 'RMCRackBrown', 'RMCCarpetBlue1', 'RMCCarpetBeige1',
]

TUNNEL_WIDTH = 10
TUNNEL_DEPTH = 14

# 5 Z: −1 fuel, 0 apron, +1 mezzanine, +2 tower, +3 cupola
LEVEL_FILES = {
    -1: ('spaceport_m1.yml', 'Spaceport −1'),
    1: ('spaceport_p1.yml', 'Spaceport +1'),
    2: ('spaceport_p2.yml', 'Spaceport +2'),
    3: ('spaceport_p3.yml', 'Spaceport +3'),
}


def setup_bounds():
    tb.X0, tb.X1 = -W // 2, W // 2 - 1
    tb.Y0, tb.Y1 = -H // 2, H // 2 - 1


class SpaceportMap(t3.Map3):
    """Сектор космопорта: пустынное плато + ВПП + терминал / ангары / башня / бункер."""

    def __init__(self, known):
        super().__init__(known)
        self.rng = random.Random(20261230)  # bump seed — new terrain + layout
        # +3 cupola (Map3 only preallocates −2…+2)
        self.levels[3] = tb.Level()
        # Нет умеренной зоны — весь сектор пустынный (песчаные бури).
        self.temperate_edge = {y: tb.X0 for y in range(tb.Y0, tb.Y1 + 1)}

    def weather_free_areas(self):
        return []

    def _wall(self, *cands):
        for c in cands:
            if c in self.known:
                return c
        return 'WallReinforced'

    def _win(self, *cands):
        for c in cands:
            if c in self.known:
                return c
        return 'ReinforcedWindow'

    def furnish(self, x0, y0, x1, y1, kit, n=None):
        """Dense RuCM interior placement inside a room (license: repo _RMC14)."""
        kit = [p for p in kit if p in self.known]
        if not kit:
            return
        n = n if n is not None else max(6, (x1 - x0) * (y1 - y0) // 10)
        self.scatter(kit, x0, y0, x1, y1, n)

    # ---------- рельеф ----------

    def ground(self):
        for x in range(tb.X0 + 1, tb.X1):
            for y in range(tb.Y0 + 1, tb.Y1):
                n = tb.noise(x, y, 21, 53)
                # Horizontal dune bands (overview-visible — different from old isotropic noise)
                if (y + 80) % 29 < 5:
                    self.tiles[(x, y)] = 'FloorLowDesert'
                elif n > 0.7:
                    self.tiles[(x, y)] = 'FloorDesert'
                elif n < 0.2:
                    self.tiles[(x, y)] = 'FloorLowDesert'
                else:
                    self.tiles[(x, y)] = tb.SAND
        # Rock ridge along NORTH edge (was east) — silhouette change
        for y in range(tb.Y1 - 18, tb.Y1 - 2):
            for x in range(tb.X0 + 8, tb.X1 - 8):
                if tb.noise(x, y, 9, 91) > 0.52 and (x, y) not in self.res:
                    self.ent(tb.ROCK, x, y)

    def nature(self):
        desert = [f for f in ('RMCGrassDesert', 'RMCGrassDesertHeavy', 'RMCCacti1', 'RMCCactus',
                              'RMCTreeJoshua', 'RMCBoulderLarge') if f in self.known]
        for _ in range(480):
            x = self.rng.randint(tb.X0 + 4, tb.X1 - 4)
            y = self.rng.randint(tb.Y0 + 4, tb.Y1 - 4)
            if (x, y) in self.res or (x, y) in self.occ:
                continue
            if desert and self.rng.random() < 0.55:
                self.ent(self.rng.choice(desert), x, y)
            else:
                self.decal(self.rng.choice(['Rock01', 'Rock02', 'Rock04', 'DirtMedium']), x, y)

    # ---------- дороги и тоннели ----------

    def roads(self):
        # Service ring on E–W apron + short W asphalt to MB tunnel only.
        x0, y0, x1, y1 = PAD
        self.rect(x0 - 2, y1 + 1, x1 + 2, y1 + 3, 'RMCFloorAsphalt')
        self.rect(x0 - 2, y0 - 3, x0 - 1, y1 + 3, 'RMCFloorAsphalt')
        self.rect(x1 + 1, y0 - 3, x1 + 2, y1 + 3, 'RMCFloorAsphalt')
        self.rect(x0 - 2, y0 - 3, x1 + 2, y0 - 1, 'RMCFloorAsphalt')
        self.rect(tb.X0 + 16, -30, x0 - 2, -22, 'RMCFloorAsphalt')
        # Runway centerline E–W (overview: dark stripe through apron)
        self.rect(x0 + 4, (y0 + y1) // 2 - 2, x1 - 4, (y0 + y1) // 2 + 2, 'FloorDark')
        for x in range(x0, x1, 20):
            self.post(x, y1 + 2)

    def tunnel(self, edge, neighbor, center):
        """Коридор 10 тайлов + маркеры стыка. Тоннель только на Z0."""
        half = TUNNEL_WIDTH // 2
        if edge == 'W':
            x_end = tb.X0 + 1
            x_inner = x_end + TUNNEL_DEPTH
            y0, y1 = center - half, center + half - 1
            self.rect(x_end, y0, x_inner, y1, 'FloorConcreteMono')
            # Short asphalt only to runway west edge (MB link) — no full-map highway
            self.rect(x_inner, y0, min(PAD[0] - 4, x_inner + 24), y1, 'RMCFloorAsphalt')
            for y in (y0 - 1, y1 + 1):
                for x in range(x_end, x_inner + 1):
                    self.ent('WallReinforced', x, y)
            mouth_x, mouth_y = x_end + 2, center
            sign_x, sign_y = x_inner - 1, center
        elif edge == 'E':
            x_end = tb.X1 - 1
            x_inner = x_end - TUNNEL_DEPTH
            y0, y1 = center - half, center + half - 1
            self.rect(x_inner, y0, x_end, y1, 'FloorConcreteMono')
            self.rect(PAD[2] + 4, y0, x_inner, y1, 'RMCFloorAsphalt')
            for y in (y0 - 1, y1 + 1):
                for x in range(x_inner, x_end + 1):
                    self.ent('WallReinforced', x, y)
            mouth_x, mouth_y = x_end - 2, center
            sign_x, sign_y = x_inner + 1, center
        elif edge == 'N':
            y_end = tb.Y1 - 1
            y_inner = y_end - TUNNEL_DEPTH
            x0, x1 = center - half, center + half - 1
            self.rect(x0, y_inner, x1, y_end, 'FloorConcreteMono')
            self.rect(x0, PAD[3] + 4, x1, y_inner, 'RMCFloorAsphalt')
            for x in (x0 - 1, x1 + 1):
                for y in range(y_inner, y_end + 1):
                    self.ent('WallReinforced', x, y)
            mouth_x, mouth_y = center, y_end - 2
            sign_x, sign_y = center, y_inner + 1
        else:  # S
            y_end = tb.Y0 + 1
            y_inner = y_end + TUNNEL_DEPTH
            x0, x1 = center - half, center + half - 1
            self.rect(x0, y_end, x1, y_inner, 'FloorConcreteMono')
            self.rect(x0, y_inner, x1, PAD[1] - 4, 'RMCFloorAsphalt')
            for x in (x0 - 1, x1 + 1):
                for y in range(y_end, y_inner + 1):
                    self.ent('WallReinforced', x, y)
            mouth_x, mouth_y = center, y_end + 2
            sign_x, sign_y = center, y_inner - 1

        # MUST be DHSectorTunnelStub (pairs with MilitaryBase stubs via Neighbor/FromSector).
        # MetaData name: tunnel:<sector>:<neighbor>:<edge>:<width>[:approach]
        def mouth(x, y, approach=False):
            label = f'tunnel:Spaceport:{neighbor}:{edge}:{TUNNEL_WIDTH}' + (':approach' if approach else '')
            comps = [
                '    - type: DHSectorTunnelStub',
                f'      neighbor: {neighbor}',
                f'      direction: {edge}',
                f'      width: {TUNNEL_WIDTH}',
            ]
            self.ent('DHSectorTunnelStub', x, y, name=label, comps=comps, free=True)

        mouth(mouth_x, mouth_y)
        mouth(sign_x, sign_y, approach=True)
        # указатель у подхода (SignDanger есть всегда; направление — в имени маркера)
        self.ent('SignDanger', sign_x, sign_y + (1 if edge in ('W', 'E') else 0), free=True)
        if edge in ('N', 'S'):
            for x in range(mouth_x - 1, mouth_x + 2):
                self.post(x, mouth_y)
        else:
            for y in range(mouth_y - 1, mouth_y + 2):
                self.post(mouth_x, y)

    def tunnels(self):
        for edge, neighbor, center in TUNNELS:
            self.tunnel(edge, neighbor, center)

    # ---------- космодром ----------

    def apron(self):
        x0, y0, x1, y1 = PAD
        self.rect(x0, y0, x1, y1, 'FloorConcreteMono')
        zx, zy = ZP3
        self.rect(zx - 10, zy - 8, zx + 10, zy + 8, 'FloorDark')
        self.rect(zx - 8, zy - 6, zx + 8, zy + 6, 'FloorSteelMono')
        self.lz(zx, zy, 'ЗП-3 Космодром')
        for cx, cy, name in ((x0 + 20, zy, 'ЗП-3A Запад'), (x1 - 20, zy, 'ЗП-3B Восток')):
            self.rect(cx - 6, cy - 5, cx + 6, cy + 5, 'FloorDark')
            self.ent('DHLandingZoneTemporary', cx, cy, name=name)
            for i in range(-6, 7, 2):
                self.decal('WarnLineGreyscaleN', cx + i, cy - 5, '#E0C060C0')
        for x in range(x0, x1 + 1, 12):
            self.post(x, y1 + 1)
            self.post(x, y0 - 1)

    def terminal(self):
        """Multi-room Hybrisa terminal with real RuCM furniture interiors."""
        x0, y0, x1, y1 = TERMINAL
        wall = self._wall('RMCWallHybrisaSpacePortReinforced', 'RMCWallHybrisaSpacePort')
        win = self._win('RMCWindowHybrisaSpacePort', 'RMCWindowHybrisaReinforced')
        self.building(x0, y0, x1, y1, wall, 'FloorSteel',
                      doors=[(0, y0, 'AirlockGlass'), (1, y0, 'AirlockGlass'),
                             (x1, 40, 'AirlockGlass'), (-20, y1, 'AirlockGlass'), (20, y1, 'AirlockGlass')],
                      windows=[(x, y0) for x in range(x0 + 3, x1 - 2, 4) if x not in (0, 1)] +
                              [(x, y1) for x in range(x0 + 3, x1 - 2, 4)],
                      window=win)
        # Internal partitions → departure hall / security / lounge / ops
        mid = (x0 + x1) // 2
        for y in range(y0 + 1, y1):
            if y not in (40, 41):
                self.ent(wall, mid, y, free=True)
        for x in range(x0 + 1, mid):
            if x not in (-20, -19):
                self.ent(wall, x, 48, free=True)
        for x in range(mid + 1, x1):
            if x not in (20, 21):
                self.ent(wall, x, 48, free=True)
        # Floors per room (overview-readable)
        self.rect(x0 + 1, y0 + 1, mid - 1, 47, 'FloorWhite')          # departure
        self.rect(mid + 1, y0 + 1, x1 - 1, 47, 'FloorDark')            # security/ops
        self.rect(x0 + 1, 49, mid - 1, y1 - 1, 'FloorWood')            # lounge
        self.rect(mid + 1, 49, x1 - 1, y1 - 1, 'FloorSteel')           # back office
        # RuCM interiors
        self.furnish(x0 + 2, y0 + 2, mid - 2, 46,
                     ['CMChair', 'CMChairComfy', 'RMCBenchLeft', 'RMCBenchRight', 'RMCSofa',
                      'RMCWaterCooler', 'RMCPlanter', 'RMCCarpetBeige1'], 48)
        self.furnish(mid + 2, y0 + 2, x1 - 2, 46,
                     ['RMCMachinePropBig1', 'RMCMachinePropBig2', 'CMChairOfficeDark', 'ChairOfficeDark',
                      'ComputerRadar', 'RMCStool'], 32)
        self.furnish(x0 + 2, 50, mid - 2, y1 - 2,
                     ['RMCCouchMid', 'RMCCouchEnd', 'RMCSofaBlack', 'CMChairComfyBlue', 'RMCBeerCooler',
                      'RMCPlanter', 'RMCCarpetBlue1'], 36)
        self.furnish(mid + 2, 50, x1 - 2, y1 - 2,
                     ['RMCBedBunk', 'RMCBedBunkBlue', 'RMCRackBrown', 'RMCWaterCooler', 'CrateGenericSteel'], 26)
        for x in range(x0 + 4, mid - 2, 3):
            self.ent('TableCounterMetal', x, 44)
        for i, p in enumerate(('VendingMachineCoffee', 'VendingMachineSnack', 'VendingMachineCola')):
            self.grid(p, x0 + 3 + i, y1 - 2)
        self.ent('RMCConcreteStatue', mid - 4, 52, free=True)
        self.ladder(mid - 10, y0 + 6, 0, 1)
        self.lv_building(1, x0 + 2, y0 + 2, x1 - 2, y1 - 2, wall, 'FloorDark',
                         windows=[(x, y1 - 2) for x in range(x0 + 6, x1 - 4, 4)])
        for x in range(x0 + 8, x1 - 6, 5):
            self.lv_ent(1, 'CMChairComfy' if 'CMChairComfy' in self.known else 'ChairOfficeDark', x, y0 + 10)
            self.lv_ent(1, 'Table', x, y0 + 12)
        for i in range(6):
            self.ent('DHSpawnPointRepublicInfantry', x0 + 8 + i * 4, y0 + 16, free=True)

    def tower(self):
        x0, y0, x1, y1 = TOWER
        wall = self._wall('RMCWallHybrisaSpacePortReinforced', 'RMCWallHybrisaHull')
        win = self._win('RMCWindowHybrisaSpacePort', 'RMCWindowHybrisaReinforced')
        self.building(x0, y0, x1, y1, wall, 'FloorDark',
                      doors=[((x0 + x1) // 2, y0, 'AirlockGlass')],
                      windows=[(x0 + 3, y1), (x0 + 8, y1), (x0 + 13, y1), (x1, y0 + 6), (x0, y0 + 6)],
                      window=win)
        self.furnish(x0 + 2, y0 + 2, x1 - 2, y1 - 2,
                     ['ComputerRadar', 'ComputerAlert', 'ChairOfficeDark', 'RMCMachinePropBig3', 'CMChairOfficeDark'], 18)
        for x, p in ((x0 + 3, 'ComputerAlert'), (x0 + 8, 'ComputerPowerMonitoring'), (x0 + 13, 'ComputerRadar')):
            self.grid(p, x, y1 - 1)
            self.ent('ChairOfficeDark', x, y1 - 2)
        self.ent('DHControlPointSpaceport', (x0 + x1) // 2, y0 - 2)
        self.ladder(x0 + 3, y0 + 6, 0, 3)
        for z in (1, 2, 3):
            self.lv_building(z, x0, y0, x1, y1, wall, 'FloorDark',
                             windows=[(x0 + i, y1) for i in range(2, x1 - x0 - 1, 2)])
        for i, p in enumerate(('ComputerRadar', 'ComputerBroken', 'ComputerRadar')):
            self.lv_ent(2, p, x1 - 2, y0 + 3 + i * 3)
            self.lv_ent(2, 'ChairOfficeDark', x1 - 3, y0 + 3 + i * 3)
        for i, p in enumerate(('ComputerRadar', 'ComputerAlert', 'ComputerRadar')):
            self.lv_ent(3, p, x0 + 4 + i * 4, y1 - 3)
            self.lv_ent(3, 'ChairOfficeDark', x0 + 4 + i * 4, y1 - 4)
        self.ent('DHSpawnPointRepublicCommand', (x0 + x1) // 2, y0 + 4, free=True)

    def hangars(self):
        wall = self._wall('RMCWallHybrisaEngiReinforced', 'RMCWallHybrisaEngi')
        for (hx0, hy0, hx1, hy1) in (HANGAR_A, HANGAR_B):
            self.building(hx0, hy0, hx1, hy1, wall, 'FloorSteel',
                          skip=[(hx0, y) for y in range(hy0 + 2, hy1 - 1)], light_step=6)
            self.furnish(hx0 + 2, hy0 + 2, hx1 - 2, hy1 - 2,
                         ['RMCMachinePropBig4', 'RMCMachinePropBig5', 'RMCBarrelBlack', 'RMCBarrelYellow',
                          'RMCRackBrown', 'CrateGenericSteel', 'RMCPropFactoryConveyer'], 20)
            self.ent('RMCPropVehicleLoaderTruckWhiteFilled', hx0 + 6, hy0 + 8,
                     foot=[(hx0 + 6 + i, hy0 + 8 + j) for i in range(3) for j in range(2)])
            self.ent('RMCPropVehicleSmallTruckBlueCargo', hx0 + 6, hy0 + 16,
                     foot=[(hx0 + 6, hy0 + 16), (hx0 + 7, hy0 + 16)])
            self.ladder(hx0 + 3, hy1 - 3, 0, 1)
            self.lv_rect(1, hx0 + 1, hy0 + 1, hx1 - 1, hy1 - 1, 'FloorSteelDirty')
            for x in range(hx0 + 1, hx1):
                for y in (hy0 + 1, hy1 - 1):
                    self.lv_ent(1, 'Railing', x, y)

    def fuel_and_cargo(self):
        fx0, fy0, fx1, fy1 = FUEL_YARD
        wall = self._wall('RMCWallHybrisaEngi', 'WallReinforced')
        self.fence_rect(fx0, fy0, fx1, fy1, gates=[(fx0, (fy0 + fy1) // 2), (fx0, (fy0 + fy1) // 2 + 1)])
        self.rect(fx0 + 1, fy0 + 1, fx1 - 1, fy1 - 1, 'FloorConcrete')
        self.building(fx0 + 2, fy0 + 2, fx0 + 18, fy1 - 2, wall, 'FloorDark',
                      doors=[(fx0 + 2, (fy0 + fy1) // 2, 'AirlockEngineeringGlass')])
        self.furnish(fx0 + 3, fy0 + 3, fx0 + 17, fy1 - 3,
                     ['RMCFiltrationMachineSoloTankWaste', 'RMCMachinePropBig6', 'RMCBarrelRed',
                      'RMCBarrelYellow', 'RMCBarrelFire'], 18)
        for y in range(fy0 + 4, fy1 - 3, 3):
            self.ent('RMCFiltrationMachineSoloTankWaste', fx1 - 4, y)
        bx0, by0, bx1, by1 = FUEL_BUNKER
        self.lv_building(-1, bx0, by0, bx1, by1, wall, 'Plating', lights='Poweredlight')
        for x in range(bx0 + 3, bx1 - 2, 3):
            self.lv_ent(-1, 'RMCFiltrationMachineSoloTankWaste', x, by1 - 3)
            self.lv_ent(-1, 'RMCBarrelYellow', x, by0 + 3)
            self.lv_ent(-1, 'RMCMachinePropBig7' if 'RMCMachinePropBig7' in self.known else 'RMCBarrelBlack',
                        x, (by0 + by1) // 2)
        self.ladder(bx0 + 2, by0 + 2, -1, 0)
        self.ladder(bx1 - 2, by1 - 2, -1, 0)
        cx0, cy0, cx1, cy1 = CARGO
        self.rect(cx0, cy0, cx1, cy1, 'FloorConcrete')
        brands = ['WeYa', 'Trijent', 'Novaris', 'Blue', 'Green', 'Red', 'Ferret', 'SPP', 'Avant']
        for y in range(cy0 + 2, cy1 - 2, 3):
            for x in range(cx0 + 2, cx1 - 6, 6):
                if self.rng.random() < 0.85:
                    self.container(x, y, self.rng.choice(brands))
        self.ent('RMCPropVehicleCargoCrane', cx1 - 4, (cy0 + cy1) // 2,
                 foot=[(cx1 - 5 + i, (cy0 + cy1) // 2 - 1 + j) for i in range(3) for j in range(3)])

    def parking(self):
        x0, y0, x1, y1 = TERMINAL
        self.rect(x0, y0 - 6, x1, y0 - 2, 'RMCFloorAsphalt')
        for x in range(x0 + 2, x1 - 2, 4):
            if self.rng.random() < 0.65:
                self.car(x, y0 - 4)

    def markers(self):
        zx, zy = ZP3
        self.ent('DHWarpPointSpaceport', zx, zy + 14, free=True)
        # маяк связи (переносная мачта появится отдельным PR — место под неё)
        self.ent('DHLightPostGrid', TOWER[0] - 3, TOWER[1] - 1)

    def edge(self):
        for x in range(tb.X0, tb.X1 + 1):
            for y in (tb.Y0, tb.Y1):
                self.ents.append((tb.EDGE, x + 0.5, y + 0.5, 0.0, None, None))
        for y in range(tb.Y0 + 1, tb.Y1):
            for x in (tb.X0, tb.X1):
                self.ents.append((tb.EDGE, x + 0.5, y + 0.5, 0.0, None, None))


def build(known):
    setup_bounds()
    m = SpaceportMap(known)
    m.ground()
    m.apron()
    m.terminal()
    m.tower()
    m.hangars()
    m.fuel_and_cargo()
    m.parking()
    m.roads()
    m.tunnels()
    m.markers()
    m.nature()
    m.edge()
    return m


def preview(m, path, scale=2):
    from PIL import Image
    x0, y0, x1, y1 = tb.X0, tb.Y0, tb.X1, tb.Y1
    img = Image.new('RGB', ((x1 - x0 + 1) * scale, (y1 - y0 + 1) * scale), (18, 14, 10))
    px = img.load()

    def put(x, y, col, full=True):
        if not (x0 <= x <= x1 and y0 <= y <= y1):
            return
        bx, by = (x - x0) * scale, (y1 - y) * scale
        for i in range(scale):
            for j in range(scale):
                if full or (i == scale // 2 and j == scale // 2):
                    px[bx + i, by + j] = col

    colors = {
        'FloorConcreteMono': (110, 110, 118), 'FloorConcrete': (100, 100, 108),
        'RMCFloorAsphalt': (48, 48, 52), 'FloorDark': (40, 40, 48), 'FloorSteelMono': (140, 145, 155),
        'FloorSteel': (130, 135, 145), 'FloorAsteroidSand': (170, 140, 90), 'FloorDesert': (190, 150, 80),
        'FloorLowDesert': (160, 130, 70), 'Plating': (70, 70, 78),
    }
    for (x, y), t in m.tiles.items():
        put(x, y, colors.get(t, (120, 100, 70)))
    for e in m.ents:
        proto, x, y = e[0], math.floor(e[1]), math.floor(e[2])
        if 'Wall' in proto or proto.startswith('DHWorldEdge'):
            put(x, y, (36, 36, 40))
        elif 'Airlock' in proto:
            put(x, y, (50, 180, 80))
        elif 'Tunnel' in proto or 'LandingZone' in proto or 'ControlPoint' in proto:
            put(x, y, (220, 40, 40))
        elif 'Ladder' in proto:
            put(x, y, (255, 220, 40))
    img.save(path)
    print('preview:', path, img.size)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('--preview', help='PNG превью поверхности')
    args = ap.parse_args()

    known, tiles = tb.known_protos()
    known.add('DHSectorTunnelStub')
    known.add('DHWarpPointSpaceport')
    known |= set(RMC_INTERIOR)
    known |= {
        'RMCWallHybrisaSpacePort', 'RMCWallHybrisaSpacePortReinforced', 'RMCWallHybrisaEngi',
        'RMCWallHybrisaEngiReinforced', 'RMCWallHybrisaHull', 'RMCWindowHybrisaSpacePort',
        'RMCWindowHybrisaReinforced', 'RMCBeerCooler', 'RMCConcreteStatue',
        'RMCMachinePropBig5', 'RMCMachinePropBig6', 'RMCMachinePropBig7',
        'RMCPropFactoryConveyer', 'RMCPropVehicleLoaderTruckWhiteFilled',
        'RMCPropVehicleSmallTruckBlueCargo', 'RMCPropVehicleCargoCrane',
        'RMCFiltrationMachineSoloTankWaste',
    }
    tb.KNOWN_TILES.update(tiles)
    m = build(known)
    skip = {'DHSectorTunnelStub', 'DHWarpPointSpaceport'} | set(RMC_INTERIOR)
    if m.missing - skip:
        print('НЕТ ПРОТОТИПОВ (пропущены):', sorted(m.missing - skip))

    os.makedirs(OUT, exist_ok=True)
    surface = os.path.join(OUT, 'spaceport.yml')
    protos, used = tb.write_surface(m, surface, station_id='Spaceport')
    for z, (fname, title) in LEVEL_FILES.items():
        pz, tz = t3.write_level(m.levels[z], os.path.join(OUT, fname), title, z < 0)
        protos |= pz
        used |= tz
    if args.preview:
        preview(m, args.preview)
    bad = sorted(p for p in protos if p not in known and p not in ('DHSectorTunnelStub', 'DHWarpPointSpaceport'))
    badt = sorted(x for x in used if x not in tiles and x != 'Space')
    if bad or badt:
        sys.exit(f'ОШИБКИ: прототипы {bad}, тайлы {badt}')
    print('Spaceport sector maps written to', OUT)


if __name__ == '__main__':
    main()
