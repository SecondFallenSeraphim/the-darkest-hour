#!/usr/bin/env python3
"""Bulk-port MORE faction clothing (quantity > minimal).

Emp Ve-Yu/ИТМ: remaining PMC heads/uniforms/gloves → OD.
Rep USMC/CBRN: remaining JungleHats + DesertHats soft headwear.
ONC Prodigy: large PRODIGY_REDUX haul (hats, jackets, masks, attachments, packs, belts).

Writes prototypes to Resources/Prototypes/_DarkestHour/Clothing/rmc_factions_extra.yml
Does NOT touch modular MB-4 / IR-7 / existing Factions belt ports.
"""
from __future__ import annotations

import json
import os
import re
import shutil

from PIL import Image

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', '..'))
CMU = os.environ.get('CMU_ROOT', '/tmp/RussianCM/Content.CMU/Resources/Textures/CMU14')
RMC = os.path.join(ROOT, 'Resources/Textures/_RMC14')
OUT_CMU = os.path.join(ROOT, 'Resources/Textures/_CMU14/Clothing')
OUT_DH = os.path.join(ROOT, 'Resources/Textures/_DarkestHour/Clothing')
YAML_OUT = os.path.join(ROOT, 'Resources/Prototypes/_DarkestHour/Clothing/rmc_factions_extra.yml')

OD = [
    (0x0A, 0x0A, 0x0C), (0x16, 0x16, 0x1A), (0x26, 0x26, 0x2C), (0x34, 0x3A, 0x2C),
    (0x45, 0x4C, 0x3A), (0x56, 0x5E, 0x48), (0x68, 0x70, 0x58), (0x7A, 0x84, 0x68),
]
OCHRE, OCHRE_DIM = (0xE8, 0xA8, 0x20), (0xC8, 0x88, 0x18)


def copy_rsi(src: str, dst: str) -> bool:
    if not os.path.isdir(src):
        print('missing', src)
        return False
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    if os.path.isdir(dst):
        shutil.rmtree(dst)
    shutil.copytree(src, dst)
    return True


