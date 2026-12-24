## «Штурм» — базовый режим: имперский десант штурмует военную базу Республики на REP-27-7

dh-assault-title = Siege
dh-assault-description = An Imperial landing carrier jumps in from a neighbouring system to storm a Republican garrison base on REP-27-7 and carry off an experimental sample. The garrison has a few minutes to dig in.

dh-planet-sector-terminus = Terminus

dh-assault-carrier-name = IC-3 Sovereign
dh-celestial-rep27-7 = REP-27-7
dh-celestial-rep27-7-desc = A hot desert world of the REP-27 system with thin but breathable air. The Republican Army Corps keeps Terminus Military Base here, its anti-orbital guns dug into a mountain massif.
location-dh-experimental-sample = experimental sample
id-card-access-level-dh-republic-command = Republican Garrison Command

dh-assault-sender-republic = Republican Army Corps
dh-assault-sender-empire = Imperial Fleet Command
dh-assault-sender-expedition = Colonial Expeditionary Corps
dh-assault-outcome-sender = Battle report

## Брифинги

dh-assault-briefing-republic = You are the garrison of the United Republic.
    Objective: do not give up the experimental sample. The Imperial carrier will tear a rift in about {$minutes} min — dig in and man the anti-air positions.
    A Republic Navy squadron will arrive in about {$relief} min — hold out until it gets here.
    More about the war and the sides is in the guidebook, "Lore" section.
dh-assault-briefing-empire = You are the Imperial Marines aboard the landing carrier IC-3 Sovereign.
    Objective: land, take the Republic base and bring the experimental sample aboard. The rift opens in about {$minutes} min.
    A Republic Navy squadron will arrive in about {$relief} min — we must be gone by then. Guard the carrier: it is your only way home.
    More about the war and the sides is in the guidebook, "Lore" section.
dh-assault-reinforced = You return to the battle with the next wave of reinforcements. Reinforcements left for your side: {$tickets}.
dh-assault-next-wave = You have fallen. The next wave of reinforcements arrives in {$minutes} min {$seconds} s ({$tickets} left for your side).
dh-assault-no-reinforcements = You have fallen. Your side has no more reinforcements.
dh-assault-ghost-ready = Ready
dh-assault-ghost-ready-on = Ready ✓
dh-assault-ghost-wave-timer = Next wave: {$minutes}:{$seconds} ({$tickets} left)
dh-assault-wave-arrived = Reinforcements have arrived: {$count} {$count ->
    [one] soldier
   *[other] soldiers
}. Reinforcements left: {$tickets}.

## Ход боя

dh-assault-prep-over-empire = The rift generator is ready. Jump into the REP-27 system with the rift navigation computer and descend on REP-27-7 with the landing computer.
dh-assault-prep-over-republic = Sensors report a rift signature building up in the neighbouring system. The Imperial carrier may arrive at any moment. All positions, combat readiness!
dh-assault-carrier-arrived = ALERT! An Imperial landing carrier has entered the REP-27 system. Expect a landing assault on Terminus Military Base. All personnel to combat positions!
dh-assault-carrier-arrived-empire = The carrier is in the REP-27 system. Descend on REP-27-7 and take the experimental sample.
dh-assault-garrison-destroyed = The garrison of Terminus Military Base has been wiped out. Secure the experimental sample and bring it aboard, then leave the system.
dh-assault-carrier-falling = HULL BREACH! The carrier is losing altitude and going down! Brace for impact!
dh-assault-carrier-hit = The Imperial carrier has been hit and is going down near the base!
dh-assault-carrier-atmosphere-timeout = ATMOSPHERE LIMIT! Six minutes of hover exceeded — structural failure, going down!
dh-assault-crashed = The carrier has crashed on REP-27-7. Survive and hold out — the Republic will hunt you down.
dh-assault-search-operation = The Imperial carrier has been shot down! Start a search operation: find and eliminate the survivors at the crash site.

## Итоги

dh-assault-outcome-imperial-major = Major Imperial victory: the experimental sample has been carried off and the garrison of Terminus Military Base is destroyed.
dh-assault-outcome-imperial-minor = Minor Imperial victory: the Empire has achieved part of its goals.
dh-assault-outcome-republic-minor = Minor Republican victory: the landing has been repelled, the Empire has retreated without the sample.
dh-assault-outcome-republic-major = Major Republican victory: the Imperial carrier has been shot down and has crashed on REP-27-7.
dh-assault-outcome-none = The battle for Terminus Military Base ended without a result.
dh-assault-end-sample-taken = The experimental sample was carried off by the Empire.
dh-assault-end-sample-kept = The experimental sample remained on REP-27-7.
dh-assault-end-sample-stolen = The experimental sample was stolen by the LA-V PMC — neither side got it.
dh-assault-sample-stolen = The experimental sample has left the planet aboard an LA-V PMC shuttle. The corporation took what both sides were fighting for.
dh-assault-end-tickets = Reinforcements left: Republic {$republic}, Empire {$empire}.

## Отделы и должности

dh-department-republic-garrison = Republican Garrison
dh-department-republic-garrison-description = The garrison of Terminus Military Base on REP-27-7: hold the base and the experimental sample, shoot down the Imperial carrier.
dh-department-imperial-carrier = Carrier Crew
dh-department-imperial-carrier-description = The crew of the Imperial landing carrier IC-3 Sovereign: fly it, support the landing with fire, keep the ship alive.
dh-department-imperial-marines = Imperial Marines
dh-department-imperial-marines-description = The landing force of the Imperial Marine Corps: storm Terminus Military Base and carry off the experimental sample.

dh-job-garrison-supervisors = the base commander
dh-job-empire-supervisors = the carrier captain and the landing commander

