using Ares.Raid.World.Players;
using Ares.Raid.World.Plugins;

namespace Ares.Raid.World;

public sealed partial class RaidWorld
{
    // Seconds the result of a player who left waits for the plugins, which are asked with the next server tick.
    private const double SecondsForPluginResults = 5;

    // The code of the plugins, which the raid calls at its hooks.
    private RaidPlugins Plugins { get; }

    // Asks the plugins what they add to the results of the players who left, once nothing more happens to their characters.
    private void CompleteResults()
    {
        if (!Plugins.GiveResults)
        {
            return;
        }

        foreach (RaidPlayer player in Players)
        {
            if (player is { Left: true, HasPluginResults: false } and not { LeavesBody: true, Vitals.IsDead: false })
            {
                player.AddPluginResults(player.End is null ? null : Plugins.ResultFor(this, player));
            }
        }
    }

    /// <summary>
    /// Whether the result of a player who left can go to Host. It waits until the plugins that add to it were asked, but not for long: a raid
    /// that hangs in a plugin still gives Host what the player carries home.
    /// </summary>
    /// <param name="player">A player who left.</param>
    /// <returns>False while it waits.</returns>
    internal bool HasFinalResult(RaidPlayer player) =>
        !Plugins.GiveResults || player.End is null || player.HasPluginResults || Clock() - player.LeftAt > SecondsForPluginResults;
}
