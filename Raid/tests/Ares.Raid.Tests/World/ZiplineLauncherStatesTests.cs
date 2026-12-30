using Ares.Raid.World.Actors;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Zipline launchers over time, on a made-up map.</summary>
public sealed class ZiplineLauncherStatesTests
{
    private const string Layer = "Condition";
    private const long Player = 42;
    private const long Other = 43;
    private const double Activation = 3.5;

    private const int Deployed = 0;
    private const int Folded = 1;
    private const int Layered = 2;

    [Fact]
    public void Those_of_a_data_layer_are_only_there_with_it()
    {
        Assert.Null(ZiplineLauncherStates.Of([], [Layer]));
        Assert.Null(ZiplineLauncherStates.Of([Launcher(true, Layer)], ["Other"]));
        ZiplineLauncherStates launchers = Raid();
        Assert.Equal((3, 1), (launchers.Count, launchers.Lines));
        Assert.Equal((true, true, false), (launchers.Present(Deployed), launchers.Present(Folded), launchers.Present(Layered)));
        Assert.False(launchers.Hold(Layered, Player, 100));
        Assert.True(Raid(Layer).Hold(Layered, Player, 100));
    }

    [Fact]
    public void One_that_starts_with_its_line_cannot_be_activated()
    {
        ZiplineLauncherStates launchers = Raid();
        Assert.Equal((true, CurrentInteractionState.Disabled), Shown(launchers, Deployed));
        Assert.False(launchers.Hold(Deployed, Player, 100));
    }

    [Fact]
    public void One_that_was_activated_shoots_its_line_out_a_moment_later_and_keeps_it()
    {
        ZiplineLauncherStates launchers = Raid();
        Assert.Equal((false, CurrentInteractionState.Idle), Shown(launchers, Folded));
        Assert.True(launchers.Hold(Folded, Player, 100));
        Assert.False(launchers.Hold(Folded, Other, 101));
        Assert.Equal((false, CurrentInteractionState.Ongoing), Shown(launchers, Folded));

        launchers.Advance(100 + Activation - 0.1);
        Assert.Equal((false, CurrentInteractionState.Ongoing), Shown(launchers, Folded));
        launchers.Advance(100 + Activation);
        Assert.Equal((false, CurrentInteractionState.SuccessDisabled), Shown(launchers, Folded));

        // The player is done with it, and nobody stops the line any more.
        Assert.False(launchers.Release(Player));
        launchers.Advance(100 + Activation + ZiplineClasses.LaunchSeconds - 0.1);
        Assert.Equal(1, launchers.Lines);
        launchers.Advance(100 + Activation + ZiplineClasses.LaunchSeconds);
        Assert.Equal((true, CurrentInteractionState.SuccessDisabled), Shown(launchers, Folded));
        launchers.Advance(5000);
        Assert.Equal(2, launchers.Lines);
        Assert.False(launchers.Hold(Folded, Other, 5000));
    }

    [Fact]
    public void One_that_is_let_go_early_starts_over()
    {
        ZiplineLauncherStates launchers = Raid();
        Assert.True(launchers.Hold(Folded, Player, 100));
        Assert.False(launchers.Release(Other));
        Assert.True(launchers.Release(Player));
        launchers.Advance(110);
        Assert.Equal((false, CurrentInteractionState.Idle), Shown(launchers, Folded));
        Assert.True(launchers.Hold(Folded, Other, 110));
        launchers.Advance(111);
        Assert.Equal((false, CurrentInteractionState.Ongoing), Shown(launchers, Folded));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_do_not_wedge_launcher(double badTime)
    {
        ZiplineLauncherStates launchers = Raid();
        Assert.False(launchers.Hold(Folded, Player, badTime));
        Assert.Equal(CurrentInteractionState.Idle, launchers.Get(Folded).Interaction);
        launchers.Advance(badTime);
        Assert.False(launchers.Get(Folded).Deployed);

        Assert.True(launchers.Hold(Folded, Player, 100));
        launchers.Advance(badTime);
        Assert.Equal(CurrentInteractionState.Ongoing, launchers.Get(Folded).Interaction);
        launchers.Advance(100 + Activation);
        Assert.Equal(CurrentInteractionState.SuccessDisabled, launchers.Get(Folded).Interaction);
    }

    private static (bool Line, CurrentInteractionState Interaction) Shown(ZiplineLauncherStates launchers, int launcher) =>
        (launchers.Get(launcher).Deployed, launchers.Get(launcher).Interaction);

    private static ZiplineLauncherStates Raid(params string[] layers) =>
        ZiplineLauncherStates.Of([Launcher(true), Launcher(false), Launcher(false, Layer)], layers)!;

    private static ActivatableZiplinePlacement Launcher(bool deployed, string? layer = null) =>
        new("Cell", "Launcher", default, default, default, deployed, false, null, default, default, default, new BunkerInteraction(StandardInteractionType.Hold, 3, 0.5, null))
        {
            DataLayer = layer,
        };
}
