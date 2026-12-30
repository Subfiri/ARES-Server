using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;
using static Ares.Raid.Tests.World.Collision.SyntheticMaps;

namespace Ares.Raid.Tests.World;

/// <summary>The walls of ice of Pendola Pass, as its raiders get them, and what breaks them.</summary>
public sealed class IceBlockerTests
{
    // The wall the tests are about, and in the made-up doorway half its thickness.
    private const int Wall = 0;
    private const double Thickness = 10;

    private const string Rifle = "DA_Item_AssaultRifle_Burst_01";
    private const PlacementFlags Everything = PlacementFlags.BlocksPawn | PlacementFlags.BlocksClimbable | (PlacementFlags)(1u << (int)GameCollisionChannels.DamageOcclusion);

    [Fact]
    public void Every_client_gets_the_walls_and_what_happens_to_them()
    {
        ScriptedRaiders raid = new(new ScriptedPlayer(gameData: Data()) { Member = { Vanished = true } });
        ScriptedPlayer first = raid.First;
        ShowLevels(raid, first);
        RaidWorld world = first.Raid;
        IceBlockerStates walls = world.IceBlockers!;
        ScriptedPlayer second = Join(raid, 43);
        Assert.All(Enumerable.Range(0, walls.Count), wall => AssertOpened(first, wall));
        Assert.All(Enumerable.Range(0, walls.Count), wall => AssertOpened(second, wall));
        Assert.Equal($"ready={walls.Count}/{walls.Count} hurt=", first.Channels.IceBlockers);

        IceBlockerView whole = walls.View(Wall);
        Assert.True(walls.Hurt(Wall, ArcDamageType.Blunt, 40, raid.World));
        IceBlockerView cracked = walls.View(Wall);
        raid.Run(0.5);
        Assert.True(walls.Hurt(Wall, ArcDamageType.Thermal, 400, raid.World));
        IceBlockerView gone = walls.View(Wall);
        raid.Run(0.5);
        int channel = world.Channels.IceBlockers.Channel(Wall);
        foreach (ScriptedPlayer player in (ScriptedPlayer[])[first, second])
        {
            Assert.Single(player.Sent, bunch => Same(bunch, world.IceBlockerCatalog!.UpdateBunch(Wall, channel, whole, cracked)));
            Assert.Single(player.Sent, bunch => Same(bunch, world.IceBlockerCatalog!.UpdateBunch(Wall, channel, cracked, gone)));
        }

        Assert.Equal($"ready={walls.Count}/{walls.Count} hurt=0:Destroyed:0.0", first.Channels.IceBlockers);

        // Who comes later gets it as it is.
        AssertOpened(Join(raid, 44), Wall);

        // It freezes again, sooner when there is a flash freeze over it.
        raid.Run(walls.Design(Wall).RefreezeDelay + 1);
        Assert.True(walls.View(Wall).State is IceBlockerState.Resetting or IceBlockerState.Complete);
    }

    [Fact]
    public void A_client_has_a_wall_only_while_it_has_its_level()
    {
        ScriptedRaiders raid = new(new ScriptedPlayer(gameData: Data()) { Member = { Vanished = true } });
        ScriptedPlayer player = raid.First;
        ShowLevels(raid, player);
        int channel = player.Raid.Channels.IceBlockers.Channel(Wall);
        player.ReportVisible((player.Raid.IceBlockerCatalog!.Cell(Wall), false, false));
        raid.Run(2);
        Assert.Single(player.Sent, bunch => bunch.Channel == channel && bunch.CloseReason is not null);
        ShowLevels(raid, player);
        Assert.Equal(2, player.Sent.Count(bunch => bunch.Channel == channel && bunch.Opened));
    }

