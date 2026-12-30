using System.Runtime.CompilerServices;
using Ares.Common.Game.Players;
using Ares.Raid.World;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests;

/// <summary>Synthetic unit tests for raid-timer, grab-removal, and move-limit guards (no game data required).</summary>
public sealed class CoreMechanicsBatch12Tests
{
    private static PlayerVitals SyntheticVitals() => new(
        new PlayerBaseVitals(100, 100),
        new PlayerDamageRules(Lethal: true, HealthFloor: 0, DamageMultiplier: 1, HeadTop: 0.2, LegsBottom: 0.3),
        (RaidInventory)RuntimeHelpers.GetUninitializedObject(typeof(RaidInventory)));

    private static RoundConfiguration SyntheticRound(double maxSessionLength = 1800, double gracePeriod = 60) => new(
        "Default",
        "/Game/Test",
        "Online.RoundConfiguration.Default",
        AssetId: 1,
        FilterPlayerStarts: false,
        ContentQuery: null!,
        ContentQueryPvE: null!,
        DataLayers: [],
        Tags: [],
        MaxSessionLength: maxSessionLength,
        GracePeriod: gracePeriod);

    [Fact]
    public void RaidTimer_ignores_non_finite_timestamps_without_poisoning_state()
    {
        RaidTimer timer = new(SyntheticRound(maxSessionLength: 300, gracePeriod: 60));

        timer.Start(double.NaN);
        Assert.False(timer.Started);
        Assert.False(timer.SetDisplayedTimeLeft(double.PositiveInfinity, 100));
        Assert.False(timer.Started);

        timer.Start(10);
        Assert.True(timer.Started);
        Assert.Equal(0, timer.Elapsed(double.NaN));
        Assert.Equal(300, timer.TimeLeft(double.NaN));
        Assert.False(timer.Expired(double.NaN));
        Assert.Equal(50, timer.Elapsed(60));
        Assert.True(timer.Expired(310));
    }

    [Fact]
    public void PlayerGrabs_guards_non_finite_removal_and_release_timestamps()
    {
        PlayerGrabs grabs = new(SyntheticVitals());

        Assert.True(grabs.Grab(arc: 1, now: 10));
        Assert.False(grabs.StartRemoval(by: 2, now: double.NaN));
        Assert.Null(grabs.Removal);

        Assert.True(grabs.StartRemoval(by: 2, now: 10));
        Assert.False(grabs.CompleteRemoval(by: 2, now: double.NaN));
        Assert.True(grabs.HeldBy(1));

        grabs.Release(arc: 1, now: double.NaN);
        Assert.Equal(double.NegativeInfinity, grabs.StartOf(GrabbedPhase.Released));
        Assert.Equal(GrabbedPhase.None, grabs.PhaseAt(10));
    }

    [Fact]
    public void MoveLimit_of_throws_for_unknown_move_kind()
    {
        Assert.Equal(900, MoveLimit.Of(MoveKind.OnFoot).Along);
        Assert.Equal(2200, MoveLimit.Of(MoveKind.Slide).Along);
        Assert.Equal(3850, MoveLimit.Of(MoveKind.Ride).Along);
        Assert.Throws<ArgumentOutOfRangeException>(() => MoveLimit.Of((MoveKind)99));
    }
}
