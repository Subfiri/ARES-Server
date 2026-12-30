namespace Ares.Host.Services.Inventory;

/// <summary>
/// When the Nomadic Envoys' weekly offers change: windows of <paramref name="Period"/> follow each other from
/// <paramref name="Start"/>, and window n sells the content's week n modulo the number of weeks, so the first window
/// sells the first week and the rotation starts again after the last.
/// </summary>
/// <param name="Start">The start of the window that sells the first week.</param>
/// <param name="Period">The length of a window.</param>
public sealed record EnvoyRotation(DateTimeOffset Start, TimeSpan Period)
{
    /// <summary>The default <see cref="Start"/>: Tuesday 2026-05-19, 13:00 UTC.</summary>
    public static DateTimeOffset DefaultStart { get; } = new(2026, 5, 19, 13, 0, 0, TimeSpan.Zero);

    /// <summary>The default <see cref="Period"/>: one week.</summary>
    public static TimeSpan DefaultPeriod { get; } = TimeSpan.FromDays(7);

    /// <summary>The default rotation.</summary>
    public static EnvoyRotation Default { get; } = new(DefaultStart, DefaultPeriod);

    /// <summary>The window holding <paramref name="now"/>, counted from the one that starts at <see cref="Start"/>; negative before it.</summary>
    public long Window(DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(Period, TimeSpan.Zero);
        long elapsed = (now - Start).Ticks;
        long window = elapsed / Period.Ticks;
        return elapsed < 0 && elapsed % Period.Ticks != 0 ? window - 1 : window;
    }

    /// <summary>The start of window <paramref name="window"/>, in Unix seconds.</summary>
    public long WindowStart(long window)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(Period, TimeSpan.FromSeconds(1));
        return checked(Start.ToUnixTimeSeconds() + checked(window * (long)Period.TotalSeconds));
    }

    /// <summary>The week of a rotation of <paramref name="weeks"/> weeks that window <paramref name="window"/> sells.</summary>
    public static int Week(long window, int weeks)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(weeks, 0);
        return (int)(((window % weeks) + weeks) % weeks);
    }
}
