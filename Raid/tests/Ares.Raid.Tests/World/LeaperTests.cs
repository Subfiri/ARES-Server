using System.Numerics;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>A Leaper on a floor among scripted players, through the raid's ARCs.</summary>
public sealed class LeaperTests
{
    private const ulong Target = WalkerYard.Target;
    private const double FloorHeight = WalkerYard.FloorHeight;
    private static readonly AbilityStates s_wave = LeaperArc.Class.Shockwaves[0].States;
    private static readonly AbilityStates s_jump = LeaperArc.Class.Jumps[0].States;

    [Fact]
    public void It_notices_a_player_in_front_of_it()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(1500);
        yard.Until(() => yard.Arcs.Perception(yard.Arc).Alertness == ArcAiState.Combat, 15);
        Assert.Equal(Target, yard.Arcs.Perception(yard.Arc).Target);
    }

    [Fact]
    public void In_combat_it_does_not_see_a_player_who_got_behind_it()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(1500);
        yard.Until(() => yard.Arcs.Perception(yard.Arc) is { Alertness: ArcAiState.Combat, TargetVisible: true }, 15);
        yard.Players.Clear();
        yard.Player(yard.Pose.Location.X - WalkerYard.Place.X - 1500);
        yard.Run(0.4);
        Assert.False(yard.Arcs.Perception(yard.Arc).TargetVisible);
    }

    [Fact]
    public void It_jumps_at_a_player_and_hurts_them_where_it_lands()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(2000);
        yard.Fight();
        yard.Until(() => yard.States().Contains(s_jump.Active), 6);
        yard.Until(() => yard.Height > 400, 2);
        Assert.Empty(yard.Blasts);

        yard.Until(() => yard.Blasts.Count > 0, 4);
        ArcBlastLanding hit = Assert.Single(yard.Blasts);
        Assert.Equal((yard.Arc.Index, Target), (hit.Arc.Index, hit.Player.Target));
        Assert.True(hit.Player.Hit.Damage.Sum(part => part.Amount) > 0);
        Assert.InRange(yard.Distance(2000), 0, 450);

        // It stands on its legs again, and waits before it jumps once more.
        yard.Run(2);
        Assert.InRange(yard.Height, 60, 200);
        Assert.Contains(yard.Arcs.DamageEvents, entry => entry.Name == ArcShockwavesAndJumps.JumpEventName && entry.Entry.Contains("reaching 1 players", StringComparison.Ordinal));
        Assert.Equal(1, yard.States().Count(state => state == s_jump.Active));
    }

    [Fact]
    public void A_player_who_runs_from_under_its_jump_is_not_hurt()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(2000);
        yard.Fight();
        yard.Until(() => yard.States().Contains(s_jump.Active), 6);
        yard.Players.Clear();
        yard.Player(2000, 1500);
        yard.Until(() => yard.States().Contains(s_jump.WindDown), 5);
        Assert.Empty(yard.Blasts);
    }

    [Fact]
    public void Below_a_roof_it_walks_to_its_target_instead()
    {
        // Its jump would take it five metres up.
        WalkerYard yard = Yard((new Vector3D(101000, 100000, FloorHeight + 560), new Vector3(3000, 3000, 20)));
        yard.Run(1);
        yard.Player(2000);
        yard.Fight();
        yard.Run(4);
        Assert.DoesNotContain(s_jump.WindUp, yard.States());
        Assert.True(yard.Distance(2000) < 1700);
    }

    [Fact]
    public void Beside_a_player_it_stops_and_lets_out_a_shockwave()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(300);
        yard.Fight();
        yard.Until(() => yard.States().Contains(s_wave.WindUp), 3);
        double wound = yard.Now;
        yard.Run(1);
        Assert.InRange(ArcRoutes.Distance(default, yard.Pose.Velocity), 0, 60);
        yard.Until(() => yard.Blasts.Count > 0, 4);
        Assert.InRange(yard.Now - wound, 2.4, 2.7);
        Assert.Contains(yard.Arcs.DamageEvents, entry => entry.Name == ArcShockwavesAndJumps.ShockwaveEventName);
        Assert.False(yard.Arcs.IsWreck(yard.Arc));

        // It does not jump right after.
        yard.Players.Clear();
        yard.Player(1500);
        yard.Run(3);
        Assert.DoesNotContain(s_jump.WindUp, yard.States());
    }

    [Fact]
    public void Shot_down_while_it_winds_up_it_lets_out_nothing()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(300);
        yard.Fight();
        yard.Until(() => yard.States().Contains(s_wave.WindUp), 3);
        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Run(5);
        Assert.Empty(yard.Blasts);
        Assert.True(yard.Arcs.IsWreck(yard.Arc));
        Assert.True(yard.Arcs.WreckAtRest(yard.Arc));
    }

    [Fact]
    public void Stunned_it_stands_still_and_lets_out_nothing_until_that_is_over()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(300);
        yard.Fight();
        yard.Until(() => yard.States().Contains(s_wave.WindUp), 3);
        Assert.True(yard.Arcs.Stun(yard.Arc, yard.Now + 7, 0.3));
        yard.Run(1);
        Vector3D stopped = yard.Pose.Location;
        int told = yard.States().Count;
        yard.Run(5.5);
        Assert.InRange(ArcRoutes.Distance(stopped, yard.Pose.Location), 0, 10);
        Assert.Equal(told, yard.States().Count);
        Assert.Empty(yard.Blasts);

        yard.Until(() => yard.Blasts.Count > 0, 15);
        Assert.False(yard.Arcs.IsStunned(yard.Arc));
    }

    [Fact]
    public void Stunned_in_the_air_it_comes_down_and_stays_there()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(2000);
        yard.Fight();
        yard.Until(() => yard.Height > 400, 8);
        Assert.True(yard.Arcs.Stun(yard.Arc, yard.Now + 7, 0.3));
        yard.Run(3);
        Vector3D landed = yard.Pose.Location;
        Assert.InRange(yard.Height, 0, 200);
        yard.Run(3.5);
        Assert.InRange(ArcRoutes.Distance(landed, yard.Pose.Location), 0, 10);
        Assert.False(yard.Arcs.IsWreck(yard.Arc));
    }

    [Fact]
    public void One_that_loses_its_target_before_it_jumps_stays_where_it_is()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(2000);
        yard.Fight();
        yard.Until(() => yard.States().Contains(s_jump.WindUp), 6);
        yard.Players.Clear();
        Assert.True(yard.Arcs.ForceAlertness(yard.Arc, new ArcForcedAlertness(ArcAiState.Idle, 0)));
        yard.Until(() => yard.States().Contains(s_jump.Failure), 5);
        yard.Run(1);
        Assert.InRange(yard.Height, 60, 200);
    }

    [Fact]
    public void Shot_down_in_the_air_it_falls_to_the_floor()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(2000);
        yard.Fight();
        yard.Until(() => yard.Height > 400, 8);
        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Run(8);
        Assert.Empty(yard.Blasts);
        Assert.True(yard.Arcs.WreckAtRest(yard.Arc));
        Assert.InRange(yard.Height, 0, 120);

        // Clients show its body and its core only where they are told these are.
        IReadOnlyList<ArcPartPose> parts = ArcPartPoses.FromValue(yard.Arcs.State(yard.Arc)[LeaperArc.PartPosesSlot].Value).Parts;
        Assert.InRange(ArcRoutes.Distance(yard.Pose.Location, Assert.Single(parts, part => part.PartId == LeaperArc.FramePartId).Location), 0, 2);
        Vector3D core = Assert.Single(parts, part => part.PartId == LeaperArc.CorePartId).Location;
        Assert.InRange(core.Z - WalkerYard.FloorHeight, 0, 120);
        Assert.InRange(ArcRoutes.Distance(core, yard.Arcs.WreckLocation(yard.Arc, 0)), 0, 2);
    }

    [Fact]
    public void Shut_in_it_jumps_to_get_free_and_at_last_blows_itself_up()
    {
        // No way leads out to its route, and walls and a roof keep its jumps in.
        const float Room = 450;
        const float High = (float)FloorHeight + 400;
        WalkerYard yard = new(
            Arcs.Leaper,
            shutIn: true,
            (new Vector3D(100000 + Room, 100000, High), new Vector3(20, Room, 400)),
            (new Vector3D(100000 - Room, 100000, High), new Vector3(20, Room, 400)),
            (new Vector3D(100000, 100000 + Room, High), new Vector3(Room, 20, 400)),
            (new Vector3D(100000, 100000 - Room, High), new Vector3(Room, 20, 400)),
            (new Vector3D(100000, 100000, FloorHeight + 800), new Vector3(Room, Room, 20)));

        // Near enough to keep it awake, too far to be seen.
        yard.Player(15000);
        yard.Until(() => yard.States().Contains(s_jump.Active), 20);
        yard.Until(() => yard.Arcs.IsWreck(yard.Arc), 90);
        Assert.InRange(yard.States().Count(state => state == s_jump.Active), 3, 4);
        Assert.InRange(yard.Pose.Location.X, 100000 - Room, 100000 + Room);
        Assert.InRange(yard.Pose.Location.Y, 100000 - Room, 100000 + Room);
    }

    [Fact]
    public void Beside_a_comet_that_spawned_below_it_neither_is_pushed_through_the_floor()
    {
        WalkerYard yard = Yard();
        WorldArc comet = yard.Arcs.Spawn(Arcs.Comet, WalkerYard.Place with { Z = FloorHeight + 60 }, default)!;
        yard.Run(5);
        Assert.InRange(yard.Arcs.Pose(comet).Location.Z, FloorHeight + 40, FloorHeight + 80);
        Assert.InRange(yard.Height, 60, 200);
    }

    [Fact]
    public void Others_are_not_pushed_away_from_where_it_was()
    {
        WalkerYard yard = Yard();
        yard.Player(9000);
        yard.Fight();
        yard.Until(() => yard.Distance(0) > 1500, 10);

        WorldArc comet = yard.Arcs.Spawn(Arcs.Comet, WalkerYard.Place with { Z = FloorHeight + 60 }, default)!;
        yard.Run(1);

        Vector3D at = yard.Arcs.Pose(comet).Location;
        Assert.InRange(double.Hypot(at.X - WalkerYard.Place.X, at.Y - WalkerYard.Place.Y), 0, 20);
    }

    private static WalkerYard Yard(params (Vector3D At, Vector3 Half)[] walls) => new(Arcs.Leaper, shutIn: false, walls);
}
