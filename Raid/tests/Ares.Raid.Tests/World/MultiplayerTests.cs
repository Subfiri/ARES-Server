using Ares.Common.Game.Inventory;
using Ares.Raid.Tests.World.Movement;
using Ares.Raid.Transport;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;
using static Ares.Raid.Tests.World.ShownInteractNode;
using static Ares.Raid.Tests.World.ShownInteractor;

namespace Ares.Raid.Tests.World;

public sealed class MultiplayerTests
{
    [Fact]
    public void Two_parties_share_one_raid_with_their_own_actors_inventory_and_start()
    {
        ScriptedPlayer first = new(loadout: InventoryTests.StandardLoadout());
        ScriptedPlayer second = new(first, 43);
        first.Possess();
        second.Possess();

        Assert.Same(first.Raid, second.Raid);
        Assert.Equal([42L, 43L], first.Raid.Players.Select(player => player.Id));
        Assert.Equal((DeliveryPhase.Possessed, DeliveryPhase.Possessed), (first.Channels.Phase, second.Channels.Phase));
        Assert.True(first.Player.PossessionAcknowledged && second.Player.PossessionAcknowledged);
        Assert.Empty(new[] { first.Player.Controller, first.Player.PlayerState, first.Player.Pawn, first.Player.Squad }
            .Intersect([second.Player.Controller, second.Player.PlayerState, second.Player.Pawn, second.Player.Squad]));
        Assert.NotEqual(first.Raid.State.Actor(first.Player.Squad).Properties[PropertyNames.SquadId],
            second.Raid.State.Actor(second.Player.Squad).Properties[PropertyNames.SquadId]);
        Assert.NotSame(first.Member.Inventory, second.Member.Inventory);
        Assert.NotEqual(first.Member.Inventory.Containers.Sum(container => container.Items.Count(item => item is not null)),
            second.Member.Inventory.Containers.Sum(container => container.Items.Count(item => item is not null)));
        Assert.NotEqual(first.Member.Spawn.Start, second.Member.Spawn.Start);
        Assert.Equal((0, 0), (first.Member.Spawn.Slot, second.Member.Spawn.Slot));
    }

    [Fact]
    public void A_surrendering_player_leaves_while_the_raid_goes_on_until_the_last_one_leaves()
    {
        ScriptedPlayer first = new();
        ScriptedPlayer second = new(first, 43);
        first.Possess();
        second.Possess();
        RaidWorld raid = first.Raid;

        Surrender(first);
        Assert.True(first.Member.Left);
        Assert.True(first.Worlds.HasLeft(raid.MatchId, 42));
        Assert.False(first.Worlds.HasLeft(raid.MatchId, 43));
        Assert.False(raid.Ended);
        Assert.True(first.Worlds.AcceptingPlayers(raid.MatchId));
        Assert.Null(first.Worlds.WelcomeFor(first.Principal));
        Assert.Equal(raid.Welcome, first.Worlds.WelcomeFor(second.Principal));
        Assert.Throws<WorldPreparationException>(() => first.Worlds.Join(raid.MatchId, [42]));

        Surrender(second);
        Assert.True(raid.Ended);
        Assert.False(first.Worlds.AcceptingPlayers(raid.MatchId));
        Assert.Throws<WorldPreparationException>(() => first.Worlds.Join(raid.MatchId, [44]));
    }

    [Fact]
    public void An_expired_reservation_takes_its_player_out_of_the_raid()
    {
        ScriptedPlayer first = new();
        ScriptedPlayer second = new(first, 43);
        string match = first.Raid.MatchId;
        first.Worlds.Leave("another-match", [43]);
        Assert.False(second.Member.Left);

        first.Worlds.Leave(match, [43, 99]);
        Assert.True(second.Member.Left);
        Assert.Null(first.Worlds.WelcomeFor(second.Principal));
        Assert.Throws<InvalidPacketException>(() => first.Worlds.StartPlayer(second.Principal, new PlayerLogin(7, 0, new UniqueNetId(5, "43", "", false, false)), second.Io));
        Assert.False(first.Raid.Ended);
    }

    [Fact]
    public void Each_party_gets_its_own_start_and_the_raid_refuses_parties_it_cannot_place()
    {
        RaidWorlds worlds = new(TestGameData.Raid, () => 0, null, () => 7);
        worlds.Prepare("a", [1, 2]);
        RaidWorld raid = worlds.Current!;
        IReadOnlyList<PlayerStart> starts = Spawns.Eligible(TestGameData.Dam, TestGameData.Dam.Rounds[raid.Seed % TestGameData.Dam.Rounds.Length], raid.ActiveDataLayers);
        Assert.Equal(starts[raid.Seed % starts.Count].Actor, raid.Players[0].Spawn.Start);
        Assert.Equal([0, 1], raid.Players.Select(player => player.Spawn.Slot));
        Assert.Single(raid.Players.Select(player => player.Spawn.Start).Distinct());
        Assert.Throws<WorldPreparationException>(() => worlds.Join("b", [3]));
        Assert.Throws<WorldPreparationException>(() => worlds.Join("a", [1]));
        PlayerStart next = starts[(raid.Seed + 1) % starts.Count];
        Assert.Throws<WorldPreparationException>(() => worlds.Join("a", [.. Enumerable.Range(10, next.SpawnPoints.Count + 1).Select(id => (long)id)]));
        for (long player = 3; player < starts.Count + 2; player++)
        {
            worlds.Join("a", [player]);
        }

        Assert.Throws<WorldPreparationException>(() => worlds.Join("a", [starts.Count + 2]));
        Assert.Equal(starts.Count, raid.Players.Select(player => player.Spawn.Start).Distinct().Count());
        Assert.All(raid.Players.Skip(2), player => Assert.Equal(0, player.Spawn.Slot));
    }

