# Extended free loadout

[Back to the plugin guide](../../docs/plugins.md)

An example of a plugin for Host. It's here to be read and copied, and no ARES server loads it unless you install it.

A free loadout normally holds one of the kits of the official game. With this plugin it holds a random weapon out of a list, one to three
stacks of its ammo, bandages, shield rechargers, and sometimes a gadget.

| It shows | In |
| --- | --- |
| Changing a value ARES made (`ChangeFreeLoadout`) | `FreeLoadoutPlugin.cs` |
| Settings the operator can change | `Settings.cs`, `settings.json` |
| Checking the settings when Host starts (`OnStarted`) | `FreeLoadoutPlugin.cs` |
| A console command (`free-loadout`) | `FreeLoadoutPlugin.cs` |

## Build and install it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and an installed ARES. In this folder, with the path of your own Host:

```bash
dotnet build -c Release -p:AresHost=/path/to/ARES-Host -o /path/to/ARES-Host/plugins/extended-free-loadout
```

Restart Host. `plugins` in its console lists the plugin, and `free-loadout` shows an example of what players get.

## Change its settings

Write what differs into `my-changes/plugins/extended-free-loadout.json` next to your `ares-host.conf` and restart Host. For more ammo:

```json
{
  "minAmmoStacks": 3,
  "maxAmmoStacks": 5
}
```

A list, such as `weapons`, is replaced as a whole. An item that the game doesn't have stops Host with its name.