def _lum(r, g, b):
    return (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0


def _sat(r, g, b):
    mx, mn = max(r, g, b), min(r, g, b)
    return 0.0 if mx == 0 else (mx - mn) / mx


def remap_od(im: Image.Image) -> Image.Image:
    im = im.convert('RGBA')
    px = im.load()
    w, h = im.size
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a < 16:
                continue
            L, S = _lum(r, g, b), _sat(r, g, b)
            if S > 0.35 and r > 140 and g > 90 and b < 110 and r >= g:
                px[x, y] = (*OCHRE, a) if L > 0.55 else (*OCHRE_DIM, a)
                continue
            if L < 0.12:
                px[x, y] = (*OD[0], a)
            elif L < 0.22:
                px[x, y] = (*OD[1], a)
            else:
                idx = min(len(OD) - 1, max(2, int(round(L * (len(OD) - 1)))))
                px[x, y] = (*OD[idx], a)
    return im


def remap_rsi(path: str) -> None:
    for name in os.listdir(path):
        if name.endswith('.png'):
            p = os.path.join(path, name)
            remap_od(Image.open(p)).save(p)


def stamp(path: str, copyright: str) -> None:
    meta = os.path.join(path, 'meta.json')
    if not os.path.isfile(meta):
        return
    with open(meta, encoding='utf-8') as f:
        m = json.load(f)
    m['copyright'] = copyright
    m['license'] = 'CC-BY-SA-3.0'
    with open(meta, 'w', encoding='utf-8') as f:
        json.dump(m, f, indent=4)
        f.write('\n')


def slug(s: str) -> str:
    s = s.lower().replace('.rsi', '')
    s = re.sub(r'[^a-z0-9]+', '_', s).strip('_')
    return s


def classify(states: list[str], name: str) -> str:
    n = name.lower()
    joined = ' '.join(states).lower()
    if 'equipped-feet' in joined or 'boot' in n or 'shoe' in n:
        return 'shoes'
    if 'equipped-belt' in joined or 'belt' in n:
        return 'belt'
    if 'equipped-backpack' in joined or 'backpack' in n or 'satchel' in n or 'pack' in n:
        return 'backpack'
    if 'equipped-mask' in joined or 'mask' in n or 'balaclava' in n or 'nvg' in n:
        return 'mask'
    if 'equipped-hand' in joined or 'glove' in n:
        return 'gloves'
    if 'equipped-innerclothing' in joined or 'uniform' in n or 'fatigues' in n or 'shirt' in n or 'jeans' in n or 'clothes' in n:
        return 'uniform'
    if 'equipped-outerclothing' in joined or 'jacket' in n or 'coat' in n or 'vest' in n or 'apron' in n or 'webbing' in n or 'armor' in n and 'helmet' not in n:
        return 'outer'
    if 'equipped-helmet' in joined or 'helmet' in n or 'cap' in n or 'beret' in n or 'hat' in n or 'beanie' in n or 'boonie' in n or 'hardhat' in n:
        return 'head'
    return 'outer'


PARENT = {
    'uniform': 'ClothingUniformBase',
    'head': 'ClothingHeadBase',
    'outer': 'ClothingOuterStorageBase',
    'shoes': 'ClothingShoesBootsCombat',
    'belt': 'ClothingBeltMilitaryWebbing',
    'backpack': 'ClothingBackpackMerc',
    'mask': 'ClothingMaskGas',
    'gloves': 'ClothingHandsGlovesCombat',
}

# (src, dst_rel_under TextURES, faction, od_remap, entity_name_hint)
# dst_rel is relative to Resources/Textures/
JOBS: list[tuple[str, str, str, bool, str]] = []


def add(src: str, dst_rel: str, fac: str, od: bool, hint: str) -> None:
    JOBS.append((src, dst_rel, fac, od, hint))


# ---- Empire Ve-Yu / ИТМ (OD) ----
for name, hint in [
    ('commando.rsi', 'Commando helmet'),
    ('commando_alt.rsi', 'Commando alt helmet'),
    ('corporate.rsi', 'Corporate helmet'),
    ('heavy.rsi', 'Heavy PMC helmet'),
    ('manager.rsi', 'Manager helmet'),
]:
    add(f'{RMC}/Objects/Clothing/Head/PMC/{name}',
        f'_DarkestHour/Clothing/Head/Imperial/pmc_{slug(name)}.rsi', 'imp', True, hint)
for name, hint in [
    ('commando.rsi', 'PMC commando fatigues'),
    ('officer.rsi', 'PMC officer fatigues'),
    ('corporate.rsi', 'PMC corporate fatigues'),
]:
    add(f'{RMC}/Objects/Clothing/Uniforms/PMC/{name}',
        f'_DarkestHour/Clothing/Uniforms/Imperial/pmc_{slug(name)}.rsi', 'imp', True, hint)
add(f'{RMC}/Objects/Clothing/Hands/Gloves/pmc.rsi',
    '_DarkestHour/Clothing/Hands/Imperial/pmc_gloves.rsi', 'imp', True, 'PMC combat gloves')
add(f'{RMC}/Objects/Clothing/Hands/Gloves/royal_marine.rsi',
    '_DarkestHour/Clothing/Hands/Imperial/royal_gloves.rsi', 'imp', True, 'Royal combat gloves')
add(f'{RMC}/Objects/Clothing/Head/Royal/peaked.rsi',
    '_DarkestHour/Clothing/Head/Imperial/royal_peaked.rsi', 'imp', True, 'Royal peaked cap')
add(f'{RMC}/Objects/Clothing/Shoes/Boots/brown.rsi',
    '_DarkestHour/Clothing/Shoes/Imperial/boots_brown.rsi', 'imp', True, 'Brown combat boots')
add(f'{RMC}/Objects/Clothing/Shoes/Boots/jackboots.rsi',
    '_DarkestHour/Clothing/Shoes/Imperial/jackboots.rsi', 'imp', True, 'Jackboots')
for name, hint in [
    ('commando.rsi', 'PMC commando vest'),
    ('heavy.rsi', 'PMC heavy vest'),
    ('corporate.rsi', 'PMC corporate vest'),
]:
    add(f'{RMC}/Objects/Clothing/OuterClothing/PMC/{name}',
        f'_DarkestHour/Clothing/OuterClothing/Vests/imperial_{slug(name)}.rsi', 'imp', True, hint)

# ---- Republic USMC / CBRN ----
for name, hint in [
    ('cap.rsi', 'Patrol field cap'),
    ('flapcap.rsi', 'Flap cap'),
    ('m50tankerhelmet.rsi', 'M50 tanker helmet'),
    ('booniehat.rsi', 'Jungle boonie'),
    ('m10helmet.rsi', 'M10 helmet (jungle hat pack)'),
    ('m10corpsmanhelmet.rsi', 'M10 corpsman (jungle hat pack)'),
    ('m11helmet.rsi', 'M11 helmet (jungle hat pack)'),
    ('m30pilothelmet.rsi', 'M30 pilot (jungle hat pack)'),
]:
    add(f'{CMU}/Clothing/JungleHats/{name}',
        f'_CMU14/Clothing/USCMC/jh_{slug(name)}.rsi', 'rep', False, hint)
for name, hint in [
    ('cap.rsi', 'Desert patrol cap'),
    ('flapcap.rsi', 'Desert flap cap'),
    ('booniehat.rsi', 'Desert boonie'),
    ('m10mphelmet.rsi', 'M10 MP helmet'),
    ('m50tankerhelmet.rsi', 'Desert M50 tanker helmet'),
    ('m10helmet.rsi', 'Desert M10 helmet'),
    ('m10corpsmanhelmet.rsi', 'Desert M10 corpsman'),
    ('m11helmet.rsi', 'Desert M11 helmet'),
    ('m30pilothelmet.rsi', 'Desert M30 pilot'),
]:
    add(f'{CMU}/Clothing/DesertHats/{name}',
        f'_CMU14/Clothing/USCMC/desert_{slug(name)}.rsi', 'rep', False, hint)
add(f'{CMU}/Clothing/Shoes/spikedboots.rsi',
    '_CMU14/Clothing/USCMC/spiked_boots.rsi', 'rep', False, 'Spiked combat boots')
add(f'{RMC}/Objects/Clothing/Hands/Gloves/brown.rsi',
    '_CMU14/Clothing/USCMC/brown_gloves.rsi', 'rep', False, 'Brown combat gloves')
for kind in ('standard', 'medic', 'engineer', 'tanker'):
    src = f'{RMC}/Objects/Clothing/Uniforms/Marine/{kind}/jungle.rsi'
    if os.path.isdir(src):
        add(src, f'_CMU14/Clothing/USCMC/marine_{kind}_jungle.rsi', 'rep', False, f'Marine {kind} jungle fatigues')
for kind in ('standard', 'medic', 'engineer', 'tanker'):
    src = f'{RMC}/Objects/Clothing/Uniforms/Marine/{kind}/desert.rsi'
    if os.path.isdir(src):
        add(src, f'_CMU14/Clothing/USCMC/marine_{kind}_desert.rsi', 'rep', False, f'Marine {kind} desert fatigues')

# ---- ONC Prodigy bulk (skip named items already in rmc_factions.yml) ----
P = f'{CMU}/Clothing/PRODIGY_REDUX'
onc_bulk = [
    # officer / MP / support headwear (officer_beret already in rmc_factions.yml)
    ('MPs/MPberet.rsi', 'mp_beret', 'MP beret'),
    ('support personal/hats/mediccap.rsi', 'medic_cap', 'Medic cap'),
    ('support personal/hats/engineercap.rsi', 'engineer_cap', 'Engineer cap'),
    ('support personal/hats/hardhat.rsi', 'hard_hat', 'Hard hat'),
    ('infantry/NONCAMO/hats/blackbeanie.rsi', 'black_beanie', 'Black beanie'),
    ('infantry/NONCAMO/hats/greenbeanie.rsi', 'green_beanie', 'Green beanie'),
    ('pilots/greenpilothelmet.rsi', 'pilot_helmet_green', 'Green pilot helmet'),
    ('pilots/NVGs.rsi', 'nvg', 'NVGs'),
    ('infantry/NONCAMO/armor/commshelmet.rsi', 'comms_helmet', 'Comms helmet'),
    ('infantry/NONCAMO/WS stuff/faceshieldhelmet.rsi', 'faceshield_helmet', 'Faceshield helmet'),
    # jackets / outer
    ('FORALL/general outerclothing/prodigybomberjacket.rsi', 'bomber_jacket', 'Bomber jacket'),
    ('FORALL/general outerclothing/prodigyshirt.rsi', 'prodigy_shirt', 'Prodigy shirt'),
    ('FORALL/general outerclothing/prodigyexternalwebbing.rsi', 'external_webbing', 'External webbing'),
    ('support personal/outerclothing/prodigyengineerjacket.rsi', 'engineer_jacket', 'Engineer jacket'),
    ('support personal/outerclothing/prodigymedicaljacket.rsi', 'medical_jacket', 'Medical jacket'),
    ('support personal/outerclothing/prodigymedicalvest.rsi', 'medical_vest', 'Medical vest'),
    ('support personal/outerclothing/prodigylabapron.rsi', 'lab_apron', 'Lab apron'),
    ('support personal/outerclothing/prodigyscientist.rsi', 'scientist_coat', 'Scientist coat'),
    # armor attachments / extra vests
    ('infantry/NONCAMO/armor attachments/blackgeneralvest.rsi', 'black_general_vest', 'Black general vest'),
    ('infantry/NONCAMO/armor attachments/greengeneralvest.rsi', 'green_general_vest', 'Green general vest'),
    ('infantry/NONCAMO/armor attachments/blackmagazinevest.rsi', 'black_magazine_vest', 'Black magazine vest'),
    ('infantry/NONCAMO/armor attachments/greenmagazinevest.rsi', 'green_magazine_vest', 'Green magazine vest'),
    ('infantry/NONCAMO/armor attachments/blacksidearmvest.rsi', 'black_sidearm_vest', 'Black sidearm vest'),
    ('infantry/NONCAMO/armor attachments/greensidearmvest.rsi', 'green_sidearm_vest', 'Green sidearm vest'),
    ('infantry/NONCAMO/armor attachments/medicalvest.rsi', 'attach_medical_vest', 'Medical attachment vest'),
    ('infantry/NONCAMO/armor attachments/CTtoolvest.rsi', 'ct_tool_vest', 'CT tool vest'),
    ('infantry/NONCAMO/WS stuff/pointmanarmorvest.rsi', 'pointman_vest', 'Pointman armor vest'),
    # uniforms
    ('support personal/uniforms/jeans.rsi', 'jeans', 'Jeans'),
    ('support personal/uniforms/whiteshirt.rsi', 'white_shirt', 'White shirt'),
    # masks (gasmask already DHOncClothingMaskGas)
    ('FORALL/masks/balaclava.rsi', 'balaclava', 'Balaclava'),
    # packs / belts extras
    ('FORALL/backpacks/satchel.rsi', 'satchel', 'Satchel'),
    ('FORALL/backpacks/backpack.rsi', 'backpack_field', 'Field backpack'),
    ('FORALL/backpacks/CTbackpack.rsi', 'ct_backpack', 'CT backpack'),
    ('FORALL/backpacks/rocketbackpack.rsi', 'rocket_backpack', 'Rocket backpack'),
    ('FORALL/backpacks/medicalsatchel.rsi', 'medical_satchel', 'Medical satchel'),
    ('FORALL/belts/grenadebelt.rsi', 'grenade_belt', 'Grenade belt'),
    ('FORALL/belts/handgunbelt.rsi', 'handgun_belt', 'Handgun belt'),
    ('FORALL/belts/magazinebelt.rsi', 'magazine_belt', 'Magazine belt'),
    ('FORALL/belts/toolbelt.rsi', 'tool_belt', 'Tool belt'),
    ('FORALL/belts/SLgrenadebelt.rsi', 'sl_grenade_belt', 'SL grenade belt'),
    ('FORALL/belts/swordbelt.rsi', 'sword_belt', 'Sword belt'),
    ('FORALL/belts/medicalbelt.rsi', 'medical_belt', 'Medical belt'),
    ('FORALL/belts/generalbelt.rsi', 'general_belt', 'General belt'),
    # ghillie
    ('infantry/NONCAMO/WS stuff/ghillie/jungle/ghilliehelmet.rsi', 'ghillie_helmet_jungle', 'Jungle ghillie helmet'),
    ('infantry/NONCAMO/WS stuff/ghillie/jungle/ghilliearmor.rsi', 'ghillie_armor_jungle', 'Jungle ghillie armor'),
    ('infantry/NONCAMO/WS stuff/ghillie/desert/ghilliehelmet.rsi', 'ghillie_helmet_desert', 'Desert ghillie helmet'),
    ('infantry/NONCAMO/WS stuff/ghillie/desert/ghilliearmor.rsi', 'ghillie_armor_desert', 'Desert ghillie armor'),
    ('infantry/NONCAMO/WS stuff/ghillie/snow/ghilliehelmet.rsi', 'ghillie_helmet_snow', 'Snow ghillie helmet'),
    ('infantry/NONCAMO/WS stuff/ghillie/snow/ghilliearmor.rsi', 'ghillie_armor_snow', 'Snow ghillie armor'),
    # pouches / leg attachments
    ('FORALL/generaluniformpouch.rsi', 'uniform_pouch', 'Uniform pouch'),
    ('infantry/NONCAMO/uniform attachments/blackdroppouch.rsi', 'black_drop_pouch', 'Black drop pouch'),
    ('infantry/NONCAMO/uniform attachments/greendroppouch.rsi', 'green_drop_pouch', 'Green drop pouch'),
    ('infantry/NONCAMO/uniform attachments/blackmagazinelegpouch.rsi', 'black_mag_leg_pouch', 'Black mag leg pouch'),
    ('infantry/NONCAMO/uniform attachments/greenmagazinelegpouch.rsi', 'green_mag_leg_pouch', 'Green mag leg pouch'),
    ('infantry/NONCAMO/uniform attachments/blacksidearmlegpouch.rsi', 'black_sidearm_leg_pouch', 'Black sidearm leg pouch'),
    ('infantry/NONCAMO/uniform attachments/greensidearmlegpouch.rsi', 'green_sidearm_leg_pouch', 'Green sidearm leg pouch'),
]
for rel, out_name, hint in onc_bulk:
    add(f'{P}/{rel}', f'_CMU14/Clothing/PRODIGY_REDUX/{out_name}.rsi', 'onk', False, hint)

# Prodigy Security Forces extras (ONC-adjacent grey)
PSF = f'{CMU}/Clothing/ProdigySecurityForces'
if os.path.isdir(PSF):
    for name, hint in [
        ('beret.rsi', 'Security beret'),
        ('cap.rsi', 'Security cap'),
        ('fatigues.rsi', 'Security fatigues'),
        ('helmet.rsi', 'Security helmet'),
        ('flakvest.rsi', 'Security flak vest'),
        ('flakvestlight.rsi', 'Security light flak'),
        ('flakvestmedical.rsi', 'Security medical flak'),
    ]:
        add(f'{PSF}/{name}', f'_CMU14/Clothing/PRODIGY_REDUX/sec_{slug(name)}.rsi', 'onk', False, hint)
    art = os.path.join(PSF, 'ArmedRepairTeam')
    if os.path.isdir(art):
        for name, hint in [
            ('partfatigues.rsi', 'ART fatigues'),
            ('parthelmet.rsi', 'ART helmet'),
        ]:
            add(f'{art}/{name}', f'_CMU14/Clothing/PRODIGY_REDUX/art_{slug(name)}.rsi', 'onk', False, hint)


def entity_id(fac: str, kind: str, dst: str) -> str:
    base = {
        'imp': 'DHImperialClothing',
        'rep': 'DHRepublicClothing',
        'onk': 'DHOncClothing',
    }[fac]
    tag = slug(os.path.basename(dst).replace('.rsi', ''))
    tag = tag.replace('pmc_', '').replace('prodigy_', '').replace('marine_', '')
    # avoid HandsGlovesGloves / UniformUniformPouch
    if kind == 'gloves':
        tag = re.sub(r'^gloves_?', '', tag)
        tag = re.sub(r'_?gloves$', '', tag) or 'Combat'
    if kind == 'uniform' and tag.startswith('uniform_'):
        tag = tag[len('uniform_'):]
    if kind == 'backpack' and tag.startswith('backpack_'):
        tag = tag[len('backpack_'):]
    prefix = {
        'uniform': 'Uniform',
        'head': 'Head',
        'outer': 'Outer',
        'shoes': 'Shoes',
        'belt': 'Belt',
        'backpack': 'Backpack',
        'mask': 'Mask',
        'gloves': 'HandsGloves',
    }.get(kind, 'Item')
    return f'{base}{prefix}{"".join(p.title() for p in tag.split("_") if p)}'


def load_existing_ids() -> set[str]:
    ids: set[str] = set()
    proto = os.path.join(ROOT, 'Resources/Prototypes/_DarkestHour/Clothing')
    for dirpath, _, files in os.walk(proto):
        for fn in files:
            if not fn.endswith(('.yml', '.yaml')) or fn == 'rmc_factions_extra.yml':
                continue
            path = os.path.join(dirpath, fn)
            with open(path, encoding='utf-8') as f:
                for line in f:
                    m = re.match(r'^  id:\s*(\S+)', line)
                    if m:
                        ids.add(m.group(1))
    return ids


def yaml_escape(s: str) -> str:
    return s.replace('"', '\\"')


def main() -> None:
    entities = []
    n = 0
    existing_ids = load_existing_ids()
    seen_ids: set[str] = set(existing_ids)
    skipped_yaml = 0
    for src, dst_rel, fac, od, hint in JOBS:
        dst = os.path.join(ROOT, 'Resources/Textures', dst_rel)
        if not copy_rsi(src, dst):
            continue
        if od:
            remap_rsi(dst)
            stamp(dst, f'RMC remapped OD for Empire Ve-Yu / ИТМ — {hint}')
        else:
            stamp(dst, f'CMU/RMC port for {"ONC" if fac=="onk" else "Republic USMC/CBRN"} — {hint}')
        n += 1
        meta_path = os.path.join(dst, 'meta.json')
        states = []
        if os.path.isfile(meta_path):
            with open(meta_path, encoding='utf-8') as f:
                states = [s['name'] for s in json.load(f).get('states', [])]
        kind = classify(states, os.path.basename(dst))
        # pouches / leg attachments → belt if equipped-belt, else outer storage
        bn = os.path.basename(dst).lower()
        if 'pouch' in bn and kind == 'uniform':
            kind = 'belt' if any('equipped-belt' in s.lower() for s in states) else 'outer'
        parent = PARENT[kind]
        if kind == 'outer':
            if 'vest' in bn or 'webbing' in bn or 'armor' in bn or 'pouch' in bn:
                parent = 'ClothingOuterStorageBase'
            else:
                parent = 'ClothingOuterBase'
        if kind == 'mask' and 'gas' not in bn:
            parent = 'ClothingMaskPullableBase' if 'balaclava' in bn else 'ClothingMaskBase'
        base_eid = entity_id(fac, kind, dst)
        if base_eid in existing_ids:
            skipped_yaml += 1
            print('sprite-only', dst_rel, '(exists', base_eid + ')')
            continue
        eid = base_eid
        while eid in seen_ids:
            eid += 'X'
        seen_ids.add(eid)
        sprite = dst_rel
        # Player-facing: never say «Prodigy» (asset source only). Fix bulk camelCase (mP→MP).
        hint_name = hint
        for a, b in (
            ('mP ', 'MP '), ('nVGs', 'NVGs'), ('cT ', 'CT '), ('sL ', 'SL '),
            ('aRT ', 'ART '), ('pMC ', 'PMC '), ('Prodigy shirt', 'field shirt'),
            ('prodigy shirt', 'field shirt'),
        ):
            hint_name = hint_name.replace(a, b)
        fac_label = {
            'imp': 'Imperial',
            'rep': 'Republican',
            'onk': 'ONC',
        }[fac]
        name = fac_label + ' ' + hint_name[0].lower() + hint_name[1:]
        # Player-facing: IC lore only — never dump CMU/RMC brand tags (Ve-Yu, ИТМ, USMC, CBRN, Prodigy).
        desc_tag = {
            'imp': 'Imperial Marine Corps',
            'rep': 'Republican Army Corps',
            'onk': 'Oceanic National Corporation',
        }[fac]
        desc = f'{hint_name} of the {desc_tag}.'
        block = [
            f'- type: entity',
            f'  parent: {parent}',
            f'  id: {eid}',
            f'  name: "{yaml_escape(name)}"',
            f'  description: "{yaml_escape(desc)}"',
            f'  components:',
            f'  - type: Sprite',
            f'    sprite: {sprite}',
        ]
        if kind == 'belt':
            block.append('    state: icon')
        block += [
            f'  - type: Clothing',
            f'    sprite: {sprite}',
            '',
        ]
        entities.append('\n'.join(block))
        print('ported', dst_rel, '→', eid)

    header = (
        '# Auto-generated bulk faction clothing ports (quantity pass).\n'
        '# Asset refs: Emp Ve-Yu/ИТМ · Rep USMC/CBRN · ONC Prodigy (sprites only).\n'
        '# Player-facing names/descs: Imperial / Republican / ONC IC lore — never brand dumps.\n'
        '# regenerate via Tools/_DarkestHour/modular_armor/port_faction_clothing_bulk.py\n'
        '\n'
    )
    os.makedirs(os.path.dirname(YAML_OUT), exist_ok=True)
    with open(YAML_OUT, 'w', encoding='utf-8') as f:
        f.write(header)
        f.write('\n'.join(entities))
        if entities and not entities[-1].endswith('\n'):
            f.write('\n')
    print(
        f'done {n} sprite ports; wrote {os.path.relpath(YAML_OUT, ROOT)} '
        f'({len(entities)} entities, {skipped_yaml} yaml-skipped)'
    )


if __name__ == '__main__':
    main()
