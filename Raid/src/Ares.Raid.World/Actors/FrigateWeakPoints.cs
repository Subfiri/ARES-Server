using System.Globalization;
using Ares.Common.Maps;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>What clients get of a weak point aboard the Frigate over its own channel.</summary>
/// <param name="Hidden">Whether nobody sees it yet.</param>
/// <param name="Activated">Whether it got the power it was hidden without.</param>
/// <param name="Destroyed">Whether it is destroyed: clients then hide it, let everything through it, and turn off its light at the door it is of.</param>
public readonly record struct FrigateWeakPointView(bool Hidden, bool Activated, bool Destroyed);

/// <summary>
/// The weak points aboard the Frigate that open something, and the panels they open, in one raid. A panel opens for good once
/// its one weak point is destroyed; that the power of the weak point has it do so is inferred. A sealed door waits for all of
/// its own (<see cref="FrigateDoors.DestroyWeakPoint"/>). Those that start hidden are in the way but take no damage until
/// something reveals them (<see cref="Reveal"/>); nothing does so far. Those of the fans are left out, as nothing stops a fan yet.
/// </summary>
public sealed class FrigateWeakPoints : IArrivalParts
{
    private readonly double[] _health;
    private readonly bool[] _hidden;
    private readonly FrigatePanel[] _panels;

    // Server world time each panel started to open, and what it shows since.
    private readonly double[] _openedAt;
    private readonly MovablePlatformState[] _panelStates;

    // Whether the bodies of a panel are where it is once it is open.
    private readonly bool[] _aside;

    // Index of each part's owner by the name its bodies have: the weak points, then the panels.
    private readonly Dictionary<string, int> _parts = new(StringComparer.Ordinal);
    private readonly List<(int Index, DoorPartKind Kind)> _gone = [];
    private readonly Action<string, MovablePlatformState> _showPanel;

