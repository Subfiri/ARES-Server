using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>Where a platform that moves between two places, a bridge or a lift, is in one raid as clients see it. They work out for themselves how far a moving one is.</summary>
/// <param name="State">Where it is, or goes.</param>
/// <param name="ChangedAt">Server world time at which it last set out or arrived; <see cref="MovableBridgeClasses.NeverMoved"/> before that.</param>
/// <param name="Progress">Seconds of its way it had behind it then: more than none when it turned back on its way.</param>
public readonly record struct PlatformState(MovablePlatformState State, double ChangedAt = MovableBridgeClasses.NeverMoved, double Progress = MovableBridgeClasses.NeverMoved)
{
    /// <summary>Whether it is on its way.</summary>
    public bool Moves => State is MovablePlatformState.MovingToEnd or MovablePlatformState.MovingToStart;

    /// <summary>The platform at a later time: at its other place once its way is over.</summary>
    /// <param name="seconds">Seconds of the whole way.</param>
    /// <param name="world">Server world time.</param>
    /// <returns>The state then.</returns>
    public PlatformState At(double seconds, double world) => !Moves || Behind(world) < seconds
        ? this
        : new PlatformState(State == MovablePlatformState.MovingToEnd ? MovablePlatformState.End : MovablePlatformState.Start, world, 0);

    /// <summary>The platform sent to its other place, or back when it is on its way.</summary>
    /// <param name="seconds">Seconds of the whole way.</param>
    /// <param name="world">Server world time.</param>
    /// <returns>The state then.</returns>
    public PlatformState Turned(double seconds, double world) => new(
        State is MovablePlatformState.Start or MovablePlatformState.MovingToStart ? MovablePlatformState.MovingToEnd : MovablePlatformState.MovingToStart,
        world,
        Moves ? Math.Max(0, seconds - Behind(world)) : 0);

    /// <summary>What clients get of it.</summary>
    /// <returns>The members of its class (<see cref="ClassPaths.MovablePlatform"/>).</returns>
    internal Dictionary<string, object?> Values() => new()
    {
        [$"{PropertyNames.PlatformStateSnapshot}.{PropertyNames.State}"] = (ulong)State,
        [$"{PropertyNames.PlatformStateSnapshot}.{PropertyNames.ServerStateChangeTime}"] = ChangedAt,
        [$"{PropertyNames.PlatformStateSnapshot}.{PropertyNames.ServerPlatformProgressOnChange}"] = Progress,
    };

    // Seconds of its way a moving platform has behind it.
    private double Behind(double world) => Progress + Math.Max(0, world - ChangedAt);
}
