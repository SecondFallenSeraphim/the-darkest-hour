## Тяжёлые орудия «Осады»: корабельная артиллерия, ПКО, ПВО

dh-warhead-high-explosive = high-explosive
dh-warhead-armor-piercing = armour-piercing
dh-warhead-incendiary = incendiary
dh-warhead-cluster = cluster

dh-heavy-gun-wrong-caliber = This breech takes {$caliber} mm shells.
dh-heavy-gun-already-loaded = The breech is already loaded.
dh-heavy-gun-examine-assembled = [color=green]The gun is assembled:[/color] the barrel is in place.
dh-heavy-gun-examine-not-assembled = [color=red]The gun is not assembled:[/color] set a barrel of the same calibre on the tile in front of the breech, facing the same way.
dh-heavy-gun-examine-loaded = Loaded with a [color=yellow]{$warhead}[/color] shell.
dh-heavy-gun-examine-empty = The breech is empty.
dh-heavy-gun-examine-reloading = Reloading: {$seconds} s.

dh-heavy-gun-status-not-assembled = not assembled
dh-heavy-gun-status-reloading = reloading, {$seconds} s
dh-heavy-gun-status-empty = no shell
dh-heavy-gun-status-ready = ready, {$warhead}

dh-heavy-gun-need-seat = Sit down at the computer to lay the guns.
dh-heavy-gun-bad-target = The target is out of reach.
dh-heavy-gun-fired = Salvo: {$count} {$count ->
    [one] gun
   *[other] guns
} fired.
dh-heavy-gun-nothing-fired = No selected gun is ready to fire.
dh-heavy-gun-report-intercepted = Shell intercepted by enemy air defence.
dh-heavy-gun-report-impact = Shell landed at {$x}, {$y}.
dh-heavy-gun-report-miss = Miss: the shell went past the ship.
dh-heavy-gun-report-hit = Hit on the ship!
dh-heavy-gun-report-hit-burn = Hit on the ship! Shield overload burned an emitter.
dh-heavy-gun-report-shielded = Shell absorbed by the ship's energy shield.
dh-heavy-gun-report-shielded-burn = Shell absorbed by the shield — emitter burned under overload.
dh-heavy-gun-no-targets = No ships in orbit within reach.
dh-heavy-gun-targets-found = Ships in orbit within reach: {$count}.
dh-heavy-gun-not-on-surface = The computer is not on the surface of a world: anti-orbital guns fire only from the ground.
dh-heavy-gun-no-bodies = No world with known surface coordinates within {$range} below.
dh-heavy-gun-bodies-found = Choose the world and the coordinates on its surface.
dh-heavy-gun-bodies-orbit = Orbit λ={$longitude}°, coverage arc {$arc}°. The aim point must lie in that arc.
dh-heavy-gun-not-in-orbit = The ship is not in orbit of a world: naval artillery fires only from orbit.
dh-heavy-gun-orbit-out-of-arc = Target is outside the carrier's orbital coverage arc. Change longitude with a maneuver.

dh-heavy-gun-ui-title = Fire control
dh-heavy-gun-ui-guns = Gun
dh-heavy-gun-ui-target = Target
dh-heavy-gun-ui-defenses = Air defence of this hull
dh-heavy-gun-ui-fire = SALVO
dh-heavy-gun-ui-seated = The gunner is seated.
dh-heavy-gun-ui-not-seated = Sit down at the computer to fire.
dh-heavy-gun-ui-gun = {$name} ({$caliber} mm): {$status}
dh-heavy-gun-ui-no-guns = No gun linked: every gun has its own computer, set it next to the breech (within 5 m).
dh-heavy-gun-ui-target-entry = {$name} — {$altitude} m above the surface
dh-heavy-gun-ui-body-entry = {$name} ({$altitude} m below)
dh-heavy-gun-ui-zone = Surface coordinates in metres from the landing zone centre, within ±{$zone}.
dh-heavy-gun-ui-defense = {$name}: {$ammo}/{$max}
dh-heavy-gun-ui-no-defenses = None.

dh-interceptor-wrong-ammo = This ammunition does not fit.
dh-interceptor-full = It is fully loaded.
dh-interceptor-examine = Ammunition: [color=yellow]{$ammo}/{$max}[/color].

dh-assault-carrier-damaged = The carrier has been hit by anti-orbital fire! Hull integrity: {$hull}%.

