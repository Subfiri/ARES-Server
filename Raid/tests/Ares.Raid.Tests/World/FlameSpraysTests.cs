using System.Numerics;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>What a spray that burns sets on fire.</summary>
public sealed class FlameSpraysTests
{
    private const double At = 100;

    /// <summary>A spray like the Flame Spray, whose effect also executes as it is applied.</summary>
    internal static FlameSprayDefinition Spray { get; } = new("DA_Item_SprayCan_Fire", "",
        new BurningEffect(BurningEffects.ExploitArea.Definition with { EffectClass = "/Game/Test/GE_Spray.GE_Spray_C", ExecutePeriodicOnApplication = true }, 1.3),
        WearPerSecond: 0.05, WalkOnPrimaryUse: false, BlockSprintDuringUse: true,
        new SprayReach(110, 60, 4.5, [new SprayBall(new Vector3D(0, 0, -25), 36), new SprayBall(new Vector3D(0, 0, 25), 14)]),
        [new SprayBall(new Vector3D(0, 0, 22), 26), new SprayBall(new Vector3D(0, 0, -33), 50)]);

    [RealDataTheory]
    [InlineData(150, 0, true)]
    [InlineData(380, 0, true)]
    [InlineData(450, 0, false)]
    [InlineData(200, 180, false)]
    public void It_burns_another_raider_its_shape_reaches(double distance, double turned, bool reached)
    {
        (ScriptedPlayer by, ScriptedPlayer other, Vector3D feet) = Two(distance);
        Apply(by, feet, At, double.DegreesToRadians(turned));
        Assert.False(by.Member.Burning.IsBurning);
        Assert.Equal(reached, other.Member.Burning.IsBurning);
        Assert.All(other.Member.Burning.Burns, burn =>
            Assert.Equal((Spray.Burn, by.Member.Id, by.Player.Pawn), (burn.Effect, burn.Source.Attacker!.Value, burn.Source.Shown.Instigator)));
    }

    [RealDataFact]
    public void It_burns_a_downed_raider_too()
    {
        (ScriptedPlayer by, ScriptedPlayer other, Vector3D feet) = Two(150);
        Assert.True(other.Member.Vitals.Down());
        Apply(by, feet, At);
        Assert.True(other.Member.Burning.IsBurning);
    }

    [RealDataFact]
    public void The_fire_goes_out_as_soon_as_the_spray_reaches_them_no_more()
    {
        (ScriptedPlayer by, ScriptedPlayer other, Vector3D feet) = Two(150);
        Apply(by, feet, At);
        Apply(by, feet, At + 0.1);
        Assert.True(other.Member.Burning.IsBurning);
        Apply(by, feet, At + 0.2, Math.PI);
        Assert.False(other.Member.Burning.IsBurning);
    }

    [RealDataFact]
    public void The_fire_goes_out_when_the_spray_stops()
    {
        (ScriptedPlayer by, ScriptedPlayer other, Vector3D feet) = Two(150);
        Apply(by, feet, At);

        // Nothing is in use in their hand.
        by.Raid.FlameSprays.Advance(other.Member, At + 0.01);
        Assert.False(other.Member.Burning.IsBurning);
    }

