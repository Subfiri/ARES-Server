using Ares.Common.Game.Players;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Physics;

namespace Ares.Raid.Tests.World;

/// <summary>Players an operator made invulnerable (<see cref="RaidPlayer.Invulnerable"/>).</summary>
public sealed class InvulnerableTests
{
    [Fact]
    public void A_hit_takes_neither_health_nor_shield_and_neither_pushes_nor_stuns()
    {
        ScriptedPlayer session = new(loadout: ShieldTests.WithShield());
        session.Possess();
        session.Settle(30, 100);
        RaidPlayer player = session.Member;
        Vector3D place = player.Spawn.Location;
        WorldArc queen = session.Raid.Arcs.Spawn(Arcs.Queen, place with { X = place.X + 2000 }, default)!;
        PlayerHit hit = new([new PlayerDamagePart(ArcDamageType.Blunt, 500), new PlayerDamagePart(ArcDamageType.ArmorBypass, 500)], Zone: null);
        Push push = new(ForceMagnitude.Medium, new Vector3D(0, 1, 0));
        ArcBlastLanding blast = new(queen, place, new ArcBlastPlayerHit(session.Player.AiTarget, 1, hit, new Vector3D(1, 0, 0)) { Push = push })
        {
            Effect = ElectrifiedEffects.GiantStun.EffectClass,
        };
        (double Health, ShieldVitals Shield, double? Durability) before = Vitals(player);

        player.Invulnerable = true;
        Assert.Null(session.Raid.ApplyArcBlast(blast));
        PlayerDamageOutcome outcome = session.Raid.ApplyArcBlast(blast with { Effect = "" })!;

        Assert.Equal((0.0, 0.0, 0.0), (outcome.RawDamage, outcome.HealthDealt, outcome.DurabilityLost));
        Assert.Equal(before, Vitals(player));
        Assert.Equal(PlayerStateStatus.Alive, player.Vitals.Status);
        Assert.Equal(Push.None, player.TakePush());
        Assert.False(double.IsFinite(player.Electrification.StunnedAt));
        Assert.Empty(session.Raid.PlayerDamage.Events);

        player.Invulnerable = false;
        session.Raid.ApplyArcBlast(blast with { Effect = "" });
        Assert.Equal((push, PlayerStateStatus.Dbno), (player.TakePush(), player.Vitals.Status));
    }

    [Fact]
    public void What_stuns_gasses_holds_or_pushes_a_player_ends_and_nothing_does_so_again_until_it_ends()
    {
        ScriptedPlayer session = new();
        RaidPlayer player = session.Member;
        Push push = new(ForceMagnitude.Medium, new Vector3D(0, 1, 0));
        Assert.Equal((true, true, true, push), Affect(player, 10, push));
        player.Shove(push);

        player.Invulnerable = true;
        Assert.Equal((ElectrifiedPhase.None, null, GrabbedPhase.None, Push.None),
            (player.Electrification.PhaseAt(10), player.Gas.SinceAt(10), player.Grabs.PhaseAt(10), player.TakePush()));
        Assert.Equal((false, false, false, Push.None), Affect(player, 11, push));

        player.Invulnerable = false;
        Assert.Equal((true, true, true, push), Affect(player, 12, push));
    }

    [Fact]
    public void A_downed_player_does_not_bleed_out_and_cannot_be_knocked_out_until_it_ends()
    {
        (ScriptedPlayer victim, ScriptedPlayer attacker, double at) = KnockoutTests.Downed();
        PlayerVitals vitals = victim.Member.Vitals;
        ulong knockout = victim.Raid.State.DownedInteractionsOf(victim.Player).Knockout;
        Vector3D there = victim.Member.Motion!.Motion.Position;
        uint frame = attacker.Channels.InputFrame!.Value;
        attacker.Input(frame, frame + 1, knockout, knockout, there);
        frame++;
        at = KnockoutTests.Hold(victim, attacker, ref frame, at, 2);
        Assert.NotNull(vitals.Knockout);

        // Whoever knocks them out already lets go.
        victim.Member.Invulnerable = true;
        double left = vitals.DbnoHealth;
        at = KnockoutTests.Hold(victim, attacker, ref frame, at, 40);
        Assert.Equal((0, 1), (attacker.Channels.Knockouts, attacker.Channels.InterruptedKnockouts));

        attacker.Input(frame, frame + 1, knockout, knockout, there);
        frame++;
        at = KnockoutTests.Hold(victim, attacker, ref frame, at, 3);
        Assert.Null(vitals.Knockout);
        Assert.Equal((PlayerStateStatus.Dbno, left), (vitals.Status, vitals.DbnoHealth));

        // The seat of an extraction capsule's pod holds the bleed on its own.
        victim.Member.Vitals.HoldBleed(BleedHolds.Seat, true);
        victim.Member.Invulnerable = false;
        at = KnockoutTests.Hold(victim, attacker, ref frame, at, 20);
        Assert.Equal(left, vitals.DbnoHealth);
        victim.Member.Vitals.HoldBleed(BleedHolds.Seat, false);
        KnockoutTests.Hold(victim, attacker, ref frame, at, 20);
        Assert.True(vitals.DbnoHealth < left);
    }

    // Shocks, gasses, grabs and pushes a player, and says what of it took effect.
    private static (bool Stunned, bool Gassed, bool Held, Push Pushed) Affect(RaidPlayer player, double now, Push push)
    {
        bool stunned = player.Electrification.Electrify(now);
        player.Gas.Breathe(now);
        bool held = player.Grabs.Grab(1, now);
        player.Shove(push);
        return (stunned, player.Gas.SinceAt(now) is not null, held, player.TakePush());
    }

    private static (double Health, ShieldVitals Shield, double? Durability) Vitals(RaidPlayer player) =>
        (player.Vitals.Health, player.Vitals.Shield, player.Vitals.ShieldItem?.Durability);
}
