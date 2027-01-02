using Ares.Raid.World.Collision;

namespace Ares.Raid.World.Actors;

/// <summary>An ARC that a throwable which bursts into missiles can send some at.</summary>
/// <param name="Arc">Its index.</param>
/// <param name="Big">Whether it gets several at once.</param>
/// <param name="Parts">The parts that missiles can fly at; empty when only the whole is known.</param>
internal sealed record MissileScatterTarget(int Arc, bool Big, IReadOnlyList<int> Parts);

/// <summary>How a throwable that bursts into missiles shares them out and where they fly off to (<c>UWolfpackScatterWorldItemComponent</c>).</summary>
internal static class MissileScatter
{
    /// <summary>Missiles fly off this far off the way the throwable flew at most, in radians.</summary>
    private const double HalfAngle = Math.PI / 4;

    /// <summary>
    /// Shares missiles out: each ARC in turn gets one, a big one several, and over again until none is left. Each missile goes for a part
    /// of its ARC that none goes for yet, as long as there are any.
    /// </summary>
    /// <param name="count">How many missiles there are.</param>
    /// <param name="atBig">How many a big ARC gets at once.</param>
    /// <param name="targets">The ARCs, the first served first.</param>
    /// <param name="random">Picks the parts.</param>
    /// <returns>What each missile flies at; empty when there is no ARC.</returns>
    public static IReadOnlyList<ThrownMissileTarget> Share(int count, int atBig, IReadOnlyList<MissileScatterTarget> targets, Random random)
    {
        List<ThrownMissileTarget> shared = [];
        Dictionary<int, Queue<int>> free = [];
        for (int turn = 0; targets.Count > 0 && shared.Count < count; turn++)
        {
            MissileScatterTarget target = targets[turn % targets.Count];
            int gets = Math.Min(target.Big ? Math.Max(atBig, 1) : 1, count - shared.Count);
            for (int missile = 0; missile < gets; missile++)
            {
                shared.Add(new ThrownMissileTarget(target.Arc, Part(target)));
            }
        }

        return shared;

        int? Part(MissileScatterTarget target)
        {
            if (target.Parts.Count == 0)
            {
                return null;
            }

            if (free.TryGetValue(target.Arc, out Queue<int>? parts) && parts.Count > 0)
            {
                return parts.Dequeue();
            }

            int[] shuffled = [.. target.Parts];
            random.Shuffle(shuffled);
            free[target.Arc] = parts = new Queue<int>(shuffled);
            return parts.Dequeue();
        }
    }

    /// <summary>Which way a missile flies off: somewhere in a cone, rather near its middle (<c>VRandCone</c>).</summary>
    /// <param name="ahead">The way the throwable flew (unit).</param>
    /// <param name="random">Picks the way.</param>
    /// <returns>The way (unit).</returns>
    public static Double3 Way(Double3 ahead, Random random)
    {
        double around = 2 * Math.PI * random.NextDouble();
        double off = Math.Acos((2 * random.NextDouble()) - 1) % HalfAngle;
        Double3 side = Double3.Cross(ahead, Math.Abs(ahead.Z) < 0.9 ? new Double3(0, 0, 1) : new Double3(1, 0, 0)).Normalized();
        Double3 up = Double3.Cross(side, ahead);
        return (ahead * Math.Cos(off)) + (((side * Math.Cos(around)) + (up * Math.Sin(around))) * Math.Sin(off));
    }
}
