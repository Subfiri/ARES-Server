using System.Globalization;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Enemies;

/// <summary>
/// The wrecks as containers (<see cref="ArcWreckLoot"/>). A dead ARC's blackboard names the container of its searched part
/// (<see cref="ArcDebrisContainers"/>), which the client's search interaction opens; the interaction shows the search to
/// every client that has the wreck, and the ARC's item container (<see cref="ArcItemContainer"/>) plays its sound. Any ARC
/// whose blackboard has the variable can be searched, by the part its class names; a large one by several, each with a
/// container and an interaction of its own. One of these that breaks can be searched at once, where it falls, while its ARC
/// lives on: the client makes its interaction when it sees it break. What only came down with a part that broke, such as
/// the armor on a leg, waits until it breaks too or the ARC dies.
/// </summary>
public sealed partial class WorldArcs
{
    // The item container component takes the last id of an ARC's range, past its part interactions.
    internal const ulong ItemContainerOffset = GuidStride - 2;

    /// <summary>Event name logged when a wreck search press is dropped or refused.</summary>
    public const string WreckPressRejectedEventName = "raid_arc_wreck_press_rejected";

    /// <summary>Event name logged when a player opens a part of a wreck.</summary>
    public const string WreckOpenedEventName = "raid_arc_wreck_opened";

    /// <summary>What the wrecks hold; without it, wrecks cannot be searched.</summary>
    public ArcWreckLoot? WreckLoot { get; init; }

    /// <summary>Logs that a player opened a part of a wreck, with what killed the ARC.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="index">Which of its searched parts.</param>
    /// <param name="member">The player's number in the raid.</param>
    /// <param name="distance">How far the player stands from the part, in centimetres.</param>
    internal void LogWreckOpened(WorldArc arc, int index, long member, double distance) =>
        DamageEvents.Add(new ArcDamageLogEntry(WreckOpenedEventName, string.Create(CultureInfo.InvariantCulture,
            $"player {member} {Describe(arc)} part {SearchedPartId(arc, index)} distance {distance:0} cause {_motions[arc.Index].DiedOf?.ToString() ?? "alive"}")));

