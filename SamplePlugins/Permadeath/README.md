# Permadeath

[Back to the plugin guide](../../docs/plugins.md)

An example of a plugin with a half in each server. It's here to be read and copied, and no ARES server loads it unless you install it.

A player whose raider dies starts over: stash, loadout, workshop, skills, quests and level are those of a new account. Who extracts keeps
everything. The same goes for raids with a free loadout.

| It shows | In |
| --- | --- |
| Following what happens in a raid (`OnPlayerDied`) | `Raid/PermadeathRaidPlugin.cs` |
| Telling the half in Host about it (`ResultFor`) | `Raid/PermadeathRaidPlugin.cs` |
| Changing what a player owns after a raid (`ChangeSettledInventory`) | `Host/PermadeathHostPlugin.cs` |
| Keeping data for each player (`Store`) | `Host/PermadeathHostPlugin.cs` |
| Sharing code between the halves | `Shared.cs` |

A raid that crashes tells Host nothing, so nobody loses their raider to that.

> [!NOTE]
> Nobody has tried yet how the game shows a player who starts over between two raids. Restart the game if a menu still shows old things.

## Build and install it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and an installed ARES. In this folder, with the paths of your own servers:

```bash
dotnet build Host -c Release -p:AresHost=/path/to/ARES-Host -o /path/to/ARES-Host/plugins/permadeath
dotnet build Raid -c Release -p:AresRaid=/path/to/ARES-Raid -o /path/to/ARES-Host/plugins/permadeath
```

Both go into the same folder, Host's: Host passes the half for the raids on to them. Restart Host. `plugins` in its console lists the
plugin, and `deaths <account>` shows how many raiders a player has lost.

## Change its settings

Write what differs into `my-changes/plugins/permadeath.json` next to your `ares-host.conf` and restart Host.

| Setting | Normally | Meaning |
| --- | --- | --- |
| `leavingCounts` | `true` | Whether a player who surrenders, or loses the connection and doesn't come back, loses their raider too |
| `keepCosmetics` | `true` | Whether they keep their cosmetics and their look |
