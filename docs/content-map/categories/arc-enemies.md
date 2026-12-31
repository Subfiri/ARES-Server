# ARC enemies

[All content](../README.md)

![ARC enemies content map](arc-enemies.svg)

Each small cell is one content piece, coloured by [status](../README.md#statuses). Group sizes are balanced for readability.

<a id="content-root-2-0"></a>

## Flying

| Content | Status | Details |
| --- | --- | --- |
| <a id="content-root-2-0-0"></a>Wasp | Working | Behaviour timings are close estimates. How it finds its way between the floors of a building isn't confirmed in a live run yet. |
| <a id="content-root-2-0-1"></a>Hornet | Working | Flies, fights and stuns with its taser. Bullets still push it too much. |
| <a id="content-root-2-0-2"></a>Firefly | Working | Flies, closes in and burns with its flamethrower. Its lasting burn damage on shields and health is an estimate. |
| <a id="content-root-2-0-3"></a>Snitch | Working | Scans the ground, alerts ARCs around a player and calls in a Hornet and two Wasps, which drop in from the sky. How a finished call looks is an estimate. |
| <a id="content-root-2-0-4"></a>Snitch (Onboarding) | Not implemented |  |
| <a id="content-root-2-0-5"></a>Spotter | Present | Built, but not yet seen in a live run: hovers high and tells the ARCs around where its target is. A Bombardier calls two of them once it fights, and they fly away when it dies. Shot down, one leaves a wreck that always holds a Spotter Relay. It doesn't explode: the game's files hold an explosion for it that nothing sets off. Operators can place one by itself, which flies away once it fights alone. |
| <a id="content-root-2-0-6"></a>Rocketeer | Working | Flies, fights and fires exploding missiles; its parts break off. Bullets still push it too much, and it never flies over its target to attack. Built, but not yet seen in a live run: its wreck lies low enough for the frame to be searched, and each of its four thrusters can be searched where it fell, also one shot off while it still flies. What a thruster holds is a guess. |
| <a id="content-root-2-0-7"></a>Vaporizer | Not implemented |  |
| <a id="content-root-2-0-8"></a>ARC Reclaimer | Not implemented |  |
| <a id="content-root-2-0-9"></a>ARC Turbine | Not implemented |  |

<a id="content-root-2-1"></a>

## Ground

| Content | Status | Details |
| --- | --- | --- |
| <a id="content-root-2-1-0"></a>Tick | Working | Waits on ceilings, jumps at players, holds on and bites. A dodge roll shakes it off. Many of its animations look wrong. Not yet seen in a live run: pulling it off with the interact button, by the held raider or by one next to them, and shaking it off with a zipline, a ladder, a Snap Hook that catches or by running out of stamina. How long several of them take to pull off is a guess. |
| <a id="content-root-2-1-1"></a>Leaper | Working | Walks on its legs, jumps at players, lets out shockwaves, pushes those it runs into, loses legs and falls apart. Many of its animations look wrong. Once destroyed, its core and each of its legs can be searched. How it runs and limps, when it attacks and what its core and legs hold are estimates. |
| <a id="content-root-2-1-2"></a>Shredder | Working | Hovers up to players and throws shrapnel to all sides, and its shockwave knocks players back. Many of its animations look wrong. That its wreck falls and can be searched is not yet shown in a live run. |
| <a id="content-root-2-1-3"></a>Skulker | Working | Shoots from a distance, hides and comes back, and its body tilts with the ground and leans to the side whose thrusters are shot off. It throws off players who stand on it. How far it leans, and when a player counts as on it, are guesses. Of the maps, only Pendola Pass spawns it. |
| <a id="content-root-2-1-4"></a>Bully | Working | Walks on four high legs, runs at players it noticed, lobs shells that burst into small grenades, fires its shotgun at those near it, charges at players and burns those near it, hurts those it runs into, throws off players who stay on it or shoot it from there, leans in turns, loses legs and falls apart. Of the maps, only Pendola Pass spawns it. That it goes to where it sees its target, draws back and comes again is not yet seen in a live run, nor that a leg falls off at its joint once the weak point there breaks, that it staggers for a second when it loses part of a leg, or its animations: getting ready and calming down, raising and lowering its launcher, opening its head to fire. How it steps, leans and limps, how near it comes, when a player counts as on it and what its parts hold are estimates. At a run its feet can be off the ground up to 7 % of the time on Pendola Pass's slopes. It doesn't get enraged yet, so it doesn't leave fire on the ground, burn players who only stand near it or blow itself up. Nothing but its own way moves its body: it doesn't stumble, slide or react to hits. |
| <a id="content-root-2-1-5"></a>Bastion | Working | Walks on six legs, turns its head and gun to players, fires bursts as it walks, pushes players it walks into, shakes off players who stand on it, sways and leans as it walks, loses legs and falls apart. That it goes to where it sees its target is not yet seen in a live run, nor that a leg falls off at its joint once that breaks, that it staggers with its head hanging when a weak point or a leg breaks, that the armor of its head falls to the ground, or its gun's animation as it cools down. How it limps, how well it aims, how fast it notices players, when a player counts as on it and what its parts hold are estimates. It has no attack for players right under it, and hardly hurts who it walks into. The parts that fly off it when it dies are missing. |
| <a id="content-root-2-1-6"></a>Bombardier | Present | Built, but not yet seen in a live run: walks on six legs, stops where it sees players and lobs shells at them, pushes away players near it and those it walks into, shakes off players who stand on it, calls two Spotters, staggers with its head hanging when a weak point or a leg breaks, loses legs and falls apart. How fast it walks in a fight, how near it still fires, how it limps, when a player counts as on it and what its parts hold are estimates. When and where its Spotters come is a guess too. Its shells can be shot down. |
| <a id="content-root-2-1-7"></a>Queen | Present | Built, but not yet seen in a live run: walks about on six legs and over rocks, looks at players and goes after them, hurts and pushes away who is at her feet, loses legs and armor, falls apart and is searched part by part. She lobs a rain of grenades, three or, at four or more players, six, stomps with a front foot at players it reaches, and lets out a shockwave at players near her, which drains shields, stuns and throws them back; the cover of her core opens for that. Out of sight of her target she goes to where she sees it. A leg falls off once its weak point breaks, and she staggers then; the armor on a leg falls to the ground. How far from her target she goes, how she limps, how fast she notices players, when she uses which attack and what her parts hold are estimates. She fires three lasers from her head: one follows her target, one sweeps across it and one fires eight short beams. They end at walls, and the ground the first two run over burns players for a few seconds; when she uses which is derived from how the game weighs her attacks. Her core can be searched whether its cover is open or shut when she dies. She doesn't shake off players who stand on her. Beside tall rocks her body can jump up or down by up to 4 m. |
| <a id="content-root-2-1-8"></a>Matriarch | Working | Goes after players, stomps, fires salvos of homing missiles, puts up a dome for 20 seconds, over and over, that stops shots from outside, and calls groups of other ARCs to her side. She loses the armor on her legs and her legs, falls apart, and her legs can be searched once she is dead. Launcher rounds hurt her legs. That these can be searched where they fall while she lives is not yet shown in a live run. The same goes for four fixes: the plates of her head and the padded covers of her knees fall off once they break, her core stays in her head once she is dead, she walks on while the only player near is hidden from ARCs, and in a long fight, once one of her parts was hit more than 255 times, hits on it still show and her death is still noticed, which should bring back the explosion, end her sounds and leave her wreck. Not right yet: she stands completely still when she is stunned or when the player she fights does. ARCs see and shoot through her dome, which is not how the game does it, and she never uses her longer one of three minutes. Her gas, flashbangs and smoke are missing, and she doesn't shake off players who stand on her. Beside tall rocks her body can jump up or down by up to 4 m. How she limps, how fast she notices players, how often she stomps, how her missiles leave, how the ARCs she calls arrive, how long she waits between two calls and what her parts hold are estimates. |

<a id="content-root-2-2"></a>

## Rolling

| Content | Status | Details |
| --- | --- | --- |
| <a id="content-root-2-2-0"></a>Pop | Working | Rolls after players, leaps and explodes. Its leap and how sharply it turns still need tuning. |
| <a id="content-root-2-2-1"></a>Fireball | Working | Rolls up to players, opens its armor and burns them. It leaves fire on the ground when it dies; how that fire spreads is inferred, and it burns players only. |
| <a id="content-root-2-2-2"></a>Comet | Working | Charges at players, chases them and blows itself up beside them. Its charge and its blast knock players back. |
| <a id="content-root-2-2-3"></a>ARC Surveyor | Present | Built, but not yet seen in a live run: scans in quiet places and rams whoever disturbs it, which knocks players back. Its armor is searched part by part, on its wreck or where it fell when it was shot off; what it holds is a guess. |

<a id="content-root-2-3"></a>

## Stationary

| Content | Status | Details |
| --- | --- | --- |
| <a id="content-root-2-3-0"></a>Turret | Working | Guards its post on a floor, wall or ceiling and shoots at players. In a live run its gun didn't point at the player it hit; a likely cause is fixed, not yet seen live. Launchers and the Jupiter hit and destroy it. Destroyed, its arm falls off and is what players search. How fast it turns in combat is a guess. |
| <a id="content-root-2-3-1"></a>Sentinel | Working | Guards its post and snipes at players from afar. Destroyed, it lets go of the wall or ceiling and falls. How fast it turns in combat is a guess. |
| <a id="content-root-2-3-2"></a>Hydra | Not implemented |  |
| <a id="content-root-2-3-3"></a>Frigate Cannon | Working | Hangs under the Frigate and shells raiders in the open below: it marks 16 places, then fires a shell at each. That it starts once the ship has come down, and at which group of raiders it fires first, are guesses. |
