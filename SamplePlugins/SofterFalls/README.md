# Softer falls

[Back to the plugin guide](../../docs/plugins.md)

An example of a plugin for the raids. It's here to be read and copied, and no ARES server loads it unless you install it.

A fall takes only half the health it takes in the official game. ARES has no hook for falls, so the plugin changes ARES's own method with
Harmony. That's the last resort: [read this first](../../docs/plugins.md#when-no-hook-fits).

| It shows | In |
| --- | --- |
| Changing what a method of ARES returns (`[HarmonyPatch]`) | `SofterFallsPlugin.cs` |
| Checking that the change works, in the log | `SofterFallsPlugin.cs` |
| A setting the operator can change | `SofterFallsPlugin.cs`, `settings.json` |

## Build and install it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and an installed ARES. In this folder, with the paths of your own servers:

```bash
dotnet build -c Release -p:AresRaid=/path/to/ARES-Raid -o /path/to/ARES-Host/plugins/softer-falls
```

Restart Host. `plugins` in its console lists the plugin and the method it changes.

## Change its setting

Write into `my-changes/plugins/softer-falls.json` next to your `ares-host.conf` how much of the damage should be left, and restart Host:

```json
{ "percent": 25 }
```

Players' games may still show the usual pain of a hard landing. Only the health they lose is different.
