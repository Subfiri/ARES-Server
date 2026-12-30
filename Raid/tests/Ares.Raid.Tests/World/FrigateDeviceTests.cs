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
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;
using static Ares.Raid.Tests.World.Collision.SyntheticMaps;

namespace Ares.Raid.Tests.World;

/// <summary>
/// The power cores of a made-up Frigate (<see cref="FrigateDeviceStatesTests.Design"/>) in a raid: how clients get them, how
/// raiders breach their shields, what hurts those, and when the wind stops for each player.
/// </summary>
public sealed class FrigateDeviceTests
{
    private const string Condition = "Frigate";
    private const string Rifle = "DA_Item_AssaultRifle_Burst_01";
    private const double Health = FrigateDeviceStatesTests.Health;

    // The shield the tests are about, which raiders can breach, and the other one of its core.
    private const int Shield = 0;
    private const int OtherShield = 1;

    // Half the width of a made-up cylinder, and where the shell in front of it begins.
    private const double Radius = 10;
    private const double ShellAt = 60;

    private const PlacementFlags Everything = PlacementFlags.BlocksPawn | (PlacementFlags)((1u << (int)GameCollisionChannels.DamageOcclusion) | (1u << (int)GameCollisionChannels.PlayerTraceProjectile));

    [Fact]
    public void A_raid_without_the_ship_or_with_older_game_data_has_none()
    {
        RoundConfiguration condition = TestGameData.Data.MapConditions[Condition];
        RoundConfiguration old = condition with { Frigate = condition.Frigate! with { Devices = null } };
        foreach (RoundConfiguration? round in (RoundConfiguration?[])[null, old])
        {
            ScriptedPlayer player = new(gameData: RealMaps.Game(GameNames.Maps.Dam), condition: round);
            Assert.Null(player.Raid.FrigateCatalog);
            Assert.Null(player.Raid.Frigate?.Devices);
            Assert.Equal((0, ""), (player.Raid.Channels.FrigateDevices.Count, player.Channels.FrigateCores));
        }

        RaidGameData data = RealMaps.Game(GameNames.Maps.Dam);
        Assert.Equal((false, true, false), (data.LacksFrigateDevices(null), data.LacksFrigateDevices(old), data.LacksFrigateDevices(Round())));
    }

    [Fact]
    public void Whoever_holds_on_to_a_shield_breaches_it_for_everyone()
    {
        ScriptedRaiders raid = Aboard();
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = Join(raid, 43);
        FrigateDeviceStates devices = player.Raid.Frigate!.Devices!;
        Assert.Equal("ready=3 breached=0 cancelled=0 winds=0x0 relay=0 out=0 shields=", player.Channels.FrigateCores);

        raid.StandAt(player, devices.Breaches[Shield]!.Value);
        raid.Press(player, Ids(player).Breach);
        raid.Run(1);
        Assert.True(devices.Holds(Shield, player.Member.Id));
        Assert.False(devices.Shield(Shield).Breached);
        raid.Run(6);
        Assert.True(devices.Shield(Shield).Breached);
        Assert.StartsWith("ready=3 breached=1 cancelled=0", player.Channels.FrigateCores, StringComparison.Ordinal);
        Assert.StartsWith("ready=3 breached=0 cancelled=0", other.Channels.FrigateCores, StringComparison.Ordinal);

        // Both got the states of everything aboard once with it, and nothing of it on the core's own channel.
        Assert.All((ScriptedPlayer[])[player, other], raider =>
        {
            Assert.Equal(1, Count(raider, raider.Raid.State.FrigateManager!.Value.Channel, raider.Raid.State.FrigateStatesContent(devices)));
            Assert.Single(raider.Sent, bunch => bunch.Channel == raider.Raid.Channels.FrigateDevices.Channel(0));
        });
    }

    /// <summary>The client says with the press that the character has to take its raider tool in hand first.</summary>
    [Fact]
    public void A_breach_takes_longer_when_the_raider_tool_has_to_be_drawn()
    {
        (double inHand, _) = Seconds(PendulumInput.PressRequest);
        (double drawn, double putAway) = Seconds(PendulumInput.PressRequest | PendulumInput.EquipToolRequestFlag);
        Assert.InRange(inHand, 5, 6);
        Assert.Equal(putAway + TestGameData.Items.RaiderTool.EquipSeconds, drawn - inHand, 0.01);
        return;

        static (double Hold, double PutAway) Seconds(int request)
        {
            ScriptedRaiders raid = Aboard();
            ScriptedPlayer player = raid.First;
            FrigateDeviceStates devices = player.Raid.Frigate!.Devices!;
            raid.StandAt(player, devices.Breaches[Shield]!.Value);
            double pressed = raid.World;
            double putAway = player.Member.Weapons.PutAwaySeconds;
            raid.Press(player, Ids(player).Breach, request);
            return (devices.Shield(Shield).Hold!.Value.EndsAt - pressed, putAway);
        }
    }

