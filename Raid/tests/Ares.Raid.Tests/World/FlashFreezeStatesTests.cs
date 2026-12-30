using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The flash freezes over time, on a made-up map with three areas.</summary>
public sealed class FlashFreezeStatesTests
{
    private const string Cell = "Cell";
    private const double Start = 1000;
    private const double Warning = 10;

    // Each comes 100 s after the raid starts or 50 s after the one before, and lasts 20 s.
    private const double First = Start + 100;
    private const double FirstEnd = First + 20;
    private const double Second = FirstEnd + 50;

    [Fact]
    public void One_comes_and_goes_and_then_another_area_has_its_turn()
    {
        FlashFreezeStates freezes = Raid(out _);
        Assert.Equal(new FlashFreezeView(null, 0, FlashFreezeClasses.NotEndedTimestamp), freezes.View);
        Advance(freezes, Start);
        Advance(freezes, First - 0.1);
        Assert.Null(freezes.View.Area);

        // Each change has its exact time, whenever the raid gets to it.
        Advance(freezes, First + 0.2);
        int first = Assert.NotNull(freezes.View.Area);
        Assert.Equal(new FlashFreezeView(first, First, FlashFreezeClasses.NotEndedTimestamp), freezes.View);
        Advance(freezes, FirstEnd + 0.1);
        Assert.Equal(new FlashFreezeView(null, First, FirstEnd), freezes.View);

        Advance(freezes, Second);
        int second = Assert.NotNull(freezes.View.Area);
        Assert.NotEqual(first, second);
        Assert.Equal((Second, FirstEnd), (freezes.View.StartedAt, freezes.View.EndedAt));
    }

    [Fact]
    public void A_raid_gets_its_number_of_them_over_areas_that_take_turns()
    {
        FlashFreezeStates freezes = Raid(out _);
        List<int> areas = [];
        int? over = null;
        for (int second = 0; second <= 1000; second++)
        {
            Advance(freezes, Start + second);
            if (freezes.View.Area is { } area && over is null)
            {
                areas.Add(area);
            }

            over = freezes.View.Area;
        }

        // Four of them over three areas: only the fourth comes back to one.
        Assert.Equal(4, areas.Count);
        Assert.Equal([0, 1, 2], areas.Take(3).Order());
        Assert.Equal(areas[0], areas[3]);
        Assert.Null(over);
    }

    [Fact]
    public void Its_shelter_opens_before_it_and_the_lamp_there_is_on_until_its_end()
    {
        FlashFreezeStates freezes = Raid(out DoorStates doors);
        Advance(freezes, Start);
        Advance(freezes, First - Warning - 0.1);
        Assert.Equal(0, Open());
        Advance(freezes, First - Warning);
        Assert.Equal(1, Open());
        Assert.Equal(0, Lit());

        Advance(freezes, First - Warning + FlashFreezeClasses.LampDelaySeconds);
        Assert.Equal(1, Lit());
        Assert.Null(freezes.View.Area);
        Advance(freezes, First);
        int area = Assert.NotNull(freezes.View.Area);
        Assert.True(freezes.Lit(area));
        Assert.Equal(DoorPowerState.Powered, doors.Get(area).State.Power);

        // The lamp goes out with it; the door stays open.
        Advance(freezes, FirstEnd);
        Assert.Equal((1, 0), (Open(), Lit()));
        return;

        int Lit() => Enumerable.Range(0, freezes.Lamps).Count(freezes.Lit);

        int Open()
        {
            doors.Advance(Start);
            return Enumerable.Range(0, 3).Count(door => doors.Get(door).State.Open != DoorOpenState.Closed);
        }
    }

    [Fact]
    public void Without_a_warning_the_shelter_opens_as_it_starts()
    {
        FlashFreezeStates freezes = Raid(out DoorStates doors, warning: 0);
        Advance(freezes, Start);
        Advance(freezes, First - 0.1);
        Assert.All(Enumerable.Range(0, 3), door => Assert.Equal(DoorPowerState.Unpowered, doors.Get(door).State.Power));
        Advance(freezes, First);
        Assert.Equal(DoorPowerState.Powered, doors.Get(Assert.NotNull(freezes.View.Area)).State.Power);
        Assert.False(freezes.Lit(freezes.View.Area!.Value));
        Advance(freezes, First + FlashFreezeClasses.LampDelaySeconds);
        Assert.True(freezes.Lit(freezes.View.Area!.Value));
    }

    [Fact]
    public void Only_its_area_is_in_it()
    {
        FlashFreezeStates freezes = Raid(out _);
        Advance(freezes, Start);
        Assert.All(Design().Areas, area => Assert.False(freezes.Over(area.Center)));
        Advance(freezes, First);
        Vector3D center = Design().Areas[Assert.NotNull(freezes.View.Area)].Center;
        Assert.Single(Design().Areas, area => freezes.Over(area.Center));

        // An upright capsule: 1,000 wide, 3,000 high.
        Assert.True(freezes.Over(center with { X = center.X + 999 }));
        Assert.False(freezes.Over(center with { X = center.X + 1001 }));
        Assert.True(freezes.Over(center with { Z = center.Z + 2999 }));
        Assert.False(freezes.Over(center with { X = center.X + 900, Z = center.Z + 2900 }));
    }

    [Fact]
    public void A_shelter_without_its_door_is_refused()
    {
        FlashFreezes design = Design();
        Assert.Throws<WorldPreparationException>(() => new FlashFreezeStates(design, Warning, [], new DoorStates([], []), 1));
    }

    [Fact]
    public void A_raid_that_starts_as_if_it_had_already_run_has_had_the_earlier_ones()
    {
        FlashFreezeStates freezes = Raid(out _);
        Advance(freezes, Second + 1);
        Assert.NotNull(freezes.View.Area);
        Assert.Equal((Second, FirstEnd), (freezes.View.StartedAt, freezes.View.EndedAt));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_do_not_poison_flash_freeze_schedule(double badTime)
    {
        FlashFreezeStates freezes = Raid(out _);
        freezes.Advance(badTime, 0);
        freezes.Advance(Start, badTime);
        Assert.Null(freezes.View.Area);
        Assert.Equal(0, freezes.View.StartedAt);

        // Subsequent valid advances still schedule and start the first flash freeze normally.
        Advance(freezes, Start);
        Advance(freezes, First + 0.1);
        Assert.NotNull(freezes.View.Area);
        Assert.Equal(First, freezes.View.StartedAt);
    }

    // The raid started at Start.
    private static void Advance(FlashFreezeStates freezes, double world) => freezes.Advance(world, world - Start);

    private static FlashFreezeStates Raid(out DoorStates doors, double warning = Warning)
    {
        DoorPlacement[] placements = [.. Enumerable.Range(0, 3).Select(index => new DoorPlacement(Cell, $"Door{index}") { StartAsPowered = false })];
        doors = new DoorStates(placements, []);
        return new FlashFreezeStates(Design(), warning, [.. placements], doors, 1);
    }

    private static FlashFreezes Design() => new(null, Cell, "Freeze", new NumberRange(100, 100), new NumberRange(20, 20), new NumberRange(50, 50), 4, 4, new ColdExposure(),
    [
        .. Enumerable.Range(0, 3).Select(index => new FlashFreezeArea(Cell, $"Area{index}", new Vector3D(10_000 * index, 0, 0), 1000, 3000,
            [new PoweredDoor(Cell, $"Door{index}", true)], [new FlashFreezeLamp(Cell, $"Lamp{index}")])),
    ]);
}