## Mortar and laser target designator
dh-warhead-flare = illumination
dh-heavy-gun-ui-marks = Laser marks
dh-heavy-gun-ui-no-marks = No laser marks on the surfaces in range.
dh-heavy-gun-ui-mark = Mark {$code}: {$body} ({$x}, {$y})
dh-laser-underground = There is no sky to lase from down here.
dh-laser-no-line = No line of sight, or farther than {$range} m.
dh-laser-lasing = You hold the laser on the target...
dh-laser-marked = Mark {$code} set at ({$x}, {$y}).
dh-laser-sender = Laser designator ({$name})
dh-laser-announce = Target marked: mark {$code} at ({$x}, {$y}).
dh-laser-lost = The laser slipped off target — mark {$code} is gone.
dh-laser-blocked = The target is obscured (smoke or cover) — mark {$code} is gone.
dh-mortar-no-ground = There is no ground here to set up a mortar.
dh-mortar-deployed = {CAPITALIZE(THE($user))} sets up the mortar.
dh-mortar-fold-verb = Fold the mortar
dh-mortar-out-of-range = Out of range: from {$min} to {$max} m.
dh-mortar-aimed = The mortar is laid on ({$x}, {$y}).
dh-mortar-underground = The mortar can't fire underground.
dh-mortar-status-not-aimed = Not laid on a target.
dh-mortar-status-reloading = The tube is still hot.
dh-mortar-status-ready = Ready: drop a shell down the tube.
dh-mortar-examine-aimed = It is laid on [color=yellow]({$x}, {$y})[/color].
dh-mortar-examine-not-aimed = It is not laid on a target.
dh-mortar-ui-title = M402 mortar
dh-mortar-ui-position = Mortar position: ({$x}, {$y})
dh-mortar-ui-aimed = Laid on ({$x}, {$y}), {$distance} m.
dh-mortar-ui-not-aimed = Not laid on a target.
dh-mortar-ui-range = Range: {$min}-{$max} m.
dh-mortar-ui-coordinates = Target coordinates
dh-mortar-ui-aim = Lay the mortar
dh-mortar-ui-marks = Laser marks in range
dh-mortar-ui-mark = Mark {$code}: ({$x}, {$y}), {$distance} m
dh-mortar-ui-no-marks = No laser marks nearby.
dh-mortar-same-sector-only = Mortars only fire in their own sector — use a field gun for adjacent sectors.

## Infantry guns
dh-field-gun-wrong-caliber = This gun takes {$caliber} mm shells.
dh-field-gun-already-loaded = The gun is already loaded.
dh-field-gun-recoiling = The breech is still open after the last shot.
dh-field-gun-examine-loaded = Loaded: [color=yellow]{$shell}[/color].
dh-field-gun-examine-empty = It is not loaded.
dh-field-gun-examine-aim = Laid at {$azimuth}° traverse, {$elevation}° elevation.
dh-field-gun-status-not-deployed = Not wrenched down: the gun can't fire on the move.
dh-field-gun-status-underground = The gun can't fire underground.
dh-field-gun-status-empty = Not loaded.
dh-field-gun-status-too-high = This shell can't be fired above {$max}°.
dh-field-gun-status-ready = Ready to fire.
dh-field-gun-ui-title = Infantry gun — gunner's seat
dh-field-gun-ui-empty = Breech: empty.
dh-field-gun-ui-loaded = Breech: {$shell}.
dh-field-gun-ui-aim = Laying
dh-field-gun-ui-azimuth = Traverse, °
dh-field-gun-ui-elevation = Elevation, °
dh-field-gun-ui-limits = Now {$current}° / {$elevation}°. Traverse ±{$traverse}° of the carriage, elevation {$min}–{$max}°; up to {$direct}° — point-blank.
dh-field-gun-ui-set = Lay the gun
dh-field-gun-ui-mode-direct = Point-blank fire: the shell flies straight and hits the first thing in its way.
dh-field-gun-ui-mode-indirect = Indirect fire: the shell arcs over obstacles and lands at the computed range.
dh-field-gun-ui-mode-direct-sector = Point-blank into adjacent sector: shell map-hops through the tunnel link.
dh-field-gun-ui-mode-indirect-sector = Indirect into adjacent sector: timed strike on the neighbor map (ImpactPoint).
dh-field-gun-ui-sector = Target sector
dh-field-gun-ui-sector-local = This sector
dh-field-gun-ui-mark-sector = Mark {$code} ({$sector}): {$distance} m, traverse {$azimuth}°
dh-field-gun-sector-not-adjacent = {$sector} is not adjacent — field guns only reach neighboring sectors.
dh-field-gun-sector-no-graph = No sector graph loaded — fire stays on this map.
dh-field-gun-sector-map-missing = Adjacent sector {$sector} has no map yet.
dh-field-gun-sector-no-canister = Canister shot can't be fired into another sector.
dh-field-gun-ui-range = Computed range for the loaded shell: {$range} m.
dh-field-gun-ui-range-unknown = Load a shell to see its range.
dh-field-gun-ui-fire = FIRE
dh-field-gun-ui-table = Range table, m
dh-field-gun-ui-table-shell = Shell
dh-field-gun-ui-marks = Laser marks
dh-field-gun-ui-mark = Mark {$code}: {$distance} m, traverse {$azimuth}°
dh-field-gun-ui-mark-low = Flat {$elevation}°
dh-field-gun-ui-mark-high = Lob {$elevation}°
dh-field-gun-ui-no-marks = No laser marks in range.