dh-job-garrison-commander-name = Base Commander
dh-job-garrison-commander-desc = Command Terminus Military Base: organise the defence, keep the experimental sample, decide where the anti-air fire goes.
dh-job-garrison-officer-name = Garrison Officer
dh-job-garrison-officer-desc = Lead a section of the garrison under the base commander. Has access to the sample vault.
dh-job-garrison-rifleman-name = Garrison Rifleman
dh-job-garrison-rifleman-desc = The backbone of the defence of Terminus Military Base.
dh-job-garrison-machinegunner-name = Garrison Machinegunner
dh-job-garrison-machinegunner-desc = Hold the approaches to the base with a machine gun.
dh-job-garrison-sniper-name = Garrison Sniper
dh-job-garrison-sniper-desc = Pick off the landing force at long range.
dh-job-garrison-flamer-name = Garrison Flamethrower
dh-job-garrison-flamer-desc = Burn out the attackers in close quarters.
dh-job-garrison-aa-gunner-name = Garrison Anti-Air Gunner
dh-job-garrison-aa-gunner-desc = Run base air defence: flak, MANPADS, air spotting and the air alert. Mark enemy aircraft and bring down the Imperial carrier.
dh-job-garrison-medic-name = Garrison Medic
dh-job-garrison-medic-desc = Keep the defenders on their feet.
dh-job-garrison-sapper-name = Garrison Sapper
dh-job-garrison-sapper-desc = Fortify the base, dig in and repair what the enemy breaks.

dh-job-carrier-captain-name = Carrier Captain
dh-job-carrier-captain-desc = Command the IC-3 Sovereign: the jump, the descent and the retreat. Without the carrier nobody goes home.
dh-job-carrier-pilot-name = Carrier Pilot
dh-job-carrier-pilot-desc = Fly the carrier: the rift jump into the REP-27 system, the descent and the escape.
dh-job-carrier-artillerist-name = Carrier Artillerist
dh-job-carrier-artillerist-desc = Support the landing with the guns of the carrier.
dh-job-carrier-technician-name = Carrier Technician
dh-job-carrier-technician-desc = Keep the carrier flying: repair hull damage, the rift gear and the engines.
dh-job-marine-commander-name = Landing Commander
dh-job-marine-commander-desc = Lead the Imperial Marines in the assault on Terminus Military Base.
dh-job-marine-weapons-specialist-name = Marine Weapons Specialist
dh-job-marine-weapons-specialist-desc = Heavy weapons of the landing force; choose your kit before the jump.
dh-job-marine-field-medic-name = Marine Field Medic
dh-job-marine-field-medic-desc = Keep the marines fighting; choose your kit before the jump.
dh-job-marine-machinegunner-name = Marine Machinegunner
dh-job-marine-machinegunner-desc = Suppress the defenders; choose your kit before the jump.
dh-job-marine-rifleman-name = Marine Rifleman
dh-job-marine-rifleman-desc = The backbone of the Imperial landing force; choose your kit before the jump.
dh-job-marine-squad-leader-name = Squad Leader
dh-job-marine-squad-leader-desc = Leads one of the three landing squads: Tau, Epsilon or Omega. Marks targets, calls fire and keeps the squad together.
dh-job-garrison-artillery-officer-name = Artillery Officer
dh-job-garrison-artillery-officer-desc = Run the garrison's fire support: mortars, infantry guns and the anti-orbital battery. Spot targets and call the fire.
dh-job-garrison-mortar-commander-name = Mortar Section Leader
dh-job-garrison-mortar-commander-desc = Lead the mortar section: pick firing positions, mark targets with the laser designator and keep the crews supplied.
dh-job-garrison-mortar-operator-name = Mortar Operator
dh-job-garrison-mortar-operator-desc = Set up the mortar, lay it on the marks and keep the shells coming.
dh-job-garrison-field-artillerist-name = Gun Crewman
dh-job-garrison-field-artillerist-desc = Crew the 90 mm infantry gun: wrench it into position, lay it and load it.
dh-job-garrison-tank-commander-name = Tank Commander
dh-job-garrison-tank-commander-desc = Command the garrison tank: pick targets, work the coaxial gun and the smoke, keep the crew alive.
dh-job-garrison-tank-crew-name = Tank Crewman
dh-job-garrison-tank-crew-desc = Drive the tank or lay its main gun; patch the hull with a welder between fights.
dh-job-garrison-apc-commander-name = APC Commander
dh-job-garrison-apc-commander-desc = Command the garrison APC: carry the squads where they are needed and cover them with the autocannon.
dh-job-garrison-apc-crew-name = APC Crewman
dh-job-garrison-apc-crew-desc = Drive the APC or work its guns; patch the hull with a welder between fights.
dh-job-carrier-operation-commander-name = Operation Commander
dh-job-carrier-operation-commander-desc = You run the whole operation from the carrier: set the plan, direct the landing force, the crews and the fire support.
dh-job-carrier-support-officer-name = Fire Support Officer
dh-job-carrier-support-officer-desc = Coordinate the supporting arms: ship artillery, mortars, guns and vehicle drops.
dh-job-carrier-ew-officer-name = EW Officer
dh-job-carrier-ew-officer-desc = Run the carrier's electronic reconnaissance post: scan the surface, break enemy camouflage fields, designate targets for the orbital strike and the attack craft, jam and deceive the enemy.
dh-job-ew-officer-supervisors = the operation commander
dh-job-garrison-radio-technician-name = Radio Technician
dh-job-garrison-radio-technician-desc = Man the signals post by the base radar: track enemy scans, intercept their radio, jam it and lay false targets.
dh-job-marine-mortar-commander-name = Mortar Section Leader
dh-job-marine-mortar-commander-desc = Lead the mortar section: pick firing positions, mark targets with the laser designator and keep the crews supplied.
dh-job-marine-mortar-operator-name = Mortar Operator
dh-job-marine-mortar-operator-desc = Set up the mortar, lay it on the marks and keep the shells coming.
dh-job-marine-field-artillerist-name = Gun Crewman
dh-job-marine-field-artillerist-desc = Crew the 75 mm infantry gun: get it down to the surface, wrench it into position, lay it and load it.
dh-job-marine-tank-commander-name = Tank Commander
dh-job-marine-tank-commander-desc = Command the Marine tank: get it dropped, pick targets, work the coaxial gun and the smoke, keep the crew alive.
dh-job-marine-tank-crew-name = Tank Crewman
dh-job-marine-tank-crew-desc = Drive the tank or lay its main gun; patch the hull with a welder between fights.
dh-job-marine-apc-commander-name = APC Commander
dh-job-marine-apc-commander-desc = Command the Marine APC: get it dropped, carry the squads where they are needed and cover them with the autocannon.
dh-job-marine-apc-crew-name = APC Crewman
dh-job-marine-apc-crew-desc = Drive the APC or work its guns; patch the hull with a welder between fights.

