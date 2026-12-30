using Ares.Common.Game;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Synthetic unit tests for <see cref="ExtractionStates"/> non-finite timestamp guards.</summary>
public sealed class ExtractionStatesTests
{
    private static readonly RaidSettings s_raid = new(
        LootCullDistance: 10000,
        ExtractionSeconds: 30,
        ExtractionReadySeconds: 5,
        ExploitTrapResetSeconds: 60,
        HatchOpenSeconds: 15);

    private static readonly ExtractionPointModel s_model = new(
        Kind: ExtractionPointKind.Elevator,
        ExtractionType: "Extraction.Elevator",
        SettingsAsset: "Settings",
        Settings: new ExtractionSettings(SummonHoldSeconds: 0.5, ExtractionHoldSeconds: 0.5, ShutdownMaxExtractionSeconds: 10),
        ZoneHalfExtent: new Vector3D(200, 200, 200),
        ZoneLocation: default,
        ZoneRotation: default,
        NoHoldStartedTime: -1,
        NoExtractionStartedTime: -1,
        DoorsSeconds: 2,
        ArrivalSeconds: 0,
        Fan: null,
        Buttons:
        [
            new ExtractionButton("Call", ExtractionButtonRole.Summon, "Button", StandardInteractionType.Hold, 0.5, 0.5, null),
            new ExtractionButton("Descend", ExtractionButtonRole.Descend, "Button", StandardInteractionType.Hold, 0.5, 0.5, null),
        ]);

    private static ExtractionStates CreateStates()
    {
        ExtractionPoint point = new(
            Index: 0,
            Guid: 1,
            Buttons: [2, 3],
            Animations: [0, 0],
            Placement: new ExtractionPointPlacement(ExtractionPointKind.Elevator, "Cell", "Elevator_0", "Elevator", "Elevator", "Elevator", "Dialogue", default, default),
            Model: s_model);
        return new ExtractionStates([point], s_raid);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_do_not_wedge_extraction_point_state(double badTime)
    {
        ExtractionStates states = CreateStates();

        Assert.Null(states.Call(0, 0, player: 1, at: badTime));
        Assert.Equal(ExtractionState.Closed, states.Get(0).State);
        Assert.Null(states.Get(0).Call);

        states.ShutDown(0, badTime);
        Assert.Equal(ExtractionState.Closed, states.Get(0).State);
        Assert.Null(states.Get(0).ShutAt);

        Assert.NotNull(states.Call(0, 0, player: 1, at: 10));
        states.Advance(badTime);
        Assert.Equal(ExtractionState.Closed, states.Get(0).State);

        // Call completes at 10 + 0.5 + 0.5 = 11, ready at 11 + 5 = 16.
        states.Advance(16);
        Assert.Equal(ExtractionState.Ready, states.Get(0).State);

        Assert.False(states.Descend(0, 1, player: 1, at: badTime));
        Assert.Null(states.Get(0).Descent);
        Assert.False(states.Get(0).HoldRan);

        Assert.True(states.Descend(0, 1, player: 1, at: 17));
        states.Advance(badTime);
        Assert.Equal(ExtractionState.Ready, states.Get(0).State);

        // Descend completes at 18, doors close at 20.
        states.Advance(20);
        Assert.Equal(ExtractionState.Closed, states.Get(0).State);
        Assert.NotNull(states.Departure(0));
    }
}
