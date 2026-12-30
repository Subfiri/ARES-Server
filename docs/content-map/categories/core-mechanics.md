# Core mechanics

[All content](../README.md)

![Core mechanics content map](core-mechanics.svg)

Each small cell is one content piece, coloured by [status](../README.md#statuses). Group sizes are balanced for readability.

<a id="content-root-0-0"></a>

## Movement

| Content | Status | Details |
| --- | --- | --- |
| <a id="content-root-0-0-0"></a>Walking, sprinting, crouching, sliding, jumping | Working | Sprinting, jumping, sliding, rolling and vaulting use up stamina, which recharges and leaves an exhausted raider unable to sprint. The skills that change stamina are not yet shown in a live run. It is assumed that sprinting out of a heavy landing costs stamina from the same moment as out of a roll, and that a dead raider's stamina stands still. |
| <a id="content-root-0-0-1"></a>Climbing ladders | Done | Sprinting up a ladder now uses up stamina, which is untested in a live raid. |
| <a id="content-root-0-0-2"></a>Dodge rolls and vaults | Working | Exhausted raiders roll shorter, which was shown live, and vault slower, and heavy loads do the same; the vault and the loads are untested in a live raid, and so is jumping or dropping off a vault. A vault the server does not find itself costs no stamina, which is an assumption. |
| <a id="content-root-0-0-3"></a>Riding ziplines | Working | The map's own ziplines. The launchers on the maps have their zipline from the start or shoot it out once a raider activates them, and it stays for the rest of the raid; not yet shown in a live run. Raiders put up their own with the Zipline item and ride it. |
| <a id="content-root-0-0-4"></a>Slowdown when over the weight limit | Working | An overloaded raider can't sprint. How much the weight slows is a setting; the default is the official servers' value. Stamina also recharges more slowly, by the same amount for every value from 1 to 90; only 0 turns that off. The weight skills are applied, but not yet shown in a live run. |
| <a id="content-root-0-0-5"></a>Fall damage | Working | Crash pads and the fall-damage armor modifier are not applied. The fall skills are, but not yet shown in a live run, and neither are falls while down or on a hook's rope. |
| <a id="content-root-0-0-6"></a>Being knocked back | Present | Blasts, landings and rams of ARCs push raiders back, and a hard push makes them drop what they carry in both hands. Not yet shown in a live run. |
| <a id="content-root-0-0-7"></a>Bridges that move | Working | Raiders lower and raise the bridges of Stella Montis and the Dam with the levers beside them; those of the Dam are not yet shown in a live run. Items and ARCs only stay up on one that lies flat. ARCs on foot don't cross those of the Dam. How soon a lever can be pulled again is a guess. |
| <a id="content-root-0-0-8"></a>Lifts | Present | Raiders send the lifts of the maps up and down with the button on the platform or the one at its foot, and ride along; not yet shown in a live run. Items and ARCs only stay on one that stands still, which is a guess. The two damaged lifts of Riven Tides, which have to be repaired first, and the two lifts for cargo on the Spaceport are missing. |
| <a id="content-root-0-0-9"></a>Power stations | Working | A fuel cell or a crate put into a power station gives its doors power, on Stella Montis, the Dam and the Blue Gate. The big ones take three. The three fuse boxes of the Blue Gate's Ancient Fort open their door together; the stations of Stella Montis and the Dam are not yet shown in a live run. Whether the doors of Stella Montis and the Dam get power at the last cell or once the hatch is shut isn't known. Stations that power something other than doors, such as on Riven Tides, do nothing yet. |
| <a id="content-root-0-0-10"></a>Hidden door buttons | Present | Four buttons around the Blue Gate's Raider's Refuge, each at another place in every raid, open the hatch of its cellar once all are pressed; the lamps beside it count them. Not yet shown in a live run. The buttons of other puzzles do nothing yet. |
| <a id="content-root-0-0-11"></a>Birds | Present | Flocks of birds fly away from raiders who come near and come back later, for everyone in the raid; not yet shown in a live run. Landings and other big impacts don't scare them yet. Pendola Pass and Stella Montis have none. |

<a id="content-root-0-1"></a>

## Raid flow

| Content | Status | Details |
| --- | --- | --- |
| <a id="content-root-0-1-0"></a>Matchmaking | Working | The Dam, Buried City, Spaceport, Pendola Pass, Blue Gate and Stella Montis were played in live runs so far. |
| <a id="content-root-0-1-1"></a>Free loadout | Present | A raid with a free kit instead of the own loadout, which stays as it is. The eight kits are those the wiki lists. That all are equally likely is a guess, and so is that extracted items which don't fit in the stash are lost. Map conditions that don't allow free loadouts don't refuse them yet. Not yet shown in a live run. |
| <a id="content-root-0-1-2"></a>Spawning in | Working | Party spawns need more testing. |
| <a id="content-root-0-1-3"></a>Map bounds | Working | The snap hook and ziplines at the edge are untested, and nothing happens to a player who gets past the walls. |
| <a id="content-root-0-1-4"></a>Extraction | Working | Elevators, Raider Hatches, metros, airshafts and the MultiProbe capsules of Pendola Pass. The character in a capsule now faces it and leans over with it as it flies off, which is not yet shown in a live run. Broken elevators are missing. |
| <a id="content-root-0-1-5"></a>Surrender | Working | The character is killed where it stands and leaves a body. |
| <a id="content-root-0-1-6"></a>Disconnects | Working | Other players still see the leaver's animations running. A player dropped by an error in the server's own update of them (not in handling a packet they sent, nor for something that cannot be sent to them) keeps what they still carry of the items they brought in and everything in the Safe Pocket, unless they are downed; not yet shown in a live run. A second client of a player who is in the raid is refused until the first one has been silent for 5 seconds. |
| <a id="content-root-0-1-7"></a>Rejoining a raid | Present | A player whose connection broke gets back into the raid as long as it still holds their place, by queueing for the same raid again. The game's own offer to rejoin is missing. Not yet shown in a live run. |
| <a id="content-root-0-1-8"></a>Downed state and revives | Working | Downed players crawl, bleed out, fire their flare and can be knocked out, but letting go of the key doesn't cancel a knockout yet. Revives by squadmates and with defibrillators are not yet shown in a live run, nor that an ARC stops fighting a raider who goes down but stays alert for about 40 seconds. |
| <a id="content-root-0-1-9"></a>Death | Working | The round ends as lost (the Safe Pocket is kept), and the body stays for other players to loot. The loadout page afterwards should show what the player brought and what they keep, but that has not yet been seen in a live run. |
| <a id="content-root-0-1-10"></a>End-of-raid results | Working | Sent at the end of a raid, with the experience it gave. In an earlier live run the screen didn't appear after one of two raids. The experience page is right, and so is the journey, with the map, the player's way, what happened on it and how the raid ended, after an extraction as well as after a death. The loadout page gets what the player brought and what came home, but that has not yet been seen in a live run. The quest progress stays empty. |
| <a id="content-root-0-1-11"></a>Raid timer | Working | Counts the raid down with its voice lines, shuts the ways out down one by one and ends the raid. How long a called elevator holds off the end is a setting, not the game's own value. |
| <a id="content-root-0-1-12"></a>Distant landings | Working | The three big ARC landings of the last minutes and the smoke column on the horizon. The lights that cross the sky at the start and a few minutes later are in but not yet seen in a live run. |
| <a id="content-root-0-1-13"></a>Weather | Present | Raids draw one of their map's weathers; not yet checked in a live run. |

<a id="content-root-0-2"></a>

## Map conditions

| Content | Status | Details |
| --- | --- | --- |
| <a id="content-root-0-2-0"></a>Raids under a map condition | Working | A map offers its conditions in the menu, each with a queue of its own, and the raid runs by the condition's rules: length, extraction points, ARCs, loot, places and light. ARCs that are missing in ARES are missing there too. Raids under several conditions were played in live runs; that raids keep to all of these rules is not yet shown in a live run. The game files don't say when a condition comes: the hours follow the timetable players have worked out, and content/map-conditions.json can change them. When Redirection comes is a guess. |
| <a id="content-root-0-2-1"></a>Night Raid | Present | A raid at night with two extraction points, no Raider Hatches and its own ARCs. The loot is that of a regular raid, a little less on Blue Gate. Bringing a free loadout is not refused. |
| <a id="content-root-0-2-2"></a>Cold Snap | Present | Raiders cool outdoors, lose health below a certain temperature and warm up indoors. There are more fruit baskets, snow piles to search and candleberries to pick. What the snow piles hold, how many bushes there are and when exactly the damage stops indoors are guesses. |
| <a id="content-root-0-2-3"></a>Snowblind | Present | The cold of the storm, the sight and sound of its wind, and snow piles to search. What the snow piles hold is a guess. The Storm Huts are there with their loot but stay closed: nothing opens them yet. The wind's push on raiders and the Queen are missing. |
| <a id="content-root-0-2-4"></a>Lush Blooms | Present | More fruit baskets to search. The ARCs are those of a regular raid. The additional raider backpacks are missing. |
| <a id="content-root-0-2-5"></a>Bird City | Present | The additional ziplines of Buried City, shot out by launchers; not yet shown in a live run. There are more bird nests to search than in a regular raid; how many more is a guess. Buried City has 35 more flocks of birds, which fly away from raiders. |
| <a id="content-root-0-2-6"></a>Harvester | Present | Its ARCs, with the loot of a regular raid. The Harvester's doors are held open and close by themselves, and its lockers can be breached and searched. Its core vents, takes power cells, and opens for looting once its weak points are shot. What is in the lockers and the core is inferred, and so is the experience for a power cell; searching gives none, because the game files name none for it. The core's shockwave is missing. The Queen is there, walks, lobs grenades, fires lasers, stomps and lets out shockwaves, not yet seen in a live run. |
| <a id="content-root-0-2-7"></a>Matriarch | Present | Its ARCs, with the loot of a regular raid. The Matriarch walks, stomps, fires homing missiles, shields herself and calls other ARCs; her gas, flashbangs and smoke are missing. That she and the condition's other ARCs are on the map by themselves is not yet seen in a live run. |
| <a id="content-root-0-2-8"></a>ARC Frigate | Working | Its length, ARCs and open rooms, without the raider containers of a regular raid. The Dam, Buried City and Pendola Pass have wrecks to search. The Frigate comes down over one of the map's places a minute into the raid and stays there. On its way it opens a hole in the clouds, with a sound and a shake of the camera; that the hole opens a second before the ship reaches the underside of the clouds is inferred. Once it has come down, its cannon shells raiders in the open below it, raiders can stand and walk on it and inside it, and the wind that comes and goes behind its eight exhausts pushes them. Not yet seen in a live run: that it stops ARCs and shots, and that Snitches under it call no other ARCs. That raiders feel the wind from when the ship has come down is a guess. Raiders aboard breach the shields of its power cores and destroy them with shots, blows and explosions; a core that goes out opens the hatches it is wired to and shuts down the exhaust it feeds, if any. None of that is yet seen in a live run, and how far the noise of it carries is a guess. The shells that turn around fourteen of the shields stand still for ARC shots, for energy shotguns and for raiders who walk into them. The loot containers aboard can be searched and seven of the eleven inner doors open for raiders, not yet seen in a live run either. Three raiders at its controls at once raise the central core with its four shields; once all six cores are out, the gate to the cargo hold opens. Not yet seen in a live run; how far the controls get while only one or two raiders are at them, and that those shields take damage before the core is up, are guesses. While it rises, only raiders' bullets hurt them. The turrets that come up with the core, the bridge switches, what is in the cargo hold, the vents, its crew and the Couriers that carry raiders aboard are missing. |
| <a id="content-root-0-2-9"></a>Hurricane | Present | Its ARCs, with the loot of a regular raid, and the wind, which comes and goes, pushes raiders outdoors and wears down their shields. ARCs see and hear less in it, by how much is a guess and not yet shown in a live run. It does not push what is thrown. |
| <a id="content-root-0-2-10"></a>Electromagnetic Storm | Present | Three extraction points, no Raider Hatches and its ARCs. The loot is that of a regular raid, on the Dam without its raider containers. Lightning strikes raiders and ARCs and leaves Fossilized Lightning, whose glow is missing. ARCs near a strike are stunned, for how long is a guess and not yet shown in a live run. Where a storm stands and whom its strikes go for are partly guesses. |
| <a id="content-root-0-2-11"></a>Launch Tower Loot | Present | The loot of the launch towers. A fuel cell in a tower's generator and a pull at its switch give the tower's doors power, and they open by themselves. That nobody can breach them before that and how long the switch moves are inferred. The box on each roof can be turned on once: an alarm sounds, three waves of ARCs come, and after a minute it opens. When exactly the ARCs come, how far they hear the alarm and what is inside are guesses. |
| <a id="content-root-0-2-12"></a>Hidden Bunker | Present | A longer raid. Each raid has one antenna per direction, and once all four are activated the bunker opens and everyone is told. ARCs come for whoever requests a connection, and Fireballs for whoever starts a download at one of the eight consoles inside. Retrieving the data gives a little experience, and counts for no quest yet. The amount, when the ARCs come, that the doors open by themselves all together, when a download fails and who may use a console again are inferred. |
| <a id="content-root-0-2-13"></a>Locked Gate | Present | A longer raid with the gate closed and the loot behind it. Eight printers give the codes of four places, and once all four are entered at the consoles the gate opens. That a printer gives the code of its own place, when a console takes it and when a printer works again are inferred. The mines are missing. |
| <a id="content-root-0-2-14"></a>Close Scrutiny | Present | Open rooms, Surveyors and its loot. ARCs bring extractors down one after another, whose hatches open in turn. Breaching one calls ARCs, stops its rocket and gives loot. The place each lands at, the order of the hatches, when the ARCs come, what is behind a hatch and how long the extractor takes to shut down are inferred. Landing hurts nobody yet, and the Vaporizers are missing. An extractor stops bullets, sight and ARCs, flying or walking; walking ones are not yet shown in a live run. |
| <a id="content-root-0-2-15"></a>Redirection | Present | Its ARCs. Panels open one after another and give an Emperor Beacon each, which calls a drop with loot. Which panel comes next, what the called ARCs do and what is in a drop are guesses. Debris comes down before a drop, and its large pieces hold loot. The map shows the panels, and the compass those that are open; that the compass shows only those is a guess. The debris that falls elsewhere on the map is missing. The beacons and the panels' markers are not yet shown in a live run. |
| <a id="content-root-0-2-16"></a>Uncovered Caches | Not implemented | Not in the menu: the raider caches that destroy themselves are missing, and without them it is a plain raid. |
| <a id="content-root-0-2-17"></a>Prospecting Probes | Present | The ARCs and the loot of a regular raid, a little less loot on Blue Gate, and ARC Probes that come down one after another, some with better loot. Raiders breach one, which is loud and may call ARCs, then anyone can search it; one nobody breaches takes off again. When its states change, how far ARCs hear it, how they come and what is inside are guesses. A probe that lands hurts nobody yet. Not yet shown in a live run. |
| <a id="content-root-0-2-18"></a>Husk Graveyard | Not implemented | Not in the menu: the husks that shock whoever searches them are missing, and without them it is a plain raid. |
| <a id="content-root-0-2-19"></a>Beachcombing | Present | One hour a day on Riven Tides, with loot buried at every place the map has for some; how much more than in a regular raid is a guess. The game itself no longer runs it. The detectors to loot and the extra birds its menu entry promises are missing. Covered by server-side tests only; not yet shown in a live run. Waiting on: [Raids under a map condition](core-mechanics.md#content-root-0-2-0), [Gadgets](core-mechanics.md#content-root-0-3-10). |
| <a id="content-root-0-2-20"></a>Ceasefire | Present | In the rotation on all seven maps. Players cannot hurt, burn or knock out each other; ARCs, falls and self-damage still hurt them. ARCs go on at downed players who crawl, until they lie still for some seconds; how many is an estimate. Covered by server-side tests only; not yet shown in a live run. Waiting on: [Raids under a map condition](core-mechanics.md#content-root-0-2-0), [PvP damage](core-mechanics.md#content-root-0-3-5). |

<a id="content-root-0-3"></a>

## Combat

| Content | Status | Details |
| --- | --- | --- |
| <a id="content-root-0-3-0"></a>Shooting | Working | Every firearm draws, aims, fires and reloads with its own ammunition and way of firing; of the amplified ones only the Bettina is shown in a live run. Raid works out recoil and spread as the client does, not yet shown in a live run, and does not check hits against them. A gun put away for the Raider Tool to open or search something comes back into the hands afterwards, not yet shown in a live run. |
| <a id="content-root-0-3-1"></a>Damaging ARCs | Working | Shown live on Wasp, Hornet, Firefly, Snitch, Rocketeer, Pop, Turret, Sentinel, Fireball, Tick, Comet, Shredder, Skulker, Leaper, Bully and Matriarch; the other ARCs take damage too, not yet shown in a live run. Launcher rounds hurt the legs and every other part of walking ARCs; that their explosions show is fixed, but not yet shown in a live run. How far bullets push the flying ones still needs tuning. |
| <a id="content-root-0-3-2"></a>ARC attacks on players | Working | Wasp, Hornet, Firefly, Rocketeer, Pop, Sentinel, Fireball, Tick, Shredder, Skulker, Leaper, Bastion, Bully, Turret and Comet. Surveyor, Spotter, Bombardier and Queen are built but not yet seen in a live run. The Matriarch fires homing missiles, stomps, shields herself and calls other ARCs; her gas, flashbangs and smoke are missing. After downing its target an ARC stops instead of searching for others. |
| <a id="content-root-0-3-3"></a>ARC spawning | Working | Raids fill the map with the ARCs that ARES has. Killed groups come back and drop in from the sky. Operators can also place ARCs by command. |
| <a id="content-root-0-3-4"></a>Looting ARC wrecks | Working | Every ARC, the big walking ones part by part. Of those, only the legs of a dead Matriarch are shown in a live run so far. The core of a dead one can be searched too, and the legs and armor a big one loses while it lives; neither is shown in a live run yet. What they hold is a guess operators can edit. Without experience for searching. |
| <a id="content-root-0-3-5"></a>PvP damage | Present | Bullets hurt, down and kill other players, squadmates included; not yet shown in a live run. |
| <a id="content-root-0-3-6"></a>Melee | Present | The Raider Tool swings, uses up stamina, is shown to other players and hurts ARCs and players it hits; untested in a live raid. Which part of an ARC it hits is not known, so its frame takes the damage. |
| <a id="content-root-0-3-7"></a>Carried objects | Present | Field crates, fuel cells and Harvester power cells stand where the map has them, are picked up, slow the raider down, keep them from fighting and are put down or thrown; other players see it, the reach for the object included. One dropped in a Harvester lies on its floor and can be picked up again. A supply depot takes a field crate and gives loot and experience for it; what is inside is a guess. Not yet shown in a live run. |
| <a id="content-root-0-3-8"></a>Throwables | Working | The Heavy Fuze Grenade can be thrown, bounces, rolls on after it lands and goes off after its time. The Light Impact Grenade, the Crude Explosives, the Snowball and the Volcanic Rock go off at what they hit first. The Showstopper stuns raiders and ARCs. Not yet shown in a live run: the Showstopper, the ones that go off at once, that a throw can be cancelled, and that they hurt players and ARCs, push them away and count for quests. Every other throwable can be carried, but not thrown. |
| <a id="content-root-0-3-9"></a>Deployables and traps | Working | Raiders put down the Explosive, Jolt, Pulse and Gas Mines, which go off when they are shot, or when a foe or an ARC comes near, which is not yet shown in a live run. Their owner, or others with a skill, can disarm them, which leaves the mine's item to pick up; this is not yet shown in a live run. Raiders put up barricades and ziplines. Traps are missing. |
| <a id="content-root-0-3-10"></a>Gadgets | Working | The Snap Hook, the Grappling Hook, the two cameras and the Powered Descender work. The two metal detectors can be used too, not yet shown in a live run. The others are missing. |
| <a id="content-root-0-3-11"></a>Healing and shield recharging | Almost complete | Waiting on: [Downed state and revives](core-mechanics.md#content-root-0-1-8). |
| <a id="content-root-0-3-12"></a>Fitting weapon mods | Working | Mods are fitted in the menu, work in raids and come home. In a raid they can be fitted, exchanged and taken off too; rounds that a smaller magazine doesn't hold go back to the carried ones, which is a guess. A dropped weapon keeps its mods, but they aren't drawn on it while it lies on the ground. |
| <a id="content-root-0-3-13"></a>Durability and repair | Working | Shields lose durability from hits, weapons from their shots, and gear is repaired in the Workshop or, with a skill, in raids. A setting makes all gear wear faster, slower or never. A shield whose durability runs out breaks in the middle of a fight, but its bar may stay on the screen, empty. That break, the repairs and the setting are not yet shown in a live run. |
| <a id="content-root-0-3-14"></a>Augment skills | Present | The skill of the worn augment works in raids for Health Regen, Health Regen++, Emergency Tourniquet, Anti-Tick Field, Emergency Adrenaline, Quickdraw and Cloud of Renewal, not yet shown in a live run. The others do nothing yet. |

<a id="content-root-0-4"></a>

## Loot & inventory

| Content | Status | Details |
| --- | --- | --- |
| <a id="content-root-0-4-0"></a>Loot containers | Done |  |
| <a id="content-root-0-4-1"></a>Loose loot | Done |  |
| <a id="content-root-0-4-2"></a>Dropping and picking up items | Working | Dropped items fall, bounce and come to rest on the ground. A picked-up item goes into a free weapon, shield or quick slot first where it belongs in one, which is not yet shown in a live run. Dropped items do not collide with each other, and the weapon in hand cannot be dropped. |
| <a id="content-root-0-4-3"></a>Inventory management | Working | Whole-stack moves, splitting and merging only. A gun can be unloaded from its menu, not yet shown in a live run; that rounds without room in the backpack fall to the ground is a guess. A player who has carried more than 128 different guns, usable items and stacks of them in one raid, split ones included, can be dropped from it. |
| <a id="content-root-0-4-4"></a>Locked rooms and keys | Working | The anti-exploit jets burn raiders caught inside a room that is still locked. |

<a id="content-root-0-5"></a>

## Economy

| Content | Status | Details |
| --- | --- | --- |
| <a id="content-root-0-5-0"></a>Traders | Almost complete | Waiting on: [Experience and levels](core-mechanics.md#content-root-0-6-0). |
| <a id="content-root-0-5-1"></a>Selling | Almost complete | Waiting on: [Experience and levels](core-mechanics.md#content-root-0-6-0), [Quests](core-mechanics.md#content-root-0-6-2). |
| <a id="content-root-0-5-2"></a>Recycling | Working | A full stash refuses it instead of overflowing. |
| <a id="content-root-0-5-3"></a>Recycling in raids | Present | A raider can take a whole stack apart in a raid for some of its materials, and gets mods and loaded rounds back; not yet shown in a live run. Repairs in raids need a skill. |
| <a id="content-root-0-5-4"></a>Crafting in raids | Present | Needs a skill, and more skills add recipes. The materials are taken when the craft is done, and an item without room in the inventory is dropped; not yet shown in a live run. |
| <a id="content-root-0-5-5"></a>Crafting | Working | Players craft at their Workshop stations and learn blueprints, and missing materials can be recycled and bought from traders in the same step. Recipes of the Research Station can't be used without an Outpost. |
| <a id="content-root-0-5-6"></a>Workshop upgrades | Working | Seven stations can be built and show up in the 3D workshop, and every one can be upgraded to its last level. The Gunsmith and other stations were upgraded in the game; a station changes its look once the workshop is opened again. |
| <a id="content-root-0-5-7"></a>Scrappy | Working | He gathers materials during raids, eats what he is fed, hands over his finds and can be upgraded. Each piece of food also brings an extra random item, which his screen doesn't show before it is in the stash; that is not yet shown in a live run. |
| <a id="content-root-0-5-8"></a>Stash upgrades | Working | The expedition and secret stashes are missing. |
| <a id="content-root-0-5-9"></a>Upgrading weapons | Working | Weapons are upgraded in the menu for materials. Shown live from level I to II; the higher levels are not yet shown in a live run. |

<a id="content-root-0-6"></a>

## Progression

| Content | Status | Details |
| --- | --- | --- |
| <a id="content-root-0-6-0"></a>Experience and levels | Working | Levels give skill points but no other rewards. Selling, crafting and searching destroyed ARCs give no experience. |
| <a id="content-root-0-6-1"></a>Skill tree | Working | Points can be spent in the menu and taken back for coins, and skills go into raids. The effects in raids are not yet shown in a live run. In raids 46 of the tree's 48 skills have an effect; Sure-Footed Scrambler can be unlocked but does nothing yet, and the game itself no longer applies Ready To Roll. |
| <a id="content-root-0-6-2"></a>Quests | Working | The 123 quests of the traders show in the menu in English, can be accepted and handed in, and give their rewards. Raids count goals for using objects, visiting places, damaging and destroying ARCs and breaking parts off them, pinging, healing, owning items and taking photos, and give raiders on a quest the prompts of its objects. The goals raids can't count yet, such as kills with something thrown, count as done. Used objects don't change yet: recordings stay silent. Shown live from accepting to handing in is one quest, Picking Up The Pieces, and goals of a second one were counted in raids. Daily, weekly, mastery, project and Outpost quests are missing. |
| <a id="content-root-0-6-3"></a>Feats | Not implemented |  |
| <a id="content-root-0-6-4"></a>Amplified research | Not implemented |  |
| <a id="content-root-0-6-5"></a>Expeditions | Not implemented |  |
| <a id="content-root-0-6-6"></a>Outpost | Not implemented |  |
| <a id="content-root-0-6-7"></a>Projects | Not implemented |  |
| <a id="content-root-0-6-8"></a>Trials | Not implemented |  |

<a id="content-root-0-7"></a>

## Multiplayer

| Content | Status | Details |
| --- | --- | --- |
| <a id="content-root-0-7-0"></a>Parties and squads | Working | Invites, joining, leaving, kicking, ready-up and queueing into one raid together work; restoring a party after a game restart is untested. |
| <a id="content-root-0-7-1"></a>Friends, blocking and online status | Working | Friend requests, accepting, declining, cancelling, removing, blocking and online status work, also from ARES-Launcher's Friends tab (except blocking); reporting a player is missing. |
| <a id="content-root-0-7-2"></a>Proximity voice | Working | Proximity voice in raids and party voice in the menu and in raids, through Host. |
| <a id="content-root-0-7-3"></a>Emotes | Working | Players play emotes with their sound, and other players see and hear them. A client that sends very many emotes at once is dropped from the raid. |
| <a id="content-root-0-7-4"></a>Pings and map markers | Present | Pings on places, ARCs, raiders and items, markers on the map and squadmates' answers reach the squad, and raiders nearby hear the lines meant for everyone; not yet shown in a live run. It is assumed that a ping on a dead raider has the icon and title of the downed raider of the tutorial, and that a ping goes when the ARC or item it is on is gone. |

<a id="content-root-0-8"></a>

## Account

| Content | Status | Details |
| --- | --- | --- |
| <a id="content-root-0-8-0"></a>Accounts and sign-in | Working | Operators create accounts; players sign in through ARES-Launcher. |
| <a id="content-root-0-8-1"></a>Customization | Working | No character creator. |
| <a id="content-root-0-8-2"></a>Store | Not implemented |  |
| <a id="content-root-0-8-3"></a>Reward Pass | Not implemented |  |
| <a id="content-root-0-8-4"></a>Codex | Not implemented |  |
| <a id="content-root-0-8-5"></a>Mail | Not implemented |  |

<a id="content-root-0-9"></a>

## Anti-cheat

| Content | Status | Details |
| --- | --- | --- |
| <a id="content-root-0-9-0"></a>Movement validation | Present | The server follows how every player moves, and a client can't act faster than the raid's clock. Whatever goes faster or farther than a raider can is only noted for operators, not refused. |
| <a id="content-root-0-9-1"></a>Shot validation | Present | A hit only counts for a shot the server saw fired, and the server works out the damage. Aim, spread, distance and walls in between are not checked yet. |
| <a id="content-root-0-9-2"></a>Connection security | Working | Only players who signed in and have a place in a raid can connect to it, each with a secret of their own. A password never leaves the player's computer. |
