using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.Tests.World;

public sealed class BulletHitTests
{
    private const int ControllerChannel = 2;
    private const string ComponentPath = "SkeletalMeshStyleComponent_GEN_VARIABLE";
    private const string Rattler = "DA_Item_AssaultRifle_LowTier_01";
    private const string Railgun = "DA_Item_Special_Railgun_01";

    private static readonly NetFieldTable s_table = new(GameReplication.Catalog, BulletProxyCall.ComponentClass);

    [Fact]
    public void A_pawn_hit_on_an_arc_reaches_the_raid_sink_once_committed()
    {
        ScriptedPlayer session = Shooting(Rattler, 1);
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Wasp, session.Member.Spawn.Location, default)!;
        RecordingSink sink = new();
        session.Raid.BulletHits.Sink = sink;
        Vector3D at = new(Math.Round(arc.Location.X), Math.Round(arc.Location.Y), Math.Round(arc.Location.Z));
        HitResult hit = Hit(arc.Guid, at) with
        {
            Component = new NetObjectReference(NetObjectReference.PathGuid, new NetObjectReference(arc.Guid), ComponentPath, 0x1234U),
            BoneName = new NetworkName("Head_01", 0),
        };
        BulletHitReport report = new(FunctionNames.ServerHandleClientHitOnPawn, 1, 19000f, [hit], [new BulletHitActor(hit.HitObject.Actor, arc.Location, 12.5f)]);

        session.ComponentCall(ControllerChannel, session.Player.Controller, BulletProxyCall.ComponentName, Block(report));