## Команды

cmd-dhcarrierdamage-desc = Damages the Imperial carrier of the Siege round (anti-air hit). At zero hull it goes down on the planet.
cmd-dhcarrierdamage-help = Usage: dhcarrierdamage <amount> (the carrier has 100 hull)
cmd-dhcarrierdamage-done = The carrier took {$amount} damage.
cmd-dhcarrierdamage-no-carrier = No active Siege round with a carrier that can still be hit.

## Укрепления: мешки с песком и палатки

dh-stack-sandbags-empty = empty sandbags
dh-stack-sandbags-full = sandbags
dh-sandbags-not-enough = You need at least {$count} sandbags for a barricade.
dh-sandbags-blocked = There is no room for a barricade in front of you.
dh-sandbags-built = You stack the sandbags into a barricade.
dh-sandbags-need-ground = Stand on bare ground to fill the bags.
dh-sandbags-filled = You fill {$count} {$count ->
    [one] sandbag
   *[other] sandbags
}.
dh-tent-no-room = There is no room for the tent in front of you.
dh-tent-deployed = You pitch the tent.
dh-tent-fold-verb = Fold the tent

## Bunker and levels
dh-bunker-name = Terminus Bunker
dh-ladder-blocked = The passage is blocked.
dh-ladder-start-down = {CAPITALIZE(THE($user))} starts climbing down.
dh-ladder-start-up = {CAPITALIZE(THE($user))} starts climbing up.
dh-ladder-arrived-down = {CAPITALIZE(THE($user))} climbs down the ladder.
dh-ladder-arrived-up = {CAPITALIZE(THE($user))} climbs up out of the hatch.
dh-ladder-somewhere = somewhere
dh-ladder-examine-down = It leads down to [color=yellow]{$where}[/color].
dh-ladder-examine-up = It leads up to [color=yellow]{$where}[/color].
dh-lift-verb-call = Call the lift
dh-lift-broken = The lift does not respond.
dh-lift-busy = The lift is already moving.
dh-lift-departing = The lift departs in {$seconds} s! Clear the platform or ride along.
dh-lift-arriving = The lift is coming in {$seconds} s! Clear the platform.

## Dropships and landing zones
dh-dropship-name-alpha = Dropship Alpha
dh-dropship-name-bravo = Dropship Bravo
dh-lz-name = LZ-{$number}
dh-lz-temporary-name = Field LZ-{$number}
dh-lz-beacon-not-surface = Set it up on a planet's surface.
dh-lz-beacon-deployed = {$zone} is set up: dropships can land here.
dh-landing-no-surface-landing = The carrier can't land: the dropships go down to the surface.
dh-dropship-busy = The dropship is already on its way.
dh-dropship-zone-unavailable = The landing zone is not available.
dh-dropship-no-hangar = There is no hangar to return to.
dh-dropship-hangar = Hangar of {$carrier}
dh-dropship-hangar-lost = The carrier is lost.
dh-dropship-in-air = in the air
dh-dropship-course = New course: {$destination}.
dh-dropship-departing = Departure for {$destination} in {$seconds} s! Take your seats.
dh-dropship-aborted = Departure aborted.
dh-dropship-launched = Launched. Course: {$destination}, arrival in {$seconds} s.
dh-dropship-docked = Docked to {$carrier}.
dh-dropship-hovering = The landing zone is blocked or lost: hovering, pick another destination.
dh-dropship-landed = Touchdown: {$zone}. Gear down, use the ramp control.
dh-dropship-note-lost = lost
dh-dropship-note-other-system = in another system
dh-dropship-note-here = we are here
dh-dropship-note-blocked = blocked
dh-dropship-ui-title = Dropship
dh-dropship-ui-abort = Abort departure
dh-dropship-ui-destinations = Destinations
dh-dropship-ui-no-destinations = No landing zones in this system.
dh-dropship-ui-state-docked = Docked in the hangar.
dh-dropship-ui-state-departing = Preparing for departure.
dh-dropship-ui-state-flight = In flight.
dh-dropship-ui-state-landed = On the ground.
dh-dropship-ui-location = Location: {$location}
dh-dropship-ui-flight = Course: {$destination}, {$seconds} s.

## Comms
dh-chat-radio-republic-command = Garrison Command
dh-chat-radio-imperial-command = Imperial Command
dh-relay-broken = The relay falls silent!
dh-relay-repaired = The relay hums back to life.
dh-relay-examine-active = It is [color=green]relaying[/color] the radio nets.
dh-relay-examine-broken = It is [color=red]silent[/color]: weld it back into working order.
dh-relay-portable-deployed = {CAPITALIZE($user)} sets up the portable relay.
dh-relay-portable-fold-verb = Fold the relay
dh-relay-portable-no-ground = There is nothing to set the relay on here.
dh-phone-busy-self = The line is already in use.
dh-phone-busy = {$phone} is busy.
dh-phone-ui-title = Field telephone
dh-phone-ui-answer = Answer
dh-phone-ui-hang-up = Hang up
dh-phone-ui-book = Directory
dh-phone-ui-empty = No other telephones on the line.
dh-phone-ui-entry-busy = {$name} (busy)
dh-phone-ui-idle = The line is free.
dh-phone-ui-calling = Calling {$other}...
dh-phone-ui-ringing = Incoming call: {$other}!
dh-phone-ui-in-call = On the line with {$other}. Speak near the telephone.

