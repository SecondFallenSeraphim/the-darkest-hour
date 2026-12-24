"""Авианосец Экспедиционного Корпуса ОНК «Стойкий» для «Сигнала бедствия» (решения автора 2026-12-04).

Переделка имперского IC-3 «Соверен» (Tools/_DarkestHour/carrier/build_carrier.py — та же схема помещений):
- один уровень — нижняя палуба целиком; пушек нет (артиллерия, орудия ангарной палубы, ракеты ПВО убраны);
- ещё два уровня — только над «Зоной вылета 1» (палуба с вырезом под кабину «Мидуэя» и галерея над ней),
  над остальным кораблём — крыша;
- светлые переборки (ОНК — белый и серый), точки появления должностей ЭК;
- мини-карго: консоль снабжения корпуса и грузовой лифт (DHEKCargoLift) вместо снабжения «Осады»;
- в кают-компании — пульт кобальтовой торпеды.

Запуск из корня репозитория:  python3 Tools/_DarkestHour/distress/build_onk_carrier.py
Пишет Resources/Maps/_DarkestHour/Distress/onk_carrier.yml, onk_carrier_deck.yml (уровень 1), onk_carrier_island.yml
(уровень 2; DHCarrierDecksSystem грузит их по суффиксам)."""
import base64
import json
import os
import math
import re
import struct
from collections import deque

OUT = 'Resources/Maps/_DarkestHour/Distress/onk_carrier.yml'
OUT_DECK = 'Resources/Maps/_DarkestHour/Distress/onk_carrier_deck.yml'
OUT_ISLAND = 'Resources/Maps/_DarkestHour/Distress/onk_carrier_island.yml'
MIDWAY = json.load(open('Tools/_DarkestHour/midway/footprint.json'))
PI = math.pi

# ---------------------------------------------------------------- схема автора (пиксели рисунка)
PX0, PY0, SCALE = 715, 422, 4
PX = {  # имя: многоугольник (x вправо, y вниз)
    'rift':     [(715, 185), (735, 185), (735, 297), (715, 297)],
    'art':      [(715, 297), (779, 297), (807, 422), (715, 422)],
    'zone':     [(715, 422), (807, 422), (807, 526), (715, 526)],
    'runway':   [(807, 422), (875, 422), (875, 678), (807, 678)],
    'cargo':    [(715, 526), (807, 526), (807, 630), (715, 630)],
    'barracks': [(715, 630), (807, 630), (807, 822), (715, 822)],
    'brief':    [(807, 678), (875, 678), (875, 822), (807, 822)],
    'pvo':      [(875, 598), (935, 674), (875, 674)],
    'hq':       [(875, 674), (935, 674), (935, 822), (875, 822)],
    'engL':     [(739, 822), (767, 822), (767, 942), (739, 942)],
    'eng':      [(767, 822), (875, 822), (875, 962), (767, 962)],
    'engR':     [(875, 822), (903, 822), (903, 942), (875, 942)],
    'labs':     [(783, 962), (859, 962), (859, 1094), (783, 1094)],
}
ORDER = list(PX)


def to_tiles(poly):
    return [(round((x - PX0) / SCALE), -round((y - PY0) / SCALE)) for x, y in poly]


POLY = {k: to_tiles(v) for k, v in PX.items()}


def inside(poly, px, py):
    c = False
    n = len(poly)
    for i in range(n):
        x1, y1 = poly[i]
        x2, y2 = poly[(i + 1) % n]
        if (y1 > py) != (y2 > py):
            xi = x1 + (py - y1) * (x2 - x1) / (y2 - y1)
            if px < xi:
                c = not c
    return c


REGION = {}   # (x, y) -> имя помещения
for name in ORDER:
    poly = POLY[name]
    xs = [p[0] for p in poly]
    ys = [p[1] for p in poly]
    for x in range(min(xs), max(xs) + 1):
        for y in range(min(ys), max(ys) + 1):
            if (x, y) not in REGION and inside(poly, x + 0.5, y + 0.5):
                REGION[(x, y)] = name

# ---------------------------------------------------------------- подразделы внутри помещений (свои стены)
SUB = {}  # (x, y) -> имя подраздела; стены между подразделами строятся так же, как между помещениями


def subdivide(parent, name, x0, y0, x1, y1):
    for x in range(x0, x1 + 1):
        for y in range(y0, y1 + 1):
            if REGION.get((x, y)) == parent:
                REGION[(x, y)] = name
    ORDER.append(name)


def bbox(name):
    cells = [p for p, r in REGION.items() if r == name]
    return (min(p[0] for p in cells), min(p[1] for p in cells), max(p[0] for p in cells), max(p[1] for p in cells))


