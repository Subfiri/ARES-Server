using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The clock of an airshaft's fan (<c>FanAnimationSyncTimestamp</c>). Clients turn the fan by themselves from one server
/// world time: the time it last started, while it turns, or the start of its last turn, once it brakes.
/// </summary>
public static class AirshaftFan
{
    /// <summary>The start of the fan's last turn at full speed, after which it brakes: the turn under way when the brakes engage.</summary>
    /// <param name="fan">The times of the fan.</param>
    /// <param name="startedAt">Server world time it last started.</param>
    /// <param name="calledAt">Server world time the airshaft was called.</param>
    /// <returns>The server world time.</returns>
    public static double LastTurn(ExtractionFan fan, double startedAt, double calledAt)
    {
        ArgumentNullException.ThrowIfNull(fan);
        if (!double.IsFinite(startedAt) || !double.IsFinite(calledAt) || !double.IsFinite(fan.BrakeDelaySeconds))
        {
            return 0;
        }

        return TurnAt(fan, startedAt, calledAt + fan.BrakeDelaySeconds);
    }

    /// <summary>The start of the turn the fan is in: the time itself while it still speeds up.</summary>
    /// <param name="fan">The times of the fan.</param>
    /// <param name="startedAt">Server world time it last started.</param>
    /// <param name="at">Server world time.</param>
    /// <returns>The server world time.</returns>
    public static double TurnAt(ExtractionFan fan, double startedAt, double at)
    {
        ArgumentNullException.ThrowIfNull(fan);
        if (!double.IsFinite(startedAt) || !double.IsFinite(at) || !double.IsFinite(fan.StartSeconds) || !double.IsFinite(fan.TurnSeconds) || fan.TurnSeconds <= 0)
        {
            return double.IsFinite(at) ? at : 0;
        }

        double turning = at - startedAt - fan.StartSeconds;
        return turning < 0 ? at : at - (turning % fan.TurnSeconds);
    }
}
