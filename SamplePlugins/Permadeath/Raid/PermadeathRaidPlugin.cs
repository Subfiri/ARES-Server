using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Raid.World;
using Ares.Raid.World.Players;
using Ares.Raid.World.Plugins;

namespace Permadeath;

/// <summary>The half in the raid. Host only sees that a raid was lost; here it's known why.</summary>
public sealed class PermadeathRaidPlugin : RaidPlugin
{
    // Every raid has an object of its own, so this starts empty.
    private readonly Dictionary<long, Death> _deaths = [];
    private Settings _settings = null!;

    /// <summary>Reads the settings, so that a mistake in them stops Host when it checks the plugin.</summary>
    public override void OnStarted(RaidGameData gameData) => _settings = Plugin.Settings<Settings>();

    /// <summary>Remembers who died of what.</summary>
    public override void OnPlayerDied(RaidWorld raid, RaidPlayer player, PlayerDeath death)
    {
        bool counts = death.Cause switch
        {
            // An operator's kill command.
            PlayerDeathCause.Operator => false,

            // The character of a player who leaves is killed where it stands.
            PlayerDeathCause.Surrendered or PlayerDeathCause.Abandoned => _settings.LeavingCounts,
            _ => true,
        };
        if (counts)
        {
            _deaths[player.Id] = new Death(death.Cause.ToString());
        }
    }

    /// <summary>Goes to Host with the player's result, where <c>ChangeSettledInventory</c> gets it.</summary>
    public override JsonNode? ResultFor(RaidWorld raid, RaidPlayer player) =>
        _deaths.TryGetValue(player.Id, out Death? death) ? JsonSerializer.SerializeToNode(death) : null;
}
