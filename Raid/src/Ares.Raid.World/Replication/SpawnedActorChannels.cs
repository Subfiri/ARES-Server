using Ares.Raid.Transport;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Replication;

/// <summary>How clients get a kind of actors the server spawns, each with a state.</summary>
/// <typeparam name="TState">The state.</typeparam>
internal interface ISpawnedActors<in TState>
    where TState : struct, IEquatable<TState>
{
    /// <summary>Exports what the actors are spawned from. Each client gets it once.</summary>
    /// <returns>The bunches.</returns>
    IReadOnlyList<ChannelBunch> ExportBunches();

    /// <summary>Spawns an actor with its state.</summary>
    /// <param name="actor">Actor index.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="state">The state.</param>
    /// <returns>The bunch.</returns>
    ChannelBunch OpenBunch(int actor, int channel, int sequence, TState state);

    /// <summary>Names the components of an actor the client has spawned.</summary>
    /// <param name="actor">Actor index.</param>
    /// <returns>The bunch, or null for actors whose components have nothing to say.</returns>
    ChannelBunch? ComponentExportBunch(int actor) => null;

    /// <summary>Sends the components of an actor, once they are named.</summary>
    /// <param name="actor">Actor index.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="state">The state it was spawned with.</param>
    /// <returns>The bunch, or null for actors whose components have nothing to say.</returns>
    ChannelBunch? ComponentBunch(int actor, int channel, TState state) => null;

    /// <summary>Updates an open actor channel with what changed.</summary>
    /// <param name="actor">Actor index.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="shown">The state the client has.</param>
    /// <param name="state">The state now, another one.</param>
    /// <returns>The bunch, or null when nothing the client sees changed.</returns>
    ChannelBunch? UpdateBunch(int actor, int channel, TState shown, TState state);
}

