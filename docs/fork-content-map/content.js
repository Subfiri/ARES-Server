/* Content labels, implementation states and player-visible support notes. */
globalThis.AresContent = {
  "name": "Subfiri/ARES-Server fork",
  "children": [
    {
      "name": "Core mechanics",
      "children": [
        {
          "name": "Movement",
          "children": [
            {
              "name": "Walking, sprinting, crouching, sliding, jumping",
              "id": "movement",
              "status": "working",
              "note": "Sprinting, jumping, sliding, rolling and vaulting use up stamina, which recharges and leaves an exhausted raider unable to sprint. The skills that change stamina are not yet shown in a live run. It is assumed that sprinting out of a heavy landing costs stamina from the same moment as out of a roll, and that a dead raider's stamina stands still. A raider sometimes gets stuck floating until they dodge roll; the cause isn't known yet."
            },
            {
              "name": "Climbing ladders",
              "id": "ladders",
              "status": "done",
              "note": "Sprinting up a ladder now uses up stamina, which is untested in a live raid."
            },
            {
              "name": "Dodge rolls and vaults",
              "id": "dodge-vault",
              "status": "working",
              "note": "Exhausted raiders roll shorter, which was shown live, and vault slower, and heavy loads do the same; the vault and the loads are untested in a live raid, and so is jumping or dropping off a vault. A vault the server does not find itself costs no stamina, which is an assumption."
            },
            {
              "name": "Riding ziplines",
              "id": "ziplines",
              "status": "working",
              "note": "The map's own ziplines. The launchers on the maps have their zipline from the start or shoot it out once a raider activates them, and it stays for the rest of the raid; not yet shown in a live run. Raiders put up their own with the Zipline item and ride it."
            },
            {
              "name": "Slowdown when over the weight limit",
              "id": "encumbrance",
              "status": "working",
              "note": "An overloaded raider can't sprint. How much the weight slows is a setting; the default is the official servers' value. Stamina also recharges more slowly, by the same amount for every value from 1 to 90; only 0 turns that off. The weight skills are applied, but not yet shown in a live run."
            },
            {
              "name": "Fall damage",
              "id": "fall-damage",
              "status": "working",
              "note": "Merged PR #99 (3dd0ded2): fall-damage modifiers wired into Raid world; live raid test pending."
            },
            {
              "name": "Being knocked back",
              "status": "present",
              "note": "Blasts, landings and rams of ARCs push raiders back, and a hard push makes them drop what they carry in both hands. Not yet shown in a live run."
            },
            {
              "name": "Bridges that move",
              "id": "bridges",
              "status": "working",
              "note": "Raiders lower and raise the bridges of Stella Montis and the Dam with the levers beside them; those of the Dam are not yet shown in a live run. Items and ARCs only stay up on one that lies flat. ARCs on foot don't cross those of the Dam. How soon a lever can be pulled again is a guess."
            },
            {
              "name": "Lifts",
              "id": "lifts",
              "status": "working",
              "note": "Merged upstream #133 (in fork/main 6c543ec4): map lifts and moving platforms."
            },
            {
              "name": "Power stations",
              "id": "power-stations",
              "status": "working",
              "note": "A fuel cell or a crate put into a power station gives its doors power, on Stella Montis, the Dam and the Blue Gate. The big ones take three. The three fuse boxes of the Blue Gate's Ancient Fort open their door together; the stations of Stella Montis and the Dam are not yet shown in a live run. Whether the doors of Stella Montis and the Dam get power at the last cell or once the hatch is shut isn't known. Stations that power something other than doors, such as on Riven Tides, do nothing yet."
            },
            {
              "name": "Hidden door buttons",
              "id": "hidden-buttons",
              "status": "present",
              "note": "Four buttons around the Blue Gate's Raider's Refuge, each at another place in every raid, open the hatch of its cellar once all are pressed; the lamps beside it count them. Not yet shown in a live run. The buttons of other puzzles do nothing yet."
            },
            {
              "name": "Birds",
              "id": "birds",
              "status": "present",
              "note": "Flocks of birds fly away from raiders who come near and come back later, for everyone in the raid; not yet shown in a live run. Landings and other big impacts don't scare them yet. Pendola Pass and Stella Montis have none."
            }
          ]
        },
        {
          "name": "Raid flow",
          "children": [
            {
              "name": "Matchmaking",
              "id": "matchmaking",
              "status": "working",
              "note": "The Dam, Buried City, Spaceport, Pendola Pass, Blue Gate and Stella Montis were played in live runs so far."
            },
            {
              "name": "Free loadout",
              "id": "free-loadout",
              "status": "present",
              "note": "A raid with a free kit instead of the own loadout, which stays as it is. The eight kits are those the wiki lists. That all are equally likely is a guess, and so is that extracted items which don't fit in the stash are lost. Map conditions that don't allow free loadouts don't refuse them yet. Not yet shown in a live run."
            },
            {
              "name": "Spawning in",
              "id": "spawning",
              "status": "working",
              "note": "Party spawns need more testing."
            },
            {
              "name": "Map bounds",
              "id": "map-bounds",
              "status": "working",
              "note": "The snap hook and ziplines at the edge are untested, and nothing happens to a player who gets past the walls."
            },
            {
              "name": "Extraction",
              "id": "extraction",
              "status": "working",
              "note": "Elevators, Raider Hatches, metros, airshafts and the MultiProbe capsules of Pendola Pass. The character in a capsule now faces it and leans over with it as it flies off, which is not yet shown in a live run. Broken elevators are missing."
            },
            {
              "name": "Surrender",
              "id": "surrender",
              "status": "working",
              "note": "The character is killed where it stands and leaves a body."
            },
            {
              "name": "Disconnects",
              "id": "disconnects",
              "status": "working",
              "note": "Other players still see the leaver's animations running. A player dropped by an error in the server's own update of them (not in handling a packet they sent, nor for something that cannot be sent to them) keeps what they still carry of the items they brought in and everything in the Safe Pocket, unless they are downed; not yet shown in a live run. A second client of a player who is in the raid is refused until the first one has been silent for 5 seconds."
            },
            {
              "name": "Rejoining a raid",
              "id": "rejoin",
              "status": "present",
              "note": "A player whose connection broke gets back into the raid as long as it still holds their place, by queueing for the same raid again. The game's own offer to rejoin is missing. Not yet shown in a live run."
            },
            {
              "name": "Downed state and revives",
              "id": "downed-revive",
              "status": "working",
              "note": "Merged PR #99 (3dd0ded2): cancels knockout hold on key release in Raid; live raid test pending."
            },
            {
              "name": "Death",
              "id": "death",
              "status": "working",
              "note": "Fork PR #34 (in wave3/full-sync-base 6196c32c): defeat inventory snapshot; PR #33 keeps installed mods on looted body weapons."
            },
            {
              "name": "End-of-raid results",
              "id": "raid-results",
              "status": "working",
              "note": "Fork PR #34 (in wave3/full-sync-base 6196c32c): real post-raid journey summary and defeat inventory snapshot."
            },
            {
              "name": "Raid timer",
              "id": "raid-timer",
              "status": "working",
              "note": "Counts the raid down with its voice lines, shuts the ways out down one by one and ends the raid. How long a called elevator holds off the end is a setting, not the game's own value."
            },
            {
              "name": "Distant landings",
              "id": "distant-landings",
              "status": "working",
              "note": "The three big ARC landings of the last minutes and the smoke column on the horizon. The lights that cross the sky at the start and a few minutes later are in but not yet seen in a live run."
            },
            {
              "name": "Weather",
              "id": "weather",
              "status": "present",
              "note": "Raids draw one of their map's weathers; not yet checked in a live run."
            }
          ]
        },
        {
          "name": "Map conditions",
          "children": [
            {
              "name": "Raids under a map condition",
              "id": "map-conditions",
              "status": "working",
              "note": "A map offers its conditions in the menu, each with a queue of its own, and the raid runs by the condition's rules: length, extraction points, ARCs, loot, places and light. ARCs that are missing in ARES are missing there too. Raids under several conditions were played in live runs; that raids keep to all of these rules is not yet shown in a live run. The game files don't say when a condition comes: the hours follow the timetable players have worked out, and content/map-conditions.json can change them. When Redirection comes is a guess."
            },
            {
              "name": "Night Raid",
              "status": "present",
              "note": "A raid at night with two extraction points, no Raider Hatches and its own ARCs. The loot is that of a regular raid, a little less on Blue Gate. Bringing a free loadout is not refused."
            },
            {
              "name": "Cold Snap",
              "status": "present",
              "note": "Raiders cool outdoors, lose health below a certain temperature and warm up indoors. There are more fruit baskets, snow piles to search and candleberries to pick. What the snow piles hold, how many bushes there are and when exactly the damage stops indoors are guesses."
            },
            {
              "name": "Snowblind",
              "status": "present",
              "note": "The cold of the storm, the sight and sound of its wind, and snow piles to search. What the snow piles hold is a guess. The Storm Huts are there with their loot but stay closed: nothing opens them yet. The wind's push on raiders and the Queen are missing."
            },
            {
              "name": "Lush Blooms",
              "status": "present",
              "note": "More fruit baskets to search. The ARCs are those of a regular raid. The additional raider backpacks are missing."
            },
            {
              "name": "Bird City",
              "status": "present",
              "note": "The additional ziplines of Buried City, shot out by launchers; not yet shown in a live run. There are more bird nests to search than in a regular raid; how many more is a guess. Buried City has 35 more flocks of birds, which fly away from raiders."
            },
            {
              "name": "Harvester",
              "status": "present",
              "note": "Its ARCs, with the loot of a regular raid. The Harvester's doors are held open and close by themselves, and its lockers can be breached and searched. Its core vents, takes power cells, and opens for looting once its weak points are shot. What is in the lockers and the core is inferred, and so is the experience for a power cell; searching gives none, because the game files name none for it. The core's shockwave is missing. The Queen is there, walks, lobs grenades, fires lasers, stomps and lets out shockwaves, not yet seen in a live run."
            },
            {
              "name": "Matriarch",
              "status": "working",
              "note": "Upstream PRs #751/#756: gas, flashbang, and smoke definitions & state machines."
            },
            {
              "name": "ARC Frigate",
              "status": "working",
              "note": "Its length, ARCs and open rooms, without the raider containers of a regular raid. The Dam, Buried City and Pendola Pass have wrecks to search. The Frigate comes down over one of the map's places a minute into the raid and stays there. On its way it opens a hole in the clouds, with a sound and a shake of the camera; that the hole opens a second before the ship reaches the underside of the clouds is inferred. Once it has come down, its cannon shells raiders in the open below it, raiders can stand and walk on it and inside it, and the wind that comes and goes behind its eight exhausts pushes them. Not yet seen in a live run: that it stops ARCs and shots, and that Snitches under it call no other ARCs. That raiders feel the wind from when the ship has come down is a guess. Raiders aboard breach the shields of its power cores and destroy them with shots, blows and explosions; a core that goes out opens the hatches it is wired to and shuts down the exhaust it feeds, if any. None of that is yet seen in a live run, and how far the noise of it carries is a guess. The shells that turn around fourteen of the shields stand still for ARC shots, for energy shotguns and for raiders who walk into them. The loot containers aboard can be searched and the eleven inner doors open for raiders, four of them once their weak points are destroyed, not yet seen in a live run either. Three raiders at its controls at once raise the central core with its four shields; once all six cores are out, the gate to the cargo hold opens. Not yet seen in a live run; how far the controls get while only one or two raiders are at them, and that those shields take damage before the core is up, are guesses. While it rises, only raiders' bullets hurt them. The turrets that come up with the core, the bridge switches, what is in the cargo hold, the vents, its crew and the Couriers that carry raiders aboard are missing."
            },
            {
              "name": "Hurricane",
              "status": "present",
              "note": "Its ARCs, with the loot of a regular raid, and the wind, which comes and goes, pushes raiders outdoors and wears down their shields. ARCs see and hear less in it, by how much is a guess and not yet shown in a live run. It does not push what is thrown."
            },
            {
              "name": "Electromagnetic Storm",
              "status": "present",
              "note": "Three extraction points, no Raider Hatches and its ARCs. The loot is that of a regular raid, on the Dam without its raider containers. Lightning strikes raiders and ARCs and leaves Fossilized Lightning, whose glow is missing. ARCs near a strike are stunned, for how long is a guess and not yet shown in a live run. Where a storm stands and whom its strikes go for are partly guesses."
            },
            {
              "name": "Launch Tower Loot",
              "status": "present",
              "note": "The loot of the launch towers. A fuel cell in a tower's generator and a pull at its switch give the tower's doors power, and they open by themselves. That nobody can breach them before that and how long the switch moves are inferred. The box on each roof can be turned on once: an alarm sounds, three waves of ARCs come, and after a minute it opens. When exactly the ARCs come, how far they hear the alarm and what is inside are guesses."
            },
            {
              "name": "Hidden Bunker",
              "status": "present",
              "note": "A longer raid. Each raid has one antenna per direction, and once all four are activated the bunker opens and everyone is told. ARCs come for whoever requests a connection, and Fireballs for whoever starts a download at one of the eight consoles inside. Retrieving the data gives a little experience, and counts for no quest yet. The amount, when the ARCs come, that the doors open by themselves all together, when a download fails and who may use a console again are inferred."
            },
            {
              "name": "Locked Gate",
              "status": "present",
              "note": "A longer raid with the gate closed and the loot behind it. Eight printers give the codes of four places, and once all four are entered at the consoles the gate opens. That a printer gives the code of its own place, when a console takes it and when a printer works again are inferred. The mines are missing."
            },
            {
              "name": "Close Scrutiny",
              "status": "present",
              "note": "Open rooms, Surveyors and its loot. ARCs bring extractors down one after another, whose hatches open in turn. Breaching one calls ARCs, stops its rocket and gives loot. The place each lands at, the order of the hatches, when the ARCs come, what is behind a hatch and how long the extractor takes to shut down are inferred. Landing hurts nobody yet, and the Vaporizers are missing. An extractor stops bullets, sight and ARCs, flying or walking; walking ones are not yet shown in a live run."
            },
            {
              "name": "Redirection",
              "status": "present",
              "note": "Its ARCs. Panels open one after another and give an Emperor Beacon each, which calls a drop with loot. Which panel comes next, what the called ARCs do and what is in a drop are guesses. Debris comes down before a drop, and its large pieces hold loot. The map shows the panels, and the compass those that are open; that the compass shows only those is a guess. The debris that falls elsewhere on the map is missing. The beacons and the panels' markers are not yet shown in a live run."
            },
            {
              "name": "Uncovered Caches",
              "status": "working",
              "note": "Upstream PR #127: Uncovered Caches condition and unstable cache lifecycle."
            },
            {
              "name": "Prospecting Probes",
              "status": "present",
              "note": "The ARCs and the loot of a regular raid, a little less loot on Blue Gate, and ARC Probes that come down one after another, some with better loot. Raiders breach one, which is loud and may call ARCs, then anyone can search it; one nobody breaches takes off again. When its states change, how far ARCs hear it, how they come and what is inside are guesses. A probe that lands hurts nobody yet. Not yet shown in a live run."
            },
            {
              "name": "Husk Graveyard",
              "status": "working",
              "note": "Fork branch feat/husk-graveyard (1ef8902b, upstream #124): Husk Graveyard condition with stunning husk discharges wired via CrashedArcs."
            },
            {
              "name": "Beachcombing",
              "status": "present",
              "note": "One hour a day on Riven Tides, with loot buried at every place the map has for some; how much more than in a regular raid is a guess. The game itself no longer runs it. The detectors to loot and the extra birds its menu entry promises are missing. Covered by server-side tests only; not yet shown in a live run.",
              "waitingOn": [
                "map-conditions",
                "gadgets"
              ]
            },
            {
              "name": "Ceasefire",
              "status": "present",
              "note": "In the rotation on all seven maps. Players cannot hurt, burn or knock out each other; ARCs, falls and self-damage still hurt them. ARCs go on at downed players who crawl, until they lie still for some seconds; how many is an estimate. Covered by server-side tests only; not yet shown in a live run.",
              "waitingOn": [
                "map-conditions",
                "pvp"
              ]
            }
          ]
        },
        {
          "name": "Combat",
          "children": [
            {
              "name": "Shooting",
              "id": "shooting",
              "status": "working",
              "note": "Every firearm draws, aims, fires and reloads with its own ammunition and way of firing; of the amplified ones only the Bettina is shown in a live run. Raid works out recoil and spread as the client does, not yet shown in a live run, and does not check hits against them. A gun put away for the Raider Tool to open or search something comes back into the hands afterwards, not yet shown in a live run."
            },
            {
              "name": "Damaging ARCs",
              "id": "arc-damage",
              "status": "working",
              "note": "Shown live on Wasp, Hornet, Firefly, Snitch, Rocketeer, Pop, Turret, Sentinel, Fireball, Tick, Comet, Shredder, Skulker, Leaper, Bully and Matriarch; the other ARCs take damage too, not yet shown in a live run. Launcher rounds hurt the legs and every other part of walking ARCs; that their explosions show is fixed, but not yet shown in a live run. How far bullets push the flying ones still needs tuning."
            },
            {
              "name": "ARC attacks on players",
              "id": "arc-attacks",
              "status": "working",
              "note": "Wasp, Hornet, Firefly, Rocketeer, Pop, Sentinel, Fireball, Tick, Shredder, Skulker, Leaper, Bastion, Bully, Turret and Comet. Surveyor, Spotter, Bombardier and Queen are built but not yet seen in a live run. The Matriarch fires homing missiles, stomps, shields herself and calls other ARCs; her gas, flashbangs and smoke are missing. After downing its target an ARC stops instead of searching for others. That bullets show their impact on the player they hit is not yet shown in a live run."
            },
            {
              "name": "ARC spawning",
              "id": "arc-spawning",
              "status": "working",
              "note": "Raids fill the map with the ARCs that ARES has. Killed groups come back and drop in from the sky. Operators can also place ARCs by command."
            },
            {
              "name": "Looting ARC wrecks",
              "id": "arc-wrecks",
              "status": "working",
              "note": "Every ARC, the big walking ones part by part. Of those, the core and legs of a Leaper and the legs of a dead Matriarch are shown in a live run so far. The core of a dead Matriarch can be searched too, and the legs and armor a big one loses while it lives; neither is shown in a live run yet. What they hold is a guess operators can edit. Without experience for searching."
            },
            {
              "name": "PvP damage",
              "id": "pvp",
              "status": "present",
              "note": "Bullets hurt, down and kill other players, squadmates included; not yet shown in a live run."
            },
            {
              "name": "Melee",
              "id": "melee",
              "status": "done",
              "note": "The Raider Tool swings, uses up stamina, is shown to other players and hurts ARCs (applying hits to the struck hull part via PR #247, falling back to the frame for ARCs without a hull) and players it hits. Hits on players, struck-part hits, and what others see of a swing are not yet shown in a live run."
            },
            {
              "name": "Carried objects",
              "id": "carrying",
              "status": "present",
              "note": "Field crates, fuel cells and Harvester power cells stand where the map has them, are picked up, slow the raider down, keep them from fighting and are put down or thrown; other players see it, the reach for the object included. One dropped in a Harvester lies on its floor and can be picked up again. A supply depot takes a field crate and gives loot and experience for it; what is inside is a guess. Not yet shown in a live run."
            },
            {
              "name": "Throwables",
              "id": "throwables",
              "status": "working",
              "note": "Merged upstream #129 (impact throwables & blast pushback) + fork PRs #38 (smoke/stun/incendiary), #45 (TaggingGrenade/TetherGrenade), #49 (Trigger 'Nade), #52 (TaggingComponent highlight RPC, c85056af), and #54 (Seeker/Wolfpack cluster rockets, 6218a2f6)."
            },
            {
              "name": "Deployables and traps",
              "id": "deployables",
              "status": "working",
              "note": "Merged upstream #748 (barricades) & #752 (ziplines) + fork PRs #141/#749/#753/#755/#758/#759/#762/#763/#764/#767/#772."
            },
            {
              "name": "Gadgets",
              "id": "gadgets",
              "status": "working",
              "note": "The Snap Hook, the Grappling Hook, the two cameras and the Powered Descender work. The two metal detectors can be used too, not yet shown in a live run. The others are missing."
            },
            {
              "name": "Healing and shield recharging",
              "id": "healing",
              "status": "almost",
              "note": "With their secondary use, healing and stamina items work on another raider in front, also one of another squad. That is shown for the Vita Spray only; for the others it is not yet shown in a live run. Recharging another raider's shield and stopping a downed one from bleeding out are missing.",
              "waitingOn": [
                "downed-revive"
              ]
            },
            {
              "name": "Fitting weapon mods",
              "id": "weapon-mods",
              "status": "done",
              "note": "Mods are fitted in the menu, work in raids and come home. In a raid they can be fitted, exchanged and taken off too; rounds that a smaller magazine doesn't hold go back to the carried ones, which is a guess. Dropped weapons keep their mods and replicate their mod visuals on the ground (PR #246; not yet shown in a live run)."
            },
            {
              "name": "Durability and repair",
              "id": "durability",
              "status": "working",
              "note": "Shields lose durability from hits, weapons from their shots, and gear is repaired in the Workshop or, with a skill, in raids. A setting makes all gear wear faster, slower or never. A shield whose durability runs out breaks in the middle of a fight, but its bar may stay on the screen, empty. That break, the repairs and the setting are not yet shown in a live run."
            },
            {
              "name": "Augment skills",
              "id": "augment-skills",
              "status": "working",
              "note": "Merged upstream #429 (Running Repair) & #754 (Cloud of Renewal) + fork PR #48 (1ce14699: Emergency Smoke lethal/DBNO shield break & quickswitch fix)."
            }
          ]
        },
        {
          "name": "Loot & inventory",
          "children": [
            {
              "name": "Loot containers",
              "id": "loot-containers",
              "status": "done"
            },
            {
              "name": "Loose loot",
              "id": "loose-loot",
              "status": "done"
            },
            {
              "name": "Dropping and picking up items",
              "id": "dropping",
              "status": "working",
              "note": "Dropped items fall, bounce and come to rest on the ground. A picked-up item goes into a free weapon, shield or quick slot first where it belongs in one, which is not yet shown in a live run. Dropped items do not collide with each other, and the weapon in hand cannot be dropped."
            },
            {
              "name": "Inventory management",
              "id": "inventory",
              "status": "working",
              "note": "Whole-stack moves, splitting and merging only. A gun can be unloaded from its menu, not yet shown in a live run; that rounds without room in the backpack fall to the ground is a guess. A player who has carried more than 128 different guns, usable items and stacks of them in one raid, split ones included, can be dropped from it."
            },
            {
              "name": "Locked rooms and keys",
              "id": "locked-rooms",
              "status": "working",
              "note": "The anti-exploit jets burn raiders caught inside a room that is still locked."
            }
          ]
        },
        {
          "name": "Economy",
          "children": [
            {
              "name": "Traders",
              "id": "traders",
              "status": "almost",
              "note": "After buying some of an offer with a limited stock, the menu shows that none are left, though the server still counts right.",
              "waitingOn": [
                "xp-levels"
              ]
            },
            {
              "name": "Selling",
              "id": "selling",
              "status": "almost",
              "waitingOn": [
                "xp-levels",
                "quests"
              ]
            },
            {
              "name": "Recycling",
              "id": "recycling",
              "status": "working",
              "note": "A full stash refuses it instead of overflowing."
            },
            {
              "name": "Recycling in raids",
              "id": "field-salvage",
              "status": "present",
              "note": "A raider can take a whole stack apart in a raid for some of its materials, and gets mods and loaded rounds back; not yet shown in a live run. Repairs in raids need a skill."
            },
            {
              "name": "Crafting in raids",
              "id": "field-crafting",
              "status": "present",
              "note": "Needs a skill, and more skills add recipes. The materials are taken when the craft is done, and an item without room in the inventory is dropped; not yet shown in a live run."
            },
            {
              "name": "Crafting",
              "id": "crafting",
              "status": "working",
              "note": "Players craft at their Workshop stations and learn blueprints, and missing materials can be recycled and bought from traders in the same step. The Research Station is built in the Outpost."
            },
            {
              "name": "Workshop upgrades",
              "id": "workshop-upgrades",
              "status": "working",
              "note": "Seven stations can be built and show up in the 3D workshop, and every one can be upgraded to its last level. The Gunsmith and other stations were upgraded in the game; a station changes its look once the workshop is opened again."
            },
            {
              "name": "Scrappy",
              "id": "scrappy",
              "status": "working",
              "note": "He gathers materials during raids, eats what he is fed, hands over his finds and can be upgraded. Each piece of food also brings an extra random item, which his screen doesn't show before it is in the stash; that is not yet shown in a live run."
            },
            {
              "name": "Stash upgrades",
              "id": "stash-upgrades",
              "status": "working",
              "note": "The expedition and secret stashes are missing."
            },
            {
              "name": "Upgrading weapons",
              "status": "working",
              "note": "Weapons are upgraded in the menu for materials. Shown live from level I to II; the higher levels are not yet shown in a live run."
            }
          ]
        },
        {
          "name": "Progression",
          "children": [
            {
              "name": "Experience and levels",
              "id": "xp-levels",
              "status": "working",
              "note": "Levels give skill points but no other rewards. Selling, crafting and searching destroyed ARCs give no experience."
            },
            {
              "name": "Skill tree",
              "id": "skill-tree",
              "status": "working",
              "note": "Points can be spent in the menu and taken back for coins, and skills go into raids. The effects in raids are not yet shown in a live run. In raids 46 of the tree's 48 skills have an effect; Sure-Footed Scrambler can be unlocked but does nothing yet, and the game itself no longer applies Ready To Roll."
            },
            {
              "name": "Quests",
              "id": "quests",
              "status": "working",
              "note": "Fork PRs #39 (Sparks Fly / Trigger 'Nade), #40 (Armored Transports door unlock), #41 (To The Skies crashed ARC scans) in wave3/full-sync-base 6196c32c."
            },
            {
              "name": "Feats",
              "id": "feats",
              "status": "present",
              "note": "Not yet shown in a live run. Every player gets an Easy, a Medium and a Hard feat for a day, and the three milestones of the week. Raids count them, whether the player gets out or not, and once the raid is over they pay pass points and milestone points on their own. Three feats a day can be swapped. Guesses: that feats change at 00:00 UTC and milestones on Mondays, that the milestone points go with the week, the three swaps, which feats a player gets, and that damage to raiders counts what it takes from their shield too. The two feats raids can't count yet, destroying a Vaporizer and several ARCs with one Wolfpack, are not given out. The pass points go into the Reward Pass."
            },
            {
              "name": "Amplified research",
              "id": "research",
              "status": "present",
              "note": "For an account that owns the Research Station, the 15 research quests can be accepted, are done by playing raids, and unlock an offer at the station that costs Research Points; what it gives allows further upgrades of amplified weapons. The console sets an account's points and completes a research. Players build the station in the Outpost. That damage to raiders counts what it takes from their shield too is a guess. Covered by server-side tests only; not yet shown in a live run."
            },
            {
              "name": "Expeditions",
              "id": "expeditions",
              "status": "missing"
            },
            {
              "name": "Outpost",
              "id": "outpost",
              "status": "working",
              "note": "Sheltered Retreat opens it: the player moves in with the stations of the workshop, places furniture, stations and Scrappy, makes furniture and takes it apart, and builds three more rooms, each with its level. 24 of the 103 furniture designs can't be found yet, items can't be put on furniture, and nobody can visit another player's Outpost. A live run showed moving in, the Research Station built and opened, and the first room built; making and moving furniture is not yet shown in one."
            },
            {
              "name": "Projects",
              "id": "projects",
              "status": "working",
              "note": "Players begin a project, give items away, finish its steps and get every reward; Trophy Display was shown in a live run, with its last three steps finished from the console. A project's quest shows in the menu, but doing one in a raid is not yet shown in a live run. The two projects of Flickering Flames are in but closed since the event ended. The console finishes a project."
            },
            {
              "name": "Trials",
              "id": "trials",
              "status": "present",
              "note": "Five Trials a week from player level 15 on, with the official weeks, stars, rewards, ranks and seasons. Raids count them for whoever extracts, the best raid of the week stands, and the client is told of every star. Everybody with the same rank is in one table, which moves ranks when the week ends. 40 of the 295 Trials ask for something raids don't have yet, such as Wolfpacks and Supply Drops. The console gives points and ends a week. Not yet shown in a live run."
            }
          ]
        },
        {
          "name": "Multiplayer",
          "children": [
            {
              "name": "Parties and squads",
              "id": "parties",
              "status": "working",
              "note": "Invites, joining, leaving, kicking, ready-up and queueing into one raid together work; a player who signs in again leaves the party, and inviting them back is untested in the game. Two problems whose cause isn't known yet: after a trade a player may not be able to invite or join anyone until they leave their party, and a member who is ready before the others can end up in a raid alone."
            },
            {
              "name": "Friends, blocking and online status",
              "id": "friends",
              "status": "working",
              "note": "Friend requests, accepting, declining, cancelling, removing, blocking and online status work, also from ARES-Launcher's Friends tab (except blocking); reporting a player is missing."
            },
            {
              "name": "Proximity voice",
              "id": "voice",
              "status": "working",
              "note": "Proximity voice in raids and party voice in the menu and in raids, through Host."
            },
            {
              "name": "Emotes",
              "id": "emotes",
              "status": "working",
              "note": "Players play emotes with their sound, and other players see and hear them. A client that sends very many emotes at once is dropped from the raid."
            },
            {
              "name": "Pings and map markers",
              "id": "pings",
              "status": "present",
              "note": "Pings on places, ARCs, raiders and items, markers on the map and squadmates' answers reach the squad, and raiders nearby hear the lines meant for everyone. Only pinging a place is shown in a live run. The extraction points on Pendola Pass can't be pinged themselves, only the ground next to them. It is assumed that a ping on a dead raider has the icon and title of the downed raider of the tutorial, and that a ping goes when the ARC or item it is on is gone."
            }
          ]
        },
        {
          "name": "Account",
          "children": [
            {
              "name": "Accounts and sign-in",
              "id": "accounts",
              "status": "working",
              "note": "Operators create accounts; players sign in through ARES-Launcher. An operator can also let players sign up themselves, with an invite code or without, but ARES-Launcher has no form for that yet."
            },
            {
              "name": "Customization",
              "id": "customization",
              "status": "working",
              "note": "The character creator comes after the onboarding raid, so only accounts that go through that see it. It opened in a live run; that it keeps what was chosen is not yet shown in one."
            },
            {
              "name": "Store",
              "id": "store",
              "status": "working",
              "note": "Players buy outfits, emotes, stencils, bundles and the Premium Pass with Raider Tokens, at the official prices; a bundle costs less by what they own of it. Packs of Raider Tokens, which the official store sells for real money, cost coins, and an operator can take them away. Emotes from the store are owned, but raids play only the eight every raider has. A live run showed an outfit bought, its bundle at the lower price, the Premium Pass and a pack of tokens."
            },
            {
              "name": "Reward Pass",
              "id": "reward-pass",
              "status": "working",
              "note": "The points of feats and milestones go into the pass the player chose, and every level gives its free reward by itself, as a live run showed for the first seven levels of Frozen Trail; choosing another pass is not yet shown in one. Frozen Trail and Legacy have 60 and 62 levels. Flickering Flames is over since its event ended. Players who bought the Premium Pass in the store get its premium rewards too."
            },
            {
              "name": "Codex",
              "id": "codex",
              "status": "present",
              "note": "The entries of the game with their texts in its 14 languages, and the player statistics. Texts unlock from quests and from what players do in raids, and stay unlocked; some have no known trigger and stay locked until an operator unlocks them. Not yet shown in a live run."
            },
            {
              "name": "Mail",
              "id": "mail",
              "status": "working",
              "note": "Merged PR #97 (e8f1938d, inspect fixes e99b9a88): InboxService domain service added in Host; end-to-end client wiring untested in a live run."
            }
          ]
        },
        {
          "name": "Anti-cheat",
          "children": [
            {
              "name": "Movement validation",
              "id": "movement-validation",
              "status": "present",
              "note": "The server follows how every player moves, and a client can't act faster than the raid's clock. Whatever goes faster or farther than a raider can is only noted for operators, not refused."
            },
            {
              "name": "Shot validation",
              "id": "shot-validation",
              "status": "present",
              "note": "A hit only counts for a shot the server saw fired, and the server works out the damage. Aim, spread, distance and walls in between are not checked yet."
            },
            {
              "name": "Connection security",
              "id": "connection-trust",
              "status": "working",
              "note": "Only players who signed in and have a place in a raid can connect to it, each with a secret of their own. A password never leaves the player's computer."
            }
          ]
        }
      ]
    },
    {
      "name": "Maps",
      "children": [
        {
          "name": "Dam Battlegrounds",
          "children": [
            {
              "name": "Dam Battlegrounds",
              "technical": "DA_Level_TheDam_02_P",
              "status": "working",
              "id": "dam",
              "note": "Loot drop rates are provisional."
            },
            {
              "name": "Lighting scenes",
              "children": [
                {
                  "name": "Foggy",
                  "technical": "DA_SessionMod_Weather_TheDam_Foggy",
                  "status": "present",
                  "note": "Raids under the Close Scrutiny condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Forest Fire",
                  "technical": "DA_SessionMod_Weather_TheDam_ForestFire",
                  "status": "present",
                  "note": "Raids under the Harvester condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Frigate Overcast",
                  "technical": "DA_SessionMod_Weather_TheDam_Frigate_Overcast",
                  "status": "present",
                  "note": "Raids under the ARC Frigate condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Grey Morning",
                  "technical": "DA_SessionMod_Weather_TheDam_GreyMorning",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Hazy Day",
                  "technical": "DA_SessionMod_Weather_TheDam_HazyDay",
                  "status": "present",
                  "note": "No raid draws it by default (weight 0), but --lighting and raid-lighting serve it; not yet checked in a live run."
                },
                {
                  "name": "Night",
                  "technical": "DA_SessionMod_Weather_TheDam_Night",
                  "status": "present",
                  "note": "Raids under the Night Raid condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Pink Sunrise",
                  "technical": "DA_SessionMod_Weather_TheDam_PinkSunrise",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Rainstorm",
                  "technical": "DA_SessionMod_Weather_TheDam_Rainstorm",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Thunderstorm",
                  "technical": "DA_SessionMod_Weather_TheDam_Thunderstorm",
                  "status": "present",
                  "note": "Raids under the Electromagnetic Storm condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Windy Storm",
                  "technical": "DA_SessionMod_Weather_TheDam_WindyStorm",
                  "status": "present",
                  "note": "Raids under the Hurricane condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Winter Snow Dam 01",
                  "technical": "DA_SessionMod_Weather_TheDam_WinterSnowDam_01",
                  "status": "present",
                  "note": "Raids under the Cold Snap condition draw it; not yet checked in a live run."
                }
              ]
            },
            {
              "name": "Extraction points",
              "children": [
                {
                  "name": "North Complex",
                  "technical": "DA_ExtractionPoint_NorthComplex",
                  "status": "done"
                },
                {
                  "name": "Old Baron",
                  "technical": "DA_ExtractionPoint_OldBaron",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "Pump House",
                  "technical": "DA_ExtractionPoint_PumpHouse",
                  "status": "done"
                },
                {
                  "name": "Red Lake Balcony",
                  "technical": "DA_ExtractionPoint_RedLakeBalcony",
                  "status": "done"
                },
                {
                  "name": "Spillway",
                  "technical": "DA_ExtractionPoint_Spillway",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "Sunroof",
                  "technical": "DA_ExtractionPoint_Sunroof",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "Swamp Lift",
                  "technical": "DA_ExtractionPoint_SwampLift",
                  "status": "done"
                },
                {
                  "name": "Swampside",
                  "technical": "DA_ExtractionPoint_Swampside",
                  "status": "done"
                }
              ]
            }
          ]
        },
        {
          "name": "Buried City",
          "children": [
            {
              "name": "Buried City",
              "technical": "DA_Level_BuriedCity_01_P",
              "status": "working",
              "note": "Has its own loot, ARCs, doors and ways out; played in one live raid so far, which ended with the metro.",
              "id": "buried-city"
            },
            {
              "name": "Lighting scenes",
              "children": [
                {
                  "name": "Buried Day",
                  "technical": "DA_SessionMod_Weather_BuriedCity_BuriedDay",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Frigate Overcast",
                  "technical": "DA_SessionMod_Weather_BuriedCity_Frigate_Overcast",
                  "status": "present",
                  "note": "Raids under the ARC Frigate condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Golden Overcast",
                  "technical": "DA_SessionMod_Weather_BuriedCity_GoldenOvercast",
                  "status": "present",
                  "note": "No raid draws it by default (weight 0), but --lighting and raid-lighting serve it; not yet checked in a live run."
                },
                {
                  "name": "Misty Morning",
                  "technical": "DA_SessionMod_Weather_BuriedCity_MistyMorning",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Night",
                  "technical": "DA_SessionMod_Weather_BuriedCity_Night",
                  "status": "present",
                  "note": "Raids under the Night Raid condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Red Dawn",
                  "technical": "DA_SessionMod_Weather_BuriedCity_RedDawn",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Sand Storm",
                  "technical": "DA_SessionMod_Weather_BuriedCity_SandStorm",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Thunderstorm",
                  "technical": "DA_SessionMod_Weather_BuriedCity_Thunderstorm",
                  "status": "present",
                  "note": "No raid draws it by default (weight 0), but --lighting and raid-lighting serve it; not yet checked in a live run."
                },
                {
                  "name": "Windy Storm",
                  "technical": "DA_SessionMod_Weather_BuriedCity_WindyStorm",
                  "status": "present",
                  "note": "Raids under the Hurricane condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Winter Snow BC 01",
                  "technical": "DA_SessionMod_Weather_BuriedCity_WinterSnowBC_01",
                  "status": "present",
                  "note": "Raids under the Cold Snap condition draw it; not yet checked in a live run."
                }
              ]
            },
            {
              "name": "Extraction points",
              "children": [
                {
                  "name": "Collapsed Store",
                  "technical": "DA_ExtractionPoint_CollapsedStore",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "East",
                  "technical": "DA_ExtractionPoint_BuriedCity_East",
                  "status": "done"
                },
                {
                  "name": "Highway Overpass",
                  "technical": "DA_ExtractionPoint_HighwayOverpass",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "North",
                  "technical": "DA_ExtractionPoint_BuriedCity_North",
                  "status": "present",
                  "note": "The metro comes when called and takes players out; not yet shown in a live run."
                },
                {
                  "name": "Old Town",
                  "technical": "DA_ExtractionPoint_OldTown",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "South",
                  "technical": "DA_ExtractionPoint_BuriedCity_South",
                  "status": "present",
                  "note": "The metro comes when called and takes players out; not yet shown in a live run."
                },
                {
                  "name": "Train Station",
                  "technical": "DA_ExtractionPoint_TrainStation",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "West",
                  "technical": "DA_ExtractionPoint_BuriedCity_West",
                  "status": "present",
                  "note": "The metro comes when called and takes players out; not yet shown in a live run."
                }
              ]
            }
          ]
        },
        {
          "name": "Spaceport",
          "children": [
            {
              "name": "Spaceport",
              "technical": "DA_Level_Spaceport_01_P",
              "status": "working",
              "note": "Has its own loot, ARCs, doors and ways out. Loot drop rates are provisional.",
              "id": "spaceport"
            },
            {
              "name": "Lighting scenes",
              "children": [
                {
                  "name": "Bright Day",
                  "technical": "DA_SessionMod_Weather_Spaceport_BrightDay",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Bright Overcast",
                  "technical": "DA_SessionMod_Weather_Spaceport_BrightOvercast",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Frigate Overcast",
                  "technical": "DA_SessionMod_Weather_Spaceport_Frigate_Overcast",
                  "status": "present",
                  "note": "Raids under the ARC Frigate condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Night",
                  "technical": "DA_SessionMod_Weather_Spaceport_Night",
                  "status": "present",
                  "note": "Raids under the Night Raid condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Orange Sunset",
                  "technical": "DA_SessionMod_Weather_Spaceport_OrangeSunset",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Pink Morning",
                  "technical": "DA_SessionMod_Weather_Spaceport_PinkMorning",
                  "status": "present",
                  "note": "No raid draws it by default (weight 0), but --lighting and raid-lighting serve it; not yet checked in a live run."
                },
                {
                  "name": "Thunderstorm",
                  "technical": "DA_SessionMod_Weather_Spaceport_Thunderstorm",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Windy Storm",
                  "technical": "DA_SessionMod_Weather_Spaceport_WindyStorm",
                  "status": "present",
                  "note": "Raids under the Hurricane condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Winter Snow 01",
                  "technical": "DA_SessionMod_Weather_Spaceport_WinterSnow_01",
                  "status": "present",
                  "note": "Raids under the Cold Snap condition draw it; not yet checked in a live run."
                }
              ]
            },
            {
              "name": "Extraction points",
              "children": [
                {
                  "name": "Control",
                  "technical": "DA_ExtractionPoint_Control",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "Departure",
                  "technical": "DA_ExtractionPoint_Departure",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "Elevator Central",
                  "technical": "DA_ExtractionPoint_Spaceport_Elevator_Central",
                  "status": "present",
                  "note": "The elevator comes when called and takes players out; not yet shown in a live run."
                },
                {
                  "name": "Elevator East",
                  "technical": "DA_ExtractionPoint_Spaceport_Elevator_East",
                  "status": "present",
                  "note": "The elevator comes when called and takes players out; not yet shown in a live run."
                },
                {
                  "name": "Elevator South",
                  "technical": "DA_ExtractionPoint_Spaceport_Elevator_South",
                  "status": "done"
                },
                {
                  "name": "Elevator West",
                  "technical": "DA_ExtractionPoint_Spaceport_Elevator_West",
                  "status": "present",
                  "note": "The elevator comes when called and takes players out; not yet shown in a live run."
                },
                {
                  "name": "Trench East",
                  "technical": "DA_ExtractionPoint_TrenchEast",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "Trench West",
                  "technical": "DA_ExtractionPoint_TrenchWest",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                }
              ]
            }
          ]
        },
        {
          "name": "Blue Gate",
          "children": [
            {
              "name": "Blue Gate",
              "technical": "DA_Level_TheBlueGate_01_P",
              "status": "working",
              "note": "Can be picked, with its own loot, ARCs, doors and ways out.",
              "id": "blue-gate"
            },
            {
              "name": "Lighting scenes",
              "children": [
                {
                  "name": "Blue Hour",
                  "technical": "DA_SessionMod_Weather_TheBlueGate_BlueHour",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Cold Day",
                  "technical": "DA_SessionMod_Weather_TheBlueGate_ColdDay",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Frigate Overcast",
                  "technical": "DA_SessionMod_Weather_TheBlueGate_Frigate_Overcast",
                  "status": "present",
                  "note": "Raids under the ARC Frigate condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Frosty Morning",
                  "technical": "DA_SessionMod_Weather_TheBlueGate_FrostyMorning",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Heavy Rain",
                  "technical": "DA_SessionMod_Weather_TheBlueGate_HeavyRain",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Night",
                  "technical": "DA_SessionMod_Weather_TheBlueGate_Night",
                  "status": "present",
                  "note": "Raids under the Night Raid condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Snowy",
                  "technical": "DA_SessionMod_Weather_TheBlueGate_Snowy",
                  "status": "present",
                  "note": "Raids under the Cold Snap condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Thunderstorm",
                  "technical": "DA_SessionMod_Weather_TheBlueGate_Thunderstorm",
                  "status": "present",
                  "note": "Raids under the Electromagnetic Storm condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Windy Storm",
                  "technical": "DA_SessionMod_Weather_TheBlueGate_WindyStorm",
                  "status": "present",
                  "note": "Raids under the Hurricane condition draw it; not yet checked in a live run."
                }
              ]
            },
            {
              "name": "Extraction points",
              "children": [
                {
                  "name": "Airshaft Central",
                  "technical": "DA_ExtractionPoint_TBG_AirshaftCentral",
                  "status": "present",
                  "note": "The airshaft opens when called and takes players out; not yet shown in a live run."
                },
                {
                  "name": "Airshaft East",
                  "technical": "DA_ExtractionPoint_TBG_AirshaftEast",
                  "status": "done",
                  "note": "The Overlook Airshaft opens when called at its computer and takes players out."
                },
                {
                  "name": "Airshaft North",
                  "technical": "DA_ExtractionPoint_TBG_AirshaftNorth",
                  "status": "present",
                  "note": "The airshaft opens when called and takes players out; not yet shown in a live run."
                },
                {
                  "name": "Airshaft South",
                  "technical": "DA_ExtractionPoint_TBG_AirshaftSouth",
                  "status": "done",
                  "note": "The Forest Airshaft opens when called at its computer and takes players out."
                },
                {
                  "name": "Hatch Forest",
                  "technical": "DA_ExtractionPoint_TBG_HatchForest",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "Hatch Mountains",
                  "technical": "DA_ExtractionPoint_TBG_HatchMountains",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "Hatch South",
                  "technical": "DA_ExtractionPoint_TBG_HatchSouth",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "Hatch Village",
                  "technical": "DA_ExtractionPoint_TBG_HatchVillage",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                }
              ]
            }
          ]
        },
        {
          "name": "Riven Tides",
          "children": [
            {
              "name": "Riven Tides",
              "technical": "DA_Level_RivenTides_01_P",
              "status": "present",
              "note": "Can be picked, with its own loot, ARCs, doors and ways out; not yet played in a live run.",
              "id": "riven-tides"
            },
            {
              "name": "Lighting scenes",
              "children": [
                {
                  "name": "Buried Day",
                  "technical": "DA_SessionMod_Weather_RivenTides_BuriedDay",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Riventides Frigate Overcast",
                  "technical": "DA_SessionMod_Weather_Riventides_Frigate_Overcast",
                  "status": "missing",
                  "note": "No raid draws it: the ARC Frigate condition doesn't come to this map."
                },
                {
                  "name": "Golden Overcast",
                  "technical": "DA_SessionMod_Weather_RivenTides_GoldenOvercast",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Misty Morning",
                  "technical": "DA_SessionMod_Weather_RivenTides_MistyMorning",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Night",
                  "technical": "DA_SessionMod_Weather_RivenTides_Night",
                  "status": "present",
                  "note": "Raids under the Night Raid condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Red Dawn",
                  "technical": "DA_SessionMod_Weather_RivenTides_RedDawn",
                  "status": "present",
                  "note": "No raid draws it by default (weight 0), but --lighting and raid-lighting serve it; not yet checked in a live run."
                },
                {
                  "name": "Sand Storm",
                  "technical": "DA_SessionMod_Weather_RivenTides_SandStorm",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                }
              ]
            },
            {
              "name": "Extraction points",
              "children": [
                {
                  "name": "Customs Elevator",
                  "technical": "DA_ExtractionPoint_RivenTides_CustomsElevator",
                  "status": "present",
                  "note": "The elevator comes when called and takes players out; not yet shown in a live run."
                },
                {
                  "name": "Hilltop Hatch",
                  "technical": "DA_ExtractionPoint_RivenTides_HilltopHatch",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "Saltswept Hatch",
                  "technical": "DA_ExtractionPoint_RivenTides_SaltsweptHatch",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "Seaside Elevator",
                  "technical": "DA_ExtractionPoint_RivenTides_SeasideElevator",
                  "status": "present",
                  "note": "The elevator comes when called and takes players out; not yet shown in a live run."
                },
                {
                  "name": "Weighbridge Hatch",
                  "technical": "DA_ExtractionPoint_RivenTides_WeighbridgeHatch",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                }
              ]
            }
          ]
        },
        {
          "name": "Pendola Pass",
          "children": [
            {
              "name": "Pendola Pass",
              "technical": "DA_Level_FrozenTrail_01",
              "status": "working",
              "note": "Can be picked, with its own loot, ARCs, doors and ways out. Some of its places hold better loot in one raid than in the next, and the map shows which. The server knows the unseen walls that keep raiders out of nine places, not yet shown in a live run.",
              "id": "pendola-pass"
            },
            {
              "name": "Flash freezes",
              "technical": "FlashFreeze",
              "status": "working",
              "note": "Four times in a raid a blizzard comes over a part of the map. Raiders outdoors there cool and then lose health, and the area's shelter opens and turns its lamp on. Snowblind, ARC Frigate and Redirection have none, like the official game. Which area comes next and how early a shelter opens are guesses. How the blizzard looks and the shelters are not yet checked in a live run.",
              "id": "flash-freezes"
            },
            {
              "name": "Inside the fallen Emperor",
              "technical": "LI_Walker_01_Int_04",
              "status": "working",
              "note": "Upstream PRs #125 (draft), #167, #760: Fallen Emperor placed actors, hazards & LI_Walker_01_Int_04 runtime."
            },
            {
              "name": "Ice blockers",
              "technical": "IceBlockerActor",
              "status": "present",
              "note": "Fourteen walls of ice close doorways until bullets, blows, fire or explosions break them. Half broken, they only block the upper part of the doorway. Seven minutes after the last damage they freeze again, or 20 seconds in a flash freeze. When the wait starts over and what ARCs do to them besides shooting and explosions are guesses. ARCs on the ground take no new ways through a broken wall. Not yet seen in a live run.",
              "id": "ice-blockers"
            },
            {
              "name": "Lighting scenes",
              "children": [
                {
                  "name": "Blizzard Day",
                  "technical": "DA_SessionMod_Weather_FrozenTrail_BlizzardDay",
                  "status": "present",
                  "note": "Raids under the Snowblind condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Cloudy Morning",
                  "technical": "DA_SessionMod_Weather_FrozenTrail_CloudyMorning",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Default Day",
                  "technical": "DA_SessionMod_Weather_FrozenTrail_DefaultDay",
                  "status": "present",
                  "note": "No raid draws it by default (weight 0), but --lighting and raid-lighting serve it; not yet checked in a live run."
                },
                {
                  "name": "Frigate Overcast",
                  "technical": "DA_SessionMod_Weather_FrozenTrail_Frigate_Overcast",
                  "status": "present",
                  "note": "Raids under the ARC Frigate condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Frozen Day",
                  "technical": "DA_SessionMod_Weather_FrozenTrail_FrozenDay",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Night",
                  "technical": "DA_SessionMod_Weather_FrozenTrail_Night",
                  "status": "present",
                  "note": "Raids under the Night Raid condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Redirection",
                  "technical": "DA_SessionMod_Weather_FrozenTrail_Redirection",
                  "status": "present",
                  "note": "Raids under the Redirection condition draw it; not yet checked in a live run."
                },
                {
                  "name": "Thunderstorm",
                  "technical": "DA_SessionMod_Weather_FrozenTrail_Thunderstorm",
                  "status": "present",
                  "note": "No raid draws it by default (weight 0), but --lighting and raid-lighting serve it; not yet checked in a live run."
                }
              ]
            },
            {
              "name": "Extraction points",
              "children": [
                {
                  "name": "River",
                  "technical": "DA_ExtractionPoint_FZT_River",
                  "status": "present",
                  "note": "The console calls a MultiProbe capsule to a landing spot nearby and players leave in its pods; not yet shown in a live run. A landing capsule pushes players away and clears what they put up there, not yet shown in a live run. A player hooked to it with a Snap Hook only leaves with it when close to its hull."
                },
                {
                  "name": "Supermarket",
                  "technical": "DA_ExtractionPoint_FZT_Supermarket",
                  "status": "present",
                  "note": "The console calls a MultiProbe capsule to a landing spot nearby and players leave in its pods; not yet shown in a live run. A landing capsule pushes players away and clears what they put up there, not yet shown in a live run. A player hooked to it with a Snap Hook only leaves with it when close to its hull."
                },
                {
                  "name": "Tracks",
                  "technical": "DA_ExtractionPoint_FZT_Tracks",
                  "status": "present",
                  "note": "The console calls a MultiProbe capsule to a landing spot nearby and players leave in its pods; not yet shown in a live run. A landing capsule pushes players away and clears what they put up there, not yet shown in a live run. A player hooked to it with a Snap Hook only leaves with it when close to its hull."
                },
                {
                  "name": "Village",
                  "technical": "DA_ExtractionPoint_FZT_Village",
                  "status": "working",
                  "note": "The console calls a MultiProbe capsule to a landing spot nearby and players leave in its pods. A landing capsule pushes players away and clears what they put up there, not yet shown in a live run. A player hooked to it with a Snap Hook only leaves with it when close to its hull."
                }
              ]
            }
          ]
        },
        {
          "name": "Stella Montis",
          "children": [
            {
              "name": "Stella Montis",
              "technical": "DA_Level_MountainCompound",
              "status": "working",
              "note": "Can be picked, with its own loot, ARCs, doors and ways out. Its lifts are not yet shown in a live run.",
              "id": "stella-montis"
            },
            {
              "name": "Lighting scenes",
              "children": [
                {
                  "name": "Default Day",
                  "technical": "DA_SessionMod_Weather_MountainCompound_DefaultDay",
                  "status": "present",
                  "note": "No raid draws it by default (weight 0), but --lighting and raid-lighting serve it; not yet checked in a live run."
                },
                {
                  "name": "Emergency Eve",
                  "technical": "DA_SessionMod_Weather_MountainCompound_EmergencyEve",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Night SM",
                  "technical": "DA_SessionMod_Weather_MountainCompound_NightSM",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                },
                {
                  "name": "Snowy Day",
                  "technical": "DA_SessionMod_Weather_MountainCompound_SnowyDay",
                  "status": "present",
                  "note": "Regular raids draw it; not yet checked in a live run."
                }
              ]
            },
            {
              "name": "Extraction points",
              "children": [
                {
                  "name": "Eastern Tunnel",
                  "technical": "DA_ExtractionPoint_MountainCompound_EasternTunnel",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "Hatch Assembly",
                  "technical": "DA_ExtractionPoint_MountainCompound_HatchAssembly",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "Hatch Sandbox",
                  "technical": "DA_ExtractionPoint_MountainCompound_HatchSandbox",
                  "status": "present",
                  "note": "A Raider Hatch opens with its key and lets players out; not yet shown in a live run."
                },
                {
                  "name": "Loading Bay",
                  "technical": "DA_ExtractionPoint_MountainCompound_LoadingBay",
                  "status": "working",
                  "note": "The metro comes when called and takes players out."
                },
                {
                  "name": "Lobby Metro Station",
                  "technical": "DA_ExtractionPoint_MountainCompound_LobbyMetroStation",
                  "status": "working",
                  "note": "The metro comes when called and takes players out."
                },
                {
                  "name": "Seed Vault Airshaft",
                  "technical": "DA_ExtractionPoint_MountainCompound_SeedVaultAirshaft",
                  "status": "present",
                  "note": "The airshaft opens when called and takes players out; not yet shown in a live run."
                }
              ]
            }
          ]
        },
        {
          "name": "Onboarding",
          "children": [
            {
              "name": "Onboarding",
              "technical": "DA_Level_OnboardingArray",
              "status": "working",
              "note": "New accounts still start with it finished, unless the operator sends one through it. A live run went from the start to the character creator. The intro video, waking up in the rags with the pistol, ammunition and bandages of the start, the stormy night, the hints and the ground all work in it. So do the barricaded door with its breach of five seconds, the film of the ambush behind it, which hurts the player, robs them and puts them on the other side, the elevator with its fade to black, and the video in the menu afterwards. What the player carries goes to their stash; whoever dies or quits starts over with nothing saved. The containers and the raider to search do nothing yet, the raider on the roof doesn't shoot and can't be hit, no ARCs come, and nobody comes back at a checkpoint. Guesses: the elevator never shuts down, the name of the option by which the game itself remembers a finished raid, and that the client's word on the robbery already counts during the last moments of the breach."
            }
          ]
        },
        {
          "name": "Practice Range",
          "children": [
            {
              "name": "Practice Range",
              "technical": "DA_Level_PracticeRangeArray",
              "status": "present",
              "note": "Upstream PRs #162/#166: Practice Range extraction details and turret constants."
            }
          ]
        },
        {
          "name": "Extraction points, map not resolved",
          "children": [
            {
              "name": "Generic",
              "technical": "DA_ExtractionPoint_Generic",
              "status": "missing"
            },
            {
              "name": "Onboarding Level",
              "technical": "DA_ExtractionPoint_OnboardingLevel",
              "status": "working",
              "note": "The elevator at the end of the onboarding raid, with the sound of its own when it is called."
            },
            {
              "name": "Practice Range",
              "technical": "DA_ExtractionPoint_PracticeRange",
              "status": "present",
              "note": "Upstream PRs #162/#166: Practice Range metro extraction details."
            }
          ]
        }
      ]
    },
    {
      "name": "ARC enemies",
      "children": [
        {
          "name": "Flying",
          "children": [
            {
              "name": "Wasp",
              "technical": "DA_EnemyType_LightDrone_02",
              "status": "working",
              "note": "Behaviour timings are close estimates. How it finds its way between the floors of a building isn't confirmed in a live run yet."
            },
            {
              "name": "Hornet",
              "technical": "DA_EnemyType_LightDroneElite",
              "status": "working",
              "note": "Flies, fights and stuns with its taser. Bullets still push it too much."
            },
            {
              "name": "Firefly",
              "technical": "DA_EnemyType_EliteDrone_Flamethrower",
              "status": "working",
              "note": "Flies, closes in and burns with its flamethrower. Its lasting burn damage on shields and health is an estimate."
            },
            {
              "name": "Snitch",
              "technical": "DA_EnemyType_SnitchDrone",
              "status": "working",
              "note": "Scans the ground, alerts ARCs around a player and calls in a Hornet and two Wasps, which drop in from the sky. How a finished call looks is an estimate."
            },
            {
              "name": "Snitch (Onboarding)",
              "technical": "DA_EnemyType_SnitchDrone_Onboarding",
              "status": "present",
              "note": "Upstream PR #170: Snitch (Onboarding) extracted definitions."
            },
            {
              "name": "Spotter",
              "technical": "DA_EnemyType_Pinger",
              "status": "present",
              "note": "Built, but not yet seen in a live run: hovers high and tells the ARCs around where its target is. A Bombardier calls two of them once it fights, and they fly away when it dies. Shot down, one leaves a wreck that always holds a Spotter Relay. It doesn't explode: the game's files hold an explosion for it that nothing sets off. Operators can place one by itself, which flies away once it fights alone."
            },
            {
              "name": "Rocketeer",
              "technical": "DA_EnemyType_HeavyDroneMissile",
              "status": "working",
              "note": "Flies, fights and fires exploding missiles; its parts break off. Bullets still push it too much, and it never flies over its target to attack. Built, but not yet seen in a live run: its wreck lies low enough for the frame to be searched, and each of its four thrusters can be searched where it fell, also one shot off while it still flies. What a thruster holds is a guess."
            },
            {
              "name": "Vaporizer",
              "technical": "DA_EnemyType_HeavyDrone_Laser",
              "status": "working",
              "note": "Merged PR #50 (Vaporizer vertical slice) + PR #29 (c6e3958b: multi-target ARC laser wiring; #24 subset auto-merged at 1961f9c6); upstream #170/#757/#768/#771."
            },
            {
              "name": "ARC Reclaimer",
              "technical": "DA_EnemyType_Courier",
              "status": "present",
              "note": "Upstream PR #169: Courier extracted definitions."
            },
            {
              "name": "ARC Turbine",
              "technical": "DA_EnemyType_Monolith",
              "status": "present",
              "note": "Upstream PR #169: Monolith extracted definitions."
            }
          ]
        },
        {
          "name": "Ground",
          "children": [
            {
              "name": "Tick",
              "technical": "DA_EnemyType_Tick",
              "status": "working",
              "note": "Waits on ceilings, jumps at players, holds on and bites. A dodge roll shakes it off. Many of its animations look wrong. Not yet seen in a live run: pulling it off with the interact button, by the held raider or by one next to them, and shaking it off with a zipline, a ladder, a Snap Hook that catches or by running out of stamina. How long several of them take to pull off is a guess."
            },
            {
              "name": "Leaper",
              "technical": "DA_EnemyType_BullCrab",
              "status": "working",
              "note": "Walks on its legs, jumps at players, lets out shockwaves, pushes those it runs into, loses legs and falls apart. Many of its animations look wrong. Once destroyed, its core and each of its legs can be searched. How it runs and limps, when it attacks and what its core and legs hold are estimates."
            },
            {
              "name": "Shredder",
              "technical": "DA_EnemyType_Runner",
              "status": "working",
              "note": "Hovers up to players and throws shrapnel to all sides, and its shockwave knocks players back. Many of its animations look wrong. That its wreck falls and can be searched is not yet shown in a live run."
            },
            {
              "name": "Skulker",
              "technical": "DA_EnemyType_Meerkat",
              "status": "working",
              "note": "Shoots from a distance, hides and comes back, and its body tilts with the ground and leans to the side whose thrusters are shot off. It throws off players who stand on it. How far it leans, and when a player counts as on it, are guesses. Of the maps, only Pendola Pass spawns it."
            },
            {
              "name": "Bully",
              "technical": "DA_EnemyType_Tarragon_01",
              "status": "working",
              "note": "Walks on four high legs, runs at players it noticed, lobs shells that burst into small grenades, fires its shotgun at those near it, charges at players and burns those near it, hurts those it runs into, throws off players who stay on it or shoot it from there, leans in turns, loses legs and falls apart. Of the maps, only Pendola Pass spawns it. That it goes to where it sees its target, draws back and comes again is not yet seen in a live run, nor that a leg falls off at its joint once the weak point there breaks, that it staggers for a second when it loses part of a leg, or its animations: getting ready and calming down, raising and lowering its launcher, opening its head to fire. How it steps, leans and limps, how near it comes, when a player counts as on it and what its parts hold are estimates. At a run its feet can be off the ground up to 7 % of the time on Pendola Pass's slopes. It doesn't get enraged yet, so it doesn't leave fire on the ground, burn players who only stand near it or blow itself up. Nothing but its own way moves its body: it doesn't stumble, slide or react to hits."
            },
            {
              "name": "Bastion",
              "technical": "DA_EnemyType_Chonk",
              "status": "working",
              "note": "Walks on six legs, turns its head and gun to players, fires bursts as it walks, pushes players it walks into, shakes off players who stand on it, sways and leans as it walks, loses legs and falls apart. That it goes to where it sees its target is not yet seen in a live run, nor that a leg falls off at its joint once that breaks, that it staggers with its head hanging when a weak point or a leg breaks, that the armor of its head falls to the ground, or its gun's animation as it cools down. How it limps, how well it aims, how fast it notices players, when a player counts as on it and what its parts hold are estimates. It has no attack for players right under it, and hardly hurts who it walks into. The parts that fly off it when it dies are missing."
            },
            {
              "name": "Bombardier",
              "technical": "DA_EnemyType_ChonkPlatform_Mortar",
              "status": "present",
              "note": "Built, but not yet seen in a live run: walks on six legs, stops where it sees players and lobs shells at them, pushes away players near it and those it walks into, shakes off players who stand on it, calls two Spotters, staggers with its head hanging when a weak point or a leg breaks, loses legs and falls apart. How fast it walks in a fight, how near it still fires, how it limps, when a player counts as on it and what its parts hold are estimates. When and where its Spotters come is a guess too. Its shells can be shot down."
            },
            {
              "name": "Queen",
              "technical": "DA_EnemyType_Peppermint",
              "status": "present",
              "note": "Built, but not yet seen in a live run: walks about on six legs and over rocks, looks at players and goes after them, hurts and pushes away who is at her feet, loses legs and armor, falls apart and is searched part by part. She lobs a rain of grenades, three or, at four or more players, six, stomps with a front foot at players it reaches, and lets out a shockwave at players near her, which drains shields, stuns and throws them back; the cover of her core opens for that. Out of sight of her target she goes to where she sees it. A leg falls off once its weak point breaks, and she staggers then; the armor on a leg falls to the ground. How far from her target she goes, how she limps, how fast she notices players, when she uses which attack and what her parts hold are estimates. She fires three lasers from her head: one follows her target, one sweeps across it and one fires eight short beams. They end at walls, and the ground the first two run over burns players for a few seconds; when she uses which is derived from how the game weighs her attacks. Her core can be searched whether its cover is open or shut when she dies. She doesn't shake off players who stand on her. Beside tall rocks her body can jump up or down by up to 4 m."
            },
            {
              "name": "Matriarch",
              "technical": "DA_EnemyType_Spearmint",
              "status": "working",
              "note": "Goes after players, stomps, fires salvos of homing missiles, puts up a dome for 20 seconds, over and over, that stops shots from outside, and calls groups of other ARCs to her side. She loses the armor on her legs and her legs, falls apart, and her legs can be searched once she is dead. Launcher rounds hurt her legs. That these can be searched where they fall while she lives is not yet shown in a live run. The same goes for four fixes: the plates of her head and the padded covers of her knees fall off once they break, her core stays in her head once she is dead, she walks on while the only player near is hidden from ARCs, and in a long fight, once one of her parts was hit more than 255 times, hits on it still show and her death is still noticed, which should bring back the explosion, end her sounds and leave her wreck. Not right yet: she stands completely still when she is stunned or when the player she fights does. ARCs see and shoot through her dome, which is not how the game does it, and she never uses her longer one of three minutes. Her gas, flashbangs and smoke are missing, and she doesn't shake off players who stand on her. Beside tall rocks her body can jump up or down by up to 4 m. How she limps, how fast she notices players, how often she stomps, how her missiles leave, how the ARCs she calls arrive, how long she waits between two calls and what her parts hold are estimates."
            }
          ]
        },
        {
          "name": "Rolling",
          "children": [
            {
              "name": "Pop",
              "technical": "DA_EnemyType_RollBot_Pop",
              "status": "working",
              "note": "Rolls after players, leaps and explodes. Its leap and how sharply it turns still need tuning."
            },
            {
              "name": "Fireball",
              "technical": "DA_EnemyType_RollBot_Flamethrower",
              "status": "working",
              "note": "Rolls up to players, opens its armor and burns them. It leaves fire on the ground when it dies; how that fire spreads is inferred, and it burns players only."
            },
            {
              "name": "Comet",
              "technical": "DA_EnemyType_Rollbot_Boom",
              "status": "working",
              "note": "Charges at players, chases them and blows itself up beside them. Its charge and its blast knock players back."
            },
            {
              "name": "ARC Surveyor",
              "technical": "DA_EnemyType_RollBot",
              "status": "present",
              "note": "Built, but not yet seen in a live run: scans in quiet places and rams whoever disturbs it, which knocks players back. Its armor is searched part by part, on its wreck or where it fell when it was shot off; what it holds is a guess."
            }
          ]
        },
        {
          "name": "Stationary",
          "children": [
            {
              "name": "Turret",
              "technical": "DA_EnemyType_TurretEnemy",
              "status": "working",
              "note": "Guards its post on a floor, wall or ceiling and shoots at players. In a live run its gun didn't point at the player it hit; a likely cause is fixed, not yet seen live. Launchers and the Jupiter hit and destroy it. Destroyed, its arm falls off and is what players search. How fast it turns in combat is a guess."
            },
            {
              "name": "Sentinel",
              "technical": "DA_EnemyType_Sniper",
              "status": "working",
              "note": "Guards its post and snipes at players from afar. Destroyed, it lets go of the wall or ceiling and falls. How fast it turns in combat is a guess."
            },
            {
              "name": "Hydra",
              "technical": "DA_EnemyType_Kebab_Gatling",
              "status": "working",
              "note": "Upstream PR #132: Hydra stationary ARC."
            },
            {
              "name": "Frigate Cannon",
              "technical": "DA_EnemyType_Rose",
              "status": "working",
              "note": "Hangs under the Frigate and shells raiders in the open below: it marks 16 places, then fires a shell at each. That it starts once the ship has come down, and at which group of raiders it fires first, are guesses."
            }
          ]
        }
      ]
    },
    {
      "name": "Weapons & gear",
      "children": [
        {
          "name": "Firearms",
          "children": [
            {
              "name": "Assault rifles",
              "children": [
                {
                  "name": "Tempest",
                  "technical": "DA_Item_AssaultRifle_Bullpup_01",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Arpeggio",
                  "technical": "DA_Item_AssaultRifle_Burst_01",
                  "status": "almost",
                  "note": "Draws, aims, fires its bursts and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Bettina",
                  "technical": "DA_Item_AssaultRifle_Heavy_01",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Bettina",
                  "technical": "DA_Item_AssaultRifle_Heavy_01_Ascended",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Bettina, with its own changes.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Bettina (Bigger Mag)",
                  "technical": "DA_Item_AssaultRifle_Heavy_01_BiggerMag",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Bettina, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Bettina (Semi Auto)",
                  "technical": "DA_Item_AssaultRifle_Heavy_01_SemiAuto",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Bettina, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Bettina (Semi Auto, X Rounds)",
                  "technical": "DA_Item_AssaultRifle_Heavy_01_SemiAuto_XRounds",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Bettina, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Rattler",
                  "technical": "DA_Item_AssaultRifle_LowTier_01",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Rattler",
                  "technical": "DA_Item_AssaultRifle_LowTier_01_Ascended",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Rattler, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Rattler (Incendiary Rounds)",
                  "technical": "DA_Item_AssaultRifle_LowTier_01_IncendiaryRounds",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Rattler, with its own changes, and its rounds set raiders and ARCs on fire; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Rattler (More Reload)",
                  "technical": "DA_Item_AssaultRifle_LowTier_01_MoreReload",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Rattler, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Rattler (More Reload, Drum Mag)",
                  "technical": "DA_Item_AssaultRifle_LowTier_01_MoreReload_DrumMag",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Rattler, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Rattler (More Reload, Drum Mag, Incendiary Rounds)",
                  "technical": "DA_Item_AssaultRifle_LowTier_01_MoreReload_DrumMag_IncendiaryRounds",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Rattler, with its own changes, and its rounds set raiders and ARCs on fire; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Rattler (More Reload, Incendiary Rounds)",
                  "technical": "DA_Item_AssaultRifle_LowTier_01_MoreReload_IncendiaryRounds",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Rattler, with its own changes, and its rounds set raiders and ARCs on fire; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Kettle",
                  "technical": "DA_Item_AssaultRifle_Pneumatic_01",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Kettle (Anti Shield)",
                  "technical": "DA_Item_AssaultRifle_Pneumatic_01_AntiShield",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Kettle, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Kettle (Anti Shield, Full Auto)",
                  "technical": "DA_Item_AssaultRifle_Pneumatic_01_AntiShield_FullAuto",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Kettle, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Kettle",
                  "technical": "DA_Item_AssaultRifle_Pneumatic_01_Ascended",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Kettle, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Kettle (Full Auto)",
                  "technical": "DA_Item_AssaultRifle_Pneumatic_01_FullAuto",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Kettle, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Kettle (X Rounds)",
                  "technical": "DA_Item_AssaultRifle_Pneumatic_01_XRounds",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Kettle, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                }
              ]
            },
            {
              "name": "Battle rifles",
              "children": [
                {
                  "name": "Ferro",
                  "technical": "DA_Item_BattleRifle_BreachAction_01",
                  "status": "almost",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Aphelion",
                  "technical": "DA_Item_BattleRifle_EnergyBurst_01",
                  "status": "almost",
                  "note": "Draws, aims, charges, fires its bursts and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Aphelion",
                  "technical": "DA_Item_BattleRifle_EnergyBurst_01_Ascended",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Aphelion, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Aphelion (Bigger Mag)",
                  "technical": "DA_Item_BattleRifle_EnergyBurst_01_BiggerMag",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Aphelion, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Aphelion (Bigger Mag, Charged Burst)",
                  "technical": "DA_Item_BattleRifle_EnergyBurst_01_BiggerMag_ChargedBurst",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Aphelion, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Aphelion (Bigger Mag, Charged Burst, Incendiary Rounds)",
                  "technical": "DA_Item_BattleRifle_EnergyBurst_01_BiggerMag_ChargedBurst_IncendiaryRounds",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Aphelion, with its own changes, and its rounds set raiders and ARCs on fire; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Aphelion (Bigger Mag, Charged Burst, Increased Burst)",
                  "technical": "DA_Item_BattleRifle_EnergyBurst_01_BiggerMag_ChargedBurst_IncreasedBurst",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Aphelion, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Aphelion (Bigger Mag, Charged Burst, Increased Burst, Incendiary Rounds)",
                  "technical": "DA_Item_BattleRifle_EnergyBurst_01_BiggerMag_ChargedBurst_IncreasedBurst_IncendiaryRounds",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Aphelion, with its own changes, and its rounds set raiders and ARCs on fire; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Aphelion (Bigger Mag, Incendiary Rounds)",
                  "technical": "DA_Item_BattleRifle_EnergyBurst_01_BiggerMag_IncendiaryRounds",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Aphelion, with its own changes, and its rounds set raiders and ARCs on fire; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Aphelion (Charged Burst)",
                  "technical": "DA_Item_BattleRifle_EnergyBurst_01_ChargedBurst",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Aphelion, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Aphelion (Charged Burst, Incendiary Rounds)",
                  "technical": "DA_Item_BattleRifle_EnergyBurst_01_ChargedBurst_IncendiaryRounds",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Aphelion, with its own changes, and its rounds set raiders and ARCs on fire; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Aphelion (Charged Burst, Increased Burst)",
                  "technical": "DA_Item_BattleRifle_EnergyBurst_01_ChargedBurst_IncreasedBurst",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Aphelion, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Aphelion (Charged Burst, Increased Burst, Incendiary Rounds)",
                  "technical": "DA_Item_BattleRifle_EnergyBurst_01_ChargedBurst_IncreasedBurst_IncendiaryRounds",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Aphelion, with its own changes, and its rounds set raiders and ARCs on fire; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Aphelion (Incendiary Rounds)",
                  "technical": "DA_Item_BattleRifle_EnergyBurst_01_IncendiaryRounds",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Aphelion, with its own changes, and its rounds set raiders and ARCs on fire; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Renegade",
                  "technical": "DA_Item_BattleRifle_LeverAction_01",
                  "status": "almost",
                  "note": "Draws, aims, fires, works its lever and reloads round by round.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Renegade",
                  "technical": "DA_Item_BattleRifle_LeverAction_01_Ascended",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Renegade, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Renegade (More Reload)",
                  "technical": "DA_Item_BattleRifle_LeverAction_01_MoreReload",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Renegade, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Renegade (More Reload, Scoped)",
                  "technical": "DA_Item_BattleRifle_LeverAction_01_MoreReload_Scoped",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Renegade, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Renegade (Scoped)",
                  "technical": "DA_Item_BattleRifle_LeverAction_01_Scoped",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Renegade, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Stiletto",
                  "technical": "DA_Item_BattleRifle_SemiAuto_Light_01",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                }
              ]
            },
            {
              "name": "Hand cannons",
              "children": [
                {
                  "name": "Bantam",
                  "technical": "DA_Item_HandCannon_DoubleAction_Snubnose_01",
                  "status": "almost",
                  "note": "Draws, aims, fires with its double action trigger and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Anvil",
                  "technical": "DA_Item_HandCannon_SingleAction_01",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Anvil",
                  "technical": "DA_Item_HandCannon_SingleAction_01_Ascended",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Anvil, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Anvil (Projectile Splitter)",
                  "technical": "DA_Item_HandCannon_SingleAction_01_ProjectileSplitter",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Anvil, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Anvil (X Rounds)",
                  "technical": "DA_Item_HandCannon_SingleAction_01_XRounds",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Anvil, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                }
              ]
            },
            {
              "name": "Light machine guns",
              "children": [
                {
                  "name": "Torrente",
                  "technical": "DA_Item_LMG_Medium_01",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                }
              ]
            },
            {
              "name": "Pistols",
              "children": [
                {
                  "name": "Burletta",
                  "technical": "DA_Item_Pistol_01",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Burletta",
                  "technical": "DA_Item_Pistol_01_Ascended",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Burletta, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Burletta (Burst)",
                  "technical": "DA_Item_Pistol_01_Burst",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Burletta, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Burletta (Burst, Increased Burst)",
                  "technical": "DA_Item_Pistol_01_Burst_IncreasedBurst",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Burletta, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Burletta (Burst, Increased Burst, Sprint Shooting)",
                  "technical": "DA_Item_Pistol_01_Burst_IncreasedBurst_SprintShooting",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Burletta, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Burletta (Burst, Sprint Shooting)",
                  "technical": "DA_Item_Pistol_01_Burst_SprintShooting",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Burletta, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Burletta (Full Auto)",
                  "technical": "DA_Item_Pistol_01_FullAuto",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Burletta, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Burletta (Full Auto, Sprint Shooting)",
                  "technical": "DA_Item_Pistol_01_FullAuto_SprintShooting",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Burletta, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Burletta (Sprint Shooting)",
                  "technical": "DA_Item_Pistol_01_SprintShooting",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Burletta, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Venator",
                  "technical": "DA_Item_Pistol_HighPower_01",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Hairpin",
                  "technical": "DA_Item_Pistol_Silenced_01",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads. ARCs only hear it up close, which is not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Hairpin",
                  "technical": "DA_Item_Pistol_Silenced_01_Ascended",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Hairpin, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Hairpin (Incendiary Rounds)",
                  "technical": "DA_Item_Pistol_Silenced_01_IncendiaryRounds",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Hairpin, with its own changes, and its rounds set raiders and ARCs on fire; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Hairpin (Semi Auto)",
                  "technical": "DA_Item_Pistol_Silenced_01_SemiAuto",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Hairpin, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Hairpin (Semi Auto, Sprint Shooting)",
                  "technical": "DA_Item_Pistol_Silenced_01_SemiAuto_SprintShooting",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Hairpin, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Hairpin (Tracker Rounds)",
                  "technical": "DA_Item_Pistol_Silenced_01_TrackerRounds",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Hairpin, with its own changes, and its rounds mark raiders and ARCs they hit; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                }
              ]
            },
            {
              "name": "Submachine guns",
              "children": [
                {
                  "name": "Bobcat",
                  "technical": "DA_Item_SMG_01",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Stitcher",
                  "technical": "DA_Item_SMG_LowTier_01",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Canto",
                  "technical": "DA_Item_SMG_Medium_01",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Canto",
                  "technical": "DA_Item_SMG_Medium_01_Ascended",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Canto, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Canto (Carbine)",
                  "technical": "DA_Item_SMG_Medium_01_Carbine",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Canto, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Canto (Incendiary Rounds)",
                  "technical": "DA_Item_SMG_Medium_01_IncendiaryRounds",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Canto, with its own changes, and its rounds set raiders and ARCs on fire; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Canto (Incendiary Rounds, Carbine)",
                  "technical": "DA_Item_SMG_Medium_01_IncendiaryRounds_Carbine",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Canto, with its own changes, and its rounds set raiders and ARCs on fire; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Canto (Incendiary Rounds, Sprint Shooting)",
                  "technical": "DA_Item_SMG_Medium_01_IncendiaryRounds_SprintShooting",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Canto, with its own changes, and its rounds set raiders and ARCs on fire; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Canto (Sprint Shooting)",
                  "technical": "DA_Item_SMG_Medium_01_SprintShooting",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Canto, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                }
              ]
            },
            {
              "name": "Shotguns",
              "children": [
                {
                  "name": "Dolabra",
                  "technical": "DA_Item_Shotgun_Energy_Adjustable_01",
                  "status": "almost",
                  "note": "Draws, charges, narrows its spread, fires and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Il Toro",
                  "technical": "DA_Item_Shotgun_PumpAction_01",
                  "status": "almost",
                  "note": "Draws, aims, fires its pellets, pumps and reloads shell by shell.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Il Toro",
                  "technical": "DA_Item_Shotgun_PumpAction_01_Ascended",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Il Toro, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Il Toro (More Reload)",
                  "technical": "DA_Item_Shotgun_PumpAction_01_MoreReload",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Il Toro, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Il Toro (More Reload, Slug Rounds)",
                  "technical": "DA_Item_Shotgun_PumpAction_01_MoreReload_SlugRounds",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Il Toro, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Il Toro (Slug Rounds)",
                  "technical": "DA_Item_Shotgun_PumpAction_01_SlugRounds",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Il Toro, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Vulcano",
                  "technical": "DA_Item_Shotgun_SemiAuto_01",
                  "status": "almost",
                  "note": "Draws, aims, fires its pellets and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                }
              ]
            },
            {
              "name": "Sniper rifles",
              "children": [
                {
                  "name": "Osprey",
                  "technical": "DA_Item_SniperRifle_BoltAction_Medium_01",
                  "status": "almost",
                  "note": "Draws, aims, fires, works its bolt and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Osprey (Anti Weak Point)",
                  "technical": "DA_Item_SniperRifle_BoltAction_Medium_01_AntiWeakPoint",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Osprey, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Osprey",
                  "technical": "DA_Item_SniperRifle_BoltAction_Medium_01_Ascended",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Osprey, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Osprey (Straight Bolt)",
                  "technical": "DA_Item_SniperRifle_BoltAction_Medium_01_StraightBolt",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Osprey, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Osprey (Straight Bolt, Anti Weak Point)",
                  "technical": "DA_Item_SniperRifle_BoltAction_Medium_01_StraightBolt_AntiWeakPoint",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Osprey, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Osprey (Tracker Rounds)",
                  "technical": "DA_Item_SniperRifle_BoltAction_Medium_01_TrackerRounds",
                  "status": "almost",
                  "note": "Marks hit ARCs and players with Status.Tagged and sends Client_AddTag / Client_UpdateLocation on TaggingComponent for TaggingTime (5 s from firearms.json); not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Osprey (Tracker Rounds, Straight Bolt)",
                  "technical": "DA_Item_SniperRifle_BoltAction_Medium_01_TrackerRounds_StraightBolt",
                  "status": "almost",
                  "note": "Marks hit ARCs and players with Status.Tagged and sends Client_AddTag / Client_UpdateLocation on TaggingComponent for TaggingTime (5 s from firearms.json); not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Jupiter",
                  "technical": "DA_Item_Special_Railgun_01",
                  "status": "almost",
                  "note": "Draws, aims, charges, fires, works its bolt and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Jupiter",
                  "technical": "DA_Item_Special_Railgun_01_Ascended",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Jupiter, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Jupiter (Bigger Mag)",
                  "technical": "DA_Item_Special_Railgun_01_BiggerMag",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Jupiter, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Jupiter (Bigger Mag, Scoped)",
                  "technical": "DA_Item_Special_Railgun_01_BiggerMag_Scoped",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Jupiter, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Jupiter (Bigger Mag, Scoped, Straight Bolt)",
                  "technical": "DA_Item_Special_Railgun_01_BiggerMag_Scoped_StraightBolt",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Jupiter, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Jupiter (Bigger Mag, Straight Bolt)",
                  "technical": "DA_Item_Special_Railgun_01_BiggerMag_StraightBolt",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Jupiter, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Jupiter (Scoped)",
                  "technical": "DA_Item_Special_Railgun_01_Scoped",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Jupiter, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Jupiter (Scoped, Straight Bolt)",
                  "technical": "DA_Item_Special_Railgun_01_Scoped_StraightBolt",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Jupiter, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Jupiter (Straight Bolt)",
                  "technical": "DA_Item_Special_Railgun_01_StraightBolt",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Jupiter, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                }
              ]
            },
            {
              "name": "Special weapons",
              "children": [
                {
                  "name": "Hullcracker",
                  "technical": "DA_Item_Launcher_AntiArc_Medium_01",
                  "status": "almost",
                  "note": "Draws, aims, fires rounds that explode and reloads. It destroys turrets. Its rounds hurt the legs and every other part of walking ARCs such as the Matriarch. That their explosions show is fixed for hits up to 50 meters away, not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Hullcracker",
                  "technical": "DA_Item_Launcher_AntiArc_Medium_01_Ascended",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Hullcracker, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Hullcracker (Incendiary Rounds)",
                  "technical": "DA_Item_Launcher_AntiArc_Medium_01_IncendiaryRounds",
                  "status": "almost",
                  "note": "Its rounds explode on ARCs and leave a fire that burns ARCs and raiders. Not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Hullcracker (Incendiary Rounds, Mag Reload)",
                  "technical": "DA_Item_Launcher_AntiArc_Medium_01_IncendiaryRounds_MagReload",
                  "status": "almost",
                  "note": "Its rounds explode on ARCs and leave a fire that burns ARCs and raiders. Not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Hullcracker (Mag Reload)",
                  "technical": "DA_Item_Launcher_AntiArc_Medium_01_MagReload",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Hullcracker, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Rascal",
                  "technical": "DA_Item_Launcher_AntiArc_SingleShot_01",
                  "status": "almost",
                  "note": "Draws, aims, fires rounds that explode and reloads. It destroys turrets. That its explosions did not show where they hit is fixed for hits up to 50 meters away, not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Rascal",
                  "technical": "DA_Item_Launcher_AntiArc_SingleShot_01_Ascended",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Rascal, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Rascal (High Velocity)",
                  "technical": "DA_Item_Launcher_AntiArc_SingleShot_01_HighVelocity",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Rascal, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Rascal (High Velocity, Incendiary Rounds)",
                  "technical": "DA_Item_Launcher_AntiArc_SingleShot_01_HighVelocity_IncendiaryRounds",
                  "status": "almost",
                  "note": "Its rounds explode on ARCs and leave a fire that burns ARCs and raiders. Not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Rascal (High Velocity, Sprint Shooting)",
                  "technical": "DA_Item_Launcher_AntiArc_SingleShot_01_HighVelocity_SprintShooting",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Rascal, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Rascal (High Velocity, Sprint Shooting, Incendiary Rounds)",
                  "technical": "DA_Item_Launcher_AntiArc_SingleShot_01_HighVelocity_SprintShooting_IncendiaryRounds",
                  "status": "almost",
                  "note": "Its rounds explode on ARCs and leave a fire that burns ARCs and raiders. Not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Rascal (Incendiary Rounds)",
                  "technical": "DA_Item_Launcher_AntiArc_SingleShot_01_IncendiaryRounds",
                  "status": "almost",
                  "note": "Its rounds explode on ARCs and leave a fire that burns ARCs and raiders. Not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Rascal (Sprint Shooting)",
                  "technical": "DA_Item_Launcher_AntiArc_SingleShot_01_SprintShooting",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Rascal, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Rascal (Sprint Shooting, Incendiary Rounds)",
                  "technical": "DA_Item_Launcher_AntiArc_SingleShot_01_SprintShooting_IncendiaryRounds",
                  "status": "almost",
                  "note": "Its rounds explode on ARCs and leave a fire that burns ARCs and raiders. Not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Equalizer",
                  "technical": "DA_Item_Special_BeamRifle_01",
                  "status": "almost",
                  "note": "Draws, aims, fires its beam and reloads.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Equalizer (Anti Weak Point)",
                  "technical": "DA_Item_Special_BeamRifle_01_AntiWeakPoint",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Equalizer, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Equalizer (Anti Weak Point, Bigger Mag)",
                  "technical": "DA_Item_Special_BeamRifle_01_AntiWeakPoint_BiggerMag",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Equalizer, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Equalizer",
                  "technical": "DA_Item_Special_BeamRifle_01_Ascended",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Equalizer, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Equalizer (Bigger Mag)",
                  "technical": "DA_Item_Special_BeamRifle_01_BiggerMag",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Equalizer, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Equalizer (Ramping Damage)",
                  "technical": "DA_Item_Special_BeamRifle_01_RampingDamage",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Equalizer, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Equalizer (Ramping Damage, Bigger Mag)",
                  "technical": "DA_Item_Special_BeamRifle_01_RampingDamage_BiggerMag",
                  "status": "almost",
                  "note": "Draws, aims, fires and reloads like the Equalizer, with its own changes; not yet shown in a live run.",
                  "waitingOn": [
                    "pvp",
                    "durability",
                    "dropping",
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                }
              ]
            }
          ]
        },
        {
          "name": "Ammunition",
          "children": [
            {
              "name": "Energy Clip",
              "technical": "DA_Item_EnergyAmmo",
              "status": "almost",
              "note": "Loaded into its guns. Crafting and looting it are in, but not yet shown in a live run.",
              "waitingOn": [
                "crafting",
                "field-crafting"
              ]
            },
            {
              "name": "Heavy Ammo",
              "technical": "DA_Item_HeavyAmmo",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "field-crafting"
              ]
            },
            {
              "name": "Launcher Ammo",
              "technical": "DA_Item_LauncherAmmo",
              "status": "almost",
              "note": "Loaded into its guns. Crafting and looting it are in, but not yet shown in a live run.",
              "waitingOn": [
                "crafting",
                "field-crafting"
              ]
            },
            {
              "name": "Light Ammo",
              "technical": "DA_Item_LightAmmo",
              "status": "almost",
              "note": "Loaded into its guns. Crafting and looting it are in, but not yet shown in a live run.",
              "waitingOn": [
                "crafting",
                "field-crafting"
              ]
            },
            {
              "name": "Medium Ammo",
              "technical": "DA_Item_MediumAmmo",
              "status": "almost",
              "note": "Loaded into its guns. Crafting and looting it are in, but not yet shown in a live run.",
              "waitingOn": [
                "crafting",
                "field-crafting"
              ]
            },
            {
              "name": "Shotgun Ammo",
              "technical": "DA_Item_ShotgunAmmo",
              "status": "almost",
              "note": "Loaded into its guns. Crafting and looting it are in, but not yet shown in a live run.",
              "waitingOn": [
                "crafting",
                "field-crafting"
              ]
            }
          ]
        },
        {
          "name": "Weapon mods",
          "children": [
            {
              "name": "Light magazines",
              "children": [
                {
                  "name": "Extended Light Mag I",
                  "technical": "DA_Item_WeaponMod_MagazineLight_Extended_01",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Extended Light Mag II",
                  "technical": "DA_Item_WeaponMod_MagazineLight_Extended_02",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Extended Light Mag III",
                  "technical": "DA_Item_WeaponMod_MagazineLight_Extended_03",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                }
              ]
            },
            {
              "name": "Medium magazines",
              "children": [
                {
                  "name": "Extended Medium Mag I",
                  "technical": "DA_Item_WeaponMod_MagazineMedium_Extended_01",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Extended Medium Mag II",
                  "technical": "DA_Item_WeaponMod_MagazineMedium_Extended_02",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Extended Medium Mag III",
                  "technical": "DA_Item_WeaponMod_MagazineMedium_Extended_03",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                }
              ]
            },
            {
              "name": "Shotgun magazines",
              "children": [
                {
                  "name": "Extended Shotgun Mag I",
                  "technical": "DA_Item_WeaponMod_MagazineShotgun_Extended_01",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Extended Shotgun Mag II",
                  "technical": "DA_Item_WeaponMod_MagazineShotgun_Extended_02",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Extended Shotgun Mag III",
                  "technical": "DA_Item_WeaponMod_MagazineShotgun_Extended_03",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                }
              ]
            },
            {
              "name": "Muzzles",
              "children": [
                {
                  "name": "Muzzle Brake I",
                  "technical": "DA_Item_WeaponMod_Muzzle_Brake_01",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Muzzle Brake II",
                  "technical": "DA_Item_WeaponMod_Muzzle_Brake_02",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Muzzle Brake III",
                  "technical": "DA_Item_WeaponMod_Muzzle_Brake_03",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Compensator I",
                  "technical": "DA_Item_WeaponMod_Muzzle_Compensator_01",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Compensator II",
                  "technical": "DA_Item_WeaponMod_Muzzle_Compensator_02",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Compensator III",
                  "technical": "DA_Item_WeaponMod_Muzzle_Compensator_03",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Extended Barrel I",
                  "technical": "DA_Item_WeaponMod_Muzzle_ExtendedBarrel_01",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Extended Barrel II",
                  "technical": "DA_Item_WeaponMod_Muzzle_ExtendedBarrel_02",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Extended Barrel III",
                  "technical": "DA_Item_WeaponMod_Muzzle_ExtendedBarrel_03",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Silencer I",
                  "technical": "DA_Item_WeaponMod_Muzzle_Silencer_01",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Silencer II",
                  "technical": "DA_Item_WeaponMod_Muzzle_Silencer_02",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Silencer III",
                  "technical": "DA_Item_WeaponMod_Muzzle_Silencer_03",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                }
              ]
            },
            {
              "name": "Shotgun muzzles",
              "children": [
                {
                  "name": "Shotgun Choke I",
                  "technical": "DA_Item_WeaponMod_ShotgunMuzzle_Choke_01",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Shotgun Choke II",
                  "technical": "DA_Item_WeaponMod_ShotgunMuzzle_Choke_02",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Shotgun Choke III",
                  "technical": "DA_Item_WeaponMod_ShotgunMuzzle_Choke_03",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Shotgun Silencer",
                  "technical": "DA_Item_WeaponMod_ShotgunMuzzle_Silencer_01",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                }
              ]
            },
            {
              "name": "Stocks",
              "children": [
                {
                  "name": "Kinetic Converter",
                  "technical": "DA_Item_WeaponMod_Stock_ActiveStabilizer_01",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Lightweight Stock",
                  "technical": "DA_Item_WeaponMod_Stock_Lightweight_01",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Padded Stock",
                  "technical": "DA_Item_WeaponMod_Stock_Padded_01",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Stable Stock I",
                  "technical": "DA_Item_WeaponMod_Stock_Stable_01",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu and in raids. Its effect is too small to judge by eye; an automated test measures that recoil and spread go away in 80 % of the time, as in the game data. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Stable Stock II",
                  "technical": "DA_Item_WeaponMod_Stock_Stable_02",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu and in raids. Its effect is too small to judge by eye; an automated test measures that recoil and spread go away in 65 % of the time, as in the game data. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Stable Stock III",
                  "technical": "DA_Item_WeaponMod_Stock_Stable_03",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu and in raids. Its effect is too small to judge by eye; an automated test measures that recoil and spread go away in half the time, as in the game data. Dropped pickup mod visuals replicated (PR #246)."
                }
              ]
            },
            {
              "name": "Underbarrels",
              "children": [
                {
                  "name": "Angled Grip I",
                  "technical": "DA_Item_WeaponMod_UnderBarrel_AngledGrip_01",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids; not yet shown in a live run. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Angled Grip II",
                  "technical": "DA_Item_WeaponMod_UnderBarrel_AngledGrip_02",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids; not yet shown in a live run. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Angled Grip III",
                  "technical": "DA_Item_WeaponMod_UnderBarrel_AngledGrip_03",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids; not yet shown in a live run. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Horizontal Grip",
                  "technical": "DA_Item_WeaponMod_UnderBarrel_HorizontalGrip_01",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids; not yet shown in a live run. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Vertical Grip I",
                  "technical": "DA_Item_WeaponMod_UnderBarrel_VerticalGrip_01",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids; not yet shown in a live run. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Vertical Grip II",
                  "technical": "DA_Item_WeaponMod_UnderBarrel_VerticalGrip_02",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids; not yet shown in a live run. Dropped pickup mod visuals replicated (PR #246)."
                },
                {
                  "name": "Vertical Grip III",
                  "technical": "DA_Item_WeaponMod_UnderBarrel_VerticalGrip_03",
                  "status": "done",
                  "note": "Fitted to a weapon in the menu, and its effect counts in raids; not yet shown in a live run. Dropped pickup mod visuals replicated (PR #246)."
                }
              ]
            }
          ]
        },
        {
          "name": "Shields",
          "children": [
            {
              "name": "Heavy Shield",
              "technical": "DA_Item_Armor_HeavyBody",
              "status": "almost",
              "note": "Equip charge-up (PR #248), 52.5% mitigation, 10% run/sprint slowdown, and durability break implemented and verified; not yet shown in a live run.",
              "waitingOn": [
                "durability"
              ]
            },
            {
              "name": "Light Shield",
              "technical": "DA_Item_Armor_LightBody",
              "status": "almost",
              "note": "Equip charge-up (PR #248), 40% mitigation, and durability break implemented and verified; equip charge-up not yet shown in a live run.",
              "waitingOn": [
                "durability"
              ]
            },
            {
              "name": "Medium Shield",
              "technical": "DA_Item_Armor_MediumBody",
              "status": "almost",
              "note": "Equip charge-up (PR #248), 42.5% mitigation, 5% run/sprint slowdown, and durability break implemented and verified; slowdown and equip charge-up not yet shown in a live run.",
              "waitingOn": [
                "durability"
              ]
            }
          ]
        },
        {
          "name": "Augments",
          "children": [
            {
              "name": "Combat Mk. 1",
              "technical": "DA_Item_Augment_Combat_T1",
              "status": "almost",
              "waitingOn": [
                "augment-skills",
                "encumbrance",
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Combat Mk. 2",
              "technical": "DA_Item_Augment_Combat_T2",
              "status": "almost",
              "note": "Equipping it selects its own loadout frame, with that frame's places and carrying limit, including its Auxiliary slot, which refuses items that don't belong there.",
              "waitingOn": [
                "augment-skills",
                "encumbrance"
              ]
            },
            {
              "name": "Combat Mk. 3 (Aggressive)",
              "technical": "DA_Item_Augment_Combat_T3_Aggressive",
              "status": "almost",
              "note": "Equipping it selects its own loadout frame, with that frame's places and carrying limit, including its Auxiliary slot.",
              "waitingOn": [
                "augment-skills",
                "encumbrance"
              ]
            },
            {
              "name": "Combat Mk. 3 (Flanking)",
              "technical": "DA_Item_Augment_Combat_T3_Flanking",
              "status": "almost",
              "note": "Equipping it selects its own loadout frame, with that frame's places and carrying limit, including its three Auxiliary slots, which refuse items that don't belong there.",
              "waitingOn": [
                "augment-skills",
                "encumbrance"
              ]
            },
            {
              "name": "Free Loadout Augment",
              "technical": "DA_Item_Augment_Looting_FreeLoadout",
              "status": "almost",
              "note": "Its slots and carrying limit work in the menu and in raids; not yet shown in a live run.",
              "waitingOn": [
                "encumbrance"
              ]
            },
            {
              "name": "Looting Mk. 1",
              "technical": "DA_Item_Augment_Looting_T1",
              "status": "almost",
              "waitingOn": [
                "augment-skills",
                "encumbrance",
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Looting Mk. 2",
              "technical": "DA_Item_Augment_Looting_T2",
              "status": "almost",
              "note": "Equipping it selects its own loadout frame, with that frame's places and carrying limit, including its three Auxiliary slots, which refuse items that don't belong there.",
              "waitingOn": [
                "augment-skills",
                "encumbrance"
              ]
            },
            {
              "name": "Looting Mk. 3 (Cautious)",
              "technical": "DA_Item_Augment_Looting_T3_Cautious",
              "status": "almost",
              "note": "Its slots and carrying limit work in the menu and in raids; not yet shown in a live run.",
              "waitingOn": [
                "augment-skills",
                "encumbrance"
              ]
            },
            {
              "name": "Looting Mk. 3 (Survivor)",
              "technical": "DA_Item_Augment_Looting_T3_DBNO",
              "status": "almost",
              "note": "Equipping it selects its own loadout frame, with that frame's places and carrying limit, including its Auxiliary slot, which refuses items that don't belong there.",
              "waitingOn": [
                "augment-skills",
                "encumbrance"
              ]
            },
            {
              "name": "Tactical Mk. 3 (Revival)",
              "technical": "DA_Item_Augment_Raider_T4_Revival",
              "status": "almost",
              "note": "Its slots and carrying limit work in the menu and in raids; not yet shown in a live run.",
              "waitingOn": [
                "augment-skills",
                "encumbrance"
              ]
            },
            {
              "name": "Looting Mk. 3 (Safekeeper)",
              "technical": "DA_Item_Augment_Raider_T4_Safekeeper",
              "status": "almost",
              "note": "Equipping it selects its own loadout frame, with that frame's places and carrying limit, including its Auxiliary slot; not yet shown in a live run.",
              "waitingOn": [
                "augment-skills",
                "encumbrance"
              ]
            },
            {
              "name": "Tactical Mk. 1",
              "technical": "DA_Item_Augment_Utility_T1",
              "status": "almost",
              "waitingOn": [
                "augment-skills",
                "encumbrance",
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Tactical Mk. 2",
              "technical": "DA_Item_Augment_Utility_T2",
              "status": "almost",
              "note": "Equipping it selects its own loadout frame, with that frame's places and carrying limit, including its Auxiliary slot; not yet shown in a live run.",
              "waitingOn": [
                "augment-skills",
                "encumbrance"
              ]
            },
            {
              "name": "Tactical Mk. 3 (Defensive)",
              "technical": "DA_Item_Augment_Utility_T3_Defensive",
              "status": "almost",
              "note": "Its slots and carrying limit work in the menu and in raids; not yet shown in a live run.",
              "waitingOn": [
                "augment-skills",
                "encumbrance"
              ]
            },
            {
              "name": "Tactical Mk. 3 (Healing)",
              "technical": "DA_Item_Augment_Utility_T3_Healing",
              "status": "almost",
              "note": "Equipping it selects its own loadout frame, with that frame's places and carrying limit, including its Auxiliary slot; not yet shown in a live run.",
              "waitingOn": [
                "augment-skills",
                "encumbrance"
              ]
            },
            {
              "name": "Tactical Mk. 3 (Smoke)",
              "technical": "DA_Item_Augment_Utility_T3_Smoke",
              "status": "almost",
              "note": "Equipping it selects its own loadout frame, with that frame's places and carrying limit, including its Auxiliary slot; not yet shown in a live run.",
              "waitingOn": [
                "augment-skills",
                "encumbrance"
              ]
            }
          ]
        },
        {
          "name": "Melee",
          "children": [
            {
              "name": "Raider Tool",
              "technical": "DA_Item_BasicMeleeWeapon",
              "status": "done",
              "note": "Swings, uses stamina, hurts ARCs on the struck hull part (PR #247) and hurts raiders; hits on raiders and struck-part hits are not yet shown in a live run."
            }
          ]
        }
      ]
    },
    {
      "name": "Items",
      "children": [
        {
          "name": "Healing & recovery",
          "children": [
            {
              "name": "Adrenaline Shot",
              "technical": "DA_Item_AdrenalinShot",
              "status": "almost",
              "note": "Gives stamina at once and for ten seconds after.",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Surge Shield Recharger",
              "technical": "DA_Item_Armorpack",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Agave Juice",
              "technical": "DA_Item_Consumable_AgaveJuice",
              "status": "almost",
              "note": "Drinking it costs 5 health, past the shield, and gives stamina for 12.5 seconds.",
              "waitingOn": [
                "healing"
              ]
            },
            {
              "name": "Fruit Mix",
              "technical": "DA_Item_Consumable_FruitMix",
              "status": "almost",
              "note": "Eating it gives health and stamina.",
              "waitingOn": [
                "healing"
              ]
            },
            {
              "name": "Shield Recharger",
              "technical": "DA_Item_Consumable_ShieldOverTimePack",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-crafting",
                "field-salvage"
              ]
            },
            {
              "name": "Defibrillator",
              "technical": "DA_Item_Defibrillator",
              "status": "present",
              "note": "Revives the nearest downed raider within reach. Not yet shown in a live run.",
              "waitingOn": [
                "downed-revive"
              ]
            },
            {
              "name": "Herbal Bandage",
              "technical": "DA_Item_HealingHoT_Improvised",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-crafting",
                "field-salvage"
              ]
            },
            {
              "name": "Sterilized Bandage",
              "technical": "DA_Item_HealingHoT_Medium",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Bandage",
              "technical": "DA_Item_HealingHoT_Small",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-crafting",
                "field-salvage"
              ]
            },
            {
              "name": "Vita Shot",
              "technical": "DA_Item_HealthPack_01",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Vita Spray",
              "technical": "DA_Item_HealthSpray",
              "status": "working",
              "note": "Heals who holds it, and with its secondary use the raiders in front of them, also those of other squads. It wears until it is empty. That it heals the raiders in front is not yet shown in a live run.",
              "waitingOn": [
                "healing"
              ]
            },
            {
              "name": "Integrated Defibrillator",
              "technical": "DA_Item_IntegratedDefibrillator",
              "status": "present",
              "note": "Part of an augment. Revives the nearest downed raider within reach. Not yet shown in a live run.",
              "waitingOn": [
                "downed-revive",
                "augment-skills"
              ]
            },
            {
              "name": "Integrated Shield Recharger",
              "technical": "DA_Item_IntegratedShieldRepair",
              "status": "almost",
              "waitingOn": [
                "augment-skills"
              ]
            }
          ]
        },
        {
          "name": "Grenades & throwables",
          "children": [
            {
              "name": "Snap Blast Grenade",
              "technical": "DA_Item_BasicStickyGrenade",
              "status": "present",
              "note": "Can be thrown, sticks to what it hits first, an ARC or a raider of another squad too, goes along with them and goes off three seconds later. An ARC it sticks to turns on who threw it. ARCs do not hear it go off yet. Not yet shown in a live run."
            },
            {
              "name": "Crash Mat",
              "technical": "DA_Item_CrashPad",
              "status": "present",
              "note": "Can be carried, but not thrown yet.",
              "waitingOn": [
                "throwables"
              ]
            },
            {
              "name": "Blaze Grenade",
              "technical": "DA_Item_DoTGrenade",
              "status": "working",
              "note": "Fork PR #38 (in wave3/full-sync-base 6196c32c): IncendiaryGrenade fire cloud using GE_Burning / Thermal damage.",
              "waitingOn": [
                "throwables"
              ]
            },
            {
              "name": "Firecracker",
              "technical": "DA_Item_Firecrackers",
              "status": "present",
              "note": "Can be carried, but not thrown yet.",
              "waitingOn": [
                "throwables"
              ]
            },
            {
              "name": "Cloud of Renewal",
              "technical": "DA_Item_HealthCloud",
              "status": "working",
              "note": "Merged upstream #754 (in fork/main 6c543ec4): Cloud of Renewal healing cloud on revive."
            },
            {
              "name": "Heavy Fuze Grenade",
              "technical": "DA_Item_HEGrenade",
              "status": "working",
              "note": "Thrown, bounces and goes off after its time. It rolls on after it lands. A right click cancels the throw, and it pushes away who is near; neither is shown in a live run yet."
            },
            {
              "name": "Seeker Grenade",
              "technical": "DA_Item_HomingMissileGrenade",
              "status": "working",
              "note": "Merged in PR #54 (6218a2f6): homing sub-munition and cluster rocket detonation wired in RaidWorld; untested in a live raid.",
              "waitingOn": [
                "throwables"
              ]
            },
            {
              "name": "Wolfpack",
              "technical": "DA_Item_ScatterMissileGrenade",
              "status": "working",
              "note": "Merged in PR #54 (6218a2f6): homing sub-munition and cluster rocket detonation wired in RaidWorld; untested in a live raid.",
              "waitingOn": [
                "throwables"
              ]
            },
            {
              "name": "Smoke Grenade",
              "technical": "DA_Item_SmokeGrenade",
              "status": "working",
              "note": "Fork PR #38 (in wave3/full-sync-base 6196c32c): full SmokeGrenade cloud definition (350 cm, 20 s) on detonation.",
              "waitingOn": [
                "throwables"
              ]
            },
            {
              "name": "Showstopper",
              "technical": "DA_Item_StunGrenade",
              "status": "working",
              "note": "Fork PR #38 (in wave3/full-sync-base 6196c32c): stun cloud effect wired on grenade detonation.",
              "waitingOn": [
                "throwables"
              ]
            },
            {
              "name": "Blue Light Stick",
              "technical": "DA_Item_Throwable_Glowstick_Blue",
              "status": "present",
              "note": "Can be carried, but not thrown yet.",
              "waitingOn": [
                "throwables"
              ]
            },
            {
              "name": "Green Light Stick",
              "technical": "DA_Item_Throwable_Glowstick_Green",
              "status": "present",
              "note": "Can be carried, but not thrown yet.",
              "waitingOn": [
                "throwables"
              ]
            },
            {
              "name": "Red Light Stick",
              "technical": "DA_Item_Throwable_Glowstick_Red",
              "status": "present",
              "note": "Can be carried, but not thrown yet.",
              "waitingOn": [
                "throwables"
              ]
            },
            {
              "name": "Yellow Light Stick",
              "technical": "DA_Item_Throwable_Glowstick_Yellow",
              "status": "present",
              "note": "Can be carried, but not thrown yet.",
              "waitingOn": [
                "throwables"
              ]
            },
            {
              "name": "Light Impact Grenade",
              "technical": "DA_Item_Throwable_ImpactGrenade_Small",
              "status": "present",
              "note": "Thrown, goes off on impact, hurts players and ARCs, and pushes them away. Not yet shown in a live run."
            },
            {
              "name": "Shrapnel Grenade",
              "technical": "DA_Item_Throwable_ShrapnelGrenade",
              "status": "present",
              "note": "Can be thrown, bounces and goes off two seconds after the throw. Raiders take half as much damage again as ARCs. ARCs do not hear it go off yet. Not yet shown in a live run."
            },
            {
              "name": "Li'l Smoke Grenade",
              "technical": "DA_Item_Throwable_SmokeGrenade_Small",
              "status": "present",
              "note": "Can be carried, but not thrown yet.",
              "waitingOn": [
                "throwables"
              ]
            },
            {
              "name": "Gas Grenade",
              "technical": "DA_Item_Throwable_StaminaDoTGrenade",
              "status": "present",
              "note": "Can be thrown and turns into a cloud of gas at what it hits first. The gas takes the stamina of every raider in it for ten seconds, their own squad's too. ARCs do not hear it go off yet. Not yet shown in a live run."
            },
            {
              "name": "Tagging Grenade",
              "technical": "DA_Item_Throwable_TaggingGrenade",
              "status": "working",
              "note": "Merged in PR #45 (41783edc) + PR #52 (c85056af): server-side tagging effect and TaggingComponent highlight RPC wired; untested in a live raid.",
              "waitingOn": [
                "throwables"
              ]
            },
            {
              "name": "Yank Grenade",
              "technical": "DA_Item_Throwable_TetherGrenade",
              "status": "working",
              "note": "Merged in PR #45 (41783edc): server-side tether effect wired in RaidWorld; client visuals untested in a live raid.",
              "waitingOn": [
                "throwables"
              ]
            },
            {
              "name": "Trailblazer",
              "technical": "DA_Item_Throwable_Trailblazer",
              "status": "present",
              "note": "Can be carried, but not thrown yet.",
              "waitingOn": [
                "throwables"
              ]
            },
            {
              "name": "Lure Grenade",
              "technical": "DA_Item_ThrowableDecoy",
              "status": "present",
              "note": "Can be carried, but not thrown yet.",
              "waitingOn": [
                "throwables"
              ]
            },
            {
              "name": "Unkown item",
              "technical": "DA_Item_HomingMissile",
              "status": "present",
              "note": "Not an item players carry: the game files list it among the missiles that ARCs fire."
            },
            {
              "name": "Volcanic Rock",
              "technical": "DA_Item_Throwable_VolcanicRock",
              "status": "present",
              "note": "Thrown, hurts and pushes back on impact."
            }
          ]
        },
        {
          "name": "Mines",
          "children": [
            {
              "name": "Explosive Mine",
              "technical": "DA_Item_Deployable_JumpMine_Explosive",
              "status": "working",
              "note": "Raiders put it down; it jumps up and bursts when a foe or an ARC comes near, which is not yet shown in a live run, or when it is shot. Disarming it leaves its item in its place to pick up, which is not yet shown in a live run. How much it slows down in the air is a guess."
            },
            {
              "name": "Jolt Mine",
              "technical": "DA_Item_JoltMine",
              "status": "working",
              "note": "Raiders put it down; it jumps up, and its burst stuns the raiders and ARCs near it. Disarming it leaves its item in its place to pick up, which is not yet shown in a live run. That it stuns every ARC as a whole and equally long is a guess, and an ARC does not show that it is stunned. Its effect on ARCs, and that it goes off when one comes near, are not yet shown in a live run."
            },
            {
              "name": "Pulse Mine",
              "technical": "DA_Item_JumpMine_Impulse",
              "status": "working",
              "note": "Raiders put it down; it jumps up, and its burst pushes the raiders and ARCs near it away and hurts nobody. Disarming it leaves its item in its place to pick up, which is not yet shown in a live run. That walls shield from it is a guess. Its effect on ARCs, and that it goes off when one comes near, are not yet shown in a live run."
            },
            {
              "name": "Gas Mine",
              "technical": "DA_Item_JumpMine_StaminaDoT",
              "status": "working",
              "note": "Raiders put it down; it jumps up, and its burst leaves a cloud of gas that takes the stamina of every raider in it and keeps them from sprinting. Disarming it leaves its item in its place to pick up, which is not yet shown in a live run. That the gas reaches through walls is a guess. That it goes off when a foe or an ARC comes near is not yet shown in a live run."
            },
            {
              "name": "Blaze Grenade Trap",
              "technical": "DA_Item_LaserTrap_DoTGrenade",
              "status": "working",
              "note": "Upstream PRs #141/#758: Blaze Grenade Trap lifecycle.",
              "waitingOn": [
                "deployables"
              ]
            },
            {
              "name": "Smoke Grenade Trap",
              "technical": "DA_Item_LaserTrap_SmokeGrenade",
              "status": "working",
              "note": "Upstream PRs #141/#758: Smoke Grenade Trap lifecycle.",
              "waitingOn": [
                "deployables"
              ]
            },
            {
              "name": "Gas Grenade Trap",
              "technical": "DA_Item_LaserTrap_StaminaDoT",
              "status": "working",
              "note": "Upstream PRs #141/#758: Gas Grenade Trap lifecycle.",
              "waitingOn": [
                "deployables"
              ]
            },
            {
              "name": "Lure Grenade Trap",
              "technical": "DA_Item_LaserTrap_ThrowableDecoy",
              "status": "working",
              "note": "Upstream PRs #141/#758: Lure Grenade Trap lifecycle.",
              "waitingOn": [
                "deployables"
              ]
            },
            {
              "name": "Trigger 'Nade",
              "technical": "DA_Item_StickyRemoteGrenade",
              "status": "working",
              "note": "Fork PR #49 (feat/trigger-nade-vertical-slice, 16a99c58): ThrowableReader + WorldTriggerNades vertical slice; Apollo Sparks Fly quest (#39).",
              "waitingOn": [
                "throwables"
              ]
            },
            {
              "name": "Deadline",
              "technical": "DA_Item_TimedMine_Explosive",
              "status": "working",
              "note": "Upstream PRs #759/#763: Deadline (TimedMine) extract & WorldTimedMines lifecycle.",
              "waitingOn": [
                "deployables"
              ]
            }
          ]
        },
        {
          "name": "Deployables & tools",
          "children": [
            {
              "name": "Remote Raider Flare",
              "technical": "DA_Item_Deployable_RemoteFlareTrap",
              "status": "working",
              "note": "Upstream PRs #141/#767: Remote Raider Flare WorldRemoteFlareTraps lifecycle.",
              "waitingOn": [
                "deployables"
              ]
            },
            {
              "name": "Barricade Kit",
              "technical": "DA_Item_DeployableBarricade",
              "status": "working",
              "note": "Merged upstream #748 (in fork/main 6c543ec4): deployable barricades end-to-end."
            },
            {
              "name": "Door Blocker",
              "technical": "DA_Item_DoorBlocker",
              "status": "working",
              "note": "Upstream PRs #755/#764: Door Blocker extract & WorldDoorBlockers lifecycle.",
              "waitingOn": [
                "deployables"
              ]
            },
            {
              "name": "Surge Coil",
              "technical": "DA_Item_EmitterTrap_TeslaCoil",
              "status": "working",
              "note": "Merged PR #15 (438adfe3): Tesla Coil emitter trap with periodic zaps, self-damage, and disarming (fixed in 84feed1e); upstream #753/#762.",
              "waitingOn": [
                "deployables"
              ]
            },
            {
              "name": "Fireworks Box",
              "technical": "DA_Item_RemoteTrap_FireworkBox",
              "status": "working",
              "note": "Merged PR #2 (c974e87f): Firework Box health-triggered volley trap wired in RaidWorld; upstream #141/#749.",
              "waitingOn": [
                "deployables"
              ]
            },
            {
              "name": "Emperor Beacon",
              "technical": "DA_Item_Transmitter",
              "status": "present",
              "note": "Raiders set it down under open sky in a Redirection raid. Its drop lands 22 seconds later, hurts and pushes who is below, and can be breached and searched. What is inside is a guess, and that it can't be set down in other raids is a choice of ARES. Debris hits around it before that, with an effect where each piece lands, and its large pieces can be searched. From where it falls, what is in it and that an empty piece goes away are guesses. Not yet shown in a live run."
            },
            {
              "name": "White Flag",
              "technical": "DA_Item_WhiteFlag",
              "status": "present",
              "note": "Can be carried, but not put down yet.",
              "waitingOn": [
                "deployables"
              ]
            },
            {
              "name": "Zipline",
              "technical": "DA_Item_Zipline",
              "status": "working",
              "note": "Merged upstream #752 (in fork/main 6c543ec4): player-placed ziplines end-to-end."
            }
          ]
        },
        {
          "name": "Gadgets",
          "children": [
            {
              "name": "Photoelectric Cloak",
              "technical": "DA_Item_ARCFriendifierGadgetV2",
              "status": "present",
              "note": "Hides you from ARC sight while it is on and uses up gadget power. Not tried in a raid yet.",
              "waitingOn": [
                "gadgets"
              ]
            },
            {
              "name": "Basic Camera",
              "technical": "DA_Item_BasicCamera",
              "status": "working",
              "note": "Takes photos, zooms and turns around for selfies. Photos count for quests, which is not yet shown in a live run.",
              "waitingOn": [
                "gadgets"
              ]
            },
            {
              "name": "Advanced Camera",
              "technical": "DA_Item_Camera",
              "status": "working",
              "note": "Works like the Basic Camera, with focus and aperture set by hand.",
              "waitingOn": [
                "gadgets"
              ]
            },
            {
              "name": "Binoculars",
              "technical": "DA_Item_CommonBinoculars",
              "status": "working",
              "note": "Upstream PR #140: Binoculars wired into GadgetCatalog with 10/s drain.",
              "waitingOn": [
                "gadgets"
              ]
            },
            {
              "name": "Noisemaker",
              "technical": "DA_Item_Deployable_SoundTrap",
              "status": "working",
              "note": "Upstream PRs #141/#772: Noisemaker (SoundTrap) WorldSoundTraps lifecycle.",
              "waitingOn": [
                "deployables"
              ]
            },
            {
              "name": "Acoustic Guitar",
              "technical": "DA_Item_Gadget_Instrument_AcousticGuitar",
              "status": "present",
              "note": "Can be carried, but not used yet.",
              "waitingOn": [
                "gadgets"
              ]
            },
            {
              "name": "Banjo",
              "technical": "DA_Item_Gadget_Instrument_Banjo",
              "status": "present",
              "note": "Can be carried, but not used yet.",
              "waitingOn": [
                "gadgets"
              ]
            },
            {
              "name": "Recorder",
              "technical": "DA_Item_Gadget_Instrument_Flute",
              "status": "present",
              "note": "Can be carried, but not used yet.",
              "waitingOn": [
                "gadgets"
              ]
            },
            {
              "name": "Harmonica",
              "technical": "DA_Item_Gadget_Instrument_Harmonica",
              "status": "present",
              "note": "Can be carried, but not used yet.",
              "waitingOn": [
                "gadgets"
              ]
            },
            {
              "name": "Shaker",
              "technical": "DA_Item_Gadget_Instrument_Shaker",
              "status": "present",
              "note": "Can be carried, but not used yet.",
              "waitingOn": [
                "gadgets"
              ]
            },
            {
              "name": "Grappling Hook",
              "technical": "DA_Item_GrapplingHook",
              "status": "working",
              "note": "Can be drawn, aimed, thrown, cancelled, climbed and swung on. Others see the hook and its rope, which is not yet shown in a live run. The server does not wrap the rope around edges, and others don't see the swing's pose. The wear per hook is a guess.",
              "waitingOn": [
                "durability"
              ]
            },
            {
              "name": "Integrated Binoculars",
              "technical": "DA_Item_IntegratedBinoculars",
              "status": "present",
              "note": "Part of an augment. They work like the normal binoculars. Not tried in a raid yet.",
              "waitingOn": [
                "gadgets",
                "augment-skills"
              ]
            },
            {
              "name": "Dockmaster's Detector",
              "technical": "DA_Item_MetalDetector_01",
              "status": "present",
              "note": "Finds buried loot while it is on, which takes gadget power and wears it. How its signal grows is a guess. Not yet shown in a live run.",
              "waitingOn": [
                "gadgets"
              ]
            },
            {
              "name": "Mountaineer’s Detector",
              "technical": "DA_Item_MetalDetector_02",
              "status": "present",
              "note": "Finds buried loot like the Dockmaster's, and also shows the way; how it does is a guess. Not yet shown in a live run.",
              "waitingOn": [
                "gadgets"
              ]
            },
            {
              "name": "Powered Descender",
              "technical": "DA_Item_PoweredDescender",
              "status": "working",
              "note": "While its control is held in the air it keeps a fall from getting faster, for gadget power, and it wears. Shots at it do not take power from it yet.",
              "waitingOn": [
                "gadgets"
              ]
            },
            {
              "name": "Snap Hook",
              "technical": "DA_Item_SnapHook",
              "status": "almost",
              "note": "Raid leaves out the hook's own spread, so a frame sent with the hook in hand makes the client settle its spread at rest again.",
              "waitingOn": [
                "durability",
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Flame Spray",
              "technical": "DA_Item_SprayCan_Fire",
              "status": "working",
              "note": "Burns the raiders and ARCs in front of who sprays it, unless a wall stands between them. It wears until it is empty. That it burns raiders is not yet shown in a live run.",
              "waitingOn": [
                "gadgets"
              ]
            },
            {
              "name": "Tether Launcher",
              "technical": "DA_Item_TetherGun",
              "status": "present",
              "note": "Can be carried, but not used yet.",
              "waitingOn": [
                "gadgets"
              ]
            }
          ]
        },
        {
          "name": "Keys",
          "children": [
            {
              "name": "Raider Hatch Key",
              "technical": "DA_Item_KeyItem_RaiderHatchKey",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "field-crafting"
              ]
            },
            {
              "name": "Ancient Fort Security Code",
              "technical": "DA_Item_Salvage_AncientFortSecurityCode",
              "status": "present",
              "note": "A printer gives it when the gate of Blue Gate is locked, and the consoles there take it; it expires when its raider extracts. Not yet shown in a live run.",
              "waitingOn": [
                "blue-gate",
                "map-conditions"
              ]
            },
            {
              "name": "Blue Gate Confiscation Room Key",
              "technical": "DA_Item_Salvage_BlueGateUtilityKey1",
              "status": "almost",
              "waitingOn": [
                "blue-gate"
              ]
            },
            {
              "name": "Blue Gate Communication Tower Key",
              "technical": "DA_Item_Salvage_BlueGateUtilityKey2",
              "status": "almost",
              "waitingOn": [
                "blue-gate"
              ]
            },
            {
              "name": "Blue Gate Village Key",
              "technical": "DA_Item_Salvage_BlueGateUtilityKey3",
              "status": "almost",
              "waitingOn": [
                "blue-gate"
              ]
            },
            {
              "name": "Blue Gate Cellar Key",
              "technical": "DA_Item_Salvage_BlueGateUtilityKey4",
              "status": "almost",
              "waitingOn": [
                "blue-gate"
              ]
            },
            {
              "name": "Buried City Hospital Key",
              "technical": "DA_Item_Salvage_BuriedCityUtilityKey1",
              "status": "almost",
              "waitingOn": [
                "buried-city"
              ]
            },
            {
              "name": "Buried City JKV Employee Access Card",
              "technical": "DA_Item_Salvage_BuriedCityUtilityKey2",
              "status": "almost",
              "waitingOn": [
                "buried-city"
              ]
            },
            {
              "name": "Buried City Town Hall Key",
              "technical": "DA_Item_Salvage_BuriedCityUtilityKey3",
              "status": "almost",
              "waitingOn": [
                "buried-city"
              ]
            },
            {
              "name": "Buried City Residential Master Key",
              "technical": "DA_Item_Salvage_BuriedCityUtilityKey4",
              "status": "almost",
              "waitingOn": [
                "buried-city"
              ]
            },
            {
              "name": "Emperor Gateway Conduit",
              "technical": "DA_Item_Salvage_CollectorKey_01",
              "status": "working",
              "note": "It opens the gate of the fallen Emperor on Pendola Pass for everyone and is used up."
            },
            {
              "name": "Hidden Bunker Key",
              "technical": "DA_Item_Salvage_Community_Event_TT1_Bunker_Key",
              "status": "present",
              "note": "It opens the Hidden Bunker of the Spaceport for everyone and is used up. Not with the Hidden Bunker condition, whose antennas open it. That the doors open by themselves, all three together, is inferred."
            },
            {
              "name": "Dam Controlled Access Zone Key",
              "technical": "DA_Item_Salvage_DamControlledAccessZoneKey",
              "status": "done"
            },
            {
              "name": "Expired Security Code",
              "technical": "DA_Item_Salvage_ExpiredSecurityCode",
              "status": "present",
              "note": "What a security code turns into when its raider extracts with it; not yet shown in a live run."
            },
            {
              "name": "Pendola Pass Observatory Key",
              "technical": "DA_Item_Salvage_FrozenTrailObservatoryKey_01",
              "status": "almost",
              "waitingOn": [
                "pendola-pass"
              ]
            },
            {
              "name": "Pendola Pass Railyard Key",
              "technical": "DA_Item_Salvage_FrozenTrailRailYardKey_01",
              "status": "almost",
              "waitingOn": [
                "pendola-pass"
              ]
            },
            {
              "name": "Pendola Pass Train Station Key",
              "technical": "DA_Item_Salvage_FrozenTrailStationKey_01",
              "status": "almost",
              "waitingOn": [
                "pendola-pass"
              ]
            },
            {
              "name": "Pendola Pass Old Town Key",
              "technical": "DA_Item_Salvage_FrozenTrailVillageKey",
              "status": "almost",
              "waitingOn": [
                "pendola-pass"
              ]
            },
            {
              "name": "Stella Montis Security Checkpoint Key",
              "technical": "DA_Item_Salvage_MountainCompound_UtilityKey1",
              "status": "almost",
              "waitingOn": [
                "stella-montis"
              ]
            },
            {
              "name": "Stella Montis Medical Storage Key",
              "technical": "DA_Item_Salvage_MountainCompound_Utilitykey2",
              "status": "almost",
              "waitingOn": [
                "stella-montis"
              ]
            },
            {
              "name": "Stella Montis Archives Key",
              "technical": "DA_Item_Salvage_MountainCompound_UtilityKey3",
              "status": "almost",
              "waitingOn": [
                "stella-montis"
              ]
            },
            {
              "name": "Stella Montis Assembly Admin Key",
              "technical": "DA_Item_Salvage_MountainCompound_UtilityKey4",
              "status": "almost",
              "waitingOn": [
                "stella-montis"
              ]
            },
            {
              "name": "Patrol Car Key",
              "technical": "DA_Item_Salvage_PatrolCarKey",
              "status": "present",
              "note": "Can be carried and sold, but there is nothing it opens yet."
            },
            {
              "name": "Pilgrim's Peak Security Code",
              "technical": "DA_Item_Salvage_PilgrimsPeakSecurityCode",
              "status": "present",
              "note": "A printer gives it when the gate of Blue Gate is locked, and the consoles there take it; it expires when its raider extracts. Not yet shown in a live run.",
              "waitingOn": [
                "blue-gate",
                "map-conditions"
              ]
            },
            {
              "name": "Raider's Refuge Security Code",
              "technical": "DA_Item_Salvage_RaidersRefugeSecurityCode",
              "status": "present",
              "note": "A printer gives it when the gate of Blue Gate is locked, and the consoles there take it; it expires when its raider extracts. Not yet shown in a live run.",
              "waitingOn": [
                "blue-gate",
                "map-conditions"
              ]
            },
            {
              "name": "Riven Tides Crane House Keycard",
              "technical": "DA_Item_Salvage_RivenTidesCraneHouseKey",
              "status": "almost",
              "waitingOn": [
                "riven-tides"
              ]
            },
            {
              "name": "Riven Tides Hotel Keycard No. 102",
              "technical": "DA_Item_Salvage_RivenTidesHotelKey1",
              "status": "almost",
              "waitingOn": [
                "riven-tides"
              ]
            },
            {
              "name": "Riven Tides Hotel Keycard No. 107",
              "technical": "DA_Item_Salvage_RivenTidesHotelKey2",
              "status": "almost",
              "waitingOn": [
                "riven-tides"
              ]
            },
            {
              "name": "Riven Tides Hotel Keycard No. 113",
              "technical": "DA_Item_Salvage_RivenTidesHotelKey3",
              "status": "almost",
              "waitingOn": [
                "riven-tides"
              ]
            },
            {
              "name": "Riven Tides Hotel Keycard No. 205",
              "technical": "DA_Item_Salvage_RivenTidesHotelKey4",
              "status": "almost",
              "waitingOn": [
                "riven-tides"
              ]
            },
            {
              "name": "Riven Tides Hotel Keycard No. 208",
              "technical": "DA_Item_Salvage_RivenTidesHotelKey5",
              "status": "almost",
              "waitingOn": [
                "riven-tides"
              ]
            },
            {
              "name": "Riven Tides Hotel Keycard No. 311",
              "technical": "DA_Item_Salvage_RivenTidesHotelKey6",
              "status": "almost",
              "waitingOn": [
                "riven-tides"
              ]
            },
            {
              "name": "Riven Tides Hotel Keycard No. 404",
              "technical": "DA_Item_Salvage_RivenTidesHotelKey7",
              "status": "almost",
              "waitingOn": [
                "riven-tides"
              ]
            },
            {
              "name": "Riven Tides Classified Records Keycard",
              "technical": "DA_Item_Salvage_RivenTidesWaveBreakerKey1",
              "status": "almost",
              "waitingOn": [
                "riven-tides"
              ]
            },
            {
              "name": "Riven Tides Secure Storage Keycard",
              "technical": "DA_Item_Salvage_RivenTidesWaveBreakerKey2",
              "status": "almost",
              "waitingOn": [
                "riven-tides"
              ]
            },
            {
              "name": "Reinforced Reception Security Code",
              "technical": "DA_Item_Salvage_SecurityCode",
              "status": "present",
              "note": "A printer gives it when the gate of Blue Gate is locked, and the consoles there take it; it expires when its raider extracts. Not yet shown in a live run.",
              "waitingOn": [
                "blue-gate",
                "map-conditions"
              ]
            },
            {
              "name": "Spaceport Control Tower Key",
              "technical": "DA_Item_Salvage_SpaceportUtilityKey1",
              "status": "almost",
              "waitingOn": [
                "spaceport"
              ]
            },
            {
              "name": "Spaceport Trench Tower Key",
              "technical": "DA_Item_Salvage_SpaceportUtilityKey2",
              "status": "almost",
              "waitingOn": [
                "spaceport"
              ]
            },
            {
              "name": "Spaceport Container Storage Key",
              "technical": "DA_Item_Salvage_SpaceportUtilityKey3",
              "status": "almost",
              "waitingOn": [
                "spaceport"
              ]
            },
            {
              "name": "Spaceport Warehouse Key",
              "technical": "DA_Item_Salvage_SpaceportUtilityKey4",
              "status": "almost",
              "waitingOn": [
                "spaceport"
              ]
            },
            {
              "name": "Dam Testing Annex Key",
              "technical": "DA_Item_Salvage_TheDamUtilityKey1",
              "status": "done"
            },
            {
              "name": "Dam Control Tower Key",
              "technical": "DA_Item_Salvage_TheDamUtilityKey2",
              "status": "done"
            },
            {
              "name": "Dam Staff Room Key",
              "technical": "DA_Item_Salvage_TheDamUtilityKey3",
              "status": "done"
            },
            {
              "name": "Dam Surveillance Key",
              "technical": "DA_Item_Salvage_TheDamUtilityKey4",
              "status": "done"
            }
          ]
        },
        {
          "name": "Crafting materials",
          "children": [
            {
              "name": "Basic materials",
              "children": [
                {
                  "name": "Chemicals",
                  "technical": "DA_Item_Salvage_Chemicals",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "field-crafting"
                  ]
                },
                {
                  "name": "Fabric",
                  "technical": "DA_Item_Salvage_Fabric",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "field-crafting"
                  ]
                },
                {
                  "name": "Stencil Parts",
                  "technical": "DA_Item_Salvage_Paint",
                  "status": "almost",
                  "waitingOn": [
                    "crafting"
                  ]
                },
                {
                  "name": "Planks",
                  "technical": "DA_Item_Salvage_Planks",
                  "status": "almost",
                  "waitingOn": [
                    "crafting"
                  ]
                },
                {
                  "name": "Plastic Parts",
                  "technical": "DA_Item_Salvage_Plastic",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "field-crafting"
                  ]
                },
                {
                  "name": "Rubber Parts",
                  "technical": "DA_Item_Salvage_Rubber",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "field-crafting"
                  ]
                },
                {
                  "name": "Metal Parts",
                  "technical": "DA_Item_Salvage_ScrapMetal",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "field-crafting"
                  ]
                },
                {
                  "name": "Sheet Metal",
                  "technical": "DA_Item_Salvage_SheetMetal",
                  "status": "almost",
                  "waitingOn": [
                    "recycling"
                  ]
                }
              ]
            },
            {
              "name": "Topside materials",
              "children": [
                {
                  "name": "Moss",
                  "technical": "DA_Item_Consumable_Moss",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-crafting",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Advanced ARC Powercell",
                  "technical": "DA_Item_Salvage_AdvancedARCPowercell",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplified Fragments",
                  "technical": "DA_Item_Salvage_AscensionFragments",
                  "status": "almost",
                  "waitingOn": [
                    "recycling"
                  ]
                },
                {
                  "name": "Propellant Valve Assembly",
                  "technical": "DA_Item_Salvage_AscensionMaterial1",
                  "status": "almost",
                  "waitingOn": [
                    "crafting"
                  ]
                },
                {
                  "name": "Pressure Regulator",
                  "technical": "DA_Item_Salvage_AscensionMaterial2",
                  "status": "almost",
                  "waitingOn": [
                    "crafting"
                  ]
                },
                {
                  "name": "Fluted Rotor Core",
                  "technical": "DA_Item_Salvage_AscensionMaterial3",
                  "status": "almost",
                  "waitingOn": [
                    "crafting"
                  ]
                },
                {
                  "name": "Pneumatic Actuator",
                  "technical": "DA_Item_Salvage_AscensionMaterial4",
                  "status": "almost",
                  "waitingOn": [
                    "crafting"
                  ]
                },
                {
                  "name": "Battery",
                  "technical": "DA_Item_Salvage_Battery",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Canister",
                  "technical": "DA_Item_Salvage_Canister",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-crafting",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Emperor Modulator",
                  "technical": "DA_Item_Salvage_Collector1",
                  "status": "almost",
                  "waitingOn": [
                    "field-salvage"
                  ]
                },
                {
                  "name": "ARC Plated Coupler",
                  "technical": "DA_Item_Salvage_CollectorKeyComponent_01",
                  "status": "almost",
                  "waitingOn": [
                    "crafting"
                  ]
                },
                {
                  "name": "ARC Insulated Coupler",
                  "technical": "DA_Item_Salvage_CollectorKeyComponent_02",
                  "status": "almost",
                  "waitingOn": [
                    "crafting"
                  ]
                },
                {
                  "name": "ARC Conductive Coupler",
                  "technical": "DA_Item_Salvage_CollectorKeyComponent_03",
                  "status": "almost",
                  "waitingOn": [
                    "crafting"
                  ]
                },
                {
                  "name": "Amplification Module MK. I",
                  "technical": "DA_Item_Salvage_CommonAscensionModule",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling"
                  ]
                },
                {
                  "name": "Complex Gun Parts",
                  "technical": "DA_Item_Salvage_ComplexGunParts",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Duct Tape",
                  "technical": "DA_Item_Salvage_DuctTape",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplification Module MK. IV",
                  "technical": "DA_Item_Salvage_EpicAscensionModule",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling"
                  ]
                },
                {
                  "name": "Exodus Modules",
                  "technical": "DA_Item_Salvage_ExodusPrototype",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Frigate Inductor",
                  "technical": "DA_Item_Salvage_Frigate1",
                  "status": "almost",
                  "waitingOn": [
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Cable Stripper",
                  "technical": "DA_Item_Salvage_FrozenTrailMechanical1",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-crafting",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Hand Drill",
                  "technical": "DA_Item_Salvage_FrozenTrailMechanical2",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Laser Level",
                  "technical": "DA_Item_Salvage_FrozenTrailMechanical3",
                  "status": "almost",
                  "waitingOn": [
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Radial Press",
                  "technical": "DA_Item_Salvage_FrozenTrailMechanical4",
                  "status": "almost",
                  "waitingOn": [
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Calculator",
                  "technical": "DA_Item_Salvage_FrozenTrailTech2",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Simple Gun Parts",
                  "technical": "DA_Item_Salvage_GunParts",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplification Module MK. V",
                  "technical": "DA_Item_Salvage_LegendaryAscensionModule",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling"
                  ]
                },
                {
                  "name": "Light Gun Parts",
                  "technical": "DA_Item_Salvage_LightGunParts",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Magnet",
                  "technical": "DA_Item_Salvage_Magnet",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "ARC Powercell",
                  "technical": "DA_Item_Salvage_Mat_ARC_Core",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "field-crafting"
                  ]
                },
                {
                  "name": "ARC Alloy",
                  "technical": "DA_Item_Salvage_Mat_ARC_Metal",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "ARC Circuitry",
                  "technical": "DA_Item_Salvage_Mat_ArcCircuitBoard",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "ARC Motion Core",
                  "technical": "DA_Item_Salvage_Mat_ArcMechanism",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Heavy Gun Parts",
                  "technical": "DA_Item_Salvage_Mat_HeavyGunParts",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Medium Gun Parts",
                  "technical": "DA_Item_Salvage_MediumGunParts",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Oil",
                  "technical": "DA_Item_Salvage_Oil",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-crafting",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Processor",
                  "technical": "DA_Item_Salvage_Processor",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplification Module MK. III",
                  "technical": "DA_Item_Salvage_RareAscensionModule",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling"
                  ]
                },
                {
                  "name": "Rope",
                  "technical": "DA_Item_Salvage_Rope",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-crafting",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Sensors",
                  "technical": "DA_Item_Salvage_Sensors",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-crafting",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Shotgun Parts",
                  "technical": "DA_Item_Salvage_ShotgunParts",
                  "status": "almost",
                  "waitingOn": [
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Speaker Component",
                  "technical": "DA_Item_Salvage_SpeakerComponent",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-crafting",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Steel Spring",
                  "technical": "DA_Item_Salvage_SteelSpring",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-crafting",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Synthesized Fuel",
                  "technical": "DA_Item_Salvage_SynthesizedFuel",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Syringe",
                  "technical": "DA_Item_Salvage_Syringe",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Great Mullein",
                  "technical": "DA_Item_Salvage_TorchGinger",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-crafting",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Amplification Module MK. II",
                  "technical": "DA_Item_Salvage_UncommonAscensionModule",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling"
                  ]
                },
                {
                  "name": "Voltage Converter",
                  "technical": "DA_Item_Salvage_VoltageConverter",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Wires",
                  "technical": "DA_Item_Salvage_Wires",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-crafting",
                    "field-salvage"
                  ]
                }
              ]
            },
            {
              "name": "Refined materials",
              "children": [
                {
                  "name": "Advanced Electrical Components",
                  "technical": "DA_Item_Salvage_AdvancedElectricalComponents",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-crafting",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Advanced Mechanical Components",
                  "technical": "DA_Item_Salvage_AdvancedGunParts",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Antiseptic",
                  "technical": "DA_Item_Salvage_AntiSeptic",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Electrical Components",
                  "technical": "DA_Item_Salvage_ElectricalComponents",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Crude Explosives",
                  "technical": "DA_Item_Salvage_ExplosiveMixture",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-crafting",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Magnetic Accelerator",
                  "technical": "DA_Item_Salvage_MagneticAccelerator",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Mechanical Components",
                  "technical": "DA_Item_Salvage_MechanicalComponents",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-crafting",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Mod Components",
                  "technical": "DA_Item_Salvage_ModComponents",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Power Rod",
                  "technical": "DA_Item_Salvage_PowerRod",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Explosive Compound",
                  "technical": "DA_Item_Salvage_RefinedExplosives",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-crafting",
                    "field-salvage"
                  ]
                },
                {
                  "name": "Durable Cloth",
                  "technical": "DA_Item_Salvage_WovenCloth",
                  "status": "almost",
                  "waitingOn": [
                    "crafting",
                    "recycling",
                    "field-salvage"
                  ]
                }
              ]
            }
          ]
        },
        {
          "name": "Recyclables",
          "children": [
            {
              "name": "Ruined Accordion",
              "technical": "DA_Item_Salvage_Accordion_01",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Alarm Clock",
              "technical": "DA_Item_Salvage_AlarmClock",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "ARC Coolant",
              "technical": "DA_Item_Salvage_ArcCoolant_01",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Impure ARC Coolant",
              "technical": "DA_Item_Salvage_ArcImpureCoolant_01",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Ruined Baton",
              "technical": "DA_Item_Salvage_Baton_01",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Bicycle Pump",
              "technical": "DA_Item_Salvage_BicyclePump_01",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Damaged ARC Motion Core",
              "technical": "DA_Item_Salvage_BrokenARCMechanism",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Ruined Emperor Beacon",
              "technical": "DA_Item_Salvage_BrokenTransmitter",
              "status": "almost",
              "waitingOn": [
                "recycling"
              ]
            },
            {
              "name": "Camera Lens",
              "technical": "DA_Item_Salvage_CameraLens_01",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Candle Holder",
              "technical": "DA_Item_Salvage_CandleHolder",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Bastion Cell",
              "technical": "DA_Item_Salvage_Chonk_Part",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Comet Igniter",
              "technical": "DA_Item_Salvage_CometPart",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Coolant",
              "technical": "DA_Item_Salvage_Coolant",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Cooling Coil",
              "technical": "DA_Item_Salvage_CoolingCoil",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Cooling Fan",
              "technical": "DA_Item_Salvage_CoolingFan",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Glitched ARC Power Converter",
              "technical": "DA_Item_Salvage_Corrupted_ARC_Part_01",
              "status": "almost",
              "waitingOn": [
                "recycling"
              ]
            },
            {
              "name": "Glitched ARC Transmitter",
              "technical": "DA_Item_Salvage_Corrupted_ARC_Part_02",
              "status": "almost",
              "waitingOn": [
                "recycling"
              ]
            },
            {
              "name": "Glitched ARC Phased Array",
              "technical": "DA_Item_Salvage_Corrupted_ARC_Part_03",
              "status": "almost",
              "waitingOn": [
                "recycling"
              ]
            },
            {
              "name": "Glitched ARC Light Ring",
              "technical": "DA_Item_Salvage_Corrupted_ARC_Part_04",
              "status": "almost",
              "waitingOn": [
                "recycling"
              ]
            },
            {
              "name": "Glitched ARC Circuitry",
              "technical": "DA_Item_Salvage_Corrupted_ARC_Part_05",
              "status": "almost",
              "waitingOn": [
                "recycling"
              ]
            },
            {
              "name": "Crumpled Plastic Bottle",
              "technical": "DA_Item_Salvage_CrumpledPlasticBottle",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Damaged Heat Sink",
              "technical": "DA_Item_Salvage_DamagedHeatSink",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Diving Goggles",
              "technical": "DA_Item_Salvage_DivingGoggles_01",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Assessor Matrix",
              "technical": "DA_Item_Salvage_Extractor_Part",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Fireball Burner",
              "technical": "DA_Item_Salvage_FireballPart",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-crafting",
                "field-salvage"
              ]
            },
            {
              "name": "Broken Flashlight",
              "technical": "DA_Item_Salvage_FlashlightBroken_01",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Flow Controller",
              "technical": "DA_Item_Salvage_FlowController",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Frequency Modulation Box",
              "technical": "DA_Item_Salvage_FrequencyModulationBox",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Fried Motherboard",
              "technical": "DA_Item_Salvage_FriedMotherboard",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Steel Cable",
              "technical": "DA_Item_Salvage_FrozenTrailMat1",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-crafting",
                "field-salvage"
              ]
            },
            {
              "name": "Epoxy Bucket",
              "technical": "DA_Item_Salvage_FrozenTrailMat2",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Insulation Roll",
              "technical": "DA_Item_Salvage_FrozenTrailMat3",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Mini Pump",
              "technical": "DA_Item_Salvage_FrozenTrailTech1",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Differential Microphone",
              "technical": "DA_Item_Salvage_FrozenTrailTech3",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Thermal Shaker",
              "technical": "DA_Item_Salvage_FrozenTrailTech4",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Frying Pan",
              "technical": "DA_Item_Salvage_FryingPan",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Geiger Counter",
              "technical": "DA_Item_Salvage_GeigerCounter",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Broken Guidance System",
              "technical": "DA_Item_Salvage_GuidanceSystem_01",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Ruined Handcuffs",
              "technical": "DA_Item_Salvage_Handcuffs",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Headphones",
              "technical": "DA_Item_Salvage_Headphones",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Vaporizer Regulator",
              "technical": "DA_Item_Salvage_HeavyDroneLaser_Part",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Firefly Burner",
              "technical": "DA_Item_Salvage_Hornetflamethrower_Part",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Household Cleaner",
              "technical": "DA_Item_Salvage_HouseholdCleaner",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Humidifier",
              "technical": "DA_Item_Salvage_Humidifier_01",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Industrial Battery",
              "technical": "DA_Item_Salvage_IndustrialBattery",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Industrial Charger",
              "technical": "DA_Item_Salvage_IndustrialCharger",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Industrial Magnet",
              "technical": "DA_Item_Salvage_IndustrialMagnet",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Ion Sputter",
              "technical": "DA_Item_Salvage_IonSputter",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Laboratory Reagents",
              "technical": "DA_Item_Salvage_LaboratoryReagents",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Magnetron",
              "technical": "DA_Item_Salvage_Magnetron",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Tattered ARC Lining",
              "technical": "DA_Item_Salvage_Mat_Baron_Cloth",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Rusty ARC Steel",
              "technical": "DA_Item_Salvage_Mat_Baron_Ingot",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Dried-Out ARC Resin",
              "technical": "DA_Item_Salvage_Mat_Baron_Oil",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Degraded ARC Rubber",
              "technical": "DA_Item_Salvage_Mat_Baron_Rubber",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Leaper Pulse Unit",
              "technical": "DA_Item_Salvage_Mat_Bison_Part",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Burned ARC Circuitry",
              "technical": "DA_Item_Salvage_Mat_Burned_ARC_CircuitBoard",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Damaged Rocketeer Driver",
              "technical": "DA_Item_Salvage_Mat_Damage_Rocketeer_Part",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Damaged ARC Powercell",
              "technical": "DA_Item_Salvage_Mat_Damaged_ARC_Core",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Damaged Leaper Pulse Unit",
              "technical": "DA_Item_Salvage_Mat_Damaged_Bison_Part",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Damaged Hornet Driver",
              "technical": "DA_Item_Salvage_Mat_Damaged_Hornet_Part",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Damaged Snitch Scanner",
              "technical": "DA_Item_Salvage_Mat_Damaged_Snitch_Scanner",
              "status": "almost",
              "waitingOn": [
                "recycling"
              ]
            },
            {
              "name": "Damaged Wasp Driver",
              "technical": "DA_Item_Salvage_Mat_Damaged_Wasp_Part",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Rocketeer Driver",
              "technical": "DA_Item_Salvage_Mat_HeavyDronePart",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Hornet Driver",
              "technical": "DA_Item_Salvage_Mat_Hornet_Part",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "ARC Thermo Lining",
              "technical": "DA_Item_Salvage_Mat_Intact_Baron_Cloth",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "ARC Performance Steel",
              "technical": "DA_Item_Salvage_Mat_Intact_Baron_Ingot",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "ARC Synthetic Resin",
              "technical": "DA_Item_Salvage_Mat_Intact_Baron_Oil",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "ARC Flex Rubber",
              "technical": "DA_Item_Salvage_Mat_Intact_Baron_Rubber",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Damaged Fireball Burner",
              "technical": "DA_Item_Salvage_Mat_RollBot_Damaged_Part",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Snitch Scanner",
              "technical": "DA_Item_Salvage_Mat_Snitch_Part",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Damaged Tick Pod",
              "technical": "DA_Item_Salvage_Mat_Tick_Damaged_Part",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Tick Pod",
              "technical": "DA_Item_Salvage_Mat_Tick_Part",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Wasp Driver",
              "technical": "DA_Item_Salvage_Mat_Wasp_Part",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Rusted Shut Medical Kit",
              "technical": "DA_Item_Salvage_MedicalKitBroken_01",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Skulker Driver",
              "technical": "DA_Item_Salvage_Meerkat_Part",
              "status": "almost",
              "waitingOn": [
                "recycling"
              ]
            },
            {
              "name": "Skulker Targeter",
              "technical": "DA_Item_Salvage_Meerkat_Part_Turret",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Metal Brackets",
              "technical": "DA_Item_Salvage_MetalBrackets",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Microscope",
              "technical": "DA_Item_Salvage_Microscope",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Mini Centrifuge",
              "technical": "DA_Item_Salvage_MiniCentrifuge",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Bombardier Cell",
              "technical": "DA_Item_Salvage_MonkPart",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Turbine Compressor",
              "technical": "DA_Item_Salvage_Monolith_Part",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Motor",
              "technical": "DA_Item_Salvage_Motor",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Number Plate",
              "technical": "DA_Item_Salvage_NumberPlate",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Ruined Parachute",
              "technical": "DA_Item_Salvage_Parachute_01",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Queen Reactor",
              "technical": "DA_Item_Salvage_Peppermint_Part",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Spotter Relay",
              "technical": "DA_Item_Salvage_PingerPart",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Plastic Trash",
              "technical": "DA_Item_Salvage_PlasticTrash",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Polluted Air Filter",
              "technical": "DA_Item_Salvage_PollutedAirFilter",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Pop Trigger",
              "technical": "DA_Item_Salvage_PopPart",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Portable TV",
              "technical": "DA_Item_Salvage_PortableTV",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Power Bank",
              "technical": "DA_Item_Salvage_PowerBank",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Power Cable",
              "technical": "DA_Item_Salvage_PowerCable",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Projector",
              "technical": "DA_Item_Salvage_Projector_01",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Radio",
              "technical": "DA_Item_Salvage_Radio",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Broken Handheld Radio",
              "technical": "DA_Item_Salvage_RadioBroken_01",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Radio Relay",
              "technical": "DA_Item_Salvage_RadioRelay",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Remote Control",
              "technical": "DA_Item_Salvage_RemoteControl",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Ruined Riot Shield",
              "technical": "DA_Item_Salvage_RiotShieldBroken_01",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Rocket Thruster",
              "technical": "DA_Item_Salvage_RocketThruster",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Surveyor Vault",
              "technical": "DA_Item_Salvage_Rollbot_Part",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Rotary Encoder",
              "technical": "DA_Item_Salvage_RotaryEncoder",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Rubber Bands",
              "technical": "DA_Item_Salvage_RubberBand_01",
              "status": "almost",
              "waitingOn": [
                "field-salvage"
              ]
            },
            {
              "name": "Rubber Pad",
              "technical": "DA_Item_Salvage_RubberPad",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Ruined Augment",
              "technical": "DA_Item_Salvage_RuinedAugment",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Shredder Gyro",
              "technical": "DA_Item_Salvage_RunnerPart",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Rusted Bolts",
              "technical": "DA_Item_Salvage_RustedBolts",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Rusted Gear",
              "technical": "DA_Item_Salvage_RustedGear",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Rusted Tools",
              "technical": "DA_Item_Salvage_RustedTools",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Unusable Weapon",
              "technical": "DA_Item_Salvage_RustedWeapon",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Sample Cleaner",
              "technical": "DA_Item_Salvage_SampleCleaner",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Cracked Bioscanner",
              "technical": "DA_Item_Salvage_Scanner_01",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Signal Amplifier",
              "technical": "DA_Item_Salvage_SignalAmplifier",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Sentinel Firing Core",
              "technical": "DA_Item_Salvage_Sniper_Part",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Matriarch Reactor",
              "technical": "DA_Item_Salvage_SpearmintPart",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Spectrometer",
              "technical": "DA_Item_Salvage_Spectrometer",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Spectrum Analyzer",
              "technical": "DA_Item_Salvage_SpectrumAnalyzer",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Spring Cushion",
              "technical": "DA_Item_Salvage_SpringCushion",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Ruined Tactical Vest",
              "technical": "DA_Item_Salvage_TacticalWest",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Bully Fragmenter",
              "technical": "DA_Item_Salvage_Tarragon_Part",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Broken Taser",
              "technical": "DA_Item_Salvage_TaserBroken_01",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Tattered Clothes",
              "technical": "DA_Item_Salvage_TatteredClothes",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Telemetry Transceiver",
              "technical": "DA_Item_Salvage_TelemetryTransceiver",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Thermostat",
              "technical": "DA_Item_Salvage_Thermostat",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Toaster",
              "technical": "DA_Item_Salvage_Toaster",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Torn Blanket",
              "technical": "DA_Item_Salvage_TornBlanket",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Deflated Football",
              "technical": "DA_Item_Salvage_Trinket_DeflatedFootball",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Dog Collar",
              "technical": "DA_Item_Salvage_Trinket_DogCollar",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Expired Respirator",
              "technical": "DA_Item_Salvage_Trinket_ExpiredRespirator",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Garlic Press",
              "technical": "DA_Item_Salvage_Trinket_GarlicPress",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Ice Cream Scooper",
              "technical": "DA_Item_Salvage_Trinket_IceCreamScooper",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Ripped Safety Vest",
              "technical": "DA_Item_Salvage_Trinket_RippedSafetyVest",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Turbo Pump",
              "technical": "DA_Item_Salvage_TurboPump_01",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Water Filter",
              "technical": "DA_Item_Salvage_WaterFilter",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Water Pump",
              "technical": "DA_Item_Salvage_WaterPump",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            }
          ]
        },
        {
          "name": "Trinkets",
          "children": [
            {
              "name": "Archive Desk Lamp",
              "technical": "DA_Item_Salvage_ArchiveDeskLamp",
              "status": "done"
            },
            {
              "name": "Mask Fragment",
              "technical": "DA_Item_Salvage_BronzeMaskFragment_01",
              "status": "done"
            },
            {
              "name": "Bronze Statuette",
              "technical": "DA_Item_Salvage_BronzeStatuette_01",
              "status": "done"
            },
            {
              "name": "Bureau Desk Lamp",
              "technical": "DA_Item_Salvage_BureauDeskLamp",
              "status": "done"
            },
            {
              "name": "Cat Bed",
              "technical": "DA_Item_Salvage_CatBed_01",
              "status": "done"
            },
            {
              "name": "Very Comfortable Pillow",
              "technical": "DA_Item_Salvage_ComfortablePillow_01",
              "status": "done"
            },
            {
              "name": "Dart Board",
              "technical": "DA_Item_Salvage_DartBoard_01",
              "status": "done"
            },
            {
              "name": "Dead Flowers",
              "technical": "DA_Item_Salvage_DeadFlowerBouquet_01",
              "status": "done"
            },
            {
              "name": "Desk Lamp",
              "technical": "DA_Item_Salvage_DeskLamp",
              "status": "done"
            },
            {
              "name": "Elephant Obelisk",
              "technical": "DA_Item_Salvage_ElephantObelisk",
              "status": "done"
            },
            {
              "name": "Equatorial Sundial",
              "technical": "DA_Item_Salvage_EquatorialSundial",
              "status": "done"
            },
            {
              "name": "Film Reel",
              "technical": "DA_Item_Salvage_FilmReel_01",
              "status": "done"
            },
            {
              "name": "Fine Wristwatch",
              "technical": "DA_Item_Salvage_FineWristwatch_01",
              "status": "done"
            },
            {
              "name": "Colorful Shoes (Football Shoes 01 Green)",
              "technical": "DA_Item_Salvage_FootballShoes_01_Green",
              "status": "done"
            },
            {
              "name": "Colorful Shoes (Football Shoes 01 Red)",
              "technical": "DA_Item_Salvage_FootballShoes_01_Red",
              "status": "done"
            },
            {
              "name": "Colorful Shoes (Football Shoes 01 Silver)",
              "technical": "DA_Item_Salvage_FootballShoes_01_Silver",
              "status": "done"
            },
            {
              "name": "Fancy Plate",
              "technical": "DA_Item_Salvage_MajolicaTazza_01",
              "status": "done"
            },
            {
              "name": "Expired Pasta",
              "technical": "DA_Item_Salvage_Mat_Junk_2",
              "status": "done"
            },
            {
              "name": "Bloated Tuna Can",
              "technical": "DA_Item_Salvage_Mat_Junk_3",
              "status": "done",
              "note": "Eating it gives stamina."
            },
            {
              "name": "Music Album",
              "technical": "DA_Item_Salvage_MusicAlbum_01",
              "status": "done"
            },
            {
              "name": "Music Box",
              "technical": "DA_Item_Salvage_MusicBox_01",
              "status": "done"
            },
            {
              "name": "Painted Box",
              "technical": "DA_Item_Salvage_PaintedBox_01",
              "status": "done"
            },
            {
              "name": "Poster of Natural Wonders",
              "technical": "DA_Item_Salvage_PosterNature_01",
              "status": "done"
            },
            {
              "name": "Potted Plant",
              "technical": "DA_Item_Salvage_PottedPlant",
              "status": "done"
            },
            {
              "name": "Pottery",
              "technical": "DA_Item_Salvage_Pottery_01",
              "status": "done"
            },
            {
              "name": "Purification System Blueprint",
              "technical": "DA_Item_Salvage_PurificationSystemBlueprint",
              "status": "done"
            },
            {
              "name": "Major Aiva's Patch",
              "technical": "DA_Item_Salvage_Quest_AivasPatch",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Broken Compass",
              "technical": "DA_Item_Salvage_Quest_BrokenCompass",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Celeste's Journal",
              "technical": "DA_Item_Salvage_Quest_CelesteJournal",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Unknown ARC Circuitry",
              "technical": "DA_Item_Salvage_Quest_CollectorCircuitry",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Dodger's Note",
              "technical": "DA_Item_Salvage_Quest_DodgersNote",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Nutrient Meter",
              "technical": "DA_Item_Salvage_Quest_ECMeter",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Espresso Machine Parts",
              "technical": "DA_Item_Salvage_Quest_EspressoMachineParts",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "ESR Analyzer",
              "technical": "DA_Item_Salvage_Quest_ESRAnalyzer",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "First Wave Tape",
              "technical": "DA_Item_Salvage_Quest_FirstWaveCamcorder",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "First Wave Compass",
              "technical": "DA_Item_Salvage_Quest_FirstWaveCompass",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "First Wave Rations",
              "technical": "DA_Item_Salvage_Quest_FirstWaveRations",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Library Book",
              "technical": "DA_Item_Salvage_Quest_LibraryBook",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "LiDAR Scanner",
              "technical": "DA_Item_Salvage_Quest_LiDARScanner",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Major Aiva's Mementos",
              "technical": "DA_Item_Salvage_Quest_Mementos",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Moisture Meter",
              "technical": "DA_Item_Salvage_Quest_Moisture_Probe",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Nomad Tech Item",
              "technical": "DA_Item_Salvage_Quest_NomadTechItem",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Official Shutdown Documentation",
              "technical": "DA_Item_Salvage_Quest_Official_Shutdown_Documentation",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Marano Market Business Card",
              "technical": "DA_Item_Salvage_Quest_OldMarket_Card",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Project Heartwood Blueprints",
              "technical": "DA_Item_Salvage_Quest_OldReport",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Possibly Toxic Plant",
              "technical": "DA_Item_Salvage_Quest_Plant",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Project Pathos Empathy Core",
              "technical": "DA_Item_Salvage_Quest_PreciousCargo",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Precision Gimbal",
              "technical": "DA_Item_Salvage_Quest_PrecisionGimbal",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Raider Flag",
              "technical": "DA_Item_Salvage_Quest_RaiderFlag",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Old World Books",
              "technical": "DA_Item_Salvage_Quest_RareBooks",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Dusty Film Reel",
              "technical": "DA_Item_Salvage_Quest_RecordingTape",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Scout Patrol Note",
              "technical": "DA_Item_Salvage_Quest_ScoutPatrol_Note",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Secret Meeting Info",
              "technical": "DA_Item_Salvage_Quest_Secret_Meeting_Info",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Experimental Seed Sample",
              "technical": "DA_Item_Salvage_Quest_SeedPacket",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Seed Vault Box Key",
              "technical": "DA_Item_Salvage_Quest_SeedVault_Key",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Flushing Terminal Key",
              "technical": "DA_Item_Salvage_Quest_TerminalKey",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Stack of Movie Tapes",
              "technical": "DA_Item_Salvage_Quest_VideoTape",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            },
            {
              "name": "Railway Lantern",
              "technical": "DA_Item_Salvage_RailwayLantern",
              "status": "done"
            },
            {
              "name": "Red Coral Jewelry",
              "technical": "DA_Item_Salvage_RedCoralJewelry_01",
              "status": "done"
            },
            {
              "name": "Rock Salt",
              "technical": "DA_Item_Salvage_RockSalt_01",
              "status": "done"
            },
            {
              "name": "Rosary",
              "technical": "DA_Item_Salvage_Rosary_01",
              "status": "done"
            },
            {
              "name": "MRI Duck",
              "technical": "DA_Item_Salvage_RubberDuck_Winner01",
              "status": "done"
            },
            {
              "name": "Arcade Duck",
              "technical": "DA_Item_Salvage_RubberDuck_Winner02",
              "status": "done"
            },
            {
              "name": "Frosty Duck",
              "technical": "DA_Item_Salvage_RubberDuck_Winner03",
              "status": "done"
            },
            {
              "name": "Sextant",
              "technical": "DA_Item_Salvage_Sextant",
              "status": "done"
            },
            {
              "name": "Silver Teaspoon Set",
              "technical": "DA_Item_Salvage_SilverTeaspoonSet_01",
              "status": "done"
            },
            {
              "name": "Statuette",
              "technical": "DA_Item_Salvage_Statuette_01",
              "status": "done"
            },
            {
              "name": "Tellurion",
              "technical": "DA_Item_Salvage_Tellurion_01",
              "status": "done"
            },
            {
              "name": "Train Model",
              "technical": "DA_Item_Salvage_TrainModel",
              "status": "done"
            },
            {
              "name": "Air Freshener",
              "technical": "DA_Item_Salvage_Trinket_AirFreshener",
              "status": "done"
            },
            {
              "name": "Bent Clothes Hanger",
              "technical": "DA_Item_Salvage_Trinket_BentClothesHanger",
              "status": "done"
            },
            {
              "name": "Blown Fuses",
              "technical": "DA_Item_Salvage_Trinket_BlownFuses",
              "status": "done"
            },
            {
              "name": "\"Wind Sprite\" Ship Model (Trinket Boat Model A)",
              "technical": "DA_Item_Salvage_Trinket_BoatModel_A",
              "status": "done"
            },
            {
              "name": "\"Wind Sprite\" Ship Model (Trinket Boat Model A 02)",
              "technical": "DA_Item_Salvage_Trinket_BoatModel_A_02",
              "status": "done"
            },
            {
              "name": "\"Twilight Compass\" Ship Model (Trinket Boat Model B)",
              "technical": "DA_Item_Salvage_Trinket_BoatModel_B",
              "status": "done"
            },
            {
              "name": "\"Twilight Compass\" Ship Model (Trinket Boat Model B 02)",
              "technical": "DA_Item_Salvage_Trinket_BoatModel_B_02",
              "status": "done"
            },
            {
              "name": "“Leviathan's Crown” Ship Model (Trinket Boat Model C)",
              "technical": "DA_Item_Salvage_Trinket_BoatModel_C",
              "status": "done"
            },
            {
              "name": "“Leviathan's Crown” Ship Model (Trinket Boat Model C 02)",
              "technical": "DA_Item_Salvage_Trinket_BoatModel_C_02",
              "status": "done"
            },
            {
              "name": "\"Velocity\" Ship Model (Trinket Boat Model D)",
              "technical": "DA_Item_Salvage_Trinket_BoatModel_D",
              "status": "done"
            },
            {
              "name": "\"Velocity\" Ship Model (Trinket Boat Model D 02)",
              "technical": "DA_Item_Salvage_Trinket_BoatModel_D_02",
              "status": "done"
            },
            {
              "name": "\"Sirena Dorata\" Ship Model (Trinket Boat Model E)",
              "technical": "DA_Item_Salvage_Trinket_BoatModel_E",
              "status": "done"
            },
            {
              "name": "\"Sirena Dorata\" Ship Model (Trinket Boat Model E 02)",
              "technical": "DA_Item_Salvage_Trinket_BoatModel_E_02",
              "status": "done"
            },
            {
              "name": "Breathtaking Snow Globe",
              "technical": "DA_Item_Salvage_Trinket_BreathtakingSnowGlobe",
              "status": "done"
            },
            {
              "name": "Burnt-out Candles",
              "technical": "DA_Item_Salvage_Trinket_BurntoutCandles",
              "status": "done"
            },
            {
              "name": "Coffee Pot",
              "technical": "DA_Item_Salvage_Trinket_CoffeePot",
              "status": "done"
            },
            {
              "name": "Empty Wine Bottle",
              "technical": "DA_Item_Salvage_Trinket_EmptyWineBottle",
              "status": "done"
            },
            {
              "name": "Faded Photograph",
              "technical": "DA_Item_Salvage_Trinket_FadedPictureFrame",
              "status": "done"
            },
            {
              "name": "Food Wrapper",
              "technical": "DA_Item_Salvage_Trinket_FoodWrapper",
              "status": "done"
            },
            {
              "name": "Husk Lily",
              "technical": "DA_Item_Salvage_Trinket_HuskLily",
              "status": "done"
            },
            {
              "name": "Lance's Mixtape (5th edition)",
              "technical": "DA_Item_Salvage_Trinket_LanceMixTape",
              "status": "done"
            },
            {
              "name": "Light Bulb",
              "technical": "DA_Item_Salvage_Trinket_LightBulb",
              "status": "done"
            },
            {
              "name": "Playing Cards",
              "technical": "DA_Item_Salvage_Trinket_PlayingCards",
              "status": "done"
            },
            {
              "name": "Alien Duck",
              "technical": "DA_Item_Salvage_Trinket_RubberDuck_Alien",
              "status": "done"
            },
            {
              "name": "Gentle Duck",
              "technical": "DA_Item_Salvage_Trinket_RubberDuck_Cow",
              "status": "done"
            },
            {
              "name": "Tropical Duck",
              "technical": "DA_Item_Salvage_Trinket_RubberDuck_Flamingo",
              "status": "done"
            },
            {
              "name": "Doodly Duck",
              "technical": "DA_Item_Salvage_Trinket_RubberDuck_Glitter",
              "status": "done"
            },
            {
              "name": "Flashy Duck",
              "technical": "DA_Item_Salvage_Trinket_RubberDuck_Lance",
              "status": "done"
            },
            {
              "name": "Familiar Duck",
              "technical": "DA_Item_Salvage_Trinket_RubberDuck_Scrappy",
              "status": "done"
            },
            {
              "name": "Rubber Duck",
              "technical": "DA_Item_Salvage_Trinket_RubberDuck_Standard",
              "status": "done"
            },
            {
              "name": "Torn Book",
              "technical": "DA_Item_Salvage_Trinket_TornBook",
              "status": "done"
            },
            {
              "name": "Vase",
              "technical": "DA_Item_Salvage_Vase_01",
              "status": "done"
            },
            {
              "name": "Vintage Steering Wheel",
              "technical": "DA_Item_Salvage_VintageSteeringWheel_01",
              "status": "done"
            }
          ]
        },
        {
          "name": "Nature",
          "children": [
            {
              "name": "Agave",
              "technical": "DA_Item_Consumable_Agave",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-crafting",
                "field-salvage"
              ]
            },
            {
              "name": "Apricot",
              "technical": "DA_Item_Consumable_Apricot",
              "status": "working",
              "note": "Eating it gives stamina.",
              "waitingOn": [
                "recycling",
                "field-crafting",
                "field-salvage"
              ]
            },
            {
              "name": "Lemon",
              "technical": "DA_Item_Consumable_Lemon",
              "status": "working",
              "note": "Eating it gives stamina.",
              "waitingOn": [
                "recycling",
                "field-crafting",
                "field-salvage"
              ]
            },
            {
              "name": "Mushroom",
              "technical": "DA_Item_Consumable_Mushroom",
              "status": "almost",
              "waitingOn": [
                "scrappy"
              ]
            },
            {
              "name": "Olives",
              "technical": "DA_Item_Consumable_Olives",
              "status": "working",
              "note": "Eating it gives stamina.",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Prickly Pear",
              "technical": "DA_Item_Consumable_PricklyPear",
              "status": "working",
              "note": "Eating it gives stamina.",
              "waitingOn": [
                "recycling",
                "field-crafting",
                "field-salvage"
              ]
            },
            {
              "name": "Resin",
              "technical": "DA_Item_Consumable_Resin",
              "status": "almost",
              "waitingOn": [
                "healing"
              ]
            },
            {
              "name": "Candleberries",
              "technical": "DA_Item_Salvage_Event_Item_Candleberries",
              "status": "almost",
              "waitingOn": [
                "recycling"
              ]
            },
            {
              "name": "Fertilizer",
              "technical": "DA_Item_Salvage_Fertilizer",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Fossilized Lightning",
              "technical": "DA_Item_Salvage_FossilizedLightning",
              "status": "almost",
              "waitingOn": [
                "crafting",
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Roots",
              "technical": "DA_Item_Salvage_Roots",
              "status": "almost",
              "waitingOn": [
                "recycling",
                "field-salvage"
              ]
            },
            {
              "name": "Assorted Seeds",
              "technical": "DA_Item_Salvage_Seeds",
              "status": "almost",
              "waitingOn": [
                "field-crafting"
              ]
            },
            {
              "name": "Snowball",
              "technical": "DA_Item_Snowball",
              "status": "present",
              "note": "Thrown, hurts and pushes back on impact."
            }
          ]
        },
        {
          "name": "Study items",
          "children": [
            {
              "name": "ARC Data Module",
              "technical": "DA_Item_Salvage_ARCMemoryCard",
              "status": "almost",
              "waitingOn": [
                "research",
                "crafting"
              ]
            },
            {
              "name": "Exodus Technical Handbook",
              "technical": "DA_Item_Salvage_ExodusBook",
              "status": "almost",
              "waitingOn": [
                "research",
                "crafting"
              ]
            },
            {
              "name": "Frigate Diagnostic Node",
              "technical": "DA_Item_Salvage_FrigateMemoryModule",
              "status": "almost",
              "waitingOn": [
                "research",
                "crafting"
              ]
            },
            {
              "name": "Battered Paperback",
              "technical": "DA_Item_Salvage_OldBook",
              "status": "almost",
              "waitingOn": [
                "research",
                "crafting"
              ]
            },
            {
              "name": "Raider Logbook",
              "technical": "DA_Item_Salvage_RaiderJournal",
              "status": "almost",
              "waitingOn": [
                "research",
                "crafting"
              ]
            }
          ]
        },
        {
          "name": "Coins",
          "children": [
            {
              "name": "Coins",
              "technical": "DA_Item_GrindCurrency",
              "status": "almost",
              "waitingOn": [
                "quests"
              ]
            }
          ]
        }
      ]
    },
    {
      "name": "Blueprints",
      "children": [
        {
          "name": "Crafting blueprints",
          "children": [
            {
              "name": "Advanced Camera Blueprint",
              "technical": "DA_Item_Recipe_AdvancedCameraRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Bettina Blueprint",
              "technical": "DA_Item_Recipe_AssaultRifleHeavyRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Banjo Blueprint",
              "technical": "DA_Item_Recipe_Banjo",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Stiletto Blueprint",
              "technical": "DA_Item_Recipe_BattlerifleLight01Recipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Blue Light Stick Blueprint",
              "technical": "DA_Item_Recipe_BlueGlowstickRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Canto Blueprint",
              "technical": "DA_Item_Recipe_CantoRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Aphelion Blueprint",
              "technical": "DA_Item_Recipe_ChargeRifleRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Emperor Gateway Conduit Blueprint",
              "technical": "DA_Item_Recipe_CollectorKey",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Combat Mk. 3 (Flanking) Blueprint",
              "technical": "DA_Item_Recipe_CombatAgumentIIIFlankingRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Combat Mk. 3 (Aggressive) Blueprint",
              "technical": "DA_Item_Recipe_CombatAgumentT3AggressiveRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Complex Gun Parts Blueprint",
              "technical": "DA_Item_Recipe_ComplexGunPartsRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Crash Mat Blueprint",
              "technical": "DA_Item_Recipe_CrashPadRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Dolabra Blueprint",
              "technical": "DA_Item_Recipe_DolabraRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Extended Barrel II Blueprint",
              "technical": "DA_Item_Recipe_ExtendedBarrel02Recipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Fireworks Box Blueprint",
              "technical": "DA_Item_Recipe_FireworksBoxBlueprint",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Gas Mine Blueprint",
              "technical": "DA_Item_Recipe_GasMineRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Grappling Hook Blueprint",
              "technical": "DA_Item_Recipe_GrapplingHookRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe, also for crafting in raids with the right skill.",
              "waitingOn": [
                "crafting",
                "field-crafting"
              ]
            },
            {
              "name": "Green Light Stick Blueprint",
              "technical": "DA_Item_Recipe_GreenGlowstickRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Pulse Mine Blueprint",
              "technical": "DA_Item_Recipe_ImpulseMineRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Rascal Blueprint",
              "technical": "DA_Item_Recipe_LauncherAntiARCSingleShot01Recipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Seeker Grenade Blueprint",
              "technical": "DA_Item_Recipe_LoneWolfRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Looting Mk. 3 (Survivor) Blueprint",
              "technical": "DA_Item_Recipe_LootingAgumentIIIDBNORecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Looting Mk. 3 (Safekeeper) Blueprint",
              "technical": "DA_Item_Recipe_LootingAugmentT3CustodianRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Powered Descender Blueprint",
              "technical": "DA_Item_Recipe_PoweredDescenderRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Angled Grip II Blueprint",
              "technical": "DA_Item_Recipe_Recipe_AngledGrip_02",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Angled Grip III Blueprint",
              "technical": "DA_Item_Recipe_Recipe_AngledGrip_03",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Hullcracker Blueprint",
              "technical": "DA_Item_Recipe_Recipe_AntiARCLauncher",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Anvil Blueprint",
              "technical": "DA_Item_Recipe_Recipe_Anvil",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Arpeggio Blueprint",
              "technical": "DA_Item_Recipe_Recipe_AssaultRifleBurst",
              "status": "present",
              "note": "Can be carried and sold, but not learned: its recipe needs no blueprint."
            },
            {
              "name": "Rattler Blueprint",
              "technical": "DA_Item_Recipe_Recipe_AssaultRifleLowTier",
              "status": "present",
              "note": "Can be carried and sold, but not learned: its recipe needs no blueprint."
            },
            {
              "name": "Barricade Kit Blueprint",
              "technical": "DA_Item_Recipe_Recipe_BarricadeKit",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Blaze Grenade Blueprint",
              "technical": "DA_Item_Recipe_Recipe_BlazeGrenade",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe, also for crafting in raids with the right skill.",
              "waitingOn": [
                "crafting",
                "field-crafting"
              ]
            },
            {
              "name": "Bobcat Blueprint",
              "technical": "DA_Item_Recipe_Recipe_Bobcat",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Osprey Blueprint",
              "technical": "DA_Item_Recipe_Recipe_BoltActionMedium",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Burletta Blueprint",
              "technical": "DA_Item_Recipe_Recipe_Burletta",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Compensator II Blueprint",
              "technical": "DA_Item_Recipe_Recipe_Compensator_02",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Compensator III Blueprint",
              "technical": "DA_Item_Recipe_Recipe_Compensator_03",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Defibrillator Blueprint",
              "technical": "DA_Item_Recipe_Recipe_Defib",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe, also for crafting in raids with the right skill.",
              "waitingOn": [
                "crafting",
                "field-crafting"
              ]
            },
            {
              "name": "Door Blocker Blueprint",
              "technical": "DA_Item_Recipe_Recipe_DoorBlocker",
              "status": "present",
              "note": "Can be carried and sold, but not learned: its recipe needs no blueprint."
            },
            {
              "name": "Equalizer Blueprint",
              "technical": "DA_Item_Recipe_Recipe_Equlizer",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Extended Barrel III Blueprint",
              "technical": "DA_Item_Recipe_Recipe_ExtendedBarrel",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Extended Light Mag II Blueprint",
              "technical": "DA_Item_Recipe_Recipe_ExtendedLightMag_02",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Extended Light Mag III Blueprint",
              "technical": "DA_Item_Recipe_Recipe_ExtendedLightMag_03",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Extended Medium Mag II Blueprint",
              "technical": "DA_Item_Recipe_Recipe_ExtendedMediumMag_02",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Extended Medium Mag III Blueprint",
              "technical": "DA_Item_Recipe_Recipe_ExtendedMediumMag_03",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Extended Shotgun Mag II Blueprint",
              "technical": "DA_Item_Recipe_Recipe_ExtendedShotgunMag_02",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Extended Shotgun Mag III Blueprint",
              "technical": "DA_Item_Recipe_Recipe_ExtendedShotgunMag_03",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Remote Raider Flare Blueprint",
              "technical": "DA_Item_Recipe_Recipe_FlareTrap",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Heavy Gun Parts Blueprint",
              "technical": "DA_Item_Recipe_Recipe_HeavyGunParts",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Venator Blueprint",
              "technical": "DA_Item_Recipe_Recipe_HiPowerPistol",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Il Toro Blueprint",
              "technical": "DA_Item_Recipe_Recipe_IlToro",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Jolt Mine Blueprint",
              "technical": "DA_Item_Recipe_Recipe_JoltMine",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Explosive Mine Blueprint",
              "technical": "DA_Item_Recipe_Recipe_JumpMine",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Jupiter Blueprint",
              "technical": "DA_Item_Recipe_Recipe_Jupiter",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Light Gun Parts Blueprint",
              "technical": "DA_Item_Recipe_Recipe_LightGunParts",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Lightweight Stock Blueprint",
              "technical": "DA_Item_Recipe_Recipe_LightweightStock",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Lure Grenade Blueprint",
              "technical": "DA_Item_Recipe_Recipe_LureGrenade",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Medium Gun Parts Blueprint",
              "technical": "DA_Item_Recipe_Recipe_MediumGunParts",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Torrente Blueprint",
              "technical": "DA_Item_Recipe_Recipe_MediumLMG",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Muzzle Brake II Blueprint",
              "technical": "DA_Item_Recipe_Recipe_MuzzleBrake_02",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Muzzle Brake III Blueprint",
              "technical": "DA_Item_Recipe_Recipe_MuzzleBrake_03",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Padded Stock Blueprint",
              "technical": "DA_Item_Recipe_Recipe_PaddedStock",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Shotgun Choke II Blueprint",
              "technical": "DA_Item_Recipe_Recipe_ShotgunChoke_02",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Shotgun Choke III Blueprint",
              "technical": "DA_Item_Recipe_Recipe_ShotgunChoke_03",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Shotgun Silencer Blueprint",
              "technical": "DA_Item_Recipe_Recipe_ShotgunSilencer",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Showstopper Blueprint",
              "technical": "DA_Item_Recipe_Recipe_Showstopper",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Silencer I Blueprint",
              "technical": "DA_Item_Recipe_Recipe_Silencer_01",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Silencer II Blueprint",
              "technical": "DA_Item_Recipe_Recipe_Silencer_02",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Snap Hook Blueprint",
              "technical": "DA_Item_Recipe_Recipe_SnapHook",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Stable Stock II Blueprint",
              "technical": "DA_Item_Recipe_Recipe_StableStock_02",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Stable Stock III Blueprint",
              "technical": "DA_Item_Recipe_Recipe_StableStock_03",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Tagging Grenade Blueprint",
              "technical": "DA_Item_Recipe_Recipe_TaggingGrenade",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Tempest Blueprint",
              "technical": "DA_Item_Recipe_Recipe_Tempest",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Trigger Nade Blueprint",
              "technical": "DA_Item_Recipe_Recipe_TriggerNade",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Vertical Grip II Blueprint",
              "technical": "DA_Item_Recipe_Recipe_VerticalGrip_02",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Vertical Grip III Blueprint",
              "technical": "DA_Item_Recipe_Recipe_VerticalGrip_03",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Vita Shot Blueprint",
              "technical": "DA_Item_Recipe_Recipe_VitaShot",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Vita Spray Blueprint",
              "technical": "DA_Item_Recipe_Recipe_VitaSpray",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Vulcano Blueprint",
              "technical": "DA_Item_Recipe_Recipe_Vulcano",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Wolfpack Blueprint",
              "technical": "DA_Item_Recipe_Recipe_Wolfpack",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Red Light Stick Blueprint",
              "technical": "DA_Item_Recipe_RedGlowstickRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Smoke Grenade Blueprint",
              "technical": "DA_Item_Recipe_SmokeGrenadeRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Bantam Blueprint",
              "technical": "DA_Item_Recipe_Snubnose01Recipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Surge Coil Blueprint",
              "technical": "DA_Item_Recipe_SurgeCoilRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Tactical Mk.3 (Revival) Blueprint",
              "technical": "DA_Item_Recipe_TacticalAugmentT3RevivalRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Yank Grenade Blueprint",
              "technical": "DA_Item_Recipe_TetherGrenadeRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Tether Launcher Blueprint",
              "technical": "DA_Item_Recipe_TetherGunRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Deadline Blueprint",
              "technical": "DA_Item_Recipe_TimedMineRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Trailblazer Blueprint",
              "technical": "DA_Item_Recipe_TrailBlazerRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Tactical Mk. 3 (Defensive) Blueprint",
              "technical": "DA_Item_Recipe_UtilityAgumentT3DefensiveRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Tactical Mk. 3 (Healing) Blueprint",
              "technical": "DA_Item_Recipe_UtilityAgumentT3HealingRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "Tactical Mk.3 (Smoke) Blueprint",
              "technical": "DA_Item_Recipe_UtilityAugmentT3SmokeRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            },
            {
              "name": "White Flag Blueprint",
              "technical": "DA_Item_Recipe_WhiteFlagRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe, also for crafting in raids with the right skill.",
              "waitingOn": [
                "crafting",
                "field-crafting"
              ]
            },
            {
              "name": "Yellow Light Stick Blueprint",
              "technical": "DA_Item_Recipe_YellowGlowStickRecipe",
              "status": "almost",
              "note": "Can be learned in the Workshop, which unlocks its recipe.",
              "waitingOn": [
                "crafting"
              ]
            }
          ]
        },
        {
          "name": "Weapon skin blueprints",
          "children": [
            {
              "name": "Empyrean",
              "technical": "DA_Item_Recipe_ItemSkin_Banshee",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Sacrifice",
              "technical": "DA_Item_Recipe_ItemSkin_Bells",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Verdigris",
              "technical": "DA_Item_Recipe_ItemSkin_CommonBlue",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Golden Olive",
              "technical": "DA_Item_Recipe_ItemSkin_CommonGreen",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Garnet",
              "technical": "DA_Item_Recipe_ItemSkin_CommonRed",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Ochre",
              "technical": "DA_Item_Recipe_ItemSkin_CommonYellow",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Slipstream",
              "technical": "DA_Item_Recipe_ItemSkin_Corto01",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Milky Terraccota",
              "technical": "DA_Item_Recipe_ItemSkin_DustStrokeCamo",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Fulgurite",
              "technical": "DA_Item_Recipe_ItemSkin_Fulgurite",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Taurus",
              "technical": "DA_Item_Recipe_ItemSkin_GreasedIndex",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Cerulean",
              "technical": "DA_Item_Recipe_ItemSkin_MuralTree",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Dusty Camo",
              "technical": "DA_Item_Recipe_ItemSkin_OrganicIsland",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Bulwark",
              "technical": "DA_Item_Recipe_ItemSkin_Outlander",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Sundog",
              "technical": "DA_Item_Recipe_ItemSkin_RelicTerracotta",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Dragon's Breath",
              "technical": "DA_Item_Recipe_ItemSkin_Renzo",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Tiger Iron",
              "technical": "DA_Item_Recipe_ItemSkin_RustScrape",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Malocchio",
              "technical": "DA_Item_Recipe_ItemSkin_ShrineViridian",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Fortuna",
              "technical": "DA_Item_Recipe_ItemSkin_StationMaster",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Exuvia",
              "technical": "DA_Item_Recipe_ItemSkin_Theraphosa",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Tortoise",
              "technical": "DA_Item_Recipe_ItemSkin_Tortoise01",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            },
            {
              "name": "Serac",
              "technical": "DA_Item_Recipe_ItemSkin_Yeti",
              "status": "working",
              "note": "Fork PR #35 (in wave3/full-sync-base 6196c32c): full ItemSkin support, blueprint learning, equip and raid replication."
            }
          ]
        },
        {
          "name": "Furniture blueprints",
          "children": [
            {
              "name": "Alpine Wardrobe Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_AlpineWardrobe_01",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Ornate Cottage Sofa Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_AntiqueItalianSofa_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Barstool Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_BarStool_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Bar Table Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_BarTable_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Battered Aviary Table Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_BirdCageProject_Table_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Sturdy Aviary Table Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_BirdCageProject_Table_02_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Archive Floor Lamp Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_CA_LampFloor_02_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Cafeteria Table Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_CafeteriaTable_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Cast Iron Stove Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_CastIronStove",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Chambers Nightstand Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Chambers_BedTable_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Chambers Lamp Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Chambers_Lamp_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Chambers Shelf Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Chambers_Shelf_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Chandelier Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Chandelier_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Battered Diner Chair Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Cmr_Chair_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Polished Diner Chair Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Cmr_Chair_03_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Diner Cupboard Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Cmr_CupboardCafe_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Diner Ceiling Lamp Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Cmr_LampCeiling_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Diner Shelf Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Cmr_Shelf_03_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Diner Sofa Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Cmr_Sofa_03_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Diner Table Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Cmr_Table_02_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Console Chest Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_ConsoleChest_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Work Light Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_ConstructionLight_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Draped Debris A Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_DebrisDraped_01",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Draped Debris B Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_DebrisDraped_02",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Draped Debris C Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_DebrisDraped_03",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Draped Debris E Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_DebrisDraped_04",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Draped Debris F Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_DebrisDraped_05",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Draped Debris G Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_DebrisDraped_06",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Floor Lamp Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_FloorLamp_02_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Glass Ceiling Lamp Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_GlassCeilingLamp_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Battered Bureau Chair Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Gvt_Chair_01",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Sturdy Bureau Chair Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Gvt_Chair_02_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Bureau Ceiling Lamp Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Gvt_LampCeiling_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Battered Bureau Sofa Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Gvt_Sofa_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Sturdy Bureau Sofa Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Gvt_Sofa_02_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Polished Round Sofa Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Gvt_Sofa_03_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Diner Stool Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Hme_Stool_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Hotel Chair Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_HOR_Chair_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Offering Display Table Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_OfferingsConsole",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Winter Table Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_ProjectWinter_Table_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Battered Den Bed Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_RaiderDen_Bed_01",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Sturdy Den Bed Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_RaiderDen_Bed_02",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Polished Den Bed Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_RaiderDen_Bed_03",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Ornate Den Bed Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_RaiderDen_Bed_04",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Battered Den Shelf Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_RaiderDen_Shelves_01",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Sturdy Den Shelf Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_RaiderDen_Shelves_02",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Polished Den Shelf Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_RaiderDen_Shelves_03",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Ornate Den Shelf Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_RaiderDen_Shelves_04",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Study Armchair Design (Outpost Furniture Recipe Res Armchair 01 A)",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Armchair_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Study Ceiling Lamp Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_CeilingLamp_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Sturdy Faculty Chair Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Chair_02_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Polished Faculty Chair Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Chair_03_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Faculty Dresser Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Drawer_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Clinic Medical Cabinet Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_DrawerMedical_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Study Piano Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Piano_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Study Armchair Design (Outpost Furniture Recipe Res Sofa 01 Y150 A)",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Sofa_01_Y150_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Printed Fabric Chair Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Sofa_01_Y150_A_Patterns",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Geometric Fabric Chair Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Sofa_01_Y150_A_Patterns_Geo",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Green Geometric Chair Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Sofa_01_Y150_A_Patterns_Green_Grometry",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Solid Green Chair Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Sofa_01_Y150_A_ResearchCompany_BC",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Red Study Sofa Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Sofa_01_Y300_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Printed Lab Sofa Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Sofa_01_Y300_A_Patterns",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Multicolored Geometric Sofa Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Sofa_01_Y300_A_Patterns_Geo",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Green Geometric Sofa Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Sofa_01_Y300_A_Patterns_Green_Grometry",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Green Lab Sofa Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Sofa_01_Y300_A_ResearchCompany_BC",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Polished Study Sofa Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Sofa_03_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Battered Faculty Table Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Table_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Sturdy Faculty Table Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Table_02_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Polished Faculty Table Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Res_Table_03_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Sturdy Lab Cabinet Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Rsr_Cabinet_M_02_X100cm_B",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Sturdy Lab Cabinet (Wide) Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Rsr_Cabinet_M_02_X200cm_B",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Small Lab Cabinet Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Rsr_Cabinet_S_01_B",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Blue Lab Cabinet Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Rsr_Cabinet_S_02_A_Blue",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Lab Ceiling Light Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Rsr_CeilingLight_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Battered Lab Chair Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Rsr_Chair_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Sturdy Lab Chair Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Rsr_Chair_02_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Lab Stool Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Rsr_Stool_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Restaurant Table Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_RST_Table_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Security Chair Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Sct_Chair_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Battered Shelf Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Shelves_02_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Sturdy Shelf Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Shelves_02_B",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Faculty Closet Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_SM_Res_Closet_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Study TV Stand Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_SM_Res_TvUnit_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Battered Lab Cabinet Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_SM_Rsr_Cabinet_M_02_X100cm_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Battered Lab Cabinet (Wide) Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_SM_Rsr_Cabinet_M_02_X200cm_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Warehouse Desk Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_SM_Wrh_Desk_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Tufted Sofa Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Sofa_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Holly Bush Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_South_Forest_Bush_Holly_01_C",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Battered Stash Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Stash_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Sturdy Stash Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Stash_01_B",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Polished Stash Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Stash_01_C",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Ornate Stash Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Stash_01_D",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Venetian Dresser Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_VenetianDresser_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Sturdy Wardrobe Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Wardrobe_01_B",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Polished Wardrobe Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Wardrobe_01_C",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Ornate Wardrobe Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Wardrobe_01_D",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Battered Weapon Rack Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_WeaponDisplay_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Sturdy Weapon Rack Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_WeaponDisplay_01_B",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Polished Weapon Rack Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_WeaponDisplay_01_C",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Weather Station Chair Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_WeatherMonitor_01_Chair",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Weather Station Table Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_WeatherMonitor_01_Table",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Warehouse Chair Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Wrh_Chair_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            },
            {
              "name": "Warehouse Dresser Design",
              "technical": "DA_Item_OutpostFurnitureRecipe_Wrh_Drawers_01_A",
              "status": "present",
              "note": "Can be carried, sold and learned.",
              "waitingOn": [
                "outpost"
              ]
            }
          ]
        }
      ]
    },
    {
      "name": "Workshop",
      "children": [
        {
          "name": "Gunsmith",
          "children": [
            {
              "name": "Gunsmith I",
              "technical": "DA_Item_WeaponBench_01",
              "status": "working",
              "note": "Can be built, and stands in the 3D workshop."
            },
            {
              "name": "Gunsmith II",
              "technical": "DA_Item_WeaponBench_02",
              "status": "working",
              "note": "Upgraded from level I in the game, and stands in the 3D workshop."
            },
            {
              "name": "Gunsmith III",
              "technical": "DA_Item_WeaponBench_03",
              "status": "working",
              "note": "Upgraded from the level below in the game. Its recipes are in."
            },
            {
              "name": "Gunsmith IV",
              "technical": "DA_Item_ChamberStation_WeaponBench_04",
              "status": "working",
              "note": "Upgraded from level III in the game. It has no recipes of its own: amplified weapon upgrades need it."
            }
          ]
        },
        {
          "name": "Gear Bench",
          "children": [
            {
              "name": "Gear Bench I",
              "technical": "DA_Item_ArmorBench_01",
              "status": "working",
              "note": "Can be built, and stands in the 3D workshop."
            },
            {
              "name": "Gear Bench II",
              "technical": "DA_Item_ChamberStation_ArmorBench_02",
              "status": "working",
              "note": "Upgraded from the level below in the game. Its recipes are in."
            },
            {
              "name": "Gear Bench III",
              "technical": "DA_Item_ChamberStation_ArmorBench_03",
              "status": "working",
              "note": "Upgraded from the level below in the game. Its recipes are in."
            }
          ]
        },
        {
          "name": "Medical Lab",
          "children": [
            {
              "name": "Medical Lab I",
              "technical": "DA_Item_PotionStation_01",
              "status": "working",
              "note": "Can be built, and stands in the 3D workshop."
            },
            {
              "name": "Medical Lab II",
              "technical": "DA_Item_ChamberStation_PotionStation_02",
              "status": "working",
              "note": "Upgraded from the level below in the game. Its recipes are in."
            },
            {
              "name": "Medical Lab III",
              "technical": "DA_Item_ChamberStation_PotionStation_03",
              "status": "working",
              "note": "Upgraded from the level below in the game. Its recipes are in."
            }
          ]
        },
        {
          "name": "Explosives Station",
          "children": [
            {
              "name": "Explosives Station I",
              "technical": "DA_Item_ExplosiveBench_01",
              "status": "working",
              "note": "Can be built, and stands in the 3D workshop."
            },
            {
              "name": "Explosives Station II",
              "technical": "DA_Item_ChamberStation_ExplosiveBench_02",
              "status": "working",
              "note": "Upgraded from the level below in the game. Its recipes are in."
            },
            {
              "name": "Explosives Station III",
              "technical": "DA_Item_ChamberStation_ExplosiveBench_03",
              "status": "working",
              "note": "Upgraded from the level below in the game. Its recipes are in."
            }
          ]
        },
        {
          "name": "Utility Station",
          "children": [
            {
              "name": "Utility Station I",
              "technical": "DA_Item_ItemBench_01",
              "status": "working",
              "note": "Can be built, and stands in the 3D workshop."
            },
            {
              "name": "Utility Station II",
              "technical": "DA_Item_ItemBench_02",
              "status": "working",
              "note": "Upgraded from the level below in the game. Its recipes are in."
            },
            {
              "name": "Utility Station III",
              "technical": "DA_Item_ItemBench_03",
              "status": "working",
              "note": "Upgraded from the level below in the game. Its recipes are in."
            }
          ]
        },
        {
          "name": "Refiner",
          "children": [
            {
              "name": "Refiner I",
              "technical": "DA_Item_AssemblyStation_01",
              "status": "working",
              "note": "Can be built, and stands in the 3D workshop."
            },
            {
              "name": "Refiner II",
              "technical": "DA_Item_ChamberStation_AssemblyStation_02",
              "status": "working",
              "note": "Upgraded from the level below in the game. Its recipes are in."
            },
            {
              "name": "Refiner III",
              "technical": "DA_Item_ChamberStation_AssemblyStation_03",
              "status": "working",
              "note": "Upgraded from the level below in the game. Its recipes are in."
            }
          ]
        },
        {
          "name": "Workbench",
          "children": [
            {
              "name": "Workbench",
              "technical": "DA_Item_Smelter_01",
              "status": "working",
              "note": "Every account has it from the start. It stands in the 3D workshop, and its recipes can be crafted."
            }
          ]
        },
        {
          "name": "Scrappy",
          "children": [
            {
              "name": "Scrappy I",
              "technical": "DA_Item_ResourceGenerator_01",
              "status": "working",
              "note": "Every account has him from the start, and his finds can be collected. The extra random item his food brings is not yet shown in a live run."
            },
            {
              "name": "Scrappy II",
              "technical": "DA_Item_ResourceGenerator_02",
              "status": "working",
              "note": "Upgraded from the level below in the game. What he finds at this level is not yet shown in a live run."
            },
            {
              "name": "Scrappy III",
              "technical": "DA_Item_ResourceGenerator_03",
              "status": "working",
              "note": "Upgraded from the level below in the game. What he finds at this level is not yet shown in a live run."
            },
            {
              "name": "Scrappy IV",
              "technical": "DA_Item_ResourceGenerator_04",
              "status": "working",
              "note": "Upgraded from the level below in the game. What he finds at this level is not yet shown in a live run."
            },
            {
              "name": "Scrappy V",
              "technical": "DA_Item_ResourceGenerator_05",
              "status": "working",
              "note": "Upgraded from the level below in the game. What he finds at this level is not yet shown in a live run."
            }
          ]
        }
      ]
    },
    {
      "name": "Outpost",
      "children": [
        {
          "name": "Research Station",
          "children": [
            {
              "name": "Research Station I",
              "technical": "DA_Item_ChamberStation_ResearchStation_01",
              "status": "working",
              "note": "Built in the Outpost, and not in the workshop."
            },
            {
              "name": "Research Station II",
              "technical": "DA_Item_ChamberStation_ResearchStation_02",
              "status": "present",
              "note": "Built in the Outpost, and not in the workshop."
            },
            {
              "name": "Research Station III",
              "technical": "DA_Item_ChamberStation_ResearchStation_03",
              "status": "present",
              "note": "Built in the Outpost, and not in the workshop."
            },
            {
              "name": "Research Station IV",
              "technical": "DA_Item_ChamberStation_ResearchStation_04",
              "status": "present",
              "note": "Built in the Outpost, and not in the workshop."
            }
          ]
        },
        {
          "name": "Amplified research",
          "children": [
            {
              "name": "Research points",
              "technical": "DA_Item_Currency_ResearchPoints",
              "status": "present",
              "note": "Earned by handing in study items and spent on researches, both at the Research Station in the Outpost. The console can set an account's points. Not yet shown in a live run."
            },
            {
              "name": "Research: Anti Shield",
              "technical": "DA_Item_Research_Ascended_AntiShield",
              "status": "present",
              "note": "Its quest, its offer at the Research Station and the weapon upgrades it allows are in, for an account that owns the station in the Outpost; not yet shown in a live run."
            },
            {
              "name": "Research: Anti Weak Point",
              "technical": "DA_Item_Research_Ascended_AntiWeakPoint",
              "status": "present",
              "note": "Its quest, its offer at the Research Station and the weapon upgrades it allows are in, for an account that owns the station in the Outpost; not yet shown in a live run."
            },
            {
              "name": "Research: Burst Fire",
              "technical": "DA_Item_Research_Ascended_BurstFire",
              "status": "present",
              "note": "Its quest, its offer at the Research Station and the weapon upgrades it allows are in, for an account that owns the station in the Outpost; not yet shown in a live run."
            },
            {
              "name": "Research: Charged Burst",
              "technical": "DA_Item_Research_Ascended_ChargedBurst",
              "status": "present",
              "note": "Its quest, its offer at the Research Station and the weapon upgrades it allows are in, for an account that owns the station in the Outpost; not yet shown in a live run."
            },
            {
              "name": "Research: Drum Mag",
              "technical": "DA_Item_Research_Ascended_DrumMag",
              "status": "present",
              "note": "Its quest, its offer at the Research Station and the weapon upgrades it allows are in, for an account that owns the station in the Outpost; not yet shown in a live run."
            },
            {
              "name": "Research: Incendiary Grenades",
              "technical": "DA_Item_Research_Ascended_IncendiaryGrenades",
              "status": "present",
              "note": "Its quest, its offer at the Research Station and the weapon upgrades it allows are in, for an account that owns the station in the Outpost; not yet shown in a live run."
            },
            {
              "name": "Research: Incendiary Rounds",
              "technical": "DA_Item_Research_Ascended_IncendiaryRounds",
              "status": "present",
              "note": "Its quest, its offer at the Research Station and the weapon upgrades it allows are in, for an account that owns the station in the Outpost; not yet shown in a live run."
            },
            {
              "name": "Research: Increased Burst",
              "technical": "DA_Item_Research_Ascended_IncreasedBurst",
              "status": "present",
              "note": "Its quest, its offer at the Research Station and the weapon upgrades it allows are in, for an account that owns the station in the Outpost; not yet shown in a live run."
            },
            {
              "name": "Research: Ramping Damage",
              "technical": "DA_Item_Research_Ascended_RampingDamage",
              "status": "present",
              "note": "Its quest, its offer at the Research Station and the weapon upgrades it allows are in, for an account that owns the station in the Outpost; not yet shown in a live run."
            },
            {
              "name": "Research: Scoped",
              "technical": "DA_Item_Research_Ascended_Scoped",
              "status": "present",
              "note": "Its quest, its offer at the Research Station and the weapon upgrades it allows are in, for an account that owns the station in the Outpost; not yet shown in a live run."
            },
            {
              "name": "Research: Semi Auto",
              "technical": "DA_Item_Research_Ascended_SemiAuto",
              "status": "present",
              "note": "Its quest, its offer at the Research Station and the weapon upgrades it allows are in, for an account that owns the station in the Outpost; not yet shown in a live run."
            },
            {
              "name": "Research: Slug Rounds",
              "technical": "DA_Item_Research_Ascended_SlugRounds",
              "status": "present",
              "note": "Its quest, its offer at the Research Station and the weapon upgrades it allows are in, for an account that owns the station in the Outpost; not yet shown in a live run."
            },
            {
              "name": "Research: Sprint Shooting",
              "technical": "DA_Item_Research_Ascended_SprintShooting",
              "status": "present",
              "note": "Its quest, its offer at the Research Station and the weapon upgrades it allows are in, for an account that owns the station in the Outpost; not yet shown in a live run."
            },
            {
              "name": "Research: Straight Bolt",
              "technical": "DA_Item_Research_Ascended_StraightBolt",
              "status": "present",
              "note": "Its quest, its offer at the Research Station and the weapon upgrades it allows are in, for an account that owns the station in the Outpost; not yet shown in a live run."
            },
            {
              "name": "Research: X Rounds",
              "technical": "DA_Item_Research_Ascended_XRounds",
              "status": "present",
              "note": "Its quest, its offer at the Research Station and the weapon upgrades it allows are in, for an account that owns the station in the Outpost; not yet shown in a live run."
            }
          ]
        },
        {
          "name": "Rooms",
          "children": [
            {
              "name": "Rooms installed",
              "technical": "DA_Item_OutpostRoomsInstalled",
              "status": "present",
              "note": "Counts the rooms of the Outpost, which open its levels."
            }
          ]
        },
        {
          "name": "Furniture",
          "children": [
            {
              "name": "Alpine Wardrobe 01",
              "technical": "DA_OutpostFurniture_AlpineWardrobe_01",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Bar Stool 01 A",
              "technical": "DA_OutpostFurniture_BarStool_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Bird Cage Project Table 01 A",
              "technical": "DA_OutpostFurniture_BirdCageProject_Table_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Bird Cage Project Table 02 A",
              "technical": "DA_OutpostFurniture_BirdCageProject_Table_02_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "CA Lamp Floor 02 A",
              "technical": "DA_OutpostFurniture_CA_LampFloor_02_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Chambers Bed Table 01 A",
              "technical": "DA_OutpostFurniture_Chambers_BedTable_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Chambers Lamp 01 A",
              "technical": "DA_OutpostFurniture_Chambers_Lamp_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Chambers Shelf 01 A",
              "technical": "DA_OutpostFurniture_Chambers_Shelf_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Chandelier 01 A",
              "technical": "DA_OutpostFurniture_Chandelier_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Cmr Cupboard Cafe 01 A",
              "technical": "DA_OutpostFurniture_Cmr_CupboardCafe_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Cmr Lamp Ceiling 01 A",
              "technical": "DA_OutpostFurniture_Cmr_LampCeiling_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Cmr Shelf 03 A",
              "technical": "DA_OutpostFurniture_Cmr_Shelf_03_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Cmr Sofa 03 A",
              "technical": "DA_OutpostFurniture_Cmr_Sofa_03_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Console Chest 01 A",
              "technical": "DA_OutpostFurniture_ConsoleChest_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Construction Light 01 A",
              "technical": "DA_OutpostFurniture_ConstructionLight_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Bar Table 01 A",
              "technical": "DA_Outpost_Furniture_BarTable_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Cafeteria Table 01 A",
              "technical": "DA_Outpost_Furniture_CafeteriaTable_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Cmr Chair 01 A",
              "technical": "DA_Outpost_Furniture_Cmr_Chair_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Cmr Chair 03 A",
              "technical": "DA_Outpost_Furniture_Cmr_Chair_03_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Cmr Table 02 A",
              "technical": "DA_Outpost_Furniture_Cmr_Table_02_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Gvt Chair 01",
              "technical": "DA_Outpost_Furniture_Gvt_Chair_01",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Gvt Chair 02 A",
              "technical": "DA_Outpost_Furniture_Gvt_Chair_02_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture HOR Chair 01 A",
              "technical": "DA_Outpost_Furniture_HOR_Chair_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Res Armchair 01 A",
              "technical": "DA_Outpost_Furniture_Res_Armchair_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Res Chair 02 A",
              "technical": "DA_Outpost_Furniture_Res_Chair_02_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Res Chair 03 A",
              "technical": "DA_Outpost_Furniture_Res_Chair_03_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Res Table 01 A",
              "technical": "DA_Outpost_Furniture_Res_Table_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Res Table 02 A",
              "technical": "DA_Outpost_Furniture_Res_Table_02_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Res Table 03 A",
              "technical": "DA_Outpost_Furniture_Res_Table_03_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Rsr Chair 01 A",
              "technical": "DA_Outpost_Furniture_Rsr_Chair_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Rsr Chair 02 A",
              "technical": "DA_Outpost_Furniture_Rsr_Chair_02_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture RST Table 01 A",
              "technical": "DA_Outpost_Furniture_RST_Table_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Sct Chair 01 A",
              "technical": "DA_Outpost_Furniture_Sct_Chair_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Wrh Chair 01 A",
              "technical": "DA_Outpost_Furniture_Wrh_Chair_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Debris Draped 01",
              "technical": "DA_OutpostFurniture_DebrisDraped_01",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Debris Draped 02",
              "technical": "DA_OutpostFurniture_DebrisDraped_02",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Debris Draped 03",
              "technical": "DA_OutpostFurniture_DebrisDraped_03",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Debris Draped 04",
              "technical": "DA_OutpostFurniture_DebrisDraped_04",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Debris Draped 05",
              "technical": "DA_OutpostFurniture_DebrisDraped_05",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Debris Draped 06",
              "technical": "DA_OutpostFurniture_DebrisDraped_06",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Floor Lamp 02 A",
              "technical": "DA_OutpostFurniture_FloorLamp_02_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Glass Ceiling Lamp 01 A",
              "technical": "DA_OutpostFurniture_GlassCeilingLamp_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Gvt Lamp Ceiling 01 A",
              "technical": "DA_OutpostFurniture_Gvt_LampCeiling_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Gvt Sofa 01 A",
              "technical": "DA_OutpostFurniture_Gvt_Sofa_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Gvt Sofa 02 A",
              "technical": "DA_OutpostFurniture_Gvt_Sofa_02_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Gvt Sofa 03 A",
              "technical": "DA_OutpostFurniture_Gvt_Sofa_03_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Hme Stool 01 A",
              "technical": "DA_OutpostFurniture_Hme_Stool_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Offerings Console",
              "technical": "DA_OutpostFurniture_OfferingsConsole",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Project Winter Table 01 A",
              "technical": "DA_OutpostFurniture_ProjectWinter_Table_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Raider Den Bed 01",
              "technical": "DA_Outpost_Furniture_RaiderDen_Bed_01",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Raider Den Bed 02",
              "technical": "DA_Outpost_Furniture_RaiderDen_Bed_02",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Raider Den Bed 03",
              "technical": "DA_Outpost_Furniture_RaiderDen_Bed_03",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "DA Outpost Furniture Raider Den Bed 04",
              "technical": "DA_Outpost_Furniture_RaiderDen_Bed_04",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Raider Den Shelves 01",
              "technical": "DA_OutpostFurniture_RaiderDen_Shelves_01",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Raider Den Shelves 02",
              "technical": "DA_OutpostFurniture_RaiderDen_Shelves_02",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Raider Den Shelves 03",
              "technical": "DA_OutpostFurniture_RaiderDen_Shelves_03",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Raider Den Shelves 04",
              "technical": "DA_OutpostFurniture_RaiderDen_Shelves_04",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Res Ceiling Lamp 01 A",
              "technical": "DA_OutpostFurniture_Res_CeilingLamp_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Res Closet 01 A",
              "technical": "DA_OutpostFurniture_Res_Closet_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Res Drawer 01 A",
              "technical": "DA_OutpostFurniture_Res_Drawer_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Res Drawer Medical 01 A",
              "technical": "DA_OutpostFurniture_Res_DrawerMedical_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Res Piano 01 A",
              "technical": "DA_OutpostFurniture_Res_Piano_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Res Sofa 01 Y150 A",
              "technical": "DA_OutpostFurniture_Res_Sofa_01_Y150_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Res Sofa 01 Y150 A Patterns",
              "technical": "DA_OutpostFurniture_Res_Sofa_01_Y150_A_Patterns",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Res Sofa 01 Y150 A Patterns Geo",
              "technical": "DA_OutpostFurniture_Res_Sofa_01_Y150_A_Patterns_Geo",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Res Sofa 01 Y150 A Patterns Green Grometry",
              "technical": "DA_OutpostFurniture_Res_Sofa_01_Y150_A_Patterns_Green_Grometry",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Res Sofa 01 Y150 A Research Company BC",
              "technical": "DA_OutpostFurniture_Res_Sofa_01_Y150_A_ResearchCompany_BC",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Res Sofa 01 Y300 A",
              "technical": "DA_OutpostFurniture_Res_Sofa_01_Y300_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Res Sofa 01 Y300 A Patterns",
              "technical": "DA_OutpostFurniture_Res_Sofa_01_Y300_A_Patterns",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Res Sofa 01 Y300 A Patterns Geo",
              "technical": "DA_OutpostFurniture_Res_Sofa_01_Y300_A_Patterns_Geo",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Res Sofa 01 Y300 A Patterns Green Grometry",
              "technical": "DA_OutpostFurniture_Res_Sofa_01_Y300_A_Patterns_Green_Grometry",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Res Sofa 01 Y300 A Research Company BC",
              "technical": "DA_OutpostFurniture_Res_Sofa_01_Y300_A_ResearchCompany_BC",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Res Sofa 03 A",
              "technical": "DA_OutpostFurniture_Res_Sofa_03_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Res Tv Unit 01 A",
              "technical": "DA_OutpostFurniture_Res_TvUnit_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Rsr Cabinet M 02 X100cm A",
              "technical": "DA_OutpostFurniture_Rsr_Cabinet_M_02_X100cm_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Rsr Cabinet M 02 X100cm B",
              "technical": "DA_OutpostFurniture_Rsr_Cabinet_M_02_X100cm_B",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Rsr Cabinet M 02 X200cm A",
              "technical": "DA_OutpostFurniture_Rsr_Cabinet_M_02_X200cm_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Rsr Cabinet M 02 X200cm B",
              "technical": "DA_OutpostFurniture_Rsr_Cabinet_M_02_X200cm_B",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Rsr Cabinet S 01 B",
              "technical": "DA_OutpostFurniture_Rsr_Cabinet_S_01_B",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Rsr Cabinet S 02 A Blue",
              "technical": "DA_OutpostFurniture_Rsr_Cabinet_S_02_A_Blue",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Rsr Ceiling Light 01 A",
              "technical": "DA_OutpostFurniture_Rsr_CeilingLight_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Rsr Stool 01 A",
              "technical": "DA_OutpostFurniture_Rsr_Stool_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Shelves 02 A",
              "technical": "DA_OutpostFurniture_Shelves_02_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Shelves 02 B",
              "technical": "DA_OutpostFurniture_Shelves_02_B",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Sofa 01 A",
              "technical": "DA_OutpostFurniture_Sofa_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "South Forest Bush Holly 01 C",
              "technical": "DA_OutpostFurniture_South_Forest_Bush_Holly_01_C",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Stash 01 A",
              "technical": "DA_OutpostFurniture_Stash_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Stash 01 B",
              "technical": "DA_OutpostFurniture_Stash_01_B",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Stash 01 C",
              "technical": "DA_OutpostFurniture_Stash_01_C",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Stash 01 D",
              "technical": "DA_OutpostFurniture_Stash_01_D",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Venetian Dresser 01 A",
              "technical": "DA_OutpostFurniture_VenetianDresser_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Wardrobe 01 B",
              "technical": "DA_OutpostFurniture_Wardrobe_01_B",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Wardrobe 01 C",
              "technical": "DA_OutpostFurniture_Wardrobe_01_C",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Wardrobe 01 D",
              "technical": "DA_OutpostFurniture_Wardrobe_01_D",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Weapon Display 01 A",
              "technical": "DA_OutpostFurniture_WeaponDisplay_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Weapon Display 01 B",
              "technical": "DA_OutpostFurniture_WeaponDisplay_01_B",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Weapon Display 01 C",
              "technical": "DA_OutpostFurniture_WeaponDisplay_01_C",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Weather Monitor 01 Chair",
              "technical": "DA_OutpostFurniture_WeatherMonitor_01_Chair",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Weather Monitor 01 Table",
              "technical": "DA_OutpostFurniture_WeatherMonitor_01_Table",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Wrh Desk 01 A",
              "technical": "DA_OutpostFurniture_Wrh_Desk_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            },
            {
              "name": "Wrh Drawers 01 A",
              "technical": "DA_OutpostFurniture_Wrh_Drawers_01_A",
              "status": "present",
              "note": "Can be made, placed, put away and taken apart in the Outpost."
            }
          ]
        }
      ]
    },
    {
      "name": "Skill tree & levels",
      "children": [
        {
          "name": "Levels",
          "children": [
            {
              "name": "Experience points",
              "technical": "DA_Item_XP_Points",
              "status": "almost",
              "waitingOn": [
                "xp-levels"
              ]
            }
          ]
        },
        {
          "name": "Skill tree",
          "children": [
            {
              "name": "Skill points",
              "technical": "DA_Item_Currency_SkillPoints",
              "status": "working",
              "note": "One per level and one for a player's first experience. Spent in the skill tree."
            },
            {
              "name": "Used To The Weight",
              "technical": "DA_CharacterSkill_ArmorSpeedCompensation_OctTree",
              "status": "present",
              "note": "How much of a shield's slowdown it takes away is a setting, not the game's own value; not yet shown in a live run."
            },
            {
              "name": "Traveling Tinkerer",
              "technical": "DA_CharacterSkill_BonusFieldCraftRecipes_OctTree",
              "status": "present",
              "note": "Adds recipes to crafting in raids; not yet shown in a live run."
            },
            {
              "name": "A Little Extra",
              "technical": "DA_CharacterSkill_BreachGift_OctTree",
              "status": "present",
              "note": "The first breach of a door or container drops 1 or 2 materials from the game's own list; where they land is a guess. Not yet shown in a live run."
            },
            {
              "name": "Proficient Pryer",
              "technical": "DA_CharacterSkill_BreachSpeed_OctTree",
              "status": "present",
              "note": "Shortens breaches of barricaded doors and containers; not yet shown in a live run."
            },
            {
              "name": "Gentle Pressure",
              "technical": "DA_CharacterSkill_BreachVolume_OctTree",
              "status": "present",
              "note": "Makes breaches quieter for players, not for ARCs; not yet shown in a live run."
            },
            {
              "name": "Vault 'n' Carry",
              "technical": "DA_CharacterSkill_CarryableVaulting",
              "status": "present",
              "note": "Lets a raider jump and vault with an object in their hands; not yet shown in a live run."
            },
            {
              "name": "Broad Shoulders",
              "technical": "DA_CharacterSkill_CarryWeightIncrease_OctTree",
              "status": "present",
              "note": "Raises the carrying limit in raids; not yet shown in a live run."
            },
            {
              "name": "Nimble Climber",
              "technical": "DA_CharacterSkill_ClimbSpeed_OctTree",
              "status": "present",
              "note": "Speeds up ladders and vaults; not yet shown in a live run."
            },
            {
              "name": "Agile Croucher",
              "technical": "DA_CharacterSkill_CrouchSpeed_OctTree",
              "status": "present",
              "note": "Speeds up crouched movement; not yet shown in a live run."
            },
            {
              "name": "Fight Or Flight",
              "technical": "DA_CharacterSkill_DamageStaminaBoost_OctTree",
              "status": "present",
              "note": "Gives stamina when the raider is hurt, at most once per 15 seconds without damage; not yet shown in a live run."
            },
            {
              "name": "Downed But Determined",
              "technical": "DA_CharacterSkill_DBNOBleedRate_OctTree",
              "status": "present",
              "note": "Slows the bleeding while downed; not yet shown in a live run."
            },
            {
              "name": "Crawl Before You Walk",
              "technical": "DA_CharacterSkill_DBNOMovementSpeed_OctTree",
              "status": "present",
              "note": "Speeds up crawling while downed; not yet shown in a live run."
            },
            {
              "name": "Vigorous Vaulter",
              "technical": "DA_CharacterSkill_DisableExhaustedVault_OctTree",
              "status": "present",
              "note": "Lets an exhausted raider vault as usual; not yet shown in a live run."
            },
            {
              "name": "Effortless Roll",
              "technical": "DA_CharacterSkill_DodgeRollStaminaCost_OctTree",
              "status": "present",
              "note": "Lowers the stamina a dodge roll costs; not yet shown in a live run."
            },
            {
              "name": "Looter's Luck",
              "technical": "DA_CharacterSkill_DoubleLootReveal_OctTree",
              "status": "present",
              "note": "Sometimes reveals two items at once; not yet shown in a live run."
            },
            {
              "name": "Speedy Mule",
              "technical": "DA_CharacterSkill_EncumberedMoveSpeed",
              "status": "present",
              "note": "Speeds up a raider far over the carrying limit; not yet shown in a live run."
            },
            {
              "name": "Mule's Gallop",
              "technical": "DA_CharacterSkill_EncumberedSprinting",
              "status": "present",
              "note": "Lets a raider far over the carrying limit sprint; not yet shown in a live run."
            },
            {
              "name": "Three Deep Breaths",
              "technical": "DA_CharacterSkill_ExhaustedStateExitThreshold_OctTree",
              "status": "present",
              "note": "Ends exhaustion sooner; not yet shown in a live run."
            },
            {
              "name": "Road Warrior",
              "technical": "DA_CharacterSkill_ExpertScavenging",
              "status": "present",
              "note": "Recycling an item in a raid gives all its materials; not yet shown in a live run."
            },
            {
              "name": "Sturdy Ankles",
              "technical": "DA_CharacterSkill_FallDamage_OctTree",
              "status": "present",
              "note": "Lowers fall damage; not yet shown in a live run."
            },
            {
              "name": "Right Back At It",
              "technical": "DA_CharacterSkill_FallRecoveryDuration",
              "status": "present",
              "note": "Shortens the recovery from a hard landing; not yet shown in a live run."
            },
            {
              "name": "Field Repair",
              "technical": "DA_CharacterSkill_FieldRepair",
              "status": "present",
              "note": "Lets raiders repair their gear in raids; not yet shown in a live run. How much a repair restores is an estimate."
            },
            {
              "name": "Weapon Bash",
              "technical": "DA_CharacterSkill_FirearmBash",
              "status": "present",
              "note": "Strikes the nearest ARC or raider in front with the gun in hand, for stamina; not yet shown in a live run."
            },
            {
              "name": "In The Flow",
              "technical": "DA_CharacterSkill_FlowState",
              "status": "present",
              "note": "Vaults and recovery rolls fill a meter that makes vaults faster and moves cheaper; not yet shown in a live run."
            },
            {
              "name": "Back On Your Feet",
              "technical": "DA_CharacterSkill_HealthRegen_OctTree",
              "status": "present",
              "note": "Below 40 health, 1 health comes back every second once the raider took no damage for 30 seconds; not yet shown in a live run."
            },
            {
              "name": "Bull Rush",
              "technical": "DA_CharacterSkill_Juggernaut",
              "status": "present",
              "note": "A sprinting raider with empty hands rushes ahead for 40 stamina and pushes the first raider or ARC in the way, without damage. How hard is a guess; not yet shown in a live run."
            },
            {
              "name": "Security Breach",
              "technical": "DA_CharacterSkill_LevelTwoBreach_OctTree",
              "status": "present",
              "note": "Opens security lockers (the weapon racks), which nobody can search without it; not yet shown in a live run."
            },
            {
              "name": "Looter's Instincts",
              "technical": "DA_CharacterSkill_LootRevealSpeed_OctTree",
              "status": "present",
              "note": "Speeds up searches; not yet shown in a live run."
            },
            {
              "name": "Youthful Lungs",
              "technical": "DA_CharacterSkill_MaxStamina_OctTree",
              "status": "present",
              "note": "Raises the maximum stamina to 125; not yet shown in a live run."
            },
            {
              "name": "Minesweeper",
              "technical": "DA_CharacterSkill_MineDisarm_OctTree",
              "status": "present",
              "note": "Lets a raider disarm the mines of raiders outside their squad. Not yet checked in a live run."
            },
            {
              "name": "Quick Roll",
              "technical": "DA_CharacterSkill_NinjaRoll",
              "status": "present",
              "note": "Gives the quicker dodge roll; not yet shown in a live run."
            },
            {
              "name": "Stubborn Mule",
              "technical": "DA_CharacterSkill_OverencumberedStaminaRegen_OctTree",
              "status": "present",
              "note": "Slows the stamina recharge less over the carrying limit; not yet shown in a live run."
            },
            {
              "name": "Stylish Landing",
              "technical": "DA_CharacterSkill_RecoveryRollHeight_OctTree",
              "status": "present",
              "note": "Allows recovery rolls from higher falls; not yet shown in a live run."
            },
            {
              "name": "Turtle Crawl",
              "technical": "DA_CharacterSkill_ReducedDBNODamage_OctTree",
              "status": "present",
              "note": "Lowers the damage taken while downed; not yet shown in a live run."
            },
            {
              "name": "Silent Scavenger",
              "technical": "DA_CharacterSkill_ReducedLootingNoise_OctTree",
              "status": "present",
              "note": "Makes searches quieter for every player near; not yet shown in a live run."
            },
            {
              "name": "Loaded Arms",
              "technical": "DA_CharacterSkill_ReducedWeaponEncumbrance_OctTree",
              "status": "present",
              "note": "Halves the weight of the equipped weapons; not yet shown in a live run."
            },
            {
              "name": "Sprinting On Fumes",
              "technical": "DA_CharacterSkill_RunForrest",
              "status": "present",
              "note": "A sprint goes on with almost no stamina left, and recharging then starts later; not yet shown in a live run."
            },
            {
              "name": "Sure-Footed Scrambler",
              "technical": "DA_CharacterSkill_ScrambleStateDuration",
              "status": "missing",
              "note": "Can be unlocked, but scrambling up steep slopes is not simulated yet."
            },
            {
              "name": "Slip and Slide",
              "technical": "DA_CharacterSkill_SlideFriction_OctTree",
              "status": "present",
              "note": "Lengthens slides downhill, as in the game; not yet shown in a live run."
            },
            {
              "name": "Swift Start",
              "technical": "DA_CharacterSkill_SprintBoostDuration",
              "status": "present",
              "note": "Lengthens the burst of speed at the start of a sprint; not yet shown in a live run."
            },
            {
              "name": "Vaults on Vaults on Vaults",
              "technical": "DA_CharacterSkill_StaminaFreeVault_OctTree",
              "status": "present",
              "note": "Vaults cost no stamina; not yet shown in a live run."
            },
            {
              "name": "Nomadic Crafting",
              "technical": "DA_CharacterSkill_SuperFieldCrafting",
              "status": "present",
              "note": "Adds the best recipes to crafting in raids, three of which also need their blueprint; not yet shown in a live run."
            },
            {
              "name": "Marathon Runner",
              "technical": "DA_CharacterSkill_TraversalStaminaCost_OctTree",
              "status": "present",
              "note": "Lowers the stamina that sprinting, jumping and vaulting cost; not yet shown in a live run."
            },
            {
              "name": "In-Round Crafting",
              "technical": "DA_CharacterSkill_UnlockFieldCraft_OctTree",
              "status": "present",
              "note": "Opens crafting in raids; not yet shown in a live run."
            },
            {
              "name": "Vault Spring",
              "technical": "DA_CharacterSkill_VaultSpring_OctTree",
              "status": "present",
              "note": "Lets a raider jump on from the top of what it vaults, and off a wall it runs up; not yet shown in a live run."
            },
            {
              "name": "Wall Run",
              "technical": "DA_CharacterSkill_WallClimb",
              "status": "present",
              "note": "A sprinting jump at a wall runs up it, onto its edge when that is in reach. Other players see the raider move, but not the wall run animation; not yet shown in a live run."
            },
            {
              "name": "Off The Wall",
              "technical": "DA_CharacterSkill_WallLeapDistance_OctTree",
              "status": "present",
              "note": "Makes a jump off a wall during a vault up to half again as fast; not yet shown in a live run."
            },
            {
              "name": "Ready To Roll",
              "technical": "DA_CharacterSkill_RecoveryRollWindow",
              "status": "present",
              "note": "The tree still sells it, but the game no longer applies this skill."
            }
          ]
        },
        {
          "name": "Skills of augments",
          "children": [
            {
              "name": "Health Regen++",
              "technical": "DA_CharacterSkill_HealthRegen2",
              "status": "present",
              "note": "Not in the skill tree: it comes with the augment Combat Mk. 3 (Aggressive). 2 health come back every 5 seconds, up to full health, once the raider took no damage for 30 seconds; not yet shown in a live run."
            },
            {
              "name": "Quickdraw",
              "technical": "DA_CharacterSkill_Quickdraw",
              "status": "present",
              "note": "Not in the skill tree: it comes with the augment Combat Mk. 3 (Flanking). Pistols and hand cannons are drawn a third faster; not yet shown in a live run."
            },
            {
              "name": "Anti-Tick Field",
              "technical": "DA_CharacterSkill_AntiTickField",
              "status": "present",
              "note": "Not in the skill tree: it comes with the augment Looting Mk. 2. Ticks that hold on to the raider are thrown off after a second; not yet shown in a live run."
            },
            {
              "name": "Emergency Adrenaline",
              "technical": "DA_CharacterSkill_EmergencyADDS",
              "status": "present",
              "note": "Not in the skill tree: it comes with the augment Looting Mk. 3 (Cautious). The raider gets some stamina over 5 seconds when their shield breaks. How long it takes before another break does so is a guess; not yet shown in a live run."
            },
            {
              "name": "Emergency Tourniquet",
              "technical": "DA_CharacterSkill_FullBodyTourniquet",
              "status": "present",
              "note": "Not in the skill tree: it comes with the augment Looting Mk. 3 (Survivor). A downed raider who lies still stops bleeding out and recovers up to 75% of their downed health, 1 every second; not yet shown in a live run."
            },
            {
              "name": "Emergency Smoke",
              "technical": "DA_CharacterSkill_EmergencySmoke",
              "status": "working",
              "note": "Merged PR #48 (1ce14699): deploy Emergency Smoke on lethal/DBNO shield break; upstream #126/#750.",
              "waitingOn": [
                "augment-skills"
              ]
            },
            {
              "name": "Health Regen",
              "technical": "DA_CharacterSkill_HealthRegen1",
              "status": "present",
              "note": "Not in the skill tree: it comes with the augments Combat Mk. 2 and Tactical Mk. 3 (Revival). 1 health comes back every 5 seconds, up to full health, once the raider took no damage for 30 seconds; not yet shown in a live run."
            },
            {
              "name": "Running Repair",
              "technical": "DA_CharacterSkill_MobileRepair",
              "status": "working",
              "note": "Merged upstream #429 (in fork/main 6c543ec4): Running Repair for shield rechargers."
            },
            {
              "name": "Cloud of Renewal",
              "technical": "DA_CharacterSkill_RevivalTopUp",
              "status": "working",
              "note": "Merged upstream #754 (in fork/main 6c543ec4): Cloud of Renewal healing cloud on revive."
            }
          ]
        }
      ]
    },
    {
      "name": "Projects",
      "children": [
        {
          "name": "Sheltered Retreat",
          "technical": "Project_ShelteredRetreat",
          "status": "present",
          "note": "Every step can be done and gives its rewards. It leads to the Outpost. A live run began it; its raid quests are not yet shown in one."
        },
        {
          "name": "Trophy Display",
          "technical": "Project_TrophyDisplay",
          "status": "working",
          "note": "Every step can be done and gives its rewards. A live run gave items for the first two steps and finished the others from the console."
        },
        {
          "name": "Soul's Offering",
          "technical": "Project_SoulsOffering",
          "status": "missing",
          "note": "Not among the projects ARES has."
        },
        {
          "name": "Expedition",
          "children": [
            {
              "name": "Expedition project",
              "technical": "Project_Expedition",
              "status": "missing",
              "note": "There are no expeditions yet."
            },
            {
              "name": "Expedition reward",
              "technical": "DA_Item_Currency_ExpeditionReward",
              "status": "present",
              "note": "Upstream PR #769: ExpeditionReward persistence currency asset ID."
            },
            {
              "name": "Expedition stash",
              "technical": "DA_Inventory_ExpeditionStashContainer",
              "status": "missing"
            }
          ]
        }
      ]
    },
    {
      "name": "Quests",
      "children": [
        {
          "name": "Apollo",
          "children": [
            {
              "name": "A First Foothold",
              "technical": "Quest_BlueGateIntroInfrastructure",
              "status": "present"
            },
            {
              "name": "A Warm Place To Rest",
              "technical": "Quest_FindingSurvivorsBuriedCity",
              "status": "present"
            },
            {
              "name": "Bait, Fetch, Blast",
              "technical": "Quest_DestroyATarragon",
              "status": "present"
            },
            {
              "name": "Battening Down",
              "technical": "Quest_RivenTidesIntroOceanWall",
              "status": "present"
            },
            {
              "name": "Building a Library",
              "technical": "Quest_RareBooks",
              "status": "present"
            },
            {
              "name": "Espresso",
              "technical": "Quest_Espresso",
              "status": "present"
            },
            {
              "name": "Groundbreaking",
              "technical": "Quest_ReinforceToledoWhiteboard",
              "status": "present"
            },
            {
              "name": "Movie Night",
              "technical": "Quest_MovieNight",
              "status": "present"
            },
            {
              "name": "Nothing Gained",
              "technical": "Quest_QueensMatriarchsFight",
              "status": "present"
            },
            {
              "name": "Nothing Ventured",
              "technical": "Quest_QueensMatriarchsPrepare",
              "status": "present"
            },
            {
              "name": "Paving the Way",
              "technical": "Quest_ReinforceToledoResearch",
              "status": "present"
            },
            {
              "name": "Safe Passage",
              "technical": "Quest_SafePassage",
              "status": "present"
            },
            {
              "name": "Shoring Up Defenses",
              "technical": "Quest_RivenTidesIntroDefenses",
              "status": "present"
            },
            {
              "name": "Sparks Fly",
              "technical": "Quest_SnapBlastHornet",
              "status": "present",
              "note": "Its optional goal, a kill with a sticky grenade, can't be done yet."
            },
            {
              "name": "Test Case",
              "technical": "Quest_ArcOptimization",
              "status": "present"
            },
            {
              "name": "The Clean Dream",
              "technical": "Quest_ApolloWaterFilters",
              "status": "present"
            },
            {
              "name": "The League",
              "technical": "Quest_TheLeague",
              "status": "present"
            },
            {
              "name": "To The Skies",
              "technical": "Quest_SkybucketPrototype",
              "status": "present"
            },
            {
              "name": "What Goes Around",
              "technical": "Quest_FireballBurner",
              "status": "present",
              "note": "Raids can't count all of its goals yet; those count as done."
            }
          ]
        },
        {
          "name": "Celeste",
          "children": [
            {
              "name": "A Bad Feeling",
              "technical": "Quest_InvestigateArcPartTwo",
              "status": "present"
            },
            {
              "name": "A Balanced Harvest",
              "technical": "Quest_WheatPartOne",
              "status": "present"
            },
            {
              "name": "A Rising Tide",
              "technical": "Quest_DamExodusPower",
              "status": "present"
            },
            {
              "name": "A Symbol of Unification",
              "technical": "Quest_SymbolOfUnification",
              "status": "present"
            },
            {
              "name": "A Wrench in the Works",
              "technical": "Quest_MutinySpreadingSpaceport",
              "status": "present"
            },
            {
              "name": "After Rain Comes",
              "technical": "Quest_SolarPanelFlashFlood",
              "status": "present"
            },
            {
              "name": "Bees!",
              "technical": "Quest_Bees",
              "status": "present"
            },
            {
              "name": "Celeste's Teenage Rebellion",
              "technical": "Quest_TeenageRebellion",
              "status": "present"
            },
            {
              "name": "Celeste’s Journals",
              "technical": "Quest_CelestesJournals",
              "status": "present"
            },
            {
              "name": "Digging Up Dirt",
              "technical": "Quest_DiggingUpDirt",
              "status": "present"
            },
            {
              "name": "Disrupting the Frigate",
              "technical": "Quest_DisruptingFrigate",
              "status": "present",
              "note": "Raids can't count all of its goals yet; those count as done."
            },
            {
              "name": "Echoes of Victory Ridge",
              "technical": "Quest_SearchVictoryRidge",
              "status": "present"
            },
            {
              "name": "Exploring Pendola Pass",
              "technical": "Quest_ExploreFrozenTrail",
              "status": "present"
            },
            {
              "name": "Flickering Threat",
              "technical": "Quest_PowerOutPartTwo",
              "status": "present"
            },
            {
              "name": "Greasing Her Palms",
              "technical": "Quest_GreasingHerPalms",
              "status": "present"
            },
            {
              "name": "Keeping an Eye Out",
              "technical": "Quest_BilguunsEye",
              "status": "present"
            },
            {
              "name": "Keeping the Memory",
              "technical": "Quest_KeepingTheMemory",
              "status": "present"
            },
            {
              "name": "Line in the Sand",
              "technical": "Quest_MutinySpreadingBuriedCity",
              "status": "present"
            },
            {
              "name": "Power Out",
              "technical": "Quest_PowerOutPartOne",
              "status": "present"
            },
            {
              "name": "Ruins and Reverberations",
              "technical": "Quest_TestObservatoryTrap",
              "status": "present"
            },
            {
              "name": "Sizing Things Up",
              "technical": "Quest_ScoutFallenCollector",
              "status": "present"
            },
            {
              "name": "Someone Else's Shoes",
              "technical": "Quest_AndroidEmpathy",
              "status": "present"
            },
            {
              "name": "Source of the Contamination",
              "technical": "Quest_SecureWaterPartTwo",
              "status": "present"
            },
            {
              "name": "Straight Record",
              "technical": "Quest_StraightRecord",
              "status": "present"
            },
            {
              "name": "Switching the Supply",
              "technical": "Quest_SecureWaterPartThree",
              "status": "present"
            },
            {
              "name": "The Root of the Matter",
              "technical": "Quest_WheatPartThree",
              "status": "present"
            },
            {
              "name": "Tribute to Toledo",
              "technical": "Quest_ToledoTribute",
              "status": "present"
            },
            {
              "name": "Turnabout",
              "technical": "Quest_Turnabout",
              "status": "present"
            },
            {
              "name": "Untended Garden",
              "technical": "Quest_WheatPartTwo",
              "status": "present"
            },
            {
              "name": "Water Troubles",
              "technical": "Quest_SecureWaterPartOne",
              "status": "present"
            },
            {
              "name": "Wires Crossed",
              "technical": "Quest_InvestigateFallenCollector",
              "status": "present"
            },
            {
              "name": "Worth Your Salt",
              "technical": "Quest_SaltBattery",
              "status": "present"
            }
          ]
        },
        {
          "name": "Lance",
          "children": [
            {
              "name": "A New Type of Plant",
              "technical": "Quest_NewPlant",
              "status": "present"
            },
            {
              "name": "A Reveal in Ruins",
              "technical": "Quest_Analyzer",
              "status": "present"
            },
            {
              "name": "Celeste’s Childhood Drawings",
              "technical": "Quest_ChildhoodDrawings",
              "status": "present"
            },
            {
              "name": "Doctor's Orders",
              "technical": "Quest_LanceBandages",
              "status": "present"
            },
            {
              "name": "Empathetic Prototypes",
              "technical": "Quest_PreciousCargo",
              "status": "present"
            },
            {
              "name": "In My Image",
              "technical": "Quest_StellaMontisIntroOne",
              "status": "present"
            },
            {
              "name": "Life of a Pharmacist",
              "technical": "Quest_DescribeThePharmacist",
              "status": "present"
            },
            {
              "name": "Medical Merchandise",
              "technical": "Quest_LootMedicalAreas",
              "status": "present"
            },
            {
              "name": "On Deaf Ears",
              "technical": "Quest_EchostrideStella",
              "status": "present"
            },
            {
              "name": "On The Map",
              "technical": "Quest_EchostrideSpaceport",
              "status": "present"
            },
            {
              "name": "Prescriptions of the Past",
              "technical": "Quest_Medicine",
              "status": "present"
            }
          ]
        },
        {
          "name": "Shani",
          "children": [
            {
              "name": "A Dead End",
              "technical": "Quest_MantikorSpeech",
              "status": "present"
            },
            {
              "name": "A Lay of the Land",
              "technical": "Quest_FindLidarScanners",
              "status": "present"
            },
            {
              "name": "A Prime Specimen",
              "technical": "Quest_DeforesterHusk",
              "status": "present",
              "note": "Raids can't count all of its goals yet; those count as done."
            },
            {
              "name": "A Toxic Trail",
              "technical": "Quest_WaterSaboteur",
              "status": "present"
            },
            {
              "name": "Belly of the Beast",
              "technical": "Quest_InsideFallenCollector",
              "status": "present"
            },
            {
              "name": "Boarding the Frigate",
              "technical": "Quest_BoardingFrigate",
              "status": "present",
              "note": "Raids can't count all of its goals yet; those count as done."
            },
            {
              "name": "Bombing Run",
              "technical": "Quest_FightABombardier",
              "status": "present"
            },
            {
              "name": "Clamoring for Attention",
              "technical": "Quest_NoiseTraps",
              "status": "present"
            },
            {
              "name": "Clearer Skies",
              "technical": "Quest_OnboardingARCAlloy",
              "status": "present"
            },
            {
              "name": "Cold Storage",
              "technical": "Quest_StellaMontisIntroTwo",
              "status": "present"
            },
            {
              "name": "Combat Recon",
              "technical": "Quest_PrepForBombardier",
              "status": "present"
            },
            {
              "name": "Communication Hideout",
              "technical": "Quest_CommunicationHideout",
              "status": "present"
            },
            {
              "name": "Deciphering The Data",
              "technical": "Quest_ReinforceToledoDecrypt",
              "status": "present"
            },
            {
              "name": "Dormant Barons",
              "technical": "Quest_MoreArcPartTwo",
              "status": "present"
            },
            {
              "name": "Down to Earth",
              "technical": "Quest_DeliverFieldCrates",
              "status": "present"
            },
            {
              "name": "Dust on the Wires",
              "technical": "Quest_ShaniScouts",
              "status": "present"
            },
            {
              "name": "Eyes in the Sky",
              "technical": "Quest_PlaceLidarScanners",
              "status": "present"
            },
            {
              "name": "Fragmented Logs",
              "technical": "Quest_DormantState",
              "status": "present"
            },
            {
              "name": "Furtive Meetings",
              "technical": "Quest_OffRecord",
              "status": "present"
            },
            {
              "name": "Hatch Repairs",
              "technical": "Quest_HatchRepairs",
              "status": "present"
            },
            {
              "name": "Home to Roost",
              "technical": "Quest_MantikorJoinsMutiny",
              "status": "present"
            },
            {
              "name": "Into the Fray",
              "technical": "Quest_FinalArcPartTwo",
              "status": "present"
            },
            {
              "name": "Last Entry",
              "technical": "Quest_LastEntry",
              "status": "present"
            },
            {
              "name": "Lost in Transmission",
              "technical": "Quest_ControlTowerConnection",
              "status": "present"
            },
            {
              "name": "Mixed Signals",
              "technical": "Quest_StunARollbot",
              "status": "present"
            },
            {
              "name": "Off The Radar",
              "technical": "Quest_OnboardingFieldDepotAntennas",
              "status": "present"
            },
            {
              "name": "Our Presence up There",
              "technical": "Quest_MarkPatternHouseTheDamPartTwo",
              "status": "present"
            },
            {
              "name": "Out of the Shadows",
              "technical": "Quest_FinalArcPartOne",
              "status": "present"
            },
            {
              "name": "Picking Up The Pieces",
              "technical": "Quest_OnboardingLootAreas",
              "status": "done",
              "note": "Shows its title, text and goals, can be accepted with Shani's voice line, raids count its goals, and it can be handed in."
            },
            {
              "name": "Reduced to Rubble",
              "technical": "Quest_BlueGateIntroDestruction",
              "status": "present"
            },
            {
              "name": "The First Nomads",
              "technical": "Quest_NomadsOutskirtsBunker",
              "status": "working",
              "note": "Shani offers it after a raid in which the player or a squadmate was at the sphere in the Hidden Bunker of the Spaceport. Raids on Blue Gate and Stella Montis count its goals. When it is offered, finishing it and handing it in are not yet shown in a live run."
            },
            {
              "name": "The Stench of Corruption",
              "technical": "Quest_FlushingTerminal",
              "status": "present"
            },
            {
              "name": "The Trifecta",
              "technical": "Quest_MoreArcPartOne",
              "status": "present"
            },
            {
              "name": "Tracks of the Beast",
              "technical": "Quest_ReconMeerkat",
              "status": "present"
            },
            {
              "name": "Trash Into Treasure",
              "technical": "Quest_OnboardingRecycling",
              "status": "present"
            },
            {
              "name": "Waking the Grid",
              "technical": "Quest_SensorGrid",
              "status": "present"
            },
            {
              "name": "When Everything Falls",
              "technical": "Quest_StormingSpaceport",
              "status": "present"
            },
            {
              "name": "With A Trace",
              "technical": "Quest_BlueGateIntroNomads",
              "status": "present"
            },
            {
              "name": "With a View",
              "technical": "Quest_CalibrationDevice",
              "status": "present"
            }
          ]
        },
        {
          "name": "Tian Wen",
          "children": [
            {
              "name": "A Better Use",
              "technical": "Quest_LootSupplyDrop",
              "status": "present",
              "note": "Raids can't count all of its goals yet; those count as done."
            },
            {
              "name": "Armored Transports",
              "technical": "Quest_BlueGateArmoredTransports",
              "status": "present",
              "note": "Raids can't count all of its goals yet; those count as done."
            },
            {
              "name": "Back on Top",
              "technical": "Quest_MarkPatternHouseTheDam",
              "status": "present"
            },
            {
              "name": "Broken Monument",
              "technical": "Quest_BrokenMonument",
              "status": "present"
            },
            {
              "name": "Collision Course",
              "technical": "Quest_DestroyAComet",
              "status": "present"
            },
            {
              "name": "Eyes on the Prize",
              "technical": "Quest_EyesOnThePrize",
              "status": "present"
            },
            {
              "name": "Industrial Espionage",
              "technical": "Quest_IndustrialEspionage",
              "status": "present"
            },
            {
              "name": "Marked for Death",
              "technical": "Quest_MarkedForDeath",
              "status": "present"
            },
            {
              "name": "Market Correction",
              "technical": "Quest_MarketCorrection",
              "status": "present"
            },
            {
              "name": "Outstanding Balance",
              "technical": "Quest_DodgerStash",
              "status": "present"
            },
            {
              "name": "Safe Harbor",
              "technical": "Quest_MutinySpreadingRivenTides",
              "status": "present"
            },
            {
              "name": "Settled in Full",
              "technical": "Quest_BastionCell",
              "status": "present"
            },
            {
              "name": "Snap and Salvage",
              "technical": "Quest_StellaMontisIntroThree",
              "status": "present"
            },
            {
              "name": "Stable Housing",
              "technical": "Quest_VaultAndroid",
              "status": "present"
            },
            {
              "name": "The Major’s Footlocker",
              "technical": "Quest_MajorsFootlocker",
              "status": "present"
            },
            {
              "name": "The Right Tool",
              "technical": "Quest_MoreArcPartThree",
              "status": "present"
            },
            {
              "name": "Unexpected Initiative",
              "technical": "Quest_GreenhousePartOne",
              "status": "present"
            },
            {
              "name": "What We Left Behind",
              "technical": "Quest_LootRaiderCamps",
              "status": "present"
            }
          ]
        },
        {
          "name": "Nomadic Envoys",
          "children": [
            {
              "name": "A Path Not Yours",
              "technical": "Quest_NomadBilguunPath",
              "status": "present"
            },
            {
              "name": "Clean Hands",
              "technical": "Quest_NomadCleanHands",
              "status": "present"
            },
            {
              "name": "Divided",
              "technical": "Quest_NomadRadioVoices",
              "status": "present"
            },
            {
              "name": "Taking Stock",
              "technical": "Quest_NomadTakingStock",
              "status": "present"
            }
          ]
        },
        {
          "name": "Quest areas",
          "children": [
            {
              "name": "Dam Battlegrounds",
              "children": [
                {
                  "name": "POI The Dam Admin",
                  "technical": "DA_QuestArea_POI_TheDam_Admin",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI The Dam Control Tower Top",
                  "technical": "DA_QuestArea_POI_TheDam_ControlTowerTop",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI The Dam Flood Access Tunnel",
                  "technical": "DA_QuestArea_POI_TheDam_FloodAccessTunnel",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI The Dam Flood Access Tunnel Water",
                  "technical": "DA_QuestArea_POI_TheDam_FloodAccessTunnel_Water",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI The Dam Generator Complex",
                  "technical": "DA_QuestArea_POI_TheDam_GeneratorComplex",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI The Dam Hydroponic Dome Complex",
                  "technical": "DA_QuestArea_POI_TheDam_HydroponicDomeComplex",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI The Dam Old Battleground",
                  "technical": "DA_QuestArea_POI_TheDam_OldBattleground",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "POI The Dam Pattern House",
                  "technical": "DA_QuestArea_POI_TheDam_PatternHouse",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI The Dam Red Lakes",
                  "technical": "DA_QuestArea_POI_TheDam_RedLakes",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "POI The Dam Research Lab",
                  "technical": "DA_QuestArea_POI_TheDam_ResearchLab",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI The Dam South Swamp Outpost",
                  "technical": "DA_QuestArea_POI_TheDam_SouthSwampOutpost",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI The Dam Swamp Flood Spill Intake",
                  "technical": "DA_QuestArea_POI_TheDam_Swamp_FloodSpillIntake",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI The Dam Water Control Building",
                  "technical": "DA_QuestArea_POI_TheDam_WaterControlBuilding",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI The Dam Water Control Building Locked Room",
                  "technical": "DA_QuestArea_POI_TheDam_WaterControlBuilding_LockedRoom",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI The Dam Water Saboteur",
                  "technical": "DA_QuestArea_POI_TheDam_WaterSaboteur",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "The Dam Admin Medical Bay",
                  "technical": "DA_QuestArea_TheDam_Admin_MedicalBay",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "The Dam Generator Room",
                  "technical": "DA_QuestArea_TheDam_GeneratorRoom",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "The Dam Swamp",
                  "technical": "DA_QuestArea_TheDam_Swamp",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "The Dam Ventilation Shaft",
                  "technical": "DA_QuestArea_TheDam_VentilationShaft",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "The Dam Victory Ridge",
                  "technical": "DA_QuestArea_TheDam_VictoryRidge",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Dam Power Control",
                  "technical": "DA_QuestArea_Dam_PowerControl",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Gondola Prototype Dam",
                  "technical": "DA_QuestArea_GondolaPrototype_Dam",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                }
              ]
            },
            {
              "name": "Buried City",
              "children": [
                {
                  "name": "Buried City",
                  "technical": "DA_QuestArea_BuriedCity",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Buried City Breachable Parking Garage",
                  "technical": "DA_QuestArea_BuriedCity_BreachableParkingGarage",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Buried City Breachable Space Travel",
                  "technical": "DA_QuestArea_BuriedCity_BreachableSpaceTravel",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Buried City Digging Up Dirt",
                  "technical": "DA_QuestArea_BuriedCity_DiggingUpDirt",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Buried City Flooded Sun Cells",
                  "technical": "DA_QuestArea_BuriedCity_FloodedSunCells",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Buried City Galleria",
                  "technical": "DA_QuestArea_BuriedCity_Galleria",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Buried City Gas Station",
                  "technical": "DA_QuestArea_BuriedCity_GasStation",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Buried City Grandioso Apartments",
                  "technical": "DA_QuestArea_BuriedCity_GrandiosoApartments",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Buried City Hospital",
                  "technical": "DA_QuestArea_BuriedCity_Hospital",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Buried City Library",
                  "technical": "DA_QuestArea_BuriedCity_Library",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Buried City Marked For Death",
                  "technical": "DA_QuestArea_BuriedCity_MarkedForDeath",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Buried City Market Correction",
                  "technical": "DA_QuestArea_BuriedCity_MarketCorrection",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Buried City Old Town",
                  "technical": "DA_QuestArea_BuriedCity_OldTown",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Buried City Piazza Arbusto Pharmacy",
                  "technical": "DA_QuestArea_BuriedCity_PiazzaArbusto_Pharmacy",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Buried City Piazza Roma",
                  "technical": "DA_QuestArea_BuriedCity_PiazzaRoma",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Buried City Red Tower",
                  "technical": "DA_QuestArea_BuriedCity_RedTower",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Buried City Soaking Up The Sun",
                  "technical": "DA_QuestArea_BuriedCity_SoakingUpTheSun",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI Buried City Abandoned Highway Camp",
                  "technical": "DA_QuestArea_POI_BuriedCity_AbandonedHighwayCamp",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI Buried City Research Building",
                  "technical": "DA_QuestArea_POI_BuriedCity_ResearchBuilding",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Buried City Barricaded Room",
                  "technical": "DA_QuestArea_BuriedCity_BarricadedRoom",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "BC POI Derailed Train",
                  "technical": "DA_QuestArea_BC_POI_DerailedTrain",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "BC POI Market Ruins",
                  "technical": "DA_QuestArea_BC_POI_MarketRuins",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                }
              ]
            },
            {
              "name": "Spaceport",
              "children": [
                {
                  "name": "POI Spaceport",
                  "technical": "DA_QuestArea_POI_Spaceport",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "POI Spaceport Admin Building",
                  "technical": "DA_QuestArea_POI_Spaceport_AdminBuilding",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI Spaceport Admin Building Lockers",
                  "technical": "DA_QuestArea_POI_Spaceport_AdminBuilding_Lockers",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI Spaceport Admin Building Medical Exam Room",
                  "technical": "DA_QuestArea_POI_Spaceport_AdminBuilding_MedicalExamRoom",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI Spaceport Arrival Building",
                  "technical": "DA_QuestArea_POI_Spaceport_ArrivalBuilding",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI Spaceport Colony Field Depot",
                  "technical": "DA_QuestArea_POI_Spaceport_ColonyFieldDepot",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI Spaceport Comm Tower",
                  "technical": "DA_QuestArea_POI_Spaceport_CommTower",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI Spaceport Control Tower",
                  "technical": "DA_QuestArea_POI_Spaceport_ControlTower",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI Spaceport Control Tower Top",
                  "technical": "DA_QuestArea_POI_Spaceport_ControlTower_Top",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI Spaceport Electrical Substation",
                  "technical": "DA_QuestArea_POI_Spaceport_ElectricalSubstation",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI Spaceport Inside Walls",
                  "technical": "DA_QuestArea_POI_Spaceport_InsideWalls",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "POI Spaceport Launch Towers",
                  "technical": "DA_QuestArea_POI_Spaceport_LaunchTowers",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "POI Spaceport Medical Bay",
                  "technical": "DA_QuestArea_POI_Spaceport_MedicalBay",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI Spaceport Tunnels",
                  "technical": "DA_QuestArea_POI_Spaceport_Tunnels",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI Spaceport Water Towers",
                  "technical": "DA_QuestArea_POI_Spaceport_WaterTowers",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Spaceport Departure Building Lobby",
                  "technical": "DA_QuestArea_Spaceport_DepartureBuilding_Lobby",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Spaceport Jiangsu Warehouse",
                  "technical": "DA_QuestArea_Spaceport_JiangsuWarehouse",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Spaceport Outskirts Bunker",
                  "technical": "DA_QuestArea_Spaceport_OutskirtsBunker",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Spaceport Trench Tower D2",
                  "technical": "DA_QuestArea_Spaceport_TrenchTowerD2",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Spaceport Rocket Assembly",
                  "technical": "DA_QuestArea_Spaceport_RocketAssembly",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Gondola Prototype Spaceport",
                  "technical": "DA_QuestArea_GondolaPrototype_Spaceport",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Spaceport Hidden Bunker Flooded Cellar",
                  "technical": "DA_QuestArea_Spaceport_HiddenBunker_FloodedCellar",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Spaceport Hidden Bunker Monitoring Room",
                  "technical": "DA_QuestArea_Spaceport_HiddenBunker_MonitoringRoom",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Spaceport Hidden Bunker Power Room",
                  "technical": "DA_QuestArea_Spaceport_HiddenBunker_PowerRoom",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Spaceport Hidden Bunker Server Hall",
                  "technical": "DA_QuestArea_Spaceport_HiddenBunker_ServerHall",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Spaceport Hidden Bunker Sphere",
                  "technical": "DA_QuestArea_Spaceport_HiddenBunker_Sphere",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Spaceport Trench Towers",
                  "technical": "DA_QuestArea_Spaceport_TrenchTowers",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                }
              ]
            },
            {
              "name": "Blue Gate",
              "children": [
                {
                  "name": "BG Olive Grove",
                  "technical": "DA_QuestArea_BG_OliveGrove",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Blue Gate",
                  "technical": "DA_QuestArea_BlueGate",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Blue Gate The Clean Dream",
                  "technical": "DA_QuestArea_BlueGate_TheCleanDream",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI BG Abandoned Housing Project",
                  "technical": "DA_QuestArea_POI_BG_AbandonedHousingProject",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI BG ARCDeforestation Zone",
                  "technical": "DA_QuestArea_POI_BG_ARCDeforestationZone",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI BG Broken Earth",
                  "technical": "DA_QuestArea_POI_BG_BrokenEarth",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI BG Broken Earth Deforester",
                  "technical": "DA_QuestArea_POI_BG_BrokenEarth_Deforester",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI BG Checkpoint",
                  "technical": "DA_QuestArea_POI_BG_Checkpoint",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI BG Mantikor Site Entrance",
                  "technical": "DA_QuestArea_POI_BG_MantikorSiteEntrance",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "POI BG Modified Wreck",
                  "technical": "DA_QuestArea_POI_BG_ModifiedWreck",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI BG Research Center",
                  "technical": "DA_QuestArea_POI_BG_ResearchCenter",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI BG Traffic Tunnel",
                  "technical": "DA_QuestArea_POI_BG_TrafficTunnel",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "BG Security Wing",
                  "technical": "DA_QuestArea_BG_SecurityWing",
                  "status": "almost",
                  "note": "Raids count the goals of quests here.",
                  "waitingOn": [
                    "quests"
                  ]
                },
                {
                  "name": "BG Security Wing Strong Room",
                  "technical": "DA_QuestArea_BG_SecurityWing_StrongRoom",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Blue Gate Keeping An Eye Out Hideout",
                  "technical": "DA_QuestArea_BlueGate_KeepingAnEyeOut_Hideout",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "BG Back Of Tunnel",
                  "technical": "DA_QuestArea_BG_BackOfTunnel",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "BG Home To Roost Locker Room",
                  "technical": "DA_QuestArea_BG_HomeToRoost_LockerRoom",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Blue Gate Mantikor Office",
                  "technical": "DA_QuestArea_BlueGate_Mantikor_Office",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Blue Gate Pilgrims Peak Antenna",
                  "technical": "DA_QuestArea_BlueGate_PilgrimsPeak_Antenna",
                  "status": "almost",
                  "note": "Raids count the goals of quests here.",
                  "waitingOn": [
                    "quests"
                  ]
                },
                {
                  "name": "Blue Gate Security Wing Control Room",
                  "technical": "DA_QuestArea_BlueGate_SecurityWing_ControlRoom",
                  "status": "almost",
                  "note": "Raids count the goals of quests here.",
                  "waitingOn": [
                    "quests"
                  ]
                },
                {
                  "name": "Gondola Prototype Blue Gate",
                  "technical": "DA_QuestArea_GondolaPrototype_BlueGate",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                }
              ]
            },
            {
              "name": "Riven Tides",
              "children": [
                {
                  "name": "Riven Tides Beaches",
                  "technical": "DA_QuestArea_RivenTides_Beaches",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Riven Tides Hotel",
                  "technical": "DA_QuestArea_RivenTides_Hotel",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Riven Tides POI",
                  "technical": "DA_QuestArea_RivenTides_POI",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "RT POI Safe Harbor Secret Dig Spot",
                  "technical": "DA_QuestArea_RT_POI_SafeHarbor_SecretDigSpot",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "RT POI Wave Breaker Compound",
                  "technical": "DA_QuestArea_RT_POI_Wave_Breaker_Compound",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Gondola Prototype Riven Tides",
                  "technical": "DA_QuestArea_GondolaPrototype_RivenTides",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Riven Tides Young Celestes Antenna",
                  "technical": "DA_QuestArea_RivenTides_YoungCelestes_Antenna",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Riven Tides Young Celestes Practice Area",
                  "technical": "DA_QuestArea_RivenTides_YoungCelestes_PracticeArea",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Riven Tides Young Celestes Raider Camp",
                  "technical": "DA_QuestArea_RivenTides_YoungCelestes_RaiderCamp",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Riven Tides Young Celestes Room",
                  "technical": "DA_QuestArea_RivenTides_YoungCelestes_Room",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                }
              ]
            },
            {
              "name": "Pendola Pass",
              "children": [
                {
                  "name": "Frozen Trails Supermarket Interior",
                  "technical": "DA_QuestArea_FrozenTrails_SupermarketInterior",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Frozen Trails Collector Area 01",
                  "technical": "DA_QuestArea_FrozenTrails_Collector_Area_01",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Frozen Trails Collector Area 02",
                  "technical": "DA_QuestArea_FrozenTrails_Collector_Area_02",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Frozen Trails Collector Area 03 Top",
                  "technical": "DA_QuestArea_FrozenTrails_Collector_Area_03_Top",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Frozen Trails Collector Area 06",
                  "technical": "DA_QuestArea_FrozenTrails_Collector_Area_06",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Frozen Trails Fallen ARCWreckage",
                  "technical": "DA_QuestArea_FrozenTrails_FallenARCWreckage",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Frozen Trails Train Tracks South01",
                  "technical": "DA_QuestArea_FrozenTrails_TrainTracks_South01",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Frozen Trails Fallen Collector",
                  "technical": "DA_QuestArea_FrozenTrails_FallenCollector",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Frozen Trails Industrial East Bank Gas Station",
                  "technical": "DA_QuestArea_FrozenTrails_IndustrialEastBank_GasStation",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Frozen Trails Industrial East Bank Sub Station",
                  "technical": "DA_QuestArea_FrozenTrails_IndustrialEastBank_SubStation",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Frozen Trails Main POI",
                  "technical": "DA_QuestArea_FrozenTrails_MainPOI",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Frozen Trails Northen Tracks",
                  "technical": "DA_QuestArea_FrozenTrails_NorthenTracks",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Frozen Trails Northen Tracks Researcher Lodgings",
                  "technical": "DA_QuestArea_FrozenTrails_NorthenTracks_ResearcherLodgings",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Frozen Trails Observatory",
                  "technical": "DA_QuestArea_FrozenTrails_Observatory",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Frozen Trails Radio Tower",
                  "technical": "DA_QuestArea_FrozenTrails_RadioTower",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Frozen Trails Railyard",
                  "technical": "DA_QuestArea_FrozenTrails_Railyard",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Frozen Trails Railyard Sewers",
                  "technical": "DA_QuestArea_FrozenTrails_Railyard_Sewers",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Frozen Trails Village Central Station",
                  "technical": "DA_QuestArea_FrozenTrails_Village_CentralStation",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Frozen Trails Village Old Town",
                  "technical": "DA_QuestArea_FrozenTrails_Village_OldTown",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Frozen Trails Village Supermarket",
                  "technical": "DA_QuestArea_FrozenTrails_Village_Supermarket",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                }
              ]
            },
            {
              "name": "Stella Montis",
              "children": [
                {
                  "name": "Stella Montis",
                  "technical": "DA_QuestArea_StellaMontis",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Stella Montis Medical Research",
                  "technical": "DA_QuestArea_StellaMontis_MedicalResearch",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "SM Assembly Control Rooms",
                  "technical": "DA_QuestArea_SM_Assembly_ControlRooms",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Stella Montis Security Checkpoint",
                  "technical": "DA_QuestArea_StellaMontis_SecurityCheckpoint",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Stella Montis Security Checkpoint Control Room",
                  "technical": "DA_QuestArea_StellaMontis_SecurityCheckpoint_ControlRoom",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Stella Montis Hidden Bunker Comms",
                  "technical": "DA_QuestArea_StellaMontis_HiddenBunker_Comms",
                  "status": "almost",
                  "note": "Raids count the goals of quests here.",
                  "waitingOn": [
                    "quests"
                  ]
                }
              ]
            },
            {
              "name": "Any map or not resolved",
              "children": [
                {
                  "name": "AWarm Place To Rest Grave",
                  "technical": "DA_QuestArea_AWarmPlaceToRest_Grave",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Bilguns Raider Camp",
                  "technical": "DA_QuestArea_Bilguns_RaiderCamp",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Broken Monument Hallowed Grounds",
                  "technical": "DA_QuestArea_BrokenMonument_HallowedGrounds",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Formicia Outpost",
                  "technical": "DA_QuestArea_FormiciaOutpost",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Harvester",
                  "technical": "DA_QuestArea_Harvester",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Highlighted Loot Area",
                  "technical": "DA_QuestArea_HighlightedLootArea",
                  "status": "working",
                  "note": "Raids count the goals of quests here. Shown in a live run on Blue Gate, not yet on the other maps."
                },
                {
                  "name": "Offer Refuse Caches",
                  "technical": "DA_QuestArea_OfferRefuse_Caches",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI Alcantara",
                  "technical": "DA_QuestArea_POI_Alcantara",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI Practice Range",
                  "technical": "DA_QuestArea_POI_PracticeRange",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Raider Memorial Husk",
                  "technical": "DA_QuestArea_RaiderMemorial_Husk",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Locked Gate Tunnel Interior",
                  "technical": "DA_QuestArea_LockedGate_TunnelInterior",
                  "status": "missing",
                  "note": "No trader quest is about this area. The codex entries, masteries or other quests that use it don't exist yet."
                },
                {
                  "name": "Enelica Buildings",
                  "technical": "DA_QuestArea_EnelicaBuildings",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Researchers Floor",
                  "technical": "DA_QuestArea_ResearchersFloor",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "POI Field Depot Dust On The Wire",
                  "technical": "DA_QuestArea_POI_FieldDepot_DustOnTheWire",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                },
                {
                  "name": "Frigate Volume Any Map",
                  "technical": "DA_QuestArea_FrigateVolume_AnyMap",
                  "status": "present",
                  "note": "Raids count the goals of quests here; not yet shown in a live run."
                }
              ]
            }
          ]
        }
      ]
    },
    {
      "name": "Events",
      "children": [
        {
          "name": "Live events",
          "children": [
            {
              "name": "Winter Event",
              "technical": "DA_Persistence_GenericMedia_LiveEvent_WinterEvent",
              "status": "missing",
              "note": "The server runs no live events yet."
            },
            {
              "name": "Miniature Voyages",
              "technical": "DA_Persistence_GenericMedia_LiveEvent_MiniatureVoyages",
              "status": "missing",
              "note": "The server runs no live events yet."
            },
            {
              "name": "The Tunnels",
              "technical": "DA_Persistence_GenericMedia_LiveEvent_TheTunnels",
              "status": "missing",
              "note": "The server runs no live events yet."
            },
            {
              "name": "Map unlock event",
              "technical": "DA_Persistence_GenericMedia_LiveEvent_MapUnlock",
              "status": "missing",
              "note": "The server runs no live events yet."
            },
            {
              "name": "Live event 3",
              "technical": "DA_Persistence_GenericMedia_LiveEvent_03",
              "status": "missing",
              "note": "The server runs no live events yet."
            },
            {
              "name": "Live event 5",
              "technical": "DA_Persistence_GenericMedia_LiveEvent05",
              "status": "missing",
              "note": "The server runs no live events yet."
            }
          ]
        },
        {
          "name": "Event currencies",
          "children": [
            {
              "name": "Live event currency",
              "technical": "DA_Item_Currency_LiveEventCurrency",
              "status": "missing",
              "note": "Nothing gives or takes it yet: the server runs no events."
            },
            {
              "name": "Live event currency 3",
              "technical": "DA_Item_Currency_LiveEvent03",
              "status": "missing",
              "note": "Nothing gives or takes it yet: the server runs no events."
            },
            {
              "name": "Live event currency 4",
              "technical": "DA_Item_Currency_LiveEvent04",
              "status": "missing",
              "note": "Nothing gives or takes it yet: the server runs no events."
            },
            {
              "name": "Live event currency 5",
              "technical": "DA_Item_Currency_LiveEvent05",
              "status": "missing",
              "note": "Nothing gives or takes it yet: the server runs no events."
            },
            {
              "name": "Live event currency 6",
              "technical": "DA_Item_Currency_LiveEvent06",
              "status": "missing",
              "note": "Nothing gives or takes it yet: the server runs no events."
            },
            {
              "name": "Winter event currency",
              "technical": "DA_Item_Currency_WinterEvent",
              "status": "missing",
              "note": "Nothing gives or takes it yet: the server runs no events."
            }
          ]
        },
        {
          "name": "Promotions",
          "children": [
            {
              "name": "Subway promotion A",
              "technical": "DA_Item_Currency_SubwayPromoA",
              "status": "missing",
              "note": "Nothing gives or takes it yet: the server runs no events."
            },
            {
              "name": "Subway promotion B",
              "technical": "DA_Item_Currency_SubwayPromoB",
              "status": "missing",
              "note": "Nothing gives or takes it yet: the server runs no events."
            },
            {
              "name": "Subway promotion C",
              "technical": "DA_Item_Currency_SubwayPromoC",
              "status": "missing",
              "note": "Nothing gives or takes it yet: the server runs no events."
            }
          ]
        }
      ]
    },
    {
      "name": "Codex",
      "children": [
        {
          "name": "Player stats",
          "children": [
            {
              "name": "Overview",
              "technical": "Codex_PlayerStats_Overview",
              "status": "present",
              "note": "Adds up what raids count from now on; earlier raids are not in it. Not yet shown in a live run."
            },
            {
              "name": "Player stats",
              "technical": "Codex_PlayerStats",
              "status": "present",
              "note": "Damage, kills, heals, revives, consumables, containers and items crafted at stations and in raids. Guesses: damage to raiders is health and shield together, a container counts once a raid when it is opened, and research points don't count as crafted items. Only the crafted items were checked in a live run."
            },
            {
              "name": "Round history",
              "technical": "Codex_RoundHistory",
              "status": "present",
              "note": "The raids of the last 14 days, at most 200. Guess: a raid that a server error ended is not in it. Not yet shown in a live run."
            },
            {
              "name": "Rank",
              "technical": "Codex_Rank",
              "status": "missing",
              "note": "The server ranks nobody yet."
            },
            {
              "name": "Rounds played",
              "technical": "DA_Item_RoundsPlayed",
              "status": "present",
              "note": "The server counts a player's raids and tells the game; not yet checked in the game."
            },
            {
              "name": "Rounds extracted",
              "technical": "DA_Item_RoundsExtracted",
              "status": "working",
              "note": "Merged upstream #765 (in fork/main 6c543ec4): RoundsExtracted tracking and projection for Codex player stats."
            }
          ]
        },
        {
          "name": "Lore",
          "children": [
            {
              "name": "ARC",
              "children": [
                {
                  "name": "Assessor",
                  "technical": "Codex_ARC_Assessor",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Baron",
                  "technical": "Codex_Baron",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Bastion",
                  "technical": "Codex_Bastion",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Comet",
                  "technical": "Codex_ARC_Comet",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Courier",
                  "technical": "Codex_ARC_Courier",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Emperor",
                  "technical": "Codex_ARC_Emperor",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Fireball",
                  "technical": "Codex_ARC_Fireball",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Firefly",
                  "technical": "Codex_ARC_Firefly",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Frigates",
                  "technical": "Codex_ARC_Frigates",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Harvester",
                  "technical": "Codex_ARC_Harvester",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Hornet",
                  "technical": "Codex_ARC_Hornet",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Hydra",
                  "technical": "Codex_ARC_Kebab",
                  "status": "missing",
                  "note": "Its texts unlock from meeting it, and raids don't have it yet. Unlock it with the codex command."
                },
                {
                  "name": "Laser Rocketeer",
                  "technical": "Codex_ARC_LaserRocketeer",
                  "status": "missing",
                  "note": "The codex has no entry of this name. The Vaporizer, which may be it, unlocks from meeting it, and raids don't have it yet."
                },
                {
                  "name": "Leaper",
                  "technical": "Codex_ARC_Leaper",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Matriarch",
                  "technical": "Codex_Matriatch",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Skulker",
                  "technical": "Codex_ARC_Meerkat",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "ARC Turbine",
                  "technical": "Codex_ARC_Monolith",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Pop",
                  "technical": "Codex_ARC_Pop",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Probe",
                  "technical": "Codex_ARC_Probe",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Queen",
                  "technical": "Codex_ARC_Queen",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Reclaimer",
                  "technical": "Codex_ARC_Reclaimer",
                  "status": "missing",
                  "note": "What unlocks it is not known. Unlock it with the codex command."
                },
                {
                  "name": "Rocketeer",
                  "technical": "Codex_ARC_Rocketeer",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Shredder",
                  "technical": "Codex_ARC_Shredder",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Snitch",
                  "technical": "Codex_ARC_Snitch",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Spotter",
                  "technical": "Codex_ARC_Spotter",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Surveyor",
                  "technical": "Codex_ARC_Survevor",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Bully",
                  "technical": "Codex_ARC_Tarragon",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Ticks",
                  "technical": "Codex_ARC_Ticks",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Turret",
                  "technical": "Codex_ARC_Turret",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Wasp",
                  "technical": "Codex_ARC_Wasp",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                }
              ]
            },
            {
              "name": "Topside",
              "children": [
                {
                  "name": "Acerra Spaceport",
                  "technical": "Codex_AcerraSpaceport",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Alcantara Dam",
                  "technical": "Codex_AlcantaraDam",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Bilguuns Hideout",
                  "technical": "Codex_BilguunsHideout",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Blue Gate",
                  "technical": "Codex_BlueGate",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Blue Gate Nomads",
                  "technical": "Codex_Topside_BlueGateNomads",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Buried City",
                  "technical": "Codex_Topside_BuriedCity",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Cielo Sereno Observatory",
                  "technical": "Codex_Topside_CieloSerenoObservatory",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Hotel Panorama Azzurro",
                  "technical": "Codex_Topside_HotelPanoramaAzzurro",
                  "status": "missing",
                  "note": "What unlocks it is not known. Unlock it with the codex command."
                },
                {
                  "name": "Hydroponic Domes",
                  "technical": "Codex_Topside_HydroponicDomes",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Launch Towers",
                  "technical": "Codex_Topside_LaunchTowers",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "MANTIKOR",
                  "technical": "Codex_Topside_MANTIKOR",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Pendola Pass",
                  "technical": "Codex_Topside_PendolaPass",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Riven Tides",
                  "technical": "Codex_Topside_RivenTides",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "The Storm",
                  "technical": "Codex_Topside_TheStorm",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                }
              ]
            },
            {
              "name": "Toledo",
              "children": [
                {
                  "name": "Ballistic Gondolas",
                  "technical": "Codex_Toledo_BallisticGondolas",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Black Markets",
                  "technical": "Codex_Toledo_BlackMarkets",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Cargo Elevators",
                  "technical": "Codex_Toledo_CargoElevators",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Electricity",
                  "technical": "Codex_Toledo_Electricity",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Ferrovia",
                  "technical": "Codex_Toledo_Ferrovia",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Field Depot",
                  "technical": "Codex_Toledo_FieldDepot",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Food Cultivation",
                  "technical": "Codex_Toledo_FoodCultivation",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Murteta",
                  "technical": "Codex_Toledo_Murteta",
                  "status": "missing",
                  "note": "What unlocks it is not known. Unlock it with the codex command."
                },
                {
                  "name": "OTTM",
                  "technical": "Codex_Toledo_OTTM",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Outpost",
                  "technical": "Codex_Toledo_Outpost",
                  "status": "missing",
                  "note": "Unlocks from items of the Outpost, which is not counted yet. Unlock it with the codex command."
                },
                {
                  "name": "Raider Hatches",
                  "technical": "Codex_Toledo_RaiderHatches",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Speranza",
                  "technical": "Codex_Toledo_Speranza",
                  "status": "missing",
                  "note": "What unlocks it is not known. Unlock it with the codex command."
                },
                {
                  "name": "Supply Drops",
                  "technical": "Codex_Toledo_SupplyDrops",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "The Backyard",
                  "technical": "Codex_Toledo_TheBackyard",
                  "status": "missing",
                  "note": "Unlocks from a visit to the Practice Range, which no raid map has. Unlock it with the codex command."
                },
                {
                  "name": "The Raiders",
                  "technical": "Codex_Toledo_TheRaiders",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "The Tubes",
                  "technical": "Codex_Toledo_TheTubes",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Toledo",
                  "technical": "Codex_Toledo_Toledo",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Vaulto",
                  "technical": "Codex_Toledo_Vaulto",
                  "status": "missing",
                  "note": "What unlocks it is not known. Unlock it with the codex command."
                }
              ]
            },
            {
              "name": "History",
              "children": [
                {
                  "name": "Deforester",
                  "technical": "Codex_History_Deforester",
                  "status": "missing",
                  "note": "Unlocks from using something the game files don't place anywhere. Unlock it with the codex command."
                },
                {
                  "name": "MANTIKOR",
                  "technical": "Codex_History_MANTIKOR",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Major Aiva",
                  "technical": "Codex_History_MajorAiva",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Raider Camps",
                  "technical": "Codex_History_RaiderCamps",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Settlers",
                  "technical": "Codex_History_Settlers",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Sunrise",
                  "technical": "Codex_History_Sunrise",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "The Battles Of Victory",
                  "technical": "Codex_History_TheBattlesOfVictory",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "The Collapse",
                  "technical": "Codex_History_TheCollapse",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "The First Wave",
                  "technical": "Codex_History_TheFirstWave",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "The Second Wave",
                  "technical": "Codex_History_TheSecondWave",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                }
              ]
            },
            {
              "name": "People",
              "children": [
                {
                  "name": "Apollo",
                  "technical": "Codex_Apollo",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Celeste",
                  "technical": "Codex_Celeste",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Lance",
                  "technical": "Codex_Lance",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Nomadic Envoys",
                  "technical": "Codex_People_NomadicEnvoys",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Rust Belt Mutiny",
                  "technical": "Codex_People_RustBeltMutiny",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Shani",
                  "technical": "Codex_Shani",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Stella Montis Researchers",
                  "technical": "Codex_People_StellaMontisResearchers",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Tian Wen",
                  "technical": "Codex_TianWen",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                }
              ]
            },
            {
              "name": "Other entries",
              "children": [
                {
                  "name": "Androids",
                  "technical": "Codex_Androids",
                  "status": "missing",
                  "note": "What unlocks it is not known. Unlock it with the codex command."
                },
                {
                  "name": "Exodus",
                  "technical": "Codex_Exodus",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Project Evergreen",
                  "technical": "Codex_ProjectEvergreen",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Security",
                  "technical": "Codex_Security",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "Strange Glyph",
                  "technical": "Codex_StrangeGlyph",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                },
                {
                  "name": "The Tremors",
                  "technical": "Codex_TheTremors",
                  "status": "present",
                  "note": "Unlocks from quests and from what players do in raids, except for texts whose trigger is not known or not in raids yet. Not yet shown in a live run."
                }
              ]
            },
            {
              "name": "Events",
              "children": [
                {
                  "name": "Winter Event",
                  "technical": "Codex_WinterEvent",
                  "status": "missing",
                  "note": "The codex has no entry of this name. The Candleberry Banquet, which may be it, stays locked: what unlocks it is not known."
                }
              ]
            }
          ]
        }
      ]
    },
    {
      "name": "Traders & NPCs",
      "children": [
        {
          "name": "NPC Apollo",
          "technical": "DA_Item_NPC_Apollo",
          "status": "almost",
          "waitingOn": [
            "xp-levels",
            "quests"
          ]
        },
        {
          "name": "NPC Celeste",
          "technical": "DA_Item_NPC_Celeste",
          "status": "almost",
          "waitingOn": [
            "xp-levels",
            "quests"
          ]
        },
        {
          "name": "NPC Juanito",
          "technical": "DA_Item_NPC_Juanito",
          "status": "working",
          "note": "Some rotation offers are left out."
        },
        {
          "name": "NPC Lance",
          "technical": "DA_Item_NPC_Lance",
          "status": "almost",
          "waitingOn": [
            "xp-levels",
            "quests"
          ]
        },
        {
          "name": "NPC Shani",
          "technical": "DA_Item_NPC_Shani",
          "status": "almost",
          "waitingOn": [
            "xp-levels",
            "quests"
          ]
        },
        {
          "name": "NPC Tian Wen",
          "technical": "DA_Item_NPC_TianWen",
          "status": "almost",
          "waitingOn": [
            "xp-levels",
            "quests"
          ]
        }
      ]
    },
    {
      "name": "World objects",
      "children": [
        {
          "name": "Loot containers",
          "children": [
            {
              "name": "Torch Ginger",
              "technical": "DA_LootContainer_TorchGinger",
              "status": "present",
              "note": "Not yet shown in a live run."
            },
            {
              "name": "Apricot",
              "technical": "DA_LootContainer_Apricot",
              "status": "present",
              "note": "A kick makes the fruit fall to the ground, which is not yet shown in a live run. How many trees bear fruit and how much falls are guesses."
            },
            {
              "name": "Lemon Tree",
              "technical": "DA_LootContainer_LemonTree",
              "status": "present",
              "note": "A kick makes the fruit fall to the ground, which is not yet shown in a live run. How many trees bear fruit and how much falls are guesses."
            },
            {
              "name": "Olive",
              "technical": "DA_LootContainer_Olive",
              "status": "present",
              "note": "A kick makes the fruit fall to the ground, which is not yet shown in a live run. How many trees bear fruit and how much falls are guesses."
            },
            {
              "name": "Candle Berries",
              "technical": "DA_LootContainer_CandleBerries",
              "status": "present",
              "note": "The berries go straight into the backpack and disappear from the bush for everyone, which is not yet shown in a live run. How many bushes there are is a guess."
            },
            {
              "name": "Rover 01",
              "technical": "DA_LootContainer_Rover_01",
              "status": "present",
              "note": "Can be searched on Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Rocketparts 01 A Lid",
              "technical": "DA_LootContainer_Rocketparts_01_A_Lid",
              "status": "present",
              "note": "Can be searched on Spaceport and Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Rocketparts 01 B Lid",
              "technical": "DA_LootContainer_Rocketparts_01_B_Lid",
              "status": "present",
              "note": "Can be searched on Spaceport and Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Rocketparts 01 C Lid",
              "technical": "DA_LootContainer_Rocketparts_01_C_Lid",
              "status": "present",
              "note": "Can be searched on Spaceport and Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Rocketparts 02 Lid 01",
              "technical": "DA_LootContainer_Rocketparts_02_Lid_01",
              "status": "present",
              "note": "Can be searched on Spaceport; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Rocketparts 02 Lid 02",
              "technical": "DA_LootContainer_Rocketparts_02_Lid_02",
              "status": "present",
              "note": "Can be searched on Spaceport; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Support Structure Small 01",
              "technical": "DA_LootContainer_SupportStructure_Small_01",
              "status": "present",
              "note": "Can be searched on Blue Gate; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Air Compressor 01 A",
              "technical": "DA_LootContainer_AirCompressor_01_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Analog Display 01 A",
              "technical": "DA_LootContainer_AnalogDisplay_01_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Antenna Set 01 Lid 01 A",
              "technical": "DA_LootContainer_AntennaSet_01_Lid_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Bird Nest A",
              "technical": "DA_LootContainer_BirdNest_A",
              "status": "present",
              "note": "Holds the trinkets the game marks for nests. Drop rates are provisional."
            },
            {
              "name": "Bird Nest B",
              "technical": "DA_LootContainer_BirdNest_B",
              "status": "present",
              "note": "Holds the trinkets the game marks for nests. Drop rates are provisional."
            },
            {
              "name": "Bird Nest C",
              "technical": "DA_LootContainer_BirdNest_C",
              "status": "present",
              "note": "Holds the trinkets the game marks for nests. Drop rates are provisional."
            },
            {
              "name": "Bus 01 Lid 01",
              "technical": "DA_LootContainer_Bus_01_Lid_01",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Bus 01 Lid 02",
              "technical": "DA_LootContainer_Bus_01_Lid_02",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Car 01",
              "technical": "DA_LootContainer_Car_01",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Car 02",
              "technical": "DA_LootContainer_Car_02",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Car 03 A",
              "technical": "DA_LootContainer_Car_03_A",
              "status": "present",
              "note": "Can be searched on Spaceport, Blue Gate, Riven Tides and Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Crate M 01 A",
              "technical": "DA_LootContainer_Crate_M_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Crate Cart 01 A",
              "technical": "DA_LootContainer_CrateCart_01_A",
              "status": "present",
              "note": "Can be searched on Buried City, Riven Tides and Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Data Storage Container 01 A",
              "technical": "DA_LootContainer_DataStorageContainer_01_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Display Time Board 02 A",
              "technical": "DA_LootContainer_DisplayTimeBoard_02_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Enemy Wreck 02 A",
              "technical": "DA_LootContainer_EnemyWreck_02_A",
              "status": "present",
              "note": "The maps have places for it only on the ARC husks, which are searched themselves, so ARES puts none there."
            },
            {
              "name": "Fruit Basket 01",
              "technical": "DA_LootContainer_FruitBasket_01",
              "status": "present",
              "note": "Can be searched on Stella Montis, and on other maps under Lush Blooms and Cold Snap; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Fuel Silo 01",
              "technical": "DA_LootContainer_FuelSilo_01",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Fuse Box 01 A",
              "technical": "DA_LootContainer_FuseBox_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Highway Addon Antenna 01",
              "technical": "DA_LootContainer_HighwayAddon_Antenna_01",
              "status": "present",
              "note": "Can be searched on Buried City; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Power Generator 01 A",
              "technical": "DA_LootContainer_PowerGenerator_01_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Road Barrier 03 Lid 01 A",
              "technical": "DA_LootContainer_RoadBarrier_03_Lid_01_A",
              "status": "present",
              "note": "Can be searched on Blue Gate and Riven Tides; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Road Barrier 03 Lid 02 A",
              "technical": "DA_LootContainer_RoadBarrier_03_Lid_02_A",
              "status": "present",
              "note": "Can be searched on Blue Gate and Riven Tides; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Road Barrier 03 Lid 03 A",
              "technical": "DA_LootContainer_RoadBarrier_03_Lid_03_A",
              "status": "present",
              "note": "Can be searched on Blue Gate; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Road Barrier 03 Lid 04 A",
              "technical": "DA_LootContainer_RoadBarrier_03_Lid_04_A",
              "status": "present",
              "note": "Can be searched on Blue Gate; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Sct Security Camera 01 A",
              "technical": "DA_LootContainer_Sct_SecurityCamera_01_A",
              "status": "present",
              "note": "Can be searched on Blue Gate and Riven Tides; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Solar Panel Hatch 03 A",
              "technical": "DA_LootContainer_SolarPanelHatch_03_A",
              "status": "present",
              "note": "Can be searched on Buried City, Blue Gate, Riven Tides and Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Solar Panel Hatch 03 B",
              "technical": "DA_LootContainer_SolarPanelHatch_03_B",
              "status": "present",
              "note": "Can be searched on Buried City, Blue Gate, Riven Tides and Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Sosbooth 01 A",
              "technical": "DA_LootContainer_Sosbooth_01_A",
              "status": "working",
              "note": "Can be searched on Blue Gate, Riven Tides, Pendola Pass and Stella Montis. Drop rates are provisional."
            },
            {
              "name": "Street Sweeper 01 A",
              "technical": "DA_LootContainer_StreetSweeper_01_A",
              "status": "present",
              "note": "Can be searched on Riven Tides, Pendola Pass and Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Truck Utility 01",
              "technical": "DA_LootContainer_TruckUtility_01",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Vent 03 A",
              "technical": "DA_LootContainer_Vent_03_A",
              "status": "present",
              "note": "Can be searched on Blue Gate, Riven Tides, Pendola Pass and Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Vent Machine Large 01 A",
              "technical": "DA_LootContainer_VentMachineLarge_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Vent Machine Large 02 A",
              "technical": "DA_LootContainer_VentMachineLarge_02_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Cmr Cash Register 01 Lid 01 A",
              "technical": "DA_LootContainer_Cmr_CashRegister_01_Lid_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Cmr Coffee Machine 01 A",
              "technical": "DA_LootContainer_Cmr_CoffeeMachine_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Cmr Cupboard Cafe 01 Drawer 01 A",
              "technical": "DA_LootContainer_Cmr_CupboardCafe_01_Drawer_01_A",
              "status": "present",
              "note": "Can be searched on Buried City, Blue Gate, Riven Tides, Pendola Pass and Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Cmr Cupboard Cafe 01 Drawer 02 A",
              "technical": "DA_LootContainer_Cmr_CupboardCafe_01_Drawer_02_A",
              "status": "missing"
            },
            {
              "name": "Cmr Freezer 01 Lid 01 A",
              "technical": "DA_LootContainer_Cmr_Freezer_01_Lid_01_A",
              "status": "present",
              "note": "Can be searched on Buried City, Blue Gate, Riven Tides, Pendola Pass and Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Cmr Fridge L 01 Lid 01 A",
              "technical": "DA_LootContainer_Cmr_Fridge_L_01_Lid_01_A",
              "status": "present",
              "note": "Can be searched on Buried City, Spaceport, Blue Gate, Riven Tides, Pendola Pass and Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Information Terminal 01 Lid 01 A",
              "technical": "DA_LootContainer_InformationTerminal_01_Lid_01_A",
              "status": "working",
              "note": "Can be searched on Buried City, Spaceport, Blue Gate, Pendola Pass and Stella Montis. Drop rates are provisional."
            },
            {
              "name": "Large Ticket Booth Lid",
              "technical": "DA_LootContainer_LargeTicketBooth_Lid",
              "status": "missing"
            },
            {
              "name": "Phone Booth Lid",
              "technical": "DA_LootContainer_PhoneBoothLid",
              "status": "working",
              "note": "Can be searched on Pendola Pass. Drop rates are provisional."
            },
            {
              "name": "Shrub 03 H",
              "technical": "DA_LootContainer_Shrub_03_H",
              "status": "missing"
            },
            {
              "name": "Cmr Shelf 03 Drawer C",
              "technical": "DA_LootContainer_Cmr_Shelf_03_Drawer_C",
              "status": "present",
              "note": "Can be searched on Buried City, Blue Gate, Riven Tides and Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Stacking Box 01 A",
              "technical": "DA_LootContainer_StackingBox_01_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Stacking Box Lid 01 A",
              "technical": "DA_LootContainer_StackingBox_Lid_01_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Stacking Box Lid 01 B",
              "technical": "DA_LootContainer_StackingBox_Lid_01_B",
              "status": "present",
              "note": "Can be searched on Buried City and Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Stacking Box Lid 01 C",
              "technical": "DA_LootContainer_StackingBox_Lid_01_C",
              "status": "present",
              "note": "Can be searched on Buried City and Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Trash Bin A 01",
              "technical": "DA_LootContainer_TrashBin_A_01",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Vending Machine Door",
              "technical": "DA_LootContainer_VendingMachineDoor",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Cmr Wall Add 01 A Lid 01",
              "technical": "DA_LootContainer_Cmr_WallAdd_01_A_Lid_01",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Cmr Wall Add 01 A Lid 02",
              "technical": "DA_LootContainer_Cmr_WallAdd_01_A_Lid_02",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Cmr Wall Add 03 A Lid 01",
              "technical": "DA_LootContainer_Cmr_WallAdd_03_A_Lid_01",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Coms Console 02 A",
              "technical": "DA_LootContainer_Coms_Console_02_A",
              "status": "present",
              "note": "Can be searched on Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Coms Console 03 A",
              "technical": "DA_LootContainer_Coms_Console_03_A",
              "status": "missing"
            },
            {
              "name": "Coms Servers 01 A",
              "technical": "DA_LootContainer_Coms_Servers_01_A",
              "status": "missing"
            },
            {
              "name": "Coms Servers 02 A",
              "technical": "DA_LootContainer_Coms_Servers_02_A",
              "status": "missing"
            },
            {
              "name": "CUL Museum Crate 01 A",
              "technical": "DA_LootContainer_CUL_MuseumCrate_01_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass and Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "CUL Museum Crate 02 A",
              "technical": "DA_LootContainer_CUL_MuseumCrate_02_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass and Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Fertilizer",
              "technical": "DA_LootContainer_Fertilizer",
              "status": "missing"
            },
            {
              "name": "Moss",
              "technical": "DA_LootContainer_Moss",
              "status": "present",
              "note": "Not yet shown in a live run."
            },
            {
              "name": "Antenaa XL 01 Lid 01 A",
              "technical": "DA_LootContainer_Antenaa_XL_01_Lid_01_A",
              "status": "missing"
            },
            {
              "name": "Antenaa XL 01 Lid 02 A",
              "technical": "DA_LootContainer_Antenaa_XL_01_Lid_02_A",
              "status": "missing"
            },
            {
              "name": "Gvt Bin Trash 01 A",
              "technical": "DA_LootContainer_Gvt_BinTrash_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Gvt Center Bench M 01 A",
              "technical": "DA_LootContainer_Gvt_CenterBench_M_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Gvt Computer 01 A",
              "technical": "DA_LootContainer_Gvt_Computer_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Gvt Computer 03",
              "technical": "DA_LootContainer_Gvt_Computer_03",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Gvt Desk 01",
              "technical": "DA_LootContainer_Gvt_Desk_01",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Floodlight Tower 01 Lid 01 A",
              "technical": "DA_LootContainer_FloodlightTower_01_Lid_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Floodlight Tower 01 Lid 02 A",
              "technical": "DA_LootContainer_FloodlightTower_01_Lid_02_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Generator M 02 Lid 01",
              "technical": "DA_LootContainer_Generator_M_02_Lid_01",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Gvt Generator M 02 A",
              "technical": "DA_LootContainer_Gvt_Generator_M_02_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Gvt Machine M 01 A",
              "technical": "DA_LootContainer_Gvt_Machine_M_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Gvt Machine M 02 A Large Panel",
              "technical": "DA_LootContainer_Gvt_Machine_M_02_A_LargePanel",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Gvt Machine M 02 A Small Panel",
              "technical": "DA_LootContainer_Gvt_Machine_M_02_A_SmallPanel",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Gvt Machine M 04 A Panel Large",
              "technical": "DA_LootContainer_Gvt_Machine_M_04_A_PanelLarge",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Gvt Machine M 04 A Panel Small",
              "technical": "DA_LootContainer_Gvt_Machine_M_04_A_PanelSmall",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Gvt Server 01 x400z250 Door",
              "technical": "DA_LootContainer_Gvt_Server_01_x400z250_Door",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Time Stamp 01 A",
              "technical": "DA_LootContainer_TimeStamp_01_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Time Stamp 03 A",
              "technical": "DA_LootContainer_TimeStamp_03_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Android 01 Lid A",
              "technical": "DA_LootContainer_Android_01_Lid_A",
              "status": "missing"
            },
            {
              "name": "Android 01 Lid B",
              "technical": "DA_LootContainer_Android_01_Lid_B",
              "status": "missing"
            },
            {
              "name": "Arc Payload 01",
              "technical": "DA_LootContainer_ArcPayload_01",
              "status": "missing"
            },
            {
              "name": "Destroyed Robot 01 Torso Lid A",
              "technical": "DA_LootContainer_Destroyed_Robot_01_TorsoLid_A",
              "status": "missing"
            },
            {
              "name": "Wasabi Panel",
              "technical": "DA_LootContainer_WasabiPanel",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Raider Weapon Case 01 Lid A",
              "technical": "DA_LootContainer_Raider_WeaponCase_01_Lid_A",
              "status": "working",
              "note": "The better weapon cases can be searched on every map; ordinary ones are left out by default. Drop rates are provisional."
            },
            {
              "name": "Rsr Cabinet M 01",
              "technical": "DA_LootContainer_Rsr_Cabinet_M_01",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Rsr Cabinet S 01",
              "technical": "DA_LootContainer_Rsr_Cabinet_S_01",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Rsr Cabinet S 02",
              "technical": "DA_LootContainer_Rsr_Cabinet_S_02",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Rsr Cart Shelf M 01 Drawer 01",
              "technical": "DA_LootContainer_Rsr_CartShelf_M_01_Drawer_01",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Rsr Cart Shelf M 01 Drawer 02",
              "technical": "DA_LootContainer_Rsr_CartShelf_M_01_Drawer_02",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Rsr Cart Shelf M 01 Drawer 05",
              "technical": "DA_LootContainer_Rsr_CartShelf_M_01_Drawer_05",
              "status": "missing"
            },
            {
              "name": "Rsr Cart Shelf M 01 Drawer 06",
              "technical": "DA_LootContainer_Rsr_CartShelf_M_01_Drawer_06",
              "status": "missing"
            },
            {
              "name": "Console 03 A",
              "technical": "DA_LootContainer_Console_03_A",
              "status": "working",
              "note": "Can be searched on Pendola Pass and Stella Montis. Drop rates are provisional."
            },
            {
              "name": "Rsr Electrical Cabinet 01 A",
              "technical": "DA_LootContainer_Rsr_ElectricalCabinet_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Fax Machine 01 A",
              "technical": "DA_LootContainer_FaxMachine_01_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Rsr Lockers 01",
              "technical": "DA_LootContainer_Rsr_Lockers_01",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Lockers 02 A",
              "technical": "DA_LootContainer_Lockers_02_A",
              "status": "present",
              "note": "Can be searched on Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Lockers 02 B",
              "technical": "DA_LootContainer_Lockers_02_B",
              "status": "present",
              "note": "Can be searched on Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Lockers 03",
              "technical": "DA_LootContainer_Lockers_03",
              "status": "missing"
            },
            {
              "name": "Rsr Machine M 01 A",
              "technical": "DA_LootContainer_Rsr_Machine_M_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Desk Monitor 01 A",
              "technical": "DA_LootContainer_DeskMonitor_01_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Switch Gear Panel 01 Door Breach A",
              "technical": "DA_LootContainer_SwitchGearPanel_01_DoorBreach_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Switch Gear Panel 01 Extend Lid A",
              "technical": "DA_LootContainer_SwitchGearPanel_01_ExtendLid_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Switch Gear Panel 01 Upper Lid A",
              "technical": "DA_LootContainer_SwitchGearPanel_01_UpperLid_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Trashcan 01",
              "technical": "DA_LootContainer_Trashcan_01",
              "status": "present",
              "note": "Can be searched on Pendola Pass and Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Wrh Wall Add L 01 A Large Panel",
              "technical": "DA_LootContainer_Wrh_WallAdd_L_01_A_LargePanel",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Wrh Wall Add L 01 A Main Panel",
              "technical": "DA_LootContainer_Wrh_WallAdd_L_01_A_MainPanel",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Wrh Wall Add L 01 A Small Panel",
              "technical": "DA_LootContainer_Wrh_WallAdd_L_01_A_SmallPanel",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Rsr Weapons Rack 01 Door Left A",
              "technical": "DA_LootContainer_Rsr_WeaponsRack_01_DoorLeft_A",
              "status": "missing"
            },
            {
              "name": "Rsr Weapons Rack 01 Door Right A",
              "technical": "DA_LootContainer_Rsr_WeaponsRack_01_DoorRight_A",
              "status": "missing"
            },
            {
              "name": "Workbench 01 A",
              "technical": "DA_LootContainer_Workbench_01_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass and Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Workbench 02 A",
              "technical": "DA_LootContainer_Workbench_02_A",
              "status": "present",
              "note": "Can be searched on Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Alpine Wardrobe Door 01",
              "technical": "DA_LootContainer_AlpineWardrobeDoor_01",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Res Closet 01 A Lid 01 A",
              "technical": "DA_LootContainer_Res_Closet_01_A_Lid_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Res Closet 02 Lid 01 A",
              "technical": "DA_LootContainer_Res_Closet_02_Lid_01_A",
              "status": "present",
              "note": "Can be searched on Buried City, Blue Gate, Riven Tides and Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Res Closet 02 Lid 02 A",
              "technical": "DA_LootContainer_Res_Closet_02_Lid_02_A",
              "status": "working",
              "note": "Can be searched on Buried City, Blue Gate, Riven Tides and Pendola Pass. Drop rates are provisional."
            },
            {
              "name": "Console Chest Drawer 01",
              "technical": "DA_LootContainer_ConsoleChestDrawer_01",
              "status": "working",
              "note": "Can be searched on Pendola Pass. Drop rates are provisional."
            },
            {
              "name": "Res Drawer 01 Shelf A",
              "technical": "DA_LootContainer_Res_Drawer_01_Shelf_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Res Drawer Medical 01 A",
              "technical": "DA_LootContainer_Res_DrawerMedical_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Res Dumpster Lid 01",
              "technical": "DA_LootContainer_Res_Dumpster_Lid_01",
              "status": "working",
              "note": "Can be searched on Buried City, Spaceport, Blue Gate, Riven Tides and Pendola Pass. Drop rates are provisional."
            },
            {
              "name": "Res Bench Kitchen 01 175x125 D",
              "technical": "DA_LootContainer_Res_BenchKitchen_01_175x125_D",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Res Bench Kitchen 01 175x125 Lid 01 C",
              "technical": "DA_LootContainer_Res_BenchKitchen_01_175x125_Lid_01_C",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Res Bench Kitchen 01 Lid 01 175x125 C",
              "technical": "DA_LootContainer_Res_BenchKitchen_01_Lid_01_175x125_C",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Res Bench Kitchen 175x125 Lid 01 A",
              "technical": "DA_LootContainer_Res_BenchKitchen_175x125_Lid_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Res Bench Kitchen 175x125 Lid 01 B",
              "technical": "DA_LootContainer_Res_BenchKitchen_175x125_Lid_01_B",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Res Refrigerator 01 Lid 01 A",
              "technical": "DA_LootContainer_Res_Refrigerator_01_Lid_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "SM Res Cupboard Kitchen Lid 01 175x100 A",
              "technical": "DA_LootContainer_SM_Res_CupboardKitchen_Lid_01_175x100_A",
              "status": "missing"
            },
            {
              "name": "SM Res Cupboard Kitchen Lid 01 175x100 B",
              "technical": "DA_LootContainer_SM_Res_CupboardKitchen_Lid_01_175x100_B",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "SM Res Cupboard Kitchen Lid 01 300x100 A",
              "technical": "DA_LootContainer_SM_Res_CupboardKitchen_Lid_01_300x100_A",
              "status": "missing"
            },
            {
              "name": "SM Res Cupboard Kitchen Lid 01 300x100 B",
              "technical": "DA_LootContainer_SM_Res_CupboardKitchen_Lid_01_300x100_B",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Res Suitcase 01 Lid A",
              "technical": "DA_LootContainer_Res_Suitcase_01_Lid_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Res Trash Bin 01 Lid",
              "technical": "DA_LootContainer_Res_TrashBin_01_Lid",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Res Tv Unit 01 A Lid 01",
              "technical": "DA_LootContainer_Res_TvUnit_01_A_Lid_01",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Venetian Drawer 01 A",
              "technical": "DA_LootContainer_VenetianDrawer_01_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Sct Crate 01 A",
              "technical": "DA_LootContainer_Sct_Crate_01_A",
              "status": "working",
              "note": "Can be searched on Blue Gate, Riven Tides, Pendola Pass and Stella Montis. Drop rates are provisional."
            },
            {
              "name": "Sct Locker 01 A",
              "technical": "DA_LootContainer_Sct_Locker_01_A",
              "status": "working",
              "note": "Can be searched on Blue Gate, Riven Tides, Pendola Pass and Stella Montis. Drop rates are provisional."
            },
            {
              "name": "Sct Locker Medical 01 A",
              "technical": "DA_LootContainer_Sct_LockerMedical_01_A",
              "status": "present",
              "note": "Can be searched on Blue Gate, Riven Tides, Pendola Pass and Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Truck Scanner 01 Lid A",
              "technical": "DA_LootContainer_TruckScanner_01_Lid_A",
              "status": "present",
              "note": "Can be searched on Blue Gate and Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Truck Scanner 01 Lid B",
              "technical": "DA_LootContainer_TruckScanner_01_Lid_B",
              "status": "present",
              "note": "Can be searched on Blue Gate and Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Seed Box 01 A",
              "technical": "DA_LootContainer_SeedBox_01_A",
              "status": "present",
              "note": "Can be searched on Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Seed Console 01 A",
              "technical": "DA_LootContainer_SeedConsole_01_A",
              "status": "present",
              "note": "Can be searched on Stella Montis; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Exodus Train Signals Addon Lid 02 A",
              "technical": "DA_LootContainer_ExodusTrain_Signals_Addon_Lid_02_A",
              "status": "present",
              "note": "Can be searched on Pendola Pass; not yet shown in a live run. Drop rates are provisional."
            },
            {
              "name": "Wrh Computer 01 A",
              "technical": "DA_LootContainer_Wrh_Computer_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Wrh Container L 02 B",
              "technical": "DA_LootContainer_Wrh_Container_L_02_B",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Wrh Desk Drawer Large",
              "technical": "DA_LootContainer_Wrh_Desk_DrawerLarge",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Wrh Desk Drawer Small",
              "technical": "DA_LootContainer_Wrh_Desk_DrawerSmall",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Wrh Drawers 01 A",
              "technical": "DA_LootContainer_Wrh_Drawers_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Wrh Machine M 02 Door Left",
              "technical": "DA_LootContainer_Wrh_Machine_M_02_DoorLeft",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Wrh Machine M 02 Door Right",
              "technical": "DA_LootContainer_Wrh_Machine_M_02_DoorRight",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Wrh Trailer Compressor M 01 A",
              "technical": "DA_LootContainer_Wrh_TrailerCompressor_M_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Wrh Trolley Tools 01 A",
              "technical": "DA_LootContainer_Wrh_TrolleyTools_01_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Wrh Wall Add M 02 A",
              "technical": "DA_LootContainer_Wrh_WallAdd_M_02_A",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Wrh Wall Add S 01 A Panel Large",
              "technical": "DA_LootContainer_Wrh_WallAdd_S_01_A_PanelLarge",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Wrh Wall Add S 01 A Panel Small",
              "technical": "DA_LootContainer_Wrh_WallAdd_S_01_A_PanelSmall",
              "status": "working",
              "note": "Drop rates are provisional."
            },
            {
              "name": "Moss Rock",
              "technical": "DA_LootContainer_Moss_Rock",
              "status": "present",
              "note": "Not yet shown in a live run."
            },
            {
              "name": "Agave",
              "technical": "DA_LootContainer_Agave",
              "status": "present",
              "note": "Not yet shown in a live run."
            },
            {
              "name": "Resin",
              "technical": "DA_LootContainer_Resin",
              "status": "present",
              "note": "Not yet shown in a live run."
            },
            {
              "name": "Mushroom Cluster 01 A",
              "technical": "DA_LootContainer_MushroomCluster_01_A",
              "status": "present",
              "note": "Not yet shown in a live run."
            },
            {
              "name": "Volcanic Rock Temp",
              "technical": "DA_LootContainer_VolcanicRock_Temp",
              "status": "missing"
            },
            {
              "name": "Snow piles",
              "technical": "BP_SalvageContainer_Snowpile",
              "status": "present",
              "note": "Can be searched in Cold Snap and Snowblind raids, and a few in every raid on Pendola Pass. They fill up again a few seconds after they were emptied. What they hold is a guess; not yet shown in a live run."
            },
            {
              "name": "ARC husks",
              "technical": "BP_ARCHusk_Medium_WA",
              "status": "working",
              "note": "Dead Rocketeers and Wasps lie on every map, at other places in every raid and as many as the map condition says (only Wasps on Stella Montis). Some always lie at the same place: a Baron's head on the Dam, Spaceport and Blue Gate, a few Wasps on the Dam and Spaceport, many of both on Pendola Pass, and piles in ARC Frigate raids. Raiders pry one open and search it, a Baron after its breach; that is shown live on the Rocketeers. What they hold is a guess. The husks don't harm or call ARCs on whoever opens them, as some do in the game, and where a husk that shocks whoever comes close would lie there is nothing yet."
            },
            {
              "name": "Crashed ARC Couriers",
              "technical": "BP_ARC_CargoShip",
              "status": "present",
              "note": "Wrecks under a plume of smoke on every map but Stella Montis, as many as the map condition says. Raiders breach the hatch, then anyone can search the wreck. What it holds is a guess, Spotter Relays among it. Not yet shown in a live run."
            },
            {
              "name": "Crashed ARC Probes",
              "technical": "BP_ProbeCrashed_02",
              "status": "present",
              "note": "Wrecks under a plume of smoke on every map but Stella Montis and Pendola Pass, as many as the map condition says. Raiders breach the hatch, then anyone can search the wreck. A breach is loud, and a third of them call a Hornet and a Wasp. What it holds, how far ARCs hear it and how they come are guesses. Not yet shown in a live run."
            },
            {
              "name": "Landed ARC Probes",
              "technical": "BP_Probe_01_B",
              "status": "present",
              "note": "Come down during most raids on every map but Stella Montis and Pendola Pass, and take off again when nobody breaches them. Raiders breach the hatch, then anyone can search the three sides. A breach is loud and may call ARCs. What they hold is a guess. One that lands hurts nobody yet. Not yet shown in a live run."
            },
            {
              "name": "ARC Frigate containers",
              "technical": "BP_LootContainer_Frigate_Dynamic",
              "status": "present",
              "note": "The 65 containers aboard the Frigate can be searched once it has come down. What they hold is a guess. Not yet shown in a live run."
            },
            {
              "name": "Buried loot",
              "technical": "BP_BuriedDetectableItemBase",
              "status": "present",
              "note": "Ammo boxes, medical bags, weapon cases, suitcases and single items under the ground of every map but Stella Montis. Raiders find them with a metal detector and dig them up; some bring up a Tick or a mine that goes off under who steps off it. What a suitcase holds is a guess, and the places with the key of the Storm Huts give nothing yet. Not yet shown in a live run.",
              "waitingOn": [
                "gadgets"
              ]
            },
            {
              "name": "Weapon racks",
              "technical": "BP_SocketContainer_Rsr_WeaponsRack_01_Dynamic",
              "status": "present",
              "note": "Stand on every map, and only raiders with the skill that opens security lockers can search them. Not yet shown in a live run."
            },
            {
              "name": "Raider medical bags",
              "technical": "BP_SocketContainer_Raider_MedicalBag_01_Lid_A__Dynamic",
              "status": "present",
              "note": "The server can place them, but the default loot settings leave them out. Not yet shown in a live run."
            },
            {
              "name": "Raider grenade crates",
              "technical": "BP_SocketContainer_Raider_GrenadeContainer_01_Lid_A_Dynamic",
              "status": "present",
              "note": "The server can place them, but the default loot settings leave them out. Not yet shown in a live run."
            },
            {
              "name": "Raider backpacks",
              "technical": "BP_SocketContainer_Raider_Backpack_Dynamic",
              "status": "present",
              "note": "The server can place them, but the default loot settings leave them out. Not yet shown in a live run."
            },
            {
              "name": "Raider ammo boxes",
              "technical": "BP_SocketContainer_Raider_AmmoBox_01_Lid_A_Dynamic",
              "status": "working",
              "note": "Upstream PR #119: Raider ammo boxes and android lids."
            }
          ]
        },
        {
          "name": "Doors & ladders",
          "children": [
            {
              "name": "Regular doors",
              "technical": "BreachableDoorActor",
              "status": "working",
              "note": "Merged PR #96 (6fdc16b7): guards PlayerDoors.Service against absent data-layer doors using DoorStates.Present."
            },
            {
              "name": "ARC Frigate doors",
              "technical": "BP_InteractiveDoor_Frigate_01",
              "status": "present",
              "note": "Seven of the eleven open by themselves for raiders in front of them once the Frigate has come down. That they do so without power is inferred. The other four do so too once raiders destroyed the four weak points of each. The gate to the cargo hold opens for good once all six power cores are out. Not yet shown in a live run."
            },
            {
              "name": "ARC Frigate weak points",
              "technical": "BP_FrigateWeakPoint, BP_FrigatePanel_Breakable",
              "status": "present",
              "note": "Raiders destroy 22 of the 32 weak points aboard the Frigate with shots, blows and explosions, and ARCs with their shots: sixteen on the four sealed doors, and one on each of six panels, which then open for good. That a panel opens by its weak point is inferred from how the two are wired. That a panel is out of the way from halfway on, as doors are, and that fire does not hurt a weak point are guesses. Two more stay hidden with their panels shut, because the bridges to the sides don't move yet, and the eight on the fans can't be destroyed yet. Not yet shown in a live run."
            },
            {
              "name": "Placed ladders",
              "technical": "ClimbableLadder",
              "status": "done"
            }
          ]
        }
      ]
    },
    {
      "name": "Appearance",
      "children": [
        {
          "name": "Skins & accessories",
          "children": [
            {
              "name": "Backpack Attachment Antenna",
              "technical": "DA_OI_BackpackAttachment_Antenna",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Aviator Mask 01 A",
              "technical": "DA_OI_BackpackAttachment_AviatorMask_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Bird House 01 A",
              "technical": "DA_OI_BackpackAttachment_BirdHouse_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Blanket Roll",
              "technical": "DA_OI_BackpackAttachment_BlanketRoll",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Boxing Gloves 01 A",
              "technical": "DA_OI_BackpackAttachment_BoxingGloves_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Briefcase 01 A",
              "technical": "DA_OI_BackpackAttachment_Briefcase_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Bucket 01 A",
              "technical": "DA_OI_BackpackAttachment_Bucket_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Can Six Pack 01 A",
              "technical": "DA_OI_BackpackAttachment_CanSixPack_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Canteen 01 A",
              "technical": "DA_OI_BackpackAttachment_Canteen_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Carbide Lamp 01 A",
              "technical": "DA_OI_BackpackAttachment_CarbideLamp_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Cauldron 01 A",
              "technical": "DA_OI_BackpackAttachment_Cauldron_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Ceramic Vase 01 A",
              "technical": "DA_OI_BackpackAttachment_CeramicVase_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Circular Saw 01 A",
              "technical": "DA_OI_BackpackAttachment_CircularSaw_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Diving Fins",
              "technical": "DA_OI_BackpackAttachment_DivingFins",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Drum",
              "technical": "DA_OI_BackpackAttachment_Drum",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Fax Machine 01 A",
              "technical": "DA_OI_BackpackAttachment_FaxMachine_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Fax Machine Dark 01 A",
              "technical": "DA_OI_BackpackAttachment_FaxMachineDark_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Field Kitchen 01 A",
              "technical": "DA_OI_BackpackAttachment_FieldKitchen_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment First Aid Kit",
              "technical": "DA_OI_BackpackAttachment_FirstAidKit",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Fish Trap 01 A",
              "technical": "DA_OI_BackpackAttachment_FishTrap_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Flight Recorder 01 A",
              "technical": "DA_OI_BackpackAttachment_FlightRecorder_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Football 01 A",
              "technical": "DA_OI_BackpackAttachment_Football_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Fuel Canister 01 A",
              "technical": "DA_OI_BackpackAttachment_FuelCanister_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Game Console 01 A",
              "technical": "DA_OI_BackpackAttachment_GameConsole_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Gas Canister 01 A",
              "technical": "DA_OI_BackpackAttachment_GasCanister_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Gas Canister 02 A",
              "technical": "DA_OI_BackpackAttachment_GasCanister_02_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Gasoline Can 01 A",
              "technical": "DA_OI_BackpackAttachment_GasolineCan_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Gauge Box 01 A",
              "technical": "DA_OI_BackpackAttachment_GaugeBox_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Globe 01 A",
              "technical": "DA_OI_BackpackAttachment_Globe_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Grain Sack 01 A",
              "technical": "DA_OI_BackpackAttachment_GrainSack_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Hookah",
              "technical": "DA_OI_BackpackAttachment_Hookah",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Hose Bundle",
              "technical": "DA_OI_BackpackAttachment_HoseBundle",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Hydraulic Pump 01 A",
              "technical": "DA_OI_BackpackAttachment_HydraulicPump_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Infrared Transmitter 01 A",
              "technical": "DA_OI_BackpackAttachment_InfraredTransmitter_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Keyboard 01 A",
              "technical": "DA_OI_BackpackAttachment_Keyboard_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Lithium Pack 01 A",
              "technical": "DA_OI_BackpackAttachment_LithiumPack_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Mailbox 01 A",
              "technical": "DA_OI_BackpackAttachment_Mailbox_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Maps 01 A",
              "technical": "DA_OI_BackpackAttachment_Maps_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Mine",
              "technical": "DA_OI_BackpackAttachment_Mine",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Nomad Jug 01 A",
              "technical": "DA_OI_BackpackAttachment_NomadJug_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment None",
              "technical": "DA_OI_BackpackAttachment_None",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Oxygen Respirator 01 A",
              "technical": "DA_OI_BackpackAttachment_OxygenRespirator_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Panettone 01 A",
              "technical": "DA_OI_BackpackAttachment_Panettone_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Picnic Basket 01 A",
              "technical": "DA_OI_BackpackAttachment_PicnicBasket_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Pocket Extinguisher 01 A",
              "technical": "DA_OI_BackpackAttachment_PocketExtinguisher_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Radiopack 01 A",
              "technical": "DA_OI_BackpackAttachment_Radiopack_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Radiopack 02 A",
              "technical": "DA_OI_BackpackAttachment_Radiopack_02_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Record Player 01",
              "technical": "DA_OI_BackpackAttachment_RecordPlayer_01",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Renegade Censer 01 A",
              "technical": "DA_OI_BackpackAttachment_RenegadeCenser_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Rocket Ship",
              "technical": "DA_OI_BackpackAttachment_RocketShip",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Sample Box 01 A",
              "technical": "DA_OI_BackpackAttachment_SampleBox_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Scrolls 01 A",
              "technical": "DA_OI_BackpackAttachment_Scrolls_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Ship Bell 01 A",
              "technical": "DA_OI_BackpackAttachment_ShipBell_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Shoes 01 A",
              "technical": "DA_OI_BackpackAttachment_Shoes_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Snow Rescue Kit",
              "technical": "DA_OI_BackpackAttachment_SnowRescueKit",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Spacecraft Module 01 A",
              "technical": "DA_OI_BackpackAttachment_SpacecraftModule_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Spinning Top 01 A",
              "technical": "DA_OI_BackpackAttachment_Spinning_Top_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Tick Trophy 01 A",
              "technical": "DA_OI_BackpackAttachment_TickTrophy_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Tool Bag 01 A",
              "technical": "DA_OI_BackpackAttachment_ToolBag_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Train Whistle 01 A",
              "technical": "DA_OI_BackpackAttachment_TrainWhistle_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Waterskin 01 A",
              "technical": "DA_OI_BackpackAttachment_Waterskin_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Weapons Case",
              "technical": "DA_OI_BackpackAttachment_WeaponsCase",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Attachment Wicker Basket 01 A",
              "technical": "DA_OI_BackpackAttachment_WickerBasket_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Anchor 01 A",
              "technical": "DA_OI_BackpackCharm_Anchor_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Anemometer 01",
              "technical": "DA_OI_BackpackCharm_Anemometer_01",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Antler Talisman 01 A",
              "technical": "DA_OI_BackpackCharm_AntlerTalisman_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Banana 01 A",
              "technical": "DA_OI_BackpackCharm_Banana_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Baseball 01",
              "technical": "DA_OI_BackpackCharm_Baseball_01",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Binoculars 01 A",
              "technical": "DA_OI_BackpackCharm_Binoculars_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Bobble Head 01 A",
              "technical": "DA_OI_BackpackCharm_BobbleHead_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Bolt Buddies 01",
              "technical": "DA_OI_BackpackCharm_BoltBuddies_01",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Bone Saw 01",
              "technical": "DA_OI_BackpackCharm_BoneSaw_01",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Brass Tap 01",
              "technical": "DA_OI_BackpackCharm_BrassTap_01",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Burger Plushie 01 A",
              "technical": "DA_OI_BackpackCharm_BurgerPlushie_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Cactus Pot 01 A",
              "technical": "DA_OI_BackpackCharm_CactusPot_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Canned Tomatoes 01 A",
              "technical": "DA_OI_BackpackCharm_CannedTomatoes_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Car Freshner 01 A",
              "technical": "DA_OI_BackpackCharm_CarFreshner_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Casette Player 01 A",
              "technical": "DA_OI_BackpackCharm_CasettePlayer_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Cassette 01 A",
              "technical": "DA_OI_BackpackCharm_Cassette_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Chattering Teeth",
              "technical": "DA_OI_BackpackCharm_ChatteringTeeth",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Christmas Horn 01 A",
              "technical": "DA_OI_BackpackCharm_ChristmasHorn_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Coffee Pot 01 A",
              "technical": "DA_OI_BackpackCharm_CoffeePot_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Computer Mouse 01 A",
              "technical": "DA_OI_BackpackCharm_ComputerMouse_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Computer Mouse Dark 01 A",
              "technical": "DA_OI_BackpackCharm_ComputerMouseDark_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Conch Shell 01 A",
              "technical": "DA_OI_BackpackCharm_ConchShell_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Cow Bell 01 A",
              "technical": "DA_OI_BackpackCharm_CowBell_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Deer Skull 01 A",
              "technical": "DA_OI_BackpackCharm_DeerSkull_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Depth Gauge",
              "technical": "DA_OI_BackpackCharm_DepthGauge",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Diving Goggles",
              "technical": "DA_OI_BackpackCharm_DivingGoggles",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Enamel 01 A",
              "technical": "DA_OI_BackpackCharm_Enamel_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Field Glass 01 A",
              "technical": "DA_OI_BackpackCharm_FieldGlass_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Film Reel 01 A",
              "technical": "DA_OI_BackpackCharm_FilmReel_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Fish 01 A",
              "technical": "DA_OI_BackpackCharm_Fish_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Floater 01 A",
              "technical": "DA_OI_BackpackCharm_Floater_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Floppy Disk 01 A",
              "technical": "DA_OI_BackpackCharm_FloppyDisk_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Gear Bracelet 01 A",
              "technical": "DA_OI_BackpackCharm_GearBracelet_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Glowstick Bundle 01 A",
              "technical": "DA_OI_BackpackCharm_GlowstickBundle_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Gourd 01 A",
              "technical": "DA_OI_BackpackCharm_Gourd_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Handheld Lamp 01",
              "technical": "DA_OI_BackpackCharm_HandheldLamp_01",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Harmonica 01 A",
              "technical": "DA_OI_BackpackCharm_Harmonica_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Hatchlingchick",
              "technical": "DA_OI_BackpackCharm_Hatchlingchick",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Highway Torch",
              "technical": "DA_OI_BackpackCharm_HighwayTorch",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Horse 01",
              "technical": "DA_OI_BackpackCharm_Horse_01",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Hot Air Balloon 01 A",
              "technical": "DA_OI_BackpackCharm_HotAirBalloon_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Ice Screws Bundle 01 A",
              "technical": "DA_OI_BackpackCharm_IceScrewsBundle_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Joystick 01 A",
              "technical": "DA_OI_BackpackCharm_Joystick_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Kill Counter 01 A",
              "technical": "DA_OI_BackpackCharm_KillCounter_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Lance Key Chain 01 A",
              "technical": "DA_OI_BackpackCharm_LanceKeyChain_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Lemons 01 A",
              "technical": "DA_OI_BackpackCharm_Lemons_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Lizzie 01 A",
              "technical": "DA_OI_BackpackCharm_Lizzie_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Medal 01 A",
              "technical": "DA_OI_BackpackCharm_Medal_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Medal 02 A",
              "technical": "DA_OI_BackpackCharm_Medal_02_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Mini Remote 01 A",
              "technical": "DA_OI_BackpackCharm_MiniRemote_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Moon Lander 01 A",
              "technical": "DA_OI_BackpackCharm_MoonLander_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm None",
              "technical": "DA_OI_BackpackCharm_None",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Origami 01 A",
              "technical": "DA_OI_BackpackCharm_Origami_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Pager 01 A",
              "technical": "DA_OI_BackpackCharm_Pager_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Pink Rabbits Foot",
              "technical": "DA_OI_BackpackCharm_PinkRabbitsFoot",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Pocket Radar",
              "technical": "DA_OI_BackpackCharm_PocketRadar",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Polaroid Camera 01 A",
              "technical": "DA_OI_BackpackCharm_PolaroidCamera_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Portable Jammer 01 A",
              "technical": "DA_OI_BackpackCharm_PortableJammer_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Pressure Gauge 01 A",
              "technical": "DA_OI_BackpackCharm_PressureGauge_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Rabbit Foot",
              "technical": "DA_OI_BackpackCharm_RabbitFoot",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Radio 01 A",
              "technical": "DA_OI_BackpackCharm_Radio_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Remove Before Flight 01 A",
              "technical": "DA_OI_BackpackCharm_RemoveBeforeFlight_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Rubber Duck 01 A",
              "technical": "DA_OI_BackpackCharm_RubberDuck_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Rubber Duck 02 A",
              "technical": "DA_OI_BackpackCharm_RubberDuck_02_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Sample Tube 01 A",
              "technical": "DA_OI_BackpackCharm_SampleTube_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Sextant 01 A",
              "technical": "DA_OI_BackpackCharm_Sextant_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Shears 01 A",
              "technical": "DA_OI_BackpackCharm_Shears_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Sheriff Badge 01 A",
              "technical": "DA_OI_BackpackCharm_SheriffBadge_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Shuttle Key Chain 01 A",
              "technical": "DA_OI_BackpackCharm_ShuttleKeyChain_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Snow Globe 01 A",
              "technical": "DA_OI_BackpackCharm_SnowGlobe_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Soccer Finals Ticket 01 A",
              "technical": "DA_OI_BackpackCharm_SoccerFinalsTicket_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Soda Can 01 A",
              "technical": "DA_OI_BackpackCharm_SodaCan_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Space Blaster",
              "technical": "DA_OI_BackpackCharm_SpaceBlaster",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Spotting Scope 01 A",
              "technical": "DA_OI_BackpackCharm_SpottingScope_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Stapler 01 A",
              "technical": "DA_OI_BackpackCharm_Stapler_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Sundial",
              "technical": "DA_OI_BackpackCharm_Sundial",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Toy Plane 01 A",
              "technical": "DA_OI_BackpackCharm_ToyPlane_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Toy Robot 01 A",
              "technical": "DA_OI_BackpackCharm_ToyRobot_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Traffic Band 01 A",
              "technical": "DA_OI_BackpackCharm_TrafficBand_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Twig Trinket 01 A",
              "technical": "DA_OI_BackpackCharm_TwigTrinket_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Vintage Mic 01 A",
              "technical": "DA_OI_BackpackCharm_VintageMic_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Vintage Toy Car 01 A",
              "technical": "DA_OI_BackpackCharm_VintageToyCar_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Water Bottle 01 A",
              "technical": "DA_OI_BackpackCharm_WaterBottle_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Whistle Bundle 01 A",
              "technical": "DA_OI_BackpackCharm_WhistleBundle_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Wine Bottle 01 A",
              "technical": "DA_OI_BackpackCharm_WineBottle_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Charm Wire Spool 01 A",
              "technical": "DA_OI_BackpackCharm_WireSpool_01_A",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Apocalypse Bag",
              "technical": "DA_OI_BackpackContainer_ApocalypseBag",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Arc Pack",
              "technical": "DA_OI_BackpackContainer_ArcPack",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Barrel",
              "technical": "DA_OI_BackpackContainer_Barrel",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Basket Backpack",
              "technical": "DA_OI_BackpackContainer_BasketBackpack",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Boiler",
              "technical": "DA_OI_BackpackContainer_Boiler",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Cartographer",
              "technical": "DA_OI_BackpackContainer_Cartographer",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Duffelbag",
              "technical": "DA_OI_BackpackContainer_Duffelbag",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Fieldphone",
              "technical": "DA_OI_BackpackContainer_Fieldphone",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Hardcase",
              "technical": "DA_OI_BackpackContainer_Hardcase",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Hiking Bag",
              "technical": "DA_OI_BackpackContainer_HikingBag",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Iron Stove",
              "technical": "DA_OI_BackpackContainer_IronStove",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Luggage",
              "technical": "DA_OI_BackpackContainer_Luggage",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Occult",
              "technical": "DA_OI_BackpackContainer_Occult",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Oxygen Tank",
              "technical": "DA_OI_BackpackContainer_OxygenTank",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Portmanteau",
              "technical": "DA_OI_BackpackContainer_Portmanteau",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Rollupbackpack",
              "technical": "DA_OI_BackpackContainer_Rollupbackpack",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Scout",
              "technical": "DA_OI_BackpackContainer_Scout",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Seasack",
              "technical": "DA_OI_BackpackContainer_Seasack",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Souls Offering Bag",
              "technical": "DA_OI_BackpackContainer_SoulsOfferingBag",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Standard",
              "technical": "DA_OI_BackpackContainer_Standard",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Survival",
              "technical": "DA_OI_BackpackContainer_Survival",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Tactical Bag",
              "technical": "DA_OI_BackpackContainer_TacticalBag",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Tech Bag",
              "technical": "DA_OI_BackpackContainer_TechBag",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Tennis Bag",
              "technical": "DA_OI_BackpackContainer_TennisBag",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Toolbox",
              "technical": "DA_OI_BackpackContainer_Toolbox",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Trash Pile Bag",
              "technical": "DA_OI_BackpackContainer_TrashPileBag",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Treasure Chest",
              "technical": "DA_OI_BackpackContainer_TreasureChest",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Treasure Hunter Backpack",
              "technical": "DA_OI_BackpackContainer_TreasureHunterBackpack",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Trunk",
              "technical": "DA_OI_BackpackContainer_Trunk",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Tvoltpack",
              "technical": "DA_OI_BackpackContainer_Tvoltpack",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Urn",
              "technical": "DA_OI_BackpackContainer_Urn",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Utility",
              "technical": "DA_OI_BackpackContainer_Utility",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Vessel",
              "technical": "DA_OI_BackpackContainer_Vessel",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Container Water Tank",
              "technical": "DA_OI_BackpackContainer_WaterTank",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Backpack Frame Standard",
              "technical": "DA_OI_BackpackFrame_Standard",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Body Body A",
              "technical": "DA_OI_Body_BodyA",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Body Body B",
              "technical": "DA_OI_Body_BodyB",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 01 Pio",
              "technical": "DA_OI_Face_Face_01_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 02 Pio",
              "technical": "DA_OI_Face_Face_02_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 03 Pio",
              "technical": "DA_OI_Face_Face_03_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 04 Pio",
              "technical": "DA_OI_Face_Face_04_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 05 Pio",
              "technical": "DA_OI_Face_Face_05_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 06 Pio",
              "technical": "DA_OI_Face_Face_06_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 07 Pio",
              "technical": "DA_OI_Face_Face_07_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 08 Pio",
              "technical": "DA_OI_Face_Face_08_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 09 Pio",
              "technical": "DA_OI_Face_Face_09_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 10 Pio",
              "technical": "DA_OI_Face_Face_10_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 11 Pio",
              "technical": "DA_OI_Face_Face_11_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 12 Pio",
              "technical": "DA_OI_Face_Face_12_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 13 Pio",
              "technical": "DA_OI_Face_Face_13_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 14 Pio",
              "technical": "DA_OI_Face_Face_14_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 15 Pio",
              "technical": "DA_OI_Face_Face_15_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 18 Pio",
              "technical": "DA_OI_Face_Face_18_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 19 Pio",
              "technical": "DA_OI_Face_Face_19_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Face 20 Pio",
              "technical": "DA_OI_Face_Face_20_Pio",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Acne Scar",
              "technical": "DA_OI_FaceStyle_AcneScar",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Bandaid Cheek",
              "technical": "DA_OI_FaceStyle_BandaidCheek",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Bandaid Nose",
              "technical": "DA_OI_FaceStyle_BandaidNose",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Black Eye",
              "technical": "DA_OI_FaceStyle_BlackEye",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Bruised",
              "technical": "DA_OI_FaceStyle_Bruised",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Burn Scar",
              "technical": "DA_OI_FaceStyle_BurnScar",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Dirt Full",
              "technical": "DA_OI_FaceStyle_DirtFull",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Dirt Spray",
              "technical": "DA_OI_FaceStyle_DirtSpray",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Eye Band",
              "technical": "DA_OI_FaceStyle_EyeBand",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Eyebrow Bandaid",
              "technical": "DA_OI_FaceStyle_EyebrowBandaid",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Eyeliner",
              "technical": "DA_OI_FaceStyle_Eyeliner",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Eye Scar",
              "technical": "DA_OI_FaceStyle_EyeScar",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Eye Stripe",
              "technical": "DA_OI_FaceStyle_EyeStripe",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Eye Stripe Blue",
              "technical": "DA_OI_FaceStyle_EyeStripeBlue",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Eye Stripe Green",
              "technical": "DA_OI_FaceStyle_EyeStripeGreen",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Freckles",
              "technical": "DA_OI_FaceStyle_Freckles",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Gel Patches",
              "technical": "DA_OI_FaceStyle_GelPatches",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Henna Tattoo",
              "technical": "DA_OI_FaceStyle_HennaTattoo",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Henna Tattoo Red",
              "technical": "DA_OI_FaceStyle_HennaTattooRed",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Kabuki Face",
              "technical": "DA_OI_FaceStyle_KabukiFace",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Lip Scar",
              "technical": "DA_OI_FaceStyle_LipScar",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Makeup Glam Purple",
              "technical": "DA_OI_FaceStyle_MakeupGlamPurple",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Military Paint",
              "technical": "DA_OI_FaceStyle_MilitaryPaint",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Military Paint White",
              "technical": "DA_OI_FaceStyle_MilitaryPaintWhite",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Neutral Makeup",
              "technical": "DA_OI_FaceStyle_NeutralMakeup",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style None",
              "technical": "DA_OI_FaceStyle_None",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Nose Stripe",
              "technical": "DA_OI_FaceStyle_NoseStripe",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Oil Splatter",
              "technical": "DA_OI_FaceStyle_OilSplatter",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Painted Mask",
              "technical": "DA_OI_FaceStyle_PaintedMask",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Painted Mask Black",
              "technical": "DA_OI_FaceStyle_PaintedMaskBlack",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Shark Bite",
              "technical": "DA_OI_FaceStyle_SharkBite",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Skull Paint",
              "technical": "DA_OI_FaceStyle_SkullPaint",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Smokey Eye",
              "technical": "DA_OI_FaceStyle_SmokeyEye",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Smokey Eye Red",
              "technical": "DA_OI_FaceStyle_SmokeyEyeRed",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Sot",
              "technical": "DA_OI_FaceStyle_Sot",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style SOTBlue",
              "technical": "DA_OI_FaceStyle_SOTBlue",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Speckled Face Art",
              "technical": "DA_OI_FaceStyle_SpeckledFaceArt",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Sport Face Paint",
              "technical": "DA_OI_FaceStyle_SportFacePaint",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Sport Face Paint Blue",
              "technical": "DA_OI_FaceStyle_SportFacePaintBlue",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Sprayed Eyes",
              "technical": "DA_OI_FaceStyle_SprayedEyes",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Sprayed Eyes Red",
              "technical": "DA_OI_FaceStyle_SprayedEyesRed",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Tattoo Glitch",
              "technical": "DA_OI_FaceStyle_TattooGlitch",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Tattoo Kraken",
              "technical": "DA_OI_FaceStyle_TattooKraken",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Tattoo Snake",
              "technical": "DA_OI_FaceStyle_TattooSnake",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Tattoo Spider",
              "technical": "DA_OI_FaceStyle_TattooSpider",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Tribal Eye",
              "technical": "DA_OI_FaceStyle_TribalEye",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Tribal Eye Red",
              "technical": "DA_OI_FaceStyle_TribalEyeRed",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Tribal Face",
              "technical": "DA_OI_FaceStyle_TribalFace",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Face Style Tribal Sheep Face",
              "technical": "DA_OI_FaceStyle_TribalSheepFace",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Facial Hair Beard Full",
              "technical": "DA_OI_FacialHair_BeardFull",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Facial Hair Moustache Regular",
              "technical": "DA_OI_FacialHair_MoustacheRegular",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Facial Hair Mutton Chops",
              "technical": "DA_OI_FacialHair_MuttonChops",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Facial Hair None",
              "technical": "DA_OI_FacialHair_None",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Facial Hair Side Burns",
              "technical": "DA_OI_FacialHair_SideBurns",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Facial Hair Stubble",
              "technical": "DA_OI_FacialHair_Stubble",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Facial Hair Stubble Short",
              "technical": "DA_OI_FacialHair_StubbleShort",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Afro Fade",
              "technical": "DA_OI_Hair_AfroFade",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Afro Long",
              "technical": "DA_OI_Hair_AfroLong",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Back Slick Messy",
              "technical": "DA_OI_Hair_BackSlickMessy",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Backslick Short",
              "technical": "DA_OI_Hair_BackslickShort",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Bald",
              "technical": "DA_OI_Hair_Bald",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Bob",
              "technical": "DA_OI_Hair_Bob",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Bob Slick",
              "technical": "DA_OI_Hair_BobSlick",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Bowl Cut Messy",
              "technical": "DA_OI_Hair_BowlCutMessy",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Braided Bun",
              "technical": "DA_OI_Hair_BraidedBun",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Buzzcut",
              "technical": "DA_OI_Hair_Buzzcut",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Curly Short",
              "technical": "DA_OI_Hair_CurlyShort",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Curtain Fade",
              "technical": "DA_OI_Hair_CurtainFade",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Dreads Short",
              "technical": "DA_OI_Hair_DreadsShort",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Dreads Sidecut",
              "technical": "DA_OI_Hair_DreadsSidecut",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair French Braids",
              "technical": "DA_OI_Hair_FrenchBraids",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair High Ponytail",
              "technical": "DA_OI_Hair_HighPonytail",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Lob Bangs",
              "technical": "DA_OI_Hair_LobBangs",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Low Bun",
              "technical": "DA_OI_Hair_LowBun",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Middle Fade",
              "technical": "DA_OI_Hair_MiddleFade",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Mohawk Messy",
              "technical": "DA_OI_Hair_MohawkMessy",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Mullet",
              "technical": "DA_OI_Hair_Mullet",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Mullet Curly",
              "technical": "DA_OI_Hair_MulletCurly",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Ponytail Big Curly",
              "technical": "DA_OI_Hair_PonytailBigCurly",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Recede Messy",
              "technical": "DA_OI_Hair_RecedeMessy",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Short Upswept",
              "technical": "DA_OI_Hair_ShortUpswept",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Hair Short Wavy",
              "technical": "DA_OI_Hair_ShortWavy",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Abandoned Astronaut",
              "technical": "DA_OI_Outfit_AbandonedAstronaut",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Abyss",
              "technical": "DA_OI_Outfit_Abyss",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Agile Astronaut",
              "technical": "DA_OI_Outfit_AgileAstronaut",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Angler",
              "technical": "DA_OI_Outfit_Angler",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Antler Shaman",
              "technical": "DA_OI_Outfit_AntlerShaman",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Arc Core",
              "technical": "DA_OI_Outfit_ArcCore",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Aviator",
              "technical": "DA_OI_Outfit_Aviator",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Banshee",
              "technical": "DA_OI_Outfit_Banshee",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Beekeeper",
              "technical": "DA_OI_Outfit_Beekeeper",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Bells",
              "technical": "DA_OI_Outfit_Bells",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Bomber",
              "technical": "DA_OI_Outfit_Bomber",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Buttero",
              "technical": "DA_OI_Outfit_Buttero",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Casual Pilot",
              "technical": "DA_OI_Outfit_CasualPilot",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Cosmonaut",
              "technical": "DA_OI_Outfit_Cosmonaut",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Cowboy Missionary",
              "technical": "DA_OI_Outfit_CowboyMissionary",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Dashwood",
              "technical": "DA_OI_Outfit_Dashwood",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Deep Sea Diver",
              "technical": "DA_OI_Outfit_DeepSeaDiver",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Drafty",
              "technical": "DA_OI_Outfit_Drafty",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Driftcoat",
              "technical": "DA_OI_Outfit_Driftcoat",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Dweller",
              "technical": "DA_OI_Outfit_Dweller",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Enforcer",
              "technical": "DA_OI_Outfit_Enforcer",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Expeditioner",
              "technical": "DA_OI_Outfit_Expeditioner",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Explorer",
              "technical": "DA_OI_Outfit_Explorer",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Fencer",
              "technical": "DA_OI_Outfit_Fencer",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Fighter Pilot",
              "technical": "DA_OI_Outfit_FighterPilot",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Flamethrower",
              "technical": "DA_OI_Outfit_Flamethrower",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Ghillie",
              "technical": "DA_OI_Outfit_Ghillie",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Glitch",
              "technical": "DA_OI_Outfit_Glitch",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Goalie",
              "technical": "DA_OI_Outfit_Goalie",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Grand Racer",
              "technical": "DA_OI_Outfit_GrandRacer",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Greenhorn",
              "technical": "DA_OI_Outfit_Greenhorn",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Gsuit",
              "technical": "DA_OI_Outfit_Gsuit",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit GWRanger",
              "technical": "DA_OI_Outfit_GWRanger",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Helix",
              "technical": "DA_OI_Outfit_Helix",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Hi Tech Hiker",
              "technical": "DA_OI_Outfit_HiTechHiker",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Hoplomachus",
              "technical": "DA_OI_Outfit_Hoplomachus",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Hornet Hunter",
              "technical": "DA_OI_Outfit_HornetHunter",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Hornveil",
              "technical": "DA_OI_Outfit_Hornveil",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Huntsman",
              "technical": "DA_OI_Outfit_Huntsman",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Hydro Scav",
              "technical": "DA_OI_Outfit_HydroScav",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Ironclad",
              "technical": "DA_OI_Outfit_Ironclad",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Janitor",
              "technical": "DA_OI_Outfit_Janitor",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Jet Pilot",
              "technical": "DA_OI_Outfit_JetPilot",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Jukebox",
              "technical": "DA_OI_Outfit_Jukebox",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Lemans",
              "technical": "DA_OI_Outfit_Lemans",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Loomer",
              "technical": "DA_OI_Outfit_Loomer",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Macrame",
              "technical": "DA_OI_Outfit_Macrame",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Mask Shift",
              "technical": "DA_OI_Outfit_MaskShift",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Matador",
              "technical": "DA_OI_Outfit_Matador",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Moonball",
              "technical": "DA_OI_Outfit_Moonball",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Moto Racer",
              "technical": "DA_OI_Outfit_MotoRacer",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Mountaineer",
              "technical": "DA_OI_Outfit_Mountaineer",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Night Runner",
              "technical": "DA_OI_Outfit_NightRunner",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Nomad Shroud",
              "technical": "DA_OI_Outfit_NomadShroud",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Nova",
              "technical": "DA_OI_Outfit_Nova",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Nox",
              "technical": "DA_OI_Outfit_Nox",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Nurse",
              "technical": "DA_OI_Outfit_Nurse",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Orvax",
              "technical": "DA_OI_Outfit_Orvax",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Outlander",
              "technical": "DA_OI_Outfit_Outlander",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Patcher",
              "technical": "DA_OI_Outfit_Patcher",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Pauldroid",
              "technical": "DA_OI_Outfit_Pauldroid",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Picket",
              "technical": "DA_OI_Outfit_Picket",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Pirate",
              "technical": "DA_OI_Outfit_Pirate",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Popstar",
              "technical": "DA_OI_Outfit_Popstar",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Recon",
              "technical": "DA_OI_Outfit_Recon",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Recruit",
              "technical": "DA_OI_Outfit_Recruit",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Relaxed Astronaut",
              "technical": "DA_OI_Outfit_RelaxedAstronaut",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Renzo",
              "technical": "DA_OI_Outfit_Renzo",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Ruin Walker",
              "technical": "DA_OI_Outfit_RuinWalker",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Scourge Rider",
              "technical": "DA_OI_Outfit_ScourgeRider",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Scout",
              "technical": "DA_OI_Outfit_Scout",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Shock Warden",
              "technical": "DA_OI_Outfit_ShockWarden",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Shroud",
              "technical": "DA_OI_Outfit_Shroud",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Shroud Horns",
              "technical": "DA_OI_Outfit_ShroudHorns",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Space Chaps",
              "technical": "DA_OI_Outfit_SpaceChaps",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Sport",
              "technical": "DA_OI_Outfit_Sport",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Station Master",
              "technical": "DA_OI_Outfit_StationMaster",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Stealth",
              "technical": "DA_OI_Outfit_Stealth",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit The Kid",
              "technical": "DA_OI_Outfit_TheKid",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Tick Hunter",
              "technical": "DA_OI_Outfit_TickHunter",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Vale",
              "technical": "DA_OI_Outfit_Vale",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Vanguard",
              "technical": "DA_OI_Outfit_Vanguard",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Wasteland Rebel",
              "technical": "DA_OI_Outfit_WastelandRebel",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Wayfarer",
              "technical": "DA_OI_Outfit_Wayfarer",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Welder",
              "technical": "DA_OI_Outfit_Welder",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Wrapper",
              "technical": "DA_OI_Outfit_Wrapper",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Yarnface",
              "technical": "DA_OI_Outfit_Yarnface",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Outfit Yeti",
              "technical": "DA_OI_Outfit_Yeti",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Raider Tool 10Mil Tool",
              "technical": "DA_OI_RaiderTool_10MilTool",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Raider Tool Anthropologist Staff Tool",
              "technical": "DA_OI_RaiderTool_AnthropologistStaffTool",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Raider Tool Arctic Fox",
              "technical": "DA_OI_RaiderTool_ArcticFox",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Raider Tool Arc Tool",
              "technical": "DA_OI_RaiderTool_ArcTool",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Raider Tool Bastion Mace",
              "technical": "DA_OI_RaiderTool_BastionMace",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Raider Tool Default",
              "technical": "DA_OI_RaiderTool_Default",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Raider Tool Goalie Tool",
              "technical": "DA_OI_RaiderTool_GoalieTool",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Raider Tool Ice Climber",
              "technical": "DA_OI_RaiderTool_IceClimber",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Raider Tool Moby Dick",
              "technical": "DA_OI_RaiderTool_MobyDick",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Raider Tool Reaver Tool",
              "technical": "DA_OI_RaiderTool_ReaverTool",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Raider Tool Relaxed Austronaut Tool",
              "technical": "DA_OI_RaiderTool_RelaxedAustronautTool",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Raider Tool Renegade",
              "technical": "DA_OI_RaiderTool_Renegade",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Raider Tool Riot Sledge Hammer",
              "technical": "DA_OI_RaiderTool_RiotSledgeHammer",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Raider Tool Scrap Mechanic",
              "technical": "DA_OI_RaiderTool_ScrapMechanic",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Raider Tool Shroud Horns Tool",
              "technical": "DA_OI_RaiderTool_ShroudHornsTool",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Raider Tool The Kid Tool",
              "technical": "DA_OI_RaiderTool_TheKidTool",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Raider Tool Urchin Harvester Tool",
              "technical": "DA_OI_RaiderTool_UrchinHarvesterTool",
              "status": "almost",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Body Austria White",
              "technical": "DA_OI_RoosterBody_AustriaWhite",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Body Ayam Cemani",
              "technical": "DA_OI_RoosterBody_AyamCemani",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Body Buff Rock",
              "technical": "DA_OI_RoosterBody_BuffRock",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Body Default",
              "technical": "DA_OI_RoosterBody_Default",
              "status": "done",
              "note": "Every account has it."
            },
            {
              "name": "Rooster Body Speckled Sussex",
              "technical": "DA_OI_RoosterBody_SpeckledSussex",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Body Welsummer Red",
              "technical": "DA_OI_RoosterBody_WelsummerRed",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Agile Astronaut",
              "technical": "DA_OI_RoosterOutfit_AgileAstronaut",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Arc Core",
              "technical": "DA_OI_RoosterOutfit_ArcCore",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Aviator Glasses",
              "technical": "DA_OI_RoosterOutfit_AviatorGlasses",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Banshee Helmet",
              "technical": "DA_OI_RoosterOutfit_BansheeHelmet",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Batter",
              "technical": "DA_OI_RoosterOutfit_Batter",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Bomber",
              "technical": "DA_OI_RoosterOutfit_Bomber",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Boonie Hat",
              "technical": "DA_OI_RoosterOutfit_BoonieHat",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Bucket",
              "technical": "DA_OI_RoosterOutfit_Bucket",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Buttero",
              "technical": "DA_OI_RoosterOutfit_Buttero",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Cowboy",
              "technical": "DA_OI_RoosterOutfit_Cowboy",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Diver",
              "technical": "DA_OI_RoosterOutfit_Diver",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Drafty",
              "technical": "DA_OI_RoosterOutfit_Drafty",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Fencer",
              "technical": "DA_OI_RoosterOutfit_Fencer",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Fez",
              "technical": "DA_OI_RoosterOutfit_Fez",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Helix",
              "technical": "DA_OI_RoosterOutfit_Helix",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Hoplomachus",
              "technical": "DA_OI_RoosterOutfit_Hoplomachus",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Hornet Hunter",
              "technical": "DA_OI_RoosterOutfit_HornetHunter",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Ironclad",
              "technical": "DA_OI_RoosterOutfit_Ironclad",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Janitor Cap",
              "technical": "DA_OI_RoosterOutfit_JanitorCap",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Mask Shift",
              "technical": "DA_OI_RoosterOutfit_MaskShift",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit None",
              "technical": "DA_OI_RoosterOutfit_None",
              "status": "done",
              "note": "Every account has it."
            },
            {
              "name": "Rooster Outfit Nurse",
              "technical": "DA_OI_RoosterOutfit_Nurse",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Outlander",
              "technical": "DA_OI_RoosterOutfit_Outlander",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Pilot",
              "technical": "DA_OI_RoosterOutfit_Pilot",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Pirate",
              "technical": "DA_OI_RoosterOutfit_Pirate",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Pirate Dark",
              "technical": "DA_OI_RoosterOutfit_PirateDark",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Popstar",
              "technical": "DA_OI_RoosterOutfit_Popstar",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Rain Hat",
              "technical": "DA_OI_RoosterOutfit_RainHat",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Renzo",
              "technical": "DA_OI_RoosterOutfit_Renzo",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Ruin Walker",
              "technical": "DA_OI_RoosterOutfit_RuinWalker",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Station Master Hat",
              "technical": "DA_OI_RoosterOutfit_StationMasterHat",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Turban",
              "technical": "DA_OI_RoosterOutfit_Turban",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Vanguard",
              "technical": "DA_OI_RoosterOutfit_Vanguard",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            },
            {
              "name": "Rooster Outfit Yeti",
              "technical": "DA_OI_RoosterOutfit_Yeti",
              "status": "almost",
              "note": "Can be put on Scrappy in the menu, but only an operator can give it for now.",
              "waitingOn": [
                "store",
                "reward-pass"
              ]
            }
          ]
        },
        {
          "name": "Weapon skins",
          "id": "weapon-skins",
          "status": "present",
          "note": "A player who has learned a skin's stencil puts the skin on a weapon that can wear it, for Stencil Parts, or replaces the one it wears. The skin stays on the weapon when it is upgraded, stored, taken into a raid, dropped, looted and brought home, and everyone in the raid sees it. Not yet shown in a live run. That the skin is shown on the screen after a raid the way mods are is a guess, and so is that putting the same skin on again is refused. An operator can turn weapon skins off."
        },
        {
          "name": "Emotes",
          "children": [
            {
              "name": "Angry",
              "technical": "DA_Emote_Angry",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Backpack Adjust 02",
              "technical": "DA_Emote_BackpackAdjust_02",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Beekeeper",
              "technical": "DA_Emote_Beekeeper",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Belt Dance",
              "technical": "DA_Emote_BeltDance",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Boo",
              "technical": "DA_Emote_Boo",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Bow 04",
              "technical": "DA_Emote_Bow_04",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Bow And Arrow 00",
              "technical": "DA_Emote_BowAndArrow_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Camera Heart",
              "technical": "DA_Emote_Camera_Heart",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Camera Peace",
              "technical": "DA_Emote_Camera_Peace",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Camera Wave",
              "technical": "DA_Emote_Camera_Wave",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Cant Hear You 00",
              "technical": "DA_Emote_CantHearYou_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Cheer 00",
              "technical": "DA_Emote_Cheer_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Clap Prayer",
              "technical": "DA_Emote_ClapPrayer",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Come Here Boy 00",
              "technical": "DA_Emote_ComeHereBoy_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Come On",
              "technical": "DA_Emote_ComeOn",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Compass Check",
              "technical": "DA_Emote_CompassCheck",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Cowboy",
              "technical": "DA_Emote_Cowboy",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Dance",
              "technical": "DA_Emote_Dance",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Dance 01",
              "technical": "DA_Emote_Dance_01",
              "status": "almost",
              "note": "One of the eight emotes every raider has.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Dance Pumped",
              "technical": "DA_Emote_DancePumped",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Deflated 00",
              "technical": "DA_Emote_Deflated_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Diving Bell",
              "technical": "DA_Emote_DivingBell",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Dont Shoot",
              "technical": "DA_Emote_DontShoot",
              "status": "almost",
              "note": "One of the eight emotes every raider has.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Finger Gun Duel 00",
              "technical": "DA_Emote_FingerGunDuel_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Finger Gun Duel 01",
              "technical": "DA_Emote_FingerGunDuel_01",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Finger Guns Wave",
              "technical": "DA_Emote_FingerGunsWave",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Fist In Air",
              "technical": "DA_Emote_FistInAir",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Fist Shakes 00",
              "technical": "DA_Emote_FistShakes_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Fling Coin 00",
              "technical": "DA_Emote_FlingCoin_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Flirty Greeting",
              "technical": "DA_Emote_FlirtyGreeting",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Greet",
              "technical": "DA_Emote_Greet",
              "status": "almost",
              "note": "One of the eight emotes every raider has.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Hit Chest 00",
              "technical": "DA_Emote_HitChest_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Howdy",
              "technical": "DA_Emote_Howdy",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Howl 00",
              "technical": "DA_Emote_Howl_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Huntsman 00",
              "technical": "DA_Emote_Huntsman_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "ISee You",
              "technical": "DA_Emote_ISeeYou",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Just Stop",
              "technical": "DA_Emote_JustStop",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Locomotive",
              "technical": "DA_Emote_Locomotive",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Metal",
              "technical": "DA_Emote_Metal",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Mock Scared",
              "technical": "DA_Emote_MockScared",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "No",
              "technical": "DA_Emote_No",
              "status": "almost",
              "note": "One of the eight emotes every raider has.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Nonsensical Hand Signals",
              "technical": "DA_Emote_NonsensicalHandSignals",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Pantomime",
              "technical": "DA_Emote_Pantomime",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Peace",
              "technical": "DA_Emote_Peace",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Plant Small Flag",
              "technical": "DA_Emote_PlantSmallFlag",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Power Pose 00",
              "technical": "DA_Emote_PowerPose_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Punch Hands",
              "technical": "DA_Emote_PunchHands",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Reload Arms 00",
              "technical": "DA_Emote_ReloadArms_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Right Here 00",
              "technical": "DA_Emote_RightHere_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Right On",
              "technical": "DA_Emote_RightOn",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "River Dance",
              "technical": "DA_Emote_RiverDance",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Salute",
              "technical": "DA_Emote_Salute",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Scout Ahead 01",
              "technical": "DA_Emote_ScoutAhead_01",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Slit Throat 00",
              "technical": "DA_Emote_SlitThroat_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Slow Dance",
              "technical": "DA_Emote_SlowDance",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Smelly",
              "technical": "DA_Emote_Smelly",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Smelly Armpit",
              "technical": "DA_Emote_SmellyArmpit",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Sorry",
              "technical": "DA_Emote_Sorry",
              "status": "almost",
              "note": "One of the eight emotes every raider has.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Spit In Hands 00",
              "technical": "DA_Emote_SpitInHands_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Squat",
              "technical": "DA_Emote_Squat",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Stretching 01",
              "technical": "DA_Emote_Stretching_01",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Stretching 02",
              "technical": "DA_Emote_Stretching_02",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Team Up",
              "technical": "DA_Emote_TeamUp",
              "status": "almost",
              "note": "One of the eight emotes every raider has.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Thank",
              "technical": "DA_Emote_Thank",
              "status": "almost",
              "note": "One of the eight emotes every raider has.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Think About It 00",
              "technical": "DA_Emote_ThinkAboutIt_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Toodeloo",
              "technical": "DA_Emote_Toodeloo",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Tug Glove 00",
              "technical": "DA_Emote_TugGlove_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Warm Up 00",
              "technical": "DA_Emote_WarmUp_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Water Bottle Empty 00",
              "technical": "DA_Emote_WaterBottleEmpty_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "Yes",
              "technical": "DA_Emote_Yes",
              "status": "almost",
              "note": "One of the eight emotes every raider has.",
              "waitingOn": [
                "emotes"
              ]
            },
            {
              "name": "You Come At Me 00",
              "technical": "DA_Emote_YouComeAtMe_00",
              "status": "working",
              "note": "Merged upstream #136 (in fork/main 6c543ec4): all 63 missing emotes described and replicated in Host and Raid.",
              "waitingOn": [
                "emotes"
              ]
            }
          ]
        }
      ]
    },
    {
      "name": "Store & Reward Pass",
      "children": [
        {
          "name": "Raider Tokens (premium currency)",
          "technical": "DA_Item_Currency_Hard",
          "status": "present",
          "note": "Quests and Reward Passes give them, and the store takes them.",
          "waitingOn": [
            "store"
          ]
        },
        {
          "name": "Reward Pass",
          "children": [
            {
              "name": "Battle pass points",
              "technical": "DA_Item_Currency_BattlePassPoints",
              "status": "present",
              "note": "Upstream PR #769: BattlePassPoints persistence currency asset ID.",
              "waitingOn": [
                "reward-pass"
              ]
            },
            {
              "name": "Base reward pass points",
              "technical": "DA_Item_Currency_BaseRewardPassPoints",
              "status": "present",
              "note": "Upstream PR #769: BaseRewardPassPoints persistence currency asset ID.",
              "waitingOn": [
                "reward-pass"
              ]
            },
            {
              "name": "Legacy reward pass points",
              "technical": "DA_Item_Currency_LegacyRewardPassPoints",
              "status": "present",
              "note": "Upstream PR #769: LegacyRewardPassPoints persistence currency asset ID.",
              "waitingOn": [
                "reward-pass"
              ]
            },
            {
              "name": "Frozen Trail reward pass points",
              "technical": "DA_Item_Currency_FrozenTrailRewardPassPoints",
              "status": "present",
              "note": "Upstream PR #769: FrozenTrailRewardPassPoints persistence currency asset ID.",
              "waitingOn": [
                "reward-pass"
              ]
            },
            {
              "name": "Milestone points",
              "technical": "DA_Item_Currency_MilestonePoints",
              "status": "present",
              "note": "Upstream PR #769: MilestonePoints persistence currency asset ID.",
              "waitingOn": [
                "reward-pass"
              ]
            }
          ]
        }
      ]
    }
  ]
};
