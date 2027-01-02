namespace Ares.Common.Game.Enemies;

/// <summary>
/// When an ARC fires which of its lasers; how a laser fires comes from the game data
/// (<see cref="Ares.Common.GameData.ArcLaser"/>). Each has a score that depends on where the target is, and grows with the
/// time the ARC fights and the time since it last used it; the grenades have one too. The highest score wins.
/// </summary>
/// <param name="CombatSeconds">The scores reach their full height once it has fought for this long, in seconds.</param>
/// <param name="AgainSeconds">The score of an attack reaches its full height this many seconds after it was last used.</param>
/// <param name="AimDegrees">It starts one only while its head points this near to its target, in degrees; one that flies has to face it as for a gun.</param>
/// <param name="SpreadDegrees">How far off its target each of several beams may go, in degrees.</param>
/// <param name="Grenades">The score of its grenades by the distance of its target; none for an ARC without any.</param>
/// <param name="Choices">The lasers it uses, by capability.</param>
public sealed record ArcLaserProfile(double CombatSeconds, double AgainSeconds, double AimDegrees, double SpreadDegrees, IReadOnlyList<ArcAttackScore> Grenades,
    IReadOnlyList<ArcLaserChoice> Choices)
{
    /// <summary>It fires none before it has fought for this long, in seconds.</summary>
    public double StartSeconds { get; init; }

    /// <summary>When it fires the laser that takes on several targets at once; null for an ARC that does not.</summary>
    public ArcDeadEyeProfile? DeadEye { get; init; }

    /// <summary>How fast each short beam pushes an ARC back that flies, in centimetres per second; 0 for not at all.</summary>
    public double RecoilSpeed { get; init; }
}

/// <summary>
/// When an ARC fires the laser that takes on several targets at once. Its score also depends on how many there are, which the
/// game data tells (<see cref="Ares.Common.GameData.ArcLaserVolley.Scores"/>), and grows as those of its other lasers do.
/// </summary>
/// <param name="AgainSeconds">Its score reaches its full height this many seconds after it was last used.</param>
/// <param name="Scores">Its score by the distance of the ARC's target; the lower one of this and that of the number of targets counts.</param>
/// <param name="LeastScore">It does not fire it with a lower score.</param>
public sealed record ArcDeadEyeProfile(double AgainSeconds, IReadOnlyList<ArcAttackScore> Scores, double LeastScore);

/// <summary>When an ARC fires one of its lasers.</summary>
/// <param name="CapabilityId">Which one (<see cref="Ares.Common.GameData.ArcLaser.CapabilityId"/>).</param>
/// <param name="Scores">Its score by the distance of its target.</param>
/// <param name="MaxUpAngle">Its score falls to nothing for a target this far above the ARC's muzzle, in degrees; null for one that does not mind.</param>
/// <param name="LeastScore">It does not fire it with a lower score.</param>
public sealed record ArcLaserChoice(int CapabilityId, IReadOnlyList<ArcAttackScore> Scores, double? MaxUpAngle, double LeastScore);

/// <summary>The score of an attack for a target at a distance; between two of them it changes evenly.</summary>
/// <param name="Distance">How far the target is, as seen from above, in centimetres.</param>
/// <param name="Score">The score, from 0 to 1.</param>
public readonly record struct ArcAttackScore(double Distance, double Score)
{
    /// <summary>The score at a distance: that of the nearest one before the first and after the last.</summary>
    /// <param name="scores">The scores, by rising distance.</param>
    /// <param name="distance">How far the target is.</param>
    /// <returns>The score.</returns>
    public static double At(IReadOnlyList<ArcAttackScore> scores, double distance)
    {
        ArgumentNullException.ThrowIfNull(scores);
        for (int index = 0; index < scores.Count; index++)
        {
            ArcAttackScore next = scores[index];
            if (distance >= next.Distance)
            {
                continue;
            }

            if (index == 0)
            {
                return next.Score;
            }

            ArcAttackScore last = scores[index - 1];
            return last.Score + ((next.Score - last.Score) * (distance - last.Distance) / (next.Distance - last.Distance));
        }

        return scores.Count == 0 ? 0 : scores[^1].Score;
    }
}
