using System.Globalization;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Floating;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Enemies;

/// <summary>What clients see of the interaction that breaches an ARC.</summary>
/// <param name="State">Whether it can be used, or is.</param>
/// <param name="HoldStartedAt">Server world time somebody started to hold it; null while nobody does.</param>
public readonly record struct ArcBreachView(CurrentInteractionState State, double? HoldStartedAt);

/// <summary>The ARCs raiders can breach, one raider at a time each, and who does.</summary>
public sealed partial class WorldArcs
{
    // Name of the log line of each breach.
    private const string BreachEventName = "raid_arc_breached";

    // Who breaches which ARC now, and who was the last to have breached it.
    private readonly Dictionary<int, BreachHold> _breachHolds = [];
    private readonly Dictionary<int, long> _breachedBy = [];

    private readonly record struct BreachHold(long Player, double StartsAt, double EndsAt);

    /// <summary>How a raider breaches an ARC, or null for one that cannot be breached.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The hold.</returns>
    public ArcBreach? BreachOf(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return arc.Class.Docking is null ? null : _builds[arc.Class].Hazards?.Breach;
    }

    /// <summary>Finds the ARC an interaction breaches.</summary>
    /// <param name="interaction">The interaction.</param>
    /// <returns>The ARC, or null when the interaction is none that breaches one.</returns>
    public WorldArc? ByBreach(ulong interaction)
    {
        if (interaction < FirstGuid || (interaction - FirstGuid) / GuidStride is var index && index >= (ulong)_arcs.Count)
        {
            return null;
        }

        WorldArc arc = _arcs[(int)index];
        return arc.BreachInteraction == interaction && !arc.Destroyed && !IsWreck(arc) && BreachOf(arc) is not null ? arc : null;
    }

    /// <summary>Where the interaction that breaches an ARC is.</summary>
    /// <param name="arc">The ARC, one that can be breached.</param>
    /// <returns>The place, in world centimetres.</returns>
    public Vector3D BreachPlace(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArcPose pose = Pose(arc);
        Rotator turn = new(double.RadiansToDegrees(pose.Pitch), double.RadiansToDegrees(pose.Yaw), double.RadiansToDegrees(pose.Roll));
        return (Double3.From(pose.Location) + ArcHoverMath.Rotate(ArcHoverMath.FromRotator(turn), Double3.From(BreachOf(arc)?.Place ?? default))).ToVector3D();
    }

    /// <summary>Whether a raider can start to breach an ARC now: it lives, is neither breached nor about to take off in a hurry, and nobody else is at it.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>Whether it can be.</returns>
    public bool Breachable(WorldArc arc) => Closed(arc) && !_breachHolds.ContainsKey(arc.Index);

    /// <summary>A player starts to breach an ARC.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="player">User id of the player.</param>
    /// <param name="startsAt">Server world time the hold starts.</param>
    /// <param name="endsAt">Server world time they are through.</param>
    /// <returns>False when they can't.</returns>
    public bool TryBreach(WorldArc arc, long player, double startsAt, double endsAt)
    {
        ArgumentNullException.ThrowIfNull(arc);
        if (!Breachable(arc))
        {
            return false;
        }

        _breachHolds[arc.Index] = new BreachHold(player, startsAt, endsAt);
        _ = _breachedBy.Remove(arc.Index);
        return true;
    }

    /// <summary>Whether a player is breaching an ARC.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="player">User id of the player.</param>
    /// <returns>True until they are through, let go, or it takes off.</returns>
    public bool HoldsBreach(WorldArc arc, long player)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _breachHolds.TryGetValue(arc.Index, out BreachHold hold) && hold.Player == player;
    }

    /// <summary>Whether a player was the last to have breached an ARC.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="player">User id of the player.</param>
    /// <returns>Whether they were.</returns>
    public bool BreachedBy(WorldArc arc, long player)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _breachedBy.TryGetValue(arc.Index, out long last) && last == player;
    }

    /// <summary>A player stops breaching.</summary>
    /// <param name="player">User id of the player.</param>
    public void ReleaseBreach(long player)
    {
        // Taking one out does not disturb going through them.
        foreach ((int arc, _) in _breachHolds.Where(hold => hold.Value.Player == player))
        {
            _ = _breachHolds.Remove(arc);
        }
    }

    /// <summary>A raider breached an ARC: it goes to its ship, or leaves it.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>Whether it was breached.</returns>
    public bool Breach(WorldArc arc, double now)
    {
        ArgumentNullException.ThrowIfNull(arc);
        if (!Closed(arc) || _motions[arc.Index].Ground is not ArcFerrying ferry)
        {
            return false;
        }

        ArcDockingState before = ferry.Status;
        ferry.Breach(now, BreachOf(arc)!.Seconds);
        DamageEvents.Add(new ArcDamageLogEntry(BreachEventName, string.Create(CultureInfo.InvariantCulture, $"{Describe(arc)} was breached while it was {before.ToString().ToLowerInvariant()}")));
        return true;
    }

    /// <summary>What clients see of the interaction that breaches an ARC.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The view; null for an ARC that cannot be breached.</returns>
    public ArcBreachView? BreachView(WorldArc arc) =>
        BreachOf(arc) is null ? null
        : _breachHolds.TryGetValue(arc.Index, out BreachHold hold) ? new ArcBreachView(CurrentInteractionState.Ongoing, hold.StartsAt)
        : new ArcBreachView(Closed(arc) ? CurrentInteractionState.Idle : CurrentInteractionState.Disabled, null);

    /// <summary>Tells a client whether an ARC can be breached now.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="view">What to show.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch BreachBunch(WorldArc arc, int channel, ArcBreachView view)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ActorContentBlock content = _replication.Encode(ArcDockingClass.BreachComponentClass, new Dictionary<string, object?>
        {
            [PropertyNames.CurrentInteractionState] = (ulong)view.State,
            [PropertyNames.InteractionServerHoldStartedTime] = view.HoldStartedAt ?? StandardInteractionDefaults.NoHoldStartedTime,
        });
        return Bunches.Actor(channel, new StableSubobjectContent(arc.BreachInteraction, content).Write);
    }

    // Whether its hatch is shut and can be forced.
    private bool Closed(WorldArc arc) =>
        BreachOf(arc) is not null && !_arcs[arc.Index].Destroyed && !IsWreck(arc) && _motions[arc.Index].Ground is ArcFerrying ferry && !ferry.IsHurried(_now ?? _worldStart);

    // Ends the holds whose time is up, and those of ARCs that cannot be breached any more.
    private void AdvanceBreaches(double now)
    {
        if (_breachHolds.Count == 0)
        {
            return;
        }

        foreach ((int index, BreachHold hold) in _breachHolds)
        {
            if (!Closed(_arcs[index]))
            {
                _ = _breachHolds.Remove(index);
            }
            else if (now - _worldStart >= hold.EndsAt)
            {
                _ = _breachHolds.Remove(index);
                _ = Breach(_arcs[index], now);
                _breachedBy[index] = hold.Player;
            }
        }
    }
}
