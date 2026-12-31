using System.Numerics;
using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class ArcShotDeliveryTests
{
    private const int ControllerChannel = 2;

    // Bullet speed of the shots, in centimetres per second.
    private const float Speed = 40000;

    private static readonly NetFieldTable s_proxy = new(GameReplication.Catalog, BulletProxyCall.ComponentClass);

    private static string Projectile => TestGameData.Arc(Arcs.Wasp).Weapon!.Ability.ProjectileClass;

    [Fact]
    public void An_arc_s_capability_service_is_named_as_its_channel_opens_and_each_moment_of_fire_goes_at_once_as_one_reliable_bunch_in_order()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        WorldArc arc = Idle(session, at with { X = at.X + 800, Z = at.Z + 300 });
        (frame, time) = Stand(session, frame, time, at, 3);
        int channel = ArcChannel(session, arc);
        ArcFireLog log = session.Raid.Arcs.FireLog(arc);
        ulong service = ArcCapabilityService.Guid(arc);

        // The client has the service's name before the ARC ever fires.
        ChannelBunch naming = Assert.Single(session.Sent, bunch => bunch.PackageExports && Exports(bunch).Roots.Contains(service));
        ObjectExports exports = Exports(naming).Exports;
        StableSubobjectExport component = Assert.IsType<StableSubobjectExport>(exports.Records[service]);
        Assert.Equal((arc.Guid, CapabilityService.ComponentName, CapabilityService.ExportChecksum), (component.OuterGuid, component.Path, component.Checksum));
        Assert.IsType<DynamicActorExport>(exports.Records[arc.Guid]);

        // So the first call goes at once, and the wind-up after it on its own.
        session.HoldAcknowledgements = true;
        log.Add(new ArcCapabilityEventMessage(time, new CapabilityEvent(CapabilityEventType.Start, 0, at, WaspRifle.CapabilityId, 1)));
        session.Input(frame, frame + 3, position: at);
        session.Service(time);
        Assert.Equal([CapabilityService.EventsField], Assert.Single(Calls(session, channel, arc)).Calls.Select(call => call.Index));
        log.Add(new ArcCapabilityStatesMessage(time + 0.03, [State(WaspRifle.States.Windup, 2)]));

        // Each moment goes as one reliable bunch, its calls in the order of the log; shots are not calls.
        session.HoldAcknowledgements = false;
        session.AcknowledgeSent();
        double shotAt = time + 0.3;
        log.Add(new ArcActivationMessage(shotAt, new ProceduralActivationCall(WaspRifle.CapabilityId, 5, 1234)));
        log.Add(new ArcShotMessage(shotAt, at, new Vector3(Speed, 0, 0), 80000, 1, Projectile));
        log.Add(new ArcCapabilityStatesMessage(shotAt, [State(WaspRifle.States.Shot, 3), State(WaspRifle.States.Wait, 4)]));
        (frame, time) = Stand(session, frame + 3, time + 0.3, at, 0.6);
        Assert.Equal(
        [
            [CapabilityService.EventsField],
            [CapabilityService.StatesField],
            [CapabilityService.ProceduralActivationField, CapabilityService.StatesField],
        ], Calls(session, channel, arc).Select(bunch => bunch.Calls.Select(call => call.Index).ToArray()));
        Assert.All(Calls(session, channel, arc), bunch => Assert.NotNull(bunch.Bunch.Sequence));
        IReadOnlyList<ActorFieldPayload> moment = Calls(session, channel, arc)[^1].Calls;
        Assert.Equal(new ProceduralActivationCall(WaspRifle.CapabilityId, 5, 1234), CapabilityService.ReadActivation(moment[0]));
        Assert.Equal([State(WaspRifle.States.Shot, 3), State(WaspRifle.States.Wait, 4)], CapabilityService.ReadStates(moment[1]));

        // The name goes once.
        log.Add(new ArcCapabilityStatesMessage(time, [State(WaspRifle.States.PatternEnd, 5)]));
        Stand(session, frame, time, at, 0.6);
        Assert.Single(session.Sent, bunch => bunch.PackageExports && Exports(bunch).Roots.Contains(service));
        Assert.Equal(4, Calls(session, channel, arc).Count);
    }

    [Fact]
    public void A_start_naming_a_target_waits_until_the_client_can_resolve_the_target()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        WorldArc arc = Idle(session, at with { X = at.X + 800, Z = at.Z + 300 });
        (frame, time) = Stand(session, frame, time, at, 3);
        int channel = ArcChannel(session, arc);
        ulong target = session.Player.AiTarget;

        session.Sent.Clear();
        session.HoldAcknowledgements = true;
        session.Raid.Arcs.FireLog(arc).Add(new ArcCapabilityEventMessage(time, new CapabilityEvent(CapabilityEventType.Start, target, at, WaspRifle.CapabilityId, 1)));
        (frame, time) = Stand(session, frame, time, at, 0.6);
        // The start waits for the target's names.
        Assert.Single(session.Sent, bunch => bunch.PackageExports && Exports(bunch).Roots.Contains(target));
        Assert.Empty(Calls(session, channel, arc));

        session.HoldAcknowledgements = false;
        session.AcknowledgeSent();
        Stand(session, frame, time, at, 0.6);
        CapabilityEvent start = Assert.Single(CapabilityService.ReadEvents(Assert.Single(Assert.Single(Calls(session, channel, arc)).Calls)));
        Assert.Equal((CapabilityEventType.Start, target), (start.Type, start.Target));
    }

    [Fact]
    public void What_follows_a_start_that_had_to_wait_comes_a_weapon_step_of_the_client_after_it()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        WorldArc arc = Idle(session, at with { X = at.X + 800, Z = at.Z + 300 });
        (_, time) = Stand(session, frame, time, at, 3);
        int channel = ArcChannel(session, arc);
        ulong target = session.Player.AiTarget;

        // The start waits for the target's names while the weapon goes on.
        ArcFireLog log = session.Raid.Arcs.FireLog(arc);
        session.HoldAcknowledgements = true;
        log.Add(new ArcCapabilityEventMessage(time, new CapabilityEvent(CapabilityEventType.Start, target, at, WaspRifle.CapabilityId, 1)));
        session.Service(time);
        log.Add(new ArcCapabilityStatesMessage(time + 0.03, [State(WaspRifle.States.Windup, 2)]));
        session.HoldAcknowledgements = false;
        session.AcknowledgeSent();

        session.Service(time + 0.1);
        Assert.Equal([CapabilityService.EventsField], Calls(session, channel, arc).Select(bunch => Assert.Single(bunch.Calls).Index));
        session.Service(time + 0.11);
        Assert.Single(Calls(session, channel, arc));
        session.Service(time + 0.1 + (1.0 / 30));
        Assert.Equal([CapabilityService.EventsField, CapabilityService.StatesField], Calls(session, channel, arc).Select(bunch => Assert.Single(bunch.Calls).Index));
    }

    [Fact]
    public void A_client_that_gets_an_arc_in_the_middle_of_a_burst_is_told_its_state_and_what_follows()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        WorldArc arc = Idle(session, at with { X = at.X + 800, Z = at.Z + 300 });
        ulong target = session.Player.AiTarget;
        ArcFireLog log = session.Raid.Arcs.FireLog(arc);
        CapabilityEvent start = new(CapabilityEventType.Start, target, at, WaspRifle.CapabilityId, 1);
        log.Add(new ArcCapabilityEventMessage(time, start));
        log.Add(new ArcCapabilityStatesMessage(time, [State(WaspRifle.States.Windup, 2)]));
        log.Add(new ArcActivationMessage(time, new ProceduralActivationCall(WaspRifle.CapabilityId, 5, 1234)));
        log.Add(new ArcCapabilityStatesMessage(time, [State(WaspRifle.States.Shot, 3), State(WaspRifle.States.Wait, 4)]));

        // What follows while the channel opens comes after it, and nothing comes twice.
        for (int step = 0; step < 20 && !session.Sent.Any(bunch => bunch is { Opened: true, MustBeMapped: true } && Spawned(bunch) == arc.Guid); step++)
        {
            (frame, time) = Stand(session, frame, time, at, 0.1);
        }

        log.Add(new ArcCapabilityStatesMessage(time, [State(WaspRifle.States.PatternEnd, 5)]));
        Stand(session, frame, time, at, 3);
        IReadOnlyList<ActorFieldPayload>[] calls = [.. Calls(session, ArcChannel(session, arc), arc).Select(bunch => bunch.Calls)];
        // Its state comes apart from the start, which would reset it.
        Assert.Equal([1, 1, 1], calls.Select(bunch => bunch.Count));
        CapabilityEvent told = Assert.Single(CapabilityService.ReadEvents(calls[0][0]));
        Assert.Equal((start.Type, start.Target, start.Sequence), (told.Type, told.Target, told.Sequence));
        Assert.Equal([State(WaspRifle.States.Wait, 4)], CapabilityService.ReadStates(calls[1][0]));
        Assert.Equal([State(WaspRifle.States.PatternEnd, 5)], CapabilityService.ReadStates(calls[2][0]));
    }

    [Fact]
    public void Fire_that_is_over_before_an_arc_s_channel_opens_does_not_reach_the_client()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        WorldArc arc = Idle(session, at with { X = at.X + 800, Z = at.Z + 300 });
        ArcFireLog log = session.Raid.Arcs.FireLog(arc);
        log.Add(new ArcCapabilityEventMessage(time, new CapabilityEvent(CapabilityEventType.Start, session.Player.AiTarget, at, WaspRifle.CapabilityId, 1)));
        log.Add(new ArcCapabilityStatesMessage(time, [State(WaspRifle.States.Windup, 2)]));
        log.Add(new ArcCapabilityEventMessage(time, new CapabilityEvent(CapabilityEventType.Stop, 0, at, WaspRifle.CapabilityId, 3)));
        (frame, time) = Stand(session, frame, time, at, 3);
        int channel = ArcChannel(session, arc);
        Assert.Empty(Calls(session, channel, arc));

        log.Add(new ArcCapabilityStatesMessage(time, [State(WaspRifle.States.Ready, 4)]));
        Stand(session, frame, time, at, 0.6);
        Assert.Equal([State(WaspRifle.States.Ready, 4)], CapabilityService.ReadStates(Assert.Single(Assert.Single(Calls(session, channel, arc)).Calls)));
    }

    [Fact]
    public void What_an_arc_fires_while_its_channel_still_opens_reaches_the_client_once_it_is_ready()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        WorldArc arc = Idle(session, at with { X = at.X + 800, Z = at.Z + 300 });
        ArcFireLog log = session.Raid.Arcs.FireLog(arc);

        // Its actor is on the way to the client, but not confirmed.
        for (int step = 0; step < 20 && !session.Sent.Any(bunch => bunch is { Opened: true, MustBeMapped: true } && Spawned(bunch) == arc.Guid); step++)
        {
            (frame, time) = Stand(session, frame, time, at, 0.1);
        }

        session.HoldAcknowledgements = true;
        Assert.False(session.Channels.HasArc(arc.Index));
        log.Add(new ArcCapabilityEventMessage(time, new CapabilityEvent(CapabilityEventType.Start, 0, at, WaspRifle.CapabilityId, 1)));
        log.Add(new ArcCapabilityStatesMessage(time + 0.03, [State(WaspRifle.States.Windup, 2)]));
        session.HoldAcknowledgements = false;
        session.AcknowledgeSent();
        Stand(session, frame, time, at, 3);

        Assert.Equal([CapabilityService.EventsField, CapabilityService.StatesField],
            Calls(session, ArcChannel(session, arc), arc).Select(bunch => Assert.Single(bunch.Calls).Index));
    }

    [Fact]
    public void Bullets_reach_the_clients_near_their_muzzle_on_their_own_bullet_proxy_named_once()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        WorldArc near = Idle(session, at with { X = at.X + 800, Z = at.Z + 300 });
        WorldArc far = session.Raid.Arcs.Spawn(Arcs.Wasp, at with { X = at.X + Arcs.Wasp.NetCullDistance + 5000 }, default)!;
        (frame, time) = Stand(session, frame, time, at, 3);
        Assert.True(session.Channels.HasArc(near.Index));
        Assert.False(session.Channels.HasArc(far.Index));
        (double bulletRange, _) = session.Raid.Arcs.ShotAudience(near);

        // The proxy and the projectile classes are named while the ARC gets ready, ahead of its bullets.
        session.Raid.Arcs.FireLog(near).Add(new ArcActivationMessage(time, new ProceduralActivationCall(WaspRifle.CapabilityId, 5, 1)));
        (frame, time) = Stand(session, frame, time, at, 0.6);
        Vector3D inRange = at with { X = at.X - bulletRange + 500 };
        Vector3D outOfRange = at with { X = at.X - bulletRange - 500 };
        session.Raid.Arcs.FireLog(near).Add(new ArcShotMessage(time, inRange, new Vector3(Speed, 0, 0), 80000, 1, Projectile));
        session.Raid.Arcs.FireLog(near).Add(new ArcShotMessage(time, outOfRange, new Vector3(Speed, 0, 0), 80000, 1, Projectile));
        // An ARC the client does not have still shows its bullets, fired by nobody the client knows.
        session.Raid.Arcs.FireLog(far).Add(new ArcShotMessage(time, inRange, new Vector3(0, Speed, 0), 80000, 1, Projectile));
        (frame, time) = Stand(session, frame, time, at, 0.6);

        WorldPlayer player = session.Player;
        ProjectileClasses projectiles = session.Raid.ArcProjectiles;
        ulong[] names = [player.BulletProxy, .. projectiles.Classes, .. projectiles.Defaults];
        (ObjectExports Exports, IReadOnlyList<ulong> Roots)[] naming = [.. session.Sent.Where(bunch => bunch.PackageExports).Select(Exports).Where(sent => sent.Roots.Any(names.Contains))];
        // Each once, in any order: a small name may go ahead of a longer one that does not fit into the packet any more.
        Assert.Equal(names.Order(), naming.SelectMany(sent => sent.Roots).Order());
        ObjectExports exports = new(naming.SelectMany(sent => sent.Exports.Records.Values).DistinctBy(record => record.Guid));
        StableSubobjectExport proxy = Assert.IsType<StableSubobjectExport>(exports.Records[player.BulletProxy]);
        Assert.Equal((player.Controller, BulletProxyCall.ComponentName), (proxy.OuterGuid, proxy.Path));
        string projectilePath = TestGameData.Data.ArcWeapons.ByClass[Arcs.Wasp.Class.Class].Weapons[0].Ability.ProjectileClass;
        ulong projectile = projectiles.Class(projectilePath);
        StaticObjectExport projectileClass = Assert.IsType<StaticObjectExport>(exports.Records[projectile]);
        Assert.Equal(projectilePath, $"{Assert.IsType<StaticObjectExport>(exports.Records[projectileClass.OuterGuid]).Path}.{projectileClass.Path}");
        StaticObjectExport projectileDefaults = Assert.IsType<StaticObjectExport>(exports.Records[projectiles.Default(projectilePath)]);
        Assert.Equal((projectileClass.OuterGuid, $"Default__{projectileClass.Path}"), (projectileDefaults.OuterGuid, projectileDefaults.Path));

        BulletSpawnEffect[] bullets = [.. Bullets(session)];
        Assert.Equal(2, bullets.Length);
        Assert.Equal((projectile, near.Guid, ArcWeaponDefaults.BulletTraceChannel), (bullets[0].ProjectileClass.Guid, bullets[0].FiredBy.Guid, bullets[0].TraceChannel));
        Assert.Equal((new Vector3((float)inRange.X, (float)inRange.Y, (float)inRange.Z), new Vector3(Speed, 0, 0), 80000f, 1f),
            (bullets[0].StartLocation, bullets[0].Velocity, bullets[0].Range, bullets[0].GravityMod));
        Assert.Equal((projectile, 0UL, new Vector3(0, Speed, 0)), (bullets[1].ProjectileClass.Guid, bullets[1].FiredBy.Guid, bullets[1].Velocity));

        // Later bullets do not name the proxy again.
        session.Raid.Arcs.FireLog(near).Add(new ArcShotMessage(time, inRange, new Vector3(Speed, 0, 0), 80000, 1, Projectile));
        Stand(session, frame, time, at, 0.6);
        Assert.Equal(3, Bullets(session).Count);
        Assert.Single(session.Sent, bunch => bunch.PackageExports && Exports(bunch).Roots.Contains(player.BulletProxy));
    }

    [Fact]
    public void Impacts_reach_the_clients_near_them()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        WorldArc arc = Idle(session, at with { X = at.X + 800, Z = at.Z + 300 });
        (frame, time) = Stand(session, frame, time, at, 3);
        (_, double impactRange) = session.Raid.Arcs.ShotAudience(arc);
        ArcFireLog log = session.Raid.Arcs.FireLog(arc);
        log.Add(new ArcActivationMessage(time, new ProceduralActivationCall(WaspRifle.CapabilityId, 5, 1)));
        (frame, time) = Stand(session, frame, time, at, 0.6);

        // A bullet that hits the ground 10 m from the client, and one that hits farther than the impact range.
        Vector3D near = new(Math.Round(at.X + 1000), Math.Round(at.Y), Math.Round(at.Z));
        Vector3D far = near with { Y = near.Y + impactRange + 1000 };
        Vector3 down = new(0, 0, -1);
        Vector3 west = new(-1, 0, 0);
        Assert.Empty(Hits(session));
        log.Add(new ArcImpactMessage(time, new ArcBulletImpact(near, new Vector3(0, 0, 1), west, 0.75), Projectile));
        log.Add(new ArcImpactMessage(time, new ArcBulletImpact(far, new Vector3(0, 0, 1), west, 0.75), Projectile));
        Stand(session, frame, time, at, 0.6);

        BulletHitData hit = Assert.Single(Hits(session));
        ulong projectile = session.Raid.ArcProjectiles.Class(TestGameData.Data.ArcWeapons.ByClass[Arcs.Wasp.Class.Class].Weapons[0].Ability.ProjectileClass);
        Assert.Equal((projectile, near, 0UL, true), (hit.ProjectileClass.Guid, hit.ImpactPoint, hit.PhysicalMaterial.Guid, hit.MainHit));
        Assert.Equal(QuantizedDirection.Compress(new Vector3(0, 0, 1)), hit.ImpactNormal);
        Assert.Equal(QuantizedDirection.Compress(west), hit.Direction);
        Assert.Equal(down, QuantizedDirection.Decompress(QuantizedDirection.Compress(down)), new ToleranceComparer(0.02f));
    }

    [Fact]
    public void A_bullet_that_hits_the_player_shows_on_their_mesh_and_one_that_hits_somebody_further_off_as_an_impact()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        WorldArc arc = Idle(session, at with { X = at.X + 800, Z = at.Z + 300 });
        (frame, time) = Stand(session, frame, time, at, 3);
        ArcFireLog log = session.Raid.Arcs.FireLog(arc);
        log.Add(new ArcActivationMessage(time, new ProceduralActivationCall(WaspRifle.CapabilityId, 5, 1)));
        (frame, time) = Stand(session, frame, time, at, 0.6);

        Vector3D muzzle = new(Math.Round(at.X + 800), Math.Round(at.Y), Math.Round(at.Z + 300));
        Vector3D chest = new(Math.Round(at.X + 35), Math.Round(at.Y), Math.Round(at.Z + 40));
        Vector3D distant = chest with { X = chest.X + 3000 };
        Vector3 normal = new(1, 0, 0);
        log.Add(new ArcPlayerHitMessage(time, session.Player.AiTarget, muzzle, new ArcBulletImpact(chest, normal, -normal, 0.1), Projectile));
        log.Add(new ArcPlayerHitMessage(time, session.Player.AiTarget, muzzle, new ArcBulletImpact(distant, normal, -normal, 0.1), Projectile));
        Stand(session, frame, time, at, 0.6);

        ulong projectile = session.Raid.ArcProjectiles.Class(Projectile);
        BulletExpensiveHitEffect effect = BulletExpensiveHitEffect.Read(Assert.Single(ProxyCalls(session, BulletExpensiveHitEffect.Function)));
        ulong mesh = session.Raid.State.MeshExports(session.Player).Guid;
        Assert.Equal((session.Player.Pawn, mesh, projectile, true), (effect.Hit.HitObject.Actor.Guid, effect.Hit.Component.Guid, effect.ProjectileClass.Guid, effect.MainHit));
        Assert.Equal((chest, muzzle, true), (effect.Hit.ImpactPoint, effect.Hit.TraceStart, effect.Hit.BlockingHit));
        Assert.Contains(effect.Hit.BoneName.FullName, TestGameData.Data.PlayerHealth.Bones.Select(bone => bone.Name));
        Assert.Contains(session.Sent, bunch => bunch.PackageExports && Exports(bunch).Roots.Contains(mesh));
        Assert.Equal(distant, Assert.Single(Hits(session)).ImpactPoint);
    }

    [Fact]
    public void Bullet_hits_still_arrive_once_the_client_calls_the_named_proxy_by_its_id()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        WorldArc arc = Idle(session, at with { X = at.X + 800, Z = at.Z + 300 });
        (frame, time) = Stand(session, frame, time, at, 3);
        session.Raid.Arcs.FireLog(arc).Add(new ArcActivationMessage(time, new ProceduralActivationCall(WaspRifle.CapabilityId, 5, 1)));
        Stand(session, frame, time, at, 0.6);

        BulletHitReport report = new(FunctionNames.ServerHandleClientHit, 1, 5f, [new HitResult { BlockingHit = true, Location = at, ImpactPoint = at, HitObject = ActorInstanceHandle.Of(0) }], []);
        BitWriter parameters = new();
        report.WriteParameters(parameters);
        BitWriter block = new();
        new ActorFieldPayload(s_proxy.Field(report.Function).Index, parameters.ToArray(), parameters.Length).Write(block, s_proxy.Count);
        session.SubobjectCall(ControllerChannel, session.Player.BulletProxy, new ActorContentBlock(block.ToArray(), block.Length, false));

        Assert.Equal(1, session.Channels.BulletHitCounts.World);
        Assert.DoesNotContain($"subobject:{session.Player.BulletProxy}", session.Channels.IgnoredCalls.Keys);
    }

    [Fact]
    public void A_snitch_placed_by_command_reaches_the_client_and_so_does_its_call_as_it_was_made()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        Assert.Equal(AdminRefusal.None, session.Channels.SpawnArc(Arcs.Snitch, out WorldArc? spawned));
        WorldArc arc = Assert.IsType<WorldArc>(spawned);
        WorldArcs arcs = session.Raid.Arcs;
        Play(3);
        int channel = ArcChannel(session, arc);
        ArcGunAim scanner = Assert.Single(ArcTurretAim.Read(arcs.State(arc)[Arcs.Snitch.Blackboard.TurretAimSlot].Value).Guns);
        Assert.Equal((SnitchArc.ScannerPartId, ArcTurretAim.Locked, 2), (scanner.PartId, scanner.Mode, scanner.UnknownKind));

        long cursor = arcs.FireLog(arc).End;
        session.Sent.Clear();
        Assert.Equal(AdminRefusal.None, session.Operator.ForceArcAlertness(arc.Index, ArcAiState.Combat, session.Channels));
        Play(25);

        ActorFieldPayload[] calls = [.. Calls(session, channel, arc).SelectMany(bunch => bunch.Calls)];
        ArcFireMessage[] made = [.. arcs.FireLog(arc).Since(cursor)];
        Assert.Equal(made.OfType<ArcCapabilityEventMessage>().Select(message => message.Event with { Location = default }),
            calls.Where(call => call.Index == CapabilityService.EventsField).SelectMany(CapabilityService.ReadEvents).Select(happened => happened with { Location = default }));
        Assert.Equal(made.OfType<ArcCapabilityStatesMessage>().SelectMany(message => message.States).Select(change => (change.CapabilityId, string.Join('/', change.State.Levels), change.Sequence)),
            calls.Where(call => call.Index == CapabilityService.StatesField).SelectMany(CapabilityService.ReadStates).Select(change => (change.CapabilityId, string.Join('/', change.State.Levels), change.Sequence)));
        Assert.Contains(made.OfType<ArcCapabilityEventMessage>(), message => message.Event is { Type: CapabilityEventType.Start, CapabilityId: SnitchSignals.AlertCapabilityId });
        Assert.Contains(arcs.DamageEvents, entry => entry.Name == WorldArcs.CallEventName && entry.Entry.Contains("arrived", StringComparison.Ordinal));
        return;

        void Play(double seconds)
        {
            for (double end = time + seconds; time < end; time += 0.1)
            {
                session.Raid.Tick(time);
                session.Input(frame, frame + 3, position: at);
                session.Service(time);
                frame += 3;
            }
        }
    }

    private static CapabilityStateChange State(CapabilityStatePath state, byte sequence) => new(WaspRifle.CapabilityId, state, sequence);

    // An ARC held idle, so that it stays where it was spawned.
    private static WorldArc Idle(ScriptedPlayer session, Vector3D at)
    {
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Wasp, at, default)!;
        Assert.Equal(AdminRefusal.None, session.Operator.ForceArcAlertness(arc.Index, ArcAiState.Idle, null));
        return arc;
    }

    private static int ArcChannel(ScriptedPlayer session, WorldArc arc)
    {
        Assert.True(session.Channels.HasArc(arc.Index));
        return session.Sent.Single(bunch => bunch is { Opened: true, MustBeMapped: true } && Spawned(bunch) == arc.Guid).Channel;
    }

    private static ulong Spawned(ChannelBunch bunch)
    {
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        MustMapGuids.Read(reader);
        return NetGuid.Read(reader);
    }

    // The capability service calls sent on an ARC's channel, by bunch.
    private static List<(ChannelBunch Bunch, IReadOnlyList<ActorFieldPayload> Calls)> Calls(ScriptedPlayer session, int channel, WorldArc arc)
    {
        ulong service = ArcCapabilityService.Guid(arc);
        List<(ChannelBunch, IReadOnlyList<ActorFieldPayload>)> found = [];
        foreach (ChannelBunch bunch in session.Sent.Where(bunch => bunch is { Opened: false, CloseReason: null } && bunch.Channel == channel))
        {
            BitReader reader = new(bunch.Payload, bunch.PayloadBits);
            List<ActorFieldPayload> calls = [];
            while (reader.Remaining > 0 && !ActorBlockNext(bunch, reader.Position))
            {
                StableSubobjectContent content = StableSubobjectContent.Read(reader);
                if (content.Guid != service)
                {
                    calls.Clear();
                    break;
                }

                calls.Add(Assert.Single(CapabilityService.ReadBlock(content.Content)));
            }

            if (calls.Count > 0)
            {
                found.Add((bunch, calls));
            }
        }

        return found;
    }

    // Whether the block at a position is the actor's own content rather than a subobject's.
    private static bool ActorBlockNext(ChannelBunch bunch, long position)
    {
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        reader.ReadBitArray(position + 1);
        return reader.ReadBit();
    }

    private static List<BulletSpawnEffect> Bullets(ScriptedPlayer session) => [.. ProxyCalls(session, BulletSpawnEffect.Function).Select(BulletSpawnEffect.Read)];

    private static List<BulletHitData> Hits(ScriptedPlayer session) => [.. ProxyCalls(session, BulletHitEffect.Function).Select(payload => BulletHitEffect.Read(payload).Data)];

    // The calls of a function on the player's bullet proxy, sent unreliably on its controller's channel.
    private static IEnumerable<ActorFieldPayload> ProxyCalls(ScriptedPlayer session, string function)
    {
        int index = s_proxy.Field(function).Index;
        foreach (ChannelBunch bunch in session.Sent.Where(bunch => bunch is { Channel: ControllerChannel, Sequence: null }))
        {
            if (ActorBlockNext(bunch, 0))
            {
                continue;
            }

            BitReader reader = new(bunch.Payload, bunch.PayloadBits);

            StableSubobjectContent content = StableSubobjectContent.Read(reader);
            Assert.Equal(0, reader.Remaining);
            if (content.Guid != session.Player.BulletProxy)
            {
                continue;
            }

            BitReader call = new(content.Content.Payload, content.Content.PayloadBits);
            ActorFieldPayload payload = ActorFieldPayload.Read(call, s_proxy.Count);
            if (payload.Index == index)
            {
                yield return payload;
            }
        }
    }

    private static (ObjectExports Exports, IReadOnlyList<ulong> Roots) Exports(ChannelBunch bunch) => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits));

    private static (uint Frame, double At) Ready(ScriptedPlayer session, Vector3D at)
    {
        session.Possess();
        (uint frame, double time) = session.Settle(30, 100, at);
        return Stand(session, frame, time, at, 16);
    }

    // Standing inputs at a place, each followed by a service 0.3 s later, for some seconds.
    private static (uint Frame, double At) Stand(ScriptedPlayer session, uint frame, double at, Vector3D position, double seconds)
    {
        for (double end = at + seconds; at < end; at += 0.3)
        {
            session.Input(frame, frame + 3, position: position);
            session.Service(at);
            frame += 3;
        }

        return (frame, at);
    }

    private sealed class ToleranceComparer(float tolerance) : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 x, Vector3 y) => Vector3.Distance(x, y) <= tolerance;

        public int GetHashCode(Vector3 obj) => 0;
    }
}
