using Ares.Common.GameData;
using Ares.Raid.World.Enemies.Movement;

namespace Ares.Raid.World.Enemies.Gait;

/// <summary>How the feet of a leg of a giant stand.</summary>
/// <param name="Width">What the width of its stance is multiplied with.</param>
/// <param name="Care">What the distance a foot steps at is multiplied with.</param>
internal readonly record struct ArcGaitFooted(double Width, double Care);

/// <summary>
/// The state of how a giant stands: from walking to standing for a while, when it goes lower and spreads its legs. It
/// changes with its speed, the time and what it does.
/// </summary>
/// <param name="gait">How it walks.</param>
internal sealed class ArcGaitPosture(ArcGait gait)
{
    // How near the least comfortable height comes to the most where a state asks for that.
    private const double AlmostMost = 0.96;

    private readonly IReadOnlyList<ArcGaitStance> _states = gait.Stances.States;

    private int _state = -1;
    private double _since;

    /// <summary>Its heights, as its state changes them.</summary>
    public ArcGaitHeights Heights { get; private set; } = gait.Heights;

    /// <summary>How its front legs stand.</summary>
    public ArcGaitFooted Front { get; private set; } = new(1, 1);

    /// <summary>How its other legs stand.</summary>
    public ArcGaitFooted Others { get; private set; } = new(1, 1);

    /// <summary>The state all its legs step once for, as it began this step, or null.</summary>
    public ArcGaitStance? Stepping { get; private set; }

    /// <summary>Goes on for a step.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="speed">How fast it goes.</param>
    /// <param name="moves">Whether a leg is told to make a move of its own.</param>
    /// <param name="dies">Whether it dies.</param>
    public void Step(double now, double speed, bool moves, bool dies)
    {
        Stepping = null;
        if (_states.Count == 0)
        {
            return;
        }

        if (_state < 0)
        {
            Begin(gait.Stances.First, now);
            return;
        }

        foreach (ArcGaitStanceEnd end in _states[_state].Next)
        {
            bool ends = end.Cause switch
            {
                ArcGaitStanceCause.Slower => speed < end.Value,
                ArcGaitStanceCause.Faster => speed >= end.Value,
                ArcGaitStanceCause.Later => now - _since >= end.Value,
                ArcGaitStanceCause.Move => moves,
                ArcGaitStanceCause.NoMove => !moves,
                ArcGaitStanceCause.Death => dies,
                _ => false,
            };
            if (!ends)
            {
                continue;
            }

            Begin(end.To, now);
            return;
        }
    }

    private void Begin(int state, double now)
    {
        (_state, _since) = (state, now);
        ArcGaitStance begun = _states[state];
        foreach (ArcGaitStanceChange change in begun.Changes)
        {
            ArcGaitFooted stands = new(change.Width, change.Care);
            Front = change.Legs == ArcGaitStanceLegs.AllButFront ? Front : stands;
            Others = change.Legs == ArcGaitStanceLegs.Front ? Others : stands;
            if (change.Heights is not { } heights)
            {
                continue;
            }

            double most = gait.Heights.Most * heights.Most;
            double least = heights.LeastNearMost ? ArcHoverMath.Lerp(gait.Heights.Least, most, AlmostMost) : gait.Heights.Least * heights.Least;
            Heights = gait.Heights with { Least = least, Most = most };
        }

        Stepping = begun.StepHeight is null ? null : begun;
    }
}