    [Fact]
    public void A_vanished_players_character_leaves_the_others_and_comes_back_when_they_show_again()
    {
        ScriptedPlayer first = new();
        ScriptedPlayer second = new(first, 43, WeaponTests.WithWeapons() with { UserId = 43 });
        first.Possess();
        second.Possess();
        (_, double at) = first.Settle(30, 101);
        (uint frame, at) = second.Settle(30, at);
        second.Input(frame, frame + 3, position: second.Member.Spawn.Location with { X = second.Member.Spawn.Location.X + 50 });
        at += 20;
        for (int step = 0; step < 5; step++)
        {
            first.Service(at += 0.1);
        }

        ChannelBunch state = Assert.Single(first.Sent, bunch => OpenedActor(bunch) == second.Player.PlayerState);
        ChannelBunch pawn = Assert.Single(first.Sent, bunch => OpenedActor(bunch) == second.Player.Pawn);

        // Vanishing closes only the character, as gone out of relevance; no frames follow while they move.
        Assert.Equal(AdminRefusal.None, second.Channels.Vanish(true, out _));
        first.Sent.Clear();
        first.Service(at += 0.1);
        Assert.Equal([(pawn.Channel, Bunches.Relevancy)],
            first.Sent.Where(bunch => bunch.CloseReason is not null).Select(bunch => (bunch.Channel, bunch.CloseReason!.Value)));
        second.Input(frame + 3, frame + 6, position: second.Member.Spawn.Location with { X = second.Member.Spawn.Location.X + 80 });
        first.Sent.Clear();
        for (int step = 0; step < 5; step++)
        {
            first.Service(at += 0.1);
        }

        Assert.DoesNotContain(first.Sent, bunch => bunch.Channel == pawn.Channel || bunch.Channel == state.Channel);

        // Shown again, the character opens again on its channel, at its latest movement.
        Assert.Equal(AdminRefusal.None, second.Channels.Vanish(false, out _));
        for (int step = 0; step < 5; step++)
        {
            first.Service(at += 0.1);
        }

        Assert.Equal(pawn.Channel, Assert.Single(first.Sent, bunch => OpenedActor(bunch) == second.Player.Pawn).Channel);
        Assert.DoesNotContain(first.Sent, bunch => OpenedActor(bunch) == second.Player.PlayerState);
    }

    /// <summary>A new client counts its frames from anywhere, also below the last one's: the others see its character move all the same.</summary>
    [Theory]
    [InlineData(30U)]
    [InlineData(900U)]
    public void A_player_who_connects_again_moves_for_the_others_from_their_new_clients_first_frames(uint from)
    {
        ScriptedPlayer first = new();
        ScriptedPlayer second = new(first, 43, WeaponTests.WithWeapons() with { UserId = 43 });
        first.Possess();
        second.Possess();
        (_, double at) = first.Settle(30, 101);
        (uint frame, at) = second.Settle(30, at);
        Vector3D spawn = second.Member.Spawn.Location;
        for (; frame < 600; frame += 3)
        {
            second.Input(frame, frame + 3, position: spawn with { X = spawn.X + 50 });
        }

        at += 20;
        for (int step = 0; step < 5; step++)
        {
            first.Service(at += 0.1);
        }

        int channel = Assert.Single(first.Sent, bunch => OpenedActor(bunch) == second.Player.Pawn).Channel;
        second.Channels.Closed();
        first.Sent.Clear();
        ScriptedPlayer again = new(second, 43, reserved: true);
        // Until the new client moves the character, it stays where it was. A client reports it in steps of 0.76 cm.
        Assert.Equal(spawn.X + 50, again.Member.Motion!.Motion.Position.X, 0.4);
        again.Possess(from);
        (frame, at) = again.Settle(from, at);
        first.Service(at += 0.1);

        Vector3D moved = spawn with { X = spawn.X + 80 };
        again.Input(frame, frame + 3, position: moved);
        again.Input(frame + 3, frame + 6, position: moved);
        Assert.Equal(frame + 5, again.Member.Motion!.Tick);
        Assert.Equal(moved.X, again.Member.Motion.Motion.Position.X, 0.4);

        // The last client's frame numbers are of no use any more, so the others get the character anew.
        for (int step = 0; step < 5; step++)
        {
            first.Service(at += 0.1);
        }

        Assert.Equal(Bunches.Relevancy, Assert.Single(first.Sent, bunch => bunch.Channel == channel && bunch.CloseReason is not null).CloseReason);
        Assert.Equal(channel, Assert.Single(first.Sent, bunch => OpenedActor(bunch) == again.Player.Pawn).Channel);
        first.Sent.Clear();
        again.Input(frame + 6, frame + 9, position: moved);
        first.Service(at + 0.1);
        Assert.Contains(first.Sent, bunch => bunch.Channel == channel && bunch.CloseReason is null);
    }

