# Military Base sector (Siege)

Republic home sector map for the planet multi-sector Siege update.

| File | Role |
| --- | --- |
| `military_base.yml` | Surface (Z0), `BecomesStation: MilitaryBase` |
| `military_base_m1.yml` | Bunker (Z−1) |
| `military_base_m2.yml` | Sample vault (Z−2) |
| `military_base_p1.yml` | Watchtowers (Z+1) |

Prototypes: `Resources/Prototypes/_DarkestHour/Assault/Sectors/military_base.yml`  
(`dhPlanetSector` id **MilitaryBase**, station **DHStationMilitaryBase**, gameMap **DHMilitaryBase**, marker **DHSectorMilitaryBase**).

Generator (re-run after layout edits):

```bash
python3 Tools/_DarkestHour/planet_map/military_base_sector_build.py
python3 Tools/_DarkestHour/planet_map/military_base_sector_build.py --preview /tmp/military_base.png
```

Optional post-pass after a manual savemap:

```bash
python3 Tools/_DarkestHour/planet_map/prepare.py Resources/Maps/_DarkestHour/Assault/Sectors/MilitaryBase/military_base.yml --check
```

## Open in the map editor

1. Build and run the client with mapping tools, e.g. `./runclient-Tools.sh` (or the IDE `Content.Client` Tools configuration).
2. Connect to a local server started with mapping / host tools enabled.
3. In the console:
   - Surface: `mapping` then load  
     `/Maps/_DarkestHour/Assault/Sectors/MilitaryBase/military_base.yml`  
     (or `loadmap` / Mapping UI → Open Map — same path under `Resources`).
   - Other Z levels are **grids**, not full maps. With the surface loaded and Z tools available:
     - `dhzload -1 /Maps/_DarkestHour/Assault/Sectors/MilitaryBase/military_base_m1.yml`
     - `dhzload -2 /Maps/_DarkestHour/Assault/Sectors/MilitaryBase/military_base_m2.yml`
     - `dhzload 1 /Maps/_DarkestHour/Assault/Sectors/MilitaryBase/military_base_p1.yml`
   - Move between levels: `dhztp <level>`; save surface with `savemap`, other levels with `dhzsave <folder>`.
4. Tunnel mouths are `DHSectorTunnelStub` (10 tiles wide) on N/E/S/W edges. Keep the corridor width when editing.
5. To playtest without the editor: start preset **Siege** / **DHAssault** and pick map **Military Base** (`DHMilitaryBase`) from the Assault map pool.

## Contents (stub-to-solid)

- Full garrison compound (hangars, cargo, power, HQ, arsenal, blockhouse) + northern barracks/hospital yard  
- Approach asphalt roads to all four edges  
- Four 10-tile tunnel connector stubs → `Spaceport`, `Forest`, `DesertRls`, `FoothillsPko`  
- Job spawn points, latejoin, LZ pads, sector flagpole, warp point  
- Diesel power block on-site (no NPP dependency for base lights)
