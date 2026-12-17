## DarkestHour: модульная броня

dh-armor-module-wrong-faction = This module does not fit this suit.
dh-armor-module-slot-taken = That slot is already taken.
dh-armor-module-installed = { CAPITALIZE($module) } locks into place.
dh-armor-module-broken = { CAPITALIZE($module) } shatters!
dh-armor-module-repaired = You weld the cracked plates back together.
dh-armor-verb-remove = Remove { $module }

dh-armor-examine-module = { CAPITALIZE($module) }: { $percent }%
dh-armor-examine-special = Special system: { $module }
dh-armor-examine-empty = No armour modules fitted.
dh-armor-module-examine-class = Protection class: { $level } ({ $class }).
dh-armor-part-examine-class = Protection class: { $level }.
dh-armor-module-examine-integrity = Integrity: { $percent }%.
dh-armor-module-examine-broken = [color=red]Broken[/color] — weld it to repair.
dh-armor-class-light = light
dh-armor-class-heavy = heavy
dh-armor-class-composite = composite
dh-armor-class-experimental = experimental
dh-armor-class-recon = reconnaissance
dh-armor-class-pilot = pilot

dh-armor-automed-status = The auto-medic is armed and watches your vitals.
dh-armor-automed-injected = Your armour injects you with omnireazine.

