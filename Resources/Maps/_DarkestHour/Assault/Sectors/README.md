# Siege planet sectors (remaining)

Playable stubs / solid generators for the multi-sector Siege planet (author 2026-12-10).
Military Base and Spaceport ship on sibling PRs; this tree covers the other seven.

Generator:

```bash
python3 Tools/_DarkestHour/planet_map/remaining_sectors_build.py
python3 Tools/_DarkestHour/planet_map/remaining_sectors_build.py --only Mountains --preview /tmp/sectors
```

Shared helpers: `Tools/_DarkestHour/planet_map/sector_common.py`  
Prototypes: `Resources/Prototypes/_DarkestHour/Assault/Sectors/_shared.yml`, `remaining_sectors.yml`  
(`dhPlanetSector` + `gameMap` + station + warp/sector markers; **not** added to `DHAssaultMapPool` — sector graph wires load.)

## Map paths

| Sector id | Z | Path |
| --- | --- | --- |
| CoastDam | 0 | `/Maps/_DarkestHour/Assault/Sectors/CoastDam/coast_dam.yml` |
| OilRig | 0 | `/Maps/_DarkestHour/Assault/Sectors/OilRig/oil_rig.yml` |
| OilRig | +1 | `/Maps/_DarkestHour/Assault/Sectors/OilRig/oil_rig_p1.yml` |
| Forest | 0 | `/Maps/_DarkestHour/Assault/Sectors/Forest/forest.yml` |
| FieldVillage | 0 | `/Maps/_DarkestHour/Assault/Sectors/FieldVillage/field_village.yml` |
| DesertRls | 0 | `/Maps/_DarkestHour/Assault/Sectors/DesertRls/desert_rls.yml` |
| DesertRls | +1 | `/Maps/_DarkestHour/Assault/Sectors/DesertRls/desert_rls_p1.yml` |
| FoothillsPko | 0 | `/Maps/_DarkestHour/Assault/Sectors/FoothillsPko/foothills_pko.yml` |
| FoothillsPko | −1 | `/Maps/_DarkestHour/Assault/Sectors/FoothillsPko/foothills_pko_m1.yml` |
| Mountains | 0 | `/Maps/_DarkestHour/Assault/Sectors/Mountains/mountains.yml` |
| Mountains | −1 | `/Maps/_DarkestHour/Assault/Sectors/Mountains/mountains_m1.yml` |
| Mountains | +1 | `/Maps/_DarkestHour/Assault/Sectors/Mountains/mountains_p1.yml` |
| Mountains | +2 | `/Maps/_DarkestHour/Assault/Sectors/Mountains/mountains_p2.yml` |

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

Markers: `DHSectorTunnelStub` with MetaData `tunnel:<Sector>:<Neighbor>:<Edge>:10[:approach]`.

## Contents (short)

- **CoastDam** — water + dam crest (КП Dam), coastal outpost, LZ  
- **OilRig** — platform/tanker **ЗП-2**, shore terminal, bridge +1  
- **Forest** — temperate woods, outpost КП, logging yard  
- **FieldVillage** — fields, village (КП Village), simplified crash scar  
- **DesertRls** — RLS post (КП Radar), live `DHCommsRelayRepublic`, mast pre-deploy pad, +1 deck  
- **FoothillsPko** — PKO battery (КП AntiOrbital), mast pre-deploy pad, ammo bunker −1  
- **Mountains** — narrow paths, **ЗП-1** plateau, observation +1/+2, cave −1  

## Map editor

Load a surface YAML under `Resources/Maps/_DarkestHour/Assault/Sectors/<Folder>/`, then `dhzload` other Z grids as for Military Base / Terminus. Keep tunnel corridors **10 tiles** wide.