    [Fact]
    public void A_change_of_health_is_told_before_the_state_it_leaves()
    {
        ScriptedPlayer player = new(gameData: Data());
        IceBlockerCatalog catalog = player.Raid.IceBlockerCatalog!;
        ReplicationContext replication = player.Worlds.Replication;
        IceBlockerView whole = player.Raid.IceBlockers!.View(Wall);
        IceBlockerView broken = new(0, IceBlockerState.Destroyed, IceBlockerCollision.None, 0, 0, IceBlockerHealthChange.Physical);
        ActorContentBlock change = replication.Calls().Call(IceBlockerClasses.ActorClass, FunctionNames.MulticastOnHealthChanged, new Dictionary<string, object?>
        {
            [PropertyNames.CurrentHealth] = 0.0,
            [PropertyNames.PreviousHealth] = 100.0,
            [PropertyNames.HealthChangeType] = (ulong)IceBlockerHealthChange.Physical,
        }, RpcDirection.Multicast);
        ActorContentBlock values = replication.Encode(IceBlockerClasses.ActorClass, new Dictionary<string, object?>
        {
            [PropertyNames.CurrentIceBlockerState] = (ulong)IceBlockerState.Destroyed,
            [PropertyNames.CurrentCollisionBlockerType] = (ulong)IceBlockerCollision.None,
            [PropertyNames.CurrentIceCracksProgress] = 0.0,
            [PropertyNames.CurrentIceMeltingProgress] = 0.0,
        });

        Assert.True(Same(catalog.UpdateBunch(Wall, 7, whole, broken), Bunches.Actor(7, change, values)));

        // What only does something else, such as starting to freeze again, is no change of its health.
        Assert.True(Same(catalog.UpdateBunch(Wall, 7, whole with { Health = 0 }, broken), Bunches.Actor(7, values)));
    }

    [Fact]
    public void Another_map_has_none()
    {
        ScriptedPlayer player = new();
        Assert.Null(player.Raid.IceBlockers);
        Assert.Null(player.Raid.IceBlockerCatalog);
        Assert.Equal((0, ""), (player.Raid.Channels.IceBlockers.Count, player.Channels.IceBlockers));
    }

    [Fact]
    public void Bullets_break_the_wall_their_client_says_they_hit()
    {
        ScriptedPlayer player = Doorway(FirearmRig.Loadout(Rifle, 20));
        IceBlockerStates walls = player.Raid.IceBlockers!;
        FiredShot shot = FirearmRig.InHand(player.Member.Inventory)!;
        Vector3D face = Before(player, 0, 150);
        double damage = shot.Damage.Damage.Physical * ArcDamageCalculator.Falloff(player.Raid.GameData.ArcDamage, shot.Damage, 200) * (1 - walls.Design(Wall).BluntResistance);
        Hit(player, shot, face);
        Assert.Equal(100 - damage, walls.View(Wall).Health, 1e-3);

        // Not when it landed somewhere else.
        Hit(player, shot, face with { X = face.X + 1000 });
        Assert.Equal(100 - damage, walls.View(Wall).Health, 1e-3);

        // An incendiary round sets it on fire.
        Hit(player, FirearmRig.InHand(FirearmRig.Armed("DA_Item_AssaultRifle_LowTier_01_IncendiaryRounds", 20).Inventory)!, face);
        double health = walls.View(Wall).Health;
        walls.Advance(player.Raid.WorldSeconds(player.Raid.Clock()) + 1);
        Assert.Equal((IceBlockerHealthChange.Fire, true), (walls.View(Wall).Change, walls.View(Wall).Health < health));
    }