    [Theory]
    [InlineData("moves")]
    [InlineData("downed")]
    [InlineData("disconnected")]
    public void Whoever_is_torn_away_from_a_shield_leaves_it_to_the_others(string what)
    {
        ScriptedRaiders raid = Aboard();
        ScriptedPlayer player = raid.First;
        FrigateDeviceStates devices = player.Raid.Frigate!.Devices!;
        raid.StandAt(player, devices.Breaches[Shield]!.Value);
        raid.Press(player, Ids(player).Breach);
        raid.Run(1);
        Assert.True(devices.Holds(Shield, player.Member.Id));
        switch (what)
        {
            case "moves":
                raid.Move(player);
                break;
            case "disconnected":
                raid.Disconnect(player);
                player.Service(player.Raid.Clock() + 0.1);
                break;
            default:
                player.Suffer(what);
                break;
        }

        if (what != "disconnected")
        {
            raid.Run(0.5);
        }

        Assert.True(devices.Breachable(Shield));
    }

    [Fact]
    public void Who_is_too_far_away_does_not_reach_a_shield()
    {
        ScriptedRaiders raid = Aboard();
        ScriptedPlayer player = raid.First;
        FrigateDeviceStates devices = player.Raid.Frigate!.Devices!;
        raid.HoldWhileWalkingUp(player, Ids(player).Breach, devices.Breaches[Shield]!.Value, 600);
        Assert.True(devices.Breachable(Shield));
    }

    [Fact]
    public void Clients_get_the_state_of_a_door_once()
    {
        ScriptedRaiders raid = Aboard();
        ScriptedPlayer first = raid.First;
        FrigateDeviceStates devices = first.Raid.Frigate!.Devices!;
        WorldState state = first.Raid.State;
        int manager = state.FrigateManager!.Value.Channel;
        devices.ShowDoor("Door_1", DoorState.Start(true, false, false, true));
        raid.Run(1);
        Assert.Equal(1, Count(first, manager, state.FrigateDoorStatesContent(devices)));

        ScriptedPlayer late = Join(raid, 43);
        Assert.Equal(1, Count(late, manager, state.FrigateArrivalContent(first.Raid.Frigate, landed: true)));
        Assert.Equal(0, Count(late, manager, state.FrigateDoorStatesContent(devices)));
    }

    [Fact]
    public void Who_comes_later_gets_everything_as_it_is()
    {
        ScriptedRaiders raid = Aboard();
        ScriptedPlayer first = raid.First;
        RaidWorld world = first.Raid;
        FrigateDeviceStates devices = world.Frigate!.Devices!;
        PutOut(raid, 0);
        ScriptedPlayer late = Join(raid, 43);

        WorldState state = world.State;
        int manager = state.FrigateManager!.Value.Channel;
        Assert.Equal(1, Count(late, manager, state.FrigateArrivalContent(world.Frigate, landed: true)));
        Assert.Equal(0, Count(late, manager, state.FrigateStatesContent(devices)));
        Assert.Equal(devices.StoppedWinds, late.Channels.StoppedShipWinds);
        for (int device = 0; device < world.FrigateCatalog!.Count; device++)
        {
            int channel = world.Channels.FrigateDevices.Channel(device);
            ChannelBunch open = Assert.Single(late.Sent, bunch => bunch.Channel == channel);
            Assert.True(open.Opened);
            Assert.Equal(world.FrigateCatalog.OpenBunch(device, channel, open.Sequence!.Value, world.FrigateCatalog.View(devices, device)).Payload, open.Payload);
        }

        // The first one was told that the core went out and what the relay got, on the channels they had.
        Assert.Equal([2, 1, 2], Enumerable.Range(0, world.FrigateCatalog.Count).Select(device => first.Sent.Count(bunch => bunch.Channel == world.Channels.FrigateDevices.Channel(device))));
    }

