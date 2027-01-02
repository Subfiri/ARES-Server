using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>The dome the Matriarch shields herself with.</summary>
public sealed class MatriarchShieldTests
{
    private static readonly AbilityStates s_states = Arcs.Matriarch.Shield!.States;

    private static readonly PropertyLayout s_layout = new(GameReplication.Catalog, ArcDome.ComponentClass);

    private static readonly PropertyCodec s_codec = new(new ValueCodec(GameReplication.Catalog, []));

    // How far from her middle a player on the ground is just outside of her dome, and well inside, in centimetres.
    private const double Outside = 5000;
    private const double Inside = 1500;

    // How far ahead of her the player stands: outside of her dome, and near enough for her to notice them from where she is.
    private const double Ahead = 7000;

    [Fact]
    public void She_puts_it_up_while_she_fights_for_twenty_seconds_and_again_after_half_a_minute()
    {
        WalkerYard yard = Yard(Ahead);
        yard.Run(5);
        Assert.False(Up(yard));
        yard.Until(() => yard.States().Contains(s_states.WindUp), 5);
        double started = yard.Now;
        yard.Until(() => Up(yard), 5);
        Assert.InRange(yard.Now - started, 3, 3.2);
        double up = yard.Now;
        Assert.Equal(new ArcShieldView(true, ArcDome.MostHits), yard.Arcs.Shield(yard.Arc));
        yard.Until(() => !Up(yard), 25);
        Assert.InRange(yard.Now - up, 19.9, 20.1);
        Assert.Equal(new ArcShieldView(false, 0), yard.Arcs.Shield(yard.Arc));
        double down = yard.Now;
        yard.Until(() => Up(yard), 40);
        Assert.InRange(yard.Now - down, 33, 33.5);
    }

    [Fact]
    public void She_puts_it_up_against_no_one_she_does_not_fight()
    {
        WalkerYard yard = Yard(Ahead, fights: false);
        yard.Arcs.ForceAlertness(yard.Arc, new ArcForcedAlertness(ArcAiState.Idle, 0));
        yard.Run(20);
        Assert.DoesNotContain(MatriarchArc.ShieldCapabilityId, yard.Started());
    }

    [Fact]
    public void Her_core_is_open_while_it_is_up_and_closes_with_it()
    {
        WalkerYard yard = Shielded(Ahead);
        yard.Run(1);
        Assert.Equal(ArcAnimationPlayMode.Forward, Cover(yard));
        yard.Until(() => !Up(yard), 25);
        yard.Run(1);
        Assert.Equal(ArcAnimationPlayMode.Backward, Cover(yard));
    }

    [Fact]
    public void A_shock_takes_it_down_at_once_and_so_does_her_death()
    {
        WalkerYard yard = Shielded(Ahead);
        Assert.True(yard.Arcs.Stun(yard.Arc, yard.Now + 5, 1));
        yard.Run(0.2);
        Assert.Equal(new ArcShieldView(false, ArcDome.MostHits), yard.Arcs.Shield(yard.Arc));
        yard.Until(() => yard.States().Contains(s_states.WindDown), 1);

        WalkerYard other = Shielded(Ahead);
        Assert.True(other.Arcs.Kill(other.Arc));
        other.Run(0.2);
        Assert.False(Up(other));
        Assert.Contains(s_states.Idle, other.States());
    }

    [Fact]
    public void A_stagger_takes_it_down_and_none_comes_up_before_it_is_over()
    {
        WalkerYard yard = Shielded(Ahead);
        yard.Arcs.Break(yard.Arc, "LowerLeg_01_L_01");
        Assert.True(yard.Arcs.IsStaggered(yard.Arc));
        yard.Run(0.2);
        Assert.False(Up(yard));

        // The same while she winds up.
        WalkerYard other = Yard(Ahead);
        other.Until(() => other.States().Contains(s_states.WindUp), 10);
        other.Arcs.Break(other.Arc, "LowerLeg_01_L_01");
        other.Run(4.5);
        Assert.True(other.Arcs.IsStaggered(other.Arc));
        Assert.False(Up(other));
        Assert.Contains(s_states.Idle, other.States());
    }

    [Fact]
    public void A_shock_while_she_winds_up_stops_it()
    {
        WalkerYard yard = Yard(Ahead);
        yard.Until(() => yard.States().Contains(s_states.WindUp), 10);
        Assert.True(yard.Arcs.Stun(yard.Arc, yard.Now + 1, 1));
        yard.Until(() => yard.States().Contains(s_states.Idle), 1);
        Assert.False(Up(yard));
    }

