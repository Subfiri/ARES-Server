namespace Ares.Raid.World.Enemies.Gait;

/// <summary>
/// How much higher than usual a foot goes in a step, to clear what is in its way: a curve over all of it that begins and ends at nothing.
/// </summary>
internal sealed class ArcGaitLift
{
    // Two points are at least this far apart in the step.
    private const double Least = 1e-4;

    private readonly (double At, double Height)[] _points = new (double, double)[Most];
    private int _count;

    /// <summary>The most places a step is looked at in.</summary>
    public const int Most = 16;

    /// <summary>Goes no higher than usual.</summary>
    public void Clear() => _count = 0;

    /// <summary>Lays the curve over the heights a step needs.</summary>
    /// <param name="needs">How far in the step, from 0 to 1, how much higher it is to be; as many as <see cref="Most"/>, evenly spread.</param>
    public void Lay(Span<(double At, double Height)> needs)
    {
        _count = 0;
        int count = needs.Length;
        if (count < 2)
        {
            return;
        }

        (needs[0].Height, needs[^1].Height) = (0, 0);

        // Nothing between two high places is lower than both.
        Span<double> before = stackalloc double[Most];
        for (int place = 1; place < count; place++)
        {
            before[place] = Math.Max(before[place - 1], needs[place].Height);
        }

        double after = 0;
        for (int place = count - 1; place >= 0; place--)
        {
            after = Math.Max(after, needs[place].Height);
            needs[place].Height = Math.Max(needs[place].Height, Math.Min(before[place], after));
        }

        // Only the places the curve bends down at.
        for (int place = 0; place < count; place++)
        {
            while (_count >= 2 && Slope(_points[_count - 1], needs[place]) >= Slope(_points[_count - 2], _points[_count - 1]))
            {
                _count--;
            }

            _points[_count++] = needs[place];
        }
    }

    /// <summary>How much higher it goes.</summary>
    /// <param name="progress">How far in the step, from 0 to 1.</param>
    /// <returns>The height, in centimetres.</returns>
    public double At(double progress)
    {
        if (_count == 0 || progress <= _points[0].At || progress >= _points[_count - 1].At)
        {
            return 0;
        }

        int next = 1;
        while (progress > _points[next].At)
        {
            next++;
        }

        ((double At, double Height) from, (double At, double Height) to) = (_points[next - 1], _points[next]);
        double length = Math.Max(to.At - from.At, Least);
        double share = (progress - from.At) / length;
        (double squared, double cubed) = (share * share, share * share * share);
        return (((2 * cubed) - (3 * squared) + 1) * from.Height) + ((cubed - (2 * squared) + share) * Rise(next - 1) * length)
            + (((-2 * cubed) + (3 * squared)) * to.Height) + ((cubed - squared) * Rise(next) * length);
    }

    private static double Slope((double At, double Height) from, (double At, double Height) to) => (to.Height - from.Height) / Math.Max(to.At - from.At, Least);

    // How the curve rises at a point: like the line between its neighbours.
    private double Rise(int point) => Slope(_points[Math.Max(point - 1, 0)], _points[Math.Min(point + 1, _count - 1)]);
}