/// <summary>
/// The channels of such actors on one connection. A client gets every actor there is, wherever it is, and loses it once it is
/// gone. When there are more actors than channels, the last ones wait for a free one.
/// </summary>
/// <typeparam name="TState">The state of an actor.</typeparam>
/// <param name="channels">The channels they share.</param>
internal sealed class SpawnedActorChannels<TState>(ChannelRange channels)
    where TState : struct, IEquatable<TState>
{
    // Actors whose names for their components may wait for the client at the same time. All names share the control channel, whose
    // queue has an end, and a client that takes long to load may have dozens of actors to get at once.
    private const int MaxNaming = 8;

    private readonly Dictionary<int, Link> _links = [];
    private readonly HashSet<int> _failed = [];
    private ReliableKey[]? _exports;

    /// <summary>Actors whose state this client has.</summary>
    public int Ready => _links.Values.Count(link => link.Stage == ActorChannelStage.Open);

    /// <summary>Whether the client has an actor and can use it.</summary>
    /// <param name="actor">Actor index.</param>
    /// <returns>True while it has.</returns>
    public bool Has(int actor) => !_failed.Contains(actor) && _links.TryGetValue(actor, out Link link) && link.Stage == ActorChannelStage.Open;

    /// <summary>Whether an actor has a channel, in whatever stage.</summary>
    /// <param name="actor">Actor index.</param>
    /// <returns>True while it has.</returns>
    public bool HasChannel(int actor) => _links.ContainsKey(actor);

    /// <summary>Whether the client refused an actor that is still there.</summary>
    /// <param name="actor">Actor index.</param>
    /// <returns>True when it did.</returns>
    public bool Refused(int actor) => _failed.Contains(actor);

    /// <summary>The same channels for a packet that may not be sent.</summary>
    /// <returns>The copy.</returns>
    public SpawnedActorChannels<TState> Copy()
    {
        SpawnedActorChannels<TState> copy = new(channels) { _exports = _exports };
        foreach ((int actor, Link link) in _links)
        {
            copy._links[actor] = link;
        }

        copy._failed.UnionWith(_failed);
        return copy;
    }

    /// <summary>The client could not open a channel: if it is an actor's, the client does without the actor.</summary>
    /// <param name="channel">Channel index.</param>
    /// <returns>Whether it is one of these channels.</returns>
    public bool Failed(int channel)
    {
        if (!channels.Contains(channel))
        {
            return false;
        }

        _failed.UnionWith(_links.Where(entry => entry.Value.Channel == channel).Select(entry => entry.Key));
        return true;
    }

    /// <summary>Closes the channels of the actors that are gone, for a family that no longer goes through those.</summary>
    /// <param name="sender">The connection's sender.</param>
    /// <param name="actors">How clients get the actors.</param>
    /// <param name="there">Indexes of the actors that are there.</param>
    public void CloseOthers(ReliableSender sender, ISpawnedActors<TState> actors, IReadOnlyList<int> there)
    {
        int[] gone = [.. _links.Keys.Where(actor => !there.Contains(actor))];
        foreach (int actor in gone)
        {
            Service(sender, actors, actor, null);
        }
    }

    /// <summary>Moves an actor's channel on by one step.</summary>
    /// <param name="sender">The connection's sender.</param>
    /// <param name="actors">How clients get the actors.</param>
    /// <param name="actor">Actor index.</param>
    /// <param name="state">Its state now, or null when it is gone.</param>
    public void Service(ReliableSender sender, ISpawnedActors<TState> actors, int actor, TState? state)
    {
        if (!_links.TryGetValue(actor, out Link link))
        {
            Spawn(sender, actors, actor, state);
            return;
        }

        // What follows on an open channel arrives in order, so a change does not wait for the last one: the client may need it
        // for what comes next, such as a container's id for its loot screen.
        if (link.Stage != ActorChannelStage.Open && sender.Pending(link.Key))
        {
            return;
        }

        switch (link.Stage)
        {
            case ActorChannelStage.Closing:
                _links.Remove(actor);
                return;
            case var _ when _failed.Contains(actor):
                if (state is null)
                {
                    _links.Remove(actor);
                }

                return;
            case var _ when state is null:
                link = link with { Stage = ActorChannelStage.Closing, Key = sender.Queue(Bunches.Close(link.Channel, Bunches.Destroyed)) };
                break;
            case var _ when _failed.Contains(actor) || (link.Stage == ActorChannelStage.Spawning && Naming(sender) >= MaxNaming):
                return;
            case ActorChannelStage.Spawning when actors.ComponentExportBunch(actor) is { } names:
                link = link with { Stage = ActorChannelStage.Naming, Key = sender.Queue(names) };
                break;
            case ActorChannelStage.Spawning:
                link = link with { Stage = ActorChannelStage.Open };
                break;
            case ActorChannelStage.Naming:
                // The components of the state the actor was spawned with; a later one follows as an update.
                link = link with
                {
                    Stage = ActorChannelStage.Open,
                    Key = actors.ComponentBunch(actor, link.Channel, link.Shown) is { } components ? sender.Queue(components) : link.Key,
                };
                break;
            case ActorChannelStage.Open when !state.Value.Equals(link.Shown):
                if (actors.UpdateBunch(actor, link.Channel, link.Shown, state.Value) is { } update)
                {
                    link = link with { Key = sender.Queue(update) };
                }

                link = link with { Shown = state.Value };
                break;
            default:
                return;
        }

        _links[actor] = link;
    }

    // Actors whose names the client has yet to confirm.
    private int Naming(ReliableSender sender) => _links.Values.Count(link => link.Stage == ActorChannelStage.Naming && sender.Pending(link.Key));

    // Opens a channel for an actor the client does not have, once it has what the actor is spawned from.
    private void Spawn(ReliableSender sender, ISpawnedActors<TState> actors, int actor, TState? state)
    {
        if (state is not { } now)
        {
            _failed.Remove(actor);
            return;
        }

        if (_failed.Contains(actor))
        {
            return;
        }

        _exports ??= [.. actors.ExportBunches().Select(sender.Queue)];
        if (Array.Exists(_exports, sender.Pending) || FreeChannel() is not { } channel)
        {
            return;
        }

        _links[actor] = new Link(ActorChannelStage.Spawning, channel, sender.Queue(actors.OpenBunch(actor, channel, sender.NextSequence(channel), now)), now);
    }

    private int? FreeChannel()
    {
        HashSet<int> taken = [.. _links.Values.Select(link => link.Channel)];
        for (int channel = channels.First; channel < channels.End; channel++)
        {
            if (!taken.Contains(channel))
            {
                return channel;
            }
        }

        return null;
    }

    // An actor on this connection: the bunch its stage waits for, and what the client has of it.
    private readonly record struct Link(ActorChannelStage Stage, int Channel, ReliableKey Key, TState Shown);
}