    /// <summary>The client stops the wind when it learns of it, so the character's simulation does with the client's confirmation, not before.</summary>
    [Fact]
    public void The_wind_stops_for_each_player_once_their_client_knows()
    {
        ScriptedRaiders raid = Aboard();
        ScriptedPlayer player = raid.First;
        FrigateDeviceStates devices = player.Raid.Frigate!.Devices!;
        Assert.True(devices.Hurt(Shield, Health, raid.World));
        Assert.Equal((0b010u, 0u), (devices.StoppedWinds, player.Channels.StoppedShipWinds));

        player.HoldAcknowledgements = true;
        raid.Run(0.5);
        Assert.Equal(0u, player.Channels.StoppedShipWinds);
        player.HoldAcknowledgements = false;
        raid.Run(0.5);
        Assert.Equal(0b010u, player.Channels.StoppedShipWinds);

        Assert.True(devices.Hurt(OtherShield, Health, raid.World));
        raid.Run(0.5);
        Assert.Equal(0b011u, player.Channels.StoppedShipWinds);
    }

    /// <summary>What the client has confirmed counts, even while it has yet to hear of the next wind that stops.</summary>
    [Fact]
    public void A_wind_that_stops_after_another_does_not_hold_the_first_one_up()
    {
        ScriptedRaiders raid = Aboard();
        ScriptedPlayer player = raid.First;
        FrigateDeviceStates devices = player.Raid.Frigate!.Devices!;
        Assert.True(devices.Hurt(Shield, Health, raid.World));
        raid.Run(0.1);
        Assert.Equal(0u, player.Channels.StoppedShipWinds);

        player.HoldAcknowledgements = true;
        Assert.True(devices.Hurt(OtherShield, Health, raid.World));
        raid.Run(0.5);
        Assert.Equal(0b010u, player.Channels.StoppedShipWinds);
        player.HoldAcknowledgements = false;
        raid.Run(0.5);
        Assert.Equal(0b011u, player.Channels.StoppedShipWinds);
    }

