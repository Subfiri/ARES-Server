using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>A Harvester's core, its boxes and its weak points over time, on a made-up map.</summary>
public sealed class HarvesterCoreStatesTests
{
    private const long Player = 42;
    private const long Other = 43;
    private const double Health = 100;
    private const double ButtonSeconds = 1.5;
    private const double Step = 0.1;

    private static readonly DropBox s_drop = new(default, new BunkerInteraction(StandardInteractionType.Press, 0, 0.5, null), ["Carryable.Harvester"], "/Game/Cell.Cell");
    private static readonly string[] s_doors = ["own", "other"];

    /// <summary>A core with two boxes, each with two weak points.</summary>
    internal static HarvesterCore MadeUpCore { get; } = new("Core", HarvesterCoreClasses.DefaultVenting, new HarvesterHeat(default, [], []), 3, [Sector("A"), Sector("B")],
        [new HarvesterCoreContainer("Loot", "Items", new Vector3D(0, 0, 100), default, 0.2, "Loot.Core", 4)]);

    [Fact]
    public void It_vents_again_and_again_and_gets_hotter()
    {
        Raid raid = new();
        HarvesterVenting venting = MadeUpCore.Venting;
        raid.Run(venting.IdleSeconds - 1);
        Assert.Equal(new HarvesterCoreView(HarvesterCoreState.Idle, venting.Heat, venting.Baseline), raid.Core.View);

        raid.Run(2);
        Assert.Equal(HarvesterCoreState.VentingPrep, raid.Core.State);
        Assert.Equal(DoorOpenState.Closed, raid.Doors.Get(0).State.Open);
        raid.Run(venting.WarningSeconds);
        Assert.Equal(HarvesterCoreState.Venting, raid.Core.State);
        raid.Run(venting.Seconds);
        Assert.Equal((HarvesterCoreState.Idle, 1), (raid.Core.State, raid.Core.Ventings));
        Assert.Equal((venting.HeatOf(1), venting.BaselineOf(1)), (raid.Core.View.Heat, raid.Core.View.Baseline));

        raid.Run(venting.IdleSeconds + venting.WarningSeconds);
        Assert.Equal(HarvesterCoreState.Venting, raid.Core.State);
        Assert.Equal((venting.MaxHeat, venting.MaxBaseline), (venting.HeatOf(1000), venting.BaselineOf(1000)));
    }

    [Fact]
    public void Its_doors_are_open_while_it_vents()
    {
        Raid raid = new();
        raid.Run(MadeUpCore.Venting.IdleSeconds + MadeUpCore.Venting.WarningSeconds - 1);
        Assert.NotNull(raid.Doors.StartHold(0, 42, true, raid.Now));
        raid.Run(2);
        Assert.Equal((false, DoorOpenState.Opening), (raid.Doors.Holding(0), raid.Doors.Get(0).State.Open));
        Assert.Equal(DoorOpenState.Closed, raid.Doors.Get(1).State.Open);

        // Longer than the door stays open by itself.
        raid.Run(MadeUpCore.Venting.Seconds - 1.5);
        Assert.Equal((HarvesterCoreState.Venting, DoorOpenState.Open), (raid.Core.State, raid.Doors.Get(0).State.Open));
        raid.Run(1);
        Assert.Equal((HarvesterCoreState.Idle, DoorOpenState.Closing), (raid.Core.State, raid.Doors.Get(0).State.Open));
        raid.Run(10);
        Assert.Equal(DoorOpenState.Closed, raid.Doors.Get(0).State.Open);
    }

    [Fact]
    public void A_box_opens_takes_a_cell_and_keeps_it()
    {
        Raid raid = new();
        Assert.False(raid.Core.Hold(0, HarvesterBoxUse.Drop, Player, raid.Now));
        Assert.True(raid.Core.Hold(0, HarvesterBoxUse.Hatch, Player, raid.Now));
        Assert.False(raid.Core.Hold(0, HarvesterBoxUse.Hatch, Other, raid.Now));
        Assert.Equal(CurrentInteractionState.Ongoing, raid.Core.Box(0).Interaction(HarvesterBoxUse.Hatch));
        raid.Run(MadeUpCore.Sectors[0].Box.Button.EndsAt(0) + Step);
        Assert.Equal(new HarvesterBoxView(HarvesterBoxState.Opening), raid.Core.Box(0));
        raid.Run(HarvesterCoreClasses.HatchSeconds + Step);
        Assert.Equal((HarvesterBoxState.Open, CurrentInteractionState.Idle), (raid.Core.Box(0).Hatch, raid.Core.Box(0).Interaction(HarvesterBoxUse.Drop)));

        Assert.True(raid.Core.Hold(0, HarvesterBoxUse.Drop, Other, raid.Now));
        raid.Run(1);
        Assert.Equal([(Other, 0)], raid.Taken);
        Assert.Equal(new HarvesterBoxView(HarvesterBoxState.Closing, Loaded: true), raid.Core.Box(0));
        Assert.Equal(HarvesterCoreState.Stage1, raid.Core.State);
        raid.Run(20);
        Assert.Equal(new HarvesterBoxView(HarvesterBoxState.Loaded, Loaded: true), raid.Core.Box(0));
        Assert.All(Enum.GetValues<HarvesterBoxUse>(), use => Assert.False(raid.Core.Hold(0, use, Player, raid.Now)));
        Assert.Equal(1, raid.Core.Loaded);
    }

