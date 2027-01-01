using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>When the cover over the core of the Queen and the Matriarch is open.</summary>
public sealed class GiantCoreTests
{
    [Fact]
    public void The_queens_core_stays_covered_until_she_lets_out_a_shockwave_and_is_covered_again_after_three_seconds()
    {
        WalkerYard yard = new(Arcs.Queen, shutIn: false, static build => WalkerYard.StaysThere(build with { Profile = build.Profile with { Stomp = null, Lasers = null } }));
        Assert.SkipWhen(TestGameData.Arc(Arcs.Queen).LacksAttacks, "The game data was extracted before it had what the Queen lets out");
        yard.Run(1);
        yard.Player(9000);
        yard.Fight();
        yard.Run(5);
        Assert.Equal(ArcAnimationPlayMode.Stopped, Cover(yard));

        // Someone comes right up to her.
        Vector3D at = yard.Pose.Location;
        yard.Players[0] = yard.Players[0] with { Location = new Vector3D(at.X + 900, at.Y, WalkerYard.FloorHeight) };
        yard.Until(() => Cover(yard) == ArcAnimationPlayMode.Forward, 40);
        double opened = yard.Now;
        yard.Until(() => Cover(yard) == ArcAnimationPlayMode.Backward, 5);
        Assert.InRange(yard.Now - opened, 2.9, 3.1);
        Assert.Contains(Arcs.Queen.Shockwaves[0].States.WindUp, yard.States());
    }

    [Fact]
    public void The_matriarchs_core_is_open_only_while_she_is_stunned()
    {
        WalkerYard yard = new(Arcs.Matriarch, shutIn: false, WalkerYard.CallsNoOne);
        yard.Run(1);
        yard.Player(5000);
        yard.Fight();
        yard.Run(10);
        Assert.Equal(ArcAnimationPlayMode.Stopped, Cover(yard));

        Assert.True(yard.Arcs.Stun(yard.Arc, yard.Now + 5, 1));
        yard.Run(1);
        Assert.Equal(ArcAnimationPlayMode.Forward, Cover(yard));
        yard.Run(5);
        Assert.Equal(ArcAnimationPlayMode.Backward, Cover(yard));
    }

    // How the animation that opens the cover plays for clients.
    private static ArcAnimationPlayMode Cover(WalkerYard yard)
    {
        ArcAnimationSet set = yard.Arc.Class.Animations!;
        return ArcAnimations.Read(yard.Arcs.State(yard.Arc)[set.Slot].Value).Animations[set.CoreCover!.Animation].PlayMode;
    }
}