    /// <summary>A client takes only as many states as it knows from the first time on, so all of them have to be in it.</summary>
    [Fact]
    public void A_client_gets_every_state_and_that_a_core_is_out()
    {
        ScriptedRaiders raid = Aboard();
        RaidWorld world = raid.First.Raid;
        FrigateDeviceStates devices = world.Frigate!.Devices!;
        Dictionary<string, object?> start = Decode(ClassPaths.FrigateRoundManager, world.State.FrigateArrivalContent(world.Frigate, landed: true));
        Assert.Equal(new object?[devices.Design.States.Count].Select(object? (_) => 0UL), Assert.IsType<IEnumerable<object?>>(start[PropertyNames.FrigateActorStates], exactMatch: false));
        Assert.Equal(devices.Design.Doors.Select(object? (door) => door.State), Assert.IsType<IEnumerable<object?>>(start[PropertyNames.FrigateDoorStates], exactMatch: false));

        Assert.Single(Open(0));
        PutOut(raid, 0);
        object?[] states = [.. Assert.IsType<IEnumerable<object?>>(Decode(ClassPaths.FrigateRoundManager, world.State.FrigateStatesContent(devices))[PropertyNames.FrigateActorStates], exactMatch: false)];
        Assert.Equal(devices.Design.States.Count, states.Length);
        Assert.Equal((ulong)FrigateDeviceState.Switched, states[devices.Design.States.Index().First(state => state.Item == "CoreExhaust").Index]);

        // Whoever gets the core's channel only now hears that it went out, and how many the relay has.
        Assert.Equal(world.State.Replication.Calls().Call(ClassPaths.FrigatePowerCore, FunctionNames.MulticastOnFullyDestroyed, new Dictionary<string, object?>(), RpcDirection.Multicast).Payload,
            Open(0)[1].Payload);
        Assert.Equal(1, Decode(ClassPaths.FrigateRelay, Assert.Single(Open(world.FrigateCatalog!.Count - 1)))[PropertyNames.Activations]);
        return;

        List<ActorContentBlock> Open(int device)
        {
            ChannelBunch bunch = world.FrigateCatalog!.OpenBunch(device, 1, 1, world.FrigateCatalog.View(devices, device));
            BitReader reader = new(bunch.Payload, bunch.PayloadBits);
            Assert.True(NetGuid.IsStatic(NetGuid.Read(reader)));
            List<ActorContentBlock> blocks = [];
            while (reader.Remaining > 0)
            {
                blocks.Add(ActorContentBlock.Read(reader));
            }

            return blocks;
        }

        static Dictionary<string, object?> Decode(string classPath, ActorContentBlock content) =>
            new PropertyCodec(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole])).Decode(new PropertyLayout(GameReplication.Catalog, classPath), content, swapActorRoles: false);
    }

    [Fact]
    public void ARCs_hear_a_core_whose_shield_takes_damage()
    {
        ScriptedPlayer player = Deck();
        Vector3D core = player.Raid.Frigate!.Devices!.Cores[0];
        Assert.NotNull(player.Raid.Arcs.Spawn(Arcs.Wasp, core with { Z = core.Z + 1500 }, default));
        Hit(player, Cylinder(player), Face(player));
        double now = player.Raid.Clock();
        player.Service(now + 0.1);
        player.Service(now + 0.2);
        Assert.Contains(player.Raid.Arcs.AlertnessEvents, entry => entry.Change.Cause.Sense == ArcSense.WorldNoise);
    }

    [Fact]
    public void A_bullet_hurts_a_shield_only_at_its_cylinder()
    {
        ScriptedPlayer player = Deck();
        (ulong actor, _, _) = Ids(player);

        // Its shell takes nothing, whatever the client calls the place.
        Hit(player, new NetObjectReference(NetObjectReference.PathGuid, new NetObjectReference(actor), FrigateDeviceMembers.Shell), Place(player, ShellAt, 0));
        Hit(player, Cylinder(player), Place(player, 700, 0));
        Assert.Equal(Health, Left(player));

        FiredShot shot = Hit(player, Cylinder(player), Face(player));
        double damage = Health - Left(player);
        Assert.InRange(damage, 0.5 * shot.Damage.Damage.Physical, shot.Damage.Damage.Physical);
        Hit(player, new NetObjectReference(NetObjectReference.PathGuid, new NetObjectReference(actor), FrigateDeviceMembers.Cylinder), Face(player));
        Assert.Equal(Health - (2 * damage), Left(player), 1e-3);
    }

    /// <summary>A client says no more of an energy shotgun's pellets than whom they hit, so what is in their way counts.</summary>
    [Fact]
    public void The_pellets_of_an_energy_shotgun_need_the_shell_out_of_the_way()
    {
        ScriptedPlayer player = Deck(FirearmRig.Loadout("DA_Item_Shotgun_Energy_Adjustable_01", 5));
        Fire();
        Assert.Equal(Health, Left(player));
        Breach(player);
        Fire();
        Assert.InRange(Left(player), 1, Health - 1);
        return;

        void Fire()
        {
            FiredShot shot = FirearmRig.InHand(player.Member.Inventory)!;
            PelletTarget target = new(Ids(player).Shield, 0, 6, 0.1);
            player.Member.Weapons.Struck!(new PelletStrike(shot, new WeaponAim(Place(player, 200, 0), Place(player, 200, 0), Towards(player)), new PelletHits(0, [target], []), 2000));
        }
    }

    [Fact]
    public void Blows_hurt_a_shield_once_per_attack_even_through_its_shell()
    {
        ScriptedPlayer player = Deck(FirearmRig.Loadout(Rifle, 20));
        MeleeAttackDefinition attack = TestGameData.Data.Items.MeleeAttacksByClass[TestGameData.Items.RaiderTool.ItemClass].First();
        Vector3D towards = Towards(player);
        MeleePose pose = new(Place(player, 110, -100), false, Math.Atan2(towards.Y, towards.X), 0);
        Swing(1000);
        Swing(1000);
        Assert.Equal(Health - attack.Damage, Left(player), 1e-6);
        Swing(2000);
        Assert.Equal(Health - (2 * attack.Damage), Left(player), 1e-6);

        // From far off it does nothing.
        pose = pose with { Feet = Place(player, 400, -100) };
        Swing(3000);
        Assert.Equal(Health - (2 * attack.Damage), Left(player), 1e-6);
        return;

        void Swing(long startedAt) => player.Raid.MeleeHits.Land(player.Member, new MeleeStroke(attack, startedAt, new Vector3D(75, -40, 100), new Vector3D(75, 40, 100)), pose);
    }

    [Fact]
    public void An_explosion_hurts_a_shield_through_its_shell_but_not_from_out_of_its_reach()
    {
        ScriptedPlayer player = Deck();
        Explode(1000);
        Assert.Equal(Health, Left(player));
        Explode(150);
        double near = Health - Left(player);
        Assert.InRange(near, 1, 40);
        Breach(player);
        Explode(30);
        Assert.InRange(Health - near - Left(player), near, 40);
        return;

        void Explode(double away) => _ = player.Raid.Arcs.Explode(
            new ArcExplosion(0, "Test", [], 0, false, "", 0, 0, "", 0, "", [new ArcAttackDamage(ArcDamageType.Explosive, 40)], new BlastArea("Area", 400, [], true), []),
            Place(player, away, 0), new RoundShooter(0, 0, 0, Place(player, away, 0), true), player.Raid.Clock());
    }

    [Fact]
    public void An_ARCs_bullet_hurts_the_cylinder_it_ends_at()
    {
        ScriptedPlayer player = Deck();
        WorldArcs arcs = player.Raid.Arcs;
        WorldArc arc = arcs.Spawn(Arcs.Wasp, Place(player, 5000, 500), default)!;
        ArcWeapon weapon = TestGameData.Arc(Arcs.Wasp).Weapon!;
        Strike(Place(player, ShellAt, 0));
        Assert.Equal(Health, Left(player));
        Strike(Face(player));
        Assert.Equal(Health - weapon.Damage.Amount, Left(player), 1e-6);
        return;

        void Strike(Vector3D place)
        {
            double now = player.Raid.Clock();
            Vector3 way = new((float)Towards(player).X, (float)Towards(player).Y, 0);
            Vector3D muzzle = new(place.X - (1000 * way.X), place.Y - (1000 * way.Y), place.Z);
            ((IArcSurroundings)arcs).Launch(arc, weapon, muzzle, now,
                new ArcBulletFlight(muzzle, way * 10000, 5000, 0, new ArcBulletImpact(place, -way, way, 0.1), TestGameData.Arc(Arcs.Wasp).Profile.Shooting!));
            arcs.Advance(now + 0.2);
        }
    }

    [Fact]
    public void Its_shell_and_cylinder_are_in_the_way_until_they_are_gone()
    {
        ScriptedPlayer player = Deck();
        Assert.Equal((true, true), Blocked());
        Breach(player);
        Assert.Equal((false, true), Blocked());
        Assert.True(player.Raid.Frigate!.Devices!.Hurt(Shield, Health, player.Raid.WorldSeconds(player.Raid.Clock())));
        Assert.Equal((false, false), Blocked());
        return;

        (bool Shell, bool Cylinder) Blocked() =>
            (ArrivalCollisionTests.Blocked(player.Raid.Collision!, Place(player, ShellAt, 0)), ArrivalCollisionTests.Blocked(player.Raid.Collision!, Place(player, 0, 0)));
    }

    // The round with the ship, and aboard it what the tests are about.
    private static RoundConfiguration Round(FrigateDevices? design = null)
    {
        RoundConfiguration condition = TestGameData.Data.MapConditions[Condition];
        FloatCurveKey[] steady = [new(0, 1, CurveInterpolation.Linear, 0, 0), new(10, 1, CurveInterpolation.Linear, 0, 0)];
        return condition with
        {
            Frigate = condition.Frigate! with
            {
                Devices = design ?? FrigateDeviceStatesTests.Design,
                Winds = [.. FrigateDeviceStatesTests.Winds.Select(wind => new FrigateWind(wind, new Vector3D(0, 0, 90000), 0, new Vector3D(100, 100, 100), 400, 0, steady, steady))],
            },
        };
    }

    /// <summary>Raiders whose clients have the ship, a moment after it came down.</summary>
    /// <param name="design">What is aboard, or null for what these tests are about.</param>
    internal static ScriptedRaiders Aboard(FrigateDevices? design = null)
    {
        ScriptedRaiders raid = new(new ScriptedPlayer(gameData: RealMaps.Game(GameNames.Maps.Dam), condition: Round(design)) { Member = { Vanished = true } });
        ReportShip(raid.First);
        raid.RunTo(raid.First.Raid.Frigate!.LandsAt!.Value + 1);
        return raid;
    }

    /// <summary>One more of them.</summary>
    internal static ScriptedPlayer Join(ScriptedRaiders raid, long id)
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

    // Destroys all shields of a core.
    private static void PutOut(ScriptedRaiders raid, int core)
    {
        FrigateDeviceStates devices = raid.First.Raid.Frigate!.Devices!;
        foreach ((int index, FrigateShield shield) in devices.Design.Shields.Index())
        {
            if (devices.Design.Cores[core].Shields.Contains(shield.Actor))
            {
                Assert.True(devices.Hurt(index, Health, raid.World));
            }
        }

        raid.Run(1);
    }

    // A raid whose ship has come down and is nothing but the shield: its cylinder, and 60 cm in front of it a shell that turns aside.
    private static ScriptedPlayer Deck(PlayerLoadout? loadout = null)
    {
        RoundConfiguration round = Round();
        MapCollisionBuilder shapes = Builder();
        int ship = shapes.AddCell(round.Frigate!.Level, []);
        FrigateShield design = FrigateDeviceStatesTests.Design.Shields[Shield];
        Add("cylinder", new Vector3((float)Radius, (float)Radius, 50), 0, 0, DoorPartKind.Breakable);
        Add("shell", new Vector3(5, 50, 50), ShellAt + 5, 0, DoorPartKind.ClosedLeaf);
        Add("shell", new Vector3(5, 50, 50), ShellAt + 5, 300, DoorPartKind.OpenLeaf);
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

        void Add(string name, Vector3 half, double x, double y, DoorPartKind kind)
        {
            shapes.AddPlacement(shapes.AddBody(Body(name, boxes: [Box(half)]) with { TraceFlag = ComponentCollisionDefaults.ShapeComponentTraceFlag }), ship,
                At(design.Cylinder.X + x, design.Cylinder.Y + y, design.Cylinder.Z), Everything);
            shapes.MakeDoorPart(design.Actor, kind);
        }
    }

    // A place this far in front of the middle of the shield's cylinder and this much above it.
    private static Vector3D Place(ScriptedPlayer player, double away, double height)
    {
        Vector3D cylinder = FrigateDeviceStatesTests.Design.Shields[Shield].Cylinder;
        return player.Raid.Frigate!.InWorld(new Vector3D(cylinder.X + away, cylinder.Y, cylinder.Z + height));
    }

    private static Vector3D Face(ScriptedPlayer player) => Place(player, Radius, 0);

    // The way from such a place to the cylinder.
    private static Vector3D Towards(ScriptedPlayer player)
    {
        double heading = player.Raid.Frigate!.Pose.Yaw * Math.PI / 180;
        return new Vector3D(-Math.Cos(heading), -Math.Sin(heading), 0);
    }

    private static (ulong Shield, ulong Cylinder, ulong Breach) Ids(ScriptedPlayer player) => player.Raid.FrigateCatalog!.Ids(Shield);

    private static NetObjectReference Cylinder(ScriptedPlayer player) => new(Ids(player).Cylinder);

    private static double Left(ScriptedPlayer player) => player.Raid.Frigate!.Devices!.Shield(Shield).Health;

    // A raider pries the shell aside.
    private static void Breach(ScriptedPlayer player)
    {
        FrigateDeviceStates devices = player.Raid.Frigate!.Devices!;
        double now = player.Raid.Clock();
        Assert.True(devices.TryBreach(Shield, player.Member.Id, player.Raid.WorldSeconds(now)));
        player.Service(now + 0.1);
        player.Service(now + 0.2);
        Assert.True(devices.Shield(Shield).Breached);
    }

    // The player's client says that a bullet, from 200 cm away, hit a component of the shield somewhere.
    private static FiredShot Hit(ScriptedPlayer player, NetObjectReference component, Vector3D at)
    {
        ulong actor = Ids(player).Shield;
        FiredShot shot = FirearmRig.InHand(player.Member.Inventory)!;
        HitResult hit = new()
        {
            BlockingHit = true,
            Location = at,
            ImpactPoint = at,
            TraceStart = Place(player, 200, 0),
            TraceEnd = at,
            HitObject = ActorInstanceHandle.Of(actor),
            Component = component,
        };
        player.Raid.BulletHits.Sink!.Hit(new BulletHit(player.Member.Id, "", 1, BulletHitTarget.World, actor, null, hit, 0, null, 0) { Shot = shot });
        return shot;
    }

    private static int Count(ScriptedPlayer player, int channel, ActorContentBlock content)
    {
        ChannelBunch expected = Bunches.Actor(channel, content);
        return player.Sent.Count(bunch => bunch.Channel == channel && bunch.PayloadBits == expected.PayloadBits && bunch.Payload.SequenceEqual(expected.Payload));
    }
}
