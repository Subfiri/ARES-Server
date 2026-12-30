using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The doors aboard the Frigate over time, on a made-up ship.</summary>
public sealed class FrigateDoorsTests
{
    private const string Plain = "Plain";
    private const string Unpowered = "Unpowered";
    private const string Guarded = "Guarded";
    private const string Lasting = "Lasting";
    private const double Seconds = 2;

    // Which doors a raider is near, and whose way they are in.
    private readonly HashSet<string> _near = [];
    private readonly HashSet<string> _inTheWay = [];
    private readonly FrigateDoors _doors;

    public FrigateDoorsTests()
    {
        FrigateDoor[] doors = [Door(Plain, 0), Door(Unpowered, 1, powered: false), Door(Guarded, 2, weakPoints: ["One", "Two"]), Door(Lasting, 3, staysOpen: true)];
        _doors = new FrigateDoors(doors, box => _near.Contains(doors[(int)box.Center.X].Door.Actor), stop => _inTheWay.Contains(doors[(int)stop.Box.Center.X].Door.Actor));
    }

    [Fact]
    public void A_door_opens_for_a_raider_and_closes_behind_them()
    {
        Assert.Equal((DoorOpenState.Closed, true, false), Shown(Plain));
        _doors.Advance(100);
        Assert.Equal((DoorOpenState.Closed, true, false), Shown(Plain));
        _near.Add(Plain);
        _doors.Advance(101);
        Assert.Equal((DoorOpenState.Opening, true, false), Shown(Plain));
        _doors.Advance(101 + (Seconds / 2));
        Assert.Equal((DoorOpenState.Opening, false, true), Shown(Plain));
        Assert.Equal((0, DoorPartKind.ClosedLeaf), Assert.Single(_doors.TakeGone()));
        _doors.Advance(101 + Seconds);
        _doors.Advance(120);
        Assert.Equal((DoorOpenState.Open, false, true), Shown(Plain));
        int revision = _doors.Get(0).Revision;

        _near.Clear();
        _doors.Advance(121);
        _doors.Advance(121 + Seconds);
        Assert.Equal((DoorOpenState.Closed, true, false), Shown(Plain));
        Assert.True(_doors.Get(0).Revision > revision);
    }

    [Fact]
    public void A_door_stays_open_while_someone_stands_in_it()
    {
        _near.Add(Plain);
        _doors.Advance(100);
        _doors.Advance(100 + Seconds);
        _near.Clear();
        _inTheWay.Add(Plain);
        int revision = _doors.Get(0).Revision;
        for (double now = 103; now < 110; now += 0.1)
        {
            _doors.Advance(now);
        }

        Assert.Equal((DoorOpenState.Open, revision), (_doors.Get(0).State.Open, _doors.Get(0).Revision));
        _inTheWay.Clear();
        _doors.Advance(110);
        Assert.Equal(DoorOpenState.Closing, _doors.Get(0).State.Open);
    }

    [Fact]
    public void A_door_without_power_opens_as_well()
    {
        _near.Add(Unpowered);
        _doors.Advance(100);
        Assert.Equal((DoorOpenState.Opening, DoorPowerState.Unpowered), (_doors.Get(1).State.Open, _doors.Get(1).State.Power));
        _near.Clear();
        _doors.Advance(100 + Seconds);
        _doors.Advance(100 + Seconds + 0.1);
        Assert.Equal((DoorOpenState.Closing, DoorPowerState.Unpowered), (_doors.Get(1).State.Open, _doors.Get(1).State.Power));
    }

    [Fact]
    public void A_door_with_weak_points_waits_until_all_of_them_are_destroyed()
    {
        _near.Add(Guarded);
        _doors.DestroyWeakPoint("One");
        _doors.DestroyWeakPoint("One");
        _doors.DestroyWeakPoint("Three");
        _doors.Advance(100);
        Assert.Equal(DoorOpenState.Closed, _doors.Get(2).State.Open);
        _doors.DestroyWeakPoint("Two");
        _doors.Advance(101);
        Assert.Equal(DoorOpenState.Opening, _doors.Get(2).State.Open);
    }

    private (DoorOpenState Open, bool Shut, bool Aside) Shown(string actor)
    {
        int index = _doors.Find(actor)!.Value;
        return (_doors.Get(index).State.Open, _doors.Stands(index, DoorPartKind.ClosedLeaf), _doors.Stands(index, DoorPartKind.OpenLeaf));
    }

