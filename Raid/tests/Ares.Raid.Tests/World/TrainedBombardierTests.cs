using Ares.Common.Testing;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>A Bombardier that walks as it learned to does all the other one does.</summary>
public sealed class TrainedBombardierTests : BombardierTests
{
    private protected override Func<ArcBuild, ArcBuild> Change
    {
        get
        {
            ArcTrainedGaits gaits = TrainedWalks.Of(Arcs.Bombardier);
            return build => build.Walker?.ArcClass == Arcs.Bombardier.Class.Class ? build with { Gaits = gaits } : build;
        }
    }

    [RealDataFact]
    public void Far_from_where_it_came_it_still_fires_at_no_one_who_is_too_near()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        for (int second = 0; second < 30; second++)
        {
            yard.Players.Clear();
            yard.Player(yard.Pose.Location.X - WalkerYard.Place.X + 11750);
            yard.Fight();
            yard.Run(1);
        }

        double walked = yard.Pose.Location.X - WalkerYard.Place.X;
        Assert.True(walked > 3000);
        yard.Players.Clear();
        yard.Player(walked + 1200, yard.Pose.Location.Y - WalkerYard.Place.Y);
        int before = Shells(yard);
        yard.Run(8);
        Assert.Equal(before, Shells(yard));
    }

    [RealDataFact]
    public void Its_body_drops_while_it_staggers()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(6000);
        yard.Fight();
        yard.Run(3);
        Assert.InRange(yard.Height, 120, 200);
        yard.Arcs.Break(yard.Arc, yard.Arcs.Health(yard.Arc)!.Model.Parts[14].Bone);
        yard.Run(3);
        Assert.True(yard.Arcs.IsStaggered(yard.Arc));
        Assert.InRange(yard.Height, 20, 110);
        yard.Until(() => !yard.Arcs.IsStaggered(yard.Arc), 8);
        yard.Run(4);
        Assert.InRange(yard.Height, 120, 200);
    }
}
