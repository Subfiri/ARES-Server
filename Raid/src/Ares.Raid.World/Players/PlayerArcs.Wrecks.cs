using System.Globalization;
using Ares.Raid.Transport;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Players;

/// <summary>The searches of wrecks: this player's own (<see cref="PlayerWreckLoot"/>), and everyone's on the wrecks this client has.</summary>
internal sealed partial class PlayerArcs
{
    // Sounds of a wreck's search one bunch carries: more than a search makes, and far from filling a bunch.
    private const int MostSoundsAtOnce = 8;

    private PlayerWreckLoot _wrecks = new();

    /// <inheritdoc />
    /// <remarks>While the player lines up to a wreck to search it.</remarks>
    public bool HoldsFrames(IPlayerChannelsContext player) => _wrecks.Searching;

    /// <inheritdoc />
    public bool ClosesMenu(IPlayerChannelsContext player, InteractionRequest request) => _wrecks.ClosesMenu(request);

    /// <summary>Whether a request is a press while the player searches a wreck, which starts nothing.</summary>
    /// <param name="request">The request.</param>
    /// <returns>True when the request ends here.</returns>
    public bool KeepsBusy(InteractionRequest request) => _wrecks.Busy && (request.Request & PendulumInput.PressRequest) != 0;

    /// <inheritdoc />
    /// <remarks>Their search of a wreck ends.</remarks>
    public void Release(IPlayerChannelsContext player) => _wrecks.Release(player);

    /// <inheritdoc />
    /// <remarks>Its search of a wreck ends.</remarks>
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now)
    {
        if (!_wrecks.Release(player))
        {
            return InterruptionOutcome.Nothing;
        }

        player.ShownInteractionEvent(LastInteractionEvent.Failed);
        return InterruptionOutcome.Failed;
    }

    // The wreck's part whose search interaction this client has, when there is something inside.
    private (WorldArc Arc, int Part)? Wreck(IPlayerChannelsContext player, ulong interaction, bool logIgnored = false)
    {
        if (player.Raid.Arcs.ByWreckInteraction(interaction) is not { } wreck)
        {
            if (logIgnored && player.Raid.Arcs.IsWreckInteraction(interaction))
            {
                player.Raid.Arcs.DamageEvents.Add(new ArcDamageLogEntry(WorldArcs.WreckPressRejectedEventName, string.Create(CultureInfo.InvariantCulture,
                    $"player {player.Member.Id} interaction {interaction} ignored: not_searchable")));
            }

            return null;
        }

        if (_links.TryGet(wreck.Arc.Index, out ArcLink link) && link is { Stage: ActorChannelStage.Open, Searches.Length: > 0 } && link.Searches[wreck.Part] is not null)
        {
            return wreck;
        }

        if (!logIgnored)
        {
            return null;
        }

        string detail = _links.TryGet(wreck.Arc.Index, out ArcLink found)
            ? string.Create(CultureInfo.InvariantCulture, $"stage={found.Stage} death_sent={found.DeathSent} not_shown")
            : "no_link";
        player.Raid.Arcs.DamageEvents.Add(new ArcDamageLogEntry(WorldArcs.WreckPressRejectedEventName, string.Create(CultureInfo.InvariantCulture,
            $"player {player.Member.Id} arc {wreck.Arc.Class.EnemyType}#{wreck.Arc.Index} part {wreck.Part} ignored: {detail}")));
        return null;
    }

    private void ServiceWrecks(IPlayerChannelsContext player, ReliableSender sender, double now) =>
        _wrecks.Service(player, sender, now, arc =>
        {
            if (_links.TryGet(arc.Index, out ArcLink link) && link is { Stage: ActorChannelStage.Open, Searches.Length: > 0 })
            {
                _links.Set(arc.Index, SendSearch(player.Raid.Arcs, sender, arc, link));
            }
        });

    // The searches of an ARC's parts as this client shows them already once it has its death or saw them break off: what each
    // stands at, the sound playing, and where it is. Changes of the ones it had before are still to be sent.
    private static ArcLink WithSearch(WorldArcs arcs, WorldArc arc, ArcLink link, IReadOnlyList<int> parts)
    {
        bool first = link.Searches.Length == 0;
        ShownSearch?[] searches = first ? new ShownSearch?[WorldArcs.SearchedParts(arc)] : [.. link.Searches];
        foreach (int index in parts)
        {
            WreckPart part = new(arc.Index, index);
            IReadOnlyList<(ItemContainerSoundState State, double Volume)> sounds = arcs.WreckLoot?.Sounds(part) ?? [];
            searches[index] = new ShownSearch(arcs.WreckLoot?.ViewOf(part) ?? ArcWreckView.Untouched,
                sounds.Count == 0 || sounds[^1].State == ItemContainerSoundState.None ? sounds.Count : sounds.Count - 1, arcs.WreckLocation(arc, index));
        }

        return link with { Searches = searches, SearchesAt = first ? arcs.WreckLoot?.Changes(arc.Index) ?? 0 : link.SearchesAt };
    }

    // Sends what changed of a wreck's search since this client's last bunch of it: of the sounds, the latest ones, since any
    // number of searches may have passed while the client left a bunch unanswered.
    private static ArcLink SendSearch(WorldArcs arcs, ReliableSender sender, WorldArc arc, ArcLink link)
    {
        if (arcs.WreckLoot is not { } loot || loot.Changes(arc.Index) == link.SearchesAt)
        {
            return link;
        }

        for (int index = 0; index < link.Searches.Length; index++)
        {
            if (link.Searches[index] is not { } shown)
            {
                continue;
            }

            WreckPart part = new(arc.Index, index);
            ArcWreckView view = loot.ViewOf(part);
            IReadOnlyList<(ItemContainerSoundState State, double Volume)> sounds = loot.Sounds(part);
            if (view == shown.View && sounds.Count == shown.Sounds)
            {
                continue;
            }

            sender.Queue(arcs.WreckSearchBunch(arc, index, link.Channel, [.. sounds.Skip(Math.Max(shown.Sounds, sounds.Count - MostSoundsAtOnce))], view == shown.View ? null : view));

            // A new array: a copy of the link may still be used.
            ShownSearch?[] searches = [.. link.Searches];
            searches[index] = shown with { View = view, Sounds = sounds.Count };
            link = link with { Searches = searches };
        }

        return link with { SearchesAt = loot.Changes(arc.Index) };
    }

    // How a client shows the search of a part, how many of its sounds it heard, and where it has it.
    private readonly record struct ShownSearch(ArcWreckView View, int Sounds, Vector3D Place);
}