dh-armor-automed-examine-volume = Medicine: [color=#7fd4ff]{ $volume }/{ $max } u[/color] — { $doses } { $doses ->
    [one] dose
   *[other] doses
} left.
dh-armor-automed-examine-reagent = — { $reagent }: { $amount } u
dh-armor-automed-examine-ready = [color=#5fd35f]Ready[/color]: injects when the wearer's damage reaches { $threshold }.
dh-armor-automed-examine-cooldown = [color=yellow]Recharging[/color]: { $seconds } s.
dh-armor-automed-examine-empty = [color=red]Empty[/color] — refill it with a syringe.
dh-armor-storage-examine = Holds { $count } { $count ->
    [one] item
   *[other] items
}. Open it with the special system action.
dh-armor-weapon-examine-stowed = Built-in { $weapon }: stowed.
dh-armor-weapon-examine-out = Built-in { $weapon }: [color=yellow]extended[/color].

## Armour / penetration class (examine icon)
dh-armor-verb-text = Armour class
dh-armor-verb-class = Armour class: [color=cyan]{ $level }[/color].
dh-armor-verb-class-parts = Class [color=cyan]{ $level }[/color]: { $parts }.
dh-armor-verb-parts = Covers: { $parts }.
dh-armor-verb-suit = Suit modules:

## CMU-style armour comments (flavor / technical notes)
dh-armor-comment-generic = Field note: ceramic facing over aramid. Stops fragments and soft points; AP rifle cores still bite.
dh-armor-comment-light = Tech note: light ceramic — mobility first. Good vs pistol and frags; rifle AP punches through at range.
dh-armor-comment-heavy = Tech note: heavy plate stack. Stops rifle AP at combat ranges; mass loads the carrier and slows the sprint.
dh-armor-comment-composite = Tech note: composite sandwich — class-4 light modular baseline. Cheap to swap in the field, thin against dedicated AP.
dh-armor-comment-experimental = Tech note: experimental laminate. Class-5 modular protection with odd heat bloom; keep the weld kit handy.
dh-armor-comment-recon = Tech note: recon facing — thin, quiet, sensor-friendly. Not a bunker suit.
dh-armor-comment-pilot = Tech note: pilot insert — flak and cockpit fire first; not rated for prolonged trench fire.
dh-armor-comment-part = Issue stamp: covers rated class [color=cyan]{ $level }[/color]. Check seams after HE near-misses.
dh-armor-comment-suit = Carrier note: plates carry the ballistic load; the chassis is seal, power, and mounts — inspect modules before the drop.
dh-armor-comment-exo-light = Exo note: light frame — no special mount, slight speed boost, composite plates only.
dh-armor-comment-exo-medium = Exo note: medium sealed frame. Carries MB-4 / MB-4L plates at zero net plate weight; special system on the power pack.
dh-armor-comment-exo-heavy = Exo note: heavy frame. Takes heavy plates, hits harder in melee, sprints slower under full load.
dh-armor-verb-module = { $slot }: class [color=cyan]{ $level }[/color] ({ $class }), integrity { $percent }%.
dh-armor-verb-module-broken = { $slot }: [color=red]broken[/color] — no protection.
dh-armor-verb-slot-empty = { $slot }: [color=gray]empty[/color] — unprotected.
dh-armor-slot-torso = Torso
dh-armor-slot-armleft = Left arm
dh-armor-slot-armright = Right arm
dh-armor-slot-legleft = Left leg
dh-armor-slot-legright = Right leg
dh-armor-slot-special = Special system
dh-armor-slot-special2 = Second special system
dh-armor-part-head = head
dh-armor-part-torso = torso
dh-armor-part-armleft = left arm
dh-armor-part-armright = right arm
dh-armor-part-handleft = left hand
dh-armor-part-handright = right hand
dh-armor-part-legleft = left leg
dh-armor-part-legright = right leg
dh-armor-part-footleft = left foot
dh-armor-part-footright = right foot
dh-penetration-verb-text = Armour penetration
dh-penetration-verb-class = Penetration class: [color=orange]{ $level }[/color].
dh-penetration-verb-hint = Defeats armour of class 0–{ $level }; tougher armour stops it (blunt trauma only).

## Vest plates (classes 1–3; empty carrier = no armour)
dh-vest-plate-slot-taken = That vest already has a plate.
dh-vest-plate-wrong-class = This vest needs a class { $need } plate (this one is class { $have }).
dh-vest-plate-broken = That plate is broken — weld or replace it.
dh-vest-plate-installed = { CAPITALIZE($plate) } seats into the carrier.
dh-vest-plate-removed = You pull { $plate } out of the carrier.
dh-vest-plate-verb-remove = Remove { $plate }
dh-vest-plate-verb-remove-short = Remove plate
dh-vest-plate-examine = Plate seated: class [color=cyan]{ $level }[/color] (carrier { $required }), integrity { $percent }%.
dh-vest-plate-examine-empty = [color=red]No plate[/color] — needs class { $required }; vest gives no ballistic protection.
dh-armor-plate-examine-class = Vest plate class: { $level }.
dh-armor-plate-examine-integrity = Integrity: { $percent }%.
dh-armor-plate-examine-broken = [color=red]Broken[/color] — no protection until repaired or replaced.
dh-armor-plate-broken = { CAPITALIZE($plate) } shatters!

## Stuck bullets (repair stage before welding; same drop as surgery extract)
dh-armor-stuck-bullets-examine = [color=orange]Lodged rounds: { $count }[/color] — extract with a hemostat before welding.
dh-armor-stuck-bullets-block-repair = Lodged metal blocks the weld ({ $count }). Extract the rounds first.
dh-armor-stuck-bullets-extracted = You pull out { $count } { $count ->
    [one] deformed slug
   *[other] deformed slugs
}.
dh-armor-status-integrity = Integrity: [color=cyan]{ $percent }%[/color]
dh-armor-status-broken = [color=red]Broken[/color]
dh-armor-status-stuck = [color=orange]Lodged: { $count }[/color]

ent-DHExtractedBullet = extracted bullet
ent-DHExtractedBullet-desc = A deformed slug pulled from armour plate or flesh. Bent, bloody, and no longer useful as ammunition.

# Exoskeletons (DHExoskeletonComponent)
dh-exo-speed-same = unchanged
dh-exo-class-light = light
dh-exo-class-medium = medium
dh-exo-class-heavy = heavy
dh-exo-no-special = This exoskeleton has no mount for a special system.
dh-exo-wrong-plate = A { $exo } exoskeleton does not take { $plate } plates.
dh-exo-examine = [color=lightblue]{ CAPITALIZE($exo) } exoskeleton[/color]: takes { $plates } plates; speed { $speed }, carries { $load }% of your gear, melee strikes (fists and weapons) +{ $melee }% plus { $blunt } blunt.

## Comms module and orders
dh-armor-comms-status = Comms module online. Give orders with the Hold, Attack and Move buttons.
dh-order-issued = { CAPITALIZE($user) }: "{ $order }"
dh-order-shout-hold = Hold position!
dh-order-shout-attack = Attack!
dh-order-shout-move = Move, move, move!
dh-order-received-hold = Order: hold position — you shrug off hits better.
dh-order-received-attack = Order: attack — you shoot more accurately.
dh-order-received-move = Order: move — you run faster.

## Hammers
dh-charge-strike = Running strike!
dh-can-opening = You cut the tin open with the knife…

# EMB-5 infantry shield
dh-infantry-shield-down = Your shield is down!
dh-infantry-shield-up = Your shield is back up.
dh-infantry-shield-burned = The shield emitter burns out!
dh-infantry-shield-examine = Infantry shield: [color=#7fdcff]{ $charges }/{ $max }[/color] hits left, emitter at { $integrity }%.
dh-infantry-shield-examine-burned = The infantry shield emitter has [color=red]burned out[/color].

# MB-4KP life support
dh-armor-lifesupport-on = Life support on: air and heating from the suit.
dh-armor-lifesupport-off = Life support off.
dh-armor-lifesupport-empty = The life support reserve is spent — you need a tank.
dh-armor-lifesupport-depleted = Life support is exhausted! Connect a tank.
dh-armor-lifesupport-examine-on = Life support [color=#5fd35f]on[/color]: { $minutes } min { $seconds } s left ({ $percent }%).
dh-armor-lifesupport-examine-off = Life support off: { $minutes } min { $seconds } s in reserve ({ $percent }%), recovering.
dh-infantry-shield-status = The infantry shield works on its own while charged. Examine the armour to see its charges.

dh-armor-camo-on = Camouflage on: you are hidden from sensors. Do not run.
dh-armor-camo-off = Camouflage off.
dh-armor-camo-empty = The camouflage reserve is spent — let the module recover.
dh-armor-camo-depleted = The camouflage reserve is out — you can be seen!
dh-armor-camo-broken-run = You broke into a run — the camouflage is gone!
dh-armor-camo-examine-on = Camouflage [color=#5fd35f]on[/color]: { $minutes } min { $seconds } s left ({ $percent }%).
dh-armor-camo-examine-off = Camouflage off, { $minutes } min { $seconds } s in reserve ({ $percent }%).
