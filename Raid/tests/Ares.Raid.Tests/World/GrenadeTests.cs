using System.Numerics;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Synthetic unit tests for standard timed grenade throwing, flight, bounces, detonation, and <c>AGrenadeWorldItem</c> replication.</summary>
public sealed class GrenadeTests
{
    private static readonly RoundShooter s_owner = new(1, 100, 1, new Vector3D(0, 0, 100), false);

    private static ThrowableDefinition HeGrenade(
        double throwingDuration = 1,
        double maxLaunchVelocity = 2160,
        double lowestLaunchVelocityFactor = 0.05,
        bool spawnOnThrow = true) => new(
        "DA_Item_HEGrenade",
        "/Game/Pioneer/Items/_GENERATED_/ExplosionThrowable/HEGrenade/BP_Item_HEGrenade.BP_Item_HEGrenade_C",
        787027311,
        "/Game/Pioneer/Items/_GENERATED_/ExplosionThrowable/HEGrenade/BP_WItem_HEGrenade.BP_WItem_HEGrenade_C",
        RemoteTrigger: false,
        ThrowingDuration: throwingDuration,
        MaxLaunchVelocity: maxLaunchVelocity,
        LowestLaunchVelocityFactor: lowestLaunchVelocityFactor,
        SpawnOnThrow: spawnOnThrow,
        TriggerType: "Start",
        FuseSeconds: 3,
        Blast: new JumpMineBlast(
            new BlastArea("GETT_HEGrenade_C", 750, [], true),
            true,
            [],
            new ArcAttackDamage(ArcDamageType.Explosive, 80)));