    /// <summary>
    /// A railgun's shot goes through characters, but ends in a wall. A client that says it hit the wall several times, such as
    /// each of its boxes, or something behind it, is not believed.
    /// </summary>
    [Fact]
    public void A_shot_that_goes_through_others_hurts_a_wall_once()
    {
        double once = Health(1);
        Assert.InRange(once, 1, 99);
        Assert.Equal(once, Health(3), 1e-6);
        return;

        static double Health(int hits)
        {
            ScriptedPlayer player = Doorway(FirearmRig.Loadout("DA_Item_Special_Railgun_01", 20));
            player.Member.Weapons.Apply(new WeaponInput(FirearmRig.Drawn, 0, 0, 0));
            BulletHitTests.Shoot(player, 1);
            Vector3D shooter = Before(player, 200, 150);
            player.Settle(30, player.Raid.Clock(), shooter);
            Vector3D face = Before(player, 0, 150);
            ActorInstanceHandle wall = ActorInstanceHandle.Of(player.Raid.IceBlockerCatalog!.Actor(Wall));
            HitResult hit = new() { BlockingHit = true, Location = face, ImpactPoint = face, TraceStart = shooter, TraceEnd = face, HitObject = wall };
            BulletHitTests.Call(player, new BulletHitReport(FunctionNames.ServerHandleClientPenetrationHits, 1, 5f, [.. Enumerable.Repeat(hit, hits)], []));
            Assert.Equal(1, player.Member.Weapons.ShotsFired);
            return player.Raid.IceBlockers!.View(Wall).Health;
        }
    }

    /// <summary>The client only says how far the pellets went.</summary>
    [Fact]
    public void The_pellets_of_an_energy_shotgun_break_a_wall()
    {
        ScriptedPlayer player = Doorway(FirearmRig.Loadout("DA_Item_Shotgun_Energy_Adjustable_01", 5));
        FiredShot shot = FirearmRig.InHand(player.Member.Inventory)!;
        Vector3D from = Before(player, 200, 150);
        PelletTarget target = new(player.Raid.IceBlockerCatalog!.Actor(Wall), 0, 6, 0.1);
        player.Member.Weapons.Struck!(new PelletStrike(shot, new WeaponAim(from, from, new Vector3D(-1, 0, 0)), new PelletHits(0, [target], []), 2000));
        Assert.InRange(player.Raid.IceBlockers!.View(Wall).Health, 1, 99);
    }

    [Fact]
    public void Blows_break_a_wall_once_per_attack_and_not_through_another()
    {
        ScriptedPlayer player = Doorway(FirearmRig.Loadout(Rifle, 20));
        IceBlockerStates walls = player.Raid.IceBlockers!;
        MeleeAttackDefinition attack = TestGameData.Data.Items.MeleeAttacksByClass[TestGameData.Items.RaiderTool.ItemClass].First();
        double taken = attack.Damage * (1 - walls.Design(Wall).MeleeResistance);
        MeleePose pose = new(Before(player, 50, 0), false, Math.PI, 0);
        Swing(1000);
        Swing(1000);
        Assert.Equal(100 - taken, walls.View(Wall).Health, 1e-6);

        MeleeAttackDefinition bash = TestGameData.Items.Bashes.Values.First();
        Assert.True(player.Raid.MeleeHits.Bash(player.Member, new BashStroke(bash, new Vector3D(-1, 0, 0)), pose));
        Assert.Equal(100 - taken - (bash.Damage * (1 - walls.Design(Wall).MeleeResistance)), walls.View(Wall).Health, 1e-6);

        // A ram finds nothing to push there.
        Assert.Null(player.Raid.MeleeHits.Rammed(player.Member, new RamSweep(pose.Feet, new Vector3D(-1, 0, 0), 1000, 0.1)));

        // Under the upper part of a damaged wall there is nothing to hit.
        Assert.True(walls.Hurt(Wall, ArcDamageType.Explosive, 40, 0));
        double health = walls.View(Wall).Health;
        Swing(2000);
        Assert.False(player.Raid.MeleeHits.Bash(player.Member, new BashStroke(bash, new Vector3D(-1, 0, 0)), pose));
        Assert.Equal((IceBlockerCollision.Half, health), (walls.View(Wall).Collision, walls.View(Wall).Health));

        // From behind the shield next to the wall an attack does not reach it.
        ScriptedPlayer other = Doorway(shieldAt: 40);
        other.Raid.MeleeHits.Land(other.Member, new MeleeStroke(attack, 1000, new Vector3D(75, -40, 100), new Vector3D(75, 40, 100)), new MeleePose(Before(other, 70, 0), true, Math.PI, 0));
        Assert.Equal(100, other.Raid.IceBlockers!.View(Wall).Health);
        return;

        void Swing(long startedAt) => player.Raid.MeleeHits.Land(player.Member, new MeleeStroke(attack, startedAt, new Vector3D(75, -40, 100), new Vector3D(75, 40, 100)), pose);
    }

