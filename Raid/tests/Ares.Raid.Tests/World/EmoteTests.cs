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
        StableSubobjectContent confirmed = first.Raid.State.AbilityActivationConfirmed(first.Player, RaidEmotes.AbilityHandle, new PredictionKey(96));
        StableSubobjectContent update = first.Raid.State.EmoteContent(first.Player, emote);
        Assert.Equal(1, Count(first, writer =>
        {
            confirmed.Write(writer);
            update.Write(writer);
        }));
        Assert.Equal(1, Shown(second, first, emote));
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
        EmoteCatalog catalog = new SyntheticGameData().With(content =>
        {
            EmoteTable table = content.Emotes;
            EmoteDefinition first = table.Emotes[0];
            EmoteDefinition extra = first with { AssetId = 8_000_003, TechnicalName = "DA_Emote_Synthetic_Extra", ObjectPath = "/Game/Synthetic/DA_Emote_Synthetic_Extra.DA_Emote_Synthetic_Extra" };
            return content with { Emotes = table with { Emotes = [.. table.Emotes.Append(extra).OrderBy(e => e.TechnicalName, StringComparer.Ordinal)], DefaultWheel = [table.Emotes[0].AssetId] } };
        }).Build().Emotes;

        RaidEmotes raidEmotes = new(catalog);

        Assert.Equal(["DA_Emote_Synthetic_Bow"], raidEmotes.List.Select(emote => emote.TechnicalName));
    }

    [Fact]
    public void Raid_emotes_include_selfie_emotes_for_lookup_and_animation_exports()
    {
        EmoteCatalog catalog = new SyntheticGameData().With(content =>
        {
            EmoteTable table = content.Emotes;
            EmoteDefinition first = table.Emotes[0];
            EmoteDefinition selfie = first with
            {
                AssetId = 8_000_009,
                TechnicalName = "DA_Emote_Synthetic_Selfie",
                ObjectPath = "/Game/Synthetic/DA_Emote_Synthetic_Selfie.DA_Emote_Synthetic_Selfie",
                Animation = first.Animation with { AnimSequence = "/Game/Synthetic/AS_Selfie.AS_Selfie" },
            };
            return content with
            {
                Emotes = table with
                {
                    Emotes = [.. table.Emotes.Append(selfie).OrderBy(e => e.TechnicalName, StringComparer.Ordinal)],
                    DefaultWheel = [table.Emotes[0].AssetId],
                    DefaultSelfieEmotes = [selfie.AssetId],
                },
            };
        }).Build().Emotes;

        RaidEmotes raidEmotes = new(catalog);

        Assert.Equal("DA_Emote_Synthetic_Selfie", raidEmotes.SelfieAt(0)?.TechnicalName);
        Assert.Null(raidEmotes.SelfieAt(1));
        Assert.Contains("/Game/Synthetic/AS_Selfie.AS_Selfie", raidEmotes.Animations);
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

    // Two players who see each other's characters.
    private static (ScriptedPlayer First, ScriptedPlayer Second, double At) Pair()
    {
        ScriptedPlayer first = new();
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
    private static void Pick(ScriptedPlayer player, int index) =>
        player.ComponentCall(ChannelLayout.Pawn, player.Player.Pawn, EmoteProtocol.ComponentName,
            EmoteCall(player, FunctionNames.ServerSetEmoteData, new Dictionary<string, object?> { [PropertyNames.Index] = index, [PropertyNames.Unknown2] = 0 }));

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

    // How many times the viewer was shown the character's emote activation: the emote component's update, with the tag
    // added while the emote plays.
    private static int Shown(ScriptedPlayer viewer, ScriptedPlayer shown, PlayerEmote emote)
    {
        StableSubobjectContent content = shown.Raid.State.EmoteContent(shown.Player, emote);
        StableSubobjectContent tag = shown.Raid.State.EmoteTagChange(shown.Player, TestGameData.Raid.Data.Names.AbilityEmoteTag, playing: true);
        return Count(viewer, writer =>
        {
            content.Write(writer);
            if (emote.Active)
            {
                tag.Write(writer);
            }
        });
    }

    private static int Count(ScriptedPlayer viewer, Action<BitWriter> write)
    {
        BitWriter writer = new();
        write(writer);
        byte[] expected = writer.ToArray();
        return viewer.Sent.Count(bunch => !bunch.PackageExports && bunch.PayloadBits == writer.Length && bunch.Payload.AsSpan(0, expected.Length).SequenceEqual(expected));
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
