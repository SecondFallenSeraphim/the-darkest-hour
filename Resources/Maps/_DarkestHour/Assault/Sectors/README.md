# Siege planet sectors (ops zone 3×3)

Playable sector maps for the multi-sector Siege planet. Every **surface** is chunk-aligned **256×256**.
Military Base sits at ops-cell center `(1,1)`; tunnel neighbor graph is preserved (not forced to grid adjacency).

Generators:

```bash
python3 Tools/_DarkestHour/planet_map/military_base_sector_build.py
python3 Tools/_DarkestHour/planet_map/spaceport_build.py
python3 Tools/_DarkestHour/planet_map/remaining_sectors_build.py
python3 Tools/_DarkestHour/planet_map/remaining_sectors_build.py --only Mountains --preview /tmp/sectors
python3 Tools/_DarkestHour/planet_map/ops_zone_overview.py --out /tmp/ops-zone
```

Shared helpers: `Tools/_DarkestHour/planet_map/sector_common.py`  
Prototypes: `Resources/Prototypes/_DarkestHour/Assault/Sectors/{military_base,spaceport,remaining_sectors,_shared}.yml`  
(`dhPlanetSector` + `gameMap` + station + warp/sector markers; **not** added to `DHAssaultMapPool` — sector graph wires load.)

## Z levels (canonical)

| Sector | Ops cell | Z count | Z indices | Notes |
| --- | --- | ---: | --- | --- |
| Mountains | (0,2) | 5 | −2…+2 | caves + observation |
| FoothillsPko | (1,2) | 3 | −1…+1 | bunker / battery / deck |
| DesertRls | (2,2) | 2 | 0…+1 | RLS + upper deck |
| Forest | (0,1) | 1+2 | 0; mine −1/−2 | surface + abandoned mine |
| MilitaryBase | (1,1) | 4 | −2…+1 | hub |
| Spaceport | (2,1) | 5 | −1…+3 | fuel … tower cupola |
| CoastDam | (0,0) | 1 | 0 | coast + dam |
| FieldVillage | (1,0) | 3 | 0…+2 | roofs always present |
| OilRig | (2,0) | 4 | −1…+2 | plant / deck / bridge / helideck |

## Map paths

| Sector id | Z | Path |
| --- | --- | --- |
| CoastDam | 0 | `/Maps/_DarkestHour/Assault/Sectors/CoastDam/coast_dam.yml` |
| OilRig | 0 | `/Maps/_DarkestHour/Assault/Sectors/OilRig/oil_rig.yml` |
| OilRig | −1 | `/Maps/_DarkestHour/Assault/Sectors/OilRig/oil_rig_m1.yml` |
| OilRig | +1 | `/Maps/_DarkestHour/Assault/Sectors/OilRig/oil_rig_p1.yml` |
| OilRig | +2 | `/Maps/_DarkestHour/Assault/Sectors/OilRig/oil_rig_p2.yml` |
| Forest | 0 | `/Maps/_DarkestHour/Assault/Sectors/Forest/forest.yml` |
| Forest | −1 | `/Maps/_DarkestHour/Assault/Sectors/Forest/forest_m1.yml` |
| Forest | −2 | `/Maps/_DarkestHour/Assault/Sectors/Forest/forest_m2.yml` |
| FieldVillage | 0 | `/Maps/_DarkestHour/Assault/Sectors/FieldVillage/field_village.yml` |
| FieldVillage | +1 | `/Maps/_DarkestHour/Assault/Sectors/FieldVillage/field_village_p1.yml` |
| FieldVillage | +2 | `/Maps/_DarkestHour/Assault/Sectors/FieldVillage/field_village_p2.yml` |
| DesertRls | 0 | `/Maps/_DarkestHour/Assault/Sectors/DesertRls/desert_rls.yml` |
| DesertRls | +1 | `/Maps/_DarkestHour/Assault/Sectors/DesertRls/desert_rls_p1.yml` |
| FoothillsPko | 0 | `/Maps/_DarkestHour/Assault/Sectors/FoothillsPko/foothills_pko.yml` |
| FoothillsPko | −1 | `/Maps/_DarkestHour/Assault/Sectors/FoothillsPko/foothills_pko_m1.yml` |
| FoothillsPko | +1 | `/Maps/_DarkestHour/Assault/Sectors/FoothillsPko/foothills_pko_p1.yml` |
| Mountains | 0 | `/Maps/_DarkestHour/Assault/Sectors/Mountains/mountains.yml` |
| Mountains | −2 | `/Maps/_DarkestHour/Assault/Sectors/Mountains/mountains_m2.yml` |
| Mountains | −1 | `/Maps/_DarkestHour/Assault/Sectors/Mountains/mountains_m1.yml` |
| Mountains | +1 | `/Maps/_DarkestHour/Assault/Sectors/Mountains/mountains_p1.yml` |
| Mountains | +2 | `/Maps/_DarkestHour/Assault/Sectors/Mountains/mountains_p2.yml` |
| MilitaryBase | 0… | `/Maps/_DarkestHour/Assault/Sectors/MilitaryBase/military_base*.yml` |
| Spaceport | 0… | `/Maps/_DarkestHour/Assault/Sectors/spaceport*.yml` (+ `spaceport_p3.yml`) |

## Neighbors (10-tile tunnel mouths)

| Sector | Edges → neighbors |
| --- | --- |
| CoastDam | E Forest, N OilRig, S FieldVillage |
| OilRig | S CoastDam, N FieldVillage, W Forest |
| Forest | E MilitaryBase, W CoastDam, S FieldVillage, N FoothillsPko |
| FieldVillage | E Spaceport, N Forest, S OilRig, W CoastDam |
| DesertRls | W MilitaryBase, S Spaceport, E Mountains, N FoothillsPko |
| FoothillsPko | S MilitaryBase, E DesertRls, W Forest, N Mountains |
| Mountains | W Spaceport, S DesertRls, N FoothillsPko |
| MilitaryBase | S Spaceport, W Forest, E DesertRls, N FoothillsPko |
| Spaceport | W FieldVillage, N DesertRls, E Mountains, S MilitaryBase |

Markers: `DHSectorTunnelStub` / `DHSectorTunnelConnector` with MetaData `tunnel:<Sector>:<Neighbor>:<Edge>:10[:approach]`.

## Contents (short)

- **CoastDam** — water + dam crest (КП Dam), coastal outpost, LZ  
- **OilRig** — platform/tanker **ЗП-2**, under-plant −1, bridge +1, helideck +2  
- **Forest** — temperate woods, outpost КП, logging yard, abandoned mine −1/−2  
- **FieldVillage** — fields, village (КП Village), house roofs +1/+2  
- **DesertRls** — RLS post (КП Radar), live `DHCommsRelayRepublic`, mast pad, +1 deck  
- **FoothillsPko** — PKO battery (КП AntiOrbital), ammo bunker −1, observation +1  
- **Mountains** — paths, **ЗП-1** plateau, observation +1/+2, caves −1/−2  
- **MilitaryBase** — Republic hub, bunker −1, vault −2, towers +1  
- **Spaceport** — **ЗП-3** apron, fuel −1, mezzanine +1, tower +2, cupola +3  

## Map editor

Load a surface YAML under `Resources/Maps/_DarkestHour/Assault/Sectors/<Folder>/`, then `dhzload` other Z grids as for Military Base / Terminus. Keep tunnel corridors **10 tiles** wide. Prefer plain `savemap` for all Z (project prefs).
