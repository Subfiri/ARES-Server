namespace Ares.WalkTraining.Measuring;

/// <summary>The cycle of a walk: after how long everything repeats.</summary>
/// <param name="Seconds">How long it takes.</param>
/// <param name="Regular">How much of the movement repeats with it, from 0 to 1.</param>
internal readonly record struct StepCycle(double Seconds, double Regular)
{
    // The shortest and the longest cycle that is looked for, in seconds, and how many in between.
    private const double Shortest = 0.6;
    private const double Longest = 2.4;
    private const int Tries = 240;

    // A wave that takes one cycle, one that takes half of it (each at any phase), and where they lie.
    private const int Waves = 5;

    // A cycle explains as good as another when it does so much of it.
    private const double AsGood = 0.9;

    /// <summary>
    /// Finds the cycle that several movements have in common: the one whose waves, of a whole and of half a cycle, come nearest
    /// to all of them. That a foot drags instead of being lifted does not disturb it.
    /// </summary>
    /// <param name="movements">The movements, such as the angles of the joints, all at the same moments.</param>
    /// <param name="stepSeconds">The time between two moments.</param>
    /// <returns>The cycle; 0 seconds when nothing moves.</returns>
    public static StepCycle Find(IReadOnlyList<double[]> movements, double stepSeconds)
    {
        double[][] moving = [.. movements.Select(Scaled).OfType<double[]>()];
        if (moving.Length == 0)
        {
            return default;
        }

        double[] shares = [.. Enumerable.Range(0, Tries).Select(index => Repeats(moving, Rate(index) * stepSeconds))];
        int best = Array.IndexOf(shares, shares.Max());

        // What repeats after one cycle does so after two as well: when half of the cycle explains as good as all of it, that is the cycle.
        int twice = (int)Math.Round((2 * best) + ((Tries - 1) * Shortest / (Longest - Shortest)));
        int half = Enumerable.Range(twice - 2, 5).Where(static index => index < Tries).DefaultIfEmpty(best).MaxBy(index => shares[index]);
        best = shares[half] > AsGood * shares[best] ? half : best;

        return new StepCycle(1 / Rate(best + Between(shares, best)), shares[best]);
    }

    /// <summary>When in a cycle a movement is at its farthest.</summary>
    /// <param name="movement">The movement.</param>
    /// <param name="stepSeconds">The time between two moments.</param>
    /// <param name="cycle">How long the cycle takes, in seconds.</param>
    /// <returns>The share of the cycle, from 0 to 1, counted from the first moment.</returns>
    public static double Peak(double[] movement, double stepSeconds, double cycle)
    {
        double average = movement.Average();
        (double sine, double cosine) = (0, 0);
        for (int moment = 0; moment < movement.Length; moment++)
        {
            (double s, double c) = Math.SinCos(2 * Math.PI * moment * stepSeconds / cycle);
            sine += s * (movement[moment] - average);
            cosine += c * (movement[moment] - average);
        }

        double turn = Math.Atan2(sine, cosine) / (2 * Math.PI);
        return turn - Math.Floor(turn);
    }

    // The peak lies between the tries: how far from the best one a parabola through it and its neighbours has it.
    private static double Between(double[] shares, int best)
    {
        if (best is 0 or Tries - 1)
        {
            return 0;
        }

        double bend = shares[best - 1] - (2 * shares[best]) + shares[best + 1];
        return bend < 0 ? (shares[best - 1] - shares[best + 1]) / (2 * bend) : 0;
    }

    // Cycles per second of a try.
    private static double Rate(double index) => (1 / Longest) + (index * ((1 / Shortest) - (1 / Longest)) / (Tries - 1));

    // A movement around 0 whose squares add up to 1; null for one that stands still.
    private static double[]? Scaled(double[] movement)
    {
        double average = movement.Average();
        double size = Math.Sqrt(movement.Sum(value => (value - average) * (value - average)));
        return size < 1e-6 ? null : [.. movement.Select(value => (value - average) / size)];
    }

    // How much of all movements the waves of a cycle explain.
    private static double Repeats(double[][] movements, double rate)
    {
        int count = movements[0].Length;
        double[][] waves = new double[Waves][];
        for (int wave = 0; wave < Waves; wave++)
        {
            double[] own = new double[count];
            for (int moment = 0; moment < count; moment++)
            {
                double turn = 2 * Math.PI * rate * moment;
                own[moment] = wave switch
                {
                    0 => 1,
                    1 => Math.Cos(turn),
                    2 => Math.Sin(turn),
                    3 => Math.Cos(2 * turn),
                    _ => Math.Sin(2 * turn),
                };
            }

            // Only what the waves before it don't have, so that nothing counts twice.
            foreach (double[] before in waves.AsSpan(0, wave))
            {
                double shared = Dot(own, before);
                for (int moment = 0; moment < count; moment++)
                {
                    own[moment] -= shared * before[moment];
                }
            }

            double size = Math.Sqrt(Dot(own, own));
            waves[wave] = [.. own.Select(value => size < 1e-9 ? 0 : value / size)];
        }

        return movements.Average(movement => waves.Sum(wave => Dot(movement, wave) * Dot(movement, wave)));
    }

    private static double Dot(ReadOnlySpan<double> left, ReadOnlySpan<double> right)
    {
        double sum = 0;
        for (int index = 0; index < left.Length; index++)
        {
            sum += left[index] * right[index];
        }

        return sum;
    }
}
