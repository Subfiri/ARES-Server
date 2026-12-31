using System.Numerics;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;
using static Ares.Raid.Tests.World.Collision.SyntheticMaps;
using Points = Ares.Raid.Tests.World.FrigateWeakPointsTests;

namespace Ares.Raid.Tests.World;

/// <summary>
/// The weak points of a made-up Frigate (<see cref="FrigateWeakPointsTests.Design"/>) in a raid: what hurts them, how the panels
/// and the sealed door behind them open, and what clients get of it, from the start and later.
/// </summary>
public sealed class FrigateWeakPointTests
{
    private const string Condition = "Frigate";
    private const string Rifle = "DA_Item_AssaultRifle_Burst_01";
    private const double DoorSeconds = 2;

    // Half the width of a made-up weak point, and how far along the ship its panel is from it, shut and open.
    private const double Radius = 10;
    private const double PanelAt = 300;
    private const double OpenPanelAt = 600;

    private const PlacementFlags Everything = PlacementFlags.BlocksPawn | (PlacementFlags)((1u << (int)GameCollisionChannels.DamageOcclusion) | (1u << (int)GameCollisionChannels.PlayerTraceProjectile));

    // In front of the sealed door.
    private static readonly Vector3D s_atDoor = new(300, 0, 5);

    [Fact]
    public void A_raid_without_the_ship_or_with_older_game_data_has_none()
    {
        RoundConfiguration round = Round();
        RoundConfiguration old = round with { Frigate = round.Frigate! with { Devices = FrigateDeviceStatesTests.Design } };
        Assert.All((RoundConfiguration?[])[null, old], without =>
        {
            ScriptedPlayer player = new(gameData: RealMaps.Game(GameNames.Maps.Dam), condition: without);
            Assert.Equal((null, null, 0, ""), (player.Raid.FrigateWeakPointCatalog, player.Raid.Frigate?.WeakPoints, player.Raid.Channels.FrigateWeakPoints.Count, player.Channels.FrigateWeakPoints));
        });
        RaidGameData data = RealMaps.Game(GameNames.Maps.Dam);
        Assert.Equal((false, true, false), (data.LacksFrigateWeakPoints(null), data.LacksFrigateWeakPoints(old), data.LacksFrigateWeakPoints(round)));
    }

    [Fact]
    public void Nothing_hurts_one_before_the_ship_is_down()
    {
        ScriptedRaiders raid = new(Player());
        RaidWorld world = raid.First.Raid;
        world.HurtShipWeakPoint(Points.Lid, Points.Health, raid.World);
        Assert.Equal(Points.Health, world.Frigate!.WeakPoints!.Health(Points.Lid));
        raid.RunTo(world.Frigate.LandsAt!.Value + 0.5);
        world.HurtShipWeakPoint(Points.Lid, Points.Health, raid.World);
        Assert.Equal(0, world.Frigate.WeakPoints.Health(Points.Lid));
    }

    [Fact]
    public void A_sealed_door_opens_only_once_its_last_one_is_destroyed()
    {
        ScriptedRaiders raid = Aboard();
        ScriptedPlayer player = raid.First;
        raid.StandAt(player, player.Raid.Frigate!.InWorld(s_atDoor));
        Destroy(raid, Points.First);
        raid.Run(DoorSeconds);
        Assert.Equal(DoorOpenState.Closed, player.Raid.FrigateDoors!.Get(0).State.Open);
        Destroy(raid, Points.Second);
        raid.Run(DoorSeconds + 0.5);
        Assert.Equal(DoorOpenState.Open, player.Raid.FrigateDoors.Get(0).State.Open);
    }

    [Fact]
    public void Everyone_is_told_of_a_destroyed_one_and_of_the_panel_it_opens()
    {
        ScriptedRaiders raid = Aboard();
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = Join(raid, 43);
        RaidWorld world = player.Raid;
        FrigateDeviceStates devices = world.Frigate!.Devices!;
        Assert.Equal("ready=4 panels=0 hurt=", player.Channels.FrigateWeakPoints);

        Destroy(raid, Points.Lid);
        Assert.Equal((byte)MovablePlatformState.MovingToEnd, PanelState());
        raid.Run(0.2);
        ActorContentBlock opening = world.State.FrigateStatesContent(devices);
        raid.Run(Points.Seconds);
        Assert.Equal((byte)MovablePlatformState.End, PanelState());
        int manager = world.State.FrigateManager!.Value.Channel;
        int channel = world.Channels.FrigateWeakPoints.Channel(Points.Lid);
        ChannelBunch destroyed = world.FrigateWeakPointCatalog!.UpdateBunch(Points.Lid, channel, default, new FrigateWeakPointView(false, false, true));
        Assert.All((ScriptedPlayer[])[player, other], raider =>
        {
            Assert.Equal((1, 1), (Count(raider, Bunches.Actor(manager, opening)), Count(raider, Bunches.Actor(manager, world.State.FrigateStatesContent(devices)))));
            Assert.Equal((1, 2), (Count(raider, destroyed), raider.Sent.Count(bunch => bunch.Channel == channel)));
        });
        Assert.Equal("ready=4 panels=1 hurt=Lid:0", other.Channels.FrigateWeakPoints);
        return;

        byte PanelState() => devices.States[devices.Design.States.Index().First(state => state.Item == Points.Panel).Index];
    }