    [Fact]
    public void An_explosion_breaks_a_wall_by_how_near_what_it_sees_of_it_is()
    {
        ScriptedPlayer player = Doorway();
        IceBlockerStates walls = player.Raid.IceBlockers!;
        ArcExplosion explosion = Explosion(400);

        // Near the floor 100 cm in front: that is how far the wall is it sees, and its middle, 200 cm up, is farther.
        Explode(player, explosion, Before(player, 100, 10));
        Assert.Equal(100 - (40 * 0.75), walls.View(Wall).Health, 0.1);
        Explode(player, explosion, Before(player, 500, 10));
        Assert.Equal(100 - (40 * 0.75), walls.View(Wall).Health, 0.1);

        // Behind the shield it does not see the foot of the wall.
        ScriptedPlayer other = Doorway(shieldAt: 60);
        Explode(other, explosion, Before(other, 100, 10));
        Assert.Equal(100, other.Raid.IceBlockers!.View(Wall).Health);
        Explode(other, explosion with { Area = explosion.Area with { Occluded = false } }, Before(other, 100, 10));
        Assert.InRange(other.Raid.IceBlockers.View(Wall).Health, 61, 99);
    }

    [Fact]
    public void Synthetic_ice_blocker_view_preserves_state_and_collision()
    {
        IceBlockerView broken = new(0, IceBlockerState.Destroyed, IceBlockerCollision.None, 0, 0, IceBlockerHealthChange.Physical);
        Assert.Equal(0, broken.Health);
        Assert.Equal(IceBlockerState.Destroyed, broken.State);
        Assert.Equal(IceBlockerCollision.None, broken.Collision);
        Assert.Equal(IceBlockerHealthChange.Physical, broken.Change);
    }

    /// <summary>On the real map too: a doorway may have something else in it on one side of the wall, but never on both.</summary>
    [RealDataFact]
    public void An_explosion_in_front_of_any_wall_of_the_map_reaches_it()
    {
        MapCollision map = RealMaps.Collision(GameNames.Maps.PendolaPass);
        ScriptedPlayer player = new(gameData: Data(), collision: map);
        IceBlockerStates walls = player.Raid.IceBlockers!;
        for (int wall = 0; wall < walls.Count; wall++)
        {
            Vector3D foot = walls.Design(wall).Location;
            (Vector3D one, Vector3D other) = IceWallCollisionTests.Through(map, player.Raid.Collision!.Doors!.Wall(wall, IceBlockerCollision.Full)[0], foot);
            Explode(player, Explosion(600), one with { Z = foot.Z + 20 });
            Explode(player, Explosion(600), other with { Z = foot.Z + 20 });
            Assert.Equal((IceBlockerState.Damaged, IceBlockerHealthChange.Physical), (walls.View(wall).State, walls.View(wall).Change));
        }
    }

    /// <summary>It bounces off the wall, and goes off on the floor in front of it.</summary>
    [RealDataFact]
    public void A_grenade_thrown_at_a_wall_breaks_it()
    {
        MapCollision map = RealMaps.Collision(GameNames.Maps.PendolaPass);
        ScriptedPlayer player = new(gameData: Data(), collision: map);
        ThrowableDefinition grenade = TestGameData.Data.Items.Throwables.First(WorldGrenades.IsStandardTimed);
        IceBlockerStates walls = player.Raid.IceBlockers!;
        for (int wall = 0; wall < walls.Count; wall++)
        {
            Vector3D foot = walls.Design(wall).Location;
            (Vector3D one, Vector3D other) = IceWallCollisionTests.Through(map, player.Raid.Collision!.Doors!.Wall(wall, IceBlockerCollision.Full)[0], foot);
            Throw(one, foot);
            Throw(other, foot);
            Assert.InRange(walls.View(wall).Health, 0, 99);
        }

        return;

        void Throw(Vector3D place, Vector3D foot)
        {
            Vector3D hand = place with { Z = foot.Z + 120 };
            RaidGrenade thrown = player.Raid.Grenades.Throw(new RoundShooter(0, 0, 0, hand, true), grenade, hand,
                new Vector3D(foot.X - hand.X, foot.Y - hand.Y, 0), player.Raid.Radius(grenade), 0, 0.2);
            player.Raid.Grenades.Tick(grenade.FuseSeconds!.Value + 0.1);
            Assert.True(thrown.Detonated);
        }
    }

