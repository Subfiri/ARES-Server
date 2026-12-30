using System.Collections.Immutable;
using Ares.Common.Game.Raids;
using Ares.Common.Maps;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A lever of a bridge in one raid as clients see it.</summary>
/// <param name="Engaged">Whether it is down, just after somebody pulled it.</param>
/// <param name="Hold">The player pulling it now, or null.</param>
/// <param name="Done">Whether it moves nothing any more.</param>
public readonly record struct BridgeLeverState(bool Engaged = false, BunkerHold? Hold = null, bool Done = false)
{
    /// <summary>State of its interaction: it can be pulled again and again, but not while it is down.</summary>
    public CurrentInteractionState Interaction =>
        Engaged ? CurrentInteractionState.SuccessDisabled
        : Done ? CurrentInteractionState.Disabled
        : Hold is null ? CurrentInteractionState.Idle
        : CurrentInteractionState.Ongoing;
}

/// <summary>
/// The bridges of one raid that move, shared by its connections. A raider pulls a lever, and the bridges of its group go to
/// their other place, or turn back when they are on their way. While they move, nothing stands on them: they are at neither of
/// their places until they arrive.
/// </summary>
public sealed class BridgeStates
{
    private readonly BridgeRules _rules;
    private readonly bool[] _present;
    private readonly PlatformState[] _groups;
    private readonly BridgeLeverState[] _levers;
    private readonly List<(int Group, DoorPartKind Place)> _gone = [];

    // Server world time at which a lever that is down comes up again.
    private readonly double[] _upAt;

    private BridgeStates(BridgeDevices devices, bool[] present, BridgeRules rules)
    {
        Devices = devices;
        _present = present;
        _rules = rules;
        _groups = [.. devices.Groups.Select(group => new PlatformState(group.StartsRaised ? MovablePlatformState.End : MovablePlatformState.Start))];
        _levers = [.. devices.Levers.Select(lever => new BridgeLeverState(Done: !Works(lever.Group)))];
        _upAt = new double[_levers.Length];
    }

    /// <summary>The bridges of a raid.</summary>
    /// <param name="groups">The map's bridges.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <param name="rules">The operator's rules.</param>
    /// <returns>The bridges, or null when the raid has none.</returns>
    public static BridgeStates? Of(ImmutableArray<BridgeGroup> groups, IReadOnlyCollection<string> activeDataLayers, BridgeRules rules)
    {
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        ArgumentNullException.ThrowIfNull(rules);
        bool[] present = [.. groups.Select(group => group.DataLayer is not { } layer || activeDataLayers.Contains(layer))];
        return present.Contains(true) ? new BridgeStates(new BridgeDevices(groups), present, rules) : null;
    }

    /// <summary>The map's bridges and levers by index.</summary>
    public BridgeDevices Devices { get; }

    /// <summary>Number of times a lever moved bridges.</summary>
    public int Moves { get; private set; }

    /// <summary>Where the bridges of a group are.</summary>
    /// <param name="group">Group index.</param>
    /// <returns>The state.</returns>
    public PlatformState Get(int group) => _groups[group];

    /// <summary>A lever's state.</summary>
    /// <param name="lever">Lever index.</param>
    /// <returns>The state.</returns>
    public BridgeLeverState Lever(int lever) => _levers[lever];

    /// <summary>Whether a group is in this raid: the map always has it, or its data layer is active.</summary>
    /// <param name="group">Group index.</param>
    /// <returns>True when it is.</returns>
    public bool Present(int group) => _present[group];

    /// <summary>Whether the bridges of a group lie flat, so that one can cross them.</summary>
    /// <param name="group">Group index.</param>
    /// <returns>False while they stand upright or move.</returns>
    public bool IsFlat(int group) => _groups[group].State == MovablePlatformState.Start;

    /// <summary>Whether the bridges of a group stand upright.</summary>
    /// <param name="group">Group index.</param>
    /// <returns>False while they lie flat or move.</returns>
    public bool IsRaised(int group) => _groups[group].State == MovablePlatformState.End;

    /// <summary>The places bridges left since the last call. What rested on them has to fall.</summary>
    /// <returns>The groups, each with the place its bridges left; empty when none started to move.</returns>
    public IReadOnlyList<(int Group, DoorPartKind Place)> TakeGone()
    {
        if (_gone.Count == 0)
        {
            return [];
        }

        (int Group, DoorPartKind Place)[] gone = [.. _gone];
        _gone.Clear();
        return gone;
    }

