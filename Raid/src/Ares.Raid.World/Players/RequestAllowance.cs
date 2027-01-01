namespace Ares.Raid.World.Players;

/// <summary>What a client may still ask for: some requests at once, which fill up again over time.</summary>
/// <param name="Left">Requests left at <paramref name="At"/>, parts of one included.</param>
/// <param name="At">Raid clock of the last request, in seconds.</param>
internal readonly record struct RequestAllowance(double Left, double At)
{
    /// <summary>Takes one request.</summary>
    /// <param name="mostAtOnce">Requests a client may make at once.</param>
    /// <param name="perSecond">Requests that fill up again per second.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="left">What is left after it.</param>
    /// <returns>False when nothing was left for it.</returns>
    public bool Take(int mostAtOnce, double perSecond, double now, out RequestAllowance left)
    {
        double available = Math.Min(mostAtOnce, Left + (Math.Max(0, now - At) * perSecond));
        bool taken = available >= 1;
        left = new RequestAllowance(taken ? available - 1 : available, now);
        return taken;
    }
}