    [Fact]
    public void A_box_nobody_fills_closes_but_not_on_the_player_at_it()
    {
        Raid raid = new();
        raid.OpenBox(0);
        raid.Run(MadeUpCore.Sectors[0].Box.OpenSeconds - 0.3);
        Assert.True(raid.Core.Hold(0, HarvesterBoxUse.Drop, Player, raid.Now));
        raid.Run(0.4);
        Assert.Equal(HarvesterBoxState.Open, raid.Core.Box(0).Hatch);
        Assert.True(raid.Core.Release(Player));
        Assert.False(raid.Core.Release(Player));
        raid.Run(Step);
        Assert.Equal(HarvesterBoxState.Closing, raid.Core.Box(0).Hatch);
        raid.Run(HarvesterCoreClasses.HatchSeconds + Step);
        Assert.Equal(new HarvesterBoxView(HarvesterBoxState.Closed), raid.Core.Box(0));
        Assert.Empty(raid.Taken);
    }

    [Fact]
    public void A_box_stays_empty_when_the_cell_left_the_players_hands()
    {
        Raid raid = new() { Carrying = false };
        raid.OpenBox(0);
        Assert.True(raid.Core.Hold(0, HarvesterBoxUse.Drop, Player, raid.Now));
        raid.Run(1);
        Assert.Equal(new HarvesterBoxView(HarvesterBoxState.Open), raid.Core.Box(0));
        Assert.Equal((0, HarvesterCoreState.Idle), (raid.Core.Loaded, raid.Core.State));
    }

    [Fact]
    public void Who_lets_go_of_a_hatch_leaves_it_closed_for_the_others()
    {
        Raid raid = new();
        Assert.True(raid.Core.Hold(1, HarvesterBoxUse.Hatch, Player, raid.Now));
        raid.Run(ButtonSeconds / 2);
        Assert.True(raid.Core.Release(Player));
        raid.Run(ButtonSeconds * 2);
        Assert.Equal(new HarvesterBoxView(HarvesterBoxState.Closed), raid.Core.Box(1));
        Assert.True(raid.Core.Hold(1, HarvesterBoxUse.Hatch, Other, raid.Now));
    }

    [Fact]
    public void Its_weak_points_can_be_shot_once_all_boxes_are_loaded_but_not_while_it_vents()
    {
        Raid raid = new();
        raid.Load(0);
        Assert.False(raid.Core.Hurt(0, Health));
        raid.Load(1);
        Assert.Equal(HarvesterCoreState.Stage3, raid.Core.State);
        Assert.Equal(new HarvesterWeakPointView(Active: true, Destroyed: false), raid.Core.WeakPoint(0));
        Assert.False(raid.Core.Hurt(0, Health / 2));
        Assert.True(raid.Core.Hurt(0, Health / 2));
        Assert.Equal(new HarvesterWeakPointView(Active: false, Destroyed: true), raid.Core.WeakPoint(0));
        Assert.False(raid.Core.Hurt(0, Health));

        raid.Until(HarvesterCoreState.VentingPrep);
        Assert.False(raid.Core.WeakPoint(1).Active);
        Assert.False(raid.Core.Hurt(1, Health));
        raid.Until(HarvesterCoreState.Venting);
        Assert.False(raid.Core.Hurt(1, Health));

        // Clients end the venting in a stage with closed shutters; those open again right after it.
        raid.Until(HarvesterCoreState.Stage2);
        Assert.False(raid.Core.WeakPoint(1).Active);
        raid.Run(1);
        Assert.Equal((HarvesterCoreState.Stage3, 1), (raid.Core.State, raid.Core.Destroyed));
        Assert.True(raid.Core.Hurt(1, Health));
    }

