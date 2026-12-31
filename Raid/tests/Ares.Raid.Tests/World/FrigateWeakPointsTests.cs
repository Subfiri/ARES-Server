using Ares.Common.Maps;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>What happens to the weak points and panels of a made-up Frigate.</summary>
public sealed class FrigateWeakPointsTests
{
    internal const double Health = 200;
    internal const double Seconds = 1;
    internal const string Door = "Door_0";
    internal const string Panel = "Panel_0";
    private const string OtherPanel = "Panel_1";

    // The weak points by index: two of the door, that of each panel, of which the second starts hidden. That of the fan has none.
    internal const int First = 0;
    internal const int Second = 1;
    internal const int Lid = 2;
    internal const int Later = 3;

    private readonly List<(string Actor, MovablePlatformState State)> _shown = [];
    private readonly FrigateWeakPoints _points;
    private readonly IArrivalParts _parts;

    public FrigateWeakPointsTests()
    {
        _points = new FrigateWeakPoints(Design, place => place, (actor, state) => _shown.Add((actor, state)));
        _parts = _points;
    }

    /// <summary>The ship of <see cref="FrigateDeviceStatesTests.Design"/> with weak points, one of them of a fan.</summary>
    internal static FrigateDevices Design { get; } = FrigateDeviceStatesTests.Design with
    {
        States = [.. FrigateDeviceStatesTests.Design.States, Panel, OtherPanel],
        WeakPoints =
        [
            new FrigateWeakPoint("Fan", new Vector3D(-3000, 0, 100), Health, null, StartsHidden: false),
            new FrigateWeakPoint("First", new Vector3D(-1000, 0, 100), Health, Door, StartsHidden: false),
            new FrigateWeakPoint("Second", new Vector3D(-1000, 500, 100), Health, Door, StartsHidden: false),
            new FrigateWeakPoint("Lid", new Vector3D(-1000, 1000, 100), Health, Panel, StartsHidden: false),
            new FrigateWeakPoint("Later", new Vector3D(-1000, 1500, 100), Health, OtherPanel, StartsHidden: true),
        ],
        Panels = [new FrigatePanel(Panel, Seconds), new FrigatePanel(OtherPanel, Seconds)],
    };

    [Fact]
    public void Those_of_the_fans_are_left_out()
    {
        Assert.Equal(["First", "Second", "Lid", "Later"], _points.Design.Select(point => point.Actor));
        Assert.Null(_parts.Find("Fan"));
    }

    [Fact]
    public void One_takes_damage_until_it_is_destroyed_and_out_of_the_way()
    {
        Assert.False(_points.Hurt(First, 0, 0));
        Assert.False(_points.Hurt(First, Health - 1, 0));
        Assert.Equal((1, default, true), (_points.Health(First), _points.View(First), _parts.Stands(First, DoorPartKind.Breakable)));
        Assert.Empty(_parts.TakeGone());

        Assert.True(_points.Hurt(First, 5, 0));
        Assert.Equal((0, new FrigateWeakPointView(false, false, true), false), (_points.Health(First), _points.View(First), _parts.Stands(First, DoorPartKind.Breakable)));
        Assert.Equal([(First, DoorPartKind.Breakable)], _parts.TakeGone());
        Assert.Empty(_parts.TakeGone());

        // It is destroyed only once, and no panel cares.
        Assert.False(_points.Hurt(First, 5, 0));
        Assert.Empty(_shown);
        Assert.Equal("panels=0 hurt=First:0", _points.Describe());
    }

    [Fact]
    public void A_panel_opens_for_good_with_the_end_of_its_weak_point()
    {
        int panel = _parts.Find(Panel)!.Value;
        Assert.Equal((MovablePlatformState.Start, true, false), Now());
        Assert.True(_points.Hurt(Lid, Health, 100));
        Assert.Equal([(Panel, MovablePlatformState.MovingToEnd)], _shown);
        _points.Advance(100 + (0.4 * Seconds));
        Assert.Equal((MovablePlatformState.MovingToEnd, true, false), Now());
        Assert.Equal([(Lid, DoorPartKind.Breakable)], _parts.TakeGone());
        _points.Advance(100 + (0.5 * Seconds));
        Assert.Equal((MovablePlatformState.MovingToEnd, false, true), Now());
        Assert.Equal([(panel, DoorPartKind.ClosedLeaf)], _parts.TakeGone());
        _points.Advance(100 + Seconds);
        _points.Advance(200);
        Assert.Equal((MovablePlatformState.End, false, true), Now());
        Assert.Equal([(Panel, MovablePlatformState.MovingToEnd), (Panel, MovablePlatformState.End)], _shown);
        Assert.Equal((MovablePlatformState.Start, null), (_points.Panel(OtherPanel), _points.Panel("Lid")));
        return;

        (MovablePlatformState? State, bool Shut, bool Aside) Now() =>
            (_points.Panel(Panel), _parts.Stands(panel, DoorPartKind.ClosedLeaf), _parts.Stands(panel, DoorPartKind.OpenLeaf));
    }

    [Fact]
    public void A_hidden_one_is_in_the_way_and_takes_no_damage_until_it_shows()
    {
        Assert.Equal(new FrigateWeakPointView(true, false, false), _points.View(Later));
        Assert.True(_parts.Stands(Later, DoorPartKind.Breakable));
        Assert.False(_points.Hurt(Later, Health, 0));
        Assert.Equal(Health, _points.Health(Later));

        _points.Reveal(Later);
        Assert.Equal(new FrigateWeakPointView(false, true, false), _points.View(Later));
        Assert.True(_points.Hurt(Later, Health, 0));
        Assert.Equal(MovablePlatformState.MovingToEnd, _points.Panel(OtherPanel));
    }
}
