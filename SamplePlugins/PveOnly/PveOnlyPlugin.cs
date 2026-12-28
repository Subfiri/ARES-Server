using Ares.Raid.World;
using Ares.Raid.World.Players;
using Ares.Raid.World.Plugins;

namespace PveOnly;

/// <summary>Players cannot hurt each other, in any raid. ARCs, falls and a player's own grenades still hurt.</summary>
public sealed class PveOnlyPlugin : RaidPlugin
{
    /// <summary>A line in the log, so the operator sees that the raid runs without PvP.</summary>
    public override void OnRaidStarted(RaidWorld raid) => Plugin.Log("players cannot hurt each other in this raid");

    /// <summary>Never. ARES asks for shots, blasts, fire and knockouts, and not for players who hurt themselves.</summary>
    public override bool? CanHurt(RaidWorld raid, RaidPlayer attacker, RaidPlayer victim) => false;
}