    [Fact]
    public void It_opens_once_all_weak_points_are_destroyed_and_vents_no_more()
    {
        Raid raid = new();
        raid.Load(0);
        raid.Load(1);
        for (int point = 0; point < raid.Core.WeakPoints; point++)
        {
            Assert.Equal(HarvesterCoreState.Stage3, raid.Core.State);
            Assert.True(raid.Core.Hurt(point, Health));
        }

        raid.Run(Step);
        Assert.Equal(HarvesterCoreState.Opening, raid.Core.State);
        raid.Run(MadeUpCore.OpeningSeconds + Step);
        Assert.Equal(HarvesterCoreState.Open, raid.Core.State);
        raid.Run(200);
        Assert.Equal((HarvesterCoreState.Open, 0), (raid.Core.State, raid.Core.Ventings));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_are_ignored(double badTime)
    {
        Raid raid = new();
        Assert.False(raid.Core.Hold(0, HarvesterBoxUse.Hatch, Player, badTime));
        Assert.Null(raid.Core.Box(0).Hold);
        Assert.Equal(CurrentInteractionState.Idle, raid.Core.Box(0).Interaction(HarvesterBoxUse.Hatch));

        Assert.True(raid.Core.Hold(0, HarvesterBoxUse.Hatch, Player, raid.Now));
        raid.Core.Advance(badTime);
        Assert.Equal(HarvesterBoxState.Closed, raid.Core.Box(0).Hatch);
        Assert.Equal(CurrentInteractionState.Ongoing, raid.Core.Box(0).Interaction(HarvesterBoxUse.Hatch));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(0)]
    [InlineData(-50)]
    public void Non_finite_or_non_positive_damage_cannot_poison_or_heal_weak_points(double badDamage)
    {
        Raid raid = new();
        raid.Load(0);
        raid.Load(1);
        Assert.False(raid.Core.Hurt(0, badDamage));
        Assert.Equal(new HarvesterWeakPointView(Active: true, Destroyed: false), raid.Core.WeakPoint(0));
        Assert.True(raid.Core.Hurt(0, Health));
        Assert.Equal(new HarvesterWeakPointView(Active: false, Destroyed: true), raid.Core.WeakPoint(0));
    }

    private static HarvesterSector Sector(string name) => new(
        new HarvesterBox($"Box{name}", default, new BunkerInteraction(StandardInteractionType.Hold, ButtonSeconds, 0.2, null), s_drop, 5),
        [new HarvesterWeakPoint($"Point{name}1", default, Health), new HarvesterWeakPoint($"Point{name}2", default, Health)]);

    // A raid's core and two doors, of which the first is the Harvester's.
    private sealed class Raid
    {
        public Raid()
        {
            DoorHold hold = new(0.2, 3);
            Doors = new DoorStates([.. s_doors.Select(name => new DoorPlacement("cell", name) { Held = new HeldDoor(hold, hold, 1) })], []);
            Core = new HarvesterCoreStates(MadeUpCore, [0], Doors, Take);
            Run(0);
        }

        public HarvesterCoreStates Core { get; }

        public DoorStates Doors { get; }

        public double Now { get; private set; } = 100;

        public bool Carrying { get; init; } = true;

        public List<(long Player, int Box)> Taken { get; } = [];

        public void Run(double seconds)
        {
            Tick();
            for (double end = Now + seconds; Now < end - (Step / 2);)
            {
                Now += Step;
                Tick();
            }
        }

        public void Until(HarvesterCoreState state)
        {
            for (int step = 0; step < 1000 && Core.State != state; step++)
            {
                Run(Step);
            }

            Assert.Equal(state, Core.State);
        }

        public void OpenBox(int box)
        {
            Assert.True(Core.Hold(box, HarvesterBoxUse.Hatch, Player, Now));
            // The button and the hatch each end with the first tick after their time.
            Run(Core.Design(box).Button.EndsAt(0) + HarvesterCoreClasses.HatchSeconds + (2 * Step));
            Assert.Equal(HarvesterBoxState.Open, Core.Box(box).Hatch);
        }

        public void Load(int box)
        {
            OpenBox(box);
            Assert.True(Core.Hold(box, HarvesterBoxUse.Drop, Player, Now));
            Run(1);
            Assert.True(Core.Box(box).Loaded);
        }

        private void Tick()
        {
            Core.Advance(Now);
            Doors.Advance(Now);
        }

        private bool Take(long player, int box)
        {
            if (Carrying)
            {
                Taken.Add((player, box));
            }

            return Carrying;
        }
    }
}
