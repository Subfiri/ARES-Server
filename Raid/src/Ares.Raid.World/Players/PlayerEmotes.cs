using Ares.Common.GameData;
using Ares.Structs.Game.Characters;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// A player's emotes as their own client plays them: the client picks an emote of the character's list or a selfie emote
/// by index (optionally after naming who its voice line answers), then activates the emote ability, which ends when the client
/// ends or cancels it or when the emote's duration runs out. The calls are taken as received and applied when the packet
/// commits; each activation and end is published on <see cref="RaidPlayer.Emote"/> for every client that shows the
/// character.
/// </summary>
internal sealed class PlayerEmotes
{
    // Emotes a client may start at once, and how many more per second over time: more than anybody picks and starts by hand.
    private const int MostAtOnce = 10;
    private const double PerSecond = 5;

    private RequestAllowance _allowance = new(MostAtOnce, 0);
    private List<EmoteCall> _calls = [];
    private List<PredictionKey> _confirmations = [];
    private EmoteDefinition? _selected;
    private EmoteQuickReplyState _quickReply;

    private enum EmoteCallKind
    {
        Select,
        SelectSelfie,
        QuickReply,
        Activate,
        End,
    }

    /// <summary>
    /// Calls taken that pointed outside the emotes of their list, or activated the ability with no emote picked or too soon
    /// after many others. The client gets no answer to the last.
    /// </summary>
    public int Rejected { get; private set; }

    /// <summary>A copy for speculative packet processing.</summary>
    /// <returns>The copy.</returns>
    public PlayerEmotes Copy()
    {
        PlayerEmotes copy = (PlayerEmotes)MemberwiseClone();
        copy._calls = [.. _calls];
        copy._confirmations = [.. _confirmations];
        return copy;
    }

    /// <summary>The client picked the emote at an index of the character's list (<c>Server_SetEmoteData</c>).</summary>
    /// <param name="index">The index.</param>
    public void Select(int index) => _calls.Add(new EmoteCall(EmoteCallKind.Select, index, EmoteQuickReplyState.None, PredictionKey.None));

    /// <summary>The client picked the emote at an index of the selfie emotes (<c>Server_SetSelfieEmoteData</c>).</summary>
    /// <param name="index">The index.</param>
    public void SelectSelfie(int index) => _calls.Add(new EmoteCall(EmoteCallKind.SelectSelfie, index, EmoteQuickReplyState.None, PredictionKey.None));

    /// <summary>
    /// The client named who the next emote's voice line answers (<c>Server_SetQuickreplyData</c>): an invalid reply
    /// answers nobody.
    /// </summary>
    /// <param name="valid">The reply data's <c>bIsValid</c>.</param>
    /// <param name="broadcast">Who the reply goes to.</param>
    public void QuickReply(bool valid, PingBroadcastType broadcast) => _calls.Add(new EmoteCall(EmoteCallKind.QuickReply, 0,
        !valid ? EmoteQuickReplyState.None : broadcast == PingBroadcastType.Squad ? EmoteQuickReplyState.Squad : EmoteQuickReplyState.Global, PredictionKey.None));

    /// <summary>The client activated the emote ability, predicting it under a key the server confirms.</summary>
    /// <param name="key">The activation's prediction key.</param>
    public void Activate(PredictionKey key) => _calls.Add(new EmoteCall(EmoteCallKind.Activate, 0, EmoteQuickReplyState.None, key));

    /// <summary>The client ended or cancelled the emote ability.</summary>
    public void End() => _calls.Add(new EmoteCall(EmoteCallKind.End, 0, EmoteQuickReplyState.None, PredictionKey.None));

    /// <summary>
    /// The prediction keys of the emote activations committed since the last call, which the client is to be told
    /// succeeded; every activation that was not one too many succeeds, also one that plays no emote.
    /// </summary>
    /// <returns>The keys, oldest first.</returns>
    public PredictionKey[] TakeConfirmations()
    {
        PredictionKey[] keys = [.. _confirmations];
        _confirmations.Clear();
        return keys;
    }

