using Ares.Common.Game.Players;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>Focused unit tests for <see cref="PlayerHitLog"/>.</summary>
public sealed class PlayerHitLogTests
{
    [Fact]
    public void Empty_log_starts_at_zero_and_returns_no_hits()
    {
        PlayerHitLog log = new();

        Assert.Equal(0, log.End);
        Assert.Empty(log.Since(0));
        Assert.Empty(log.Since(5));
        Assert.Empty(log.Since(-3));
    }

    [Fact]
    public void Add_rejects_null_report()
    {
        PlayerHitLog log = new();

        Assert.Throws<ArgumentNullException>(() => log.Add(null!));
        Assert.Equal(0, log.End);
    }

    [Fact]
    public void Add_and_Since_return_hits_oldest_first_from_each_client_cursor()
    {
        PlayerHitLog log = new();
        PlayerHitReport first = Hit(1, headshot: false, arc: 10);
        PlayerHitReport second = Hit(2, headshot: true, arc: 11);
        PlayerHitReport third = Hit(3, headshot: false, arc: null);

        log.Add(first);
        log.Add(second);
        long midCursor = log.End;
        log.Add(third);

        Assert.Equal(3, log.End);
        Assert.Equal([first, second, third], log.Since(0));
        Assert.Equal([second, third], log.Since(1));
        Assert.Equal([third], log.Since(midCursor));
        Assert.Empty(log.Since(log.End));
        Assert.Empty(log.Since(log.End + 10));
    }

    [Fact]
    public void Past_capacity_oldest_hits_are_dropped_and_stale_cursors_skip_them()
    {
        PlayerHitLog log = new();
        for (int i = 0; i < 70; i++)
        {
            log.Add(Hit((ulong)i));
        }

        Assert.Equal(70, log.End);

        IReadOnlyList<PlayerHitReport> fromZero = log.Since(0);
        Assert.Equal(64, fromZero.Count);
        Assert.Equal(6UL, fromZero[0].Source.Instigator);
        Assert.Equal(69UL, fromZero[^1].Source.Instigator);

        // A cursor older than the retained window behaves the same as cursor 0.
        IReadOnlyList<PlayerHitReport> fromNegative = log.Since(-5);
        Assert.Equal(64, fromNegative.Count);
        Assert.Equal(6UL, fromNegative[0].Source.Instigator);

        // A cursor right at the start of the retained window returns all 64 kept hits.
        IReadOnlyList<PlayerHitReport> fromWindowStart = log.Since(6);
        Assert.Equal(64, fromWindowStart.Count);
        Assert.Equal(6UL, fromWindowStart[0].Source.Instigator);

        // A cursor inside the retained window returns only newer hits.
        IReadOnlyList<PlayerHitReport> fromTail = log.Since(68);
        Assert.Equal(2, fromTail.Count);
        Assert.Equal(68UL, fromTail[0].Source.Instigator);
        Assert.Equal(69UL, fromTail[1].Source.Instigator);
    }

    [Fact]
    public void Returned_reports_preserve_source_fields_and_headshot_flag()
    {
        PlayerHitLog log = new();
        PlayerHitSource source = new(
            Instigator: 42,
            Arc: 7,
            ProjectileClass: "/Game/Test/BP_Bullet.BP_Bullet_C",
            AttackOrigin: new Vector3D(1, 2, 3),
            ImpactLocation: new Vector3D(4, 5, 6),
            ImpactNormal: new Vector3D(0, 0, 1),
            DamageTag: default);
        PlayerDamageOutcome outcome = new(
            DamageType: ArcDamageType.Blunt,
            RawDamage: 25,
            HealthDamage: 20,
            MitigatedByShield: 5,
            PreviousHealth: 100,
            CurrentHealth: 80,
            FloorClamped: false,
            PreviousShieldHealth: 40,
            CurrentShieldHealth: 35,
            DurabilityLost: 1);
        PlayerHitReport report = new(outcome, source, Headshot: true);

        log.Add(report);

        PlayerHitReport actual = Assert.Single(log.Since(0));
        Assert.Same(report, actual);
        Assert.True(actual.Headshot);
        Assert.Equal(7, actual.Source.Arc);
        Assert.Equal("/Game/Test/BP_Bullet.BP_Bullet_C", actual.Source.ProjectileClass);
        Assert.Equal(new Vector3D(1, 2, 3), actual.Source.AttackOrigin);
        Assert.Equal(new Vector3D(4, 5, 6), actual.Source.ImpactLocation);
        Assert.Equal(new Vector3D(0, 0, 1), actual.Source.ImpactNormal);
    }

    private static PlayerHitReport Hit(ulong instigator, bool headshot = false, int? arc = null) =>
        new(
            new PlayerDamageOutcome(
                ArcDamageType.Blunt,
                RawDamage: 10,
                HealthDamage: 10,
                MitigatedByShield: 0,
                PreviousHealth: 100,
                CurrentHealth: 90,
                FloorClamped: false,
                PreviousShieldHealth: 0,
                CurrentShieldHealth: 0,
                DurabilityLost: 0),
            new PlayerHitSource(
                instigator,
                arc,
                ProjectileClass: null,
                AttackOrigin: default,
                ImpactLocation: default,
                ImpactNormal: default,
                DamageTag: default),
            headshot);
}
