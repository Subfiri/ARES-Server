using Ares.Common.Game.Players;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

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

    /// <summary>A client works out the wind itself while its frames name the map condition, so the simulation follows once the client has the frame.</summary>
    [Theory]
    [InlineData("WindStorm", PawnBlackboard.WindStormMapCondition)]
    [InlineData("Frigate", PawnBlackboard.FrigateMapCondition)]
    public void No_wind_moves_a_player_until_it_ends(string condition, ulong told)
    {
        ScriptedPlayer session = new(gameData: RealMaps.Game(GameNames.Maps.Dam), condition: Round(condition));
        session.Possess(after: 600);
        session.Sent.Clear();
        (uint frame, double at) = (30, 700.0);
        Dictionary<int, PendulumSlot> state = session.SpawnState;
        Run(20);
        int frames = session.Channels.BlackboardFrames;
        Assert.Equal((told, true), (MapCondition(), Blows()));

        session.Member.Invulnerable = true;
        session.HoldAcknowledgements = true;
        Run(3);
        Assert.Equal((frames + 1, 0UL, true), (session.Channels.BlackboardFrames, MapCondition(), Blows()));
        session.HoldAcknowledgements = false;
        Run(5);
        Assert.Equal((frames + 1, 0UL, false), (session.Channels.BlackboardFrames, MapCondition(), Blows()));

        session.Member.Invulnerable = false;
        Run(5);
        Assert.Equal((frames + 2, told, true), (session.Channels.BlackboardFrames, MapCondition(), Blows()));
        return;

        static RoundConfiguration Round(string name)
        {
            RoundConfiguration round = TestGameData.Data.MapConditions[name];
            return round.Frigate is { } frigate ? round with { Frigate = frigate with { Winds = [] } } : round;
        }

        void Run(int steps)
        {
            for (int step = 0; step < steps; step++)
            {
                int before = session.Channels.BlackboardFrames;
                session.Sent.Clear();
                session.Input(frame, frame + 3, position: session.Member.Spawn.Location);
                session.Service(at);
                state = session.Channels.BlackboardFrames > before ? session.PawnFrame(state) : state;
                (frame, at) = (frame + 3, at + 0.1);
            }
        }

        // What the newest frame tells the client.
        ulong MapCondition()
        {
            PendulumSlot shown = state[PawnBlackboard.ActionStateSlot];
            return PendulumCodec.Integer(PendulumRegistry.Descriptors[shown.DescriptorId!.Value].Fields[PawnBlackboard.ActionMapConditionField], shown.Value);
        }

        // Whether the simulation has the character in a wind, however weak it is.
        bool Blows() => session.Member.Motion!.Motion.Character is { Wind: not null } or { ShipWind: not null };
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