    [Fact]
    public void Each_player_sees_the_other_as_a_simulated_character_that_moves_holds_its_gun_and_stays_as_a_body_when_they_leave()
    {
        ScriptedPlayer first = new();
        ScriptedPlayer second = new(first, 43, WeaponTests.WithWeapons() with { UserId = 43 });
        first.Possess();
        second.Possess();
        (_, double at) = first.Settle(30, 101);
        (uint frame, at) = second.Settle(30, at);

        // The other player's character waits for its movement.
        first.Sent.Clear();
        first.Service(at);
        Assert.DoesNotContain(first.Sent, bunch => OpenedActor(bunch) == second.Player.Pawn);

        Vector3D moved = second.Member.Spawn.Location with { X = second.Member.Spawn.Location.X + 50 };
        second.Input(frame, frame + 3, position: moved);
        double publishedAt = first.Raid.WorldSeconds(first.Raid.Clock()) * PawnBlackboard.TimePerSecond;
        at += 20;
        for (int step = 0; step < 5; step++)
        {
            first.Service(at += 0.1);
        }

        ChannelBunch state = Assert.Single(first.Sent, bunch => OpenedActor(bunch) == second.Player.PlayerState);
        ChannelBunch pawn = Assert.Single(first.Sent, bunch => OpenedActor(bunch) == second.Player.Pawn);
        Assert.Equal(state.Channel + 1, pawn.Channel);
        Assert.DoesNotContain(first.Sent, bunch => OpenedActor(bunch) == first.Player.Pawn);
        PlayerMotion shown = second.Member.Motion!;
        IReadOnlyDictionary<int, PendulumSlot> openState = PawnBlackboardFrames.State(TestGameData.Data, shown.Tick, shown.Motion, 0, weapons: shown.Weapons, timeOffset: shown.TimeOffset);
        ActorContentBlock expected = WorldState.Merge(first.Raid.State.ObservedPawnProperties(second.Player, WorldState.CompressedPitch(shown.Pitch)),
            first.Raid.State.BlackboardFrame(0, shown.Tick, openState, new Dictionary<int, PendulumSlot>(), PendulumCodec.Others));
        Assert.Equal(expected, Assert.Single(PawnContent(pawn)), new ContentComparer());
        Assert.True(Distance(moved, shown.Motion.Position) < 1);
        // The frame is on the raid's clock: its simulation time plus its time offset is the world time (the time on
        // the raid's packets) the movement was published at, to within one step of the offset.
        Assert.InRange(((long)shown.Tick * PawnBlackboard.TimePerTick) + shown.TimeOffset - publishedAt, -PawnBlackboard.TimeOffsetStep, PawnBlackboard.TimeOffsetStep);
        Assert.Equal(0, shown.TimeOffset % PawnBlackboard.TimePerTick);
        Assert.Contains(first.Sent, bunch => bunch.Channel == state.Channel && bunch is { Opened: false, PayloadBits: > 0 });
        Dictionary<int, PendulumSlot> opened = new(openState);

        // The loot containers around the start reach the first client first, so its packets then carry only characters.
        while (first.Channels.LootWaiting > 0 || first.Channels.LootChannelsInUse > 0)
        {
            first.Service(at += 0.1);
        }

        // The next movement arrives as a frame on the character's channel.
        Vector3D further = moved with { Y = moved.Y + 30 };
        second.Input(frame + 3, frame + 6, position: further);
        first.Sent.Clear();
        first.Service(at += 0.1);
        Dictionary<int, PendulumSlot> next = first.PawnFrame(opened, pawn.Channel, PendulumCodec.Others);
        PlayerMotion latest = second.Member.Motion!;
        Assert.Equal((shown.Tick, latest.Tick), first.LastFrameNumbers);
        Assert.All(first.Sent.Where(bunch => bunch.Channel == pawn.Channel), bunch => Assert.Null(bunch.Sequence));
        Assert.True(Distance(further, latest.Motion.Position) < 1);
        Assert.Equal(PawnBlackboardFrames.State(TestGameData.Data, latest.Tick, latest.Motion, 0)[PawnBlackboard.MovementStateSlot].Value,
            next[PawnBlackboard.MovementStateSlot].Value);

        // A lost frame is not resent; the next one is coded against the last frame the client confirmed.
        second.Input(frame + 6, frame + 9, position: further with { X = further.X + 30 });
        first.Sent.Clear();
        first.LoseNextPacket = true;
        first.Service(at += 0.1);
        uint lostTick = second.Member.Motion!.Tick;
        second.Input(frame + 9, frame + 12, position: further with { X = further.X + 60 });
        first.Sent.Clear();
        first.Service(at += 0.1);
        first.PawnFrame(next, pawn.Channel, PendulumCodec.Others);
        Assert.Equal((latest.Tick, second.Member.Motion!.Tick), first.LastFrameNumbers);
        Assert.True(lostTick > latest.Tick && second.Member.Motion!.Tick > lostTick);

        // The gun in the second player's hands shows by item type, without an item link the first client lacks.
        PendulumField[] weaponFields = [.. PendulumRegistry.Descriptors[WeaponProtocol.WeaponDescriptor].Fields];
        byte[] gun = next[WeaponProtocol.FirstWeaponSlot].Value;
        PendulumVariable equipped = latest.Weapons.Single(variable => variable.Slot == WeaponProtocol.FirstWeaponSlot);
        ulong asset = equipped.Values.OfType<PendulumIntegerValue>().Single(value => value.Field == WeaponProtocol.WeaponAssetField).Value;
        Assert.NotEqual(0UL, asset);
        Assert.Equal(asset, PendulumCodec.Integer(weaponFields[WeaponProtocol.WeaponAssetField], gun));
        Assert.Equal(0UL, PendulumCodec.Integer(weaponFields[WeaponProtocol.WeaponItemInstanceField], gun));

        // Once the confirmed frame is a client history behind, the client may have overwritten it: a reset follows.
        uint confirmedTick = second.Member.Motion!.Tick;
        uint input = frame + 12;
        while (second.Member.Motion!.Tick - confirmedTick < PendulumFrames.History)
        {
            second.Input(input, input + 3, position: further with { X = further.X + 60 + input - frame });
            input += 3;
            first.LoseNextPacket = true;
            first.Service(at += 0.1);
        }

        second.Input(input, input + 3, position: further with { X = further.X + 60 + input - frame });
        first.Sent.Clear();
        first.HoldAcknowledgements = true;
        first.Service(at += 0.1);
        Dictionary<int, PendulumSlot> reset = first.PawnFrame(new Dictionary<int, PendulumSlot>(), pawn.Channel, PendulumCodec.Others);
        uint resetTick = second.Member.Motion!.Tick;
        Assert.Equal((0U, resetTick), first.LastFrameNumbers);
        Assert.Equal(PawnBlackboardFrames.State(TestGameData.Data, second.Member.Motion!.Tick, second.Member.Motion!.Motion, 0)[PawnBlackboard.MovementStateSlot].Value,
            reset[PawnBlackboard.MovementStateSlot].Value);

        // A second reset could clear this one from the client history before its acknowledgement reaches us.
        second.Input(input + 3, input + 6, position: further with { X = further.X + 63 + input - frame });
        first.Sent.Clear();
        first.Service(at += 0.1);
        Assert.DoesNotContain(first.Sent, bunch => bunch.Channel == pawn.Channel);

        first.HoldAcknowledgements = false;
        first.AcknowledgeSent();
        first.Service(at += 0.1);
        first.PawnFrame(reset, pawn.Channel, PendulumCodec.Others);
        Assert.Equal((resetTick, second.Member.Motion!.Tick), first.LastFrameNumbers);

        // The second player sees the first one too (map actors reach it while it joins).
        for (int step = 0; step < 5; step++)
        {
            second.Service(at += 0.1);
        }

        Assert.Contains(second.Sent, bunch => OpenedActor(bunch) == first.Player.Pawn);

        // Leaving without extracting kills the character where it stands: it stays with the others as the player's body.
        Surrender(second);
        first.Raid.Tick(at += 0.1);
        Assert.True(second.Member.Vitals.IsDead);
        first.Sent.Clear();
        first.Service(at += 0.1);
        first.Service(at + 1);
        Assert.DoesNotContain(first.Sent, bunch => bunch.CloseReason is not null && (bunch.Channel == pawn.Channel || bunch.Channel == state.Channel));
    }

