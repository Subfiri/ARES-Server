using Ares.Common.Game.Enemies;
using Ares.Common.Game.Inventory;
using Ares.Raid.Tests.World.Movement;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.Tests.World;

/// <summary>Shots of a raider at the Powered Descender another one glides with.</summary>
public sealed class DescenderShotTests
{
    private const string TechnicalName = "DA_Item_PoweredDescender";
    private const long ShooterId = 42;
    private const long VictimId = 43;
    private const double Distance = 300;
    private const ulong Ready = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const ulong Held = Ready | (1UL << WeaponProtocol.FireDownBit);
    private const ulong Pressed = Held | (1UL << WeaponProtocol.FirePressedBit);

    private readonly ScriptedPlayer _victim;
    private uint _frame;
    private double _at;
    private Vector3D _position;

    // A raid on a platform 300 m over the ground, with the shooter on it as well.
    public DescenderShotTests()
    {
        Assert.SkipWhen(TestGameData.Raid.LacksDescenderThrust, "The game data was extracted before it held the thrust of the Powered Descender.");
        ScriptedPlayer shooter = new(loadout: WeaponTests.WithWeapons());
        Vector3D spawn = new ScriptedPlayer(shooter, VictimId).Member.Spawn.Location;
        shooter = new ScriptedPlayer(loadout: WeaponTests.WithWeapons(), collision: ScriptedClient.Map((spawn with { Z = spawn.Z - 11 }, new System.Numerics.Vector3(200, 200, 10)),
            (spawn with { Z = spawn.Z - 30000 }, new System.Numerics.Vector3(3000, 3000, 10))));
        shooter.Possess();
        _victim = new ScriptedPlayer(shooter, VictimId, GadgetTests.AddGadget(WeaponTests.WithWeapons() with { UserId = VictimId }, TestGameData.Data.Items.ByTechnicalName[TechnicalName].AssetId, 0));
        _victim.Possess();
        (_frame, _at) = _victim.Settle(30, 101);
        _position = _victim.Member.Spawn.Location;
    }

    private RaidWeapons Weapons => _victim.Member.Weapons;

    [Fact]
    public void A_shot_takes_power_from_it_and_hurts_nobody()
    {
        Glide();
        double power = Weapons.GadgetPower;
        ShotDamage gun = FirearmRig.InHand(_victim.Raid.Player(ShooterId)!.Inventory)!.Damage;
        double damage = gun.Damage.Physical * ArcDamageCalculator.Falloff(_victim.Raid.GameData.ArcDamage, gun, Distance);

        Assert.Null(_victim.Raid.ApplyPlayerBullet(Shot(PoweredDescender.ItemBone)));
        Assert.Equal(power - Math.Clamp(damage, 4, 20), Weapons.GadgetPower, 1e-6);
        Assert.True(_victim.Member.Vitals.IsFullHealth);
        Assert.Equal(0, _victim.Member.Hits.End);
        Assert.True(Weapons.DescenderInUse);

        // A shot at the raider still hurts, and takes no power.
        power = Weapons.GadgetPower;
        Assert.NotNull(_victim.Raid.ApplyPlayerBullet(Shot("spine_03")));
        Assert.Equal(power, Weapons.GadgetPower);
    }

    [Fact]
    public void Who_cannot_be_hurt_keeps_the_power()
    {
        Glide();
        double power = Weapons.GadgetPower;
        _victim.Member.Invulnerable = true;
        Assert.Null(_victim.Raid.ApplyPlayerBullet(Shot(PoweredDescender.ItemBone)));
        Assert.Equal(power, Weapons.GadgetPower);
    }

