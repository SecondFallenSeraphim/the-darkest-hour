# CMU / RMC mapping placeables (TDH-89 / TDH-104)

Geometry and map-editor placeables for colony / ship / ops maps. Clothing and weapons are out of scope.

## Newly wired in this pack

| Category | Entity IDs (search spawn menu) | Sprites |
| --- | --- | --- |
| Almayer / ship walls | `CMWallMetalAlmayer`, `CMWallMetalAlmayerWhite`, `CMWallReinforced`, `CMWallReinforcedAlmayer*`, `CMWallReinforcedHeavy*`, `RMCWallAlmayerDeco*` | `_RMC14/Structures/Walls/almayer_*.rsi`, `metal.rsi`, `rwall.rsi` |
| Colony / planet walls | `CMWallWood`, `CMWallStone`, `CMWallRock`, `CMWallHangar`, `CMWallBunker`, `CMWallJungle`, `CMWallForest`, `CMWallShuttle*`, `RMCWallContainment*`, `CMGrille` | wood/stone/cave/hangar/bunker/jungle/forest/shuttle/containment/grille |
| Prison / SPP / Strata | `RMCWallPrison*`, `RMCWallSPP*`, `RMCWallStrata*` | prison_*, spp_*, strata_* |
| Corsat / Kutjevo / Solaris / Shiva | `RMCWallCorsat*`, `RMCWallKutjevo*`, `CMWallSolaris*`, `RCMWallShiva*` | corsat_*, kutjevo_*, solaris_*, shiva_* |
| Remaining walls | `RMCWallRockForest*`, `RMCWallElevator*`, `RMCWallBoneResin`, `CMWallCult`, `RMCWallStrataIce*` | rock_forest*, elevator*, bone_resin, cult, strata_ice* |
| Windows | `CMWindowReinforcedAlmayer*`, `RMCWindowCorsat*`, `RMCWindowKutjevo*`, `CMWindowSolaris*`, `CMWindowShiva*` | almayer / corsat / kutjevo / solaris / shiva / ice |
| Handrails | `RMCBarricadeHandrail*`, `RMCBarricadeHandrailKutjevo`, `RMCBarricadeHybrisa`, `RMCBarricadeWireRail` | Barricades/`barricade.rsi` |
| CMU railings | `DHCMURailing*` | `_CMU14/.../midway/railing.rsi` |
| Personal door | `DHAirlockRMCPersonal` | `_RMC14/.../personal_door.rsi` |
| Mapping aliases | `DHMapping*` | thin parents of the above + fences/barricades/Z |

## Already present (no re-port)

- **Hybrisa city pack** under `Prototypes/_RMC14/`: walls, windows, tiles, fences (`CMFence`, `RMCFenceHybrisa*`, overgrown/SPP), furniture, props, signs, decals, lighting.
- **Fortifications** under `_DarkestHour/Fortifications/`: `DHSandbagBarricade`, `DHBarricadeMetal`, `DHBarricadePlasteel`, folding/upgrades, barbed wire, tents.
- **Carrier Almayer lookalikes**: `DHCarrierWall*`, `DHCarrierWindow`, `DHCarrier*` tiles.
- **RMC airlocks (reskinned)**: `DHAirlockRMCColony*`, Engineering, Security, Republic, CargoGlass — `Structures/Doors/rmc_airlocks.yml`.
- **CMU Z**: `DHZUniversalLadder*`, `DHZUniversalHatchDown`, `DHZUniversalManhole*` → `_CMU14/Structures/{ladders,hatches}.rsi`.
- **Midway-only** hull pieces remain under `Shuttles/Midway/` (use `DHCMURailing*` for general mapping).

## Gaps / not in this PR

- Full pack **tiles** (`Tiles/corsat`, `kutjevo`, expanded `shiva`) — walls/windows only here.
- Native RMC door entity tree (`CMAirlock` / RMC door components) — DH uses vanilla Door + RSI.
- Access/locked Empire–ONC airlock families from PR #76 (separate mapping-foundation PR).
- Pipe markers / atmos pipe overlays beyond vanilla + existing RMC props.