    [Fact]
    public void Other_players_see_a_snap_hook_throw_and_pull_as_it_happens_while_the_throwers_own_frames_are_held()
    {
        // A floor just under each player's start and a wall ahead of the second (the default aim looks along +X at the feet).
        PlayerLoadout hooked = GadgetTests.AddSnapHook(WeaponTests.WithWeapons() with { UserId = 43 }, 0);
        ScriptedPlayer probe = new();
        Vector3D own = probe.Member.Spawn.Location;
        Vector3D start = new ScriptedPlayer(probe, 43, hooked).Member.Spawn.Location;
        ScriptedPlayer first = new(collision: ScriptedClient.Map(
            (own with { Z = own.Z - 11 }, new System.Numerics.Vector3(3000, 3000, 10)),
            (start with { Z = start.Z - 11 }, new System.Numerics.Vector3(3000, 3000, 10)),
            (start with { X = start.X + 600 }, new System.Numerics.Vector3(50, 2000, 2000))));
        ScriptedPlayer second = new(first, 43, hooked);
        first.Possess();
        second.Possess();
        (_, double at) = first.Settle(30, 101, first.Member.Spawn.Location);
        (uint frame, at) = second.Settle(30, at, start);
        Assert.Equal(start, second.Member.Spawn.Location);
        at += 20;
        for (int step = 0; step < 5; step++)
        {
            second.Input(frame, frame + 1, position: start);
            frame++;
            first.Service(at += 0.1);
        }

        while (first.Channels.LootWaiting > 0 || first.Channels.LootChannelsInUse > 0)
        {
            first.Service(at += 0.1);
        }

        ChannelBunch pawn = Assert.Single(first.Sent, bunch => OpenedActor(bunch) == second.Player.Pawn);
        first.Sent.Clear();
        second.Input(frame, frame + 1, position: start);
        frame++;
        first.Service(at += 0.1);
        PlayerMotion opened = second.Member.Motion!;
        Dictionary<int, PendulumSlot> seen = new(PawnBlackboardFrames.State(TestGameData.Data, opened.Tick, opened.Motion, 0, weapons: opened.Weapons, timeOffset: opened.TimeOffset));
        seen = first.PawnFrame(seen, pawn.Channel, PendulumCodec.Others);

        // Draw the hook, throw it at the wall, ride the pull towards the wall, then let the client allow the next use.
        const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
        const ulong Throw = Allowed | (1UL << WeaponProtocol.FireDownBit) | (1UL << WeaponProtocol.FirePressedBit);
        RaidInventory inventory = second.Member.Inventory;
        second.Equip(frame + 1, second.Player.HeldItems[inventory.Containers[inventory.Belt].Items[0]!.Id], 1);
        uint thrown = frame + 60;
        uint? released = null;
        Vector3D position = start;
        Dictionary<uint, Vector3D> reports = [];
        List<(uint Tick, Dictionary<int, PendulumSlot> State, PlayerMotion Motion)> shown = [];
        for (int step = 0; step < 240 && (released is null || frame < released + 10); step++)
        {
            CharacterState? thrower = second.Member.Motion?.Motion.Character;
            if (thrower?.SnapHook.Pull is not null)
            {
                position = position with { X = position.X + 15 };
            }

            if (released is null && frame > thrown && thrower is { SnapHook: { Busy: false, Target: not null } })
            {
                released = frame + 15;
            }

            ulong flags = frame + 1 == thrown ? Throw : frame + 1 < thrown || frame + 1 >= released ? Allowed : 0;
            second.Input(frame, frame + 1, position: position, weaponFlags: flags);
            frame++;
            reports[frame] = position;
            second.Service(at += 0.06);
            first.Sent.Clear();
            first.Service(at);
            if (!first.Sent.Any(bunch => bunch.Channel == pawn.Channel && (bunch.Payload[0] & 3) == 2))
            {
                continue;
            }

            seen = first.PawnFrame(seen, pawn.Channel, PendulumCodec.Others);
            shown.Add((first.LastFrameNumbers.Latest, seen, second.Member.Motion!));
        }

        // The thrower's own frames were held from the throw until the client allowed the next use.
        Assert.Equal(1, second.Channels.QuickItemHolds);
        Assert.Equal((thrown, released!.Value - 1), second.Channels.LastQuickItemHold);

        // The watching client got a frame for every tick, through the throw and the pull, at the thrower's position.
        Assert.All(shown.Zip(shown.Skip(1)), pair => Assert.Equal(pair.First.Tick + 1, pair.Second.Tick));
        Assert.Contains(shown, entry => entry.Tick < thrown);
        Assert.Contains(shown, entry => entry.Tick > released);
        IReadOnlyList<PendulumField> item = PendulumRegistry.Descriptors[QuickItemProtocol.ItemNodeDescriptor].Fields;
        IReadOnlyList<PendulumField> target = PendulumRegistry.Descriptors[QuickItemProtocol.MoveTargetDescriptor].Fields;
        IReadOnlyList<PendulumField> node = PendulumRegistry.Descriptors[QuickItemProtocol.PullNodeDescriptor].Fields;
        IReadOnlyList<PendulumField> graph = PendulumRegistry.Descriptors[PawnBlackboard.InitialState.Single(variable => variable.Slot == PawnBlackboard.GraphStateSlot).DescriptorId].Fields;
        IReadOnlyList<PendulumField> movement = PendulumRegistry.Descriptors[PawnBlackboard.InitialState.Single(variable => variable.Slot == PawnBlackboard.MovementStateSlot).DescriptorId].Fields;
        int pulled = 0;
        foreach ((uint tick, Dictionary<int, PendulumSlot> state, PlayerMotion motion) in shown)
        {
            Assert.True(Distance(motion.Motion.Position, ToWorld(state[PawnBlackboard.MovementStateSlot].Value)) < 0.2);
            SnapHookUse use = motion.Motion.Character!.Value.SnapHook;
            // Before the draw no item node is laid out.
            ulong bits = state.Values.SingleOrDefault(slot => slot.DescriptorId == QuickItemProtocol.ItemNodeDescriptor) is { } hook
                ? PendulumCodec.Integer(item[QuickItemProtocol.HookStateField], hook.Value)
                : 0;
            Assert.Equal(use.Hook.Thrown, (bits & (1UL << QuickItemProtocol.HookOutBit)) != 0);
            Assert.Equal(use.Hook is { Thrown: true, Attached: true }, (bits & (1UL << QuickItemProtocol.HookAttachedBit)) != 0);
            PendulumSlot? moveTarget = state.Values.SingleOrDefault(slot => slot.DescriptorId == QuickItemProtocol.MoveTargetDescriptor);
            Assert.Equal(use.Target is not null, moveTarget is not null);
            PendulumSlot? pull = state.Values.SingleOrDefault(slot => slot.DescriptorId == QuickItemProtocol.PullNodeDescriptor);
            Assert.Equal(use.Pull is not null, pull is not null);
            bool pulling = (PendulumCodec.Integer(graph[PawnBlackboard.GraphTagsField], state[PawnBlackboard.GraphStateSlot].Value) & TestGameData.Flags.SnapHookPulling)
                == TestGameData.Flags.SnapHookPulling;
            Assert.Equal(use.Pull is not null, pulling);
            if (moveTarget is not null)
            {
                Assert.Equal(use.Target!.Value.IsActive, PendulumCodec.Integer(target[QuickItemProtocol.MoveTargetCreatedField], moveTarget.Value) != PawnSlideState.TimeBias - 1);
            }

            if (pull is null)
            {
                continue;
            }

            // Pulled: the client's reported position, the pull node pointing at the move target.
            pulled++;
            Assert.Equal((ulong)moveTarget!.Slot, PendulumCodec.Integer(node[QuickItemProtocol.PullNodeMoveTargetField], pull.Value));
            // The body follows the reported positions as the client's input quantizes them (a grid of about 0.76 per axis
            // over the input's position range); it stands on the floor.
            Assert.True(Math.Min(Distance(motion.Motion.Position, Snapped(reports[tick])), Distance(motion.Motion.Position, Snapped(reports[tick + 1]))) < 0.5);
        }

        Assert.InRange(pulled, 5, 60);
        Assert.Contains(shown, entry => entry.Motion.Motion.Character!.Value.SnapHook.Hook is { Thrown: true, Attached: false });

        // After the pull its node's slot stays laid out without a variable; the move target keeps its removal time.
        Dictionary<int, PendulumSlot> after = shown[^1].State;
        int pullSlot = shown.Last(entry => entry.State.Values.Any(slot => slot.DescriptorId == QuickItemProtocol.PullNodeDescriptor)).State.Values
            .Single(slot => slot.DescriptorId == QuickItemProtocol.PullNodeDescriptor).Slot;
        Assert.Null(after[pullSlot].DescriptorId);
        PendulumSlot kept = Assert.Single(after.Values, slot => slot.DescriptorId == QuickItemProtocol.MoveTargetDescriptor);
        Assert.NotEqual(PawnSlideState.TimeBias - 1, PendulumCodec.Integer(target[QuickItemProtocol.MoveTargetRemovedField], kept.Value));
        Assert.Equal(0, second.Channels.InputDecodeFailures);
        return;

        Vector3D ToWorld(byte[] value) => new(Coordinate(value, PawnBlackboard.PositionXField), Coordinate(value, PawnBlackboard.PositionYField),
            Coordinate(value, PawnBlackboard.PositionZField));

        double Coordinate(byte[] value, int field) =>
            (PendulumCodec.Integer(movement[field], value) * 2 * PawnBlackboard.PositionRange / (((PendulumScalarField)movement[field]).Maximum - 1.0)) - PawnBlackboard.PositionRange;

        static Vector3D Snapped(Vector3D world) => new(SnappedAxis(world.X, PendulumInput.PositionXField), SnappedAxis(world.Y, PendulumInput.PositionXField + 1),
            SnappedAxis(world.Z, PendulumInput.PositionXField + 2));

        static double SnappedAxis(double world, int field)
        {
            double step = 2 * PawnBlackboard.PositionRange
                / (((PendulumScalarField)PendulumRegistry.Descriptors[PendulumInput.SlotDescriptors[PendulumInput.PositionSlot]].Fields[field]).Maximum - 1.0);
            return (Math.Round((world + PawnBlackboard.PositionRange) / step) * step) - PawnBlackboard.PositionRange;
        }
    }

