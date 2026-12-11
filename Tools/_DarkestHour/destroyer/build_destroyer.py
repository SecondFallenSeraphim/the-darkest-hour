"""Республиканский эсминец-стенд для корабль-корабль (Siege).

Корпус (уровень 0, герметичный) + **вакуумная крыша** (уровень 1, ``*_deck.yml``):
турели RAO в космосе, как на авианосце (ROOFS[1]). Z-лестницы у башен ведут
в интерьер; внутри — люк в герметичный корпус и люк наружу на крышу.

Запуск из корня репозитория::

    python3 Tools/_DarkestHour/destroyer/build_destroyer.py
"""
from __future__ import annotations

import base64
import os
import struct
from collections import defaultdict

OUT = "Resources/Maps/_DarkestHour/Shuttles/republic_destroyer.yml"
OUT_DECK = "Resources/Maps/_DarkestHour/Shuttles/republic_destroyer_deck.yml"

# Корпус: узкий прямоугольник нос вверх (Y+).
X0, X1 = -7, 7
Y0, Y1 = -18, 18

FLOOR = "CMFloorSteel"
BRIDGE_FLOOR = "CMFloorOffice"
ENG_FLOOR = "CMFloorPlate"
WALL = "WallShuttle"
WINDOW = "Window"
# Ходовая крыша в вакууме — как у авианосца (невидимый тайл).
ROOF_TILE = "DHMidwayTileInvisible"

# Турели на крыше + лестницы с корпуса (X, Y).
TURRETS = (
    ("DHSpaceTurretRepublicHeavy", -4, 10),
    ("DHSpaceTurretRepublicLight", 4, -8),
)


def rect(x0, y0, x1, y1):
    for x in range(x0, x1 + 1):
        for y in range(y0, y1 + 1):
            yield x, y


