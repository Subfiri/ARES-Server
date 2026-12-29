using Ares.Raid.World.Actors;

namespace Ares.Raid.World;

/// <content>The lifts that raiders send up and down.</content>
public sealed partial class RaidWorld
{
    /// <summary>The raid's lifts, or null in a raid without any. Advanced on the game loop only.</summary>
    public LiftStates? Lifts { get; }

    /// <summary>How clients get the lifts, or null on a map without any.</summary>
    public LiftCatalog? LiftCatalog { get; }
}