    [Fact]
    public void Other_players_see_a_dodge_roll_as_the_roll_node_in_place_of_the_ground_node_and_a_transition_back()
    {
        ScriptedPlayer first = new();
        ScriptedPlayer second = new(first, 43, WeaponTests.WithWeapons() with { UserId = 43 });
        first.Possess();
        second.Possess();
        (_, double at) = first.Settle(30, 101);
        (uint frame, at) = second.Settle(30, at);
        Vector3D start = second.Member.Spawn.Location;
        at += 20;
        for (int step = 0; step < 5; step++)
        {
            second.Input(frame, frame + 1, position: start, forward: 100);
            frame++;
            first.Service(at += 0.1);
        }

        while (first.Channels.LootWaiting > 0 || first.Channels.LootChannelsInUse > 0)
        {
            first.Service(at += 0.1);
        }

        ChannelBunch pawn = Assert.Single(first.Sent, bunch => OpenedActor(bunch) == second.Player.Pawn);
        first.Sent.Clear();
        second.Input(frame, frame + 1, position: start, forward: 100);
        frame++;
        first.Service(at += 0.1);
        PlayerMotion opened = second.Member.Motion!;
        Dictionary<int, PendulumSlot> seen = new(PawnBlackboardFrames.State(TestGameData.Data, opened.Tick, opened.Motion, 0, weapons: opened.Weapons, timeOffset: opened.TimeOffset));
        seen = first.PawnFrame(seen, pawn.Channel, PendulumCodec.Others);

        // Walk forward, press the roll once, and keep walking until the roll and its transition back are over.
        uint pressed = frame + 5;
        List<(uint Tick, Dictionary<int, PendulumSlot> State, CharacterState Character)> shown = [];
        for (int step = 0; step < 70; step++)
        {
            second.Input(frame, frame + 1, position: start, forward: 100, buttons: frame + 1 == pressed ? MovementButtons.DodgeRoll : MovementButtons.None);
            frame++;
            second.Service(at += 0.06);
            first.Sent.Clear();
            first.Service(at);
            if (!first.Sent.Any(bunch => bunch.Channel == pawn.Channel && (bunch.Payload[0] & 3) == 2))
            {
                continue;
            }

            seen = first.PawnFrame(seen, pawn.Channel, PendulumCodec.Others);
            shown.Add((first.LastFrameNumbers.Latest, seen, second.Member.Motion!.Motion.Character!.Value));
        }

        IReadOnlyList<PendulumField> rollFields = PendulumRegistry.Descriptors[PawnDodgeRollState.DescriptorId].Fields;
        IReadOnlyList<PendulumField> clipFields = PendulumRegistry.Descriptors[PawnDodgeRollState.ClipDescriptorId].Fields;
        IReadOnlyList<PendulumField> transitionFields = PendulumRegistry.Descriptors[PawnTransitionState.DescriptorId].Fields;
        IReadOnlyList<PendulumField> movement = PendulumRegistry.Descriptors[PawnBlackboard.InitialState.Single(variable => variable.Slot == PawnBlackboard.MovementStateSlot).DescriptorId].Fields;
        int rolling = 0;
        bool exited = false;
        foreach ((uint tick, Dictionary<int, PendulumSlot> state, CharacterState character) in shown)
        {
            PendulumSlot? roll = state.Values.SingleOrDefault(slot => slot.DescriptorId == PawnDodgeRollState.DescriptorId);
            PendulumSlot? clip = state.Values.SingleOrDefault(slot => slot.DescriptorId == PawnDodgeRollState.ClipDescriptorId);
            PendulumSlot? ground = state.Values.SingleOrDefault(slot => slot.DescriptorId == PawnGroundNodeState.DescriptorId);
            PendulumSlot? transition = state.Values.SingleOrDefault(slot => slot.DescriptorId == PawnTransitionState.DescriptorId);
            ulong active = PendulumCodec.Integer(movement[PawnBlackboard.ActiveNodeSlotField], state[PawnBlackboard.MovementStateSlot].Value);
            Assert.Equal(roll is not null, clip is not null);
            if (tick < pressed)
            {
                Assert.Null(roll);
                Assert.Equal((ulong)ground!.Slot, active);
                continue;
            }

            if (character.Rolling)
            {
                // While it rolls, the character shows the roll node (pointing at its clip node) as its active node, no ground node.
                rolling++;
                Assert.NotNull(roll);
                Assert.Null(ground);
                Assert.Equal((ulong)roll.Slot, active);
                Assert.Equal((ulong)clip!.Slot, PendulumCodec.Integer(rollFields[PawnDodgeRollState.ClipSlotField], roll.Value));
                Assert.Equal(PawnSlideState.TimeBias + ((ulong)pressed * PawnBlackboard.TimePerTick),
                    PendulumCodec.Integer(rollFields[PawnDodgeRollState.StartTimeField], roll.Value));
                Assert.Equal(PawnDodgeRollState.ClipUnknownField1Value(DodgeRollKind.Standard, TestGameData.Data.Movement.Graph.FirstClip(CharacterGraphClips.DodgeRoll)),
                    PendulumCodec.Integer(clipFields[PawnDodgeRollState.ClipUnknownField1], clip.Value));
            }
            else if (transition is not null && roll is not null)
            {
                // The roll's last tick blends back into a new ground node.
                exited = true;
                Assert.Equal(TestGameData.Data.Movement.Graph.Transition(CharacterGraphTransitionKind.DodgeRollExit), PendulumCodec.Integer(transitionFields[PawnTransitionState.UnknownField0], transition.Value));
                Assert.Equal(((ulong)roll.Slot, (ulong)ground!.Slot),
                    (PendulumCodec.Integer(transitionFields[PawnTransitionState.FromSlotField], transition.Value),
                        PendulumCodec.Integer(transitionFields[PawnTransitionState.ToSlotField], transition.Value)));
                Assert.Equal((ulong)transition.Slot, active);
            }
        }

        Assert.InRange(rolling, 20, DodgeRollMovement.Duration(TestGameData.Data, DodgeRollKind.Standard));
        Assert.True(exited);
        Dictionary<int, PendulumSlot> after = shown[^1].State;
        Assert.DoesNotContain(after.Values, slot => slot.DescriptorId is PawnDodgeRollState.DescriptorId or PawnDodgeRollState.ClipDescriptorId or PawnTransitionState.DescriptorId);
        Assert.Single(after.Values, slot => slot.DescriptorId == PawnGroundNodeState.DescriptorId);
        Assert.Equal(0, second.Channels.InputDecodeFailures);
    }