        BulletHit landed = Assert.Single(sink.Hits);
        Assert.Equal((session.Member.Id, FunctionNames.ServerHandleClientHitOnPawn, 1, BulletHitTarget.Arc, arc.Guid, 19000f),
            (landed.Shooter, landed.Function, landed.BulletId, landed.Target, landed.Actor, landed.RangeLeft));
        Assert.Equal((Rattler, 1), (landed.Shot!.Firearm, landed.Shot.Number));
        Assert.Same(arc, landed.Arc);
        Assert.Equal((ComponentPath, at, (Vector3D?)arc.Location), (landed.Component, landed.ImpactPoint, landed.ActorLocation));
        Assert.Equal((1, 0, 0, 0, 0), session.Channels.BulletHitCounts);
        Assert.DoesNotContain("path:" + BulletProxyCall.ComponentName, session.Channels.IgnoredCalls.Keys);
        Assert.Contains("arc #0 wasp", Assert.Single(session.Raid.BulletHits.Events), StringComparison.Ordinal);
        Assert.StartsWith($"{session.Member.Id} ", Assert.Single(session.Raid.BulletHits.RawPayloads), StringComparison.Ordinal);
    }

    [Fact]
    public void A_hit_on_a_fireflys_core_whose_bone_has_a_built_in_name_lands()
    {
        ScriptedPlayer session = Shooting(Rattler, 1);
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Firefly, session.Member.Spawn.Location, default)!;
        RecordingSink sink = new();
        session.Raid.BulletHits.Sink = sink;
        HitResult hit = Hit(arc.Guid, arc.Location) with
        {
            Component = new NetObjectReference(NetObjectReference.PathGuid, new NetObjectReference(arc.Guid), ComponentPath, 0x1234U),
            BoneName = new NetworkName("Core", 0),
        };
        BulletHitReport report = new(FunctionNames.ServerHandleClientHitOnPawn, 1, 19000f, [hit], [new BulletHitActor(hit.HitObject.Actor, arc.Location, 12.5f)]);

        session.ComponentCall(ControllerChannel, session.Player.Controller, BulletProxyCall.ComponentName, Block(report));

        BulletHit landed = Assert.Single(sink.Hits);
        Assert.Equal((BulletHitTarget.Arc, arc.Guid, "Core"), (landed.Target, landed.Actor, landed.Hit.BoneName.Text));
    }

    [Fact]
    public void Hits_off_the_arcs_are_sorted_and_undecoded_calls_are_counted_not_rejected()
    {
        ScriptedPlayer session = Shooting(Rattler, 2);
        RecordingSink sink = new();
        session.Raid.BulletHits.Sink = sink;
        Vector3D at = session.Member.Spawn.Location;

        session.ComponentCall(ControllerChannel, session.Player.Controller, BulletProxyCall.ComponentName, Block(new BulletHitReport(FunctionNames.ServerHandleClientHit, 1, 5f, [Hit(0, at)], [])));
        session.ComponentCall(ControllerChannel, session.Player.Controller, BulletProxyCall.ComponentName, Block(new BulletHitReport(FunctionNames.ServerHandleClientHit, 2, 5f, [Hit(0x7FFF0000, at)], [])));
        session.ComponentCall(ControllerChannel, session.Player.Controller, BulletProxyCall.ComponentName, Payload(FunctionNames.ServerHandleClientHit, [0x01], 3));

        Assert.Equal([BulletHitTarget.World, BulletHitTarget.Unresolved], sink.Hits.Select(hit => hit.Target));
        Assert.Equal((0, 0, 1, 1, 1), session.Channels.BulletHitCounts);
        Assert.Contains("undecoded", session.Raid.BulletHits.Events[^1], StringComparison.Ordinal);

        // The log hands each entry out once and keeps none of them.
        Assert.Equal(3, session.Raid.BulletHits.Events.Take().Count);
        Assert.Empty(session.Raid.BulletHits.Events);
        session.ComponentCall(ControllerChannel, session.Player.Controller, BulletProxyCall.ComponentName, Payload(FunctionNames.ServerHandleClientHit, [0x01], 3));
        Assert.Contains("undecoded", Assert.Single(session.Raid.BulletHits.Events.Take()), StringComparison.Ordinal);
        Assert.Empty(session.Raid.BulletHits.Events.Take());
    }

    [Fact]
    public void Each_hit_of_a_railguns_shot_on_another_players_pawn_damages_that_player_and_one_on_the_shooters_own_pawn_nobody()
    {
        ScriptedPlayer shooter = Shooting(Railgun, 1);
        ScriptedPlayer victim = new(shooter, 43);
        victim.Possess();
        Vector3D at = victim.Member.Spawn.Location;
        HitResult[] hits =
        [
            Hit(victim.Player.Pawn, at) with { BoneName = new NetworkName("spine_03", 0) },
            Hit(victim.Player.Pawn, at) with { BoneName = new NetworkName("thigh_l", 0) },
            Hit(shooter.Player.Pawn, at),
        ];

        shooter.ComponentCall(ControllerChannel, shooter.Player.Controller, BulletProxyCall.ComponentName, Block(new BulletHitReport(FunctionNames.ServerHandleClientPenetrationHits, 1, 5f, hits, [])));

        Assert.Equal((0, 2, 1, 0, 0), shooter.Channels.BulletHitCounts);
        Assert.Contains($"player {victim.Member.Id} ", shooter.Raid.BulletHits.Events[0], StringComparison.Ordinal);
        Assert.Equal((2, 0), (victim.Member.Hits.End, shooter.Member.Hits.End));
        Assert.Equal(victim.Member.Vitals.MaxHealth - victim.Member.Hits.Since(0).Sum(hit => hit.Outcome.HealthDealt), victim.Member.Vitals.Health, 1e-9);
        Assert.True(shooter.Member.Vitals.IsFullHealth);
    }

    [Fact]
    public void A_hit_reported_before_its_shot_is_known_waits_for_it()
    {
        ScriptedPlayer session = Shooting(Rattler, 0);
        RecordingSink sink = new();
        session.Raid.BulletHits.Sink = sink;

        Report(session, 1, session.Member.Spawn.Location);
        Assert.Empty(sink.Hits);

        Shoot(session, 1);
        session.Channels.Commit();
        Assert.Equal(1, Assert.Single(sink.Hits).Shot!.Number);
        session.Channels.Commit();
        Assert.Single(sink.Hits);
    }

    [Fact]
    public void A_hit_no_shot_explains_is_dropped()
    {
        ScriptedPlayer session = Shooting(Rattler, 0);
        RecordingSink sink = new();
        session.Raid.BulletHits.Sink = sink;
        double now = session.Raid.Clock();

        Report(session, 1, session.Member.Spawn.Location);
        session.Service(now + 3);
        session.Channels.Commit();
        Assert.Contains("no shot fired it", Assert.Single(session.Raid.BulletHits.Events), StringComparison.Ordinal);

        Shoot(session, 1);
        session.Channels.Commit();
        Assert.Empty(sink.Hits);
    }

    [Fact]
    public void A_plain_bullet_hits_one_thing_once()
    {
        ScriptedPlayer session = Shooting(Rattler, 1);
        RecordingSink sink = new();
        session.Raid.BulletHits.Sink = sink;
        Vector3D at = session.Member.Spawn.Location;

        Report(session, 1, at, at);
        Assert.Single(sink.Hits);
        Report(session, 1, at);
        Assert.Single(sink.Hits);
    }

    [Fact]
    public void The_raid_flies_a_launchers_rounds_itself_whatever_the_client_reports()
    {
        ScriptedPlayer session = Shooting("DA_Item_Launcher_AntiArc_Medium_01", 1);
        RecordingSink sink = new();
        session.Raid.BulletHits.Sink = sink;

        Report(session, 1, session.Member.Spawn.Location);

        Assert.Empty(sink.Hits);
        Assert.Empty(session.Raid.BulletHits.Events);
    }

    [Fact]
    public void Only_the_first_bullet_calls_keep_their_raw_content()
    {
        ScriptedPlayer session = new();
        session.Possess();
        for (int index = 0; index < BulletHits.RawPayloadLimit + 3; index++)
        {
            Report(session, index + 1, default(Vector3D));
        }

        Assert.Equal(BulletHits.RawPayloadLimit, session.Raid.BulletHits.RawPayloads.Count);
        Assert.Equal(BulletHits.RawPayloadLimit + 3, session.Channels.BulletHitCounts.World);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_hit_on_a_pop_from_beyond_every_number_leaves_the_raid_running_for_everybody(bool servedBeforeTheTick)
    {
        Vector3D at = new ScriptedPlayer().Member.Spawn.Location;
        ScriptedPlayer shooter = new(loadout: FirearmRig.Loadout(Rattler, 20), collision: ArcWreckLootTests.Floor(at));
        ScriptedPlayer viewer = new(shooter, 43);
        RaidWorld raid = shooter.Raid;
        shooter.Possess();
        viewer.Possess();
        double now = raid.Clock();
        Run(1);

        // Kept calm, or it would run at the players; it may still roll about on its own.
        WorldArc pop = raid.Arcs.Spawn(Arcs.Pop, at with { X = at.X + 800 }, default)!;
        Assert.Equal(AdminRefusal.None, shooter.Operator.ForceArcAlertness(pop.Index, ArcAiState.Idle, null));
        for (int second = 0; !(shooter.Channels.HasArc(pop.Index) && viewer.Channels.HasArc(pop.Index)); second++)
        {
            Assert.InRange(second, 0, 30);
            Run(1);
        }

        Vector3D before = raid.Arcs.Pose(pop).Location;
        Shoot(shooter, 1, shooter.Channels.InputFrame!.Value);
        Call(shooter, new BulletHitReport(FunctionNames.ServerHandleClientHit, 1, 5f, [Endless(Hit(pop.Guid, before))], []));
        if (servedBeforeTheTick)
        {
            viewer.Service(now);
        }

        int served = viewer.ServiceTimes.Count;
        Run(2);

        Assert.Equal((0, 0, 0, 0, 1), shooter.Channels.BulletHitCounts);
        Assert.True(viewer.ServiceTimes.Count > served);
        Assert.InRange(ArcRoutes.Distance(before, raid.Arcs.Pose(pop).Location), 0, 1000);
        return;

        void Run(double seconds)
        {
            for (double end = now + seconds; now < end; now += 0.1)
            {
                raid.Tick(now);
                foreach (ScriptedPlayer player in (ScriptedPlayer[])[shooter, viewer])
                {
                    uint frame = player.Channels.InputFrame!.Value;
                    player.Input(frame, frame + 3, position: at);
                    player.Service(now);
                }
            }
        }
    }

    [Theory]
    [InlineData("wasp")]
    [InlineData("hornet")]
    [InlineData("firefly")]
    public void A_hit_on_a_flying_arc_from_beyond_every_number_does_nothing(string name)
    {
        ScriptedPlayer session = Shooting(Rattler, 2);
        WorldArcs arcs = session.Raid.Arcs;
        WorldArc arc = arcs.Spawn(Arcs.Find(name)!, session.Member.Spawn.Location, default)!;
        HitResult far = Hit(arc.Guid, arc.Location) with { ImpactPoint = arc.Location with { X = 1.7e308 } };

        Call(session, new BulletHitReport(FunctionNames.ServerHandleClientHit, 1, 5f, [Endless(Hit(arc.Guid, arc.Location))], []));
        Call(session, new BulletHitReport(FunctionNames.ServerHandleClientHitOnPawn, 2, 5f, [far], [new BulletHitActor(far.HitObject.Actor, arc.Location with { X = -1.7e308 }, 1f)]));

        Assert.Equal((0, 0, 0, 0, 2), session.Channels.BulletHitCounts);
        Assert.Null(arcs.HitFlight(arc));
        double time = session.Raid.Clock();
        for (double end = time + 2; time < end; time += 0.1)
        {
            arcs.Advance(time);
        }

        ArcPose pose = arcs.Pose(arc);
        Assert.All((double[])[pose.Location.X, pose.Location.Y, pose.Location.Z, pose.AngularVelocity.X, pose.AngularVelocity.Y, pose.AngularVelocity.Z],
            value => Assert.True(double.IsFinite(value)));
    }

    [Fact]
    public void Only_a_traces_end_may_lie_outside_the_world()
    {
        ScriptedPlayer session = Shooting(Rattler, 1);
        HitResult hit = Hit(0, new Vector3D(799000, -799000, 0));
        Vector3D outside = new(0, 0, 800001);

        Call(session, new BulletHitReport(FunctionNames.ServerHandleClientHit, 1, 5f, [hit with { TraceEnd = new Vector3D(999000, -799000, 0) }], []));
        Assert.Equal((0, 0, 1, 0, 0), session.Channels.BulletHitCounts);

        BulletProxyCall[] refused =
        [
            Reported(hit with { TraceEnd = new Vector3D(0, 1600001, 0) }),
            Reported(hit with { TraceStart = outside }),
            Reported(hit with { ImpactPoint = outside }),
            Reported(hit with { Location = outside }),
            new BulletHitReport(FunctionNames.ServerHandleClientHitOnPawn, 1, 5f, [hit], [new BulletHitActor(hit.HitObject.Actor, outside, 1f)]),
            new BulletHitReport(FunctionNames.ServerHandleClientPenetrationHits, 1, 5f, [hit, hit with { TraceStart = outside }], []),
            new BulletBreakReport(BulletHitData.None, new NetObjectReference(0x3001), outside),
            new BulletBreakReport(BulletHitData.None with { ImpactPoint = outside }, new NetObjectReference(0x3001), default),
        ];
        Array.ForEach(refused, call => Call(session, call));
        Assert.Equal((0, 0, 1, 0, refused.Length), session.Channels.BulletHitCounts);
        return;

        static BulletHitReport Reported(HitResult hit) => new(FunctionNames.ServerHandleClientHit, 1, 5f, [hit], []);
    }

    [Fact]
    public void A_bullet_report_matches_a_shot_within_the_widened_tick_and_wait_windows()
    {
        ScriptedPlayer session = Shooting(Rattler, 1);
        RecordingSink sink = new();
        session.Raid.BulletHits.Sink = sink;
        uint shotFrame = session.Channels.InputFrame ?? FirearmRig.Drawn;

        // Report within 300 ticks after the shot (past the old 150-tick cutoff) still resolves.
        FiredShot? matched = session.Member.Weapons.Report(1, shotFrame + 250);
        Assert.NotNull(matched);
        Assert.Equal((Rattler, 1), (matched.Firearm, matched.Number));

        // Report for shot 2 arriving 2.0s before the shot (past the old 1.0s wait cutoff) still lands.
        double now = session.Raid.Clock();
        Report(session, 2, session.Member.Spawn.Location);
        session.Service(now + 2);
        session.Channels.Commit();
        Assert.Empty(sink.Hits);
        Assert.Empty(session.Raid.BulletHits.Events);

        Shoot(session, 2, after: shotFrame + 250);
        session.Channels.Commit();
        BulletHit landed = Assert.Single(sink.Hits);
        Assert.Equal((Rattler, 2), (landed.Shot!.Firearm, landed.Shot.Number));
    }

    // A hit whose trace is longer than any number.
    private static HitResult Endless(HitResult hit) => hit with { TraceStart = hit.TraceStart with { X = -1.7e308 }, TraceEnd = hit.TraceEnd with { X = 1.7e308 } };

    private static void Call(ScriptedPlayer session, BulletProxyCall call) =>
        session.ComponentCall(ControllerChannel, session.Player.Controller, BulletProxyCall.ComponentName, Block(call));

    // A player whose gun has fired so many shots.
    private static ScriptedPlayer Shooting(string gun, int shots)
    {
        ScriptedPlayer session = new(loadout: FirearmRig.Loadout(gun, 20));
        session.Possess();
        session.Member.Weapons.Apply(new WeaponInput(FirearmRig.Drawn, 0, 0, 0));
        Shoot(session, shots);
        return session;
    }

    // Holds the trigger, aiming, until the gun has fired so many shots, from the frame after the given one on.
    private static void Shoot(ScriptedPlayer session, int shots, uint after = FirearmRig.Drawn)
    {
        RaidWeapons weapons = session.Member.Weapons;
        for (uint frame = after + 1; weapons.ShotsFired < shots; frame++)
        {
            Assert.True(frame < after + 300);
            weapons.Apply(new WeaponInput(frame, FirearmRig.Fire | FirearmRig.Aim, 0, 0));
        }
    }

    private static void Report(ScriptedPlayer session, int projectile, params Vector3D[] hits) =>
        session.ComponentCall(ControllerChannel, session.Player.Controller, BulletProxyCall.ComponentName,
            Block(new BulletHitReport(hits.Length > 1 ? FunctionNames.ServerHandleClientPenetrationHits : FunctionNames.ServerHandleClientHit, projectile, 5f, [.. hits.Select(at => Hit(0, at))], [])));

    private static HitResult Hit(ulong actor, Vector3D at) => new()
    {
        BlockingHit = true,
        Location = at,
        ImpactPoint = at,
        Normal = new Vector3D(0, 0, 1),
        ImpactNormal = new Vector3D(0, 0, 1),
        TraceStart = at with { X = at.X - 1000 },
        TraceEnd = at with { X = at.X + 1000 },
        HitObject = ActorInstanceHandle.Of(actor),
    };

    private static ActorContentBlock Block(BulletProxyCall call)
    {
        BitWriter parameters = new();
        call.WriteParameters(parameters);
        return Payload(call.Function, parameters.ToArray(), parameters.Length);
    }

    private static ActorContentBlock Payload(string function, byte[] parameters, long bits)
    {
        BitWriter block = new();
        new ActorFieldPayload(s_table.Field(function).Index, parameters, bits).Write(block, s_table.Count);
        return new ActorContentBlock(block.ToArray(), block.Length, false);
    }

    private sealed class RecordingSink : IBulletHitSink
    {
        public List<BulletHit> Hits { get; } = [];

        public void Hit(BulletHit hit) => Hits.Add(hit);
    }
}
