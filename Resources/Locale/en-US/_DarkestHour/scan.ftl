## Scanning and camouflage (rework 2026-12-03)

## Camouflage field generator and EM jammer
dh-camo-field-fold-first = Fold the generator up first.
dh-camo-field-examine-on = The field is [color=#a8b88c]up[/color], power: {$power}.
dh-camo-field-examine-off = The field is off. Power: {$power}.
dh-camo-field-examine-breached = [color=#ff5fd2]The field has been broken by a scan — it hides nothing right now.[/color]
dh-jammer-examine-on = The jammer is [color=#b98cff]on[/color].
dh-jammer-examine-off = The jammer is off.
dh-camo-field-power-low = low
dh-camo-field-power-medium = medium
dh-camo-field-power-high = maximum
dh-camo-field-no-ground = There is nothing to set it on here.
dh-camo-field-deployed = {CAPITALIZE(THE($user))} sets up a camouflage field generator.
dh-jammer-deployed = {CAPITALIZE(THE($user))} sets up an EM jammer.
dh-camo-field-power-verb = Power: {$power}
dh-camo-field-power-set = Field power: {$power}.
dh-camo-field-on-verb = Switch on
dh-camo-field-off-verb = Switch off
dh-camo-field-fold-verb = Fold up
dh-camo-field-on = The air around the generator shimmers — the field is up.
dh-camo-field-off = The field fades.
dh-camo-field-no-battery = The battery is flat or missing.
dh-camo-field-depleted = The field generator beeps and dies: the battery is flat.
dh-jammer-on = The jammer hums.
dh-jammer-off = The jammer goes quiet.
dh-jammer-no-battery = The battery is flat or missing.
dh-jammer-depleted = The jammer goes quiet: the battery is flat.

## Pocket scanner
dh-pocket-scanner-on = The scanner clicks on.
dh-pocket-scanner-off = The scanner goes quiet.
dh-pocket-scanner-contact = ~{$distance} m
dh-pocket-scanner-anomaly = anomaly ~{$distance} m

## EW
dh-ew-radio-jammed = Nothing but static on the air.

## EW post
dh-ew-sender = Carrier EW
dh-ew-radar-sender = Radar
dh-scan-sender = EW: wide scan
dh-ew-status-radar = Radar is up: the post is online.
dh-ew-status-no-radar = Radar is down — the post is blind.
dh-ew-status-no-surface = No surface below to scan.
dh-ew-status-orbit = In orbit over "{$surface}": the whole surface is in view, but weaker.
dh-ew-status-orbit-arc = Orbit coverage: λ={$longitude}°, arc {$arc}°.
dh-ew-status-atmosphere = In the atmosphere of "{$surface}": scans are stronger and sharper, fields break twice as fast.
dh-ew-status-damaged = The bridge is damaged: twice the spread, power recovers slower.
dh-ew-orbit-out-of-arc = Point is outside the carrier's orbital coverage arc.
dh-ew-log-orbit-out-of-arc = Rejected: point outside the orbital arc.
dh-ew-mode-wide = wide scan
dh-ew-mode-sector = sector scan
dh-ew-mode-point = pinpoint scan
dh-ew-detected-wide = Enemy {$mode} of the whole surface detected.
dh-ew-detected-sector = Enemy {$mode} detected: area ({$x}, {$y}), {$direction} of the radar, ~{$distance} m.
dh-ew-direction-n = north
dh-ew-direction-ne = north-east
dh-ew-direction-e = east
dh-ew-direction-se = south-east
dh-ew-direction-s = south
dh-ew-direction-sw = south-west
dh-ew-direction-w = west
dh-ew-direction-nw = north-west
dh-ew-direction-here = right overhead
dh-ew-log-wide = Wide scan: {$report}
dh-ew-log-sector = Sector ({$x}, {$y}): {$report}
dh-ew-log-point = Pinpoint scan held on ({$x}, {$y}).
dh-ew-log-point-stop = Pinpoint scan released.
dh-ew-log-point-power = Pinpoint scan lost: out of power.
dh-ew-log-breached = Camouflage field at ({$x}, {$y}) broken!
dh-ew-breached-announce = Enemy camouflage field at ({$x}, {$y}) broken — scans see what is under it.
dh-ew-log-jam = Jamming ({$tier}) at ({$x}, {$y}) for {$seconds} s.
dh-ew-log-decoy = False signatures near ({$x}, {$y}).
dh-ew-tier-radio = Radio
dh-ew-tier-noise = Noise
dh-ew-tier-hard = Hard
dh-ew-log-designate = Target designated: mark {$code} at ({$x}, {$y}).
dh-ew-log-designate-no-data = No scan data near the point — cannot designate.
dh-ew-breach-progress = Breaking the field: {$percent}%
dh-ew-breach-done = The field is broken.
dh-ew-emitter-radar = EM: radar
dh-ew-emitter-field = EM: field generator
dh-ew-emitter-jammer = EM: jammer
dh-ew-emitter-scanner = EM: scanner
dh-ew-emitter-radio = Radio transmission

## Scan report
dh-scan-report-empty = no enemy positions found (camouflage is possible)
dh-scan-line = {$name}: ({$x}, {$y})
dh-scan-line-infantry = single infantry: {$count}
dh-scan-kind-anti-orbital = Anti-orbital battery bunker
dh-scan-kind-base = Republic base
dh-scan-kind-anti-air = Anti-aircraft gun
dh-scan-kind-infantry = Infantry concentration (~{$count})
dh-scan-kind-anomaly = Anomaly
dh-scan-kind-jamming = Jamming
dh-scan-kind-launch-aa = Anti-air launch
dh-scan-kind-launch-ao = Anti-orbital launch
dh-scan-kind-air = Air target: {$name}
dh-ew-being-scanned = A dry crackle in your headset: the area is being scanned.

## Tactical map
dh-tacmap-scan-sector = Enemy scan: {$mode}
dh-tacmap-jam-zone = Jamming ({$tier})
dh-tacmap-jam-bearing = DF: jam ({$tier})
dh-tacmap-bearing = ~{$distance} m

## Post window
dh-ew-ui-hint = Right-click the map to pick a point for scans and actions.
dh-ew-ui-power = Power
dh-ew-ui-power-value = {$power} / {$max} (+{$regen}/s)
dh-ew-ui-target = Point
dh-ew-ui-target-point = ({$x}, {$y})
dh-ew-ui-target-none = none
dh-ew-ui-active = Scanning
dh-ew-ui-support = Support
dh-ew-ui-wide = Wide scan ({$cost})
dh-ew-ui-sector = Sector scan ({$cost})
dh-ew-ui-point = Pinpoint scan ({$cost})
dh-ew-ui-point-move = Move the pinpoint scan
dh-ew-ui-point-stop = Release
dh-ew-ui-passive-on = Signals intercept: ON
dh-ew-ui-passive-off = Signals intercept: off
dh-ew-ui-designate = Designate ({$cost})
dh-ew-ui-jam-tier = Mode: {$tier} (cycle)
dh-ew-ui-jam = Jam ({$cost})
dh-ew-ui-decoy = False targets ({$cost})
dh-ew-ui-log = Log
dh-ew-ui-log-empty = No entries yet.