    [Fact]
    public void Other_players_see_a_container_search_in_the_searchers_interactor_from_its_lining_up_to_its_close()
    {
        ScriptedPlayer searcher = new();
        ScriptedPlayer watcher = new(searcher, 43);
        LootContainer container = LootTests.Cabinet(searcher);
        (uint frame, double at) = LootTests.Reach(searcher, container);
        (_, at) = LootTests.Reach(watcher, container, at);
        (int channel, Dictionary<int, PendulumSlot> seen) = Watch(watcher, searcher, ref frame, ref at, container.Prompt);
        Assert.Equal(LastInteractionEvent.None, Interactor(seen).Event);

        // Press, hold until the container opens, keep it open a moment, then close the looting menu.
        const int Closed = PendulumInput.LootingMenuClosedRequest | PendulumInput.LastInteractionSuccessfulFlag;
        double closeAt = at + container.Class.AlignmentSeconds + container.Class.HoldSeconds + 1.5;
        bool closed = false;
        searcher.Input(frame, frame + 1, container.Interaction, container.Interaction, container.Prompt);
        frame++;
        List<ShownInteractor> shown = [];
        for (int step = 0; step < 80; step++)
        {
            searcher.Service(at += 0.1);
            if (!closed && at >= closeAt && searcher.Member.Inventory.OpenLoot is not null)
            {
                searcher.Input(frame, frame + 1, 0, container.Interaction, container.Prompt, request: Closed);
                closed = true;
            }
            else
            {
                searcher.Input(frame, frame + 1, focus: container.Interaction, position: container.Prompt);
            }

            frame++;
            if (WatchedFrame(watcher, channel, at, seen) is not { } next)
            {
                continue;
            }

            seen = next;
            shown.Add(Interactor(seen));
        }

        Assert.True(closed);
        Assert.Null(searcher.Member.Inventory.OpenLoot);

        // The watcher sees one interaction on the container: lining up, holding, open, then succeeded, with the interaction
        // tags while it runs.
        ShownInteractor[] running = [.. shown.Where(item => item.Event != LastInteractionEvent.None)];
        Assert.All(running, item => Assert.Equal((container.Interaction, 0x80000001UL, container.SearchAnimation), (item.Current, item.Sequence, item.Animation)));
        Assert.Equal([LastInteractionEvent.AlignmentStarted, LastInteractionEvent.Started, LastInteractionEvent.Restaged, LastInteractionEvent.Succeeded],
            running.Select(item => item.Event).Distinct());
        Assert.All(running, item => Assert.Equal(item.Event != LastInteractionEvent.Succeeded, item.Tagged));
        Assert.All(running, item => Assert.True(item.StartedAt > item.RequestedAt));
        Assert.Equal(LastInteractionEvent.Succeeded, shown[^1].Event);
    }

    [Fact]
    public void Other_players_see_a_door_press_and_get_no_name_for_a_button_they_do_not_have()
    {
        ScriptedPlayer watcher = new();
        ScriptedPlayer presser = new(watcher, 43);
        watcher.Possess();
        presser.Possess();
        (_, double at) = watcher.Settle(30, 101);
        (uint frame, at) = presser.Settle(30, at);
        Vector3D start = presser.Member.Spawn.Location;
        (int channel, Dictionary<int, PendulumSlot> seen) = Watch(watcher, presser, ref frame, ref at, start);

        // A press on the door both clients have: lining up, then succeeded, without the interaction tags.
        List<ShownInteractor> shown = Press(presser.Door.Buttons[0]);
        Assert.Equal(1, presser.Channels.DoorPresses);
        Assert.Equal([LastInteractionEvent.AlignmentStarted, LastInteractionEvent.Succeeded], shown.Select(item => item.Event).Distinct());
        Assert.All(shown, item => Assert.Equal((presser.Door.Buttons[0], 0x80000001UL, false), (item.Current, item.Sequence, item.Tagged)));

        // A door only the presser has: the watcher sees the next interaction without naming its button.
        Door hidden = presser.HiddenDoor;
        presser.ReportVisible((hidden.Cell, true, false));
        for (int step = 0; step < 10; step++)
        {
            presser.Input(frame, frame + 1, position: start);
            frame++;
            presser.Service(at += 0.1);
        }

        shown = Press(hidden.Buttons[0]);
        Assert.Equal(2, presser.Channels.DoorPresses);
        Assert.Equal(LastInteractionEvent.Succeeded, shown[^1].Event);
        Assert.All(shown, item => Assert.Equal((0UL, 0x80000002UL), (item.Current, item.Sequence)));
        return;

        // The press's frames as the watcher decodes them.
        List<ShownInteractor> Press(ulong button)
        {
            presser.Input(frame, frame + 1, button, button, presser.Raid.Doors.PlaceOf(button));
            frame++;
            List<ShownInteractor> pressed = [];
            for (int step = 0; step < 10; step++)
            {
                presser.Service(at += 0.1);
                presser.Input(frame, frame + 1, position: start);
                frame++;
                if (WatchedFrame(watcher, channel, at, seen) is not { } next)
                {
                    continue;
                }

                seen = next;
                pressed.Add(Interactor(seen));
            }

            Assert.NotEmpty(pressed);
            return pressed;
        }
    }