## Hearing
dh-tinnitus-start = Your ears ring!

## Barbed wire
dh-stack-barbed-wire = barbed wire
dh-sandbag-wire-cut = The barbed wire tears at you!
dh-wireable-already-wired = There is already barbed wire on it.
dh-wireable-wired = {CAPITALIZE(THE($user))} strings barbed wire along the fence.
dh-construction-barbed-wire-obstacle = barbed wire entanglement
dh-construction-barbed-wire-obstacle-desc = Two coils of barbed wire staked to the ground: slow and painful to wade through.
dh-construction-barbed-wire = barbed wire
dh-construction-barbed-wire-desc = A coil of barbed wire twisted from a steel sheet.
dh-construction-sandbag = empty sandbag
dh-construction-sandbag-desc = A sandbag sewn from cloth. Fill it with a shovel on bare ground.

dh-trench-need-ground = You can only dig a trench in bare ground.
dh-trench-blocked = Something is in the way.
dh-dig-rock-examine = [color=#c4a574]Diggable rock[/color]: shovel to tunnel. Clear a tile, then shovel again to dig a shaft down.
dh-dig-rock-start = You start digging through the rock.
dh-dig-rock-done = You clear a tunnel through the rock. Plant a mining support soon, or shovel the open tile again to dig a shaft down.
dh-dig-shaft-start = You start digging a shaft downward.
dh-dig-shaft-done = You open a shaft to the level below.
dh-dig-shaft-need-clear = Clear the rock on this tile before digging a shaft.
dh-dig-shaft-no-level = There is no level below to dig into.
dh-dig-shaft-exists = There is already a shaft ladder here.
dh-dig-support-deploying = You plant a mining support.
dh-dig-support-deployed = The support is in place.
dh-dig-support-need-excavation = Plant supports in dug rock excavations.
dh-dig-support-blocked = You can't plant a support here.
dh-dig-excavation-supported = The excavation is propped up.
dh-dig-excavation-unsupported = [color=#e0a060]Unsupported[/color] — cave-in soon without a mining support.
dh-dig-cave-in = The unsupported excavation caves in!
dh-stack-mining-support = mining supports
dh-weapon-mount-examine-nest = [color=#9fd06f]Machine-gun nest[/color]: dug in or behind sandbags, the gun spreads less.

dh-republic-kit-window-title = Republic requisition
dh-republic-kit-window-description = Choose your loadout. The case turns into the chosen gear: weapon, ammunition and an MB-4 modular armour suit with its special system.
dh-republic-set-rifleman-rifle-name = Rifle: RAR-M-11-1
dh-republic-set-rifleman-rifle-description = The standard RAR-M-11-1 rifle with four FMG magazines, one armour-piercing BB and a grenade. MB-4 with a composite torso; special system: auto-medic.
dh-republic-set-rifleman-marksman-name = Marksman: RAR-M-11-2
dh-republic-set-rifleman-marksman-description = The RAR-M-11-2 marksman rifle with four 7.62 mm FMG magazines. MB-4 with a composite torso; special system: extra storage.
dh-republic-set-rifleman-smg-name = SMG: RAP-TOR-M-12-16
dh-republic-set-rifleman-smg-description = The RAP-TOR-M-12-16 SMG with three expanding and two armour-piercing SVP magazines. MB-4 with a composite torso; special system: auto-medic.
dh-republic-set-machinegunner-light-name = Light machine gun: RAMG-M-14-1
dh-republic-set-machinegunner-light-description = The RAMG-M-14-1 squad machine gun with three 100-round boxes. MB-4 light plates; special system: auto-medic.
dh-republic-set-machinegunner-heavy-name = Mounted machine gun: RSPMG-10-54
dh-republic-set-machinegunner-heavy-description = The RSPMG-10-54 tripod machine gun with three belts. MB-4T heavy plates and heavy armoured magboots (change into them); special system: auto-medic.
dh-republic-set-sniper-antimateriel-name = Anti-materiel rifle: RMAR-AS-M-15-18
dh-republic-set-sniper-antimateriel-description = The 12.7 mm RMAR-AS-M-15-18 with three SVP and one A magazine, binoculars. MB-3R reconnaissance armour; special system: auto-medic.
dh-republic-set-sniper-marksman-name = Marksman rifle: RMAD-AS-M-15-17
dh-republic-set-sniper-marksman-description = The 10x51 mm RMAD-AS-M-15-17 with three FMG and two SVP magazines, binoculars. MB-3R reconnaissance armour; special system: auto-medic.
dh-republic-set-sniper-rail-name = Railgun: RAR-M-11-R
dh-republic-set-sniper-rail-description = Unique Republic infantry railgun with three magazines and a spare coil battery. Hitscan slug through armour. MB-3R recon armour; special system: auto-medic.
dh-republic-set-medic-smg-name = SMG: RAP-TOR-M-12-16
dh-republic-set-medic-smg-description = The RAP-TOR-M-12-16 SMG with two expanding and two SVP magazines. MB-4 light plates; special system: auto-medic.
dh-republic-set-medic-rifle-name = Rifle: RAR-M-11-1
dh-republic-set-medic-rifle-description = The RAR-M-11-1 rifle with four FMG magazines. MB-4 light plates; special system: auto-medic.
dh-republic-set-officer-rifle-name = Rifle: RAR-M-11-2
dh-republic-set-officer-rifle-description = The RAR-M-11-2 rifle with three FMG and one expanding magazine. MB-4 with MB-4L composite plates; special system: comms module with orders.
dh-republic-set-officer-smg-name = SMG: RAP-TOR-M-12-16
dh-republic-set-officer-smg-description = The RAP-TOR-M-12-16 SMG with two expanding and two SVP magazines. MB-4 with MB-4L composite plates; special system: comms module with orders.
dh-republic-set-armor-ultralight-exit-name = Ultralight exit kit
dh-republic-set-armor-ultralight-exit-description = Class-1 soft vest with a spare ultra-light plate and binoculars — light gear for surface exit and recon.
dh-empire-set-armor-ultralight-exit-name = Ultralight exit kit
dh-empire-set-armor-ultralight-exit-description = Class-1 soft vest with a spare ultra-light plate and binoculars — light gear for surface exit and recon.
dh-sandbag-intact = The sandbags are intact — nothing to patch.
dh-sandbag-repaired = You patch the barricade with fresh sandbags.
dh-dropship-ui-flares = FIRE DECOY FLARES ({$count}/{$max})
dh-dropship-ui-flares-active = Decoy flares are covering the craft ({$count}/{$max})
dh-dropship-flares-fired = Decoy flares away! Enemy air defence will lose the craft for the rest of this run. Salvos left: {$left}.

# Barricades (DHBarricade)
dh-construction-barricade-metal = metal barricade
dh-construction-barricade-metal-desc = A barricade of four steel sheets. Stops most bullets from the front.
dh-construction-barricade-plasteel = plasteel barricade
dh-construction-barricade-plasteel-desc = A barricade of four plasteel sheets. Stops nearly every bullet from the front.

# Ghost warp points
dh-warp-terminus = Terminus base (HQ)
dh-warp-carrier = Carrier Sovereign (bridge)
dh-warp-coast-dam = Coast Dam
dh-warp-oil-rig = Oil Rig (LZ-2)
dh-warp-forest = Forest outpost
dh-warp-field-village = Field Village
dh-warp-desert-rls = Desert RLS
dh-warp-foothills-pko = Foothills PKO
dh-warp-mountains = Mountains (LZ-1)

# Командование сторон, командный доступ Империи, сети «СКАТ» и снабжения (2026-11-13)
dh-department-republic-command = Republic Command
dh-department-republic-command-description = The command of Terminus Military Base: the base commander and his officers. They start in the commandant's office.
dh-department-imperial-command = Imperial Command
dh-department-imperial-command-description = The command of the Imperial landing operation: the operation commander, the carrier captain, the landing force commander and the support officer. They start in their cabins.
id-card-access-level-dh-imperial = Imperial Marines
id-card-access-level-dh-imperial-command = Imperial Operation Command
id-card-access-level-dh-imperial-carrier = Imperial Carrier
id-card-access-level-dh-imperial-transport = Imperial Transport
dh-chat-radio-imperial-skat = SKAT
dh-chat-radio-imperial-supply = Imperial Supply
dh-job-imperial-quartermaster-name = Quartermaster
dh-job-imperial-quartermaster-desc = Run the carrier depot: approve requisitions, stock the elevator and keep the landing force supplied.
dh-job-abbrev-imperial-quartermaster = QM
dh-job-garrison-quartermaster-name = Quartermaster
dh-job-garrison-quartermaster-desc = Run the garrison depot: approve requisitions and keep the base stocked.
dh-job-abbrev-garrison-quartermaster = QM

## Job tags on the radio
dh-job-abbrev-garrison-commander = BC
dh-job-abbrev-garrison-officer = OFF
dh-job-abbrev-garrison-artillery-officer = AO
dh-job-abbrev-garrison-rifleman = RFL
dh-job-abbrev-garrison-machinegunner = MG
dh-job-abbrev-garrison-sniper = SNP
dh-job-abbrev-garrison-flamer = FLM
dh-job-abbrev-garrison-aa-gunner = AA
dh-job-abbrev-garrison-medic = MED
dh-job-abbrev-garrison-sapper = SAP
dh-job-abbrev-garrison-radio-technician = RT
dh-job-abbrev-carrier-ew-officer = EWO
dh-job-abbrev-garrison-mortar-commander = MSL
dh-job-abbrev-garrison-mortar-operator = MOR
dh-job-abbrev-garrison-field-artillerist = ART
dh-job-abbrev-garrison-tank-commander = TC
dh-job-abbrev-garrison-tank-crew = TK
dh-job-abbrev-garrison-apc-commander = APCC
dh-job-abbrev-garrison-apc-crew = APC
dh-job-abbrev-carrier-operation-commander = OC
dh-job-abbrev-carrier-captain = CPT
dh-job-abbrev-carrier-support-officer = FSO
dh-job-abbrev-marine-commander = LFC
dh-job-abbrev-marine-squad-leader = SL
dh-job-abbrev-marine-weapons-specialist = WS
dh-job-abbrev-marine-field-medic = MED
dh-job-abbrev-marine-machinegunner = MG
dh-job-abbrev-marine-rifleman = RFL
dh-job-abbrev-carrier-pilot = PLT
dh-job-abbrev-carrier-attack-pilot = AAP
dh-job-abbrev-carrier-artillerist = ART
dh-job-abbrev-carrier-technician = TEC
dh-job-abbrev-marine-mortar-commander = MSL
dh-job-abbrev-marine-mortar-operator = MOR
dh-job-abbrev-marine-field-artillerist = ART
dh-job-abbrev-marine-tank-commander = TC
dh-job-abbrev-marine-tank-crew = TK
dh-job-abbrev-marine-apc-commander = APCC
dh-job-abbrev-marine-apc-crew = APC

# Dropship autopilot flight over the battlefield
dh-dropship-descending = Over {$zone}. Descending!
dh-dropship-hovering-lost = The landing zone is lost: hovering, pick another destination.
dh-dropship-manual-unavailable = You can take the controls only while flying over the battlefield.
dh-dropship-manual-on = The pilot has taken the controls.
dh-dropship-ui-manual = TAKE THE CONTROLS (WASD)
dh-dropship-ui-autopilot = ENGAGE AUTOPILOT
dh-dropship-ui-phase-transit = Orbit-to-atmosphere transit.
dh-dropship-ui-phase-cruise = Flying over the battlefield.
dh-dropship-ui-phase-descend = Descending.
dh-dropship-ui-phase-climb = Climbing.
dh-dropship-ui-phase-hover = Hovering.
dh-dropship-ui-phase-manual = Manual control.
dh-dropship-atmosphere-unavailable = You can climb into the atmosphere only while flying over the battlefield.
dh-dropship-atmosphere-entered = The dropship is in the atmosphere layer: drop run, manual control.
dh-dropship-atmosphere-left = The dropship is back at cruise height over the battlefield.
dh-dropship-ui-atmosphere-enter = CLIMB INTO THE ATMOSPHERE (DROP RUN)
dh-dropship-ui-atmosphere-leave = RETURN OVER THE BATTLEFIELD
dh-dropship-ui-release = RELEASE THE CONTROLS
dh-dropship-ui-phase-atmosphere = Atmosphere layer, drop run. Below us: {$x}, {$y}.

# Reinforcement trucks
dh-reinforcement-entry-east = east entry
dh-reinforcement-entry-west = west entry
dh-reinforcement-entry-north = north entry
dh-reinforcement-entry-unknown = road entry
dh-reinforcement-truck-sender = Convoy
dh-reinforcement-truck-announce = A reinforcement truck has arrived ({ $entry }). Expect it at the base.
dh-reinforcement-truck-boarded = You are in the back of a reinforcement truck ({ $entry }). Take the wheel (in the cab) or wait for a driver, then drive to the base along the highway.

# Terminus map greeting (siege plan item 23)
dh-assault-briefing-terminus-republic = You are the garrison of Terminus Military Base on REP-27-7.
    Objective: do not give up the experimental sample — it is in the vault on the lowest tier of the bunker under the base. The Imperial carrier will tear a rift in about {$minutes} min.
    Hold the points — the dam, the oil terminal, the village, the factory, the nuclear plant and the spaceport — and the mountain anti-orbital, anti-air and radar posts: without them the carrier and dropships act freely.
    A Republic Navy squadron will arrive in about {$relief} min — hold out until it gets here. Reinforcements come by truck along highway H-14 from the west and the east.
    More about the war and the sides is in the guidebook, "Lore" section.
dh-assault-briefing-terminus-empire = You are the Imperial Marines aboard the landing carrier IC-3 Sovereign.
    Objective: land on REP-27-7, take Terminus Military Base in the north-east and bring the experimental sample from the lowest tier of its bunker aboard.
    Landing zones: LZ-1 in the south-western fields, LZ-2 on the tanker deck by the oil terminal, LZ-3 at the spaceport; a dropship can also set down in the open, but takes longer to lift off. The mountain anti-orbital, anti-air and radar posts cover the base — knock them out.
    The rift opens in about {$minutes} min. A Republic Navy squadron will arrive in about {$relief} min — we must be gone by then.
    Guard the carrier: it is your only way home. More about the war and the sides is in the guidebook, "Lore" section.

# Military Base map greeting (current Siege home sector)
dh-assault-briefing-military-base-republic = You are the garrison of the Military Base on REP-27-7.
    Objective: do not give up the experimental sample — it is in the vault on the lowest tier of the bunker under the base. The Imperial carrier will tear a rift in about {$minutes} min.
    Hold the base and the neighbouring sectors — dam, oil terminal, village, spaceport — and the mountain anti-orbital, anti-air and radar posts: without them the carrier and dropships act freely.
    A Republic Navy squadron will arrive in about {$relief} min — hold out until it gets here. Reinforcements come by truck along the highway from the west and the east.
    More about the war and the sides is in the guidebook, "Lore" section.
dh-assault-briefing-military-base-empire = You are the Imperial Marines aboard the landing carrier IC-3 Sovereign.
    Objective: land on REP-27-7, take the Military Base and bring the experimental sample from the lowest tier of its bunker aboard.
    Landing zones: LZ-1 in the mountains, LZ-2 on the tanker by the oil terminal, LZ-3 at the spaceport; a dropship can also set down in the open, but takes longer to lift off. Knock out the anti-orbital, anti-air and radar posts that cover the base.
    The rift opens in about {$minutes} min. A Republic Navy squadron will arrive in about {$relief} min — we must be gone by then.
    Guard the carrier: it is your only way home. More about the war and the sides is in the guidebook, "Lore" section.

# Spaceport sector greeting (LZ-3)
dh-assault-briefing-spaceport-republic = You are the Republic garrison at the Spaceport on REP-27-7.
    Objective: hold LZ-3 and the spaceport flagpole. The Imperial carrier will tear a rift in about {$minutes} min — expect dropships and a push inland toward the Military Base.
    A Republic Navy squadron will arrive in about {$relief} min — hold out until it gets here.
    More about the war and the sides is in the guidebook, "Lore" section.
dh-assault-briefing-spaceport-empire = You are the Imperial Marines aboard the landing carrier IC-3 Sovereign.
    Objective: drop on LZ-3 at the Spaceport, take the flagpole, then push inland toward the Military Base and the experimental sample.
    The rift opens in about {$minutes} min. A Republic Navy squadron will arrive in about {$relief} min — we must be gone by then.
    Guard the carrier: it is your only way home. More about the war and the sides is in the guidebook, "Lore" section.

# Remaining Siege planet sectors (multi-map stubs / generators)
dh-sector-coast-dam-desc = Coastal sector with the river dam crossing and 10-tile road tunnels.
dh-sector-oil-rig-desc = Offshore platform and tanker (LZ-2) with shore terminal.
dh-sector-forest-desc = Temperate forest approaches west of the Military Base.
dh-sector-field-village-desc = Fields, village, and crash site west of the Spaceport.
dh-sector-desert-rls-desc = Desert radar/comms post with mast pre-deploy pad.
dh-sector-foothills-pko-desc = Foothills anti-orbital battery with mast pre-deploy pad.
dh-sector-mountains-desc = Mountain paths, LZ-1 plateau, and multi-level observation posts.

dh-assault-briefing-coast-dam-republic = Hold the dam crossing and the coastal outpost. Road tunnels link to Forest, Oil Rig, and Field Village.
dh-assault-briefing-coast-dam-empire = Seize the dam for the river crossing. Approach by dropship LZ or the 10-tile tunnels from neighboring sectors.
dh-assault-briefing-oil-rig-republic = Guard the oil platform, tanker (LZ-2), and shore terminal.
dh-assault-briefing-oil-rig-empire = Primary drop: LZ-2 on the platform/tanker. Seize the terminal and push inland through the tunnels.
dh-assault-briefing-forest-republic = Hold the forest outpost on the western approach to the Military Base.
dh-assault-briefing-forest-empire = Clear the forest road and tunnels toward the Military Base and coast.
dh-assault-briefing-field-village-republic = Hold the village and fields; the crash site is a supply wreck, not a capture point.
dh-assault-briefing-field-village-empire = Take the village flagpole, then push east to the Spaceport through the road tunnel.
dh-assault-briefing-desert-rls-republic = Hold the RLS/comms post. The Republic mast is live; a spare pre-deploy pad sits on the east pad.
dh-assault-briefing-desert-rls-empire = Silence the radar post and cut Republic long-range comms. Mast pad can be used after capture doctrine lands.
dh-assault-briefing-foothills-pko-republic = Hold the PKO battery. Guns threaten the carrier while the Republic keeps the flagpole.
dh-assault-briefing-foothills-pko-empire = Knock out the anti-orbital battery in the foothills before parking over this sector.
dh-assault-briefing-mountains-republic = Hold LZ-1 plateau and the mountain observation levels. Narrow paths favor defense.
dh-assault-briefing-mountains-empire = Primary mountain drop: LZ-1. Expect multi-level fighting and chokepoint paths.

# Round summary
dh-assault-stats-republic = Republic
dh-assault-stats-empire = Empire
dh-assault-stats-none = — none —
dh-assault-stats-nobody = —
dh-assault-stats-captures-header = [bold]Capture timeline[/bold]
dh-assault-stats-capture = { $time } — [color={ $color }]{ $side }[/color]: "{ $point }"
dh-assault-stats-capture-from = { $time } — [color={ $color }]{ $side }[/color]: "{ $point }" (taken from { $from })
dh-assault-stats-losses = [bold]Losses:[/bold] Republic — { $republic }, Empire — { $empire }.
dh-assault-stats-downed = [bold]Shot down:[/bold] Imperial attack aircraft — { $aircraft }; carrier — { $carrier }.
dh-assault-stats-carrier-down = shot down
dh-assault-stats-carrier-intact = intact
dh-assault-stats-best-header = [bold]Best soldiers[/bold]
dh-assault-stats-best-side = [color={ $color }]{ $side }[/color]: most kills — { $killer }; most saves — { $medic }; most captures — { $captor }.
dh-assault-stats-best-entry = { $name } ({ $count })
dh-assault-stats-medals-header = [bold]Awards[/bold]
dh-assault-stats-medal = [color={ $color }]"{ $medal }"[/color] — { $recipient }. Awarded by { $giver }: "{ $citation }"

# Award sheet
dh-medal-ui-title = Award sheet
dh-medal-ui-remaining = Awards left: { $count }
dh-medal-ui-recipient = Recipient
dh-medal-ui-candidate = { $name } — { $job }
dh-medal-ui-candidate-dead = { $name } — { $job } (posthumous)
dh-medal-ui-medal = Decoration
dh-medal-ui-citation = Citation
dh-medal-ui-award = Award
dh-medal-none-left = The award sheet is used up.
dh-medal-wrong-side = This award sheet belongs to the other side.
dh-medal-no-citation = Write the citation.
dh-medal-sender = Command
dh-medal-announce = { $giver } awards { $recipient } the "{ $medal }": "{ $citation }"

dh-medal-imperial-cross = Imperial Cross
dh-medal-imperial-cross-desc = The First Empire's highest combat decoration — for a deed that decided the battle.
dh-medal-imperial-assault = For the Assault
dh-medal-imperial-assault-desc = For being first into enemy positions and taking fortifications.
dh-medal-imperial-loyalty = For Loyalty to the Emperor
dh-medal-imperial-loyalty-desc = For steadfastness and doing one's duty to the end.
dh-medal-imperial-wound = Wound Badge
dh-medal-imperial-wound-desc = For those who shed blood for the Empire.
dh-medal-republic-star = Star of the Republic
dh-medal-republic-star-desc = The United Republic's highest combat decoration — for exceptional bravery.
dh-medal-republic-defense = For Defense
dh-medal-republic-defense-desc = For holding positions under enemy fire.
dh-medal-republic-valor = For Valor
dh-medal-republic-valor-desc = For personal bravery in battle, saving comrades and bold action.
dh-medal-republic-wound = Wound Badge
dh-medal-republic-wound-desc = For those who shed blood for the Republic.

# Dropship decks, ramp and manual flight (2026-11-27)
dh-dropship-departing-field = Takeoff from an unprepared site: warming up the engines, departure for {$destination} in {$seconds} s! Take your seats.
dh-dropship-landed-field = Landed off the pads. Gear down, use the ramp control.
dh-dropship-ramp-not-landed = The ramp only lowers on the ground.
dh-dropship-ramp-lowered = Ramp down.
dh-dropship-ramp-lowering = Ramp lowering.
dh-dropship-ramp-raising = Ramp raising.
dh-dropship-ramp-crush = The lowering ramp slams into you!
dh-dropship-ramp-raised = Ramp up.
dh-dropship-gear-down = Landing gear down.
dh-dropship-altitude-unavailable = Altitude can only be changed by hand in manual flight over the battlefield.
dh-dropship-altitude-max = You can't climb above cruise height.
dh-dropship-altitude-blocked = A structure is in the way — can't go down there.
dh-dropship-land-here-blocked = Can't land here: buildings, walls or another ship are in the way.
dh-dropship-ui-up = ▲ UP (R)
dh-dropship-ui-down = ▼ DOWN (F)
dh-dropship-ui-land-here = ▼ LAND HERE (F)
dh-dropship-ui-manual-hint = Level {$level}. WASD — fly, Q/E — turn the hull, R/F — up/down.
dh-dropship-ui-ramp-lower = LOWER THE RAMP
dh-dropship-ui-ramp-raise = RAISE THE RAMP
id-card-access-level-dh-imperial-supply = Imperial Depot
id-card-access-level-dh-republic-supply = Republican Depot

## Lobby departments (total overhaul §15)
dh-department-republic-support = RAC Support
dh-department-republic-support-description = Tanks, APCs, mortars and infantry guns of the Republican Army Corps.
dh-department-imperial-support = IMC Support
dh-department-imperial-support-description = Tanks, APCs, mortars and infantry guns of the Imperial Marine Corps.

## New Republic roles
dh-job-garrison-infantry-officer-name = Infantry Officer
dh-job-abbrev-garrison-infantry-officer = IO
dh-job-garrison-infantry-officer-desc = Coordinate garrison infantry under the base commander.
dh-job-garrison-engineering-officer-name = Engineering Officer
dh-job-abbrev-garrison-engineering-officer = EO
dh-job-garrison-engineering-officer-desc = Lead fortification, sappers and engineering support for the defence.
dh-job-garrison-scout-officer-name = Scout Officer
dh-job-abbrev-garrison-scout-officer = SO
dh-job-garrison-scout-officer-desc = Run reconnaissance: sector map, target markers, points for scouted objectives.
dh-job-garrison-ew-officer-name = EW Officer
dh-job-abbrev-garrison-ew-officer = EW
dh-job-garrison-ew-officer-desc = Run electronic warfare and signals intelligence at the base.
dh-job-garrison-support-officer-name = Support Officer
dh-job-abbrev-garrison-support-officer = SpO
dh-job-garrison-support-officer-desc = Coordinate tanks, APCs, mortars and infantry guns.

## New Empire roles
dh-job-carrier-scout-officer-name = Scout Officer
dh-job-abbrev-carrier-scout-officer = SO
dh-job-carrier-scout-officer-desc = Run the operation's reconnaissance from the carrier: scans, markers, recon points.
dh-job-marine-combat-engineer-name = Combat Engineer
dh-job-abbrev-marine-combat-engineer = CE
dh-job-marine-combat-engineer-desc = Fortify the landing, breach defences and repair vehicles.

## Walden conflict vote (VAL-18-E / VAL-7-B / VAL-24-2f)
dh-walden-conflict-vote-title = Walden sector — choose the conflict
dh-walden-conflict-vote-win = Walden conflict: { $winner }
dh-walden-conflict-vote-tie = Walden conflict tied — selected { $picked }
dh-walden-conflict-val18-name = VAL-18-E
dh-walden-conflict-val18-desc = ONC EC defends; Empire attacks (Coronada).
dh-walden-conflict-val7-name = VAL-7-B
dh-walden-conflict-val7-desc = Republic defends; Empire attacks (snow lab).
dh-walden-conflict-val24-name = VAL-24-2f
dh-walden-conflict-val24-desc = Republic defends; ONC attacks (chronite moon).
dh-vehicle-lift-tank-key-spawned = A tank key appeared by the raised vehicle.

## Faction AI wake (Black Queen / S.A.L.I.Z.A.I.N. / M.A.R.S.) — in-universe only
dh-wake-sender-black-queen = Black Queen
dh-wake-sender-salizain = S.A.L.I.Z.A.I.N.
dh-wake-sender-mars = M.A.R.S.

# VAL-18-E — Empire attacks, ONC defends (Eden colony / Coronada)
dh-wake-empire-val18 = Black Queen online. Attention, Imperial Marines. Target: VAL-18-E. The Colonial Expeditionary Corps holds the former Eden colony. Coronada has completed rift insertion. Secure the surface. Neutralize Colonial resistance. The Emperor expects results.
dh-wake-onc-val18 = M.A.R.S. online. Expeditionary Corps — stand to. VAL-18-E is under Imperial attack. Coronada has exited rift in-system. Defend the colony. The Free Colonies do not abandon Eden a second time.

# VAL-7-B — Empire attacks, Republic defends (snow lab)
dh-wake-empire-val7 = Black Queen online. Attention, Imperial Marines. Target: VAL-7-B. Republican Army Corps garrison and a pre-Collapse materials laboratory. Coronada stands ready for jump. Seize the facility. Secure all research assets. Leave nothing for the Republic.
dh-wake-republic-val7 = S.A.L.I.Z.A.I.N. online. Garrison of the United Republic — stand to. VAL-7-B: materials laboratory and Army Corps base under Imperial threat. Dig in. Hold the labs. Deny the Empire every sample and every meter of snow.

# VAL-24-2f — ONC attacks, Republic defends (chronite moon / Burny)
dh-wake-onc-val24 = M.A.R.S. online. Expeditionary Corps — stand ready. Objective: VAL-24-2f. Chronite-uranium moon, Republican outpost. Transport Burny will deliver you. Seize the deposits. Clear the Army Corps from the surface.
dh-wake-republic-val24 = S.A.L.I.Z.A.I.N. online. Outpost VAL-24-2f — chronite and uranium under Colonial assault. Radiation protocols in effect. Hold the moon. Colonial transport Burny is inbound. You will not yield the deposit.
