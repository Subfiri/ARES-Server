using Ares.Common.Game.Identity;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class EmoteTests
{
    private const string Animation = PropertyNames.EmoteAnimationData;
    private const string Dialogue = PropertyNames.DialogueData;

    [Fact]
    public void An_emote_picked_and_activated_reaches_the_players_who_see_the_character()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Pair();
        EmoteDefinition emote = first.Raid.GameData.Emotes.List[0];

        Pick(first, 0);
        Activate(first, RaidEmotes.AbilityHandle, 96);
        _ = Run(first, second, at);

        PlayerEmote played = first.Member.Emote!;
        Assert.Equal((1L, emote, true, true), (played.Activation, played.Emote, played.DirtyFlag, played.Active));
        Assert.Equal(1, Shown(second, first, played));
        Dictionary<string, object?> values = Decode(first, first.Raid.State.EmoteContent(first.Player, played));
        Assert.Equal(emote.AssetId, (long)values[$"{Dialogue}.{PropertyNames.EmoteAssetId}"]!);
        Assert.Equal(played.ServerTimeStamp, (double)values[$"{Dialogue}.{PropertyNames.ServerTimeStamp}"]!);
        Assert.Equal((ulong)EmoteQuickReplyState.None, (ulong)values[$"{Dialogue}.{PropertyNames.QuickReplyState}"]!);
        (string Member, string? Path)[] sequences =
        [
            (PropertyNames.Enter, emote.Animation.Enter),
            (PropertyNames.Loop, emote.Animation.Loop),
            (PropertyNames.AnimSequence, emote.Animation.AnimSequence),
        ];
        foreach ((string member, string? path) in sequences)
        {
            Assert.Equal(path is null ? 0 : first.Raid.Imports.Animations[path], (ulong)values[$"{Animation}.{member}"]!);
        }

        Assert.Equal(new GameplayTag(emote.Animation.AnimTag ?? ""), values[$"{Animation}.{PropertyNames.AnimTag}"]);
        Assert.Equal((ulong)emote.HighestAllowedLocoMode, (ulong)values[$"{Animation}.{PropertyNames.HighestAllowedLocoMode}"]!);
        Assert.Equal(emote.AllowInCrouch, (bool)values[$"{Animation}.{PropertyNames.AllowInCrouch}"]!);
        Assert.Equal(emote.Synced, (bool)values[$"{Animation}.{PropertyNames.IsSyncedEmote}"]!);
        Assert.True((bool)values[$"{Animation}.{PropertyNames.DirtyFlag}"]!);

        // The sequences are named before the data that names them; the owner's client gets no tag change.
        ulong sequence = first.Raid.Imports.Animations[RaidEmotes.Sequences(emote).First()];
        Assert.Contains(second.Sent, bunch => bunch.PackageExports && Exports(bunch).Contains(sequence));
        Assert.Equal(0, Count(first, first.Raid.State.EmoteTagChange(first.Player, TestGameData.Raid.Data.Names.AbilityEmoteTag, playing: true).Write));
        Assert.DoesNotContain(first.Channels.IgnoredCalls, call => call.Key.Contains(EmoteProtocol.ComponentName, StringComparison.Ordinal));
        Assert.False(first.Channels.IgnoredCalls.ContainsKey(FunctionNames.ServerTryActivateAbility));
    }

    [Fact]
    public void The_tag_changes_add_and_remove_the_emote_ability_tag()
    {
        (ScriptedPlayer first, _, _) = Pair();
        NetGameplayTag tag = TestGameData.Raid.Data.Names.AbilityEmoteTag;

        GameplayTagCountDelta start = Delta(first, first.Raid.State.EmoteTagChange(first.Player, tag, playing: true));
        GameplayTagCountDelta stop = Delta(first, first.Raid.State.EmoteTagChange(first.Player, tag, playing: false));

        Assert.Equal([tag], start.Added);
        Assert.Empty(start.Removed);
        Assert.Equal([tag], stop.Removed);
        Assert.Empty(stop.Added);
    }

    [Theory]
    [InlineData(FunctionNames.ServerEndAbility)]
    [InlineData(FunctionNames.ServerCancelAbility)]
    public void Ending_or_cancelling_the_emote_takes_the_tag_away_from_observers_and_keeps_the_data(string function)
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Pair();
        Pick(first, 2);
        Activate(first, RaidEmotes.AbilityHandle, 5);
        at = Run(first, second, at);
        PlayerEmote started = first.Member.Emote!;

        AbilityCall(first, function, RaidEmotes.AbilityHandle, PredictionKey.None);
        _ = Run(first, second, at);

        Assert.Equal(started with { Active = false }, first.Member.Emote);
        Assert.Equal(1, Count(second, first.Raid.State.EmoteTagChange(first.Player, TestGameData.Raid.Data.Names.AbilityEmoteTag, playing: false).Write));
        Assert.Equal(1, Shown(second, first, started));
        Assert.Equal(0, Count(second, first.Raid.State.EmoteContent(first.Player, first.Member.Emote!).Write));
    }

    [Fact]
    public void An_emote_ends_by_itself_when_its_duration_runs_out()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Pair();
        EmoteDefinition emote = first.Raid.GameData.Emotes.List.First(candidate => candidate is { HasDuration: true, Synced: false, Duration: > 0 });
        Pick(first, first.Raid.GameData.Emotes.List.IndexOf(emote));
        Activate(first, RaidEmotes.AbilityHandle, 7);
        at = Run(first, second, at);
        Assert.True(first.Member.Emote!.Active);

        first.Service(at + emote.Duration + 0.1);
        first.Channels.Commit();

        Assert.False(first.Member.Emote!.Active);
    }

    [Fact]
    public void Repeating_the_same_emote_flips_the_dirty_flag_so_observers_play_it_again()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Pair();
        Pick(first, 1);
        Activate(first, RaidEmotes.AbilityHandle, 10);
        at = Run(first, second, at);
        PlayerEmote once = first.Member.Emote!;
        AbilityCall(first, FunctionNames.ServerEndAbility, RaidEmotes.AbilityHandle, PredictionKey.None);
        at = Run(first, second, at);
        Pick(first, 1);
        Activate(first, RaidEmotes.AbilityHandle, 11);
        _ = Run(first, second, at);
        PlayerEmote twice = first.Member.Emote!;

        Assert.Equal((once.Emote, 2L, !once.DirtyFlag, true), (twice.Emote, twice.Activation, twice.DirtyFlag, twice.Active));
        Assert.False((bool)Decode(first, first.Raid.State.EmoteContent(first.Player, twice))[$"{Animation}.{PropertyNames.DirtyFlag}"]!);
        Assert.Equal(1, Shown(second, first, once));
        Assert.Equal(1, Shown(second, first, twice));
    }

    [Fact]
    public void The_owner_gets_the_emote_list_and_each_activation_confirmed_with_the_emote()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Pair();
        Assert.Contains(first.Sent, bunch => bunch.PackageExports && Exports(bunch).Contains(first.Player.Emote));
        Assert.Equal(1, Count(first, first.Raid.State.EmoteActions(first.Player, first.Raid.GameData.Emotes.List).Write));

        // Once named, the client calls the component by its id; a quick reply sets who the voice line answers.
        first.SubobjectCall(ChannelLayout.Pawn, first.Player.Emote, EmoteCall(first, FunctionNames.ServerSetQuickreplyData, new Dictionary<string, object?>
        {
            [PropertyNames.NewData] = new Dictionary<string, object?>
            {
                [PropertyNames.ReplyToPlayerId] = 266,
                [PropertyNames.BroadcastType] = (ulong)PingBroadcastType.Global,
                [PropertyNames.IsValid] = true,
            },
        }));
        first.SubobjectCall(ChannelLayout.Pawn, first.Player.Emote, EmoteCall(first, FunctionNames.ServerSetEmoteData, new Dictionary<string, object?> { [PropertyNames.Index] = 3, [PropertyNames.Unknown2] = 0 }));
        Activate(first, RaidEmotes.AbilityHandle, 96);
        _ = Run(first, second, at);

        PlayerEmote emote = first.Member.Emote!;
        Assert.Equal((first.Raid.GameData.Emotes.List[3], EmoteQuickReplyState.Global), (emote.Emote, emote.QuickReply));
        Assert.Equal(1, Count(first, Confirmation(first, emote, 96)));
        Assert.Equal(1, Shown(second, first, emote));
    }

    [Fact]
    public void A_selfie_emote_reaches_the_players_who_see_the_character_and_ends_with_its_ability()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Pair();
        EmoteDefinition selfie = TestGameData.Raid.Data.Emotes.DefaultSelfieEmotes[1];
        Assert.Equal("DA_Emote_Camera_Peace", selfie.TechnicalName);

        Pick(first, 1, FunctionNames.ServerSetSelfieEmoteData);
        Activate(first, RaidEmotes.AbilityHandle, 96);
        at = Run(first, second, at);

        PlayerEmote played = first.Member.Emote!;
        Assert.Equal((selfie, true), (played.Emote, played.Active));
        Assert.Equal(1, Shown(second, first, played));
        Dictionary<string, object?> values = Decode(first, first.Raid.State.EmoteContent(first.Player, played));
        ulong enter = first.Raid.Imports.Animations[selfie.Animation.Enter!];
        Assert.Equal(enter, (ulong)values[$"{Animation}.{PropertyNames.Enter}"]!);
        Assert.Contains(second.Sent, bunch => bunch.PackageExports && Exports(bunch).Contains(enter));

        AbilityCall(first, FunctionNames.ServerEndAbility, RaidEmotes.AbilityHandle, PredictionKey.None);
        _ = Run(first, second, at);

        Assert.False(first.Member.Emote!.Active);
        Assert.Equal(1, Count(second, first.Raid.State.EmoteTagChange(first.Player, TestGameData.Raid.Data.Names.AbilityEmoteTag, playing: false).Write));
    }

    [Fact]
    public void A_pick_outside_the_selfie_emotes_plays_no_emote()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Pair();
        Pick(first, TestGameData.Raid.Data.Emotes.DefaultSelfieEmotes.Length, FunctionNames.ServerSetSelfieEmoteData);
        Activate(first, RaidEmotes.AbilityHandle, 3);
        _ = Run(first, second, at);

        Assert.Null(first.Member.Emote);
        Assert.Equal(2, first.Channels.RejectedEmoteCalls);
    }

    [Fact]
    public void Emotes_by_the_hundreds_leave_the_player_in_the_raid_and_the_next_one_plays()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Pair();
        Pick(first, 1);

        // What the raid answers waits for a client that acknowledges nothing for three seconds.
        first.HoldAcknowledgements = true;
        for (int step = 0; step < 90; step++)
        {
            for (short key = 1; key <= 300; key++)
            {
                Activate(first, RaidEmotes.AbilityHandle, key);
            }

            first.Service(at += 1.0 / 30);
            second.Service(at);
        }

        first.HoldAcknowledgements = false;
        first.AcknowledgeSent();
        Assert.InRange(first.Channels.EmoteActivations, 1, 40);
        long flood = first.Channels.EmoteActivations;
        AbilityCall(first, FunctionNames.ServerEndAbility, RaidEmotes.AbilityHandle, PredictionKey.None);
        at = Run(first, second, at);

        Pick(first, 2);
        Activate(first, RaidEmotes.AbilityHandle, 400);
        _ = Run(first, second, at);

        PlayerEmote played = first.Member.Emote!;
        Assert.Equal((first.Raid.GameData.Emotes.List[2], flood + 1, true), (played.Emote, played.Activation, played.Active));
        Assert.Equal(1, Shown(second, first, played));
    }

    [Fact]
    public void Picks_outside_the_list_and_other_abilities_play_no_emote()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Pair();
        Pick(first, first.Raid.GameData.Emotes.List.Length);
        Activate(first, RaidEmotes.AbilityHandle, 3);
        Activate(first, RaidEmotes.AbilityHandle + 1, 4);
        _ = Run(first, second, at);

        Assert.Null(first.Member.Emote);
        Assert.Equal(2, first.Channels.RejectedEmoteCalls);
        Assert.Equal(1, first.Channels.IgnoredCalls[FunctionNames.ServerTryActivateAbility]);
    }

    [Fact]
    public void An_undecodable_quick_reply_is_counted_with_its_bits_and_the_emote_after_it_still_plays()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Pair();
        NetFieldTable table = first.Raid.State.Replication.Calls().Fields(EmoteProtocol.ComponentClass);
        BitWriter payload = new();
        payload.WriteBits(0b101, 3);
        BitWriter writer = new();
        new ActorFieldPayload(table.Field(FunctionNames.ServerSetQuickreplyData).Index, payload.ToArray(), payload.Length).Write(writer, table.Count);
        first.SubobjectCall(ChannelLayout.Pawn, first.Player.Emote, new ActorContentBlock(writer.ToArray(), writer.Length, false));
        Pick(first, 3);
        Activate(first, RaidEmotes.AbilityHandle, 5);
        _ = Run(first, second, at);

        Assert.Single(first.Channels.IgnoredCalls, call => call.Key.StartsWith($"emote:undecodable {FunctionNames.ServerSetQuickreplyData} 3b ", StringComparison.Ordinal));
        Assert.Equal(first.Raid.GameData.Emotes.List[3], first.Member.Emote!.Emote);
    }

    // The stock client's picks: index 0 left out (2 bits) and index 1 (34 bits), both without a second
    // value; then a pick made up with a second value, which changes nothing.
    [Theory]
    [InlineData(2, "00", 0)]
    [InlineData(34, "0300000000", 1)]
    [InlineData(66, "030000000600000000", 1)]
    public void A_pick_selects_the_emote_whatever_its_second_value(int bits, string hex, int index)
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Pair();
        NetFieldTable table = first.Raid.State.Replication.Calls().Fields(EmoteProtocol.ComponentClass);
        BitWriter writer = new();
        new ActorFieldPayload(table.Field(FunctionNames.ServerSetEmoteData).Index, Convert.FromHexString(hex), bits).Write(writer, table.Count);
        first.SubobjectCall(ChannelLayout.Pawn, first.Player.Emote, new ActorContentBlock(writer.ToArray(), writer.Length, false));
        AbilityCall(first, FunctionNames.ServerTryActivateAbilityWithEventData, RaidEmotes.AbilityHandle, new PredictionKey(7));
        _ = Run(first, second, at);

        Assert.Equal(first.Raid.GameData.Emotes.List[index], first.Member.Emote!.Emote);
        Assert.DoesNotContain(first.Channels.IgnoredCalls, call => call.Key.StartsWith("emote:undecodable", StringComparison.Ordinal));
        Assert.False(first.Channels.IgnoredCalls.ContainsKey(FunctionNames.ServerTryActivateAbilityWithEventData));
    }

    [Fact]
    public void Raid_emotes_stay_on_the_default_wheel_instead_of_adding_every_emote()
    {
        RaidEmotes raidEmotes = new(new SyntheticGameData().WithEmote(8_000_003, "DA_Emote_Synthetic_Extra").Build().Emotes);

        Assert.Equal(["DA_Emote_Synthetic_Bow", "DA_Emote_Synthetic_Wave"], raidEmotes.List.Select(emote => emote.TechnicalName));
    }

    [Fact]
    public void Every_emote_plays_from_the_wheel_of_a_player_for_all_who_see_them()
    {
        RaidEmotes emotes = TestGameData.Raid.Emotes;
        EmoteDefinition[] others = [.. TestGameData.Raid.Data.Emotes.All.Except(emotes.List).Except(emotes.Selfies)];
        Assert.Equal(62, others.Length);

        Assert.All(others.Chunk(emotes.List.Length), wheel =>
        {
            (ScriptedPlayer first, ScriptedPlayer second, double at) = Pair(Look(42, wheel));
            Assert.Equal(wheel, first.Member.Emotes);
            Assert.Equal(1, Count(first, first.Raid.State.EmoteActions(first.Player, wheel).Write));
            Assert.Equal(0, Count(first, first.Raid.State.EmoteActions(first.Player, emotes.List).Write));
            Assert.Equal(emotes.List, second.Member.Emotes);

            for (int index = 0; index < wheel.Length; index++)
            {
                Pick(first, index);
                Activate(first, RaidEmotes.AbilityHandle, (short)(index + 1));
                at = Run(first, second, at);

                PlayerEmote played = first.Member.Emote!;
                Assert.Equal((wheel[index], true), (played.Emote, played.Active));
                AssertNamedBefore(first, played, Confirmation(first, played, (short)(index + 1)));
                AssertNamedBefore(second, played, Showing(first, played));
                AbilityCall(first, FunctionNames.ServerEndAbility, RaidEmotes.AbilityHandle, PredictionKey.None);
                at = Run(first, second, at);
            }

            // Each sequence is named once to a client, whoever plays it.
            ScriptedPlayer[] clients = [first, second];
            Assert.All(clients, client =>
            {
                ulong[] named = [.. client.Sent.Where(bunch => bunch.PackageExports).SelectMany(Exports).Where(first.Raid.Imports.Animations.Values.Contains)];
                Assert.Equal(named.Distinct(), named);
            });
        });
    }

    [Fact]
    public void A_player_who_joins_later_sees_the_emote_that_plays()
    {
        EmoteDefinition dance = TestGameData.Raid.Data.Emotes.ByName["DA_Emote_SlowDance"];
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Pair(Look(42, [dance]));
        Pick(first, 0);
        Activate(first, RaidEmotes.AbilityHandle, 1);
        at = Run(first, second, at);

        ScriptedPlayer late = new(first, 44);
        late.Possess();
        (_, at) = late.Settle(30, at + 1);
        _ = Run(first, late, at);

        PlayerEmote played = first.Member.Emote!;
        Assert.Equal((dance, true), (played.Emote, played.Active));
        AssertNamedBefore(late, played, Showing(first, played));
    }

    [Fact]
    public void A_wheel_changed_in_the_raid_replaces_the_list_and_keeps_the_look()
    {
        EmoteDefinition salute = TestGameData.Raid.Data.Emotes.ByName["DA_Emote_Salute"];
        EmoteDefinition howdy = TestGameData.Raid.Data.Emotes.ByName["DA_Emote_Howdy"];
        PlayerAppearance look = Look(42, [salute]);
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Pair(look);
        PlayerAppearance changed = Look(42, [howdy, salute]);
        int sent = first.Sent.Count;

        Assert.True(first.Worlds.UpdateAppearance(first.Principal.MatchId, changed));
        at = Run(first, second, at);
        Assert.True(first.Worlds.UpdateAppearance(first.Principal.MatchId, changed with { Emotes = [howdy.AssetId, salute.AssetId] }));
        at = Run(first, second, at);

        Assert.Equal(1, Count(first, first.Raid.State.EmoteActions(first.Player, [howdy, salute]).Write));
        Assert.True(first.Sent.Count > sent);
        Assert.Equal(0, Count(first, first.Raid.State.SkinSelectionContent(first.Player, changed).Write));
        Assert.Equal(0, Count(second, first.Raid.State.SkinSelectionContent(first.Player, changed).Write));
        Pick(first, 1);
        Activate(first, RaidEmotes.AbilityHandle, 1);
        _ = Run(first, second, at);
        Assert.Equal(salute, first.Member.Emote!.Emote);
        Assert.Equal(1, Shown(second, first, first.Member.Emote!));
    }

    [Fact]
    public void An_emote_waits_until_the_client_that_sees_it_has_its_animation_sequences()
    {
        EmoteDefinition dance = TestGameData.Raid.Data.Emotes.ByName["DA_Emote_SlowDance"];
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Pair();
        second.HoldAcknowledgements = true;
        Assert.True(first.Worlds.UpdateAppearance(first.Principal.MatchId, Look(42, [dance])));
        at = Run(first, second, at);
        Pick(first, 0);
        Activate(first, RaidEmotes.AbilityHandle, 1);
        at = Run(first, second, at);

        PlayerEmote played = first.Member.Emote!;
        Assert.Equal((dance, true), (played.Emote, played.Active));
        ulong sequence = first.Raid.Imports.Animations[RaidEmotes.Sequences(dance).First()];
        Assert.Contains(second.Sent, bunch => bunch.PackageExports && Exports(bunch).Contains(sequence));
        Assert.Equal(0, Shown(second, first, played));

        second.HoldAcknowledgements = false;
        second.AcknowledgeSent();
        _ = Run(first, second, at);
        Assert.Equal(1, Shown(second, first, played));
    }

    [Fact]
    public void A_pick_points_into_the_newest_list_the_client_has()
    {
        EmoteDefinition salute = TestGameData.Raid.Data.Emotes.ByName["DA_Emote_Salute"];
        EmoteDefinition howdy = TestGameData.Raid.Data.Emotes.ByName["DA_Emote_Howdy"];
        EmoteDefinition dance = TestGameData.Raid.Data.Emotes.ByName["DA_Emote_SlowDance"];
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Pair(Look(42, [salute]));

        // The wheel changes twice before the client says that it has the first change.
        first.HoldAcknowledgements = true;
        Assert.True(first.Worlds.UpdateAppearance(first.Principal.MatchId, Look(42, [howdy])));
        first.Service(at += 0.1);
        Assert.True(first.Worlds.UpdateAppearance(first.Principal.MatchId, Look(42, [dance])));
        first.Service(at += 0.1);
        Assert.NotEqual(0, Count(first, first.Raid.State.EmoteActions(first.Player, [howdy]).Write));
        Assert.Equal(0, Count(first, first.Raid.State.EmoteActions(first.Player, [dance]).Write));

        first.HoldAcknowledgements = false;
        first.AcknowledgeSent();
        Pick(first, 0);
        Activate(first, RaidEmotes.AbilityHandle, 1);
        first.Channels.Commit();
        Assert.Equal(howdy, first.Member.Emote!.Emote);

        _ = Run(first, second, at);
        Assert.Equal(1, Count(first, first.Raid.State.EmoteActions(first.Player, [dance]).Write));
        Pick(first, 0);
        Activate(first, RaidEmotes.AbilityHandle, 2);
        first.Channels.Commit();
        Assert.Equal(dance, first.Member.Emote!.Emote);
    }

    [Fact]
    public void A_pick_outside_the_list_the_client_was_sent_plays_no_emote()
    {
        EmoteDefinition salute = TestGameData.Raid.Data.Emotes.ByName["DA_Emote_Salute"];
        // An id the game data does not know is left out, by the client too.
        PlayerAppearance look = Look(42, [salute]) with { Emotes = [123456789, salute.AssetId] };
        ScriptedPlayer early = new(appearance: look);
        early.Possess();
        Pick(early, 0);
        Activate(early, RaidEmotes.AbilityHandle, 1);
        early.Channels.Commit();
        Assert.Null(early.Member.Emote);
        Assert.Equal(2, early.Channels.RejectedEmoteCalls);

        (ScriptedPlayer first, ScriptedPlayer second, double at) = Pair(look);
        Assert.Equal([salute], first.Member.Emotes);
        Pick(first, 1);
        Activate(first, RaidEmotes.AbilityHandle, 1);
        at = Run(first, second, at);
        Assert.Null(first.Member.Emote);
        Assert.Equal(2, first.Channels.RejectedEmoteCalls);

        Pick(first, 0);
        Activate(first, RaidEmotes.AbilityHandle, 2);
        _ = Run(first, second, at);
        Assert.Equal(salute, first.Member.Emote!.Emote);
    }

    [Fact]
    public void Prediction_keys_and_spec_handles_read_as_the_client_sends_them()
    {
        BitWriter writer = new();
        writer.WriteBit(true);
        writer.WriteBits(7, 32);
        writer.WriteBit(false);
        writer.WriteBit(true);
        new PredictionKey(96).Write(writer);
        Assert.Equal(53, writer.Length);
        Assert.Equal(7, AbilityCallHandle.Read(new ActorFieldPayload(0, writer.ToArray(), writer.Length)));
        Assert.Equal(0, AbilityCallHandle.Read(new ActorFieldPayload(0, [0], 3)));

        BitReader reader = new(writer.ToArray(), writer.Length);
        reader.ReadBitArray(35);
        Assert.Equal(new PredictionKey(96), PredictionKey.Read(reader));
        BitWriter none = new();
        PredictionKey.None.Write(none);
        Assert.Equal(2, none.Length);
    }

    // The default look, with a wheel of emotes.
    private static PlayerAppearance Look(long userId, IEnumerable<EmoteDefinition> wheel) =>
        new(userId, CharacterDefaults.Appearance.RegistryHash, [.. CharacterDefaults.Appearance.SlotSelections]) { Emotes = [.. wheel.Select(emote => emote.AssetId)] };

    // The viewer was shown the emote once, after the bunches that named its sequences.
    private static void AssertNamedBefore(ScriptedPlayer viewer, PlayerEmote emote, Action<BitWriter> shown)
    {
        Assert.Equal(1, Count(viewer, shown));
        ulong[] named = [.. viewer.Sent.TakeWhile(bunch => !Holds(bunch, shown)).Where(bunch => bunch.PackageExports).SelectMany(Exports)];
        Assert.All(RaidEmotes.Sequences(emote.Emote), path => Assert.Contains(viewer.Raid.Imports.Animations[path], named));
    }

    // Two players who see each other's characters.
    private static (ScriptedPlayer First, ScriptedPlayer Second, double At) Pair(PlayerAppearance? look = null)
    {
        ScriptedPlayer first = new(appearance: look);
        ScriptedPlayer second = new(first, 43);
        first.Possess();
        second.Possess();
        (_, double at) = first.Settle(30, 101);
        (_, at) = second.Settle(30, at);
        return (first, second, Run(first, second, at));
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

    // The client picks an emote on its emote component, named by path.
    private static void Pick(ScriptedPlayer player, int index, string function = FunctionNames.ServerSetEmoteData) =>
        player.ComponentCall(ChannelLayout.Pawn, player.Player.Pawn, EmoteProtocol.ComponentName,
            EmoteCall(player, function, new Dictionary<string, object?> { [PropertyNames.Index] = index, [PropertyNames.Unknown2] = 0 }));

    private static ActorContentBlock EmoteCall(ScriptedPlayer player, string function, Dictionary<string, object?> parameters) =>
        player.Raid.State.Replication.Calls().Call(EmoteProtocol.ComponentClass, function, parameters, RpcDirection.Server);

    private static void Activate(ScriptedPlayer player, int handle, short key) =>
        AbilityCall(player, FunctionNames.ServerTryActivateAbility, handle, new PredictionKey(key));

    // An ability system call naming an ability by its spec handle, then the input state and a prediction key as an
    // activation sends them (placeholder bits for the other calls, whose further parameters are not read).
    private static void AbilityCall(ScriptedPlayer player, string function, int handle, PredictionKey key)
    {
        NetFieldTable table = player.Raid.State.Replication.Calls().Fields(CharacterDefaults.AbilitySystem.Class);
        BitWriter payload = new();
        payload.WriteBit(true);
        payload.WriteBits((uint)handle, 32);
        payload.WriteBit(false);
        payload.WriteBit(true);
        key.Write(payload);
        BitWriter writer = new();
        new ActorFieldPayload(table.Field(function).Index, payload.ToArray(), payload.Length).Write(writer, table.Count);
        player.SubobjectCall(ChannelLayout.Pawn, player.Player.AbilitySystem, new ActorContentBlock(writer.ToArray(), writer.Length, false));
    }

    // How many times the viewer was shown the character's emote activation.
    private static int Shown(ScriptedPlayer viewer, ScriptedPlayer shown, PlayerEmote emote) => Count(viewer, Showing(shown, emote));

    // What shows a character's emote activation to the other players: the emote component's update, with the tag added while
    // the emote plays.
    private static Action<BitWriter> Showing(ScriptedPlayer shown, PlayerEmote emote)
    {
        StableSubobjectContent content = shown.Raid.State.EmoteContent(shown.Player, emote);
        StableSubobjectContent tag = shown.Raid.State.EmoteTagChange(shown.Player, TestGameData.Raid.Data.Names.AbilityEmoteTag, playing: true);
        return writer =>
        {
            content.Write(writer);
            if (emote.Active)
            {
                tag.Write(writer);
            }
        };
    }

    // What the character's own client gets for its activation: the confirmation, with the emote component's update.
    private static Action<BitWriter> Confirmation(ScriptedPlayer player, PlayerEmote emote, short key)
    {
        StableSubobjectContent confirmed = player.Raid.State.AbilityActivationConfirmed(player.Player, RaidEmotes.AbilityHandle, new PredictionKey(key));
        StableSubobjectContent update = player.Raid.State.EmoteContent(player.Player, emote);
        return writer =>
        {
            confirmed.Write(writer);
            update.Write(writer);
        };
    }

    private static int Count(ScriptedPlayer viewer, Action<BitWriter> write) => viewer.Sent.Count(bunch => Holds(bunch, write));

    private static bool Holds(ChannelBunch bunch, Action<BitWriter> write)
    {
        BitWriter writer = new();
        write(writer);
        return !bunch.PackageExports && bunch.PayloadBits == writer.Length && bunch.Payload.AsSpan(0, writer.ToArray().Length).SequenceEqual(writer.ToArray());
    }

    private static IReadOnlyList<ulong> Exports(ChannelBunch bunch) => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Roots;

    // The tag count change of an ability system content.
    private static GameplayTagCountDelta Delta(ScriptedPlayer player, StableSubobjectContent content)
    {
        NetFieldTable table = player.Raid.State.Replication.Calls().Fields(CharacterDefaults.AbilitySystem.Class);
        ActorFieldPayload field = ActorFieldPayload.Read(new BitReader(content.Content.Payload, content.Content.PayloadBits), table.Count);
        Assert.Equal(table.Field(PropertyNames.GameplayTagCountContainer).Index, field.Index);
        return GameplayTagCountDelta.Read(new BitReader(field.Payload, field.PayloadBits), TestGameData.Raid.Data.GameplayTags.NetIndexBits);
    }

    private static Dictionary<string, object?> Decode(ScriptedPlayer player, StableSubobjectContent content)
    {
        ReplicationCatalog catalog = player.Raid.State.Replication.Catalog;
        Dictionary<ulong, string> objects = player.Raid.Imports.Animations.Values.ToDictionary(guid => guid, _ => WorldImports.AnimationSequenceClass(catalog));
        ValueCodec values = new(catalog, [KnownEnums.EmoteLocoMode, KnownEnums.EmoteQuickReplyState], objects);
        return new PropertyCodec(values).Decode(new PropertyLayout(catalog, EmoteProtocol.ComponentClass), content.Content, swapActorRoles: false);
    }
}