# штаб: мостик сверху, ниже — коридор и четыре комнаты командования
hx0, hy0, hx1, hy1 = bbox('hq')
subdivide('hq', 'cmd1', hx0, hy0 + 10, (hx0 + hx1) // 2 - 1, hy0 + 18)
subdivide('hq', 'cmd2', (hx0 + hx1) // 2 + 1, hy0 + 10, hx1, hy0 + 18)
subdivide('hq', 'cmd3', hx0, hy0, (hx0 + hx1) // 2 - 1, hy0 + 9)
subdivide('hq', 'cmd4', (hx0 + hx1) // 2 + 1, hy0, hx1, hy0 + 9)
subdivide('hq', 'hqhall', (hx0 + hx1) // 2, hy0, (hx0 + hx1) // 2, hy0 + 18)
# лаборатории: медотсек сверху, снизу операционные и химия с вирусологией, морг
lx0, ly0, lx1, ly1 = bbox('labs')
subdivide('labs', 'or1', lx0, ly0, lx0 + 5, ly0 + 9)
subdivide('labs', 'chem', lx0 + 6, ly0, lx1 - 6, ly0 + 9)
subdivide('labs', 'or2', lx1 - 5, ly0, lx1, ly0 + 9)
subdivide('labs', 'morgue', lx1 - 5, ly1 - 6, lx1, ly1)

# ОНК — светлые переборки везде (белый и серый).
HULL, WALL, WHITE, WINDOW = 'DHCarrierHull', 'DHCarrierWallWhite', 'DHCarrierWallWhite', 'DHCarrierWindow'
WHITE_ROOMS = {'labs', 'or1', 'or2', 'chem', 'morgue'}
FLOOR = {
    'rift': 'CMFloorBlack', 'art': 'CMFloorPlate', 'zone': 'CMFloorPlate', 'runway': 'CMFloorPlate',
    'cargo': 'CMFloorCargo', 'barracks': 'CMFloorSteel', 'brief': 'CMFloorOffice', 'pvo': 'CMFloorBlack',
    'hq': 'CMFloorBlack', 'hqhall': 'CMFloorSteel', 'cmd1': 'CMFloorOffice', 'cmd2': 'CMFloorOffice',
    'cmd3': 'CMFloorOffice', 'cmd4': 'CMFloorOffice', 'engL': 'CMFloorBlack', 'eng': 'CMFloorBlack',
    'engR': 'CMFloorBlack', 'labs': 'CMFloorWhite', 'or1': 'CMFloorSterile', 'or2': 'CMFloorSterile',
    'chem': 'RMCFloorResearchContainmentFloor2North', 'morgue': 'CMFloorSterile',
    # уровни (2026-11-27)
    'hangar': 'CMFloorPlate', 'magazine': 'CMFloorBlack', 'wardroom': 'CMFloorOffice', 'island': 'CMFloorSteel',
    'bridge': 'CMFloorBlack',
}
N8 = [(dx, dy) for dx in (-1, 0, 1) for dy in (-1, 0, 1) if dx or dy]
N4 = [(0, 1), (0, -1), (1, 0), (-1, 0)]

# ---------------------------------------------------------------- уровни
BASE_REGION = dict(REGION)
BASE_ORDER = list(ORDER)
HQ_ROOMS = {'hq', 'hqhall', 'cmd1', 'cmd2', 'cmd3', 'cmd4'}
RENAME0 = {'runway': 'hangar', 'pvo': 'magazine', 'hq': 'wardroom'}
DECK_REGIONS = {
    0: ({p: RENAME0.get(r, r) for p, r in BASE_REGION.items()}, [RENAME0.get(n, n) for n in BASE_ORDER]),
    # ОНК: верхние уровни — только над «Зоной вылета 1».
    1: ({p: r for p, r in BASE_REGION.items() if r == 'zone'}, ['zone']),
    2: ({p: r for p, r in BASE_REGION.items() if r == 'zone'}, ['zone']),
}
DECKS = {}


def use_deck(level):
    """Сделать уровень текущим: все помощники ниже работают с его клетками, стенами и сущностями."""
    global REGION, ORDER, RANK, T, W, E, CABLE, INNER, APCS
    d = DECKS[level]
    REGION, ORDER, RANK, T, W, E, CABLE, INNER, APCS = (d['REGION'], d['ORDER'], d['RANK'], d['T'], d['W'], d['E'],
                                                        d['CABLE'], d['INNER'], d['APCS'])


def new_deck(level):
    region, order = DECK_REGIONS[level]
    d = {'REGION': dict(region), 'ORDER': list(order), 'RANK': {n: i for i, n in enumerate(order)}, 'T': {}, 'W': {},
         'E': [], 'CABLE': {'CableHV': set(), 'CableMV': set(), 'CableApcExtension': set()}, 'INNER': {}, 'APCS': []}
    DECKS[level] = d
    use_deck(level)
    for p, r in REGION.items():
        T[p] = FLOOR[r]
    for (x, y), r in REGION.items():
        for dx, dy in N8:
            o = REGION.get((x + dx, y + dy))
            if o is None:
                W[(x, y)] = HULL
                break
            if o != r and RANK[r] < RANK[o]:
                W[(x, y)] = WHITE if r in WHITE_ROOMS or o in WHITE_ROOMS else WALL
    for p, r in REGION.items():
        if p not in W:
            INNER.setdefault(r, set()).add(p)


new_deck(0)


def ibox(name):
    c = INNER[name]
    return (min(p[0] for p in c), min(p[1] for p in c), max(p[0] for p in c), max(p[1] for p in c))


def free(p):
    return p in T and p not in W


# ---------------------------------------------------------------- двери и проёмы
def between(a, b):
    """Стены между помещениями a и b, через которые можно пройти (с одной стороны пол a, с другой — пол b)."""
    out = []
    for p, w in W.items():
        if w == HULL:
            continue
        x, y = p
        for (dx, dy) in ((1, 0), (0, 1)):
            s1, s2 = (x - dx, y - dy), (x + dx, y + dy)
            if s1 in INNER.get(a, ()) and s2 in INNER.get(b, ()) or s1 in INNER.get(b, ()) and s2 in INNER.get(a, ()):
                out.append(p)
    return sorted(set(out))


def door(a, b, proto='AirlockGlass', width=1, at=None):
    c = between(a, b)
    if not c:
        raise SystemExit('нет общей стены: %s / %s' % (a, b))
    if at is None:
        mid = c[len(c) // 2]
    else:
        mid = min(c, key=lambda p: abs(p[0] - at[0]) + abs(p[1] - at[1]))
    i = c.index(mid)
    chosen = c[max(0, i - width // 2): i - width // 2 + width]
    for p in chosen:
        W[p] = proto
    return chosen


def opening(a, b, margin=1):
    c = between(a, b)
    for p in c[margin:len(c) - margin]:
        del W[p]
        INNER.setdefault(REGION[p], set()).add(p)


def put(proto, x, y, rot=None, n=1, force=False):
    if not force and not free((x, y)):
        return False
    for _ in range(n):
        E.append((proto, x, y, rot))
    return True


FACE = {'S': 0.0, 'N': PI, 'E': PI / 2, 'W': -PI / 2}


def spawn(proto, cells, n):
    """Точки появления должности (решение автора 2026-11-13): до n штук на свободных клетках пола (не стена)."""
    placed = 0
    for p in cells:
        if placed >= n:
            break
        if p in T and p not in W and not any('SpawnPoint' in e[0] and (e[1], e[2]) == p for e in E):
            E.append((proto, p[0], p[1], None))
            placed += 1
    assert placed, 'нет места для ' + proto
    return placed


# ---------------------------------------------------------------- питание
def bfs(start, goal, allowed):
    q = deque([start])
    prev = {start: None}
    while q:
        c = q.popleft()
        if c == goal:
            break
        for dx, dy in N4:
            n = (c[0] + dx, c[1] + dy)
            if n not in prev and n in allowed:
                prev[n] = c
                q.append(n)
    if goal not in prev:
        raise SystemExit('нет пути %s -> %s' % (start, goal))
    path = []
    c = goal
    while c is not None:
        path.append(c)
        c = prev[c]
    return path


SUBSTATION = None


def apc(room, prefer='W'):
    """ЛКП на стене помещения + НН «гребёнкой» (ряды через 6 клеток) + свет по северным и южным стенам."""
    cells = INNER[room]
    x0, y0, x1, y1 = ibox(room)
    # стена для ЛКП: соседняя с полом этого помещения, не дверь; ближе к выбранной стороне
    cand = []
    for (x, y) in cells:
        for side, (dx, dy) in (('W', (-1, 0)), ('E', (1, 0)), ('N', (0, 1)), ('S', (0, -1))):
            w = (x + dx, y + dy)
            if W.get(w) in (WALL, WHITE, HULL) and REGION.get(w) in (room, None) or W.get(w) in (WALL, WHITE, HULL):
                cand.append((side, w, (x, y)))
    key = {'W': lambda c: (c[0] != 'W', c[2][0], abs(c[2][1] - (y0 + y1) / 2)),
           'E': lambda c: (c[0] != 'E', -c[2][0], abs(c[2][1] - (y0 + y1) / 2)),
           'N': lambda c: (c[0] != 'N', -c[2][1], abs(c[2][0] - (x0 + x1) / 2)),
           'S': lambda c: (c[0] != 'S', c[2][1], abs(c[2][0] - (x0 + x1) / 2))}[prefer]
    taken = {(a[1], a[2]) for a in APCS}
    side, wall, inner = min((c for c in cand if (c[1], c[2]) not in taken and c[1] not in {a[1] for a in APCS}), key=key)
    E.append(('APCBasic', wall[0], wall[1], {'N': 0.0, 'S': PI, 'W': PI / 2, 'E': -PI / 2}[side]))
    APCS.append((room, wall, inner))
    CABLE['CableApcExtension'].add(wall)
    rows = list(range(y0 + 2, y1 + 1, 6)) or [y0]
    if y1 - rows[-1] > 3:
        rows.append(max(y0, y1 - 2))
    for r in rows:
        run = sorted(x for (x, y) in cells if y == r)
        if not run:
            continue
        for x in run:
            CABLE['CableApcExtension'].add((x, r))
        target = min(((x, r) for x in run), key=lambda p: abs(p[0] - inner[0]))
        for p in bfs(inner, target, cells):
            CABLE['CableApcExtension'].add(p)
    # свет
    for (x, y) in sorted(cells):
        for side, (dx, dy), rot in (('N', (0, 1), 0.0), ('S', (0, -1), PI)):
            if (x + dx, y + dy) in W and W[(x + dx, y + dy)] in (WALL, WHITE, HULL, WINDOW):
                if (x - x0) % 5 == 2 and (side == 'N' or y1 - y0 >= 4):
                    E.append(('Poweredlight', x, y, rot))
    if x1 - x0 <= 4:   # узкие помещения — свет по боковой стене
        for (x, y) in sorted(cells):
            if (x - 1, y) in W and (y - y0) % 5 == 2:
                E.append(('Poweredlight', x, y, PI / 2))


# ================================================================ наполнение
def C(name):
    x0, y0, x1, y1 = ibox(name)
    return (x0 + x1) // 2, (y0 + y1) // 2


# --- разрывной генератор и суперконденсатор (шпиль)
x0, y0, x1, y1 = ibox('rift')
cx = (x0 + x1) // 2
put('ClosetEmergencyN2FilledRandom', cx, y1 - 2)   # разрывного генератора у ОНК нет — авианосец стоит у колонии
put('ClosetEmergencyFilledRandom', x0, y0 + 1)
door('rift', 'art', 'AirlockEngineeringLocked')

# --- артиллерия
x0, y0, x1, y1 = ibox('art')
# ОНК: пушек нет — бывший артиллерийский отсек стал арсеналом ЭК.
for i, proto in enumerate(('DHEKCrateRAS', 'DHEKCrateRAS', 'DHEKCrateCBRN', 'DHEKCrateMedical', 'DHEKCrateNapalm')):
    put(proto, x0 + 1 + i * 2, y0)
for i in range(4):
    put('Rack', x0 + 1 + i * 2, y1)
put('WeaponCapacitorRecharger', x1 - 1, y1)
door('art', 'zone', 'AirlockSecurityGlass', width=3)

# --- ангар челнока (уровень 0): пол целый, на нём стоит нижний ярус «Мидуэя»; кабина — уровнем выше, в вырезе
# полётной палубы. Клетка (0, 0) «Мидуэя»: вверх 10 клеток, вниз 12; сверху и снизу — проход.
x0, y0, x1, y1 = ibox('zone')
MID = ((x0 + x1) // 2, y1 - 11)
HOLE = {(MID[0] + x, MID[1] + y) for x, y in MIDWAY}
bad = [p for p in HOLE if REGION.get(p) != 'zone' or p in W]
if bad:
    raise SystemExit('«Мидуэй» не помещается в «Зону вылета 1»: %s' % sorted(bad)[:5])
opening('zone', 'hangar', margin=2)

# --- ангарная палуба (уровень 0, под ВПП): орудия, снаряжение десанта, экипажи и расчёты
rx0, ry0, rx1, ry1 = ibox('hangar')
# ОНК: без полевых орудий — здесь сборный пункт пулемётчиков и огнемётчиков.
spawn('SpawnPointDHEKMachinegunner', [(rx1 - 3, ry1 - 8 - i) for i in range(4)], 4)
spawn('SpawnPointDHEKFlamer', [(rx1 - 3, ry1 - 14 - i) for i in range(4)], 2)
spawn('SpawnPointDHEKEngineer', [(rx1 - 3, ry1 - 20 - i) for i in range(4)], 2)
artillery_cells = [(x, y) for y in range(ry1 - 6, ry0 + 2, -2) for x in range(rx0 + 4, rx1 - 2, 3)]
spawn('SpawnPointDHEKArtillerist', artillery_cells, 13)
assert put('DHPowerLoader', rx0 + 2, ry1 - 2), 'погрузчик на ангарной палубе'

# --- погреб (уровень 0, под ПВО): запас ракет-перехватчиков
door('hangar', 'magazine', 'AirlockSecurityGlassLocked')
mx0, my0, mx1, my1 = ibox('magazine')
put('Rack', mx0 + 2, my0)

# --- карго
x0, y0, x1, y1 = ibox('cargo')
ex, ey = x0 + 5, (y0 + y1) // 2
# ОНК: мини-карго — заказы с консоли корпуса поднимаются из трюма грузовым лифтом.
put('DHEKCargoLift', ex, ey)
for dx, dy in ((4, -3), (4, 3), (-3, -3), (-3, 3), (5, 0)):   # погрузчик у грузового лифта
    if put('DHPowerLoader', ex + dx, ey + dy):
        break
put('DHEKComputerCargoOrders', ex + 5, ey + 3, FACE['S'])
put('ChairOfficeDark', ex + 5, ey + 2, FACE['N'])
spawn('SpawnPointDHEKQuartermaster', [(ex + 4, ey + 1), (ex + 6, ey + 1)], 1)
for i in range(4):
    put('CrateFilledSpawner', x1 - 1 - i, y1)
put('Rack', x1, y0)
put('Rack', x1 - 1, y0)
put('LockerEvacRepairFilled', x1, y0 + 3)
door('cargo', 'zone', 'AirlockCargoGlass', width=3)
door('cargo', 'hangar', 'AirlockCargoGlass', width=2)

# --- казармы (как на «Алмаере») с уголком подготовки у входа
x0, y0, x1, y1 = ibox('barracks')
# ЭК: стойки снаряжения ОНК (оружие, модули, снаряжение, медицина, пластины МБ-4) + стойка брони для модульки из карго
vend = ['DHGearVendorOnkWeapons', 'DHGearVendorOnkAttachments', 'DHGearVendorOnkEquipment', 'DHGearVendorOnkMedic',
        'DHGearVendorOnkArmor', 'DHArmorRack', 'DHFieldLathe', 'VendingMachineTankDispenserEVA']
step = 2 if x0 + 1 + (len(vend) - 1) * 2 < x1 - 1 else 1
print('barracks', x0, x1, 'vend step', step)
for i, v in enumerate(vend):
    put(v, x0 + 1 + i * step, y1)
put('WeaponCapacitorRecharger', x1, y1 - 2)
put('PowerCellRecharger', x1, y1 - 3)
spawns = 0
for row_y in range(y1 - 5, y0 + 2, -5):
    for x in range(x0 + 1, x1, 2):
        if put('RMCBedBunk', x, row_y):
            put('SpawnPointDHEKRifleman', x, row_y)
            put('SpawnPointDHEKRifleman', x, row_y - 1)
            spawns += 2
    for x in range(x0 + 2, x1, 4):
        put('LockerSecurity', x, row_y + 2)
put('TableReinforced', x1 - 1, y0)
put('TableReinforced', x1, y0)
door('barracks', 'cargo', width=3)
door('barracks', 'brief', width=2)
door('barracks', 'eng', 'AirlockEngineering', width=2)
door('barracks', 'hangar', width=2)

# --- брифинговая
x0, y0, x1, y1 = ibox('brief')
put('Screen', (x0 + x1) // 2, y1 + 1, 0.0, force=True)
for x in range((x0 + x1) // 2 - 1, (x0 + x1) // 2 + 2):
    put('TableReinforced', x, y1 - 1)
for y in range(y1 - 4, y0 + 3, -2):
    for x in range(x0 + 1, x1):
        if x != (x0 + x1) // 2:
            put('ChairFolding', x, y, FACE['N'])
for x in range(x0, x0 + 6):
    put('SpawnPointLatejoin', x, y0)
door('brief', 'hangar', width=3)
door('brief', 'wardroom')
door('brief', 'eng', 'AirlockEngineering', width=2)

# --- кают-компания и каюты командования (уровень 0, под надстройкой); мостик и штаб — на уровне 2
x0, y0, x1, y1 = ibox('wardroom')
cx = (x0 + x1) // 2
for dx in (-1, 0, 1):
    put('TableReinforced', cx + dx, y0 + 2)
    put('ChairOfficeDark', cx + dx, y0 + 1, FACE['N'])
# ЭК: пульт кобальтовой торпеды и наблюдение за экипажем — у командования.
assert put('DHCobaltTorpedoConsole', x0, y1, FACE['S']), 'пульт торпеды'
put('ComputerCrewMonitoring', x1, y1, FACE['S'])
for proto in ('DHComputerOverwatchExpedition', 'DHComputerSquadsExpedition', 'DHComputerExpeditionObjectives'):
   occupied = {(e[1], e[2]) for e in E}
   assert any((x, y1) not in occupied and put(proto, x, y1, FACE['S'])
              for x in range(x0 + 1, x1)), proto
# каюты командования: только командный доступ Империи (решение автора 2026-11-13); в каждой — своя должность и
# стойки снаряжения (раздатчики снаряжения и модулей, стойка обслуживания брони)
CMD = 'AirlockCommandGlass'
door('wardroom', 'magazine', CMD)
door('wardroom', 'hqhall', CMD)
CABINS = (('cmd1', 'SpawnPointDHEKPlatoonCommander'), ('cmd2', 'SpawnPointDHEKSergeant'),
          ('cmd3', 'SpawnPointDHEKSergeant'), ('cmd4', 'SpawnPointDHEKMedic'))
for room, point in CABINS:
    door(room, 'hqhall', CMD)
    a0, b0, a1, b1 = ibox(room)
    put('Bed', a0, b1)
    put('BedsheetGreen', a0, b1, force=True)
    put('LockerSecurity', a1, b1)
    put('DHArmorRack', a1, b1 - 2)
    put('TableReinforced', a0, b0)
    put('TableReinforced', a0 + 1, b0)
    put('ChairOfficeDark', a0, b0 + 1, FACE['S'])
    put('PottedPlantRandom', a1, b0)
    spawn(point, [(a0 + 2, (b0 + b1) // 2), (a0 + 3, (b0 + b1) // 2)], 1)
x0, y0, x1, y1 = ibox('wardroom')
spawn('SpawnPointDHEKPlatoonCommander', [(x0 + 2 + i, y0 + 5) for i in range(6)], 6)
door('cmd3', 'engR', 'AirlockEngineering')

# --- инженерный отсек
x0, y0, x1, y1 = ibox('eng')
cx = (x0 + x1) // 2
REACTORS = ((cx - 6, y1 - 4), (cx + 6, y1 - 4))
for rx, ry in REACTORS:
    put('DHFusionReactorShip', rx, ry)
put('CableTerminal', cx, y1 - 6, 0.0)
put('SMESBasic', cx, y1 - 7)
SUBS = ((cx - 2, y1 - 9), (cx + 2, y1 - 9))
for sx, sy in SUBS:
    put('SubstationBasic', sx, sy)
put('DHFusionFuelCassette', x0, y1, n=4)
put('DHFusionFuelCassette', x1, y1, n=4)
for i, proto in enumerate(('LockerEngineerFilled', 'LockerEngineerFilled', 'VendingMachineEngivend', 'VendingMachineYouTool',
                           'CrateEngineeringCableBulk', 'SheetSteel', 'SheetPlasteel', 'SheetGlass',
                           'WeldingFuelTankFull', 'WaterTankFull')):
    put(proto, x0 + 1 + i * 2, y0)
spawn('SpawnPointDHEKEngineer', [(cx + d, y0 + 3) for d in (-3, -2, 2, 3)], 2)
spawn('SpawnPointDHEKEngineer', [(x0 + 2 + i, y0 + 3) for i in range(x1 - x0 - 2)], 8)
door('eng', 'engL', 'AirlockEngineeringLocked', width=2)
door('eng', 'engR', 'AirlockEngineeringLocked', width=2)
door('eng', 'labs', 'AirlockMedicalGlassLocked', width=3)
line_hv = bfs(REACTORS[0], REACTORS[1], INNER['eng'] | set(REACTORS))
CABLE['CableHV'].update(line_hv)
CABLE['CableHV'].update(bfs((cx, y1 - 4), SUBS[0], INNER['eng']))
CABLE['CableHV'].update(bfs((cx, y1 - 4), SUBS[1], INNER['eng']))
CABLE['CableHV'].update({(cx, y1 - 6), (cx, y1 - 7)})
for s in SUBS:
    CABLE['CableMV'].add(s)

# --- двигатели
for room in ('engL', 'engR'):
    x0, y0, x1, y1 = ibox(room)
    put('ClosetEmergencyFilledRandom', x0, y1)
    put('ClosetEmergencyN2FilledRandom', x1, y1)
    for x in range(x0 - 1, x1 + 2):
        T[(x, y0 - 2)] = 'CMFloorBlack'
        E.append(('Thruster', x, y0 - 2, 0.0))
        CABLE['CableApcExtension'].update({(x, y0 - 1), (x, y0), (x, y0 + 1)})

# --- лаборатории
x0, y0, x1, y1 = ibox('labs')
for x in range(x0, x1 + 1, 3):
    put('MedicalBed', x, y1)
put('StasisBed', x0, y0)
put('StasisBed', x0 + 1, y0)
put('DHLifeSupport', x0 + 3, y0)
put('DHVentilator', x0 + 4, y0)
for x in range(x0 + 1, x1, 6):
    put('DHIVDripFilled', x, y1 - 1)
put('VendingMachineMedical', x1, y0)
put('LockerMedicineFilled', x1 - 1, y0)
put('LockerMedicineFilled', x1 - 2, y0)
put('TableReinforcedGlass', x1 - 4, y0)
put('Defibrillator', x1 - 4, y0, force=True)
put('TableReinforcedGlass', x1 - 5, y0)
put('HandheldHealthAnalyzer', x1 - 5, y0, force=True)
put('MedkitCombatFilled', x1 - 5, y0, force=True)
put('DHBloodPackFull', x1 - 4, y0, n=4, force=True)
put('VendingMachineWallMedical', x0 - 1, (y0 + y1) // 2, PI / 2, force=True)
spawn('SpawnPointDHEKMedic', [(x, (y0 + y1) // 2) for x in (x0 + 2, x0 + 5)], 2)
spawn('SpawnPointDHEKMedic', [(x, (y0 + y1) // 2) for x in range(x0 + 8, x1 - 1, 2)], 6)
spawn('SpawnPointDHEKMedic', [(x1 - 3, (y0 + y1) // 2)], 1)
for room in ('or1', 'or2'):
    a0, b0, a1, b1 = ibox(room)
    cx = (a0 + a1) // 2
    put('OperatingTable', cx, (b0 + b1) // 2)
    put('DHVentilator', cx - 1, (b0 + b1) // 2)
    put('DHLifeSupport', cx + 1, (b0 + b1) // 2)
    put('DHIVDripFilled', cx, (b0 + b1) // 2 + 2)
    put('TableReinforcedGlass', a0, b0)
    put('TableReinforcedGlass', a0 + 1, b0)
    put('DHFieldSurgeryKitFilled', a0, b0, force=True)
    put('SawAdvanced', a0 + 1, b0, force=True)
    put('BoxLatexGloves', a0 + 1, b0, force=True)
    put('BoxSterileMask', a0 + 1, b0, force=True)
    put('DHAutoclave', a1, b0)
    put('SinkWide', a1, b1, FACE['S'])
    door(room, 'labs', 'AirlockMedicalGlassLocked')
a0, b0, a1, b1 = ibox('chem')
for i, proto in enumerate(('DHChemDispenser', 'DHChemDispenser', 'DHChemMaster', 'DHChemMaster')):
    put(proto, a0 + i, b1)
put('SinkWide', a1, b1, FACE['S'])
put('DHChemistryHotplate', a0, b1 - 3)
put('DHChemistryHotplate', a0, b1 - 4)
put('DHElectrolysisUnit', a1, b1 - 3)
for i, proto in enumerate(('DHFumeHood', 'DHFumeHood', 'DHCrateChemistryAcids', 'DHCrateChemistryBases', 'DHCrateChemistryOrganics')):
    put(proto, a0 + i, b0)
put('DHPathogenAnalyzer', a1 - 1, b0)
put('DHVirologyComputer', a1, b0)
put('TableReinforcedGlass', (a0 + a1) // 2, (b0 + b1) // 2)
put('TableReinforcedGlass', (a0 + a1) // 2 + 1, (b0 + b1) // 2)
for proto in ('BoxBeaker', 'LargeBeaker', 'LargeBeaker', 'BoxSyringe', 'BoxPillCanister'):
    put(proto, (a0 + a1) // 2, (b0 + b1) // 2, force=True)
door('chem', 'labs', 'AirlockMedicalGlassLocked', width=2)
a0, b0, a1, b1 = ibox('morgue')
for y in range(b0, b1 + 1, 2):
    put('Morgue', a0, y, FACE['E'])
put('BodyBagFolded', a1, b0, n=4)
door('morgue', 'labs', 'AirlockMedicalGlassLocked')

# --- ЛКП в каждом помещении (до выреза: кабели через вырез потом удаляются, поэтому у «Зоны вылета 1» ЛКП справа)
for room, side in (('rift', 'W'), ('art', 'W'), ('zone', 'N'), ('hangar', 'E'), ('magazine', 'S'), ('cargo', 'W'),
                   ('barracks', 'W'), ('brief', 'S'), ('wardroom', 'E'), ('hqhall', 'S'), ('cmd1', 'E'), ('cmd2', 'E'),
                   ('cmd3', 'E'), ('cmd4', 'E'), ('engL', 'W'), ('eng', 'S'), ('engR', 'E'), ('labs', 'W'),
                   ('or1', 'W'), ('or2', 'E'), ('chem', 'S'), ('morgue', 'W')):
    apc(room, side)

# --- пилоты челнока — у рампы в ангаре
spawn('SpawnPointDHEKPilot', sorted((p for p in INNER['zone'] if p not in HOLE), key=lambda p: (-p[0], -p[1])), 2)

# --- СН: от подстанций до каждого ЛКП по клеткам корабля
ship = set(T)
for room, wall, inner in APCS:
    CABLE['CableMV'].update(bfs(SUBS[0], wall, ship))
CABLE['CableMV'].update(bfs(SUBS[0], SUBS[1], ship))


def deck_power(room):
    """Питание верхнего уровня: фидер от реакторов нижней палубы (ВН) → подстанция → СН до каждого ЛКП."""
    cells = sorted(INNER[room], key=lambda p: (p[1], p[0]))
    occupied = {(e[1], e[2]) for e in E} | set(W)
    for x, y in cells:
        if (x, y) in occupied or (x + 1, y) in occupied or (x + 1, y) not in INNER[room]:
            continue
        put('DHCarrierDeckPowerFeed', x, y, force=True)
        put('SubstationBasic', x + 1, y, force=True)
        CABLE['CableHV'].update({(x, y), (x + 1, y)})
        sub = (x + 1, y)
        break
    else:
        raise SystemExit('нет места для фидера на уровне: ' + room)
    ship = set(T)
    CABLE['CableMV'].add(sub)
    for _room, wall, _inner in APCS:
        CABLE['CableMV'].update(bfs(sub, wall, ship))


print('уровень 0: помещений', len(INNER), 'ЛКП', len(APCS), 'точек появления', spawns)

# ================================================================ уровень 1 — палуба над «Зоной вылета 1»
new_deck(1)
x0, y0, x1, y1 = ibox('zone')
MID = ((x0 + x1) // 2, y1 - 11)     # клетка (0, 0) «Мидуэя»: вверх 10 клеток, вниз 12; сверху и снизу — проход
put('DHDropshipHangarMidway', *MID, force=True)
HOLE = {(MID[0] + x, MID[1] + y) for x, y in MIDWAY}
apc('zone', 'N')
for p in HOLE:
    T.pop(p, None)
    W.pop(p, None)
    INNER['zone'].discard(p)
    for k in CABLE:
        CABLE[k].discard(p)
E[:] = [e for e in E if (e[1], e[2]) not in HOLE or e[0] == 'DHDropshipHangarMidway']
SEAL_ROT = {(0, -1): 0.0, (0, 1): PI, (1, 0): PI / 2, (-1, 0): -PI / 2}
for (x, y) in list(T):
    for (dx, dy), rot in SEAL_ROT.items():
        if (x + dx, y + dy) in HOLE and (x, y) not in W:
            E.append(('DHHangarAirSeal', x, y, rot))
zone = INNER['zone']
ring = {p for p in zone if any((p[0] + dx, p[1] + dy) not in zone for dx, dy in N8)}
CABLE['CableApcExtension'].update(ring)
CABLE['CableApcExtension'] = {p for p in CABLE['CableApcExtension'] if p not in HOLE}
deck_power('zone')
print('уровень 1: помещений', len(INNER), 'ЛКП', len(APCS))


def midway_roof():
    """Клетки ходовой крыши «Мидуэя» (над вырезом стоит его крыша)."""
    out = set()
    text = open('Resources/Maps/_DarkestHour/Shuttles/midway_roof.yml', encoding='utf-8').read()
    for ind, data in re.findall(r'ind: (-?\d+,-?\d+)\n\s+tiles: (\S+)', text):
        cx, cy = map(int, ind.split(','))
        raw = base64.b64decode(data)
        step = len(raw) // 256
        for i in range(256):
            if struct.unpack_from('<i', raw, i * step)[0]:
                out.add((MID[0] + cx * 16 + i % 16, MID[1] + cy * 16 + i // 16))
    return out


# ================================================================ уровень 2 — галерея над «Зоной вылета 1» (над кабиной — крыша «Мидуэя»)
new_deck(2)
MROOF = midway_roof() | HOLE
apc('zone', 'N')
for p in MROOF:
    T.pop(p, None)
    W.pop(p, None)
    INNER['zone'].discard(p)
    for k in CABLE:
        CABLE[k].discard(p)
E[:] = [e for e in E if (e[1], e[2]) not in MROOF]
for (x, y) in list(T):
    for (dx, dy), rot in SEAL_ROT.items():
        if (x + dx, y + dy) in MROOF and (x, y) not in W:
            E.append(('DHHangarAirSeal', x, y, rot))
CABLE['CableApcExtension'] = {p for p in CABLE['CableApcExtension'] if p not in MROOF}
deck_power('zone')
print('уровень 2: помещений', len(INNER), 'ЛКП', len(APCS))

# ================================================================ переходы между уровнями


def free_on(level, p):
    d = DECKS[level]
    return p in d['T'] and p not in d['W'] and all((e[1], e[2]) != p for e in d['E'])


def near_door(level, p):
    d = DECKS[level]
    return any(d['W'].get((p[0] + dx, p[1] + dy), '').startswith(('Airlock', 'DHAirlock')) for dx, dy in N8)


def ladder(lower, room_lower, upper, room_upper, near, skip=frozenset()):
    """Универсальная лестница (DHZLadder) в одной клетке на двух соседних уровнях."""
    cells = DECKS[lower]['INNER'].get(room_lower, set()) & DECKS[upper]['INNER'].get(room_upper, set())
    cells = [p for p in cells if p not in skip and free_on(lower, p) and free_on(upper, p)
             and not near_door(lower, p) and not near_door(upper, p)]
    if not cells:
        raise SystemExit('нет места для лестницы %s/%s' % (room_lower, room_upper))
    p = min(cells, key=lambda c: (abs(c[0] - near[0]) + abs(c[1] - near[1]), c))
    DECKS[lower]['E'].append(('DHZLadder', p[0], p[1], None))
    DECKS[upper]['E'].append(('DHZLadder', p[0], p[1], None))
    return p


def zlift(lower, room_lower, upper, room_upper, near):
    """Грузовой Z-лифт: платформа 3×3 и пульт рядом на обоих уровнях."""
    both = DECKS[lower]['INNER'].get(room_lower, set()) & DECKS[upper]['INNER'].get(room_upper, set())
    best = None
    for (cx, cy) in sorted(both, key=lambda c: (abs(c[0] - near[0]) + abs(c[1] - near[1]), c)):
        block = [(cx + dx, cy + dy) for dx in (-1, 0, 1) for dy in (-1, 0, 1)] + [(cx + 2, cy + 1)]
        if all(c in both and free_on(lower, c) and free_on(upper, c) for c in block):
            best = (cx, cy)
            break
    if best is None:
        raise SystemExit('нет места для Z-лифта %s/%s' % (room_lower, room_upper))
    for level in (lower, upper):
        DECKS[level]['E'].append(('DHZLiftPlatform', best[0], best[1], None))
        DECKS[level]['E'].append(('DHZLiftPanel', best[0] + 2, best[1] + 1, None))
    return best


zx0, zy0, zx1, zy1 = (min(p[0] for p in DECKS[0]['INNER']['zone']), min(p[1] for p in DECKS[0]['INNER']['zone']),
                      max(p[0] for p in DECKS[0]['INNER']['zone']), max(p[1] for p in DECKS[0]['INNER']['zone']))
ladder(0, 'zone', 1, 'zone', (zx0, zy1), HOLE)          # ангар ↔ палуба вокруг кабины
ladder(0, 'zone', 1, 'zone', (zx0, zy0), HOLE)
ladder(1, 'zone', 2, 'zone', (zx1, zy1), MROOF)         # палуба ↔ галерея

# =============================================================== запись


def write(level, path, name, carrier, roof_tiles=None, roof_ents=(), roof_flags=()):
    """roof_tiles — ходовая крыша нижнего уровня, влитая в грид этого (без воздуха); roof_flags — клетки с флагом
    крыши (видна пилоту сверху, выйти на неё нельзя)."""
    use_deck(level)
    roof_tiles = roof_tiles or {}
    tiles_all = dict(T)
    tiles_all.update(roof_tiles)
    tile_ids = ['Space'] + sorted(set(tiles_all.values()))
    tid = {n: i for i, n in enumerate(tile_ids)}

    by = {}
    for (x, y), tname in tiles_all.items():
        by.setdefault((x // 16, y // 16), {})[(x % 16, y % 16)] = tid[tname]
    chunk_list = []
    for (cx, cy), cells in sorted(by.items()):
        data = bytearray()
        for i in range(256):
            data += struct.pack('<iBBB', cells.get((i % 16, i // 16), 0), 0, 0, 0)
        chunk_list.append((cx, cy, base64.b64encode(bytes(data)).decode()))

    air = {}
    for (x, y) in T:
        air.setdefault((x // 4, y // 4), 0)
        air[(x // 4, y // 4)] |= 1 << ((x % 4) + (y % 4) * 4)

    ents = []
    for (x, y), proto in W.items():
        ents.append((proto, x, y, None))
    ents += E
    ents += list(roof_ents)
    for kind, cells in CABLE.items():
        for (x, y) in cells:
            if (x, y) in T:
                ents.append((kind, x, y, None))

    lines = []
    w = lines.append
    w('meta:')
    w('  format: 7')
    w('  category: Grid')
    w('  engineVersion: 289.0.0')
    w('  forkId: ""')
    w('  forkVersion: ""')
    w('  time: 11/12/2026 08:00:00')
    w('  entityCount: ENTITY_COUNT')
    w('maps: []')
    w('grids:')
    w('- 1')
    w('orphans:')
    w('- 1')
    w('nullspace: []')
    w('tilemap:')
    for i, n in enumerate(tile_ids):
        w('  %d: %s' % (i, n))
    w('entities:')
    w('- proto: ""')
    w('  entities:')
    w('  - uid: 1')
    w('    components:')
    w('    - type: MetaData')
    w('      name: %s' % name)
    w('    - type: Transform')
    w('      parent: invalid')
    w('    - type: MapGrid')
    w('      chunks:')
    for cx, cy, data in chunk_list:
        w('        %d,%d:' % (cx, cy))
        w('          ind: %d,%d' % (cx, cy))
        w('          tiles: %s' % data)
        w('          version: 7')
    w('    - type: Broadphase')
    w('    - type: Physics')
    w('      fixedRotation: False')
    w('      bodyType: Dynamic')
    w('      bodyStatus: InAir')
    w('    - type: Fixtures')
    w('      fixtures: {}')
    w('    - type: OccluderTree')
    w('    - type: SpreaderGrid')
    if carrier:
        w('    - type: Shuttle')
        w('      dampingModifier: 0.25')
    w('    - type: ImplicitRoof')
    w('    - type: GridPathfinding')
    w('    - type: Gravity')
    w('      enabled: True')
    w('      inherent: True')
    w('    - type: GridAtmosphere')
    w('      version: 2')
    w('      data:')
    w('        uniqueMixes:')
    w('        - temperature: 293.15')
    w('          volume: 2500')
    w('          moles:')
    w('            Oxygen: 21.824879')
    w('            Nitrogen: 82.10312')
    w('        tiles:')
    for (cx, cy), mask in sorted(air.items()):
        w('          %d,%d:' % (cx, cy))
        w('            0: %d' % mask)
    w('        chunkSize: 4')
    w('    - type: GasTileOverlay')
    w('    - type: RadiationGridResistance')
    w('    - type: NavMap')
    w('    - type: ExplosionAirtightGrid')
    if roof_flags:
        rf = {}
        for x, y in roof_flags:
            rf[(x // 8, y // 8)] = rf.get((x // 8, y // 8), 0) | (1 << ((x % 8) + (y % 8) * 8))
        w('    - type: Roof')
        w('      data:')
        for (cx, cy), mask in sorted(rf.items()):
            w('        %d,%d: %d' % (cx, cy, mask))
    by_proto = {}
    for proto, x, y, rot in ents:
        by_proto.setdefault(proto, []).append((x, y, rot))
    cargo_lift_uid = None
    if level == 0:
        assert len(by_proto.get('DHEKCargoLift', ())) == 1
        assert len(by_proto.get('DHEKComputerCargoOrders', ())) == 1
        cargo_lift_uid = 2 + sum(len(by_proto[p]) for p in sorted(by_proto) if p < 'DHEKCargoLift')
    uid = 2
    for proto in sorted(by_proto):
        w('- proto: %s' % proto)
        w('  entities:')
        for x, y, rot in by_proto[proto]:
            w('  - uid: %d' % uid)
            w('    components:')
            w('    - type: Transform')
            if rot:
                w('      rot: %r rad' % rot)
            w('      pos: %s,%s' % (x + 0.5, y + 0.5))
            w('      parent: 1')
            if proto == 'DHEKComputerCargoOrders' and cargo_lift_uid is not None:
                w('    - type: DeviceLinkSource')
                w('      linkedPorts:')
                w('        %d:' % cargo_lift_uid)
                w('        - - OrderSender')
                w('          - OrderReceiver')
            uid += 1
    w('...')
    text = '\n'.join(lines) + '\n'
    text = text.replace('ENTITY_COUNT', str(uid - 1))
    open(path, 'w', encoding='utf-8').write(text)
    print(path, 'entities', uid - 1, 'tiles', len(tiles_all))


# ================================================================ крыша над всем кораблём (решение автора 2026-11-27)
# Крыша без своего воздуха (в космосе — вакуум, нужен скафандр): над нижней палубой там, где нет полётной (уровень 1),
# над полётной палубой — кроме ВПП (проём для штурмовика), выреза под «Мидуэй» (там его крыша) и надстройки
# (уровень 2), над надстройкой — уровень 3. Люк из казарм на крышу нижней палубы; с крыши надстройки на крышу палубы —
# спрыгнуть.
# Правка 2026-12-03: крыши больше не отдельные гриды — те телепортом ехали за корпусом и при сбое (прыжок, переход)
# оставались висеть повёрнутыми поверх палуб. Крыша уровня 1 влита в грид полётной палубы, уровня 2 — в грид
# надстройки; над надстройкой (уровень 3) — только флаг крыши на её гриде: пилот видит крышу, выйти на неё нельзя.
# Правка 2026-12-03 (2): ходовая крыша — невидимым тайлом, как у «Мидуэя»: по ней ходят и не проваливаются, но тёмных
# плит вокруг полётной палубы и надстройки не видно.
ROOF_TILE = ROOF_EDGE = 'DHMidwayTileInvisible'
foot0 = set(DECKS[0]['T'])
foot1 = set(DECKS[1]['T']) | HOLE
foot2 = set(DECKS[2]['T']) | MROOF
# ОНК: над нижней палубой — крыша везде, кроме зоны (там палуба уровня 1); над зоной — галерея уровня 2 и крыша «Мидуэя»;
# над галереей — флаг крыши (уровень 3).
ROOFS = {
    1: foot0 - foot1,
    2: set(),
    3: foot2 - MROOF,
}
ROOF_ENTS = {1: [], 2: [], 3: []}


def roof_hatch(level, deck_level, room, near):
    """Люк на крышу: лестница в помещении уровня ниже и над ней — на крыше."""
    d = DECKS[deck_level]
    cells = [p for p in d['INNER'].get(room, ()) if p in ROOFS[level] and free_on(deck_level, p)
             and not near_door(deck_level, p)]
    if not cells:
        raise SystemExit('нет места для люка на крышу: ' + room)
    p = min(cells, key=lambda c: (abs(c[0] - near[0]) + abs(c[1] - near[1]), c))
    d['E'].append(('DHZLadder', p[0], p[1], None))
    ROOF_ENTS[level].append(('DHZLadder', p[0], p[1], None))


k = DECKS[0]['INNER']['barracks']
roof_hatch(1, 0, 'barracks', (min(x for x, _ in k), max(y for _, y in k)))


def roof_tiles(level):
    """Тайлы ходовой крыши уровня: край — другой плитой (край там, где рядом ни крыши, ни палубы этого уровня)."""
    cells = ROOFS[level]
    deck = set(DECKS[level]['T']) if level in DECKS else set()
    out = {}
    for (x, y) in cells:
        edge = any((x + dx, y + dy) not in cells and (x + dx, y + dy) not in deck for dx, dy in N8)
        out[(x, y)] = ROOF_EDGE if edge else ROOF_TILE
    return out


os.makedirs(os.path.dirname(OUT), exist_ok=True)
write(0, OUT, 'ONK EC carrier Steadfast', True)
write(1, OUT_DECK, 'ONK EC carrier Steadfast — hangar deck', False, roof_tiles=roof_tiles(1), roof_ents=ROOF_ENTS[1])
write(2, OUT_ISLAND, 'ONK EC carrier Steadfast — hangar gallery', False, roof_tiles=roof_tiles(2),
      roof_ents=ROOF_ENTS[2], roof_flags=ROOFS[3])
