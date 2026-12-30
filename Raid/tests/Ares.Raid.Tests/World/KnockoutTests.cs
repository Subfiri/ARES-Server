using Ares.Common.Game.Inventory;
using Ares.Raid.World.Journeys;
using Ares.Raid.World.Players;
using Ares.Raid.World.Plugins;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class KnockoutTests
{
    [Fact]
    public void A_held_knockout_kills_the_downed_player_with_the_attacker_as_killer_and_the_body_can_be_looted()
    {
        (ScriptedPlayer victim, ScriptedPlayer attacker, double at) = Downed();
        Assert.NotEqual(victim.Player.Squad, attacker.Player.Squad);
        WorldState state = victim.Raid.State;
        DownedInteractions interactions = state.DownedInteractionsOf(victim.Player);
        Vector3D there = victim.Member.Motion!.Motion.Position;
        uint frame = attacker.Channels.InputFrame!.Value;

        attacker.Input(frame, frame + 1, interactions.Knockout, interactions.Knockout, there);
        frame++;
        victim.Sent.Clear();
        attacker.Sent.Clear();
        at = Hold(victim, attacker, ref frame, at, 2);
        PlayerKnockout knockout = Assert.IsType<PlayerKnockout>(victim.Member.Vitals.Knockout);
        Assert.Equal(43L, knockout.Attacker);

        // The downed player's own client and the attacker's see the knockout ongoing, the attacker's after the tag that holds the
        // downed player in place; the revive stays as it was.
        Assert.Contains(victim.Sent, bunch => Same(bunch, Bunches.Actor(ChannelLayout.Pawn, state.DownedInteractionContent(interactions.Knockout, false, CurrentInteractionState.Ongoing).Write)));
        Assert.Contains(attacker.Sent, bunch => BunchBits.EndsWith(bunch, Bunches.Actor(PawnChannel(victim), state.DownedInteractionContent(interactions.Knockout, false, CurrentInteractionState.Ongoing).Write)));
        Assert.True(victim.Member.Vitals.IsDbno);

        at = Hold(victim, attacker, ref frame, at, 40);
        PlayerDeath death = Assert.IsType<PlayerDeath>(victim.Member.Vitals.Death);
        Assert.Equal((PlayerDeathCause.Knockout, (long?)43), (death.Cause, death.Killer));
        Assert.True(death.At >= knockout.CompletesAt);
        Assert.Equal(RaidOutcomes.Lost, victim.Member.End?.Outcome);
        Assert.Equal((1, 0), (attacker.Channels.Knockouts, attacker.Channels.InterruptedKnockouts));
        Assert.Contains(attacker.Sent, bunch => Same(bunch, Bunches.Actor(ChannelLayout.Pawn, state.InteractorCall(attacker.Player,
            FunctionNames.ClientEndInteractionSuccessfullyImplementation, interactions.Knockout, DownedProtocol.InteractionClass).Write)));
        Assert.Contains(attacker.Sent, bunch => BunchBits.EndsWith(bunch, Bunches.Actor(PawnChannel(victim), state.DownedInteractionContent(interactions.Loot, true, CurrentInteractionState.Idle).Write)));

        // The attacker loots the body right after.
        attacker.Input(frame, frame + 3, interactions.Loot, interactions.Loot, there);
        attacker.Service(at += 0.1);
        attacker.Service(at + 0.1);
        Assert.NotNull(attacker.Member.Inventory.OpenLoot);
        Assert.Equal(1, attacker.Channels.BodyOpens);
    }

    [Fact]
    public void Letting_go_of_the_knockout_key_stops_the_knockout_and_keeps_the_victim_downed()
    {
        (ScriptedPlayer victim, ScriptedPlayer attacker, double at) = Downed();
        WorldState state = victim.Raid.State;
        ulong knockout = state.DownedInteractionsOf(victim.Player).Knockout;
        Vector3D there = victim.Member.Motion!.Motion.Position;
        uint frame = attacker.Channels.InputFrame!.Value;
        attacker.Input(frame, frame + 1, knockout, knockout, there);
        frame++;
        at = Hold(victim, attacker, ref frame, at, 2);
        Assert.NotNull(victim.Member.Vitals.Knockout);

        victim.Sent.Clear();
        attacker.Sent.Clear();
        // Release the interact key on the focused knockout interaction (request = 0).
        attacker.Input(frame, frame + 1, knockout, knockout, there, request: 0);
        frame++;
        Hold(victim, attacker, ref frame, at, 40);

        Assert.Null(victim.Member.Vitals.Knockout);
        Assert.True(victim.Member.Vitals.IsDbno);
        Assert.Equal((0, 1), (attacker.Channels.Knockouts, attacker.Channels.InterruptedKnockouts));
        Assert.Contains(victim.Sent, bunch => Same(bunch, Bunches.Actor(ChannelLayout.Pawn, state.DownedInteractionContent(knockout, false, CurrentInteractionState.Idle).Write)));
        Assert.Contains(attacker.Sent, bunch => BunchBits.EndsWith(bunch, Bunches.Actor(PawnChannel(victim), state.DownedInteractionContent(knockout, false, CurrentInteractionState.Idle).Write)));
    }

    [Fact]
    public void Letting_go_before_the_knockout_hold_starts_cancels_the_pending_press()
    {
        (ScriptedPlayer victim, ScriptedPlayer attacker, double at) = Downed();
        ulong knockout = victim.Raid.State.DownedInteractionsOf(victim.Player).Knockout;
        Vector3D there = victim.Member.Motion!.Motion.Position;
        uint frame = attacker.Channels.InputFrame!.Value;
        attacker.Input(frame, frame + 1, knockout, knockout, there);
        frame++;
        // Release before Service starts the hold.
        attacker.Input(frame, frame + 1, knockout, knockout, there, request: 0);
        frame++;
        Hold(victim, attacker, ref frame, at, 40);

        Assert.Null(victim.Member.Vitals.Knockout);
        Assert.True(victim.Member.Vitals.IsDbno);
        Assert.Equal((0, 0), (attacker.Channels.Knockouts, attacker.Channels.InterruptedKnockouts));
    }

    [Fact]
    public void Moving_away_stops_the_knockout_and_the_downed_player_stays_downed()
    {
        (ScriptedPlayer victim, ScriptedPlayer attacker, double at) = Downed();
        WorldState state = victim.Raid.State;
        ulong knockout = state.DownedInteractionsOf(victim.Player).Knockout;
        Vector3D there = victim.Member.Motion!.Motion.Position;
        uint frame = attacker.Channels.InputFrame!.Value;
        attacker.Input(frame, frame + 1, knockout, knockout, there);
        frame++;
        at = Hold(victim, attacker, ref frame, at, 2);
        Assert.NotNull(victim.Member.Vitals.Knockout);

        victim.Sent.Clear();
        attacker.Sent.Clear();
        attacker.Input(frame, frame + 1, position: there, forward: 100);
        frame++;
        Hold(victim, attacker, ref frame, at, 40);

        Assert.Null(victim.Member.Vitals.Knockout);
        Assert.True(victim.Member.Vitals.IsDbno);
        Assert.Equal((0, 1), (attacker.Channels.Knockouts, attacker.Channels.InterruptedKnockouts));
        Assert.Contains(victim.Sent, bunch => Same(bunch, Bunches.Actor(ChannelLayout.Pawn, state.DownedInteractionContent(knockout, false, CurrentInteractionState.Idle).Write)));
        Assert.Contains(attacker.Sent, bunch => BunchBits.EndsWith(bunch, Bunches.Actor(PawnChannel(victim), state.DownedInteractionContent(knockout, false, CurrentInteractionState.Idle).Write)));
    }

    [Fact]
    public void Damage_to_the_attacker_stops_the_knockout_and_their_interaction_ends_unsuccessfully()
    {
        (ScriptedPlayer victim, ScriptedPlayer attacker, double at) = Downed();
        WorldState state = victim.Raid.State;
        ulong knockout = state.DownedInteractionsOf(victim.Player).Knockout;
        Vector3D there = victim.Member.Motion!.Motion.Position;
        uint frame = attacker.Channels.InputFrame!.Value;
        attacker.Input(frame, frame + 1, knockout, knockout, there);
        frame++;
        at = Hold(victim, attacker, ref frame, at, 2);
        Assert.NotNull(victim.Member.Vitals.Knockout);

        attacker.Sent.Clear();
        Assert.Equal(AdminRefusal.None, attacker.Channels.Damage(10, ArcDamageType.Blunt, out _));
        Hold(victim, attacker, ref frame, at, 40);

        Assert.Null(victim.Member.Vitals.Knockout);
        Assert.True(victim.Member.Vitals.IsDbno);
        Assert.Equal((0, 1), (attacker.Channels.Knockouts, attacker.Channels.InterruptedKnockouts));
        Assert.Contains(attacker.Sent, bunch => Same(bunch, Bunches.Actor(ChannelLayout.Pawn, state.InteractorCall(attacker.Player,
            FunctionNames.ClientEndInteractionUnsuccessfullyImplementation, knockout, DownedProtocol.InteractionClass).Write)));
    }

    [Theory]
    [InlineData("downed")]
    [InlineData("stunned")]
    [InlineData("pushed")]
    public void An_attacker_who_goes_down_or_is_stunned_or_pushed_lets_go_of_the_downed_player(string what)
    {
        (ScriptedPlayer victim, ScriptedPlayer attacker, double at) = Downed();
        ulong knockout = victim.Raid.State.DownedInteractionsOf(victim.Player).Knockout;
        uint frame = attacker.Channels.InputFrame!.Value;
        attacker.Input(frame, frame + 1, knockout, knockout, victim.Member.Motion!.Motion.Position);
        frame++;
        at = Hold(victim, attacker, ref frame, at, 2);
        Assert.NotNull(victim.Member.Vitals.Knockout);

        attacker.Suffer(what);
        Hold(victim, attacker, ref frame, at, 2);

        Assert.Null(victim.Member.Vitals.Knockout);
        Assert.True(victim.Member.Vitals.IsDbno);
        Assert.Equal((0, 1), (attacker.Channels.Knockouts, attacker.Channels.InterruptedKnockouts));
    }

    [Fact]
    public void A_dropped_attacker_stops_the_knockout()
    {
        (ScriptedPlayer victim, ScriptedPlayer attacker, double at) = Downed();
        ulong knockout = victim.Raid.State.DownedInteractionsOf(victim.Player).Knockout;
        uint frame = attacker.Channels.InputFrame!.Value;
        attacker.Input(frame, frame + 1, knockout, knockout, victim.Member.Motion!.Motion.Position);
        frame++;
        Hold(victim, attacker, ref frame, at, 2);
        Assert.NotNull(victim.Member.Vitals.Knockout);

        attacker.Channels.Closed();

        Assert.Null(victim.Member.Vitals.Knockout);
        Assert.True(victim.Member.Vitals.IsDbno);
    }

    [Fact]
    public void A_server_error_that_drops_the_downed_player_stops_the_knockout_and_leaves_their_body()
    {
        (ScriptedPlayer victim, ScriptedPlayer attacker, double at) = Downed();
        ulong knockout = victim.Raid.State.DownedInteractionsOf(victim.Player).Knockout;
        Vector3D there = victim.Member.Motion!.Motion.Position;
        uint frame = attacker.Channels.InputFrame!.Value;
        attacker.Input(frame, frame + 1, knockout, knockout, there);
        frame++;
        at = Hold(victim, attacker, ref frame, at, 2);
        Assert.NotNull(victim.Member.Vitals.Knockout);

        victim.Channels.Closed(serverError: true);

        Assert.Null(victim.Member.Vitals.Knockout);
        PlayerDeath death = Assert.IsType<PlayerDeath>(victim.Member.Vitals.Death);
        Assert.Equal((PlayerDeathCause.Abandoned, (long?)null), (death.Cause, death.Killer));
        Assert.NotNull(victim.Member.Body);

        // The attacker's hold ends without a kill.
        attacker.Service(at + 0.1);
        Assert.Equal((0, 1), (attacker.Channels.Knockouts, attacker.Channels.InterruptedKnockouts));
    }

    [Fact]
    public void A_held_revive_by_a_squadmate_gets_the_downed_player_up_and_shows_it_ongoing()
    {
        (ScriptedPlayer leader, ScriptedPlayer mate, double at) = DownedSquadmate();
        WorldState state = leader.Raid.State;
        DownedInteractions interactions = state.DownedInteractionsOf(leader.Player);
        Vector3D there = leader.Member.Motion!.Motion.Position;
        uint frame = mate.Channels.InputFrame!.Value;

        mate.Input(frame, frame + 1, interactions.Revive, interactions.Revive, there);
        frame++;
        leader.Sent.Clear();
        mate.Sent.Clear();
        at = Hold(leader, mate, ref frame, at, 2);
        PlayerRevive revive = Assert.IsType<PlayerRevive>(leader.Member.Vitals.Reviving);
        Assert.Equal(43L, revive.Reviver);
        Assert.True(leader.Member.Vitals.IsDbno);

        // Both the downed player and the squadmate see the revive ongoing.
        Assert.Contains(leader.Sent, bunch => Same(bunch, Bunches.Actor(ChannelLayout.Pawn, state.DownedInteractionContent(interactions.Revive, false, CurrentInteractionState.Ongoing).Write)));
        Assert.Contains(mate.Sent, bunch => Same(bunch, Bunches.Actor(PawnChannel(leader), state.DownedInteractionContent(interactions.Revive, false, CurrentInteractionState.Ongoing).Write)));

        Hold(leader, mate, ref frame, at, (int)Math.Ceiling(revive.Duration / 0.2) + 2);
        Assert.Equal(PlayerStateStatus.Alive, leader.Member.Vitals.Status);
        Assert.Null(leader.Member.Vitals.Reviving);
        Assert.Equal(PlayerDowning.ReviveHealth(leader.Member.Vitals.MaxHealth), leader.Member.Vitals.Health);
        Assert.Equal((1, 0), (mate.Channels.Revives, mate.Channels.InterruptedRevives));
        Assert.Contains(mate.Sent, bunch => Same(bunch, Bunches.Actor(ChannelLayout.Pawn, state.InteractorCall(mate.Player,
            FunctionNames.ClientEndInteractionSuccessfullyImplementation, interactions.Revive, DownedProtocol.InteractionClass).Write)));

        // It is on both their journeys, without an item.
        JourneyRevive noted = Assert.Single(leader.Member.Journey.Revives);
        Assert.Equal((leader.Member.Id, mate.Member.Id, 0L), (noted.Revived, noted.Reviver, noted.ItemAssetId));
        Assert.Same(noted, Assert.Single(mate.Member.Journey.Revives));
    }

    /// <summary>The client offers the revive when the squads match, and holds it only when it knows for how long.</summary>
    [Fact]
    public void A_squadmate_s_client_learns_whose_character_it_sees_and_how_long_its_revive_takes()
    {
        ScriptedPlayer leader = new(party: [42, 43]);
        leader.Possess();
        ScriptedPlayer mate = new(leader, 43, reserved: true);
        mate.Possess();
        (_, double at) = leader.Settle(30, 101);
        (_, at) = mate.Settle(30, at);
        Run(leader, mate, at);

        WorldState state = leader.Raid.State;
        PropertyCodec codec = new(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole], state.Objects([leader.Player.PlayerState])));
        Dictionary<string, object?> shown = codec.Decode(new PropertyLayout(GameReplication.Catalog, PlayerClasses.Pawn.Class), state.ObservedPawnProperties(leader.Player));
        Assert.Equal((leader.Player.PlayerState, leader.Player.PlayerState), (shown[PropertyNames.PlayerState], shown[PropertyNames.LastRelevantPlayerState]));

        double seconds = Assert.NotNull(leader.Member.Vitals.ReviveSeconds);
        Assert.Contains(mate.Sent, bunch => Same(bunch, Bunches.Actor(PawnChannel(leader),
            state.DownedInteractionContent(state.DownedInteractionsOf(leader.Player).Revive, false, CurrentInteractionState.Disabled, seconds).Write)));
    }

    [Fact]
    public void A_squadmate_cannot_knock_out_and_a_non_squadmate_cannot_revive()
    {
        (ScriptedPlayer leader, ScriptedPlayer mate, double at) = DownedSquadmate();
        DownedInteractions squadInteractions = leader.Raid.State.DownedInteractionsOf(leader.Player);
        uint mateFrame = mate.Channels.InputFrame!.Value;
        mate.Input(mateFrame, mateFrame + 1, squadInteractions.Knockout, squadInteractions.Knockout, leader.Member.Motion!.Motion.Position);
        mateFrame++;
        Hold(leader, mate, ref mateFrame, at, 3);
        Assert.Null(leader.Member.Vitals.Knockout);
        Assert.Equal((0, 1), (mate.Channels.Knockouts, mate.Channels.RefusedDownedInteractions));

        (ScriptedPlayer victim, ScriptedPlayer attacker, double enemyAt) = Downed();
        DownedInteractions enemyInteractions = victim.Raid.State.DownedInteractionsOf(victim.Player);
        uint enemyFrame = attacker.Channels.InputFrame!.Value;
        attacker.Input(enemyFrame, enemyFrame + 1, enemyInteractions.Revive, enemyInteractions.Revive, victim.Member.Motion!.Motion.Position);
        enemyFrame++;
        Hold(victim, attacker, ref enemyFrame, enemyAt, 3);
        Assert.Null(victim.Member.Vitals.Reviving);
        Assert.True(victim.Member.Vitals.IsDbno);
        Assert.Equal((0, 1), (attacker.Channels.Revives, attacker.Channels.RefusedDownedInteractions));
        Assert.DoesNotContain(attacker.Channels.UnknownInteractionRequests, entry => entry.StartsWith($"0x{enemyInteractions.Revive:x} ", StringComparison.Ordinal));
    }

    [Fact]
    public void Moving_away_stops_the_revive_and_the_downed_player_stays_downed()
    {
        (ScriptedPlayer leader, ScriptedPlayer mate, double at) = DownedSquadmate();
        WorldState state = leader.Raid.State;
        ulong revive = state.DownedInteractionsOf(leader.Player).Revive;
        Vector3D there = leader.Member.Motion!.Motion.Position;
        uint frame = mate.Channels.InputFrame!.Value;
        mate.Input(frame, frame + 1, revive, revive, there);
        frame++;
        at = Hold(leader, mate, ref frame, at, 2);
        Assert.NotNull(leader.Member.Vitals.Reviving);

        leader.Sent.Clear();
        mate.Sent.Clear();
        mate.Input(frame, frame + 1, position: there, forward: 100);
        frame++;
        Hold(leader, mate, ref frame, at, 40);

        Assert.Null(leader.Member.Vitals.Reviving);
        Assert.True(leader.Member.Vitals.IsDbno);
        Assert.Equal((0, 1), (mate.Channels.Revives, mate.Channels.InterruptedRevives));
        Assert.Contains(leader.Sent, bunch => Same(bunch, Bunches.Actor(ChannelLayout.Pawn, state.DownedInteractionContent(revive, false, CurrentInteractionState.Idle).Write)));
        Assert.Contains(mate.Sent, bunch => Same(bunch, Bunches.Actor(PawnChannel(leader), state.DownedInteractionContent(revive, false, CurrentInteractionState.Idle).Write)));
    }

    [Fact]
    public void Damage_to_the_reviver_stops_the_revive_and_ends_it_unsuccessfully()
    {
        (ScriptedPlayer leader, ScriptedPlayer mate, double at) = DownedSquadmate();
        WorldState state = leader.Raid.State;
        ulong revive = state.DownedInteractionsOf(leader.Player).Revive;
        uint frame = mate.Channels.InputFrame!.Value;
        mate.Input(frame, frame + 1, revive, revive, leader.Member.Motion!.Motion.Position);
        frame++;
        at = Hold(leader, mate, ref frame, at, 2);
        Assert.NotNull(leader.Member.Vitals.Reviving);

        mate.Sent.Clear();
        Assert.Equal(AdminRefusal.None, mate.Channels.Damage(10, ArcDamageType.Blunt, out _));
        Hold(leader, mate, ref frame, at, 40);

        Assert.Null(leader.Member.Vitals.Reviving);
        Assert.True(leader.Member.Vitals.IsDbno);
        Assert.Equal((0, 1), (mate.Channels.Revives, mate.Channels.InterruptedRevives));
        Assert.Contains(mate.Sent, bunch => Same(bunch, Bunches.Actor(ChannelLayout.Pawn, state.InteractorCall(mate.Player,
            FunctionNames.ClientEndInteractionUnsuccessfullyImplementation, revive, DownedProtocol.InteractionClass).Write)));
    }

    [Fact]
    public void A_dropped_reviver_stops_the_revive()
    {
        (ScriptedPlayer leader, ScriptedPlayer mate, double at) = DownedSquadmate();
        ulong revive = leader.Raid.State.DownedInteractionsOf(leader.Player).Revive;
        uint frame = mate.Channels.InputFrame!.Value;
        mate.Input(frame, frame + 1, revive, revive, leader.Member.Motion!.Motion.Position);
        frame++;
        Hold(leader, mate, ref frame, at, 2);
        Assert.NotNull(leader.Member.Vitals.Reviving);

        mate.Channels.Closed();

        Assert.Null(leader.Member.Vitals.Reviving);
        Assert.True(leader.Member.Vitals.IsDbno);
    }

    private static (ScriptedPlayer Leader, ScriptedPlayer Mate, double At) DownedSquadmate()
    {
        ScriptedPlayer leader = new(party: [42, 43]);
        leader.Possess();
        ScriptedPlayer mate = new(leader, 43, reserved: true);
        mate.Possess();
        (_, double at) = leader.Settle(30, 101);
        (_, at) = mate.Settle(30, at);
        at = Run(leader, mate, at + SpawnInEffect.Seconds);
        Assert.Equal(leader.Player.Squad, mate.Player.Squad);
        Assert.True(leader.Member.Vitals.Down());
        return (leader, mate, Run(leader, mate, at));
    }

    [Fact]
    public void The_downed_node_names_the_attacker_while_the_character_is_knocked_out()
    {
        PendulumSlot downed = new(14, 0, 1, PawnDownedNodeState.DescriptorId, PendulumCodec.Default.DefaultValue(PawnDownedNodeState.DescriptorId));
        Dictionary<int, PendulumSlot> state = new() { [downed.Slot] = downed };
        IReadOnlyList<PendulumField> fields = PendulumRegistry.Descriptors[PawnDownedNodeState.DescriptorId].Fields;

        Assert.Same(state, KnockoutNodeValues.With(state, 0));
        byte[] value = KnockoutNodeValues.With(state, 0x1234)[downed.Slot].Value;
        Assert.Equal(PawnDownedNodeState.BeingKnockedOutFlag, PendulumCodec.Integer(fields[PawnDownedNodeState.FlagsField], value));
        Assert.Equal(0x1234UL, PendulumCodec.Integer(fields[PawnDownedNodeState.KnockoutAttackerField], value));
    }

    // Two settled players outside each other's squad, each seeing the other; the first is downed and both clients were shown it.
    internal static (ScriptedPlayer Victim, ScriptedPlayer Attacker, double At) Downed(RaidPlugins? plugins = null)
    {
        ScriptedPlayer victim = new(loadout: InventoryTests.StandardLoadout(), plugins: plugins);
        ScriptedPlayer attacker = new(victim, 43);
        victim.Possess();
        attacker.Possess();
        (_, double at) = victim.Settle(30, 101);
        (_, at) = attacker.Settle(30, at);
        at = Run(victim, attacker, at + SpawnInEffect.Seconds);
        Assert.True(victim.Member.Vitals.Down());
        return (victim, attacker, Run(victim, attacker, at));
    }

    private static double Run(ScriptedPlayer first, ScriptedPlayer second, double at)
    {
        for (int step = 0; step < 10; step++)
        {
            first.Service(at += 0.1);
            second.Service(at += 0.1);
        }

        return at;
    }

    // The attacker stays put for some steps of 0.2 s, both players served.
    internal static double Hold(ScriptedPlayer victim, ScriptedPlayer attacker, ref uint frame, double at, int steps)
    {
        Vector3D there = attacker.Channels.InputPosition ?? victim.Member.Motion!.Motion.Position;
        for (int step = 0; step < steps; step++)
        {
            attacker.Service(at += 0.1);
            victim.Service(at += 0.1);
            attacker.Input(frame, frame + 1, position: there);
            frame++;
        }

        return at;
    }

    // The channel of the first raid player's character on the other players' connections.
    private static int PawnChannel(ScriptedPlayer session) => session.Raid.Channels.ObservedState(0) + 1;

    private static bool Same(ChannelBunch bunch, ChannelBunch expected) =>
        !bunch.PackageExports && bunch.Channel == expected.Channel && bunch.PayloadBits == expected.PayloadBits
        && bunch.Payload.AsSpan(0, expected.Payload.Length).SequenceEqual(expected.Payload);
}