    [Fact]
    public void One_door_press_names_its_button_only_to_the_player_who_has_the_door()
    {
        ScriptedPlayer far = new();
        ScriptedPlayer presser = new(far, 43);
        ScriptedPlayer near = new(far, 44);
        double at = 101;
        foreach (ScriptedPlayer player in (ScriptedPlayer[])[far, near, presser])
        {
            player.Possess();
        }

        (_, at) = far.Settle(30, at);
        (_, at) = near.Settle(30, at);
        (uint frame, at) = presser.Settle(30, at);
        Vector3D start = presser.Member.Spawn.Location;
        (int farChannel, Dictionary<int, PendulumSlot> farSeen) = Watch(far, presser, ref frame, ref at, start);
        (int nearChannel, Dictionary<int, PendulumSlot> nearSeen) = Watch(near, presser, ref frame, ref at, start);
        Door door = presser.HiddenDoor;
        presser.ReportVisible((door.Cell, true, false));
        near.ReportVisible((door.Cell, true, false));
        for (int step = 0; step < 10; step++)
        {
            presser.Input(frame, frame + 1, position: start);
            frame++;
            presser.Service(at += 0.1);
            near.Service(at);
        }

        presser.Input(frame, frame + 1, door.Buttons[0], door.Buttons[0], presser.Raid.Doors.PlaceOf(door.Buttons[0]));
        frame++;
        List<(ulong Far, ulong Near)> named = [];
        for (int step = 0; step < 10; step++)
        {
            presser.Service(at += 0.1);
            presser.Input(frame, frame + 1, position: start);
            frame++;
            farSeen = WatchedFrame(far, farChannel, at, farSeen) ?? farSeen;
            nearSeen = WatchedFrame(near, nearChannel, at, nearSeen) ?? nearSeen;
            named.Add((Interactor(farSeen).Current, Interactor(nearSeen).Current));
        }

        Assert.Equal(1, presser.Channels.DoorPresses);
        Assert.Equal((0UL, door.Buttons[0]), named[^1]);
        Assert.All(named, item => Assert.Equal(0UL, item.Far));
        Assert.Equal(Interactor(farSeen).Sequence, Interactor(nearSeen).Sequence);
    }

    [Fact]
    public void Other_players_see_a_pried_container_search_as_the_interact_node_playing_its_clips()
    {
        ScriptedPlayer searcher = new();
        ScriptedPlayer watcher = new(searcher, 43);
        LootContainer container = searcher.Raid.Loot.Containers.First(candidate =>
            candidate.Class.Acquisition == LootAcquisitionMethod.LootUi
            && InteractNodeSource.Of(TestGameData.Data, candidate.Class.SearchAnimation, null, 0, 0, 0, restages: true) is not null);
        int index = TestGameData.Data.Movement.InteractNodeIndex(container.Class.SearchAnimation!);
        (uint frame, double at) = LootTests.Reach(searcher, container);
        (_, at) = LootTests.Reach(watcher, container, at);
        (int channel, Dictionary<int, PendulumSlot> seen) = Watch(watcher, searcher, ref frame, ref at, container.Prompt);
        Assert.Null(ShownNode(seen).Container);

        // Press and hold until the container opens.
        searcher.Input(frame, frame + 1, container.Interaction, container.Interaction, container.Prompt);
        frame++;
        List<ShownInteractNode> shown = [];
        for (int step = 0; step < 120; step++)
        {
            searcher.Service(at += 0.1);
            searcher.Input(frame, frame + 1, focus: container.Interaction, position: container.Prompt);
            frame++;
            if (WatchedFrame(watcher, channel, at, seen) is not { } next)
            {
                continue;
            }

            seen = next;
            shown.Add(ShownNode(seen));
        }

        Assert.NotNull(searcher.Member.Inventory.OpenLoot);

        // The watcher sees the node name the container and the interaction, the transition into it, its way in, loop and
        // way out (the container no longer named), the root-motion tags while it holds the character, then the transition
        // back to ground movement and the node gone.
        ShownInteractNode[] running = [.. shown.Where(node => node.Container is not null)];
        Assert.NotEmpty(running);
        Assert.All(running, node => Assert.Equal((PawnInteractNodeState.UnknownField8Value, container.Interaction), (node.Unknown8, node.Interaction)));
        Assert.Contains(running, node => node.Container == (ulong)index && node.Tagged);
        Assert.Contains(running, node => node.Container == PawnInteractNodeState.NoContainer);
        InteractNodeContainer played = TestGameData.Data.Movement.InteractNodeContainers[index];
        ulong first = InteractNodeSource.Of(TestGameData.Data, container.Class.SearchAnimation, null, 0, 0, 0, restages: true)!.FirstClip;
        InteractionAnimationType[] types = [.. running.SelectMany(node => node.Clips).Distinct().Select(clip => played.Animations[(int)(clip - first)].Type).Distinct()];
        Assert.Equal([InteractionAnimationType.Attachment, InteractionAnimationType.Loop, InteractionAnimationType.DetachmentSuccess], types);
        ulong[] transitions = [.. shown.SelectMany(node => node.Transitions).Distinct()];
        Assert.Contains(TestGameData.Data.Movement.Graph.Transition(CharacterGraphTransitionKind.InteractEntry), transitions);
        Assert.Contains(TestGameData.Data.Movement.Graph.InteractClipTransition, transitions);
        Assert.Contains(TestGameData.Data.Movement.Graph.Transition(CharacterGraphTransitionKind.InteractExit), transitions);
        Assert.Null(shown[^1].Container);
    }

