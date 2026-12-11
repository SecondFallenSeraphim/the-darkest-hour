# Siege planet sectors (ops zone 3×3)

Playable sector maps for the multi-sector Siege planet. Every **surface** is chunk-aligned **256×256**.
Military Base sits at ops-cell center `(1,1)`. Tunnel/road graph is **sparse** (not every border).

Generators:

```bash
python3 Tools/_DarkestHour/planet_map/military_base_sector_build.py
python3 Tools/_DarkestHour/planet_map/spaceport_build.py
python3 Tools/_DarkestHour/planet_map/remaining_sectors_build.py
python3 Tools/_DarkestHour/planet_map/ops_zone_overview.py --out /tmp/ops-zone
```

## Locked ops grid (0…2)

```
(0,2) Mountains  | (1,2) FoothillsPko | (2,2) DesertRls
(0,1) Forest     | (1,1) MilitaryBase | (2,1) Spaceport
(0,0) OilRig     | (1,0) CoastDam     | (2,0) FieldVillage
```

## Z levels (canonical)

| Sector | Ops cell | Z count | Z indices | Notes |
| --- | --- | ---: | --- | --- |
| OilRig | (0,0) | 4 | −1…+2 | plant / deck / bridge / helideck |
| CoastDam | (1,0) | 2 | 0…+1 | shallows + shoreline; dam roof +1 |
| FieldVillage | (2,0) | 3 | 0…+2 | country roads; roofs always |
| Forest | (0,1) | 1+3 | 0…+1; −1/−2 | **no roads**; cabin/mine roofs +1; abandoned mine |
| MilitaryBase | (1,1) | 4 | −2…+1 | hub |
| Spaceport | (2,1) | 5 | −1…+3 | fuel … cupola |
| Mountains | (0,2) | 5 | −2…+2 | trails only; caves |
| FoothillsPko | (1,2) | 3 | −1…+1 | bunker / battery / deck |
| DesertRls | (2,2) | 2 | 0…+1 | RLS + deck |

## Sparse tunnel neighbors

| Sector | Edges → neighbors |
| --- | --- |
| OilRig | E CoastDam, N Forest |
| CoastDam | W OilRig, E FieldVillage, N MilitaryBase |
| FieldVillage | W CoastDam, N Spaceport |
| Forest | E MilitaryBase, N Mountains, S OilRig |
| MilitaryBase | S CoastDam, W Forest, E Spaceport, N FoothillsPko |
| Spaceport | W MilitaryBase, S FieldVillage, N DesertRls |
| DesertRls | W FoothillsPko, S Spaceport |
| FoothillsPko | S MilitaryBase, E DesertRls, W Mountains |
| Mountains | E FoothillsPko, S Forest |