## Radars
dh-radar-broken = The radar screen goes dark: the anti-air is blind!
dh-radar-repaired = The radar comes back to life.
dh-radar-examine-active = The antenna turns steadily: the radar is [color=green]working[/color].
dh-radar-examine-broken = The radar is [color=red]silent[/color]. A welder could bring it back.
dh-radar-sender = Radar post
dh-radar-incoming-dropship = Enemy dropship ({$ship}) inbound to {$zone}!

dh-heavy-gun-site-lost = The anti-orbital battery is lost: the guns are silent until the site is retaken.

## Infantry field guns: rework (2026-12-03)
dh-warhead-smoke = smoke
dh-warhead-shaped = HEAT
dh-field-gun-status-ready-unanchored = Ready, but not wrenched down: the gun will roll back and spread will be wider.
dh-field-gun-status-barrel-broken = The barrel is wrecked: weld it before firing.
dh-field-gun-part-sight = sight
dh-field-gun-part-wheel = wheel
dh-field-gun-part-barrel = barrel
dh-field-gun-part-broken = {CAPITALIZE(THE($gun))}: the {$part} is knocked out!
dh-field-gun-part-repaired = The {$part} is repaired.
dh-field-gun-repair-nothing = Nothing on the gun needs welding.
dh-field-gun-examine-intact = All parts are intact.
dh-field-gun-examine-faults = Damaged: [color=red]{$parts}[/color]. A welder will fix them.
dh-field-gun-ricochet = Ricochet!
dh-field-gun-crate-empty = There are no such shells in the crates nearby.
dh-field-gun-ui-crate = Shell crate nearby
dh-field-gun-ui-crate-load = Load: {$shell} ({$count})
dh-field-gun-ui-crate-none = No crate with shells of this calibre next to the gun.
dh-field-gun-ui-faults = Damage
dh-field-gun-ui-no-faults = None.
dh-field-gun-ui-map = Computer map
dh-field-gun-ui-map-hint = Right-click a point on the map: the computer lays the gun on it for the loaded shell.
dh-field-gun-ui-map-outside = The point is outside the traverse sector ({$azimuth}°): turn the carriage.
dh-field-gun-ui-map-load = Load a shell: range depends on it. Only the traverse is set.
dh-field-gun-ui-map-range = {$distance} m — out of range (up to {$max} m).
dh-field-gun-ui-map-solution = {$distance} m: traverse {$azimuth}°, elevation {$elevation}°.

## System-map shell overlay (siege carrier)
cmd-dhmapshell-desc = Spawns a predicted shell + trajectory on the system / jump / cruise map (test fire; no damage).
cmd-dhmapshell-help = Usage: dhmapshell [seconds] (default 20, max 600). Requires an active Siege campaign orbit.
cmd-dhmapshell-done = System-map shell #{$id} in flight for {$seconds}s ({$system}). Open rift nav or cruise map to see the trail.
cmd-dhmapshell-no-campaign = No active Siege campaign orbit to aim from.
cmd-dhmapshell-no-system = Campaign star system prototype is missing.
cmd-dhmapshell-no-body = Campaign has no celestial body to aim at.