    [Fact]
    public void Other_players_see_a_door_breach_as_the_interact_node_looping_until_the_barricade_goes()
    {
        ScriptedPlayer watcher = new();
        ScriptedPlayer breacher = new(watcher, 43);
        Door barricaded = breacher.Raid.Doors.Doors.First(door => TestGameData.Dam.Doors[door.Index].StartAsSealed);
        watcher.Possess();
        breacher.Possess();
        watcher.ReportVisible((barricaded.Cell, true, false));
        breacher.ReportVisible((barricaded.Cell, true, false));
        (_, double at) = watcher.Settle(30, 101);
        Vector3D start = Assert.NotNull(breacher.Raid.Doors.PlaceOf(barricaded.Breach));
        (uint frame, at) = breacher.Settle(30, at, start);
        (int channel, Dictionary<int, PendulumSlot> seen) = Watch(watcher, breacher, ref frame, ref at, start);

        breacher.Input(frame, frame + 1, barricaded.Breach, barricaded.Breach, start);
        frame++;
        List<ShownInteractNode> shown = [];
        for (int step = 0; step < 150; step++)
        {
            breacher.Service(at += 0.1);
            breacher.Input(frame, frame + 1, focus: barricaded.Breach, position: start);
            frame++;
            if (WatchedFrame(watcher, channel, at, seen) is not { } next)
            {
                continue;
            }

            seen = next;
            shown.Add(ShownNode(seen));
        }

        Assert.Equal(1, breacher.Channels.DoorBreaches);
        Assert.False(breacher.Raid.DoorStates.Breaching(barricaded.Index));
        int index = TestGameData.Data.Movement.InteractNodeIndex(TestGameData.Data.Names.DoorBreachAnimation.Path);
        ulong first = InteractNodeSource.Of(TestGameData.Data, TestGameData.Data.Names.DoorBreachAnimation.Path, null, 0, 0, 0, restages: false)!.FirstClip;
        ShownInteractNode[] running = [.. shown.Where(node => node.Container is not null)];
        Assert.Contains(running, node => node.Container == (ulong)index && node.Interaction == barricaded.Breach);
        Assert.Equal([first, first + 1, first + 2], running.SelectMany(node => node.Clips).Distinct().Order());
        Assert.Contains(TestGameData.Data.Movement.Graph.Transition(CharacterGraphTransitionKind.InteractExit), shown.SelectMany(node => node.Transitions));
        Assert.Null(shown[^1].Container);
    }

    [Fact]
    public void Aim_pitch_is_compressed_like_the_pawn_replicates_it()
    {
        Assert.Equal(0, WorldState.CompressedPitch(0));
        Assert.Equal(8192, WorldState.CompressedPitch(Math.PI / 4));
        Assert.Equal(65536 - 8192, WorldState.CompressedPitch(-Math.PI / 4));
    }

    private static double Distance(Vector3D a, Vector3D b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2));

    // The watcher gets the other player's character while that player stands at a place, then one movement frame of it;
    // returns the character's channel on the watcher's connection and the decoded state.
    internal static (int Channel, Dictionary<int, PendulumSlot> State) Watch(ScriptedPlayer watcher, ScriptedPlayer other, ref uint frame, ref double at, Vector3D position)
    {
        for (int step = 0; step < 5; step++)
        {
            other.Input(frame, frame + 1, position: position);
            frame++;
            watcher.Service(at += 0.1);
        }

        while (watcher.Channels.LootWaiting > 0 || watcher.Channels.LootChannelsInUse > 0)
        {
            watcher.Service(at += 0.1);
        }

        int channel = Assert.Single(watcher.Sent, bunch => OpenedActor(bunch) == other.Player.Pawn).Channel;
        watcher.Sent.Clear();
        other.Input(frame, frame + 1, position: position);
        frame++;
        watcher.Service(at += 0.1);
        PlayerMotion opened = other.Member.Motion!;
        Dictionary<int, PendulumSlot> seen = new(
            PawnBlackboardFrames.State(TestGameData.Data, opened.Tick, opened.Motion, 0, weapons: opened.Weapons, timeOffset: opened.TimeOffset, skills: other.Member.Skills.InFrames));
        return (channel, watcher.PawnFrame(seen, channel, PendulumCodec.Others));
    }

    // The watcher's next movement frame of another character, decoded on top of the state it had; null when none went out.
    internal static Dictionary<int, PendulumSlot>? WatchedFrame(ScriptedPlayer watcher, int channel, double at, Dictionary<int, PendulumSlot> seen)
    {
        watcher.Sent.Clear();
        watcher.Service(at);
        return watcher.Sent.Any(bunch => bunch.Channel == channel && (bunch.Payload[0] & 3) == 2) ? watcher.PawnFrame(seen, channel, PendulumCodec.Others) : null;
    }

    // The actor a dynamic actor's open spawns, or 0 for other bunches.
    internal static ulong OpenedActor(ChannelBunch bunch)
    {
        if (!bunch.Opened || !bunch.MustBeMapped)
        {
            return 0;
        }

        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        MustMapGuids.Read(reader);
        return NetGuid.Read(reader);
    }

    // The content blocks after a character open's spawn (location written, facing if any, no scale or velocity).
    private static List<ActorContentBlock> PawnContent(ChannelBunch bunch)
    {
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        MustMapGuids.Read(reader);
        NetGuid.Read(reader);
        NetGuid.Read(reader);
        NetGuid.Read(reader);
        Assert.True(reader.ReadBit());
        Assert.False(reader.ReadBit());
        for (int axis = 0; axis < 3; axis++)
        {
            reader.ReadBits(64);
        }

        int axes = reader.ReadBit() ? 3 : 0;
        for (int axis = 0; axis < axes; axis++)
        {
            if (reader.ReadBit())
            {
                reader.ReadBits(16);
            }
        }

        reader.ReadBits(2);
        List<ActorContentBlock> blocks = [];
        while (reader.Remaining > 0)
        {
            blocks.Add(ActorContentBlock.Read(reader));
        }

        return blocks;
    }

    private sealed class ContentComparer : IEqualityComparer<ActorContentBlock>
    {
        public bool Equals(ActorContentBlock? x, ActorContentBlock? y) =>
            x is not null && y is not null && x.HasRepLayout == y.HasRepLayout && x.PayloadBits == y.PayloadBits && x.Payload.AsSpan().SequenceEqual(y.Payload);

        public int GetHashCode(ActorContentBlock obj) => obj.PayloadBits.GetHashCode();
    }

    private static void Surrender(ScriptedPlayer session)
    {
        session.Call(FunctionNames.ServerSurrender, []);
        session.Flush("surrender");
        session.Channels.Closed();
    }
}