    [Fact]
    public void Bullets_from_outside_end_at_it_and_those_from_inside_do_not()
    {
        WalkerYard yard = Shielded(Ahead);
        double health = Health(yard);
        Hit(yard, Outside);
        Assert.Equal(health, Health(yard));
        ArcDeflectionMessage told = Assert.Single(Deflections(yard));
        Vector3D frame = yard.Arcs.PartPlace(yard.Arc, MatriarchArc.FramePartId);
        Vector3D middle = frame with { Z = frame.Z - 2000 };
        Assert.Equal(4000, double.Hypot(double.Hypot(told.Place.X - middle.X, told.Place.Y - middle.Y), told.Place.Z - middle.Z), 0.1);

        Hit(yard, Inside);
        Assert.True(Health(yard) < health);
        Assert.Single(Deflections(yard));

        // Once it is down it stops nothing.
        yard.Until(() => !Up(yard), 25);
        health = Health(yard);
        Hit(yard, Outside);
        Assert.True(Health(yard) < health);
    }

    [Theory]
    [InlineData(Outside, false)]
    [InlineData(Inside, true)]
    public void A_launchers_round_goes_off_on_her_only_from_inside(double distance, bool reaches)
    {
        WalkerYard yard = Shielded(Ahead);
        List<RoundPlayerHit> hits = [];
        LaunchedRounds rounds = new(yard.Arcs, null, PlayerStartCapsule.Group, TestGameData.Raid.PlayerHitZones, () => [], hits.Add);
        double health = Health(yard);
        Vector3D frame = yard.Arcs.PartPlace(yard.Arc, MatriarchArc.FramePartId);
        Vector3D from = frame with { X = frame.X - distance };
        rounds.Launch(new RoundShooter(1, 7, WalkerYard.Target, from, false), LauncherTests.Shot(LauncherTests.Hullcracker), new WeaponAim(from, from, new Vector3D(1, 0, 0)), yard.Now);
        for (int step = 1; step <= 60; step++)
        {
            rounds.Advance(yard.Now + (step / 30.0));
        }

        Assert.Equal(reaches, Health(yard) < health);
        Assert.Equal(reaches ? 0 : 1, Deflections(yard).Length);
        Assert.Equal(0, rounds.Flying);
    }

