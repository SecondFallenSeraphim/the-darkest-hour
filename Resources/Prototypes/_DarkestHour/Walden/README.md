# Walden sector plot (tabletop map)

CMU-style sector **tabletop / tactical plot** for the Walden theatre.

- Entity: `DHComputerWaldenSectorMapRepublic` / `Empire` / `ONC`
- UI: `DHWaldenSectorMapBoundUserInterface` — Naval Plot chrome, Pan / Draw / Write / Mark
- Shared canvas per `DHAssaultFaction` (publish / wipe)
- **Intel FOW / markers**: unsurveyed systems are fogged; scout officer Reveal awards command points; markers sync per side (contacts go stale)
- **No Overwatch**: no fighter list, helmet cams, or squad orders on this console

Systems and jump links live in `dhWaldenSector` prototype `DHWaldenSector` (VAL-1 transit + VAL-18 / VAL-7 / VAL-24).

Scout officer jobs (lobby PR): `DHCarrierScoutOfficer` / `DHGarrisonScoutOfficer` / `DHEKScoutOfficer`. Set `restrictIntelToJobs: true` on the component when those roles are live.