def write_map(path: str, name: str, tiles: dict, walls: dict, ents: list, shuttle: bool,
              vacuum: bool = False):
    """vacuum=True: тайлы без атмосферы (космическая крыша)."""
    tile_ids = ["Space"] + sorted({t for t in tiles.values()})
    tid = {n: i for i, n in enumerate(tile_ids)}

    by = defaultdict(dict)
    for (x, y), tname in tiles.items():
        by[(x // 16, y // 16)][(x % 16, y % 16)] = tid[tname]

    chunk_list = []
    for (cx, cy), cells in sorted(by.items()):
        data = bytearray()
        for i in range(256):
            data += struct.pack("<iBBB", cells.get((i % 16, i // 16), 0), 0, 0, 0)
        chunk_list.append((cx, cy, base64.b64encode(bytes(data)).decode()))

    # Атмосфера только на герметичных клетках (не на vacuum roof).
    air = {}
    if not vacuum:
        for (x, y) in tiles:
            air.setdefault((x // 4, y // 4), 0)
            air[(x // 4, y // 4)] |= 1 << ((x % 4) + (y % 4) * 4)

    all_ents = []
    for (x, y), proto in walls.items():
        all_ents.append((proto, x, y, None))
    all_ents += ents

    lines = []
    w = lines.append
    w("meta:")
    w("  format: 7")
    w("  category: Grid")
    w('  engineVersion: "289.0.0"')
    w('  forkId: ""')
    w('  forkVersion: ""')
    w("  time: 12/11/2026 08:00:00")
    w("  entityCount: ENTITY_COUNT")
    w("maps: []")
    w("grids:")
    w("- 1")
    w("orphans:")
    w("- 1")
    w("nullspace: []")
    w("tilemap:")
    for i, n in enumerate(tile_ids):
        w(f"  {i}: {n}")
    w("entities:")
    w('- proto: ""')
    w("  entities:")
    w("  - uid: 1")
    w("    components:")
    w("    - type: MetaData")
    w(f"      name: {name}")
    w("    - type: Transform")
    w("      parent: invalid")
    w("    - type: MapGrid")
    w("      chunks:")
    for cx, cy, data in chunk_list:
        w(f"        {cx},{cy}:")
        w(f"          ind: {cx},{cy}")
        w(f"          tiles: {data}")
        w("          version: 7")
    w("    - type: Broadphase")
    w("    - type: Physics")
    w("      fixedRotation: False")
    w("      bodyType: Dynamic")
    w("      bodyStatus: InAir")
    w("    - type: Fixtures")
    w("      fixtures: {}")
    w("    - type: OccluderTree")
    w("    - type: SpreaderGrid")
    if shuttle:
        w("    - type: Shuttle")
        w("      dampingModifier: 0.25")
    w("    - type: ImplicitRoof")
    w("    - type: GridPathfinding")
    w("    - type: Gravity")
    w("      enabled: True")
    w("      inherent: True")
    w("    - type: GridAtmosphere")
    w("      version: 2")
    w("      data:")
    w("        uniqueMixes:")
    if vacuum:
        # Пустой микс — на крыше нет клеток с воздухом.
        w("        - temperature: 2.7")
        w("          volume: 2500")
        w("          moles:")
        w("            Oxygen: 0")
        w("            Nitrogen: 0")
        w("        tiles: {}")
    else:
        w("        - temperature: 293.15")
        w("          volume: 2500")
        w("          moles:")
        w("            Oxygen: 21.824879")
        w("            Nitrogen: 82.10312")
        w("        tiles:")
        for (cx, cy), mask in sorted(air.items()):
            w(f"          {cx},{cy}:")
            w(f"            0: {mask}")
    w("        chunkSize: 4")
    w("    - type: GasTileOverlay")
    w("    - type: RadiationGridResistance")
    w("    - type: NavMap")
    w("    - type: ExplosionAirtightGrid")

    by_proto = defaultdict(list)
    for proto, x, y, rot in all_ents:
        by_proto[proto].append((x, y, rot))

    uid = 2
    for proto in sorted(by_proto):
        w(f"- proto: {proto}")
        w("  entities:")
        for x, y, rot in by_proto[proto]:
            w(f"  - uid: {uid}")
            w("    components:")
            w("    - type: Transform")
            if rot is not None:
                w(f"      rot: {rot!r} rad")
            w(f"      pos: {x + 0.5},{y + 0.5}")
            w("      parent: 1")
            uid += 1

    w("...")
    text = "\n".join(lines) + "\n"
    text = text.replace("ENTITY_COUNT", str(uid - 1))
    os.makedirs(os.path.dirname(path), exist_ok=True)
    open(path, "w", encoding="utf-8").write(text)
    print(path, "entities", uid - 1, "tiles", len(tiles), "vacuum" if vacuum else "pressurized")


def hull_shell(tiles, walls, floor):
    """Прямоугольный корпус: пол внутри, стены по периметру."""
    for x, y in rect(X0, Y0, X1, Y1):
        tiles[(x, y)] = floor
    for x in range(X0, X1 + 1):
        walls[(x, Y0)] = WALL
        walls[(x, Y1)] = WALL
    for y in range(Y0 + 1, Y1):
        walls[(X0, y)] = WALL
        walls[(X1, y)] = WALL
    for x in (-2, -1, 0, 1, 2):
        walls[(x, Y1)] = WINDOW
    for y in (10, 0, -10):
        walls[(X0, y)] = WINDOW
        walls[(X1, y)] = WINDOW


def build_hull():
    tiles = {}
    walls = {}
    ents = []

    hull_shell(tiles, walls, FLOOR)

    for x, y in rect(X0 + 1, Y0 + 1, X1 - 1, Y0 + 6):
        tiles[(x, y)] = ENG_FLOOR
    for x, y in rect(X0 + 1, Y1 - 6, X1 - 1, Y1 - 1):
        tiles[(x, y)] = BRIDGE_FLOOR

    def put(proto, x, y, rot=None):
        ents.append((proto, x, y, rot))

    # Мостик / свет / питание
    put("ComputerShuttle", 0, Y1 - 3)
    put("ChairPilotSeat", 0, Y1 - 4)
    put("ComputerRadar", 2, Y1 - 3)
    put("DHComputerRiftNav", -2, Y1 - 3)
    put("Poweredlight", -4, 8)
    put("Poweredlight", 4, 8)
    put("Poweredlight", -4, -8)
    put("Poweredlight", 4, -8)
    put("Poweredlight", 0, Y1 - 2)
    put("Poweredlight", 0, Y0 + 2)
    put("SMESBasic", -3, Y0 + 3)
    put("SMESBasic", 3, Y0 + 3)
    put("SubstationBasic", 0, Y0 + 3)
    put("APCBasic", 0, Y0 + 5)

    # БК у лестниц под турелями
    for i, wh in enumerate(("HighExplosive", "ArmorPiercing", "Incendiary", "Cluster")):
        put(f"DHHeavyShell400{wh}", -5 + i, -6)
        put(f"DHHeavyShell700{wh}", 2 + (i % 2), 8 - (i // 2))

    put("ClosetEmergencyFilledRandom", -5, 2)
    put("ClosetEmergencyFilledRandom", 5, 2)
    put("FireExtinguisher", -5, 3)
    put("FireExtinguisher", 5, 3)
    put("DHFlagRepublic", 5, Y1 - 2)

    walls[(0, Y0)] = "AirlockGlassShuttle"

    # Z-лестницы в интерьер башни (пара с крышей; подъём → внутрь турели).
    for proto, tx, ty in TURRETS:
        ladder = (tx, ty - 1)
        put("DHZLadder", ladder[0], ladder[1])
        print("hull ladder into", proto, "at", ladder)

    return tiles, walls, ents


def build_roof():
    """Вакуумная крыша (+1Z): невидимые тайлы, турели RAO, Z-лестницы в интерьер. Без стен/воздуха."""
    tiles = {}
    walls = {}
    ents = []

    # Крыша покрывает весь footprint корпуса (как ROOFS над нижним уровнем).
    for x, y in rect(X0, Y0, X1, Y1):
        tiles[(x, y)] = ROOF_TILE

    def put(proto, x, y, rot=None):
        ents.append((proto, x, y, rot))

    for proto, tx, ty in TURRETS:
        put(proto, tx, ty)
        ladder = (tx, ty - 1)
        put("DHZLadder", ladder[0], ladder[1])
        print("roof", proto, "at", (tx, ty), "ladder", ladder)

    return tiles, walls, ents


def main():
    tiles, walls, ents = build_hull()
    write_map(OUT, "RDS-1 Striker (test destroyer)", tiles, walls, ents, shuttle=True, vacuum=False)

    tiles, walls, ents = build_roof()
    write_map(OUT_DECK, "RDS-1 Striker — vacuum roof", tiles, walls, ents, shuttle=False, vacuum=True)


if __name__ == "__main__":
    main()
