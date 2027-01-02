using Ares.Raid.World.Actors;

namespace Ares.Raid.World;

/// <content>The Storm Huts: shelters on Pendola Pass that take a code while Snowblind is on.</content>
public sealed partial class RaidWorld
{
    /// <summary>The raid's Storm Huts, or null in a raid without any.</summary>
    public StormHutStates? StormHuts { get; }

    /// <summary>How clients get their lamps, or null on a map without any.</summary>
    public StormHutCatalog? StormHutCatalog { get; }
}
