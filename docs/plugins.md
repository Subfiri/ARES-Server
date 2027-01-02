# Plugins

[Back to ARES-Server](../README.md) · [Your changes](content-files/my-changes.md)

A plugin is a folder of changes that somebody made for others to use: harder ARCs, other prices, more loot, other rules. For other values
on your own server you don't need one, [`my-changes/`](content-files/my-changes.md) is simpler.

A plugin can change values only, or bring code of its own.

> [!WARNING]
> A plugin with code (`.dll` or `.cs` files) can do everything your server can: read its files and keys, change every account, use the network. ARES
> can't hold it back. Install one only if you trust its author.

## Install a plugin

1. Make a folder `plugins` next to your `ares-host.conf`.
2. Put the plugin's folder into it, so that its manifest is at `plugins/<id>/plugin.json`.
3. Restart Host.

| To | Do |
| --- | --- |
| See what is loaded | Type `plugins` in Host's console. It says which ones run code. The start of the log lists them too |
| Turn one off | Add its id to `plugins-off` in `ares-host.conf`, separated by commas, and restart Host |
| Update one | Replace its folder and restart Host. You can replace it while Host runs: Host and its raids work with a copy |
| Change a setting of one | Write it into `my-changes/plugins/<id>.json`, [see below](#change-a-plugins-settings) |
| Change a content value of one | Set it in [`my-changes/`](content-files/my-changes.md), not in the plugin's folder: your changes survive its updates |
| Keep the folder somewhere else | Set `plugins-dir` in `ares-host.conf` |

An update of ARES doesn't touch the folder.

### Who wins

Three layers set the values, and the later one wins:

1. `content/`, as ARES ships it
2. the plugins, in the order the `plugins` command shows
3. your `my-changes/`

So you always have the last word. When two plugins change the same value, the one that loads later wins.

### Change a plugin's settings

A plugin with settings has them all in its `settings.json`. Leave that file alone, an update replaces it. Make a file
`my-changes/plugins/<id>.json` with only what should be different. For a plugin `extra-bandages`:

```json
{ "bandages": 5 }
```

Names inside `{ … }` merge one by one, and a list is replaced as a whole. A setting the plugin doesn't have stops Host, so a typo doesn't
go unnoticed. The settings of a plugin that is off may stay, but take the file out when you delete the plugin.

## Make a plugin

This part is for plugins that change values. [With code](#write-your-first-plugin) comes after it.

```text
harder-arcs/
  plugin.json
  content/
    player-damage.json
    arcs/wasp.json
```

`plugin.json` says what it is:

```json
{
  "id": "harder-arcs",
  "name": "Harder ARCs",
  "version": "1.0.0",
  "requires": [],
  "after": [],
  "incompatible": []
}
```

| Field | Meaning |
| --- | --- |
| `id` | Lowercase letters, digits and hyphens. The folder has the same name |
| `name`, `version` | What operators see |
| `hooks` | Only with code: the level of ARES's hooks it was made for, `4` today: the highest of the hooks it uses, `1` for those without a number [below](#what-a-plugins-code-can-do). An ARES with a lower level refuses the plugin |
| `host` | Only with code: the name of its DLL for Host, or of [the source code](#leave-the-building-to-ares) for it |
| `raid` | Only with code: the same for the raids. A plugin can have one for each, but not one DLL for both |
| `requires` | Ids of plugins it doesn't work without. They load before it. Optional |
| `after` | Ids of plugins that load before it if they are installed. Optional |
| `incompatible` | Ids of plugins it doesn't work with. Optional |

Plugins that don't name each other load in the order of their ids.

The files in `content/` are written exactly like those in `my-changes/`: the name and place of a shipped file, and only the values that
differ. [Your changes](content-files/my-changes.md#how-a-file-is-merged) explains it. Change as little as you can, then your plugin keeps
working for longer and gets on better with others.

## Write your first plugin

You need to know some C#, and have the [.NET 10 SDK](https://dotnet.microsoft.com/download) and an installed ARES. The plugin below puts
more bandages into every free loadout.

Make a folder with these four files, anywhere you like.

`ExtraBandages.csproj` uses the DLLs of your ARES, so you don't need its source:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <EnableDynamicLoading>true</EnableDynamicLoading>
    <MSBuildWarningsAsMessages>$(MSBuildWarningsAsMessages);MSB3277</MSBuildWarningsAsMessages>
    <!-- The folder of your ARES-Host -->
    <AresHost Condition="'$(AresHost)' == ''">/path/to/ARES-Host</AresHost>
  </PropertyGroup>

  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
    <Reference Include="$(AresHost)/Ares.*.dll" Private="false" />
    <None Update="plugin.json;settings.json" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>

</Project>
```

`plugin.json` says what it is and which DLL Host loads:

```json
{
  "id": "extra-bandages",
  "name": "Extra bandages",
  "version": "1.0.0",
  "hooks": 1,
  "host": "ExtraBandages.dll"
}
```

`settings.json` holds what operators may change, every setting with its normal value:

```json
{ "bandages": 3 }
```

`ExtraBandagesPlugin.cs` is the code:

```csharp
using Ares.Common.Game.Plugins;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Plugins;

namespace ExtraBandages;

public sealed record Settings(int Bandages);

public sealed class ExtraBandagesPlugin : HostPlugin
{
    private int _bandages;

    // Host is ready and lets nobody in yet. What you throw here stops it, with your message.
    public override void OnStarted(IServiceProvider services)
    {
        _bandages = Plugin.Settings<Settings>().Bandages;
        if (_bandages is < 1 or > 5)
        {
            throw new PluginException("bandages must be from 1 to 5");
        }

        Plugin.Log($"every free loadout gets {_bandages} more bandages");
    }

    // ARES made a loadout. Return the one the player should get.
    public override PlayerLoadoutState ChangeFreeLoadout(PlayerLoadoutState loadout, DateTimeOffset now)
    {
        OwnedItem bandages = new(Guid.NewGuid().ToString("D"), "DA_Item_HealingHoT_Small", _bandages,
            OwnedItem.FullDurability, OwnedItem.FullDurability, Plugin.Id, now.ToUnixTimeMilliseconds())
        {
            Slot = loadout.Backpack.Items.Count, // The next free place.
        };
        return loadout with { Backpack = new PlayerItemContainer([.. loadout.Backpack.Items, bandages]) };
    }
}
```

Build it right into your plugins folder and restart Host:

```bash
dotnet build -c Release -o /path/to/ARES-Host/plugins/extra-bandages
```

`plugins` in Host's console now lists it with "runs code", and the log has your line. Start a raid with the free loadout to see the
bandages. When you change the code, build and restart Host again.

### Leave the building to ARES

You can also install the source code itself. Host compiles it at every start, so nobody needs the SDK, and the plugin fits the ARES it runs
in. Leave out the project file, put the other three into `plugins/extra-bandages`, and name the source file in `plugin.json`:

```json
"host": "ExtraBandagesPlugin.cs"
```

- With several files, put them into a folder and name that: `"host": "Host"`.
- For the raids it's the same with `raid`. Other `.cs` files right in the plugin's folder belong to both halves. The folder of
  [Permadeath](../SamplePlugins/Permadeath/) works like that, with `"host": "Host"` and `"raid": "Raid"`.
- Host doesn't start when the code has an error, and says which plugin, file and line it is. It doesn't show warnings.
- The code can use what is in ARES and .NET, and Harmony in raids. For other libraries, or code that a generator has to write
  (`[GeneratedRegex]`), build a DLL.
- What is [`internal` in ARES](#when-no-hook-fits) is open to it.
- Host starts about a second later and needs about 130 MB more memory. Raids get the finished DLL.

For bigger plugins a project is still nicer to work with, because your editor then knows ARES. You can keep the project file in the folder:
Host ignores it.

There are bigger examples in [`SamplePlugins`](../SamplePlugins/), to read and to copy. No server loads them unless you install them:

| Example | Shows |
| --- | --- |
| [Extended free loadout](../SamplePlugins/ExtendedFreeLoadout/) (Host) | Changing a value, bigger settings, checking item names, a console command |
| [PvE only](../SamplePlugins/PveOnly/) (Raid) | Players can't hurt each other: answering a question of ARES |
| [Permadeath](../SamplePlugins/Permadeath/) (both) | Who dies starts over: telling Host about a raid, changing what a player owns, storing data for each player |
| [Trials ranks by points](../SamplePlugins/RanksByPoints/) (Host) | Ranks go up by points at once: changing a rank, settings that are a list |
| [Softer falls](../SamplePlugins/SofterFalls/) (Raid) | Changing a method of ARES [when no hook fits](#when-no-hook-fits) |

### A plugin for the raids

ARES has two servers. Host keeps accounts, stashes and quests; what happens in a raid is in Raid, and Host starts a process of it for each
raid. A plugin that changes a raid needs a DLL for Raid. It's made like the one above, with these differences:

- The project uses the DLLs of your ARES-Raid (`/path/to/ARES-Raid/Ares.*.dll`), and needs no `FrameworkReference`.
- `plugin.json` names the DLL as `raid` instead of `host`.
- The class extends `RaidPlugin`, from `Ares.Raid.World.Plugins`.

It's installed in the same place, Host's `plugins` folder, and Host passes it on to every raid. This is all the code of a plugin without PvP:

```csharp
using Ares.Raid.World;
using Ares.Raid.World.Players;
using Ares.Raid.World.Plugins;

public sealed class PveOnlyPlugin : RaidPlugin
{
    public override bool? CanHurt(RaidWorld raid, RaidPlayer attacker, RaidPlayer victim) => false;
}
```

### A plugin for both servers

It has two projects, whose DLLs go into the same folder, and one `settings.json` for both. The halves run in different processes, so they
can't call each other. What happens in a raid reaches Host with the result of each player:

1. The half in the raid returns a JSON value from `ResultFor`, for each player when their raid is over.
2. The half in Host gets it as `fromRaid` in `ChangeSettledInventory`, just before Host saves what the player owns now.

What you can count on:

- `fromRaid` is `null` when your half in the raid returned `null`, threw an error, or returned too much. Host saves the player's result all
  the same. So let `null` mean "nothing special happened".
- A raid that crashes has no results at all, and Host doesn't ask you anything. The same goes for a player who never connected. They keep
  what they owned before the raid.
- A value has at most 4 KB as JSON, and those of all plugins for one player 16 KB together. One that is too large is left out and logged.
- A plugin only gets what its own half sent.
- Host may ask you twice about the same raid if it couldn't save the first time. `result.TicketId` is the same then.

You can change the inventory, but you can't get in the way of it: if your hook throws, or returns something Host can't save, the log says so
and the player gets what ARES gave them.

### What a plugin's code can do

You write one class per DLL, with a constructor without parameters. It extends `HostPlugin` or `RaidPlugin`. Override the hooks you need.
The others cost nothing.

| `HostPlugin` | When, and what for |
| --- | --- |
| `OnStarted` | Host is ready and lets nobody in yet. Read and check your settings here. `services` gives you Host's services, such as `LoadoutDefinitions`, the items |
| `Commands` | Your commands in Host's console and its operator API. Read once, after `OnStarted`. The name must be free |
| `ChangeFreeLoadout` | A free loadout is made. Return the one to give |
| `ChangeSettledInventory` | A raid is over for a player (not the onboarding raid), and Host is about to save what they own now. Return what to save. What every account has from the start, Host puts back if it's missing |
| `ChangeTrialRank` (level 2) | A player earned points in the [Trials](content-files/trials.md), or a week is over. Return the rank they get, and points to keep for the next one. Host also asks to show what the end of the week will do, so keep nothing anywhere else |

| `RaidPlugin` | When, and what for |
| --- | --- |
| `OnStarted` | The raid's process starts and has no raid yet. Read and check your settings here. `gameData` has the map, the items, the ARCs |
| `OnRaidStarted` | The raid begins |
| `OnTick` | Many times a second, for what your plugin does over time |
| `CanHurt` | A player is about to hurt another with a shot, a blast or fire, or to knock out a downed one. Answer `true` (also in a ceasefire), `false`, or `null` to leave it to ARES. Nobody asks about players who hurt themselves. `false` also keeps one from pushing or stunning the other, with a mine for example |
| `CanArcTarget` (level 3) | An ARC is about to notice a player: it sees or hears them, or they hit or touch it. Answer `false` to make it ignore the player, or `null` to leave it to ARES. Asked many times a second, so keep it short. An ARC that ignores a player can still hurt them, with a blast meant for somebody else for example |
| `CanArcTargetArc` (level 4) | An ARC is about to look around for targets, asked for each other live ARC. Answer `true` to let it sense and target that ARC (for example, ARC infighting or friendly drones fighting enemy ARCs), or `false`/`null` to leave it to ARES |
| `ShouldArcFlee` (level 4) | An ARC in combat is about to move while targeting a player. Answer `true` to make it retreat away from the player (rolling and walking ground ARCs), or `false`/`null` to leave it to ARES |
| `DamageMultiplier` (level 3) | A player is about to take damage from another player, an ARC, a fall or anything else. Return what to multiply it by, before the shield takes its part: `0.5` for half, `0` for none, or `null` to leave it to ARES |
| `ArcDamageMultiplier` (level 3) | An ARC is about to take damage from a bullet, a blade, a blast or fire. Return what to multiply it by, or `null` to leave it to ARES. Nobody asks about an ARC's falls |
| `ChangeLootRules` (level 3) | A raid is being made, and its containers and loose loot are about to be placed. Return the rules to use: `rules with { Chance = … }` for more or less loot, `rules.WithoutLoot()` for none. The raid has no players, ARCs or loot yet |
| `OnPlayerDied` | A player's character died: when, of what, and by whom |
| `OnArcDamaged` | An ARC took damage, or was destroyed by it |
| `ResultFor` | A player has left the raid for good, and `OnPlayerDied` has run if they died. Return what your half in Host should know, or `null` |

`raid.PlaceArc(arc, location, rotation)` (level 3) puts an ARC at a world location (cm) and rotation (degrees) and holds it there,
overriding its own movement until placed again or destroyed. A wreck still falls. ARC laser beam color is fixed on the client and
cannot be overridden by the server.

For the opt-in base APIs for synthetic bot raiders (with emotes) and ARC possession bindings, see [Playable ARCs and Bot Raiders](playable-arcs-and-bot-raiders.md).

In every hook, `Plugin` has your id, `Plugin.Log(…)` and `Plugin.Settings<T>()`. The settings are read into a type of yours: every name in
`settings.json` needs a member in it, and the other way round, unless the member has a default.

### Keep data

A plugin in Host can keep data in Host's database, with `Store`:

```csharp
public sealed record Season(int Number, DateTimeOffset Started);
public sealed record Score(int Kills, int Deaths = 0);

Store.Write("season", new Season(1, DateTimeOffset.UtcNow)); // One value for each key.
Season? season = Store.Read<Season>("season");               // null when there is none.

Store.WritePlayer(userId, new Score(3));                     // One value for each player.
Score? score = Store.ReadPlayer<Score>(userId);
```

- The data is your plugin's alone. Another plugin can use the same key without getting in your way.
- What you keep for a player is deleted together with their account. So keep nothing about a player under a key of your own.
- The data stays when the plugin is off, updated or deleted. Write `null` to delete a value.
- A value has at most 256 KB as JSON. `Store` throws an error with the reason when one is too large, or when the player has no account.
- In a newer version of your plugin, give a member you add a default value, like `Deaths` above. Then it can still read what the old one wrote.
- Every call goes to the database. One or two in a hook are fine, but not one for every player in a loop.

A raid can't use the database. Send what matters to Host with `ResultFor`.

### When no hook fits

Use a hook or something `public` whenever one does the job. The two ways below reach into ARES itself. They are the last resort: any
update of ARES can break them, and you'll have to look at its source to use them. If you miss a hook, ask for it, others may need it too.

**What is `internal` in ARES:** name your DLL `AresHostPlugin` for Host or `AresRaidPlugin` for the raids, with one line in the project file:

```xml
<AssemblyName>AresRaidPlugin</AssemblyName>
```

Your code can then use everything `internal` in ARES-Host, ARES-Raid and Common as if it were `public`. Name the same DLL in `plugin.json`.
Every plugin can use these names, they don't get in each other's way. What is `private` stays closed. After an update Host checks what you
use, as for everything else.

**Changing a method of ARES, in raids only:** ARES-Raid brings [Harmony](https://harmony.pardeike.net/) 2.4.3, which can run your code
before or after a method, or change what is in it. Reference it in the project file, and ARES applies every class with `[HarmonyPatch]`
before the raid starts:

```xml
<Reference Include="$(AresRaid)/0Harmony.dll" Private="false" />
```

```csharp
[HarmonyPatch(typeof(FallDamage), nameof(FallDamage.Damage))]
internal static class HalfFallDamage
{
    // Gets what ARES's method returned, and returns what its caller gets.
    [HarmonyPostfix]
    private static double Half(double damage) => damage / 2;
}
```

[Softer falls](../SamplePlugins/SofterFalls/) is a whole plugin with it. What to know:

- **Host has no Harmony** and refuses a DLL for it that uses one. .NET makes busy methods faster while a program runs, and patches got lost
  when it did. Host starts raids with a plugin like yours in a way that avoids this, but can't start itself that way.
- **It costs every raid something:** its process starts about two to three seconds later and needs about 30 MB more. Raids without such a
  plugin don't load Harmony.
- **A method that is gone** stops Host with your plugin's name, and so does one that has other parameters than your patch asks for by name.
  Whether the method still does the same, only you can check.
- **A patch isn't a hook.** What it throws goes right into ARES and can break the raid, and `stuck_seconds` doesn't see it when it hangs. Catch
  your own errors.
- **Several plugins** can patch the same method, also together. The `plugins` command shows which plugin changes what, and the log of each raid
  too (`patched_methods`).
- **Generic methods** don't work reliably. Patch the method that calls them instead.
- **Private methods** need their name as text: `[HarmonyPatch(typeof(FallDamage), "Map")]`.
- We tried it on Linux with x64 only.

### Good to know

- **Several plugins on one hook** run in load order. When a hook changes something, each gets what the one before it returned. When a hook
  asks something, the last answer that isn't `null` wins, and the log says once that two plugins disagree.
- **Errors:** what your constructor, `OnStarted` or `Commands` throws stops Host, with your plugin's id. A hook that throws later is logged,
  and ARES goes on as if your plugin had said nothing. The log has the full error the first time, and once a minute if it keeps happening.
- **`OnStarted` of a `RaidPlugin` runs once more:** Host tries it when it starts, on one map and without a raid. If it still fails for a
  raid, on another map for example, that raid doesn't start, and `plugin_exception` in the log says why.
- **Be quick.** The server waits for a hook: Host sometimes while a player's inventory is locked, and a raid with everybody in it. No files,
  network or waiting there. `Store` is quick enough for Host. ARES can't stop a hook that hangs. After five seconds, `stuck_seconds` in the
  log names the plugin and the hook.
- **Threads:** several requests can call a hook of Host at the same time, so be careful with fields you change. In a raid the hooks run
  one after the other. Don't touch the raid from a thread or task of your own.
- **A raid ends, its plugin too.** Every raid makes a new object of your class. What you keep in its fields is gone afterwards, and other
  raids don't see it.
- **Files:** your DLL runs from a copy (`ares-host.run/plugins/<id>`) that every start makes anew. Don't write there.
- **Libraries:** NuGet packages work, their DLLs go next to yours. If the server has the same library, its version is used. ARES's own DLLs in
  your folder are ignored.
- **Shared logs:** `share-log` leaves out the text of `Plugin.Log` and your exceptions. It keeps your id and the name of the hook.
- **Updates of ARES:** hooks that are out don't change, new ones only raise the level (`hooks`). Everything else you can reach in ARES's
  DLLs may change with any version. The more of it you use, the sooner you have to build your plugin again. Host
  [checks that](#after-an-update-of-ares) as far as it can.
- **Debugging:** start ARES-Host yourself, then attach your debugger to it. The build puts the `.pdb` next to your DLL.

## When Host refuses to start

Host checks the plugins before it starts and names the one at fault: a missing or broken `plugin.json`, a required plugin that is missing
or off, two plugins that don't work together, a value or a setting that is refused, or code that can't be compiled or loaded, or throws. Update the plugin,
or add its id to `plugins-off`. A plugin that is off isn't read at all.

Plugins for the raids are checked too. When you have one, Host runs ARES-Raid once at the start, only to load and start the plugins, which
takes about two seconds. `plugin_check` in the log says that it passed.

"Cannot use the folder … ares-host.run" means that another Host already runs with the same `ares-host.conf`. Each Host needs a configuration
file of its own, in a folder of its own or with another name.

### After an update of ARES

A plugin may use something in ARES that is gone. Host then refuses to start, with the plugin's name and what it misses. Get a newer version
of the plugin, or build it again if it's yours.

A plugin with source code is compiled for the new ARES. Often that's all it needs, and if not, the errors say what to change.

In a DLL, Host finds what can be seen in it: a class, method or property that was removed, renamed or changed its parameters, and a hook that's
gone. It can't see these:

- Something still exists, but does something else now.
- A constant, a value of an `enum` or the default of a parameter changed. The compiler wrote the old one into the plugin.
- The plugin looks something up by its name while it runs (reflection), or uses it only through type parameters.

So after an update, have a look at what your plugins do, and at the log.