    [RealDataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void It_does_not_burn_through_a_wall(bool wall)
    {
        Vector3D feet = new(0, 0, 30000);
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        CollisionBody box = SyntheticMaps.Body("wall", boxes: [SyntheticMaps.Box(new Vector3(2, 1000, 500))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex };
        builder.AddPlacement(builder.AddBody(box), cell, SyntheticMaps.At(wall ? 60 : 5000, 0, feet.Z), CollisionChannelMask.Of(GameCollisionChannels.DamageOcclusion));
        ScriptedPlayer by = new(loadout: InventoryTests.StandardLoadout(), collision: builder.Build());
        ScriptedPlayer other = new(by, 43);
        by.Possess();
        other.Possess();
        other.Settle(30, 100, feet with { X = 150 });
        by.Settle(30, 100, feet);
        (_, ArcHealth health) = Arc(by, feet with { X = 200, Z = feet.Z + 150 });
        double full = health.Health.Sum();

        Apply(by, feet, At);

        Assert.Equal((!wall, !wall), (other.Member.Burning.IsBurning, health.Health.Sum() < full));
    }

    [RealDataFact]
    public void It_hurts_an_arc_with_every_application_and_turns_it_on_who_sprays()
    {
        ScriptedPlayer by = new(loadout: InventoryTests.StandardLoadout());
        by.Possess();
        Vector3D feet = High(by);
        (WorldArc arc, ArcHealth health) = Arc(by, feet with { X = feet.X + 200, Z = feet.Z + 150 });
        (WorldArc behind, ArcHealth spared) = Arc(by, feet with { X = feet.X - 400, Z = feet.Z + 150 });
        double full = health.Health.Sum();
        double untouched = spared.Health.Sum();

        Apply(by, feet, At);
        double once = full - health.Health.Sum();
        Apply(by, feet, At + 0.1);

        Assert.True(once > 0);
        Assert.Equal(2 * once, full - health.Health.Sum(), 1e-3);
        Assert.Equal(checked((uint)by.Player.Pawn), health.LastInstigator);
        Assert.Equal(by.Player.AiTarget, by.Raid.Arcs.Target(arc));
        Assert.Equal(untouched, spared.Health.Sum());
        Assert.NotEqual(arc.Index, behind.Index);
    }

    [RealDataFact]
    public void Of_a_large_arc_only_parts_in_the_flames_take_damage()
    {
        ScriptedPlayer by = new(loadout: InventoryTests.StandardLoadout());
        by.Possess();
        Vector3D feet = High(by);
        WorldArc arc = by.Raid.Arcs.Spawn(Arcs.Bastion, feet, default)!;
        ArcHealth health = by.Raid.Arcs.Health(arc)!;
        double[] full = [.. health.Health];
        ArcBlastBody body = Assert.Single(by.Raid.Arcs.Bodies);
        Assert.SkipWhen(body.Hull is null, "The game data was extracted before it had the shapes of the parts.");

        // From beside it, close enough to reach into it and no farther than its near side.
        Apply(by, body.Centre with { X = body.Centre.X - 400, Z = body.Centre.Z - 150 }, At);

        int hurt = full.Where((before, part) => health.Health[part] < before).Count();
        Assert.InRange(hurt, 1, full.Length - 1);
    }

    [RealDataFact]
    public void A_raider_draws_the_flame_spray_from_the_belt_and_burns_another_with_it()
    {
        Assert.SkipWhen(TestGameData.Data.Items.FlameSprays.IsEmpty, "The game data was extracted before it held the sprays that burn.");
        FlameSprayDefinition real = Assert.Single(TestGameData.Data.Items.FlameSprays);
        const ulong Released = 1UL << WeaponProtocol.AllowPrimaryBit;
        const ulong Held = Released | (1UL << WeaponProtocol.FireDownBit);
        const ulong Pressed = Held | (1UL << WeaponProtocol.FirePressedBit);
        ScriptedPlayer by = new(loadout: GadgetTests.AddGadget(WeaponTests.WithWeapons(), TestGameData.Data.Items.ByTechnicalName[real.TechnicalName].AssetId, 0)) { Yaw = 0 };
        ScriptedPlayer other = new(by, 43, loadout: InventoryTests.StandardLoadout() with { UserId = 43 });
        by.Possess();
        other.Possess();
        (_, double at) = by.Settle(30, 101);
        (_, at) = other.Settle(30, at);
        RaidInventory inventory = by.Member.Inventory;
        Vector3D target = other.Member.Motion!.Motion.Position;
        Vector3D place = target with { X = target.X - 150 };
        uint frame = by.Channels.InputFrame!.Value;
        by.Equip(frame + 1, by.Player.HeldItems[inventory.Containers[inventory.Belt].Items[0]!.Id], 1);
        Play(40, _ => Released);
        Assert.False(by.Member.Weapons.SpraysFlames);

        Play(30, step => step == 0 ? Pressed : Held);
        Assert.True(by.Member.Weapons.SpraysFlames);
        Assert.Equal(real.Burn, Assert.Single(other.Member.Burning.Burns).Effect);
        long hits = other.Member.Hits.End;
        Assert.InRange(hits, 9, 12);

        Play(5, _ => Released);
        Assert.False(other.Member.Burning.IsBurning);
        Assert.InRange(other.Member.Hits.End - hits, 0, 3);
        Assert.Equal(0.5 - real.WearPerSecond, inventory.Containers[inventory.Belt].Items[0]!.Durability, 1e-6);

        // One who goes down with it in use burns nobody any more.
        Play(30, step => step == 0 ? Pressed : Held);
        Assert.True(other.Member.Burning.IsBurning);
        Assert.True(by.Member.Vitals.Down());
        Play(1, _ => Held);
        hits = other.Member.Hits.End;
        Play(10, _ => Held);
        Assert.Equal(hits, other.Member.Hits.End);
        return;

        void Play(int frames, Func<int, ulong> flags)
        {
            for (int step = 0; step < frames; step++)
            {
                by.AcknowledgeSent();
                by.Input(frame, frame + 1, position: place, weaponFlags: flags(step));
                frame++;
                by.Service(at += 0.034);
            }
        }
    }

    [Theory]
    [InlineData(150, 0, true)]
    [InlineData(380, 0, true)]
    [InlineData(450, 0, false)]
    [InlineData(200, 180, false)]
    public void Synthetic_spray_shape_reaches_expected_distances_and_angles(double distance, double turned, bool reached)
    {
        MeleePose pose = new(new Vector3D(0, 0, 0), Low: false, double.DegreesToRadians(turned), Pitch: 0);
        WorldBall[] balls = SprayShape.Balls(Spray.Reach, Spray.Reach.Balls, pose);
        ArcSensedPlayer target = new(1, new Vector3D(distance, 0, 0), default, CharacterStance.Stand, Crouched: false, LocoMode.Still, SpawnedAt: null);

        Assert.Equal(Spray.Reach.Balls.Length, balls.Length);
        Assert.Equal(reached, SprayShape.Touches(balls, target));
    }

    [Fact]
    public void Synthetic_spray_shape_scales_radii_and_rotates_with_yaw()
    {
        MeleePose forward = new(default, Low: false, Yaw: 0, Pitch: 0);
        MeleePose backward = new(default, Low: false, Yaw: Math.PI, Pitch: 0);

        WorldBall[] ahead = SprayShape.Balls(Spray.Reach, Spray.Reach.Balls, forward);
        WorldBall[] behind = SprayShape.Balls(Spray.Reach, Spray.Reach.Balls, backward);

        Assert.Equal(Spray.Reach.Balls[0].Radius * Spray.Reach.Scale, ahead[0].Radius, 1e-6);
        Assert.Equal(ahead[0].Centre.X, -behind[0].Centre.X, 1e-6);
        Assert.Equal(ahead[1].Centre.X, -behind[1].Centre.X, 1e-6);
        Assert.Equal(ahead[0].Centre.Z, behind[0].Centre.Z, 1e-6);
        Assert.Equal(Spray.Reach.UpwardsOffset, SprayShape.Origin(Spray.Reach, forward).Z - forward.Middle.Z, 1e-6);
    }

    [Fact]
    public void Synthetic_flame_spray_definition_exposes_expected_constants()
    {
        Assert.Equal(5, FlameSprayDefinition.PartLogBase);
        Assert.Equal(1.3, Spray.Burn.Damage, 1e-6);
        Assert.Equal(0.05, Spray.WearPerSecond, 1e-6);
        Assert.False(Spray.WalkOnPrimaryUse);
        Assert.True(Spray.BlockSprintDuringUse);
        Assert.NotEmpty(Spray.PartBalls);
    }

    private static void Apply(ScriptedPlayer by, Vector3D feet, double at, double yaw = 0) =>
        by.Raid.FlameSprays.Apply(by.Member, Spray, new MeleePose(feet, Low: false, yaw, Pitch: 0), at);

    // Two raiders of different squads high above the map, the second that far away along the X axis.
    private static (ScriptedPlayer By, ScriptedPlayer Other, Vector3D Feet) Two(double distance)
    {
        ScriptedPlayer by = new(loadout: InventoryTests.StandardLoadout());
        ScriptedPlayer other = new(by, 43);
        by.Possess();
        other.Possess();
        Vector3D feet = High(by);
        other.Settle(30, 100, feet with { X = feet.X + distance });
        by.Settle(30, 100, feet);
        return (by, other, feet);
    }

    private static Vector3D High(ScriptedPlayer session)
    {
        Vector3D feet = session.Member.Spawn.Location;
        return new Vector3D(Math.Round(feet.X), Math.Round(feet.Y), 30000);
    }

    private static (WorldArc Arc, ArcHealth Health) Arc(ScriptedPlayer session, Vector3D at)
    {
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Wasp, at, default)!;
        return (arc, session.Raid.Arcs.Health(arc)!);
    }
}
