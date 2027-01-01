# PvE only

[Back to the plugin guide](../../docs/plugins.md)

An example of a plugin for the raids. It's here to be read and copied, and no ARES server loads it unless you install it.

Players can't hurt each other: no damage from shots, blasts, melee or fire, and no knockouts of downed raiders. ARCs, falls and your own
grenades hurt as always. Other raiders can still push you, blind you with smoke, and take what you drop.

| It shows | In |
| --- | --- |
| Answering a question of ARES (`CanHurt`) | `PveOnlyPlugin.cs` |
| Doing something when a raid starts (`OnRaidStarted`) | `PveOnlyPlugin.cs` |

## Build and install it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and an installed ARES. In this folder, with the paths of your own servers:

```bash
dotnet build -c Release -p:AresRaid=/path/to/ARES-Raid -o /path/to/ARES-Host/plugins/pve-only
```

It builds against ARES-Raid, but its place is Host's `plugins` folder: Host passes it on to every raid. Restart Host. `plugins` in its
console lists the plugin, and the log has a line of it when a raid starts.
