using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Tests for <see cref="ExtractionPoint.Contains(Vector3D, double)"/> downed-player lift bounds.</summary>
public sealed class ExtractionPointBoundsTests
{
    private static ExtractionPoint CreateLiftPoint()
    {
        ExtractionSettings settings = new(
            SummonHoldSeconds: 1,
            ExtractionHoldSeconds: 1,
            ShutdownMaxExtractionSeconds: 60);
        ExtractionPointModel model = new(
            ExtractionPointKind.Elevator,
            "Elevator",
            "Settings",
            settings,
            ZoneHalfExtent: new Vector3D(200, 200, 150),
            ZoneLocation: new Vector3D(0, 0, 150),
            ZoneRotation: new Rotator(0, 0, 0),
            NoHoldStartedTime: 0,
            NoExtractionStartedTime: 0,
            DoorsSeconds: 2,
            ArrivalSeconds: 5,
            Fan: null,
            Buttons: []);
        ExtractionPointPlacement placement = new(
            ExtractionPointKind.Elevator,
            "/Game/Map/Cell",
            "Lift_01",
            "DA_Lift",
            "Title",
            "Desc",
            "Tag",
            new Vector3D(0, 0, 0),
            new Rotator(0, 0, 0));
        return new ExtractionPoint(Index: 0, Guid: 1, Buttons: [], Animations: [], placement, model);
    }

    [Fact]
    public void Standing_bounds_exclude_positions_below_the_lift_floor()
    {
        ExtractionPoint lift = CreateLiftPoint();

        Assert.True(lift.Contains(new Vector3D(0, 0, 0)));
        Assert.False(lift.Contains(new Vector3D(0, 0, -50)));
    }

    [Fact]
    public void Downed_tolerance_keeps_slightly_dropped_players_inside_lift_bounds()
    {
        ExtractionPoint lift = CreateLiftPoint();

        Assert.True(lift.Contains(new Vector3D(0, 0, -80), ExtractionPoint.DownedBottomToleranceCm));
        Assert.True(lift.Contains(new Vector3D(0, 0, -100), ExtractionPoint.DownedBottomToleranceCm));
        Assert.False(lift.Contains(new Vector3D(0, 0, -101), ExtractionPoint.DownedBottomToleranceCm));
    }

    [Fact]
    public void Downed_tolerance_does_not_expand_horizontal_or_top_bounds()
    {
        ExtractionPoint lift = CreateLiftPoint();

        Assert.False(lift.Contains(new Vector3D(205, 0, -20), ExtractionPoint.DownedBottomToleranceCm));
        Assert.False(lift.Contains(new Vector3D(0, 0, 305), ExtractionPoint.DownedBottomToleranceCm));
    }
}
