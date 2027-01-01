using Ares.Raid.Transport;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The character's emotes on its own client: the client's emote calls (the pick on the emote component, named by path
/// until the server names the component, and the emote ability's activation, end and cancel on the ability system), the
/// character's emote list, and for each activation its confirmation with the emote component's update (the animation
/// and voice line data). The emotes' animation sequences are named to the client once, for its own character and the
/// others.
/// </summary>
public sealed partial class PlayerChannels
{
    // Most animation sequences named in one bunch: each comes with its package, under long paths.
    private const int AnimationExportsPerBunch = 2;

    private PlayerEmotes _emotes = new();
    private ReliableKey[]? _animationKeys;
    private ReliableKey[]? _emoteKeys;
    private bool _emoteListSent;
    private long _emoteSent;

    /// <summary>Emotes the character played.</summary>
    public long EmoteActivations => _member.Emote?.Activation ?? 0;

    /// <summary>Emote calls that pointed outside the character's emote list, or activated the emote ability with no emote picked.</summary>
    public int RejectedEmoteCalls => _emotes.Rejected;

    /// <inheritdoc />
    ReliableKey[] IPlayerChannelsContext.ExportEmoteAnimations(ReliableSender sender) => ExportEmoteAnimations(sender);

    // Queues the exports of the emotes' animation sequences the first time; returns their bunches.
    private ReliableKey[] ExportEmoteAnimations(ReliableSender sender)
    {
        WorldImports imports = _raid.Imports;
        return _animationKeys ??= [.. imports.Animations.Values.Chunk(AnimationExportsPerBunch).Select(group => sender.Queue(Bunches.Exports(imports.Exports, group)))];
    }

    // Calls on the character's emote component: the emote pick and the quick reply data are taken; other calls are counted.
    private void ReceiveEmoteCalls(ActorContentBlock content)
    {
        RpcCodec calls = _raid.State.Replication.Calls(_raid.State.Objects(_mapped));
        foreach ((NetField field, ActorFieldPayload payload) in calls.ReadFields(EmoteProtocol.ComponentClass, content, RpcDirection.Server))
        {
            if (field.Name is not (FunctionNames.ServerSetEmoteData or FunctionNames.ServerSetSelfieEmoteData or FunctionNames.ServerSetQuickreplyData))
            {
                Count($"emote:{field.Name}");
                continue;
            }

            try
            {
                if (field.Name == FunctionNames.ServerSetEmoteData)
                {
                    // The call's second value is not understood; it is read and left.
                    _emotes.Select((int)calls.ReadParameters(field, payload)[PropertyNames.Index]!);
                    continue;
                }

                if (field.Name == FunctionNames.ServerSetSelfieEmoteData)
                {
                    _emotes.SelectSelfie((int)calls.ReadParameters(field, payload)[PropertyNames.Index]!);
                    continue;
                }

                IReadOnlyDictionary<string, object?> reply = calls.ReadParameters(field, payload)[PropertyNames.NewData] as IReadOnlyDictionary<string, object?>
                    ?? throw new InvalidPacketException("Quick reply without its data");
                _emotes.QuickReply(reply[PropertyNames.IsValid] as bool? ?? false, (PingBroadcastType)(reply[PropertyNames.BroadcastType] as ulong? ?? 0));
            }
            catch (InvalidPacketException)
            {
                // Skipped, not thrown: the call's bunch is reliable, so failing the packet makes the client resend it
                // forever and stalls its connection. The counted name keeps the call's bits for decoding it later.
                Count($"emote:undecodable {field.Name} {payload.PayloadBits}b {Convert.ToHexString(payload.Payload)}");
            }
        }
    }

    // Calls on the character's ability system: the emote ability's activation, end and cancel are taken; the other
    // abilities' calls are counted.
    private void ReceiveAbilityCalls(ActorContentBlock content)
    {
        RpcCodec calls = _raid.State.Replication.Calls(_raid.State.Objects(_mapped));
        foreach ((NetField field, ActorFieldPayload payload) in calls.ReadFields(CharacterDefaults.AbilitySystem.Class, content, RpcDirection.Server))
        {
            string name = field.Name;
            bool activation = name is FunctionNames.ServerTryActivateAbility or FunctionNames.ServerTryActivateAbilityWithEventData;
            bool emote = (activation || name is FunctionNames.ServerEndAbility or FunctionNames.ServerCancelAbility)
                && AbilityCallHandle.Read(payload) == RaidEmotes.AbilityHandle;
            if (!emote)
            {
                Count(name);
            }
            else if (activation)
            {
                _emotes.Activate(AbilityCallHandle.ReadActivationKey(payload));
            }
            else
            {
                _emotes.End();
            }
        }
    }

    // Names the emote component and the emotes' animation sequences to the client once its abilities are granted, then
    // sends it the character's emote list. After that, the client's emote activations are confirmed together with the
    // emote component's update for the newest emote, in one bunch on the character's channel.
    private void ServiceEmote(ReliableSender sender)
    {
        if (!_abilitiesGranted || (_emoteKeys?.Any(sender.Pending) ?? false))
        {
            return;
        }

        if (_emoteKeys is null)
        {
            (ObjectExports exports, ulong root) = _raid.State.EmoteExports(_player);
            _emoteKeys = [sender.Queue(Bunches.Exports(exports, [root])), .. ExportEmoteAnimations(sender)];
            return;
        }

        if (!_emoteListSent)
        {
            sender.Queue(Bunches.Actor(ChannelLayout.Pawn, _raid.State.EmoteActions(_player, _raid.GameData.Emotes.List).Write));
            _emoteListSent = true;
        }

        List<StableSubobjectContent> blocks = [.. _emotes.TakeConfirmations().Select(key => _raid.State.AbilityActivationConfirmed(_player, RaidEmotes.AbilityHandle, key))];
        if (_member.Emote is { } emote && emote.Activation != _emoteSent)
        {
            blocks.Add(_raid.State.EmoteContent(_player, emote));
            _emoteSent = emote.Activation;
        }

        if (blocks.Count != 0)
        {
            sender.Queue(Bunches.Actor(ChannelLayout.Pawn, writer => blocks.ForEach(block => block.Write(writer))));
        }
    }
}
