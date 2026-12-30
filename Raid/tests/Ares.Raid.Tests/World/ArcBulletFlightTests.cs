using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>A slow bolt (the Hornet's: 25 m/s, 75 m, falling) flying at players 14 m away.</summary>
public sealed class ArcBulletFlightTests
{
    private const double Speed = 2500;
    private const double Range = 7500;
    private const double Step = 1.0 / 30;
    private const ulong Target = 0x5151;

    private static readonly Vector3D s_muzzle = new(0, 0, 500);
    private static readonly Vector3D s_feet = new(1400, 0, 0);

    private static ArcShootingProfile Profile => TestGameData.Arc(Arcs.Hornet).Profile.Shooting!;

    [Fact]
    public void A_bolt_raised_for_its_drop_hits_the_middle_of_a_target_that_stands_still()
    {
        (ArcBulletContact contact, double at) = Assert.NotNull(Fly(Shot(), _ => Player(s_feet)));

        Assert.Equal(Target, contact.Target);
        Assert.Equal(Profile.AimHeight, contact.Entry.Point.Z, 30.0);
        // Along the way it flew over the straight line to its aim point.
        Assert.True(Velocity().Z > (Profile.AimHeight - s_muzzle.Z) / s_feet.X * Velocity().X);
        Assert.InRange(contact.Seconds, 1365 / Speed, 1500 / Speed);
        Assert.InRange(at, contact.Seconds, contact.Seconds + Step + 1e-9);
    }

    [Fact]
    public void A_target_that_walks_aside_dodges_it() =>
        Assert.Null(Fly(Shot(), time => Player(s_feet with { Y = 300 * time })));

    [Fact]
    public void The_nearest_player_in_its_way_is_hit_and_one_down_is_passed()
    {
        ArcSensedPlayer near = Player(s_feet with { X = 1300 }) with { Target = 2 };
        ArcBulletContact first = Assert.NotNull(Shot().Advance(double.PositiveInfinity, [Player(s_feet), near]));
        Assert.Equal(2UL, first.Target);

        // Ten metres out it still flies over a head.
        ArcBulletContact over = Assert.NotNull(Shot().Advance(double.PositiveInfinity, [Player(s_feet), near with { Location = s_feet with { X = 1000 } }]));
        Assert.Equal(Target, over.Target);

        ArcBulletContact passed = Assert.NotNull(Shot().Advance(double.PositiveInfinity, [Player(s_feet), near with { Status = PlayerStateStatus.Dbno }]));
        Assert.Equal(Target, passed.Target);

        // Where ARCs go on at downed players, their bullets reach them too, but no dead or hidden one.
        ArcSensedPlayer hunted = near with { Status = PlayerStateStatus.Dbno, HuntedDowned = true };
        Assert.Equal(2UL, Assert.NotNull(Shot().Advance(double.PositiveInfinity, [Player(s_feet), hunted])).Target);
        Assert.Equal(Target, Assert.NotNull(Shot().Advance(double.PositiveInfinity, [Player(s_feet), hunted with { Status = PlayerStateStatus.Dead }])).Target);
        Assert.Equal(Target, Assert.NotNull(Shot().Advance(double.PositiveInfinity, [Player(s_feet), hunted with { Covered = true }])).Target);
    }

    [Fact]
    public void It_ends_at_its_world_impact_or_its_range()
    {
        ArcBulletFlight blocked = Shot(new ArcBulletImpact(default, Vector3.UnitZ, Vector3.UnitX, 0.3));
        Assert.Null(blocked.Advance(0.29, [Player(s_feet)]));
        Assert.False(blocked.Ended);
        Assert.Null(blocked.Advance(5, [Player(s_feet)]));
        Assert.Equal((true, 0.3), (blocked.Ended, blocked.Seconds));

        ArcBulletFlight free = new(s_muzzle, new Vector3((float)Speed, 0, 0), Range, 0, null, Profile);
        Assert.Null(free.Advance(double.PositiveInfinity, []));
        Assert.True(free.Ended);
        Assert.Equal(Range / Speed, free.Seconds, 1e-6);
    }

    [Theory]
    [InlineData(1400, 100)]
    [InlineData(1400, 1500)]
    [InlineData(4000, -800)]
    public void The_firing_direction_carries_a_falling_bolt_through_its_aim_point(double x, double z)
    {
        Vector3D direction = ArcGunnery.Direction(s_muzzle, new Vector3D(x, 0, z), default, Speed, 1);

        Assert.Equal(1, Math.Sqrt((direction.X * direction.X) + (direction.Y * direction.Y) + (direction.Z * direction.Z)), 1e-9);
        double seconds = x / (direction.X * Speed);
        Assert.Equal(z, s_muzzle.Z + (direction.Z * Speed * seconds) + (ArcHoverTuning.GravityZ * seconds * seconds / 2), 1e-6);
        // Without gravity it points straight at it; a point out of reach is fired at as far as it carries.
        Vector3D straight = ArcGunnery.Direction(s_muzzle, new Vector3D(x, 0, z), default, Speed, 0);
        Assert.Equal((z - s_muzzle.Z) / x, straight.Z / straight.X, 1e-9);
        Assert.True(ArcGunnery.Direction(s_muzzle, new Vector3D(20000, 0, 500), default, Speed, 1).Z > 0);
    }

    private static Vector3 Velocity()
    {
        Vector3D direction = ArcGunnery.Direction(s_muzzle, s_feet with { Z = Profile.AimHeight }, default, Speed, 1);
        return new Vector3((float)(direction.X * Speed), (float)(direction.Y * Speed), (float)(direction.Z * Speed));
    }

    private static ArcBulletFlight Shot(ArcBulletImpact? impact = null) => new(s_muzzle, Velocity(), Range, 1, impact, Profile);

    private static ArcSensedPlayer Player(Vector3D feet) => new(Target, feet, default, CharacterStance.Stand, false, LocoMode.Still, null)
    {
        Status = PlayerStateStatus.Alive,
    };

    // Flies a bolt a frame at a time past a player who moves with time.
    private static (ArcBulletContact Contact, double At)? Fly(ArcBulletFlight bolt, Func<double, ArcSensedPlayer> player)
    {
        for (int frame = 1; !bolt.Ended; frame++)
        {
            if (bolt.Advance(frame * Step, [player(frame * Step)]) is { } contact)
            {
                return (contact, frame * Step);
            }
        }

        return null;
    }
}
