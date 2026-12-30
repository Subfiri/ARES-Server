using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>An extraction point's shutdown.</summary>
/// <param name="Point">The extraction point.</param>
/// <param name="TimeLeft">Seconds left in the raid, as players see them, at which it shuts down.</param>
public sealed record ExtractionPointShutdown(ExtractionPoint Point, double TimeLeft)
{
    /// <summary>Seconds left in the raid, as players see them, at which players are warned of it.</summary>
    public double WarnedAt => TimeLeft + ExtractionShutdowns.WarningSeconds;
}

/// <summary>
/// When a raid's extraction points shut down, one after the other in an order drawn for the raid: the first at the round's
/// first shutdown time, the last when the time players see reaches zero, the others evenly in between. One that is shut
/// down can no longer be called; one that was called before still comes and leaves (<see cref="ExtractionStates.ShutDown"/>).
/// The MultiProbe points take no part in that order: they all stay open until the time players see reaches zero, and a
/// capsule called before that leaves before the raid ends (<see cref="MultiProbeStates.ShutDown"/>). That is guesses 11 and
/// 15 (docs/content-files/extraction-capsules.md).
/// <para>
/// Some map conditions leave only a few ways out in service, drawn for the raid among the extraction points and the
/// MultiProbe points: the others are shut down from the start.
/// </para>
/// </summary>
public sealed class ExtractionPointShutdowns
{
    // Keep the order and the choice of the points in service apart from the raid's other draws from its seed.
    private const int OrderSalt = 0x5D07;
    private const int ServiceSalt = 0x5E21;

    private readonly ExtractionStates _states;
    private readonly MultiProbeStates? _probes;
    private readonly double _gracePeriod;
    private double? _overAt;

    /// <summary>Draws the points in service and their order, sets the times and shuts down the others.</summary>
    /// <param name="points">The raid's extraction points.</param>
    /// <param name="states">Their states.</param>
    /// <param name="timer">The raid's session timer.</param>
    /// <param name="firstShutdown">Seconds into the raid the first one shuts down.</param>
    /// <param name="seed">The raid's seed.</param>
    /// <param name="probes">The raid's MultiProbe points, or null for none.</param>
    /// <param name="inService">How many points are in service (<see cref="RoundConfiguration.ActiveExtractionPoints"/>); null for all of them.</param>
    public ExtractionPointShutdowns(IReadOnlyList<ExtractionPoint> points, ExtractionStates states, RaidTimer timer, double firstShutdown, int seed,
        MultiProbeStates? probes = null, int? inService = null)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(timer);
        _states = states ?? throw new ArgumentNullException(nameof(states));
        _probes = probes is { Count: > 0 } ? probes : null;
        _gracePeriod = timer.GracePeriod;
        HashSet<int> leftOut = inService is { } count ? LeaveOut(points, count, seed) : [];
        ExtractionPoint[] order = [.. points.Where(point => !leftOut.Contains(point.Index))];
        new Random(seed ^ OrderSalt).Shuffle(order);

        // The last extraction point of the list shuts down first.
        double afterFirst = Math.Max(timer.Length - timer.GracePeriod - Math.Max(firstShutdown, 0), 0);
        All = [.. order.Select((point, index) => new ExtractionPointShutdown(point, index == order.Length - 1 ? afterFirst : afterFirst * index / (order.Length - 1)))];
    }

    /// <summary>The shutdown of every extraction point in service, from the last one to the first one, without the MultiProbe points.</summary>
    public IReadOnlyList<ExtractionPointShutdown> All { get; }

    /// <summary>Whether every extraction point is shut down and gone, which ends the raid: false in a raid without any.</summary>
    public bool Over => (All.Count != 0 || _probes is not null) && _probes?.Over != false
        && All.All(shutdown => _states.Get(shutdown.Point.Index).State == ExtractionState.Disabled);

    /// <summary>Shuts down the extraction points whose time has come. One that is shut down stays so, even if the raid's timer moves back.</summary>
    /// <param name="timeLeft">Seconds left in the raid, as players see them.</param>
    /// <param name="at">Server world time, in seconds.</param>
    public void Advance(double timeLeft, double at)
    {
        if (!double.IsFinite(timeLeft) || !double.IsFinite(at))
        {
            return;
        }

        foreach (ExtractionPointShutdown shutdown in All)
        {
            if (timeLeft <= shutdown.TimeLeft)
            {
                _states.ShutDown(shutdown.Point.Index, at);
            }
        }

        if (_probes is not null && timeLeft <= 0)
        {
            _probes.ShutDown(at, at + timeLeft + _gracePeriod);
        }

        if (Over)
        {
            _overAt ??= at;
        }
    }

    /// <summary>Seconds since every extraction point was shut down and gone, or null while one is not (see <see cref="Over"/>).</summary>
    /// <param name="at">Server world time, in seconds.</param>
    /// <returns>The seconds, counted from the first <see cref="Advance"/> that found them gone.</returns>
    public double? OverFor(double at) => double.IsFinite(at) && _overAt is { } overAt ? Math.Max(0, at - overAt) : null;

    /// <summary>The shutdown players have to be warned of as the time left passes its warning: the latest one if it passed several.</summary>
    /// <param name="from">Seconds left as players saw them before.</param>
    /// <param name="to">Seconds left as they see them now.</param>
    /// <returns>The shutdown, or null when there is none to warn of. One that already happened needs no warning.</returns>
    public ExtractionPointShutdown? Warning(double from, double to) =>
        !double.IsFinite(from) || !double.IsFinite(to)
            ? null
            : All.FirstOrDefault(shutdown =>
                shutdown.WarnedAt < from && shutdown.WarnedAt >= to && shutdown.TimeLeft < to && _states.Get(shutdown.Point.Index).ShutAt is null);

    // Draws the points in service among the extraction points and the MultiProbe points, at least one, and shuts down the
    // others. Returns the indexes of the extraction points shut down.
    private HashSet<int> LeaveOut(IReadOnlyList<ExtractionPoint> points, int inService, int seed)
    {
        int[] pool = [.. Enumerable.Range(0, points.Count + (_probes?.Count ?? 0))];
        new Random(seed ^ ServiceSalt).Shuffle(pool);
        HashSet<int> leftOut = [];
        foreach (int place in pool.Skip(Math.Max(inService, 1)))
        {
            if (place >= points.Count)
            {
                _probes!.LeaveOut(place - points.Count);
                continue;
            }

            int index = points[place].Index;
            _states.ShutDown(index, 0);
            leftOut.Add(index);
        }

        return leftOut;
    }
}
