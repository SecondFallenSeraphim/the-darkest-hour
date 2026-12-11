dh-vehicle-entering = You climb into {THE($vehicle)}...
dh-vehicle-runover = {CAPITALIZE(THE($vehicle))} runs you over!
dh-vehicle-station-sit = Sit down in the seat at this station first.
dh-vehicle-station-occupied = Someone is already at this station.
dh-vehicle-station-taken = You take over the { $station }. Use it again or get up from the seat to let go.
dh-vehicle-missile-sight = Missile sight active: camera zoomed out with a targeting reticle. The rocket is fire-and-forget.
dh-vehicle-ammo-no-gun = This vehicle has no gun that takes this ammunition.
dh-vehicle-ammo-full = { CAPITALIZE($gun) } is fully loaded.
dh-vehicle-ammo-loaded = Loaded { $count } into the { $gun }.
dh-vehicle-ammo-examine = { CAPITALIZE($gun) }: [color=yellow]{ $count }[/color] / { $capacity }.

dh-vehicle-examine-integrity = Hull integrity: [color={ $color }]{ $percent }%[/color].
dh-vehicle-examine-fuel = Fuel: [color=yellow]{ $fuel }/{ $max }[/color].
dh-vehicle-verb-refuel = Refuel from nearby tank
dh-vehicle-refuel-full = Fuel tanks are full.
dh-vehicle-refueled = Poured in { $amount } units of fuel.
dh-vehicle-refuel-no-tank = No fuel tank nearby — park a welding fuel tank, fuel can, or supply truck next to the vehicle.
dh-vehicle-engine-no-fuel = No fuel — the engine won't start.
dh-vehicle-no-fuel = Out of fuel! The engine stalls.
dh-vehicle-low-fuel = Fuel is low — refuel soon.
dh-vehicle-fuel-leak = Fuel tank ruptured! Fuel is spilling and catching fire!

dh-tow-hitch-verb = Hitch to the truck
dh-tow-unhitch-verb = Unhitch from the truck
dh-tow-hitched = {CAPITALIZE($gun)} is hitched to {$vehicle}.
dh-tow-unhitched = {CAPITALIZE($gun)} is unhitched.

# Hardpoints (DHVehicleServerSystem.Hardpoints)
dh-hardpoint-wrong-vehicle = This module does not fit this vehicle.
dh-hardpoint-slot-taken = That mount is already taken — remove the old module with a wrench first.
dh-hardpoint-installed = You install {THE($module)}.
dh-hardpoint-removed = You remove {THE($module)}.
dh-hardpoint-intact = The module is intact.
dh-hardpoint-broken = {CAPITALIZE(THE($module))} is knocked out!
dh-hardpoint-verb-remove = Remove: { $module }
dh-hardpoint-verb-repair = Repair: { $module } ({ $percent }%)
dh-hardpoint-examine-header = [bold]Modules:[/bold]
dh-hardpoint-examine-empty = { $slot }: [color=gray]empty[/color]
dh-hardpoint-examine-module = { $slot }: { $module } — [color={ $color }]{ $percent }%[/color]
dh-hardpoint-examine-integrity = Integrity: [color={ $color }]{ $percent }%[/color]. Weld it to repair.
dh-hardpoint-slot-primary = main gun
dh-hardpoint-slot-secondary = secondary gun
dh-hardpoint-slot-support = support
dh-hardpoint-slot-armor = armour
dh-hardpoint-slot-wheels = wheels / tracks
dh-hardpoint-slot-port-left = left port
dh-hardpoint-slot-port-right = right port

## EW suite (LWR + auto-smoke)
dh-vehicle-ew-lwr-atgm = ATGM launch in sector!
dh-vehicle-ew-auto-smoke = Auto-smoke discharged.

# Crew (DHVehicleServerSystem.Crew)
dh-vehicle-locked = The hatches are locked from inside.
dh-vehicle-verb-lock = Lock the hatches
dh-vehicle-verb-unlock = Unlock the hatches
dh-vehicle-locked-now = You lock the hatches. Nobody gets in from outside.
dh-vehicle-unlocked-now = You unlock the hatches.
dh-vehicle-periscope-look = You look through the periscope. Step away to stop.
dh-vehicle-key-required = You need this vehicle's key to start it.

## RMC/CMU interiors, engine, seats, delivery
dh-vehicle-engine-hint = The engine is off — start it with the ENGINE button.
dh-vehicle-engine-on = You start the engine.
dh-vehicle-engine-off = You stop the engine. The vehicle is off the radar.
dh-vehicle-full = There are no free seats in { $vehicle }.
dh-vehicle-delivery-sender = Motor pool
dh-vehicle-delivery-arrived = { CAPITALIZE($vehicle) } has been driven to the base garage.
dh-vehicle-delivery-lift = { CAPITALIZE($vehicle) } is in the hold of the light vehicle elevator.

## Boats
dh-boat-no-shore = Deep water all around — bring the boat to the shore or shallows first.
dh-boat-washed-ashore = You are washed ashore, choking on water!
dh-boat-drowned = The boat goes under, and the shore is too far…
dh-boat-verb-fold = Fold up the boat
dh-boat-fold-occupied = Someone is sitting in the boat.
dh-boat-no-water = There is no water nearby big enough for the boat.
