using System.Diagnostics.CodeAnalysis;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A panel with an Emperor Beacon as all clients see it.</summary>
/// <param name="State">What it is doing.</param>
/// <param name="OpenedAt">Server world time it opened, or null while it is shut.</param>
/// <param name="Container">What is inside.</param>
/// <param name="Opens">Whether the raid opens the panels at all.</param>
public readonly record struct BeaconPanelView(BeaconPanelState State, double? OpenedAt, SharedContainerState Container, bool Opens)
{
    /// <summary>
    /// Whether the map shows it: in a raid that opens the panels, also while it is shut, for which clients have another icon.
    /// </summary>
    public bool OnMap => Opens;

    /// <summary>Whether the compass shows it to raiders near it: from the moment its lid moves up until it is shut.</summary>
    public bool OnCompass => State is BeaconPanelState.Opening or BeaconPanelState.Open;
}

/// <summary>
/// The panels with an Emperor Beacon of one raid, shared by its connections. Under their condition each group opens one of its
/// panels after a while, a beacon inside, and shuts it again once its time is over or it is empty. Then the group waits for the
/// next one. In any other raid all of them stay shut.
/// </summary>
public sealed class BeaconPanelStates
{
    // Keeps what is drawn here apart from the raid's other draws.
    private const int Salt = 0x456D7072;

    private readonly bool _shutsWhenEmptied;
    private readonly Func<BeaconContainer, Vector3D, Random, IReadOnlyList<ContainerItem?>> _fill;
    private readonly Random _random;
    private readonly Panel[] _panels;
    private readonly Group[] _groups;
    private readonly Queue<BeaconPanel> _opening = [];
    private readonly Queue<BeaconPanel> _closing = [];

    private BeaconPanelStates(BeaconPanels design, bool opens, bool shutsWhenEmptied, int seed, Func<BeaconContainer, Vector3D, Random, IReadOnlyList<ContainerItem?>> fill)
    {
        Design = design;
        Opens = opens;
        _shutsWhenEmptied = shutsWhenEmptied;
        _fill = fill;
        _random = new Random(seed ^ Salt);
        _panels = [.. design.Panels.Select(panel => new Panel(panel))];
        _groups = [.. _panels.GroupBy(panel => panel.Design.Group, StringComparer.Ordinal).Select(group => new Group([.. group]))];
    }

    /// <summary>What the map says about the panels.</summary>
    public BeaconPanels Design { get; }

    /// <summary>Whether the raid opens them, one after another; in any other raid they stay shut.</summary>
    public bool Opens { get; }

    /// <summary>Number of panels.</summary>
    public int Count => _panels.Length;

    /// <summary>The panels of a raid.</summary>
    /// <param name="panels">Those of the map, or null when it has none.</param>
    /// <param name="activeDataLayers">The raid's active data layers.</param>
    /// <param name="shutsWhenEmptied">Whether a panel shuts as soon as it is empty and nobody is at it.</param>
    /// <param name="seed">The raid's seed.</param>
    /// <param name="fill">Draws what is in a panel at a place.</param>
    /// <returns>The panels, which stay shut without their data layer; null on a map that has none.</returns>
    public static BeaconPanelStates? Of(BeaconPanels? panels, IReadOnlyCollection<string> activeDataLayers, bool shutsWhenEmptied, int seed,
        Func<BeaconContainer, Vector3D, Random, IReadOnlyList<ContainerItem?>> fill)
    {
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        ArgumentNullException.ThrowIfNull(fill);
        return panels is null ? null : new BeaconPanelStates(panels, panels.DataLayer is not { } layer || activeDataLayers.Contains(layer), shutsWhenEmptied, seed, fill);
    }

    /// <summary>A panel as it is now.</summary>
    /// <param name="panel">Panel index.</param>
    /// <returns>The panel.</returns>
    public BeaconPanelView Get(int panel) => new(_panels[panel].State, _panels[panel].OpenedAt, _panels[panel].Container.State, Opens);

    /// <summary>What is in a panel.</summary>
    /// <param name="panel">Panel index.</param>
    /// <returns>Its slots.</returns>
    public IReadOnlyList<ContainerItem?> Items(int panel) => _panels[panel].Container.Items;

    /// <summary>Opens and shuts the panels that are due. Call it every tick once the raid has started.</summary>
    /// <param name="world">Server world time.</param>
    public void Advance(double world)
    {
        if (!Opens || !double.IsFinite(world))
        {
            return;
        }

        foreach (Group group in _groups)
        {
            group.NextAt ??= world + Wait();
            if (group.Current is { State: BeaconPanelState.Open, Container: { Empty: true, State.Player: null } } && _shutsWhenEmptied)
            {
                group.NextAt = Math.Min(group.NextAt.Value, world);
            }

            while (group.NextAt is { } at && world >= at)
            {
                Step(group, at);
            }
        }
    }