    /// <summary>A part of an ARC's wreck players search.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="index">Which of them.</param>
    /// <returns>The part id.</returns>
    public int SearchedPartId(WorldArc arc, int index = 0)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return index > 0 ? arc.Class.OtherSearchedParts[index - 1] : arc.Class.SearchedPart?.PartId ?? _motions[arc.Index].Health?.Model.FramePartId ?? 0;
    }

    /// <summary>How many parts of an ARC's wreck players search.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The number, at least one.</returns>
    public static int SearchedParts(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return 1 + arc.Class.OtherSearchedParts.Count;
    }

    /// <summary>Whether an ARC is a wreck with something inside.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>True from its death until all of it is left empty or gone.</returns>
    public bool WreckSearchable(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return IsWreck(arc) && Searchable(arc);
    }

    /// <summary>Whether a part of an ARC has something inside: one of a wreck, or one that broke off an ARC that lives on.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="index">Which of its searched parts.</param>
    /// <returns>True until it is left empty or gone.</returns>
    public bool PartSearchable(WorldArc arc, int index)
    {
        ArgumentNullException.ThrowIfNull(arc);
        WreckPart part = new(arc.Index, index);
        return WreckLoot?.Holds(part) == true && !WreckLoot.Emptied(part) && Searchable(arc);
    }

    /// <summary>
    /// The searched parts of an ARC whose search a client is shown: all of a wreck but those left empty before the ARC died,
    /// which are gone for clients, or those that broke off an ARC that lives on.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>Which of its searched parts.</returns>
    public IReadOnlyList<int> ShownParts(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        if (IsWreck(arc))
        {
            return [.. Enumerable.Range(0, SearchedParts(arc)).Where(index => WreckLoot?.EmptiedBeforeDeath(new WreckPart(arc.Index, index)) != true)];
        }

        return WreckLoot?.Holds(arc.Index) == true ? [.. Enumerable.Range(0, SearchedParts(arc)).Where(index => PartSearchable(arc, index))] : [];
    }

    /// <summary>Whether an ARC is a wreck that was left empty, which goes soon and reaches no client that lacks it.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>True once it is empty and closed.</returns>
    public bool WreckEmptied(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return WreckLoot?.Emptied(arc.Index) == true;
    }

    /// <summary>Whether an object id belongs to an ARC's wreck search interaction (even if not currently searchable).</summary>
    /// <param name="interaction">Object id of the interaction.</param>
    /// <returns>True when the id matches a part interaction of a spawned ARC.</returns>
    public bool IsWreckInteraction(ulong interaction)
    {
        if (interaction < FirstGuid || (interaction - FirstGuid) / GuidStride is var index && index >= (ulong)_arcs.Count)
        {
            return false;
        }

        WorldArc arc = _arcs[(int)index];
        for (int part = 0; part < SearchedParts(arc); part++)
        {
            if (arc.PartInteraction(part) == interaction)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The ARC and its part whose search interaction this is.</summary>
    /// <param name="interaction">Object id of the interaction.</param>
    /// <returns>The ARC and which of its searched parts, or null when it is none with something inside (<see cref="PartSearchable"/>).</returns>
    public (WorldArc Arc, int Part)? ByWreckInteraction(ulong interaction)
    {
        if (interaction < FirstGuid || (interaction - FirstGuid) / GuidStride is var index && index >= (ulong)_arcs.Count)
        {
            return null;
        }

        WorldArc arc = _arcs[(int)index];
        for (int part = 0; part < SearchedParts(arc); part++)
        {
            if (arc.PartInteraction(part) == interaction)
            {
                return PartSearchable(arc, part) ? (arc, part) : null;
            }
        }

        return null;
    }

    /// <summary>
    /// The blackboard state an ARC's death carries: its state, all its searched parts still there but those that were left
    /// empty before. The client creates no search interaction for a part that is gone, so any other leaves only after the death.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The slots by index.</returns>
    public IReadOnlyDictionary<int, PendulumSlot> DeathState(WorldArc arc) => StateWith(arc, partsRemoved: false);

    /// <summary>The search of a wreck's part as its clients see it: its sounds, then its interaction.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="index">Which of its searched parts.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sounds">The sounds the client has not heard, oldest first, with their volume.</param>
    /// <param name="view">The interaction to show, or null when the client has it.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch WreckSearchBunch(WorldArc arc, int index, int channel, IReadOnlyList<(ItemContainerSoundState State, double Volume)> sounds, ArcWreckView? view)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArgumentNullException.ThrowIfNull(sounds);
        int part = SearchedPartId(arc, index);
        ActorContentBlock? interaction = view is { } shown ? _replication.Encode(Arcs.PartInteractionClass, SearchValues(shown)) : null;
        return Bunches.Actor(channel, writer =>
        {
            foreach ((ItemContainerSoundState sound, double volume) in sounds)
            {
                new StableSubobjectContent(arc.ItemContainer, ArcItemContainer.SoundBlock(sound, arc.Guid, part, volume)).Write(writer);
            }

            if (interaction is not null)
            {
                new StableSubobjectContent(arc.PartInteraction(index), interaction).Write(writer);
            }
        });
    }

    // What a search shows on the interaction. Once a wreck has been opened, its next search has no delay and no animation.
    private static Dictionary<string, object?> SearchValues(ArcWreckView view)
    {
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.CurrentInteractionState] = (ulong)view.State,
        };
        if (view.FirstOpenedAt is not { } first)
        {
            return values;
        }

        values[PropertyNames.InteractionServerHoldStartedTime] = view.OpenedAt ?? LootInteractions.NoHoldStartedTime;
        values[PropertyNames.HasBeenOpened] = true;
        values[PropertyNames.FirstOpenedServerTime] = first;
        values[PropertyNames.UseAnimationContainer] = false;
        if (view.Searched)
        {
            values[PropertyNames.UseWaitDelayForAnimationNonLocal] = false;
        }

        return values;
    }

    // The debris service's variable in the ARC's blackboard, or null when its class has none.
    private static PendulumVariable? DebrisService(WorldArc arc) =>
        arc.Class.Blackboard.InitialState.FirstOrDefault(variable => ArcDebrisContainers.Describes(variable.DescriptorId));

    // Whether an ARC has something inside, dead or not.
    private bool Searchable(WorldArc arc) =>
        WreckLoot is { Settings.Enabled: true } && !_arcs[arc.Index].Destroyed && DebrisService(arc) is not null && !WreckLoot.Emptied(arc.Index);

    // What broke of the searched parts of a large ARC that lives on can be searched from now on.
    private void LoseParts(WorldArc arc, ArcHealth health)
    {
        for (int index = 0; index < SearchedParts(arc) && arc.Class.OtherSearchedParts.Count > 0; index++)
        {
            if (health.IsBroken(SearchedPartId(arc, index)))
            {
                WreckLoot?.CameOff(new WreckPart(arc.Index, index), arc.Class.EnemyType);
            }
        }
    }

    // The variables an ARC fills its own way: those of its kind, and the containers of what can be searched of it.
    private IReadOnlyDictionary<int, IReadOnlyList<PendulumValue>>? OwnSlots(WorldArc arc, bool partsRemoved = true)
    {
        IReadOnlyList<int> gone = PartsLeftEmpty(arc, beforeDeath: !partsRemoved);
        IReadOnlyDictionary<int, IReadOnlyList<PendulumValue>>? own = Own(arc, gone);
        if (WreckLoot is not { Settings.Enabled: true } loot || !loot.Holds(arc.Index) || DebrisService(arc) is not { } service)
        {
            return own;
        }

        ArcDebrisContainers containers = new(gone,
            [.. Enumerable.Range(0, SearchedParts(arc)).Where(index => loot.Holds(new WreckPart(arc.Index, index))).Select(index => SearchedPartId(arc, index)).Select(part => new ArcDebrisContainer(ArcWreckLoot.ContainerId(arc.Index, part), part))]);
        return new Dictionary<int, IReadOnlyList<PendulumValue>>(own ?? new Dictionary<int, IReadOnlyList<PendulumValue>>())
        {
            [service.Slot] = [.. service.Values, .. containers.Values(service.DescriptorId)],
        };
    }

    // The searched parts of an ARC that were left empty, by now or before its death.
    private int[] PartsLeftEmpty(WorldArc arc, bool beforeDeath) => WreckLoot is not { } loot || !loot.Holds(arc.Index) ? []
        : [.. Enumerable.Range(0, SearchedParts(arc)).Select(index => (Part: new WreckPart(arc.Index, index), Id: SearchedPartId(arc, index)))
            .Where(searched => beforeDeath ? loot.EmptiedBeforeDeath(searched.Part) : loot.Emptied(searched.Part)).Select(searched => searched.Id)];

    // The emptied wrecks that are due go.
    private void RemoveEmptiedWrecks(double now)
    {
        foreach (int index in WreckLoot?.TakeRemovals(now) ?? [])
        {
            _arcs[index] = _arcs[index] with { Destroyed = true };
        }
    }
}
