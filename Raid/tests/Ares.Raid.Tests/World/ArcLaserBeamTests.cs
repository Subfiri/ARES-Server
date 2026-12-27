using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

public sealed class ArcLaserBeamTests
{
    private static readonly ArcTargetBody s_body = new(MiddleHeight: 100, Radius: 35, HalfHeight: 90);
    private static readonly Double3 s_muzzle = new(0, 0, 100);
    private static readonly Double3 s_aim = new(1000, 0, 100);

    [Fact]
    public void Beam_deals_damage_on_touch_and_repeats_at_damage_gap()
    {
        ArcLaserBeam beam = new(Laser(damageOnTouch: true, oncePerBeam: false, gapSeconds: 0.25), s_body);
        IReadOnlyList<ArcSensedPlayer> players = [Player(1, x: 500)];

        ArcLaserTouch first = beam.Advance(1.00, s_muzzle, s_aim, players, collision: null);
        Assert.Equal(1UL, first.Target);
        Assert.Equal(1, first.Doses);
        Assert.Null(first.World);

        ArcLaserTouch beforeGap = beam.Advance(1.20, s_muzzle, s_aim, players, collision: null);
        Assert.Equal(0, beforeGap.Doses);

        ArcLaserTouch atGap = beam.Advance(1.25, s_muzzle, s_aim, players, collision: null);
        Assert.Equal(1, atGap.Doses);

        ArcLaserTouch twoGapsLater = beam.Advance(1.75, s_muzzle, s_aim, players, collision: null);
        Assert.Equal(2, twoGapsLater.Doses);
    }

    [Fact]
    public void Beam_without_damage_on_touch_waits_one_gap_before_first_dose()
    {
        ArcLaserBeam beam = new(Laser(damageOnTouch: false, oncePerBeam: false, gapSeconds: 0.5), s_body);
        IReadOnlyList<ArcSensedPlayer> players = [Player(1, x: 500)];

        Assert.Equal(0, beam.Advance(0.0, s_muzzle, s_aim, players, collision: null).Doses);
        Assert.Equal(0, beam.Advance(0.49, s_muzzle, s_aim, players, collision: null).Doses);
        Assert.Equal(1, beam.Advance(0.50, s_muzzle, s_aim, players, collision: null).Doses);
    }

    [Fact]
    public void Once_per_beam_hurts_each_target_only_once_until_beam_restarts()
    {
        ArcLaserBeam beam = new(Laser(damageOnTouch: true, oncePerBeam: true, gapSeconds: 0.25), s_body);
        IReadOnlyList<ArcSensedPlayer> players = [Player(1, x: 500)];

        Assert.Equal(1, beam.Advance(0.0, s_muzzle, s_aim, players, collision: null).Doses);
        // Lose target, then sweep back onto the same target during the same beam.
        Assert.Equal(0UL, beam.Advance(0.1, s_muzzle, s_aim, [], collision: null).Target);
        ArcLaserTouch repeat = beam.Advance(0.2, s_muzzle, s_aim, players, collision: null);
        Assert.Equal(1UL, repeat.Target);
        Assert.Equal(0, repeat.Doses);

        // Restarting the beam clears touched targets.
        beam.Start();
        Assert.Equal(1, beam.Advance(0.3, s_muzzle, s_aim, players, collision: null).Doses);
    }

    [Fact]
    public void Nearest_perceivable_player_is_hit_and_downed_players_are_ignored()
    {
        ArcLaserBeam beam = new(Laser(damageOnTouch: true, oncePerBeam: false, gapSeconds: 0.25), s_body);
        ArcSensedPlayer downedNear = Player(10, x: 300) with { Status = PlayerStateStatus.Dbno };
        ArcSensedPlayer aliveMid = Player(20, x: 600);
        ArcSensedPlayer aliveFar = Player(30, x: 900);

        ArcLaserTouch touch = beam.Advance(0.0, s_muzzle, s_aim, [aliveFar, downedNear, aliveMid], collision: null);
        Assert.Equal(20UL, touch.Target);
        Assert.Equal(1, touch.Doses);
    }

    [Fact]
    public void Floor_collision_stops_the_beam_when_aimed_downward()
    {
        ArcLaserBeam beam = new(Laser(damageOnTouch: true, oncePerBeam: false, gapSeconds: 0.25), s_body);
        Double3 muzzle = Double3.From(WalkerYard.Place with { Z = WalkerYard.FloorHeight + 300 });
        Double3 down = Double3.From(WalkerYard.Place with { Z = WalkerYard.FloorHeight - 200 });

        ArcLaserTouch touch = beam.Advance(0.0, muzzle, down, [], WalkerYard.Floor());
        Assert.Equal(0UL, touch.Target);
        Assert.Equal(0, touch.Doses);
        Assert.NotNull(touch.World);
        Assert.Equal(WalkerYard.FloorHeight, touch.World.Value.Point.Z, 1.0);
    }

    private static ArcSensedPlayer Player(ulong id, double x) =>
        new(id, new Vector3D(x, 0, 0), default, CharacterStance.Stand, false, LocoMode.Still, null)
        {
            Status = PlayerStateStatus.Alive,
        };

    private static ArcLaser Laser(bool damageOnTouch, bool oncePerBeam, double gapSeconds) =>
        new(
            CapabilityId: 1,
            Name: "TestLaser",
            PartIds: [1],
            RequiredIntactness: 0,
            StateMachineClass: "SM_Test",
            WindUpSeconds: 0.5,
            WindDownSeconds: 0.5,
            Beams: 1,
            BeamGapSeconds: 0,
            BeamSeconds: 2,
            AbilityClass: "GA_Test",
            Radius: 10,
            Beyond: 500,
            ShootPast: 0,
            HitsOwner: false,
            OncePerBeam: oncePerBeam,
            DamageEffect: "GE_Test",
            Damage: [],
            DamageGapSeconds: gapSeconds,
            DamageOnTouch: damageOnTouch,
            Muzzles: []);
}