    [Fact]
    public void The_bullets_of_arcs_break_the_wall_they_end_at()
    {
        ScriptedPlayer player = Doorway();
        IceBlockerStates walls = player.Raid.IceBlockers!;
        WorldArcs arcs = player.Raid.Arcs;
        WorldArc arc = arcs.Spawn(Arcs.Wasp, Before(player, 50000, 5000), default)!;
        ArcWeapon weapon = TestGameData.Arc(Arcs.Wasp).Weapon!;
        ArcShootingProfile profile = TestGameData.Arc(Arcs.Wasp).Profile.Shooting!;
        Strike(Before(player, 5, 150));
        Assert.Equal(100, walls.View(Wall).Health);
        Strike(Before(player, 0, 150));
        double resistance = weapon.Damage.Type == ArcDamageType.Blunt ? walls.Design(Wall).BluntResistance : 0;
        Assert.Equal(100 - (weapon.Damage.Amount * (1 - resistance)), walls.View(Wall).Health, 1e-6);
        return;

        // A bullet that takes a tenth of a second to a place from 1000 cm in front of it.
        void Strike(Vector3D place)
        {
            double now = player.Raid.Clock();
            Vector3D muzzle = place with { X = place.X + 1000 };
            ArcBulletImpact impact = new(place, Vector3.UnitX, -Vector3.UnitX, 0.1);
            ((IArcSurroundings)arcs).Launch(arc, weapon, muzzle, now, new ArcBulletFlight(muzzle, new Vector3(-10000, 0, 0), 5000, 0, impact, profile));
            arcs.Advance(now + 0.2);
        }
    }

    /// <summary>The foot of a giant on its way is asked for whom it would hit, tick after tick.</summary>
    [Fact]
    public void An_explosion_of_an_arc_breaks_a_wall_only_when_it_goes_off()
    {
        ScriptedPlayer player = Doorway();
        IceBlockerStates walls = player.Raid.IceBlockers!;
        IArcSurroundings arcs = player.Raid.Arcs;
        WorldArc arc = player.Raid.Arcs.Spawn(Arcs.Wasp, Before(player, 50000, 5000), default)!;
        _ = arcs.WouldReach(arc, Explosion(400), Before(player, 100, 10));
        Assert.Equal(100, walls.View(Wall).Health);
        _ = arcs.Reach(arc, Explosion(400), Before(player, 100, 10));
        Assert.Equal(100 - (40 * 0.75), walls.View(Wall).Health, 0.1);

        // A missile that hits the wall deals all of its damage, wherever it hits.
        _ = arcs.Reach(arc, Explosion(400), Before(player, 5, 150));
        Assert.Equal(100 - (40 * 0.75) - 40, walls.View(Wall).Health, 0.1);
    }

    private static RaidGameData Data()
    {
        RaidGameData data = RealMaps.Game(GameNames.Maps.PendolaPass);
        Assert.SkipWhen(data.Map.IceBlockers.IsEmpty, "The game data was extracted before it held the walls of ice.");
        return data;
    }