    /// <summary>Creates those of a ship on which nothing has happened yet.</summary>
    /// <param name="design">What is aboard.</param>
    /// <param name="inWorld">Where a place aboard is in the world (<see cref="RoundFrigate.InWorld(Vector3D)"/>).</param>
    /// <param name="showPanel">Called with the actor's name and the new state of each panel that changed.</param>
    public FrigateWeakPoints(FrigateDevices design, Func<Vector3D, Vector3D> inWorld, Action<string, MovablePlatformState> showPanel)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(inWorld);
        _showPanel = showPanel ?? throw new ArgumentNullException(nameof(showPanel));
        Design = InRaid(design);
        Places = [.. Design.Select(point => inWorld(point.Location))];
        _health = [.. Design.Select(point => point.Health)];
        _hidden = [.. Design.Select(point => point.StartsHidden)];
        _panels = [.. design.Panels ?? []];
        _openedAt = new double[_panels.Length];
        _panelStates = new MovablePlatformState[_panels.Length];
        _aside = new bool[_panels.Length];
        foreach (string part in Design.Select(point => point.Actor).Concat(_panels.Select(panel => panel.Actor)))
        {
            _parts.Add(part, _parts.Count);
        }
    }

    /// <summary>The weak points a raid has, by index: all that open something.</summary>
    public IReadOnlyList<FrigateWeakPoint> Design { get; }

    /// <summary>Where each is, in world centimetres.</summary>
    public IReadOnlyList<Vector3D> Places { get; }

    /// <summary>The weak points of a ship that raids have, in the order of their indices.</summary>
    /// <param name="design">What is aboard.</param>
    /// <returns>The weak points; none with game data that does not hold them.</returns>
    internal static IReadOnlyList<FrigateWeakPoint> InRaid(FrigateDevices design) => [.. (design.WeakPoints ?? []).Where(point => point.Opens is not null)];

    /// <summary>What clients get of a weak point now.</summary>
    /// <param name="point">Its index.</param>
    /// <returns>The view.</returns>
    public FrigateWeakPointView View(int point) => new(_hidden[point], Design[point].StartsHidden && !_hidden[point], _health[point] <= 0);

    /// <summary>The damage a weak point still takes until it is destroyed.</summary>
    /// <param name="point">Its index.</param>
    /// <returns>The damage; 0 once it is.</returns>
    public double Health(int point) => _health[point];

    /// <summary>What a panel shows.</summary>
    /// <param name="actor">Its actor's name.</param>
    /// <returns>The state, or null for another actor.</returns>
    public MovablePlatformState? Panel(string actor) => PanelOf(actor) is { } panel ? _panelStates[panel] : null;

    /// <summary>Whether something can damage a weak point now.</summary>
    /// <param name="point">Its index.</param>
    /// <returns>True while it shows and is not destroyed.</returns>
    public bool Vulnerable(int point) => !_hidden[point] && _health[point] > 0;

    /// <summary>Shows a weak point that started hidden: from now on it can be destroyed.</summary>
    /// <param name="point">Its index.</param>
    public void Reveal(int point) => _hidden[point] = false;

    /// <summary>Something damages a weak point. The panel it is of starts to open with its end.</summary>
    /// <param name="point">Its index.</param>
    /// <param name="amount">The damage.</param>
    /// <param name="world">Server world time.</param>
    /// <returns>Whether this destroyed it.</returns>
    public bool Hurt(int point, double amount, double world)
    {
        if (!Vulnerable(point) || !(amount > 0))
        {
            return false;
        }

        _health[point] = Math.Max(0, _health[point] - amount);
        if (_health[point] > 0)
        {
            return false;
        }

        _gone.Add((point, DoorPartKind.Breakable));
        if (PanelOf(Design[point].Opens!) is not { } panel)
        {
            return true;
        }

        _openedAt[panel] = world;
        Show(panel, MovablePlatformState.MovingToEnd);
        return true;
    }

    /// <summary>Moves the panels on that open: their bodies are out of the way from halfway on, as those of doors. Call it every tick.</summary>
    /// <param name="world">Server world time.</param>
    public void Advance(double world)
    {
        for (int panel = 0; panel < _panels.Length; panel++)
        {
            if (_panelStates[panel] != MovablePlatformState.MovingToEnd)
            {
                continue;
            }

            double since = world - _openedAt[panel];
            if (!_aside[panel] && since >= _panels[panel].OpeningSeconds / 2)
            {
                _aside[panel] = true;
                _gone.Add((Design.Count + panel, DoorPartKind.ClosedLeaf));
            }

            if (since >= _panels[panel].OpeningSeconds)
            {
                Show(panel, MovablePlatformState.End);
            }
        }
    }

    /// <summary>What happened to them so far, for the log.</summary>
    /// <returns>The text: how many panels opened, and the weak points that took damage with what they have left.</returns>
    public string Describe() => string.Create(CultureInfo.InvariantCulture, $"panels={_panelStates.Count(static state => state != MovablePlatformState.Start)} hurt=")
        + string.Join(',', Design.Index().Where(point => _health[point.Index] < point.Item.Health)
            .Select(point => string.Create(CultureInfo.InvariantCulture, $"{point.Item.Actor}:{_health[point.Index]:0}")));

    /// <inheritdoc />
    int? IArrivalParts.Find(string actor) => _parts.TryGetValue(actor, out int index) ? index : null;

    /// <inheritdoc />
    bool IArrivalParts.Stands(int index, DoorPartKind kind) =>
        index < Design.Count ? _health[index] > 0 : kind == (_aside[index - Design.Count] ? DoorPartKind.OpenLeaf : DoorPartKind.ClosedLeaf);

    /// <inheritdoc />
    IReadOnlyList<(int Index, DoorPartKind Kind)> IArrivalParts.TakeGone()
    {
        if (_gone.Count == 0)
        {
            return [];
        }

        (int Index, DoorPartKind Kind)[] gone = [.. _gone];
        _gone.Clear();
        return gone;
    }

    private int? PanelOf(string actor) => _parts.TryGetValue(actor, out int part) && part >= Design.Count ? part - Design.Count : null;

    private void Show(int panel, MovablePlatformState state)
    {
        _panelStates[panel] = state;
        _showPanel(_panels[panel].Actor, state);
    }
}
