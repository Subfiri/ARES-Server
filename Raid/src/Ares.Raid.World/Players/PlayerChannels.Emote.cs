using Ares.Common.GameData;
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
/// and voice line data). An animation sequence is named to the client once, for its own character and the others: those
/// of the default list and the selfie emotes with the first character, those of the other emotes with the first
/// character that has one in its list.
/// </summary>
public sealed partial class PlayerChannels
{
    // Most animation sequences named in one bunch: each comes with its package, under long paths.
    private const int AnimationExportsPerBunch = 2;

    private PlayerEmotes _emotes = new();
    private ReliableKey[]? _animationKeys;
    private ReliableKey[]? _emoteKeys;
    // The bunch that named each animation sequence of the emotes outside the default list.
    private Dictionary<string, ReliableKey> _namedAnimations = new(StringComparer.Ordinal);
    // The character's list as last sent, the bunch it went in until that arrived, and the list the client has.
    private IReadOnlyList<EmoteDefinition>? _sentEmotes;
    private ReliableKey? _emoteListKey;
    private IReadOnlyList<EmoteDefinition> _clientEmotes = [];
    private bool _ownEmotesNamed;
    private long _emoteSent;

    /// <summary>Emotes the character played.</summary>
    public long EmoteActivations => _member.Emote?.Activation ?? 0;

    /// <summary>Emote calls that pointed outside the emotes of their list, or activated the emote ability with no emote picked or too soon after many others.</summary>
    public int RejectedEmoteCalls => _emotes.Rejected;

    /// <inheritdoc />
    ReliableKey[] IPlayerChannelsContext.ExportEmoteAnimations(ReliableSender sender) => ExportEmoteAnimations(sender);

    /// <inheritdoc />
    bool IPlayerChannelsContext.NameEmotes(ReliableSender sender, IEnumerable<EmoteDefinition> emotes) => NameEmotes(sender, emotes);

    // Queues the exports of the animation sequences every client is named the first time; returns their bunches.
    private ReliableKey[] ExportEmoteAnimations(ReliableSender sender) =>
        _animationKeys ??= [.. _raid.GameData.Emotes.Animations.Chunk(AnimationExportsPerBunch).Select(group => ExportAnimations(sender, group))];

    private ReliableKey ExportAnimations(ReliableSender sender, IEnumerable<string> paths) =>
        sender.Queue(Bunches.Exports(_raid.Imports.Exports, [.. paths.Select(path => _raid.Imports.Animations[path])]));

    // Queues the exports of the emotes' other animation sequences the client was not named yet, while names have room.
    private bool NameEmotes(ReliableSender sender, IEnumerable<EmoteDefinition> emotes)
    {
        string[] animations = [.. emotes.SelectMany(RaidEmotes.Sequences).Distinct(StringComparer.Ordinal).Except(_raid.GameData.Emotes.Animations, StringComparer.Ordinal)];
        foreach (string[] group in animations.Where(path => !_namedAnimations.ContainsKey(path)).Chunk(AnimationExportsPerBunch))
        {
            if (!HasRoomForNames(sender))
            {
                return false;
            }

            ReliableKey key = ExportAnimations(sender, group);
            foreach (string path in group)
            {
                _namedAnimations.Add(path, key);
            }
        }

        return !animations.Any(path => sender.Pending(_namedAnimations[path]));
    }

    // From the packet that says the client has the emote list sent last, its picks point into that list.
    private void AcknowledgeEmotes(ReliableSender sender)
    {
        if (_emoteListKey is { } key && !sender.Pending(key))
        {
            (_clientEmotes, _emoteListKey) = (_sentEmotes ?? [], null);
        }
    }

    // Calls on the character's emote component: the emote pick and the quick reply data are taken; other calls are counted.
    private void ReceiveEmoteCalls(ActorContentBlock content)
    {
        RpcCodec calls = _raid.State.Replication.Calls(_raid.State.Objects(_mapped));
        foreach ((NetField field, ActorFieldPayload payload) in calls.ReadFields(EmoteProtocol.ComponentClass, content, RpcDirection.Server))
        {
            try
            {
                switch (field.Name)
                {
                    // The second value of both picks is not understood; it is read and left.
                    case FunctionNames.ServerSetEmoteData:
                        _emotes.Select((int)calls.ReadParameters(field, payload)[PropertyNames.Index]!);
                        break;
                    case FunctionNames.ServerSetSelfieEmoteData:
                        _emotes.SelectSelfie((int)calls.ReadParameters(field, payload)[PropertyNames.Index]!);
                        break;
                    case FunctionNames.ServerSetQuickreplyData:
                        IReadOnlyDictionary<string, object?> reply = calls.ReadParameters(field, payload)[PropertyNames.NewData] as IReadOnlyDictionary<string, object?>
                            ?? throw new InvalidPacketException("Quick reply without its data");
                        _emotes.QuickReply(reply[PropertyNames.IsValid] as bool? ?? false, (PingBroadcastType)(reply[PropertyNames.BroadcastType] as ulong? ?? 0));
                        break;
                    default:
                        Count($"emote:{field.Name}");
                        break;
                }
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
    // sends it the character's emote list, and again when that changed and the last one arrived. After that, the client's emote activations are
    // confirmed together with the emote component's update for the newest emote, in one bunch on the character's channel;
    // the update follows later if the client does not have the emote's animation sequences yet.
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

        IReadOnlyList<EmoteDefinition> emotes = _member.Emotes;
        if (_emoteListKey is null && !ReferenceEquals(emotes, _sentEmotes))
        {
            _emoteListKey = sender.Queue(Bunches.Actor(ChannelLayout.Pawn, _raid.State.EmoteActions(_player, emotes).Write));
            (_sentEmotes, _ownEmotesNamed) = (emotes, false);
        }

        _ownEmotesNamed = _ownEmotesNamed || NameEmotes(sender, emotes);

        List<StableSubobjectContent> blocks = [.. _emotes.TakeConfirmations().Select(key => _raid.State.AbilityActivationConfirmed(_player, RaidEmotes.AbilityHandle, key))];
        if (_member.Emote is { } emote && emote.Activation != _emoteSent && NameEmotes(sender, [emote.Emote]))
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