    // A raid on a map with nothing but the wall, 400 cm high and across X, and a shield 50 cm high that far in front of it.
    private static ScriptedPlayer Doorway(PlayerLoadout? loadout = null, double? shieldAt = null)
    {
        RaidGameData data = Data();
        IceBlocker wall = data.Map.IceBlockers[Wall];
        Vector3D foot = wall.Location;
        MapCollisionBuilder builder = Builder();
        int cell = builder.AddCell(wall.Cell, []);
        Place("whole", Thickness, 200, 0, 200);
        builder.MakeDoorPart(wall.Actor, DoorPartKind.WholeIceWall);
        Place("half", Thickness, 90, 0, 310);
        builder.MakeDoorPart(wall.Actor, DoorPartKind.HalfIceWall);
        if (shieldAt is { } away)
        {
            Place("shield", 2, 200, Thickness + away, 0);
        }

        ScriptedPlayer player = new(loadout: loadout, gameData: data, collision: builder.Build()) { Member = { Vanished = true } };
        player.Possess();
        return player;

        // Boxes placed as components offer their simple shapes to complex queries too.
        void Place(string name, double thickness, float halfHeight, double x, double z) => builder.AddPlacement(
            builder.AddBody(Body(name, boxes: [Box(new Vector3((float)thickness, 100, halfHeight))]) with { TraceFlag = ComponentCollisionDefaults.ShapeComponentTraceFlag }),
            cell, At(foot.X + x, foot.Y, foot.Z + z), Everything);
    }

    // A place this far in front of the made-up wall and this high.
    private static Vector3D Before(ScriptedPlayer player, double away, double height)
    {
        Vector3D foot = player.Raid.IceBlockers!.Design(Wall).Location;
        return new Vector3D(foot.X + Thickness + away, foot.Y, foot.Z + height);
    }

    // The player's client says that a bullet, from 200 cm away, hit the wall somewhere.
    private static void Hit(ScriptedPlayer player, FiredShot shot, Vector3D at)
    {
        ulong actor = player.Raid.IceBlockerCatalog!.Actor(Wall);
        player.Settle(30, player.Raid.Clock(), Before(player, 200, 150));
        HitResult hit = new() { BlockingHit = true, Location = at, ImpactPoint = at, TraceStart = Before(player, 200, 150), TraceEnd = at, HitObject = ActorInstanceHandle.Of(actor) };
        player.Raid.BulletHits.Sink!.Hit(new BulletHit(player.Member.Id, "", 1, BulletHitTarget.World, actor, null, hit, 0, null, 0) { Shot = shot });
    }

    // One of 40 explosive damage, which falls off evenly with the distance.
    private static ArcExplosion Explosion(double radius) =>
        new(0, "Test", [], 0, false, "", 0, 0, "", 0, "", [new ArcAttackDamage(ArcDamageType.Explosive, 40)], new BlastArea("Area", radius, [], true), []);

    private static void Explode(ScriptedPlayer player, ArcExplosion explosion, Vector3D place) =>
        _ = player.Raid.Arcs.Explode(explosion, place, new RoundShooter(0, 0, 0, place, true), player.Raid.Clock());

    private static ScriptedPlayer Join(ScriptedRaiders raid, long id)
    {
        ScriptedPlayer player = raid.Join(id);
        player.Member.Vanished = true;
        ShowLevels(raid, player);
        return player;
    }

    private static void ShowLevels(ScriptedRaiders raid, ScriptedPlayer player)
    {
        player.ReportVisible([.. player.Raid.GameData.Map.IceBlockers.Select(wall => wall.Cell).Distinct(StringComparer.Ordinal).Select(cell => (cell, true, false))]);
        raid.Run(2);
    }

    // A client got a wall as it is now.
    private static void AssertOpened(ScriptedPlayer player, int wall)
    {
        RaidWorld world = player.Raid;
        int channel = world.Channels.IceBlockers.Channel(wall);
        ChannelBunch open = Assert.Single(player.Sent, bunch => bunch.Channel == channel && bunch.Opened);
        Assert.Equal(world.IceBlockerCatalog!.OpenBunch(wall, channel, open.Sequence!.Value, world.IceBlockers!.View(wall)).Payload, open.Payload);
    }

    private static bool Same(ChannelBunch bunch, ChannelBunch expected) => bunch.Channel == expected.Channel && !bunch.PackageExports && bunch.PayloadBits == expected.PayloadBits
        && bunch.Payload.AsSpan(0, expected.Payload.Length).SequenceEqual(expected.Payload);
}
