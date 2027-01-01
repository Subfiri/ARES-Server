using Ares.Raid.World.Enemies;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>A Leaper that walks as it learned to does all the other one does.</summary>
public sealed class TrainedLeaperTests : LeaperTests
{
    private protected override Func<ArcBuild, ArcBuild> Change => static build => build with { Gaits = TrainedWalks.Of(Arcs.Leaper) };

    // Where it stops it gets up as high as its legs reach.
    private protected override double Highest => 340;

    // Without strength it lies on its legs and may roll over on them.
    private protected override double Sinks => 80;

    private protected override double Lies => 150;
}