    /// <summary>A raider starts to search an open panel nobody else is at.</summary>
    /// <param name="panel">Panel index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="holdStartsAt">Server world time their hold starts.</param>
    /// <param name="volume">How loud they search.</param>
    /// <returns>False when they can't.</returns>
    public bool TrySearch(int panel, long player, double holdStartsAt, double volume) =>
        double.IsFinite(holdStartsAt) && double.IsFinite(volume)
        && _panels[panel].State == BeaconPanelState.Open
        && _panels[panel].Container.TrySearch(player, holdStartsAt, volume);

    /// <summary>Whether a raider is at a panel: false from the moment it shuts on them.</summary>
    /// <param name="panel">Panel index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <returns>True while they are.</returns>
    public bool Searches(int panel, long player) => _panels[panel].Container.State.Player == player;

    /// <summary>The raider who is at a panel looks inside.</summary>
    /// <param name="panel">Panel index.</param>
    /// <param name="world">Server world time.</param>
    public void LookInside(int panel, double world) => _panels[panel].Container.LookInside(world);

    /// <summary>Keeps what a raider left in the panel they are at. What they left in one that shut on them is gone.</summary>
    /// <param name="panel">Panel index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="items">Its slots.</param>
    public void Store(int panel, long player, IReadOnlyList<ContainerItem?> items)
    {
        if (Searches(panel, player))
        {
            _panels[panel].Container.Store(items);
        }
    }

    /// <summary>Sets the sound a panel makes while someone is at it.</summary>
    /// <param name="panel">Panel index.</param>
    /// <param name="sound">The sound.</param>
    public void SetSound(int panel, ItemContainerSoundState sound) => _panels[panel].Container.SetSound(sound);

    /// <summary>A raider lets go of a panel.</summary>
    /// <param name="panel">Panel index.</param>
    /// <param name="player">User id of the raider.</param>
    public void Release(int panel, long player) => _panels[panel].Container.Release(player);

    /// <summary>A raider lets go of every panel they are at.</summary>
    /// <param name="player">User id of the raider.</param>
    public void ReleaseAll(long player) => Array.ForEach(_panels, panel => panel.Container.Release(player));

    /// <summary>Takes the oldest panel whose lid started to open and that nobody took yet.</summary>
    /// <param name="panel">The panel.</param>
    /// <returns>False when there is none.</returns>
    public bool TryTakeOpening([NotNullWhen(true)] out BeaconPanel? panel) => _opening.TryDequeue(out panel);

    /// <summary>Takes the oldest panel whose lid started to shut and that nobody took yet.</summary>
    /// <param name="panel">The panel.</param>
    /// <returns>False when there is none.</returns>
    public bool TryTakeClosing([NotNullWhen(true)] out BeaconPanel? panel) => _closing.TryDequeue(out panel);

    private double Wait() => Design.ShortestWaitSeconds + (_random.NextDouble() * (Design.LongestWaitSeconds - Design.ShortestWaitSeconds));

    // The next thing a group does: it opens another panel, whose lid moves up first, or shuts the open one.
    private void Step(Group group, double at)
    {
        switch (group.Current)
        {
            case null:
                Panel next = Draw(group);
                next.State = BeaconPanelState.Opening;
                next.Container.Refill(_fill(Design.Container, next.Design.Location, _random));
                group.Current = next;
                group.NextAt = at + Design.OpeningSeconds;
                _opening.Enqueue(next.Design);
                break;
            case { State: BeaconPanelState.Opening } opening:
                (opening.State, opening.OpenedAt) = (BeaconPanelState.Open, at);
                group.NextAt = at + Design.OpenSeconds;
                break;
            case { } open:
                (open.State, open.OpenedAt) = (BeaconPanelState.Closed, null);
                open.Container.Refill([]);
                (group.Last, group.Current) = (open, null);
                group.NextAt = at + Wait();
                _closing.Enqueue(open.Design);
                break;
        }
    }

    // Any panel of a group but the one it opened last, if there is another.
    private Panel Draw(Group group)
    {
        Panel[] others = [.. group.Panels.Where(panel => panel != group.Last)];
        return others.Length == 0 ? group.Panels[0] : others[_random.Next(others.Length)];
    }

    private sealed class Panel(BeaconPanel design)
    {
        public BeaconPanel Design { get; } = design;

        public BeaconPanelState State { get; set; } = BeaconPanelState.Closed;

        public double? OpenedAt { get; set; }

        public SharedContainer Container { get; } = new([]);
    }

    // The panels one after another of which is open: the one that is open or opening, the one before it, and when the group
    // does its next thing (server world time).
    private sealed class Group(Panel[] panels)
    {
        public Panel[] Panels { get; } = panels;

        public Panel? Current { get; set; }

        public Panel? Last { get; set; }

        public double? NextAt { get; set; }
    }
}