    [Fact]
    public void Clients_are_told_of_it_by_name_and_of_each_time_it_goes_up_or_down()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        session.Possess();
        (uint frame, double time) = session.Settle(30, 100, at);
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Matriarch, at with { X = at.X + 3000, Z = at.Z + 1000 }, default)!;
        Assert.Equal(AdminRefusal.None, session.Operator.ForceArcAlertness(arc.Index, ArcAiState.Idle, null));
        Play(4);
        Assert.True(session.Channels.HasArc(arc.Index));
        ChannelBunch naming = Assert.Single(session.Sent, bunch => bunch.PackageExports && Exports(bunch).Roots.Contains(arc.Dome));
        StableSubobjectExport component = Assert.IsType<StableSubobjectExport>(Exports(naming).Exports.Records[arc.Dome]);
        Assert.Equal((arc.Guid, ArcDome.ComponentName, GameReplication.Catalog.Class(ArcDome.ComponentClass).Checksum), (component.OuterGuid, component.Path, component.Checksum));
        int channel = Assert.Single(session.Sent, bunch => bunch is { Opened: true, MustBeMapped: true } && ArcDamageTests.Opens(bunch, arc)).Channel;
        Assert.Equal([new Dictionary<string, object?> { [ArcDome.Replicates] = true, [ArcDome.IsUp] = false, [ArcDome.Hits] = ArcDome.MostHits }], Told());

        session.Sent.Clear();
        Assert.Equal(AdminRefusal.None, session.Operator.ForceArcAlertness(arc.Index, ArcAiState.Combat, session.Channels));

        // Moves that bring her nearer keep it down, and her missiles would kill them before it goes up.
        session.Member.Invulnerable = true;
        for (int step = 0; step < 120 && session.Raid.Arcs.Shield(arc) is not { Up: true }; step++)
        {
            Play(0.5);
        }

        Play(22);
        Assert.Equal(
        [
            new Dictionary<string, object?> { [ArcDome.IsUp] = true, [ArcDome.Hits] = ArcDome.MostHits, [ArcDome.Duration] = 20.0 },
            new Dictionary<string, object?> { [ArcDome.IsUp] = false, [ArcDome.Hits] = 0.0 },
        ], Told());
        return;

        // What the client was told of the dome's state, in order.
        Dictionary<string, object?>[] Told() =>
        [
            .. session.Sent.Where(bunch => bunch.Channel == channel && bunch is { Opened: false, CloseReason: null, PackageExports: false }).SelectMany(Contents).Where(content => content.Guid == arc.Dome)
                .Select(content => s_codec.Decode(s_layout, content.Content, swapActorRoles: false)),
        ];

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

    [Fact]
    public void Where_it_stopped_a_shot_goes_to_the_clients_as_a_call_on_it()
    {
        WalkerYard yard = Shielded(Ahead);
        Vector3D place = new(100012, 99987, 1500);
        ChannelBunch bunch = yard.Arcs.CallBunch(yard.Arc, 5, [new ArcDeflectionMessage(yard.Now, place)]);
        StableSubobjectContent content = Assert.Single(Contents(bunch));
        Assert.Equal(yard.Arc.Dome, content.Guid);
        NetFieldTable table = new(GameReplication.Catalog, ArcDome.ComponentClass);
        BitReader reader = new(content.Content.Payload, content.Content.PayloadBits);
        ActorFieldPayload call = ActorFieldPayload.Read(reader, table.Count);
        Assert.Equal((table.Field(ArcDome.Deflected).Index, 0L), (call.Index, reader.Remaining));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(null)]
    public void Clients_are_told_whether_hits_broke_a_dome_that_they_can_break(bool? broke)
    {
        WalkerYard yard = Yard(Ahead);
        StableSubobjectContent content = Assert.Single(Contents(yard.Arcs.ShieldBunch(yard.Arc, 5, new ArcShieldView(false, 0, broke))));
        Dictionary<string, object?> told = s_codec.Decode(s_layout, content.Content, swapActorRoles: false);
        Assert.Equal(broke, told.GetValueOrDefault(ArcDome.Broke));
        Assert.Equal(broke is not null, told.ContainsKey(ArcDome.Broke));
    }

    // The components' contents of a bunch; none for one with content of the actor itself.
    private static List<StableSubobjectContent> Contents(ChannelBunch bunch)
    {
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        List<StableSubobjectContent> contents = [];
        while (reader.Remaining > 0)
        {
            BitReader ahead = new(bunch.Payload, bunch.PayloadBits);
            ahead.ReadBitArray(reader.Position + 1);
            if (ahead.ReadBit())
            {
                break;
            }

            contents.Add(StableSubobjectContent.Read(reader));
        }

        return contents;
    }

    private static (ObjectExports Exports, IReadOnlyList<ulong> Roots) Exports(ChannelBunch bunch) => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits));

    // One who stays where she is: most moves that take her somewhere keep her dome down meanwhile.
    private static WalkerYard Yard(double distance, bool fights = true)
    {
        WalkerYard yard = new(Arcs.Matriarch, shutIn: false, static build => WalkerYard.StaysThere(WalkerYard.CallsNoOne(build)));
        yard.Player(distance);
        if (fights)
        {
            yard.Fight();
        }

        return yard;
    }

    // One whose dome just went up.
    private static WalkerYard Shielded(double distance)
    {
        WalkerYard yard = Yard(distance);
        yard.Until(() => Up(yard), 15);
        return yard;
    }

    private static bool Up(WalkerYard yard) => yard.Arcs.Shield(yard.Arc)!.Value.Up;

    private static double Health(WalkerYard yard) => yard.Arcs.Health(yard.Arc)!.Health.Sum();

    private static ArcDeflectionMessage[] Deflections(WalkerYard yard) => [.. yard.Arcs.FireLog(yard.Arc).Since(0).OfType<ArcDeflectionMessage>()];

    // A shot that hits her frame from a distance, straight from the side.
    private static void Hit(WalkerYard yard, double distance)
    {
        Vector3D frame = yard.Arcs.PartPlace(yard.Arc, MatriarchArc.FramePartId);
        string bone = yard.Arcs.Health(yard.Arc)!.Model.Parts[MatriarchArc.FramePartId].Bone;
        ArcHitReactions reactions = new(yard.Arcs, TestGameData.Raid.BulletImpacts, _ => new ArcShooter(7, frame with { X = frame.X - distance }, WalkerYard.Target), static _ => { });
        reactions.Hit(ArcDamageTests.Shot(1, yard.Arc, frame, distance, bone) with { ActorLocation = null, Shot = ArcDamageSamples.FerroI, At = yard.Now });
    }

    // How the animation that opens the cover of her core plays for clients.
    private static ArcAnimationPlayMode Cover(WalkerYard yard)
    {
        ArcAnimationSet set = yard.Arc.Class.Animations!;
        return ArcAnimations.Read(yard.Arcs.State(yard.Arc)[set.Slot].Value).Animations[set.CoreCover!.Animation].PlayMode;
    }
}
