# Trials ranks by points

[Back to the plugin guide](../../docs/plugins.md)

An example of a plugin for Host. It's here to be read and copied, and no ARES server loads it unless you install it.

In the Trials, ranks normally move at the end of a week, by the player's place among those of the same rank. Whoever plays alone is always
first there. With this plugin a rank goes up as soon as a player has earned enough points, and the end of a week moves nobody. A new season
still lowers the rank.

| It shows | In |
| --- | --- |
| Changing a rank of the Trials (`ChangeTrialRank`), and keeping points for the next one | `RanksByPointsPlugin.cs` |
| Settings the operator can change, checked when Host starts | `RanksByPointsPlugin.cs`, `settings.json` |

## Build and install it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and an installed ARES. In this folder, with the path of your own Host:

```bash
dotnet build -c Release -p:AresHost=/path/to/ARES-Host -o /path/to/ARES-Host/plugins/ranks-by-points
```

Restart Host. `trial <account> add 1 2000` in its console then gives the next rank at once.

## Change its settings

`pointsForNextRank` has the points from each rank to the next, from the lowest on. Write other ones into
`my-changes/plugins/ranks-by-points.json` next to your `ares-host.conf` and restart Host. For the same price everywhere:

```json
{ "pointsForNextRank": [1500] }
```