    [Fact]
    public void Some_doors_stay_open_for_good()
    {
        _near.Add(Lasting);
        _doors.Advance(100);
        _doors.Advance(100 + Seconds);
        _near.Clear();
        _doors.Advance(110);
        _doors.Advance(120);
        Assert.Equal((DoorOpenState.Open, false, true), Shown(Lasting));
    }

    [Fact]
    public void The_gate_opens_for_good_once_it_has_power_and_for_nobody_before()
    {
        HashSet<string> powered = [];
        List<DoorState> shown = [];
        FrigateDoors gate = new([Door("Gate", 0, powered: false, staysOpen: true) with { Sensors = [], OpensWithPower = true }], _ => true, _ => false)
        {
            HasPower = powered.Contains,
            Show = (_, state) => shown.Add(state),
        };
        gate.Advance(100);
        Assert.Empty(shown);
        powered.Add("Gate");
        gate.Advance(101);
        Assert.Equal((DoorOpenState.Opening, DoorPowerState.Powered), (shown[^1].Open, shown[^1].Power));
        gate.Advance(101 + Seconds);
        gate.Advance(200);
        Assert.Equal((DoorOpenState.Open, DoorPowerState.Powered), (shown[^1].Open, shown[^1].Power));
        Assert.Equal((false, true), (gate.Stands(0, DoorPartKind.ClosedLeaf), gate.Stands(0, DoorPartKind.OpenLeaf)));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Advance_ignores_non_finite_now(double badNow)
    {
        int revision = _doors.Get(0).Revision;
        _near.Add(Plain);

        _doors.Advance(badNow);
        Assert.Equal((DoorOpenState.Closed, revision), (_doors.Get(0).State.Open, _doors.Get(0).Revision));

        _doors.Advance(100);
        Assert.Equal(DoorOpenState.Opening, _doors.Get(0).State.Open);
    }

    /// <summary>Clients are told of each by its name, and the way through it is open or shut with its bodies.</summary>
    [RealDataFact]
    public void Each_door_of_the_game_has_a_state_and_a_leaf_for_open_and_shut()
    {
        FrigateArrival frigate = RealGameData.Data.MapConditions["Frigate"].Frigate!;
        Assert.SkipWhen(frigate.Doors is null, "The game data was extracted before it had the doors aboard the Frigate");
        MapCollision ship = MapCollisionLoader.LoadArrivals(RealGameData.Directory!, out string? problem) ?? throw new InvalidOperationException(problem);
        HashSet<(string, DoorPartKind)> parts = [.. ship.DoorParts.Select(part => (part.Door, part.Kind))];
        HashSet<string> states = [.. frigate.Devices!.Doors.Select(door => door.Actor)];
        Assert.All(frigate.Doors.Select(door => door.Door.Actor), door => Assert.Equal((true, true, true),
            (states.Contains(door), parts.Contains((door, DoorPartKind.ClosedLeaf)), parts.Contains((door, DoorPartKind.OpenLeaf)))));
    }

    [Fact]
    public void Synthetic_frigate_door_tracks_powered_weak_points_and_stays_open_flags()
    {
        FrigateDoor latch = Door("Door_A", 0, powered: true, staysOpen: true);
        FrigateDoor guarded = Door("Door_B", 1, powered: false, weakPoints: ["WP_1"]);

        Assert.True(latch.Door.StartAsPowered);
        Assert.True(latch.StaysOpen);
        Assert.Equal(Seconds, latch.Door.OpeningSeconds);
        Assert.Empty(latch.WeakPoints);

        Assert.False(guarded.Door.StartAsPowered);
        Assert.False(guarded.StaysOpen);
        Assert.Equal(["WP_1"], guarded.WeakPoints);
        Assert.NotNull(guarded.Door.StopsClosing);
    }

    private static FrigateDoor Door(string actor, int index, bool powered = true, IReadOnlyList<string>? weakPoints = null, bool staysOpen = false)
    {
        TriggerBox box = new(new Vector3D(index, 0, 0), default, new Vector3D(100, 100, 100));
        return new FrigateDoor(new DoorPlacement("Ship", actor) { StartAsPowered = powered, OpeningSeconds = Seconds, StopsClosing = new DoorStop(box, Arcs: false) }, [box], weakPoints ?? [], staysOpen);
    }
}