    [Fact]
    public void Who_comes_later_gets_everything_as_it_is()
    {
        ScriptedRaiders raid = Aboard();
        RaidWorld world = raid.First.Raid;
        Destroy(raid, Points.First);
        Destroy(raid, Points.Lid);
        raid.Run(2 * Points.Seconds);
        ScriptedPlayer late = Join(raid, 43);

        int manager = world.State.FrigateManager!.Value.Channel;
        Assert.Equal(1, Count(late, Bunches.Actor(manager, world.State.FrigateArrivalContent(world.Frigate!, landed: true))));
        Assert.Equal(["Destroyed", "", "Destroyed", "Hidden"], Enumerable.Range(0, world.FrigateWeakPointCatalog!.Count).Select(Opened));
        return;

        // What a weak point's channel opened with, besides the roles; nothing else came on it.
        string Opened(int point)
        {
            ChannelBunch open = Assert.Single(late.Sent, bunch => bunch.Channel == world.Channels.FrigateWeakPoints.Channel(point));
            Assert.True(open.Opened);
            BitReader reader = new(open.Payload, open.PayloadBits);
            Assert.True(NetGuid.IsStatic(NetGuid.Read(reader)));
            Dictionary<string, object?> values = new PropertyCodec(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole]))
                .Decode(new PropertyLayout(GameReplication.Catalog, ClassPaths.FrigateWeakPoint), ActorContentBlock.Read(reader), swapActorRoles: false);
            return string.Join(' ', values.Where(value => value.Value is true).Select(value => value.Key.TrimStart('b')));
        }
    }

    [Fact]
    public void A_revealed_one_shows_and_can_be_shot()
    {
        ScriptedPlayer player = Deck();
        Hit(player, Points.Later);
        Assert.Equal(Points.Health, Left(player, Points.Later));
        player.Raid.Frigate!.WeakPoints!.Reveal(Points.Later);
        Hit(player, Points.Later);
        Assert.InRange(Left(player, Points.Later), 1, Points.Health - 1);
    }

    [Fact]
    public void A_bullet_hurts_one_where_it_is()
    {
        ScriptedPlayer player = Deck();
        Hit(player, Points.Lid, away: 900);
        Assert.Equal(Points.Health, Left(player, Points.Lid));
        FiredShot shot = Hit(player, Points.Lid);
        Assert.InRange(Points.Health - Left(player, Points.Lid), 0.5 * shot.Damage.Damage.Physical, shot.Damage.Damage.Physical);
        Assert.Equal(Points.Health, Left(player, Points.First));
    }

    [Fact]
    public void The_pellets_of_an_energy_shotgun_hurt_one()
    {
        ScriptedPlayer player = Deck(FirearmRig.Loadout("DA_Item_Shotgun_Energy_Adjustable_01", 5));
        PelletTarget target = new(player.Raid.FrigateWeakPointCatalog!.Actor(Points.Lid), 0, 6, 0.1);
        player.Member.Weapons.Struck!(new PelletStrike(FirearmRig.InHand(player.Member.Inventory)!,
            new WeaponAim(Place(player, Points.Lid, 200), Place(player, Points.Lid, 200), Towards(player)), new PelletHits(0, [target], []), 2000));
        Assert.InRange(Left(player, Points.Lid), 0, Points.Health - 1);
    }

    [Fact]
    public void A_blow_hurts_one_once_per_attack()
    {
        ScriptedPlayer player = Deck();
        MeleeAttackDefinition attack = TestGameData.Data.Items.MeleeAttacksByClass[TestGameData.Items.RaiderTool.ItemClass].First();
        Vector3D towards = Towards(player);
        Vector3D feet = Place(player, Points.Lid, 110);
        MeleePose pose = new(feet with { Z = feet.Z - 100 }, false, Math.Atan2(towards.Y, towards.X), 0);
        Swing(1000);
        Swing(1000);
        Assert.Equal(Points.Health - attack.Damage, Left(player, Points.Lid), 1e-6);
        Swing(2000);
        Assert.Equal(Points.Health - (2 * attack.Damage), Left(player, Points.Lid), 1e-6);
        feet = Place(player, Points.Lid, 400);
        pose = pose with { Feet = feet with { Z = feet.Z - 100 } };
        Swing(3000);
        Assert.Equal(Points.Health - (2 * attack.Damage), Left(player, Points.Lid), 1e-6);
        return;

        void Swing(long startedAt) => player.Raid.MeleeHits.Land(player.Member, new MeleeStroke(attack, startedAt, new Vector3D(75, -40, 100), new Vector3D(75, 40, 100)), pose);
    }

    [Fact]
    public void An_explosion_hurts_those_within_its_reach()
    {
        ScriptedPlayer player = Deck();
        Explode(1000);
        Assert.Equal(Points.Health, Left(player, Points.Lid));
        Explode(150);
        Assert.InRange(Points.Health - Left(player, Points.Lid), 1, 40);
        Assert.Equal(Points.Health, Left(player, Points.Second));
        return;

        void Explode(double away) => _ = player.Raid.Arcs.Explode(
            new ArcExplosion(0, "Test", [], 0, false, "", 0, 0, "", 0, "", [new ArcAttackDamage(ArcDamageType.Explosive, 40)], new BlastArea("Area", 400, [], true), []),
            Place(player, Points.Lid, away), new RoundShooter(0, 0, 0, Place(player, Points.Lid, away), true), player.Raid.Clock());
    }

    [Fact]
    public void An_ARCs_bullet_hurts_the_one_it_ends_at()
    {
        ScriptedPlayer player = Deck();
        WorldArcs arcs = player.Raid.Arcs;
        WorldArc arc = arcs.Spawn(Arcs.Wasp, Place(player, Points.Lid, 5000), default)!;
        ArcWeapon weapon = TestGameData.Arc(Arcs.Wasp).Weapon!;
        Strike(100);
        Assert.Equal(Points.Health, Left(player, Points.Lid));
        Strike(Radius);
        Assert.Equal(Points.Health - weapon.Damage.Amount, Left(player, Points.Lid), 1e-6);
        return;

        void Strike(double away)
        {
            double now = player.Raid.Clock();
            Vector3D place = Place(player, Points.Lid, away);
            Vector3 way = new((float)Towards(player).X, (float)Towards(player).Y, 0);
            Vector3D muzzle = new(place.X - (1000 * way.X), place.Y - (1000 * way.Y), place.Z);
            ((IArcSurroundings)arcs).Launch(arc, weapon, muzzle, now,
                new ArcBulletFlight(muzzle, way * 10000, 5000, 0, new ArcBulletImpact(place, -way, way, 0.1), TestGameData.Arc(Arcs.Wasp).Profile.Shooting!));
            arcs.Advance(now + 0.2);
        }
    }

    [Fact]
    public void One_is_in_the_way_until_it_is_destroyed_and_its_panel_moves_aside()
    {
        ScriptedPlayer player = Deck();
        Assert.Equal((true, true, false), Blocked());
        double now = player.Raid.Clock();
        player.Raid.HurtShipWeakPoint(Points.Lid, Points.Health, player.Raid.WorldSeconds(now));
        Assert.Equal((false, true, false), Blocked());
        player.Service(now + Points.Seconds);
        player.Service(now + Points.Seconds + 0.1);
        Assert.Equal((false, false, true), Blocked());
        return;

        (bool Point, bool Shut, bool Open) Blocked() => (At(0), At(PanelAt), At(OpenPanelAt));

        bool At(double away) => ArrivalCollisionTests.Blocked(player.Raid.Collision!, Place(player, Points.Lid, away));
    }

    // The round with the ship: its weak points and panels, and the door two of them seal.
    private static RoundConfiguration Round()
    {
        RoundConfiguration condition = TestGameData.Data.MapConditions[Condition];
        DoorPlacement door = new("Ship", Points.Door)
        {
            StartAsPowered = true,
            OpeningSeconds = DoorSeconds,
            StopsClosing = new DoorStop(new TriggerBox(new Vector3D(0, 0, 100), default, new Vector3D(10, 200, 100)), Arcs: true),
        };
        return condition with
        {
            Frigate = condition.Frigate! with
            {
                Devices = Points.Design,
                Doors = [new FrigateDoor(door, [new TriggerBox(new Vector3D(300, 0, 100), default, new Vector3D(200, 200, 160))], ["First", "Second"], StaysOpen: false)],
            },
        };
    }

    private static ScriptedPlayer Player() => new(gameData: RealMaps.Game(GameNames.Maps.Dam), condition: Round()) { Member = { Vanished = true } };

    // Raiders whose clients have the ship, a moment after it came down.
    private static ScriptedRaiders Aboard()
    {
        ScriptedRaiders raid = new(Player());
        ReportShip(raid.First);
        raid.RunTo(raid.First.Raid.Frigate!.LandsAt!.Value + 1);
        return raid;
    }

    private static ScriptedPlayer Join(ScriptedRaiders raid, long id)
    {
        ScriptedPlayer player = raid.Join(id);
        player.Member.Vanished = true;
        ReportShip(player);
        raid.Run(2);
        return player;
    }

    private static void ReportShip(ScriptedPlayer player)
    {
        RoundFrigate frigate = player.Raid.Frigate!;
        player.ReportOwnCopy(frigate.LevelFile, frigate.Placed ? frigate.LevelFile + "_LevelInstance_0123456789abcdef_1" : frigate.LevelPackage);
    }

    private static void Destroy(ScriptedRaiders raid, int point) => raid.First.Raid.HurtShipWeakPoint(point, Points.Health, raid.World);

    // A raid whose ship has come down and is nothing but its weak points, and the panel of one of them.
    private static ScriptedPlayer Deck(PlayerLoadout? loadout = null)
    {
        RoundConfiguration round = Round();
        MapCollisionBuilder shapes = Builder();
        int ship = shapes.AddCell(round.Frigate!.Level, []);
        foreach (FrigateWeakPoint point in Points.Design.WeakPoints!)
        {
            Add("weak point", new Vector3((float)Radius, (float)Radius, 50), point.Location, 0, point.Actor, DoorPartKind.Breakable);
        }

        Vector3D lid = Points.Design.WeakPoints.First(point => point.Opens == Points.Panel).Location;
        Add("panel", new Vector3(5, 50, 50), lid, PanelAt, Points.Panel, DoorPartKind.ClosedLeaf);
        Add("panel", new Vector3(5, 50, 50), lid, OpenPanelAt, Points.Panel, DoorPartKind.OpenLeaf);
        ScriptedPlayer player = new(loadout: loadout ?? FirearmRig.Loadout(Rifle, 20), gameData: RealMaps.Game(GameNames.Maps.Dam), collision: ArrivalCollisionTests.Ground(),
            condition: round, arrivals: shapes.Build())
        {
            Member = { Vanished = true },
        };
        player.Possess();
        (_, double at) = player.Settle(30, 100);
        double lands = at + player.Raid.Frigate!.LandsAt!.Value - player.Raid.WorldSeconds(at);
        player.Service(lands + 0.1);
        player.Service(lands + 0.2);
        return player;

        void Add(string name, Vector3 half, Vector3D place, double away, string actor, DoorPartKind kind)
        {
            shapes.AddPlacement(shapes.AddBody(Body(name, boxes: [Box(half)]) with { TraceFlag = ComponentCollisionDefaults.ShapeComponentTraceFlag }), ship,
                At(place.X + away, place.Y, place.Z), Everything);
            shapes.MakeDoorPart(actor, kind);
        }
    }

    // A place this far along the ship from the middle of a weak point.
    private static Vector3D Place(ScriptedPlayer player, int point, double away)
    {
        Vector3D place = player.Raid.Frigate!.WeakPoints!.Design[point].Location;
        return player.Raid.Frigate.InWorld(place with { X = place.X + away });
    }

    // The way from such a place to the weak point.
    private static Vector3D Towards(ScriptedPlayer player)
    {
        double heading = player.Raid.Frigate!.Pose.Yaw * Math.PI / 180;
        return new Vector3D(-Math.Cos(heading), -Math.Sin(heading), 0);
    }

    private static double Left(ScriptedPlayer player, int point) => player.Raid.Frigate!.WeakPoints!.Health(point);

    // The player's client says that a bullet hit a weak point this far from its middle.
    private static FiredShot Hit(ScriptedPlayer player, int point, double away = Radius)
    {
        ulong actor = player.Raid.FrigateWeakPointCatalog!.Actor(point);
        FiredShot shot = FirearmRig.InHand(player.Member.Inventory)!;
        Vector3D at = Place(player, point, away);
        HitResult hit = new()
        {
            BlockingHit = true,
            Location = at,
            ImpactPoint = at,
            TraceStart = Place(player, point, away + 200),
            TraceEnd = at,
            HitObject = ActorInstanceHandle.Of(actor),
        };
        player.Raid.BulletHits.Sink!.Hit(new BulletHit(player.Member.Id, "", 1, BulletHitTarget.World, actor, null, hit, 0, null, 0) { Shot = shot });
        return shot;
    }

    private static int Count(ScriptedPlayer player, ChannelBunch expected) =>
        player.Sent.Count(bunch => bunch.Channel == expected.Channel && bunch.PayloadBits == expected.PayloadBits && bunch.Payload.SequenceEqual(expected.Payload));
}