    /// <summary>
    /// Applies the calls taken since the last commit in order, then ends an emote whose duration ran out. Activations that
    /// come too fast after one another are left out: what all of them send would fill the connection. Any other activation
    /// plays the picked emote and flips the animation data's dirty flag; an emote without a duration ends as it starts
    /// (its animation plays on), any other one plays until it ends.
    /// </summary>
    /// <param name="member">The player, whose character's emote changes.</param>
    /// <param name="emotes">The character's list as its client has it; empty before the client was sent one.</param>
    /// <param name="selfies">The selfie emotes.</param>
    /// <param name="now">Raid clock.</param>
    /// <param name="worldSeconds">Raid world time at <paramref name="now"/>, in seconds.</param>
    public void Commit(RaidPlayer member, IReadOnlyList<EmoteDefinition> emotes, IReadOnlyList<EmoteDefinition> selfies, double now, double worldSeconds)
    {
        foreach (EmoteCall call in _calls)
        {
            PlayerEmote? current = member.Emote;
            if (call.Kind == EmoteCallKind.Activate)
            {
                if (!_allowance.Take(MostAtOnce, PerSecond, now, out _allowance))
                {
                    Rejected++;
                    continue;
                }

                _confirmations.Add(call.Key);
            }

            switch (call.Kind)
            {
                case EmoteCallKind.Select or EmoteCallKind.SelectSelfie:
                    _selected = (call.Kind == EmoteCallKind.Select ? emotes : selfies).ElementAtOrDefault(call.Index);
                    Rejected += _selected is null ? 1 : 0;
                    break;
                case EmoteCallKind.QuickReply:
                    _quickReply = call.QuickReply;
                    break;
                case EmoteCallKind.Activate when _selected is { } emote:
                    bool lasts = emote.HasDuration || emote.Synced;
                    member.PublishEmote(new PlayerEmote((current?.Activation ?? 0) + 1, emote, !(current?.DirtyFlag ?? false), worldSeconds, _quickReply,
                        lasts && emote is { Synced: false, Duration: > 0 } ? now + emote.Duration : null, lasts));
                    _quickReply = EmoteQuickReplyState.None;
                    break;
                case EmoteCallKind.Activate:
                    Rejected++;
                    break;
                case EmoteCallKind.End when current is { Active: true }:
                    member.PublishEmote(current with { Active = false });
                    break;
            }
        }

        _calls.Clear();
        if (member.Emote is { Active: true, EndsAt: { } endsAt } running && now >= endsAt)
        {
            member.PublishEmote(running with { Active = false });
        }
    }

    // One call the client made, in the order received.
    private readonly record struct EmoteCall(EmoteCallKind Kind, int Index, EmoteQuickReplyState QuickReply, PredictionKey Key);
}

/// <summary>A character's latest emote, as every client that shows the character plays it.</summary>
/// <param name="Activation">Counts the character's emote activations from 1.</param>
/// <param name="Emote">The emote.</param>
/// <param name="DirtyFlag">
/// The animation data's <c>bDirtyFlag</c>, flipped on every activation, so that a client sees a repeat of the same emote as
/// a change.
/// </param>
/// <param name="ServerTimeStamp">
/// Raid world time the emote started at, in seconds: clients drop a voice line older than a few seconds and pick its
/// variant from it.
/// </param>
/// <param name="QuickReply">Who the emote's voice line answers.</param>
/// <param name="EndsAt">Raid clock at which the emote ends by itself; null when only its player ends it.</param>
/// <param name="Active">Whether the emote still plays.</param>
public sealed record PlayerEmote(long Activation, EmoteDefinition Emote, bool DirtyFlag, double ServerTimeStamp, EmoteQuickReplyState QuickReply,
    double? EndsAt, bool Active);
