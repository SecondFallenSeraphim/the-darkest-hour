#!/usr/bin/env python3
# DarkestHour: порт спрайтов снарядов техники из RMC-14 (cmss13 / RMC) — siege polish п.9.
#
# Тянет RSI полёта снарядов (не ящики — те уже в Structures/Vehicles/ammo/vehicles.rsi):
#   bullet_projectiles, shotgun_projectiles (autocannon), m5spec_projectiles, firesentry_projectile.
# State ltb уже лежит в Objects/Weapons/Guns/Projectiles/projectiles.rsi — не дублируем.
#
# Запуск из корня репозитория:
#   python3 Tools/_DarkestHour/vehicles/port_projectiles.py [URL_базы_raw]
# По умолчанию — raw.githubusercontent.com/RMC-14/RMC-14/master/...

from __future__ import annotations

import json
import os
import sys
import urllib.request

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '../../..'))
OUT = os.path.join(
    ROOT, 'Resources/Textures/_RMC14/Objects/Weapons/Guns/Ammunition/Projectiles'
)
DEFAULT_BASE = (
    'https://raw.githubusercontent.com/RMC-14/RMC-14/master/'
    'Resources/Textures/_RMC14/Objects/Weapons/Guns/Ammunition/Projectiles'
)

# RSI → нужные png (meta.json всегда). Полный набор states как в RMC, чтобы meta совпадал.
RSIS = {
    'bullet_projectiles.rsi': ['bullet.png'],
    'shotgun_projectiles.rsi': [
        'autocannon.png', 'beanbag.png', 'buckshot.png', 'flechette.png', 'shrapnelshot.png'
    ],
    'm5spec_projectiles.rsi': [
        'm5_84mm_ap.png', 'm5_84mm_he.png', 'm5_84mm_wp.png', 'm5_84mm_custom.png'
    ],
    'firesentry_projectile.rsi': ['pulse0.png'],
}


def fetch(url: str, dest: str) -> None:
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    with urllib.request.urlopen(url) as r, open(dest, 'wb') as f:
        f.write(r.read())
    print('wrote', os.path.relpath(dest, ROOT))


def main() -> None:
    base = sys.argv[1] if len(sys.argv) > 1 else DEFAULT_BASE
    for rsi, pngs in RSIS.items():
        files = ['meta.json', *pngs]
        for name in files:
            fetch(f'{base}/{rsi}/{name}', os.path.join(OUT, rsi, name))
        meta = json.load(open(os.path.join(OUT, rsi, 'meta.json')))
        states = {s['name'] for s in meta['states']}
        expected = {os.path.splitext(p)[0] for p in pngs}
        missing = expected - states
        extra = states - expected
        if missing or extra:
            print(f'WARN {rsi}: missing_in_meta={missing} extra_in_meta={extra}')
    print('done. Wire DHVehicle* projectiles in Vehicles/*.yml to these RSI states.')


if __name__ == '__main__':
    main()