    /// <summary>A player starts to pull a lever; ignored while it can't be.</summary>
    /// <param name="lever">Lever index.</param>
    /// <param name="player">User id of the player.</param>
    /// <param name="at">Server world time of the press.</param>
    /// <returns>Whether the player pulls it now.</returns>
    public bool Hold(int lever, long player, double at)
    {
        if (!double.IsFinite(at) || !Present(Devices.Levers[lever].Group) || _levers[lever].Interaction != CurrentInteractionState.Idle)
        {
            return false;
        }

        _levers[lever] = _levers[lever] with { Hold = new BunkerHold(player, at) };
        return true;
    }

    /// <summary>A player lets go of a lever before it went down: others can pull it.</summary>
    /// <param name="player">User id of the player.</param>
    /// <returns>Whether the player was pulling one.</returns>
    public bool Release(long player)
    {
        int lever = Array.FindIndex(_levers, state => state.Hold?.Player == player);
        if (lever < 0)
        {
            return false;
        }

        _levers[lever] = _levers[lever] with { Hold = null };
        return true;
    }

    /// <summary>Lets bridges arrive, moves those whose lever went down, and brings levers up again.</summary>
    /// <param name="world">Server world time, in seconds.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        for (int group = 0; group < _groups.Length; group++)
        {
            _groups[group] = _groups[group].At(Devices.Groups[group].MoveSeconds, world);
        }

        for (int lever = 0; lever < _levers.Length; lever++)
        {
            (PowerSwitchPlacement placed, int group) = Devices.Levers[lever];
            BridgeLeverState state = _levers[lever];
            if (state.Hold is { } hold && world >= placed.Interaction.EndsAt(hold.PressedAt))
            {
                _levers[lever] = state with { Engaged = true, Hold = null };
                _upAt[lever] = world + _rules.LeverSeconds;
                Move(group, world);
            }
            else if (state.Engaged && world >= _upAt[lever])
            {
                _levers[lever] = state with { Engaged = false };
            }
        }
    }

    // Whether the levers of a group still do something: a bridge that must not be raised is done once it lies flat, or is about to.
    private bool Works(int group) => _rules.CanBeRaised || _groups[group].State is MovablePlatformState.End or MovablePlatformState.MovingToEnd;

    // Sends the bridges of a group to their other place, or back when they are on their way. Another lever can have done that a
    // moment before, and then there may be nothing left to do.
    private void Move(int group, double world)
    {
        if (!Works(group))
        {
            return;
        }

        if (IsFlat(group) || IsRaised(group))
        {
            _gone.Add((group, IsFlat(group) ? DoorPartKind.FlatBridge : DoorPartKind.RaisedBridge));
        }

        _groups[group] = _groups[group].Turned(Devices.Groups[group].MoveSeconds, world);
        Moves++;
        if (Works(group))
        {
            return;
        }

        for (int lever = 0; lever < _levers.Length; lever++)
        {
            if (Devices.Levers[lever].Group == group)
            {
                _levers[lever] = _levers[lever] with { Hold = null, Done = true };
            }
        }
    }
}

/// <summary>The bridges of a map that move, and their levers, by index: group by group.</summary>
/// <param name="groups">The groups of bridges that move together.</param>
public sealed class BridgeDevices(ImmutableArray<BridgeGroup> groups)
{
    /// <summary>The groups.</summary>
    public ImmutableArray<BridgeGroup> Groups { get; } = groups;

    /// <summary>The bridges, with the index of their group.</summary>
    public ImmutableArray<(MovableBridge Bridge, int Group)> Bridges { get; } = [.. groups.SelectMany((group, index) => group.Bridges.Select(bridge => (bridge, index)))];

    /// <summary>The levers, with the index of the group they move.</summary>
    public ImmutableArray<(PowerSwitchPlacement Lever, int Group)> Levers { get; } = [.. groups.SelectMany((group, index) => group.Levers.Select(lever => (lever, index)))];

    /// <summary>The bridge an actor of the map is.</summary>
    /// <param name="cell">Level that places the actor.</param>
    /// <param name="actor">The actor's name.</param>
    /// <returns>Index of the bridge, or null when it is none.</returns>
    public int? Find(string cell, string actor)
    {
        for (int bridge = 0; bridge < Bridges.Length; bridge++)
        {
            if (Bridges[bridge].Bridge.Actor == actor && Bridges[bridge].Bridge.Cell == cell)
            {
                return bridge;
            }
        }

        return null;
    }
}
