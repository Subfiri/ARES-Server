using System.Numerics;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>The barricade of the game data: how a raider puts it up, what clients are shown of it, and what it is in the way of.</summary>
public sealed class PlayerBarricadesTests
{
    private const long Self = 42;
    private const long Other = 43;

    // Half the thickness of the made-up barricade.
    private const int Half = 20;

    private static readonly PlacementFlags s_everything = PlacementFlags.BlocksPawn
        | CollisionChannelMask.Of(CollisionChannel.Visibility) | CollisionChannelMask.Of(GameCollisionChannels.DamageOcclusion);

    [RealDataFact]
    public void The_kit_can_be_held()
    {
        BarricadeDefinition kit = Kit();
        ItemDefinition item = TestGameData.Data.Items.ByTechnicalName[kit.TechnicalName];
        ItemTraits traits = TestGameData.Items.Traits.Of(item.UsableIndex);

        Assert.Equal((kit, kit.ItemClass), (traits.Barricade, traits.HeldClass));
        Assert.Equal(kit, HandItemUse.Of(traits)?.Barricade);
        Assert.Equal(kit.ItemClass, TestGameData.Items.HeldItemClasses[checked((ushort)item.UsableIndex)]);
    }

    [RealDataTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Holding_the_button_puts_it_up_and_takes_it_from_the_stack(bool toTheEnd)
    {
        const ulong Held = 36;
        const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
        const ulong Hold = Allowed | (1UL << WeaponProtocol.FireDownBit);
        const uint Start = 90;
        BarricadeDefinition kit = Kit();
        RaidInventory inventory = new(TestGameData.Items,
            HealingItemUseTests.AddBeltItem(WeaponTests.WithWeapons(), 0, TestGameData.Data.Items.ByTechnicalName[kit.TechnicalName].AssetId, 1));
        ContainerItem?[] slots = [.. inventory.Containers[inventory.Loadout].Items];
        Guid id = inventory.Containers[inventory.Belt].Items[0]!.Id;
        Dictionary<Guid, ulong> objects = new()
        {
            [slots[InventoryBlackboard.Firearm1Slot]!.Id] = 30,
            [slots[InventoryBlackboard.UnarmedSlot]!.Id] = 34,
            [id] = Held,
        };
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        MinePlacing looking = new(DeployPlacementTests.World(DeployPlacementTests.Ground()), new CameraView(new Vector3D(0, 0, 160), new Rotator(-45, 0, 0)), () => [], 12.5);
        uint end = Start + (uint)Math.Ceiling(Math.Round(kit.HoldDuration * PawnBlackboard.TimePerTick / PawnBlackboard.TickSeconds) / PawnBlackboard.TimePerTick);
        for (uint frame = 30; frame < Start; frame++)
        {
            Apply(frame, Allowed);
        }

        Apply(Start, Hold | (1UL << WeaponProtocol.FirePressedBit));
        MineBeingPlaced placing = Assert.NotNull(weapons.UseState!.Value.Placing);
        Assert.InRange(placing.Place.Location.X, 159, 161);
        for (uint frame = Start + 1; frame < end; frame++)
        {
            Apply(frame, toTheEnd || frame < end - 5 ? Hold : Allowed);
        }

        Assert.Empty(weapons.TakePlacedBarricades());
        Apply(end, toTheEnd ? Hold : Allowed);

        Assert.Equal(toTheEnd ? [new PlacedBarricade(kit, placing.Place, end)] : [], weapons.TakePlacedBarricades());
        Assert.Equal(toTheEnd ? 0 : 1, inventory.Containers[inventory.Belt].Items.Count(item => item?.Id == id));
        return;

        void Apply(uint frame, ulong flags) => weapons.Apply(new WeaponInput(frame, flags, frame >= 40 ? Held : 0, frame >= 40 ? (byte)1 : (byte)0), objects, placing: looking);
    }

    [RealDataFact]
    public void A_client_gets_a_barricade_near_it_and_what_happens_to_it()
    {
        ScriptedRaiders raid = Raid();
        ScriptedPlayer player = raid.First;
        RaidBarricade far = Place(player, raid.World, player.Raid.GameData.Mines.CullDistance + 1000);
        RaidBarricade near = Place(player, raid.World);
        raid.Run(1);

        BarricadeBunches bunches = player.Raid.BarricadeBunches;
        Assert.Single(Opened(player));
        Assert.Equal((0, 0), (Count(player, bunches.FullHealthBunch(far, 0)), Count(player, bunches.FullHealthBunch(near, 0))));

        // The first damage comes after the full health, so that the client sees a loss.
        Assert.True(player.Raid.Barricades.Hurt(near.Index, 300, null, raid.World));
        raid.Run(1);
        RaidBarricade hurt = player.Raid.Barricades.All[near.Index];
        Assert.Equal((1, 1), (Count(player, bunches.FullHealthBunch(near, 0)), Count(player, bunches.HealthBunch(hurt, 0))));
        Assert.True(First(player, bunches.FullHealthBunch(near, 0)) < First(player, bunches.HealthBunch(hurt, 0)));

        Assert.True(player.Raid.Barricades.Hurt(near.Index, 300, null, raid.World));
        raid.Run(1);
        RaidBarricade broken = player.Raid.Barricades.All[near.Index];
        Assert.Equal(BarricadePhase.Broken, broken.Phase);
        Assert.Equal((1, 1, 1, 1), (Count(player, bunches.FullHealthBunch(near, 0)), Count(player, bunches.HealthBunch(broken, 0)), Count(player, bunches.EndBunch(broken, 0)), Destroyed(player)));
        Assert.True(First(player, bunches.HealthBunch(broken, 0)) < First(player, bunches.EndBunch(broken, 0)));
    }

    [RealDataFact]
    public void Who_comes_later_gets_a_damaged_barricade_as_it_is()
    {
        ScriptedRaiders raid = Raid();
        RaidBarricade placed = Place(raid.First, raid.World);
        Assert.True(raid.First.Raid.Barricades.Hurt(placed.Index, 300, null, raid.World));
        raid.Run(1);

        ScriptedPlayer late = raid.Join(Other, InventoryTests.StandardLoadout() with { UserId = Other });
        raid.StandAt(late, raid.First.Member.Spawn.Location);
        raid.Run(1);
        BarricadeBunches bunches = late.Raid.BarricadeBunches;
        Assert.Single(Opened(late));
        Assert.Equal((1, 1), (Count(late, bunches.FullHealthBunch(placed, 0)), Count(late, bunches.HealthBunch(late.Raid.Barricades.All[placed.Index], 0))));
    }

    [RealDataFact]
    public void A_bullet_hurts_the_barricade_its_client_names()
    {
        ScriptedPlayer session = Raid(armed: true).First;
        (int index, _, _, Vector3D there, _, _, double health) = Place(session, 0);
        HitResult result = new()
        {
            BlockingHit = true,
            Location = there,
            ImpactPoint = there,
            TraceStart = there with { X = there.X - 500 },
            TraceEnd = there with { X = there.X + 500 },
        };
        BulletHit hit = new BulletHit(Self, FunctionNames.ServerHandleClientHitOnPawn, 1, BulletHitTarget.World, BarricadeBunches.Guid(index), null, result, 19000, there, 0)
            .FromHand(session.Raid);

        session.Raid.BulletHits.Sink!.Hit(hit with { Actor = BarricadeBunches.Guid(index + 1) });
        session.Raid.BulletHits.Sink!.Hit(hit with { Shot = null });
        Assert.Equal(health, session.Raid.Barricades.All[index].Health);
        session.Raid.BulletHits.Sink!.Hit(hit);
        Assert.InRange(session.Raid.Barricades.All[index].Health, 1, health - 1);
    }

    [RealDataFact]
    public void Bullets_and_explosions_reach_only_the_barricade_they_land_on()
    {
        ScriptedPlayer player = Field();
        WorldArcs arcs = player.Raid.Arcs;
        RaidBarricade[] placed = [.. ((double[])[0, 2000]).Select(x => player.Raid.Barricades.Place(new RoundShooter(Self, 0, 0, default, false), Kit(), new DeployPlacement(new Vector3D(x, 0, 0), default), 0))];
        WorldArc arc = arcs.Spawn(Arcs.Wasp, new Vector3D(0, 50000, 5000), default)!;
        ArcWeapon weapon = TestGameData.Arc(Arcs.Wasp).Weapon!;

        // One ends a little in front of the first, the next at its face.
        Strike(30);
        Assert.Equal([500, 500], Health());
        Strike(Half);
        Assert.Equal([500 - weapon.Damage.Amount, 500], Health());

        // An explosion on the floor in front of it hurts it by how near it is, and not the other one, which is out of reach.
        double before = Health()[0];
        ArcExplosion explosion = new(0, "Test", [], 0, false, "", 0, 0, "", 0, "", [new ArcAttackDamage(ArcDamageType.Explosive, 40)], new BlastArea("Area", 400, [], true), []);
        _ = arcs.Explode(explosion, new Vector3D(Half + 100, 0, 10), new RoundShooter(0, 0, 0, default, true), player.Raid.Clock());
        Assert.Equal(before - (40 * 0.75), Health()[0], 0.1);
        Assert.Equal(500, Health()[1]);

        // A bullet its client says hit it, but far from it, is not believed.
        before = Health()[0];
        FiredShot shot = FirearmRig.InHand(player.Member.Inventory)!;
        Say(new Vector3D(Half + 1000, 0, 100));
        Assert.Equal(before, Health()[0]);
        Say(new Vector3D(Half, 0, 100));
        Assert.InRange(Health()[0], 1, before - 1);
        return;

        double[] Health() => [.. placed.Select(barricade => player.Raid.Barricades.All[barricade.Index].Health)];

        // A bullet of the ARC that takes a tenth of a second to a place from 1000 cm away.
        void Strike(double x)
        {
            double now = player.Raid.Clock();
            Vector3D place = new(x, 0, 150);
            Vector3D muzzle = place with { X = x + 1000 };
            ArcBulletImpact impact = new(place, Vector3.UnitX, -Vector3.UnitX, 0.1);
            ((IArcSurroundings)arcs).Launch(arc, weapon, muzzle, now, new ArcBulletFlight(muzzle, new Vector3(-10000, 0, 0), 5000, 0, impact, TestGameData.Arc(Arcs.Wasp).Profile.Shooting!));
            arcs.Advance(now + 0.2);
        }

        void Say(Vector3D at)
        {
            ulong actor = BarricadeBunches.Guid(placed[0].Index);
            HitResult hit = new() { BlockingHit = true, Location = at, ImpactPoint = at, TraceStart = at with { X = at.X + 200 }, TraceEnd = at, HitObject = ActorInstanceHandle.Of(actor) };
            player.Raid.BulletHits.Sink!.Hit(new BulletHit(Self, "", 1, BulletHitTarget.World, actor, null, hit, 0, null, 0) { Shot = shot });
        }
    }

    [RealDataTheory]
    [InlineData(0, false)]
    [InlineData(3000, true)]
    public void It_does_not_go_where_an_arc_is(double away, bool found)
    {
        ScriptedPlayer player = Field();
        Assert.NotNull(Placing(player).Begin(Kit()));
        Assert.NotNull(player.Raid.Arcs.Spawn(Arcs.Wasp, new Vector3D(160 + away, 0, 150), default));

        Assert.Equal(found, Placing(player).Begin(Kit()) is not null);
        return;

        static MinePlacing Placing(ScriptedPlayer player) =>
            Assert.IsType<MinePlacing>(player.Raid.PlacingFor(new CameraView(new Vector3D(0, 0, 160), new Rotator(-45, 0, 0)), player.Raid.Clock()));
    }

    /// <summary>The real shapes are in the way of raiders, ARCs, their sight and every shot, over the whole width and height, and of nothing beside them.</summary>
    [RealDataFact]
    public void The_real_barricade_is_in_the_way_of_everything()
    {
        BarricadeDefinition kit = Kit();
        MapCollision shapes = MapCollisionLoader.LoadArrivals(RealGameData.Directory!, out string? problem) ?? throw new InvalidOperationException(problem);
        CollisionWorld world = new(new CollisionTrees(ArrivalCollisionTests.Ground(), shapes));
        Vector3D foot = new(1000, 0, 0);
        Assert.True(Free());
        IReadOnlyList<int> bodies = world.Raise(kit.ActorPackage, foot, default);

        Assert.Equal(4, bodies.Count);
        Assert.False(Free());
        CollisionChannel[] channels =
        [
            CollisionChannel.Visibility, GameCollisionChannels.PlayerPawn, GameCollisionChannels.PlayerTraceProjectile, GameCollisionChannels.AiTraceProjectile,
        ];
        Assert.All(channels, channel => Assert.All((double[])[-140, 0, 140], aside => Assert.All((double[])[50, 150, 300], height =>
            Assert.True(Stopped(world, channel, foot with { Y = aside, Z = height }), $"{channel} at {aside}, {height}"))));
        Assert.All(channels, channel => Assert.False(Stopped(world, channel, foot with { Y = 200, Z = 100 })));
        Assert.All(channels, channel => Assert.False(Stopped(world, channel, foot with { Z = kit.Fit.Height + 30 })));

        world.Remove(bodies);
        Assert.All(channels, channel => Assert.False(Stopped(world, channel, foot with { Z = 100 })));
        Assert.True(Free());
        return;

        // Whether a raider who held the button all the while may still put one up at the same place.
        bool Free() => new DeployPlacement(foot, default).Free(world, new Vector3D(800, 0, 160), kit.Placement.Range, kit.Fit.Height, []);
    }

    private static bool Stopped(CollisionWorld world, CollisionChannel channel, Vector3D through) =>
        world.Raycast(through with { X = through.X - 400 }, Vector3.UnitX, 800, CollisionChannelMask.Of(channel)) is not null;

    private static BarricadeDefinition Kit()
    {
        Assert.SkipWhen(TestGameData.Data.Items.Barricades.IsEmpty, "The game data was extracted before it held the barricades.");
        return TestGameData.Data.Items.Barricades.Single();
    }

    private static ScriptedRaiders Raid(bool armed = false)
    {
        _ = Kit();
        return new ScriptedRaiders(new ScriptedPlayer(loadout: armed ? WeaponTests.WithWeapons() : InventoryTests.StandardLoadout()));
    }

    // A raider with a rifle in a raid on nothing but a floor, where a barricade is a box this thick to each side.
    private static ScriptedPlayer Field()
    {
        BarricadeDefinition kit = Kit();
        MapCollisionBuilder shapes = SyntheticMaps.Builder();
        shapes.AddPlacement(shapes.AddBody(Box("barricade", new Vector3(Half, 160, 185))), shapes.AddCell(kit.ActorPackage, []), SyntheticMaps.At(0, 0, 185), s_everything);
        MapCollisionBuilder floor = SyntheticMaps.Builder();
        floor.AddPlacement(floor.AddBody(Box("floor", new Vector3(9000, 9000, 50))), floor.AddCell("/Game/Cell", []), SyntheticMaps.At(0, 0, -50), s_everything);
        ScriptedPlayer player = new(loadout: WeaponTests.WithWeapons(), collision: floor.Build(), arrivals: shapes.Build()) { Member = { Vanished = true } };
        player.Possess();
        return player;

        static CollisionBody Box(string name, Vector3 half) =>
            SyntheticMaps.Body(name, boxes: [SyntheticMaps.Box(half)]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex };
    }

    [Fact]
    public void Synthetic_barricade_guids_round_trip_and_reject_other_objects()
    {
        ulong first = BarricadeBunches.Guid(0);
        ulong second = BarricadeBunches.Guid(1);
        ulong fold = BarricadeBunches.FoldInteraction(1);

        Assert.NotEqual(0UL, first);
        Assert.NotEqual(first, second);
        Assert.Equal(0, BarricadeBunches.IndexOf(first));
        Assert.Equal(1, BarricadeBunches.IndexOf(second));
        Assert.Equal(1, BarricadeBunches.IndexOfInteraction(fold));
        Assert.Null(BarricadeBunches.IndexOf(fold));
        Assert.Null(BarricadeBunches.IndexOf(0x100UL));
        Assert.Null(BarricadeBunches.IndexOfInteraction(first));
    }

    [Fact]
    public void Synthetic_deploy_placement_checks_reach_characters_and_overhead_clearance()
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(
            builder.AddBody(SyntheticMaps.Body("blocker", boxes: [SyntheticMaps.Box(new Vector3(50, 50, 50))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex }),
            cell,
            SyntheticMaps.At(300, 0, 100),
            s_everything);
        CollisionWorld world = new(builder.Build());
        Vector3D eyes = new(0, 0, 160);
        DeployPlacement clear = new(new Vector3D(100, 0, 0), default);
        DeployPlacement blocked = new(new Vector3D(300, 0, 0), default);
        DeployPlacement far = new(new Vector3D(900, 0, 0), default);

        Assert.True(clear.Free(world, eyes, range: 400, height: 150, characters: []));
        Assert.False(far.Free(world, eyes, range: 400, height: 150, characters: []));
        Assert.False(clear.Free(world, eyes, range: 400, height: 150, characters: [new Vector3D(100, 0, 90)]));
        Assert.False(blocked.Free(world, eyes, range: 400, height: 150, characters: []));

        CollisionWorld empty = new(SyntheticMaps.Builder().Build());
        Assert.True(blocked.Free(empty, eyes, range: 400, height: 150, characters: []));
    }

    // A barricade beside the raider, or this far from them.
    private static RaidBarricade Place(ScriptedPlayer session, double world, double ahead = 0)
    {
        Vector3D spawn = session.Member.Spawn.Location;
        Vector3D place = spawn with { X = spawn.X + ahead };
        uint pawn = checked((uint)(session.Raid.State.FindPlayer(Self)?.Pawn ?? 0));
        return session.Raid.Barricades.Place(new RoundShooter(Self, pawn, 0, place, false), Kit(), new DeployPlacement(place, default), world);
    }

    private static IEnumerable<ChannelBunch> Opened(ScriptedPlayer session) =>
        session.Sent.Where(bunch => bunch.Opened && session.Raid.Channels.Barricades.Contains(bunch.Channel));

    private static int Destroyed(ScriptedPlayer session) =>
        session.Sent.Count(bunch => bunch.CloseReason == Bunches.Destroyed && session.Raid.Channels.Barricades.Contains(bunch.Channel));

    // Bunches the client got with this content, on whatever channel.
    private static int Count(ScriptedPlayer session, ChannelBunch expected) => session.Sent.Count(bunch => Alike(bunch, expected));

    private static int First(ScriptedPlayer session, ChannelBunch expected) => session.Sent.ToList().FindIndex(bunch => Alike(bunch, expected));

    private static bool Alike(ChannelBunch bunch, ChannelBunch expected) => bunch.PayloadBits == expected.PayloadBits
        && bunch.Payload.AsSpan(0, expected.Payload.Length).SequenceEqual(expected.Payload);
}