    /// <summary>The client glides on by itself, and its frames wait while it is in the air: only this one tells it in time.</summary>
    [Fact]
    public void Shots_that_end_the_glide_are_shown_to_its_raider_in_the_air()
    {
        Glide();
        int frames = _victim.Channels.BlackboardFrames;
        Report(Held);
        Assert.Equal(frames, _victim.Channels.BlackboardFrames);
        for (int shot = 0; shot < 30 && Weapons.GadgetPower > 0; shot++)
        {
            _ = _victim.Raid.ApplyPlayerBullet(Shot(PoweredDescender.ItemBone));
        }

        Report(Held);
        Report(Held);
        Report(Held);
        Assert.False(Weapons.DescenderInUse);
        Assert.True(_victim.Channels.SimulatedCharacter is { Unsettled: true, Body.Airborne: true });
        Assert.Equal(frames + 1, _victim.Channels.BlackboardFrames);

        // Whoever still sees it in use and hits it hurts nobody.
        Assert.Null(_victim.Raid.ApplyPlayerBullet(Shot(PoweredDescender.ItemBone)));
        Assert.True(_victim.Member.Vitals.IsFullHealth);
    }

    /// <summary>A raider who lets go in the air and opens it again would glide longer on their own screen than in the raid.</summary>
    [Fact]
    public void Lost_power_is_shown_in_the_air_as_soon_as_its_raider_lets_go()
    {
        Glide();
        Assert.Null(_victim.Raid.ApplyPlayerBullet(Shot(PoweredDescender.ItemBone)));
        int frames = _victim.Channels.BlackboardFrames;
        Report(Held);
        Assert.Equal(frames, _victim.Channels.BlackboardFrames);

        for (int tick = 0; tick < 5; tick++)
        {
            Report(Ready);
        }

        Assert.False(Weapons.DescenderInUse);
        Assert.True(_victim.Channels.SimulatedCharacter is { Unsettled: true, Body.Airborne: true });
        Assert.Equal(frames + 1, _victim.Channels.BlackboardFrames);
    }

    [Fact]
    public void A_glide_nobody_shot_at_shows_nothing_in_the_air()
    {
        Glide();
        int frames = _victim.Channels.BlackboardFrames;
        for (int tick = 0; tick < 5; tick++)
        {
            Report(Ready);
        }

        Assert.False(Weapons.DescenderInUse);
        Assert.Equal(frames, _victim.Channels.BlackboardFrames);
    }

    // Draws the descender, walks off the platform, falls and opens it.
    private void Glide()
    {
        RaidInventory inventory = _victim.Member.Inventory;
        _victim.Equip(_frame + 1, _victim.Player.HeldItems[inventory.Containers[inventory.Belt].Items[0]!.Id], 1);
        for (int tick = 0; tick < 60; tick++)
        {
            Report(Ready);
        }

        for (int tick = 0; tick < 120 && _victim.Channels.SimulatedCharacter is not { Body.Airborne: true }; tick++)
        {
            Report(Ready, forward: sbyte.MaxValue);
        }

        for (int tick = 0; tick < 10; tick++)
        {
            Report(Ready);
        }

        Report(Pressed);
        for (int tick = 0; tick < 15; tick++)
        {
            Report(Held);
        }

        Assert.True(Weapons.DescenderInUse);
        Assert.True(_victim.Channels.SimulatedCharacter is { Unsettled: true, Body.Airborne: true });
    }

    // One frame of the client, which moves as the raid has it.
    private void Report(ulong controls, sbyte? forward = null)
    {
        if (_victim.Channels.SimulatedCharacter is { } character)
        {
            double ahead = (_frame + 1 - character.Frame) * PawnBlackboard.TickSeconds;
            _position = new Vector3D(character.Position.X + (character.Velocity.X * ahead), character.Position.Y + (character.Velocity.Y * ahead), character.Position.Z + (character.Velocity.Z * ahead));
        }

        _victim.Input(_frame, _frame + 1, position: _position, weaponFlags: controls, forward: forward);
        _victim.Service(_at);
        (_frame, _at) = (_frame + 1, _at + PawnBlackboard.TickSeconds);
    }

    private BulletHit Shot(string bone)
    {
        HitResult result = new()
        {
            BlockingHit = true,
            Location = _position,
            ImpactPoint = _position,
            TraceStart = _position with { X = _position.X - Distance },
            TraceEnd = _position with { X = _position.X + 1000 },
            BoneName = new NetworkName(bone, 0),
        };
        return new BulletHit(ShooterId, FunctionNames.ServerHandleClientHitOnPawn, 1, BulletHitTarget.Player, _victim.Player.Pawn, null, result, 19000, _position, 0, VictimId)
            .FromHand(_victim.Raid);
    }
}