    // A flat floor whose top is at height 0.
    private static CollisionWorld Floor()
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("floor", boxes: [SyntheticMaps.Box(new Vector3(100000, 100000, 10))])), cell,
            SyntheticMaps.At(0, 0, -10), CollisionChannelMask.Of(GameCollisionChannels.Minion));
        return new CollisionWorld(builder.Build());
    }

    private static ReplicationContext CreateReplication() => new(
        GameReplication.Catalog,
        [KnownEnums.NetRole, KnownEnums.WorldItemTrigger, HatchClasses.CollisionEnum],
        new Dictionary<ulong, string>());

    [Fact]
    public void Standard_timed_filter_accepts_he_grenade_and_rejects_non_timed()
    {
        ThrowableDefinition he = HeGrenade();
        Assert.True(WorldGrenades.IsStandardTimed(he));
        Assert.False(WorldGrenades.IsStandardTimed(he with { TriggerType = "Impact" }));
        Assert.False(WorldGrenades.IsStandardTimed(he with { TriggerType = "Manual" }));
        Assert.False(WorldGrenades.IsStandardTimed(he with { FuseSeconds = null }));
        Assert.False(WorldGrenades.IsStandardTimed(he with { MaxLaunchVelocity = 0 }));
        Assert.False(WorldGrenades.IsStandardTimed(he with { Blast = null }));
    }

    [Fact]
    public void Hand_item_use_charges_while_held_and_uses_throwing_duration_as_cooldown()
    {
        ThrowableDefinition he = HeGrenade(throwingDuration: 1.5);
        HandItemUse? use = HandItemUse.Of(new ItemTraits(145) { Throwable = he });
        Assert.NotNull(use);
        Assert.True(use.Consumes);
        Assert.Equal(double.PositiveInfinity, use.HoldDuration);
        Assert.False(use.Completes(1000));
        Assert.Equal(1.5, use.Cooldown);
        Assert.Equal(he, use.Throwable);

        Assert.NotNull(HandItemUse.Of(new ItemTraits(146) { Throwable = he with { TriggerType = "Impact", FuseSeconds = null } }));
        Assert.Null(HandItemUse.Of(new ItemTraits(147) { Throwable = he with { TriggerType = "Manual" } }));
        Assert.Null(HandItemUse.Of(new ItemTraits(148) { Throwable = he with { RemoteTrigger = true } }));
    }

    [Fact]
    public void Supported_throwable_filters_accept_impact_and_showstopper_and_reject_crash_mat_and_other_stuns()
    {
        ThrowableDefinition stun = new(
            "DA_Item_StunGrenade",
            "/Game/Pioneer/Items/_GENERATED_/ExplosionThrowable/StunGrenade/BP_Item_StunGrenade.BP_Item_StunGrenade_C",
            1001,
            "/Game/Pioneer/Items/_GENERATED_/ExplosionThrowable/StunGrenade/BP_WItem_StunGrenade.BP_WItem_StunGrenade_C",
            RemoteTrigger: false,
            ThrowingDuration: 1,
            MaxLaunchVelocity: 2160,
            LowestLaunchVelocityFactor: 0.05,
            SpawnOnThrow: true,
            TriggerType: "Start",
            FuseSeconds: 3.5,
            Blast: new JumpMineBlast(
                new BlastArea("GETT_StunGrenade_C", 600, [], true),
                true,
                [GameNames.ElectrifiedEffects.StrongArcStun, "/Game/Pioneer/Items/_GENERATED_/ExplosionThrowable/StunGrenade/GE_StunGrenade_Stun_Players.GE_StunGrenade_Stun_Players_C"]));
        ThrowableDefinition impact = HeGrenade() with
        {
            TechnicalName = "DA_Item_Throwable_ImpactGrenade_Small",
            TriggerType = "Impact",
            FuseSeconds = null,
            Push = new JumpMinePush(ForceMagnitude.Small, ForceMagnitude.Small, true),
        };
        ThrowableDefinition crashMat = new(
            "DA_Item_CrashPad",
            "/Game/Pioneer/Items/CrashPad/BP_Item_CrashPad.BP_Item_CrashPad_C",
            1002,
            "/Game/Pioneer/Items/CrashPad/BP_WItem_CrashPad.BP_WItem_CrashPad_C",
            RemoteTrigger: false,
            ThrowingDuration: 1,
            MaxLaunchVelocity: 2160,
            LowestLaunchVelocityFactor: 0.05,
            SpawnOnThrow: true,
            TriggerType: "Impact",
            Push: new JumpMinePush(ForceMagnitude.Small, ForceMagnitude.VerySmall, true));
        ThrowableDefinition pushOnly = new(
            "DA_Item_Snowball",
            "/Game/Pioneer/Items/Snowball/BP_Item_Snowball.BP_Item_Snowball_C",
            1003,
            "/Game/Pioneer/Items/Snowball/BP_WItem_Snowball.BP_WItem_Snowball_C",
            RemoteTrigger: false,
            ThrowingDuration: 1,
            MaxLaunchVelocity: 2160,
            LowestLaunchVelocityFactor: 0.05,
            SpawnOnThrow: true,
            TriggerType: "Impact",
            Push: new JumpMinePush(ForceMagnitude.Small, ForceMagnitude.VerySmall, true));

        Assert.False(WorldGrenades.IsStandardTimed(stun));
        Assert.True(WorldGrenades.IsSupported(stun));
        Assert.False(WorldGrenades.IsSupported(stun with { TechnicalName = "DA_Item_Salvage_Hornet" }));
        Assert.False(WorldGrenades.IsSupported(stun with { FuseSeconds = null }));
        Assert.False(WorldGrenades.IsSupported(stun with { Blast = null }));

        Assert.False(WorldGrenades.IsImpact(crashMat));
        Assert.False(WorldGrenades.IsSupported(crashMat));

        Assert.True(WorldGrenades.IsImpact(impact));
        Assert.True(WorldGrenades.IsImpact(pushOnly));
        Assert.True(WorldGrenades.IsSupported(impact));
        Assert.True(WorldGrenades.IsSupported(pushOnly));

        Assert.False(WorldGrenades.IsSupported(pushOnly with { TriggerType = "Manual" }));
        Assert.False(WorldGrenades.IsSupported(pushOnly with { TriggerType = "GameplayTag" }));
        Assert.False(WorldGrenades.IsSupported(pushOnly with { RemoteTrigger = true }));
        Assert.False(WorldGrenades.IsSupported(pushOnly with { Push = null }));
    }

    [Fact]
    public void Impact_throwable_detonates_once_on_surface_contact_instead_of_bouncing()
    {
        ThrowableDefinition impact = HeGrenade() with
        {
            TechnicalName = "DA_Item_Throwable_ImpactGrenade_Small",
            TriggerType = "Impact",
            FuseSeconds = null,
            Push = new JumpMinePush(ForceMagnitude.Small, ForceMagnitude.Small, true),
        };
        List<RaidGrenade> detonated = [];
        WorldGrenades grenades = new(Floor(), detonated.Add);
        RaidGrenade thrown = grenades.Throw(s_owner, impact, new Vector3D(0, 0, 100), new Vector3D(0, 0, -1), radius: 7, now: 0);

        grenades.Tick(2.0);
        RaidGrenade fired = Assert.Single(detonated);
        Assert.Same(thrown, fired);
        Assert.True(thrown.Detonated);
        Assert.True(thrown.Location.Z is >= 0 and <= 20, $"expected impact near floor, got z={thrown.Location.Z}");

        grenades.Tick(5.0);
        Assert.Single(detonated);
    }

    [Fact]
    public void Impact_throwable_detonates_on_body_hit_at_contact_point()
    {
        ThrowableDefinition impact = HeGrenade() with
        {
            TechnicalName = "DA_Item_Throwable_ImpactGrenade_Small",
            TriggerType = "Impact",
            FuseSeconds = null,
            Push = new JumpMinePush(ForceMagnitude.Small, ForceMagnitude.Small, true),
        };
        Vector3D contact = new(50, 0, 100);
        List<RaidGrenade> detonated = [];
        WorldGrenades grenades = new(
            collision: null,
            detonated.Add,
            bodyHit: (_, to, _, _) => to.X >= 50 ? new ThrownHit(contact, 0, 3) : null);
        RaidGrenade thrown = grenades.Throw(s_owner, impact, new Vector3D(0, 0, 100), new Vector3D(1, 0, 0), radius: 7, now: 0);

        grenades.Tick(0.1);
        RaidGrenade fired = Assert.Single(detonated);
        Assert.Same(thrown, fired);
        Assert.True(thrown.Detonated);
        Assert.True(thrown.DetonateOnImpact);
        Assert.Equal((contact, 3), (thrown.Location, thrown.Met?.Arc));

        grenades.Tick(1.0);
        Assert.Single(detonated);
    }

    [Fact]
    public void A_throw_flies_along_the_aim_and_a_little_up_and_detonates_once_at_its_fuse()
    {
        List<RaidGrenade> detonated = [];
        WorldGrenades grenades = new(collision: null, detonated.Add);
        ThrowableDefinition he = HeGrenade(maxLaunchVelocity: 2000);

        RaidGrenade thrown = grenades.Throw(s_owner, he, new Vector3D(0, 0, 200), new Vector3D(3, -4, 0), radius: 7, now: 10.0);
        RaidGrenade weaker = grenades.Throw(s_owner, he, new Vector3D(0, 0, 200), new Vector3D(0, 0, -1), radius: 7, now: 100.0, chargeFactor: 0.5);

        Assert.Equal((1200.0, -1600.0, 450.0), (Math.Round(thrown.Velocity.X, 3), Math.Round(thrown.Velocity.Y, 3), Math.Round(thrown.Velocity.Z, 3)));
        Assert.Equal(-550, weaker.Velocity.Z, precision: 3);
        Assert.Equal(3.0, thrown.FuseSeconds);

        grenades.Tick(11.0);
        Assert.False(thrown.Detonated);
        Assert.Empty(detonated);

        // It falls, and the air takes a hundredth of its speed each second.
        Assert.Equal((1188.06, -529.43), (Math.Round(thrown.Velocity.X, 2), Math.Round(thrown.Velocity.Z, 2)));
        Assert.Equal((1193.82, -1591.76, 143.15), (Math.Round(thrown.Location.X, 2), Math.Round(thrown.Location.Y, 2), Math.Round(thrown.Location.Z, 2)));

        grenades.Tick(13.0);
        Assert.True(thrown.Detonated);
        Assert.Equal(13.0, thrown.DetonatedAt);
        Assert.Equal(default, thrown.Velocity);
        Assert.Single(detonated);

        grenades.Tick(15.0);
        Assert.Single(detonated);
    }

    [Fact]
    public void A_throw_starts_ahead_of_the_hand_and_farther_the_faster_the_raider_moves()
    {
        // Level, up and down while standing still: along the aim when it goes up, otherwise level and a little down.
        AssertAt(80, 0, 0, WorldGrenades.ThrowOffset(new Vector3D(1, 0, 0), heading: 2, velocity: default));
        AssertAt(0, 48, 64, WorldGrenades.ThrowOffset(new Vector3D(0, 0.6, 0.8), heading: 2, velocity: default));
        AssertAt(0, 80, -32, WorldGrenades.ThrowOffset(new Vector3D(0, 0.6, -0.8), heading: 2, velocity: default));

        // An eighth of a second of the raider's level speed on top, along the aim whichever way they move.
        AssertAt(130, 0, 0, WorldGrenades.ThrowOffset(new Vector3D(1, 0, 0), heading: 2, velocity: new Vector3D(0, -400, 900)));
        AssertAt(0, 98, 64, WorldGrenades.ThrowOffset(new Vector3D(0, 0.6, 0.8), heading: 2, velocity: new Vector3D(400, 0, 0)));

        // Straight down, the way the raider faces counts.
        AssertAt(0, 80, -40, WorldGrenades.ThrowOffset(new Vector3D(0, 0, -1), heading: Math.PI / 2, velocity: default));

        return;

        static void AssertAt(double x, double y, double z, Vector3D actual)
        {
            Assert.Equal(x, actual.X, precision: 3);
            Assert.Equal(y, actual.Y, precision: 3);
            Assert.Equal(z, actual.Z, precision: 3);
        }
    }

    [Fact]
    public void Only_a_throw_straight_down_in_a_fall_takes_the_raiders_velocity_along()
    {
        Vector3D falling = new(300, -100, -800);
        Vector3D down = new(0, 0, -1);
        Assert.Equal(falling, WorldGrenades.TakenAlong(down, inAir: true, falling));
        Assert.Equal(default, WorldGrenades.TakenAlong(down, inAir: false, falling));
        Assert.Equal(default, WorldGrenades.TakenAlong(down, inAir: true, falling with { Z = 200 }));
        Assert.Equal(default, WorldGrenades.TakenAlong(new Vector3D(0.28, 0, -0.96), inAir: true, falling));

        WorldGrenades grenades = new(collision: null, _ => { });
        RaidGrenade thrown = grenades.Throw(s_owner, HeGrenade(maxLaunchVelocity: 2000), default, down, radius: 7, now: 0, takenAlong: falling);
        Assert.Equal(new Vector3D(300, -100, -2350), thrown.Velocity);
    }

    [Fact]
    public void A_ball_that_slides_onto_a_surface_rolls_on_with_five_sevenths_of_its_speed()
    {
        (Vector3D velocity, Vector3D spin) = WorldGrenades.Rolled(new Vector3D(700, 0, 30), default, Vector3.UnitZ, radius: 7);
        Assert.Equal((500.0, 0.0, 30.0), (Math.Round(velocity.X, 6), Math.Round(velocity.Y, 6), Math.Round(velocity.Z, 6)));
        Assert.InRange(ArcRoutes.Distance(spin, new Vector3D(0, 500.0 / 7, 0)), 0, 1e-9);

        (Vector3D rolling, Vector3D same) = WorldGrenades.Rolled(velocity, spin, Vector3.UnitZ, radius: 7);
        Assert.InRange(ArcRoutes.Distance(rolling, velocity), 0, 1e-9);
        Assert.InRange(ArcRoutes.Distance(same, spin), 0, 1e-9);
    }

    [Fact]
    public void A_grenade_rolls_out_after_it_lands()
    {
        WorldGrenades grenades = new(Floor(), _ => { });
        RaidGrenade thrown = grenades.Throw(s_owner, HeGrenade(), new Vector3D(0, 0, 150), new Vector3D(1, 0, 0), radius: 7.05, now: 0);
        double now = 0;
        while (now < 2.9 && (thrown.Location.Z > 8 || now < 0.5))
        {
            grenades.Tick(now += BouncingBall.StepSeconds);
        }

        double landed = thrown.Location.X;
        grenades.Tick(2.95);
        double rolled = thrown.Location.X - landed;
        Assert.InRange(landed, 2600, 2800);
        Assert.InRange(rolled, 350, 430);
        Assert.InRange(thrown.Velocity.X, 0, 30);
    }

    [Fact]
    public void Grenade_bunches_encode_open_movement_and_explode_for_grenade_world_item()
    {
        Assert.Equal(ClassPaths.GrenadeWorldItem, GrenadeBunches.ActorClass);
        Assert.NotEqual(JumpMines.ActorClass, GrenadeBunches.ActorClass);

        ReplicationContext replication = CreateReplication();
        ThrowableDefinition he = HeGrenade();
        GrenadeBunches bunches = new(replication, state: null, [he]);
        WorldGrenades grenades = new(collision: null, _ => { });
        RaidGrenade thrown = grenades.Throw(s_owner, he, new Vector3D(10, 20, 30), new Vector3D(1, 0, 0), radius: 7, now: 0);

        ulong archetype = bunches.Archetype(thrown);
        ChannelBunch export = bunches.ExportBunch(archetype);
        Assert.Equal(0, export.Channel);

        ChannelBunch open = bunches.OpenBunch(thrown, channel: 100, sequence: 1, named: false);
        Assert.Equal(100, open.Channel);
        Assert.True(open.Opened);

        BitReader reader = new(open.Payload, open.PayloadBits);
        if (open.MustBeMapped)
        {
            MustMapGuids.Read(reader);
        }

        Assert.Equal((GrenadeBunches.Guid(thrown.Index), archetype, 0UL), (NetGuid.Read(reader), NetGuid.Read(reader), NetGuid.Read(reader)));

        grenades.Tick(0.5);
        ChannelBunch move = bunches.MovementBunch(thrown, channel: 100);
        Assert.Equal(100, move.Channel);
        Assert.False(move.Opened);
        Assert.True(move.PayloadBits > 0);
        ActorContentBlock moveBlock = ActorContentBlock.Read(new BitReader(move.Payload, move.PayloadBits));
        Assert.True(moveBlock.PayloadBits > 0);

        ChannelBunch explode = bunches.ExplodeBunch(100);
        Assert.Equal(100, explode.Channel);
        (string function, Dictionary<string, object?> parameters) = replication.Calls().ReadCall(
            ClassPaths.GrenadeWorldItem,
            ActorContentBlock.Read(new BitReader(explode.Payload, explode.PayloadBits)),
            RpcDirection.Multicast);
        Assert.Equal(ArcGrenades.Destroy, function);
        Assert.Equal(ArcGrenades.Exploded, parameters[PropertyNames.DestructionTriggerType]);

        ChannelBunch impact = bunches.ExplodeBunch(100, impact: true);
        (string impactFunction, Dictionary<string, object?> impactParameters) = replication.Calls().ReadCall(
            ClassPaths.GrenadeWorldItem,
            ActorContentBlock.Read(new BitReader(impact.Payload, impact.PayloadBits)),
            RpcDirection.Multicast);
        Assert.Equal(ArcGrenades.Destroy, impactFunction);
        Assert.Equal(ArcGrenades.Impact, impactParameters[PropertyNames.DestructionTriggerType]);
    }

    [Fact]
    public void The_charge_curve_is_read_at_the_share_of_the_charge_time_held()
    {
        FloatCurveKey[] curve =
        [
            new(0.0f, 0.0f, CurveInterpolation.Linear, 0, 0),
            new(0.5f, 1.0f, CurveInterpolation.Linear, 0, 0),
            new(1.0f, 0.0f, CurveInterpolation.Linear, 0, 0),
        ];
        ThrowableDefinition curved = HeGrenade() with { LaunchVelocityChargeCurve = curve, ChargeTimerDuration = 4, LowestLaunchVelocityFactor = 0.25f };

        // Too little to throw at first, but it only gives up by itself past half of the time.
        AssertCharge(0.1, throws: false, givesUp: false, heldSeconds: 0.2);
        AssertCharge(0.25, throws: false, givesUp: false, heldSeconds: 0.5);
        AssertCharge(0.5, throws: true, givesUp: false, heldSeconds: 1);
        AssertCharge(1, throws: true, givesUp: false, heldSeconds: 2);
        AssertCharge(0.3, throws: true, givesUp: false, heldSeconds: 3.4);
        AssertCharge(0.25, throws: false, givesUp: false, heldSeconds: 3.5);
        AssertCharge(0.1, throws: false, givesUp: true, heldSeconds: 3.8);
        AssertCharge(0, throws: false, givesUp: true, heldSeconds: 60);

        return;

        void AssertCharge(double factor, bool throws, bool givesUp, double heldSeconds)
        {
            (double actual, bool thrown, bool gaveUp) = RaidWeapons.ChargeOf(curved, heldSeconds);
            Assert.Equal(factor, actual, precision: 5);
            Assert.Equal((throws, givesUp), (thrown, gaveUp));
        }
    }

    [Fact]
    public void Without_a_charge_curve_every_throw_is_at_full_speed()
    {
        Assert.Equal((1.0, true, false), RaidWeapons.ChargeOf(HeGrenade() with { LaunchVelocityChargeCurve = null }, heldSeconds: 0));
        Assert.Equal((1.0, true, false), RaidWeapons.ChargeOf(HeGrenade() with { LaunchVelocityChargeCurve = null }, heldSeconds: 60));
    }

    [RealDataFact]
    public void The_game_throws_every_item_at_full_speed_however_long_it_is_held()
    {
        GameDataSet data = RealGameData.Require();
        Assert.SkipWhen(data.Items.Throwables.IsEmpty, "The game data has no throwables.");

        Assert.All(data.Items.Throwables, item => Assert.All([0.0, 0.03, 1.0, 60.0], held => Assert.Equal((1.0, true, false), RaidWeapons.ChargeOf(item, held))));
    }

    [Fact]
    public void Full_speed_throw_charge_is_independent_of_hold_duration_on_synthetic_throwable()
    {
        ThrowableDefinition he = HeGrenade();

        Assert.All([0.0, 0.03, 1.0, 60.0], held => Assert.Equal((1.0, true, false), RaidWeapons.ChargeOf(he, held)));
    }

    [Fact]
    public void Synthetic_trigger_nade_is_classified_as_remote_trigger_and_not_standard_timed()
    {
        ThrowableDefinition nade = HeGrenade() with
        {
            TechnicalName = TriggerNadeDefaults.TechnicalName,
            RemoteTrigger = true,
        };

        Assert.True(TriggerNadeDefaults.IsTriggerNade(nade));
        Assert.True(nade.RemoteTrigger);
        Assert.False(WorldGrenades.IsStandardTimed(nade));
        Assert.False(WorldGrenades.IsSupported(nade));
    }

    [Fact]
    public void Thrown_from_follows_shoulder_swap_and_crouch()
    {
        Vector3D feet = new(100, 200, 50);
        double standingHalf = PlayerStartCapsule.Group.HalfHeight;
        const double CrouchedHalf = GroundContactParameters.CrouchedHalfHeight;

        Vector3D normal = GrapplingHookUse.ThrownFrom(feet, standingHalf, yawRadians: 0, shoulderSwapped: false);
        Vector3D swapped = GrapplingHookUse.ThrownFrom(feet, standingHalf, yawRadians: 0, shoulderSwapped: true);
        Vector3D crouched = GrapplingHookUse.ThrownFrom(feet, CrouchedHalf, yawRadians: 0, shoulderSwapped: false);

        Assert.Equal(feet.Y + GrapplingHookParameters.ThrowSide, normal.Y, precision: 3);
        Assert.Equal(feet.Y - GrapplingHookParameters.ThrowSide, swapped.Y, precision: 3);
        Assert.Equal(standingHalf - CrouchedHalf, normal.Z - crouched.Z, precision: 3);
        Assert.Equal(feet.Z + CrouchedHalf + GrapplingHookParameters.ThrowHeight, crouched.Z, precision: 3);
    }

    [Fact]
    public void End_to_end_hold_release_consumes_one_grenade_and_deals_blast_damage()
    {
        Assert.SkipWhen(TestGameData.Data.Items.Throwables.IsEmpty, "The game data has no throwables.");
        ThrowableDefinition grenade = TestGameData.Data.Items.Throwables.First(WorldGrenades.IsStandardTimed);

        const ulong Ferro = 10;
        const ulong Unarmed = 20;
        const ulong Held = 30;
        const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
        const ulong Hold = Allowed | (1UL << WeaponProtocol.FireDownBit);
        const ulong Press = Hold | (1UL << WeaponProtocol.FirePressedBit);

        RaidInventory inventory = new(TestGameData.Items,
            HealingItemUseTests.AddBeltItem(WeaponTests.WithWeapons(), 0, grenade.AssetId, 2));
        ContainerItem?[] slots = [.. inventory.Containers[inventory.Loadout].Items];
        Guid id = inventory.Containers[inventory.Belt].Items[0]!.Id;
        Dictionary<Guid, ulong> objects = new()
        {
            [slots[InventoryBlackboard.Firearm1Slot]!.Id] = Ferro,
            [slots[InventoryBlackboard.UnarmedSlot]!.Id] = Unarmed,
            [id] = Held,
        };
        RaidWeapons weapons = new(inventory, TestGameData.Data);

        // Draw the grenade into hand.
        for (uint frame = 30; frame < 100; frame++)
        {
            bool asked = frame >= 40;
            weapons.Apply(new WeaponInput(frame, Allowed, asked ? Held : 0, asked ? (byte)1 : (byte)0), objects);
        }

        // Hold fire for 0.5s, then release.
        uint releaseFrame = 100 + (uint)Math.Ceiling(0.5 / PawnBlackboard.TickSeconds);
        for (uint frame = 100; frame < releaseFrame; frame++)
        {
            weapons.Apply(new WeaponInput(frame, frame == 100 ? Press : Hold, Held, 1), objects);
        }

        weapons.Apply(new WeaponInput(releaseFrame, Allowed, Held, 1), objects);

        IReadOnlyList<ThrownGrenade> thrown = weapons.TakeThrownGrenades();
        ThrownGrenade released = Assert.Single(thrown);
        Assert.Equal(id, released.ItemId);
        Assert.Equal(1, inventory.Containers[inventory.Belt].Items.FirstOrDefault(item => item?.Id == id)?.Amount ?? 0);

        double targetHealth = 100;
        List<RaidGrenade> detonated = [];
        WorldGrenades world = new(collision: null, g =>
        {
            detonated.Add(g);
            if (g.Definition.Blast is { Damage: { } damage })
            {
                targetHealth = Math.Max(0, targetHealth - damage.Amount);
            }
        });

        RaidGrenade live = world.Throw(s_owner, released.Definition, new Vector3D(80, 18, 135), new Vector3D(1, 0, 0), radius: 7, now: 0, chargeFactor: released.ChargeFactor);
        Assert.False(live.Detonated);

        world.Tick(released.Definition.FuseSeconds!.Value);
        Assert.Single(detonated);
        Assert.True(live.Detonated);
        Assert.True(targetHealth < 100);
    }

    [Fact]
    public void End_to_end_hold_release_from_auxiliary_slot_consumes_grenade()
    {
        long? augmentAsset = TestGameData.AssetId("DA_Item_Augment_Combat_T2");
        Assert.SkipWhen(augmentAsset is null || TestGameData.Data.Items.Throwables.IsEmpty, "The game data has no Combat Mk. 2 augment or throwables.");
        long frame = TestGameData.Data.Menu.Augments.FrameAssetIds[augmentAsset.Value];
        long auxBranch = TestGameData.Items.Definitions.ExtraBranches(frame)[0];
        ItemSlotArray auxLayout = TestGameData.Items.Definitions.Container(frame, auxBranch);
        SingleItemSlot auxSlot = (SingleItemSlot)TestGameData.Items.Definitions.ByAsset[auxLayout.SlotAssetId].SlotConfig!;
        ThrowableDefinition grenade = TestGameData.Data.Items.Throwables
            .First(item => WorldGrenades.IsStandardTimed(item) && auxSlot.AllowedSlotAssetIds.Contains(item.AssetId));

        const ulong Ferro = 10;
        const ulong Unarmed = 20;
        const ulong Held = 30;
        const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
        const ulong Hold = Allowed | (1UL << WeaponProtocol.FireDownBit);
        const ulong Press = Hold | (1UL << WeaponProtocol.FirePressedBit);

        RaidInventory inventory = new(TestGameData.Items, WeaponTests.WithWeapons(augmentAsset.Value));
        ushort grenadeIndex = checked((ushort)TestGameData.Items.Definitions.UsableIndex(grenade.AssetId));
        Guid id = Guid.NewGuid();
        int loot = inventory.OpenWorldContainer([new ContainerItem(grenadeIndex, id, 1, 1)], TestGameData.Items.UnitWeights);
        Assert.True(inventory.Apply(new InventoryCommand(
            InventoryCommandType.SwapItems,
            new ItemContainerSlot(new ItemContainerHandle(loot, 0), 0),
            new ItemContainerSlot(new ItemContainerHandle(inventory.Auxiliary, 0), 0),
            0,
            new ItemContainerHandle(-1, ushort.MaxValue))));
        Assert.Equal(id, inventory.Containers[inventory.Auxiliary].Items[0]!.Id);
        Assert.Contains(inventory.Reachable, container => container.Id == inventory.Auxiliary);

        ContainerItem?[] slots = [.. inventory.Containers[inventory.Loadout].Items];
        Dictionary<Guid, ulong> objects = new()
        {
            [slots[InventoryBlackboard.Firearm1Slot]!.Id] = Ferro,
            [slots[InventoryBlackboard.UnarmedSlot]!.Id] = Unarmed,
            [id] = Held,
        };
        RaidWeapons weapons = new(inventory, TestGameData.Data);

        // Draw the grenade from the Auxiliary slot into hand.
        for (uint frameIndex = 30; frameIndex < 100; frameIndex++)
        {
            bool asked = frameIndex >= 40;
            weapons.Apply(new WeaponInput(frameIndex, Allowed, asked ? Held : 0, asked ? (byte)1 : (byte)0), objects);
        }

        // Hold fire for 0.5s, then release.
        uint releaseFrame = 100 + (uint)Math.Ceiling(0.5 / PawnBlackboard.TickSeconds);
        for (uint frameIndex = 100; frameIndex < releaseFrame; frameIndex++)
        {
            weapons.Apply(new WeaponInput(frameIndex, frameIndex == 100 ? Press : Hold, Held, 1), objects);
        }

        weapons.Apply(new WeaponInput(releaseFrame, Allowed, Held, 1), objects);

        ThrownGrenade released = Assert.Single(weapons.TakeThrownGrenades());
        Assert.Equal(id, released.ItemId);
        Assert.Null(inventory.Containers[inventory.Auxiliary].Items[0]);
    }

    [Fact]
    public void Impact_throwable_that_hits_nothing_expires_without_detonating()
    {
        List<RaidGrenade> detonated = [];
        WorldGrenades grenades = new(collision: null, detonated.Add);
        ThrowableDefinition impact = HeGrenade() with
        {
            TechnicalName = "DA_Item_Throwable_ImpactGrenade_Small",
            TriggerType = "Impact",
            FuseSeconds = null,
        };

        RaidGrenade thrown = grenades.Throw(s_owner, impact, new Vector3D(0, 0, 200), new Vector3D(1, 0, 0), radius: 7, now: 1.0);
        grenades.Tick(1.0 + WorldGrenades.MaxFlightSeconds - 0.1);
        Assert.False(thrown.Expired);
        Assert.False(thrown.Detonated);

        grenades.Tick(1.0 + WorldGrenades.MaxFlightSeconds);
        Assert.True(thrown.Expired);
        Assert.False(thrown.Detonated);
        Assert.Equal(default, thrown.Velocity);
        Assert.Empty(detonated);
    }

    [Fact]
    public void The_shield_of_an_arc_takes_a_throwable_that_flies_into_it_without_an_explosion()
    {
        List<RaidGrenade> detonated = [];
        WorldGrenades grenades = new(collision: null, detonated.Add, stopped: static (from, to) => from.X < 300 && to.X >= 300);
        RaidGrenade thrown = grenades.Throw(s_owner, HeGrenade(), new Vector3D(0, 0, 200), new Vector3D(1, 0, 0), radius: 7, now: 1.0);
        for (int step = 1; step <= 300; step++)
        {
            grenades.Tick(1.0 + (step / 30.0));
        }

        Assert.True(thrown.Expired);
        Assert.InRange(thrown.Location.X, 300, 400);
        Assert.Empty(detonated);
    }

    [Fact]
    public void A_shield_that_moves_over_a_throwable_in_flight_takes_it_too()
    {
        // Only asked where it is, not about the way it flew: the shield came over it.
        List<(Vector3D From, Vector3D To)> asked = [];
        WorldGrenades grenades = new(collision: null, static _ => Assert.Fail("It went off."), stopped: (from, to) =>
        {
            asked.Add((from, to));
            return from == to;
        });
        RaidGrenade thrown = grenades.Throw(s_owner, HeGrenade(), new Vector3D(0, 0, 200), new Vector3D(1, 0, 0), radius: 7, now: 1.0);
        grenades.Tick(1.0 + (1.0 / 30));
        Assert.False(thrown.Expired);
        Assert.NotEqual(asked[0].From, asked[0].To);
        grenades.Tick(1.0 + (2.0 / 30));
        Assert.True(thrown.Expired);
        Assert.Equal(2, asked.Count);
    }

    [Fact]
    public void Impact_throwable_uses_capsule_entry_for_first_contact_with_body()
    {
        Vector3D centre = new(100, 0, 100);
        const double BodyRadius = 35;
        const double HalfHeight = 90;
        const double GrenadeRadius = 7;

        Vector3D from = new(0, 0, 100);
        Vector3D to = new(100, 0, 100);

        ArcCapsuleEntry? entry = ArcGunnery.CapsuleEntry(from, to, centre, BodyRadius + GrenadeRadius, HalfHeight + GrenadeRadius);
        Assert.NotNull(entry);
        Assert.Equal(centre.X - BodyRadius - GrenadeRadius, entry.Value.Point.X, precision: 3);
        Assert.True(entry.Value.Point.X < centre.X);

        List<RaidGrenade> detonated = [];
        WorldGrenades grenades = new(
            collision: null,
            detonated.Add,
            (stepFrom, stepTo, radius, _) =>
                ArcGunnery.CapsuleEntry(stepFrom, stepTo, centre, BodyRadius + radius, HalfHeight + radius) is { } touch ? new ThrownHit(touch.Point, 1, null) : null);

        ThrowableDefinition impact = HeGrenade() with
        {
            TechnicalName = "DA_Item_Throwable_ImpactGrenade_Small",
            TriggerType = "Impact",
            FuseSeconds = null,
        };
        RaidGrenade thrown = grenades.Throw(s_owner, impact, from, new Vector3D(1, 0, 0), radius: GrenadeRadius, now: 0);
        double now = 0;
        while (now < 1.0 && !thrown.Detonated)
        {
            grenades.Tick(now += BouncingBall.StepSeconds);
        }

        Assert.True(thrown.Detonated);
        Assert.Single(detonated);
        Assert.True(thrown.Location.X < centre.X);
    }

    /// <summary>One that goes off before the client knows its class is shown too, and none goes off twice for a client.</summary>
    [RealDataFact]
    public void A_close_throw_at_a_raider_is_shown_to_every_client_once()
    {
        ScriptedPlayer thrower = new();
        thrower.Possess();
        (_, double at) = thrower.Settle(30, thrower.Now + 0.1);
        RaidWorld raid = thrower.Raid;
        Assert.True(raid.WorldSeconds(at) < at - 10);
        ThrowableDefinition impact = TestGameData.Data.Items.Throwables.First(WorldGrenades.IsImpact);

        Vector3D raider = thrower.Member.Spawn.Location;
        Vector3D hand = raider with { X = raider.X + 200 };
        RaidGrenade thrown = raid.Grenades.Throw(new RoundShooter(0, 0, 0, hand, true), impact, hand, new Vector3D(-1, 0, 0), raid.Radius(impact), raid.WorldSeconds(at));
        raid.Grenades.Tick(raid.WorldSeconds(at) + 0.2);
        Assert.True(thrown.Detonated);
        Assert.InRange(thrown.Location.X, raider.X + 1, hand.X);

        thrower.Sent.Clear();
        for (int step = 1; step <= 50; step++)
        {
            thrower.Service(at + 0.2 + (step * 0.1));
        }

        Assert.Equal(1, thrower.Sent.Count(bunch => raid.Channels.Grenades.Contains(bunch.Channel)
            && bunch.Payload.AsSpan().SequenceEqual(raid.GrenadeBunches.ExplodeBunch(bunch.Channel, impact: true).Payload)));
    }

    /// <summary>What flies past the parts of a big ARC flies on, though it is in the ball around it.</summary>
    [RealDataFact]
    public void Only_the_parts_of_a_big_arc_stop_a_throw()
    {
        ScriptedPlayer player = new();
        RaidWorld raid = player.Raid;
        Assert.NotNull(raid.Arcs.Spawn(Arcs.Queen, player.Member.Spawn.Location with { X = player.Member.Spawn.Location.X + 5000 }, default));
        ArcBlastBody queen = raid.Arcs.Bodies.First(body => body.Hull is not null);
        ThrowableDefinition impact = TestGameData.Data.Items.Throwables.First(WorldGrenades.IsImpact);
        double radius = raid.Radius(impact);

        Vector3D beside = queen.Centre with { X = queen.Centre.X - (queen.Radius * 0.9) };
        Assert.False(Throw(beside, new Vector3D(-1, 0, 0), 0.1).Detonated);

        Vector3D above = queen.Centre with { Z = queen.Centre.Z + queen.Radius + 200 };
        RaidGrenade onto = Throw(above, new Vector3D(0, 0, -1), 2);
        Assert.True(onto.Detonated);
        Assert.True(onto.Location.Z < queen.Centre.Z + queen.Radius);
        return;

        RaidGrenade Throw(Vector3D hand, Vector3D aim, double seconds)
        {
            RaidGrenade thrown = raid.Grenades.Throw(new RoundShooter(0, 0, 0, hand, true), impact, hand, aim, radius, 0);
            raid.Grenades.Tick(seconds);
            return thrown;
        }
    }

    [Fact]
    public void Trigger_nade_placed_from_definition_uses_extracted_delay_health_and_disarm_duration()
    {
        ThrowableDefinition custom = new(
            TriggerNadeDefaults.TechnicalName,
            "/Game/Pioneer/Items/_GENERATED_/ExplosionThrowable/StickyRemoteGrenade/BP_Item_StickyRemoteGrenade.BP_Item_StickyRemoteGrenade_C",
            -853193179,
            TriggerNadeDefaults.ThrowActorClass,
            RemoteTrigger: true,
            ThrowingDuration: 1,
            MaxLaunchVelocity: 2160,
            LowestLaunchVelocityFactor: 0.05,
            SpawnOnThrow: true,
            TriggerType: "Manual",
            FuseSeconds: 2.25,
            Blast: TriggerNadeDefaults.Blast,
            Push: TriggerNadeDefaults.Push,
            MaxHealth: 12.0,
            FriendlyFire: false,
            DisarmHoldDuration: 3.5);

        HandItemUse? use = HandItemUse.Of(new ItemTraits(999) { Throwable = custom });
        Assert.NotNull(use);
        Assert.True(use.Consumes);
        Assert.Same(custom, use.Throwable);

        List<RaidTriggerNade> detonated = [];
        WorldTriggerNades nades = new(detonated.Add);
        RaidTriggerNade placed = nades.Place(s_owner, custom, new Vector3D(10, 20, 30), default, now: 1.0);

        Assert.Equal(custom.TechnicalName, placed.TechnicalName);
        Assert.Equal(2.25, placed.DetonationDelaySeconds);
        Assert.Equal(12.0, placed.MaxHealth);
        Assert.Equal(12.0, placed.Health);
        Assert.False(placed.FriendlyFire);
        Assert.Equal(3.5, placed.DisarmHoldDurationSeconds);
        Assert.Equal(custom.Push, placed.Push);

        Assert.False(nades.Disarm(placed.Index, heldSeconds: 3.0));
        Assert.True(nades.RemoteUse(placed.Index, now: 1.0));
        nades.Tick(3.2);
        Assert.Empty(detonated);
        nades.Tick(3.25);
        Assert.Single(detonated);
        Assert.Equal(TriggerNadePhase.Detonated, placed.Phase);
    }

    [RealDataFact]
    public void Real_data_trigger_nade_is_classified_as_remote_trigger_and_not_standard_timed()
    {
        GameDataSet data = RealGameData.Require();
        Assert.SkipUnless(data.Items.ThrowablesByTechnicalName.TryGetValue(TriggerNadeDefaults.TechnicalName, out ThrowableDefinition? nade), "Trigger 'Nade is not present in throwables.");

        Assert.True(TriggerNadeDefaults.IsTriggerNade(nade));
        Assert.True(nade.RemoteTrigger);
        Assert.False(WorldGrenades.IsStandardTimed(nade));
        Assert.False(WorldGrenades.IsSupported(nade));
    }

    [Fact]
    public void Trigger_nade_supports_remote_use_all_damage_and_disarm_destruction()
    {
        List<RaidTriggerNade> detonated = [];
        WorldTriggerNades nades = new(detonated.Add);
        RoundShooter other = s_owner with { Id = 2 };
        Rotator rotation = new(Pitch: 1, Yaw: 2, Roll: 3);

        RaidTriggerNade armed = nades.Place(s_owner, new Vector3D(1, 2, 3), rotation, now: 4.0);
        RaidTriggerNade disarmed = nades.Place(s_owner, new Vector3D(4, 5, 6), rotation, now: 5.0);
        RaidTriggerNade others = nades.Place(other, new Vector3D(7, 8, 9), rotation, now: 6.0);

        Assert.Equal(3, nades.All.Count);
        Assert.Equal(4.0, armed.PlacedAt);
        Assert.Equal(rotation, armed.Rotation);
        Assert.True(nades.Disarm(disarmed.Index, heldSeconds: TriggerNadeDefaults.DisarmHoldDurationSeconds));
        Assert.Contains(TriggerNadeDefaults.DisarmedTag, disarmed.Tags);

        Assert.False(nades.Damage(armed.Index, amount: 2.0, now: 7.0));
        Assert.False(armed.IsDead);
        Assert.Equal(1, nades.RemoteUseAll(s_owner.Id, now: 7.0));
        Assert.Equal(TriggerNadePhase.Detonating, armed.Phase);
        Assert.Equal(TriggerNadePhase.Armed, others.Phase);

        Assert.True(nades.Damage(armed.Index, amount: armed.MaxHealth, now: 7.5));
        Assert.True(armed.IsDead);
        Assert.Equal(TriggerNadePhase.Detonated, armed.Phase);
        Assert.Same(armed, Assert.Single(detonated));

        Assert.True(nades.Damage(disarmed.Index, amount: disarmed.MaxHealth, now: 8.0));
        Assert.True(disarmed.IsDead);
        Assert.Equal(TriggerNadePhase.DestroyedWithoutBlast, disarmed.Phase);
        Assert.Single(detonated);
    }

    [Fact]
    public void Small_smoke_grenade_detonation_spreads_emergency_smoke_cloud_in_raid()
    {
        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        session.Raid.Tick(at);
        Vector3D atFeet = session.Member.Motion!.Motion.Position;
        double worldAt = session.Raid.WorldSeconds(at);

        ThrowableDefinition smoke = new(
            "DA_Item_Throwable_SmokeGrenade_Small",
            "/Game/Pioneer/Items/Throwable/SmokeGrenade_Small/BP_Item_Throwable_SmokeGrenade_Small.BP_Item_Throwable_SmokeGrenade_Small_C",
            -1268138127,
            Ares.Structs.Game.GameNames.GasClouds.EmergencySmoke,
            RemoteTrigger: false,
            ThrowingDuration: 1,
            MaxLaunchVelocity: 2160,
            LowestLaunchVelocityFactor: 0.05,
            SpawnOnThrow: true,
            TriggerType: "Start",
            FuseSeconds: 0.1);

        Assert.Empty(session.Raid.Gas.Live);
        RaidGrenade thrown = session.Raid.Grenades.Throw(new RoundShooter(session.Member.Id, 0, 0, atFeet, false), smoke, atFeet, new Vector3D(1, 0, 0), radius: 0, now: worldAt);
        session.Raid.Tick(at + thrown.FuseSeconds + 0.05);

        Assert.True(thrown.Detonated);
        RaidGasCloud cloud = Assert.Single(session.Raid.Gas.Live);
        Assert.Equal(Ares.Structs.Game.World.GasClouds.EmergencySmoke, cloud.Kind);
        Assert.Equal(6, cloud.Kind.Seconds);
        Assert.Null(cloud.Kind.Effect);
    }

    [Fact]
    public void Full_smoke_grenade_detonation_spreads_smoke_cloud_with_350cm_radius_and_20s_duration_in_raid()
    {
        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        session.Raid.Tick(at);
        Vector3D atFeet = session.Member.Motion!.Motion.Position;
        double worldAt = session.Raid.WorldSeconds(at);

        ThrowableDefinition smoke = new(
            "DA_Item_SmokeGrenade",
            "/Game/Pioneer/Items/Throwable/SmokeGrenade/BP_Item_SmokeGrenade.BP_Item_SmokeGrenade_C",
            0,
            Ares.Structs.Game.GameNames.GasClouds.SmokeGrenade,
            RemoteTrigger: false,
            ThrowingDuration: 1,
            MaxLaunchVelocity: 2160,
            LowestLaunchVelocityFactor: 0.05,
            SpawnOnThrow: true,
            TriggerType: "Start",
            FuseSeconds: 0.1);

        Assert.Empty(session.Raid.Gas.Live);
        RaidGrenade thrown = session.Raid.Grenades.Throw(new RoundShooter(session.Member.Id, 0, 0, atFeet, false), smoke, atFeet, new Vector3D(1, 0, 0), radius: 0, now: worldAt);
        session.Raid.Tick(at + thrown.FuseSeconds + 0.05);

        Assert.True(thrown.Detonated);
        RaidGasCloud cloud = Assert.Single(session.Raid.Gas.Live);
        Assert.Equal(Ares.Structs.Game.World.GasClouds.SmokeGrenade, cloud.Kind);
        Assert.Equal(350, cloud.Kind.Radius);
        Assert.Equal(20, cloud.Kind.Seconds);
        Assert.Null(cloud.Kind.Effect);
    }

    [Fact]
    public void Incendiary_grenade_detonation_spreads_fire_cloud_and_burns_nearby_raider_in_raid()
    {
        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        session.Raid.Tick(at);
        Vector3D atFeet = session.Member.Motion!.Motion.Position;
        double worldAt = session.Raid.WorldSeconds(at);

        ThrowableDefinition incendiary = new(
            "DA_Item_DoTGrenade",
            "/Game/Pioneer/Items/Throwable/DoTGrenade/BP_Item_DoTGrenade.BP_Item_DoTGrenade_C",
            0,
            Ares.Structs.Game.GameNames.GasClouds.IncendiaryGrenade,
            RemoteTrigger: false,
            ThrowingDuration: 1,
            MaxLaunchVelocity: 2160,
            LowestLaunchVelocityFactor: 0.05,
            SpawnOnThrow: true,
            TriggerType: "Start",
            FuseSeconds: 0.1);

        Assert.False(session.Member.Burning.IsBurning);
        RaidGrenade thrown = session.Raid.Grenades.Throw(new RoundShooter(session.Member.Id, 0, 0, atFeet, false), incendiary, atFeet, new Vector3D(1, 0, 0), radius: 0, now: worldAt);
        session.Raid.Tick(at + 0.15);

        Assert.True(thrown.Detonated);
        RaidGasCloud cloud = Assert.Single(session.Raid.Gas.Live);
        Assert.Equal(Ares.Structs.Game.World.GasClouds.IncendiaryGrenade, cloud.Kind);
        Assert.Equal(750, cloud.Kind.Radius);
        Assert.Equal(0.5, cloud.Kind.DoseInterval);
        Assert.Equal(10, cloud.Kind.Seconds);
        Assert.Equal(Ares.Structs.Game.Characters.BurningEffects.Fire.Definition, cloud.Kind.Effect);
        Assert.True(session.Member.Burning.IsBurning);
    }

    [Fact]
    public void Grenade_detonation_with_stun_effect_electrifies_nearby_raider_in_raid()
    {
        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        session.Raid.Tick(at);
        Vector3D atFeet = session.Member.Motion!.Motion.Position;
        double worldAt = session.Raid.WorldSeconds(at);

        ThrowableDefinition shock = new(
            "DA_Item_StunGrenade",
            "/Game/Pioneer/Items/_GENERATED_/ExplosionThrowable/StunGrenade/BP_Item_StunGrenade.BP_Item_StunGrenade_C",
            -2035840261,
            "/Game/Pioneer/Items/_GENERATED_/ExplosionThrowable/StunGrenade/BP_WItem_StunGrenade.BP_WItem_StunGrenade_C",
            RemoteTrigger: false,
            ThrowingDuration: 1,
            MaxLaunchVelocity: 2160,
            LowestLaunchVelocityFactor: 0.05,
            SpawnOnThrow: true,
            TriggerType: "Start",
            FuseSeconds: 0.1,
            Blast: new JumpMineBlast(
                new BlastArea("GETT_StunGrenade_C", 600, [], Occluded: false),
                HurtsOwner: true,
                [Ares.Structs.Game.GameNames.ElectrifiedEffects.StrongArcStun, Ares.Structs.Game.Characters.ElectrifiedEffects.JoltMineStun.EffectClass]));

        Assert.False(session.Member.Electrification.IsStunned(worldAt));
        RaidGrenade thrown = session.Raid.Grenades.Throw(new RoundShooter(session.Member.Id, 0, 0, atFeet, false), shock, atFeet, new Vector3D(1, 0, 0), radius: 0, now: worldAt);
        session.Raid.Tick(at + 0.15);

        Assert.True(thrown.Detonated);
        Assert.True(session.Member.Electrification.IsStunned(worldAt + 0.15));
    }

    [Fact]
    public void Tagging_grenade_detonation_tags_nearby_raider_for_10s_within_1500cm_and_expires()
    {
        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        session.Raid.Tick(at);
        Vector3D atFeet = session.Member.Motion!.Motion.Position;
        double worldAt = session.Raid.WorldSeconds(at);

        LureTaggingGrenadeDefinition spec = LureTaggingGrenadeCatalog.TaggingGrenade;
        ThrowableDefinition tagging = new(
            spec.TechnicalName,
            "/Game/Pioneer/Items/Throwable/TaggingGrenade/BP_Item_Throwable_TaggingGrenade.BP_Item_Throwable_TaggingGrenade_C",
            0,
            spec.ActorPath + ".BP_WItem_Throwable_TaggingGrenade_C",
            RemoteTrigger: false,
            ThrowingDuration: 1,
            MaxLaunchVelocity: 2160,
            LowestLaunchVelocityFactor: 0.05,
            SpawnOnThrow: true,
            TriggerType: "Start",
            FuseSeconds: 0.1);

        Assert.Equal(3, spec.ServerTriggers[1].DelaySeconds);
        ulong target = session.Player.AiTarget;
        Assert.False(session.Raid.IsTagged(target, worldAt));
        RaidGrenade thrown = session.Raid.Grenades.Throw(new RoundShooter(session.Member.Id, 0, 0, atFeet, false), tagging, atFeet, new Vector3D(1, 0, 0), radius: 0, now: worldAt);

        double detonatedAt = at + 0.15;
        session.Raid.Tick(detonatedAt);
        double worldDetonated = session.Raid.WorldSeconds(detonatedAt);

        Assert.True(thrown.Detonated);
        Assert.True(session.Raid.IsTagged(target, worldDetonated));
        Assert.True(session.Member.IsTagged(worldDetonated));
        ShooterTag shooterTag = Assert.Single(session.Member.ActiveShooterTags(worldDetonated));
        Assert.Equal(session.Player.Pawn, shooterTag.NetGuid);
        Assert.Equal(10, shooterTag.TtlSeconds);
        Assert.Equal(10, spec.TagDurationSeconds);
        Assert.Equal(1500, spec.TagRange);
        Assert.True(session.Raid.IsTagged(target, worldDetonated + 9.0));

        session.Raid.Tick(detonatedAt + 10.1);
        double worldExpired = session.Raid.WorldSeconds(detonatedAt + 10.1);
        Assert.False(session.Raid.IsTagged(target, worldExpired));
        Assert.False(session.Member.IsTagged(worldExpired));
        Assert.Empty(session.Member.ActiveShooterTags(worldExpired));
    }

    [Fact]
    public void Tether_grenade_detonation_attaches_nearby_raider_with_verified_config_and_expires_after_ttl()
    {
        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        session.Raid.Tick(at);
        Vector3D atFeet = session.Member.Motion!.Motion.Position;
        double worldAt = session.Raid.WorldSeconds(at);

        LureTaggingGrenadeDefinition spec = LureTaggingGrenadeCatalog.TetherGrenade;
        ThrowableDefinition tether = new(
            spec.TechnicalName,
            "/Game/Pioneer/Items/Throwable/TetherGrenade/BP_Item_Throwable_TetherGrenade.BP_Item_Throwable_TetherGrenade_C",
            0,
            spec.ActorPath + ".BP_WItem_Throwable_TetherGrenade_C",
            RemoteTrigger: false,
            ThrowingDuration: 1,
            MaxLaunchVelocity: 2160,
            LowestLaunchVelocityFactor: 0.05,
            SpawnOnThrow: true,
            TriggerType: "Start",
            FuseSeconds: 0.1);

        Assert.Empty(session.Raid.ActiveTethers);
        RaidGrenade thrown = session.Raid.Grenades.Throw(new RoundShooter(session.Member.Id, 0, 0, atFeet, false), tether, atFeet, new Vector3D(1, 0, 0), radius: 0, now: worldAt);

        double detonatedAt = at + 0.15;
        session.Raid.Tick(detonatedAt);

        Assert.True(thrown.Detonated);
        Ares.Raid.World.ActiveTether link = Assert.Single(session.Raid.ActiveTethers);
        Assert.Equal(session.Player.AiTarget, link.Target);
        Assert.Equal(50, link.RestLength);
        Assert.Equal(1010, link.BreakLength);
        Assert.Equal(0.75, link.Springiness);
        Assert.Equal(850, spec.NearbyRadius);

        session.Raid.Tick(detonatedAt + spec.TetherConfig!.TimeToLiveSeconds + 0.1);
        Assert.Empty(session.Raid.ActiveTethers);
    }

    [Theory]
    [InlineData("DA_Item_Throwable_Glowstick_Blue", "Glowstick_Blue", -1411069838)]
    [InlineData("DA_Item_Throwable_Glowstick_Green", "Glowstick_Green", -1318412075)]
    [InlineData("DA_Item_Throwable_Glowstick_Red", "Glowstick_Red", 1967335777)]
    [InlineData("DA_Item_Throwable_Glowstick_Yellow", "Glowstick_Yellow", -237588358)]
    public void Glowsticks_are_supported_thrown_and_stay_lit_without_detonating(string technicalName, string folder, int assetId)
    {
        ThrowableDefinition glowstick = new(
            technicalName,
            $"/Game/Pioneer/Items/Throwable/{folder}/BP_Item_Throwable_{folder}.BP_Item_Throwable_{folder}_C",
            assetId,
            $"/Game/Pioneer/Items/Throwable/{folder}/BP_WItem_Throwable_{folder}.BP_WItem_Throwable_{folder}_C",
            RemoteTrigger: false,
            ThrowingDuration: 1,
            MaxLaunchVelocity: 2160,
            LowestLaunchVelocityFactor: 0.05,
            SpawnOnThrow: true);

        Assert.True(WorldGrenades.IsGlowstick(glowstick));
        Assert.True(WorldGrenades.IsSupported(glowstick));
        Assert.False(WorldGrenades.IsStandardTimed(glowstick));
        Assert.False(WorldGrenades.IsImpact(glowstick));
        Assert.NotNull(HandItemUse.Of(new ItemTraits(assetId) { Throwable = glowstick }));

        List<RaidGrenade> detonated = [];
        WorldGrenades grenades = new(Floor(), detonated.Add);
        RaidGrenade thrown = grenades.Throw(s_owner, glowstick, new Vector3D(0, 0, 100), new Vector3D(1, 0, 0), radius: 5, now: 0);

        Assert.False(thrown.DetonateOnImpact);
        Assert.Equal(double.PositiveInfinity, thrown.FuseSeconds);

        grenades.Tick(30.0);

        Assert.Empty(detonated);
        Assert.False(thrown.Detonated);
        Assert.False(thrown.Expired);
        Assert.True(thrown.Location.X > 0);
    }

    [Theory]
    [InlineData("DA_Item_Salvage_RubberDuck_Winner01", -1734532604)]
    [InlineData("DA_Item_Salvage_RubberDuck_Winner02", 1931019514)]
    [InlineData("DA_Item_Salvage_RubberDuck_Winner03", -979896315)]
    [InlineData("DA_Item_Salvage_Trinket_RubberDuck_Alien", 1150280080)]
    [InlineData("DA_Item_Salvage_Trinket_RubberDuck_Cow", -424524475)]
    [InlineData("DA_Item_Salvage_Trinket_RubberDuck_Flamingo", -299391245)]
    [InlineData("DA_Item_Salvage_Trinket_RubberDuck_Glitter", 1700565870)]
    [InlineData("DA_Item_Salvage_Trinket_RubberDuck_Lance", -606557836)]
    [InlineData("DA_Item_Salvage_Trinket_RubberDuck_Scrappy", -1376425844)]
    [InlineData("DA_Item_Salvage_Trinket_RubberDuck_Standard", 1738639721)]
    public void Rubber_ducks_are_throwable_props_that_rest_without_detonating_or_expiring(string technicalName, long assetId)
    {
        ThrowableDefinition duck = new(
            technicalName,
            $"/Game/Pioneer/Items/Salvage/Trinket_RubberDuck/{technicalName}.BP_C",
            assetId,
            $"/Game/Pioneer/Items/Salvage/Trinket_RubberDuck/{technicalName}.BP_WItem_C",
            RemoteTrigger: false,
            ThrowingDuration: 1,
            MaxLaunchVelocity: 2160,
            LowestLaunchVelocityFactor: 0.05,
            SpawnOnThrow: true,
            TriggerType: "Impact");

        Assert.True(WorldGrenades.IsRubberDuck(duck));
        Assert.False(WorldGrenades.IsImpact(duck));
        Assert.False(WorldGrenades.IsStandardTimed(duck));
        Assert.True(WorldGrenades.IsSupported(duck));

        HandItemUse? use = HandItemUse.Of(new ItemTraits(1) { Throwable = duck });
        Assert.NotNull(use);
        Assert.Same(duck, use.Throwable);

        List<RaidGrenade> detonated = [];
        WorldGrenades grenades = new(Floor(), detonated.Add);
        RaidGrenade thrown = grenades.Throw(s_owner, duck, new Vector3D(0, 0, 120), new Vector3D(1, 0, 0), radius: 7, now: 0);

        Assert.Equal(double.PositiveInfinity, thrown.FuseSeconds);
        grenades.Tick(WorldGrenades.MaxFlightSeconds + 5.0);

        Assert.Empty(detonated);
        Assert.False(thrown.Detonated);
        Assert.False(thrown.Expired);
        Assert.True(thrown.Location.X > 0);
        Assert.True(thrown.Location.Z is >= 0 and <= 20, $"expected resting duck near floor, got z={thrown.Location.Z}");

        grenades.Clear();
        Assert.True(thrown.Expired);
        Assert.Empty(detonated);
    }

    [Fact]
    public void Rubber_duck_predicate_rejects_mismatched_definitions()
    {
        ThrowableDefinition duck = new(
            "DA_Item_Salvage_Trinket_RubberDuck_Standard",
            "/Game/Pioneer/Items/Salvage/Trinket_RubberDuck/RubberDuck_Standard/BP_Item_Salvage_Trinket_RubberDuck_Standard.BP_Item_Salvage_Trinket_RubberDuck_Standard_C",
            1738639721,
            "/Game/Pioneer/Items/Salvage/Trinket_RubberDuck/RubberDuck_Standard/BP_WItem_Salvage_Trinket_RubberDuck_Standard.BP_WItem_Salvage_Trinket_RubberDuck_Standard_C",
            RemoteTrigger: false,
            ThrowingDuration: 1,
            MaxLaunchVelocity: 2160,
            LowestLaunchVelocityFactor: 0.05,
            SpawnOnThrow: true,
            TriggerType: "Impact");

        Assert.False(WorldGrenades.IsRubberDuck(duck with { TechnicalName = "DA_Item_Salvage_Trinket_RubberDuck_Unknown" }));
        Assert.False(WorldGrenades.IsRubberDuck(duck with { RemoteTrigger = true }));
        Assert.False(WorldGrenades.IsRubberDuck(duck with { SpawnOnThrow = false }));
        Assert.False(WorldGrenades.IsRubberDuck(duck with { TriggerType = "Manual" }));
        Assert.False(WorldGrenades.IsRubberDuck(duck with { TriggerType = null }));
        Assert.False(WorldGrenades.IsRubberDuck(duck with { MaxLaunchVelocity = 0 }));
        Assert.False(WorldGrenades.IsRubberDuck(duck with { Push = new JumpMinePush(ForceMagnitude.Small, ForceMagnitude.VerySmall, true) }));
        Assert.False(WorldGrenades.IsRubberDuck(duck with { Blast = HeGrenade().Blast }));
        Assert.False(WorldGrenades.IsRubberDuck(duck with
        {
            Cluster = new HomingClusterSpec(
                Count: 1,
                SearchRadius: 1000,
                TargetDelaySeconds: 0.1,
                SubMunitionBlast: HeGrenade().Blast!),
        }));
    }
}
