using Ares.Host.Services.Inventory;

namespace Ares.Host.Tests;

/// <summary>Window numbering, start timestamps, and week wrap-around for <see cref="EnvoyRotation"/>.</summary>
public sealed class EnvoyRotationTests
{
    [Fact]
    public void Default_matches_tuesday_2026_05_19_weekly_rotation()
    {
        Assert.Equal(new DateTimeOffset(2026, 5, 19, 13, 0, 0, TimeSpan.Zero), EnvoyRotation.DefaultStart);
        Assert.Equal(TimeSpan.FromDays(7), EnvoyRotation.DefaultPeriod);
        Assert.Equal(EnvoyRotation.DefaultStart, EnvoyRotation.Default.Start);
        Assert.Equal(EnvoyRotation.DefaultPeriod, EnvoyRotation.Default.Period);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(6, 0)]
    [InlineData(7, 1)]
    [InlineData(14, 2)]
    [InlineData(-7, -1)]
    [InlineData(-14, -2)]
    public void Window_advances_on_exact_period_boundaries(int daysOffset, long expected)
    {
        EnvoyRotation rotation = EnvoyRotation.Default;
        Assert.Equal(expected, rotation.Window(rotation.Start.AddDays(daysOffset)));
    }

    [Fact]
    public void Window_floors_negative_partial_periods_away_from_zero()
    {
        EnvoyRotation rotation = EnvoyRotation.Default;
        Assert.Equal(-1, rotation.Window(rotation.Start.AddTicks(-1)));
        Assert.Equal(-1, rotation.Window(rotation.Start.AddDays(-6)));
        Assert.Equal(-2, rotation.Window(rotation.Start.AddDays(-7).AddTicks(-1)));
        Assert.Equal(0, rotation.Window(rotation.Start.AddDays(7).AddTicks(-1)));
    }

    [Fact]
    public void Window_start_returns_unix_seconds_for_positive_zero_and_negative_windows()
    {
        EnvoyRotation rotation = new(new DateTimeOffset(2026, 5, 19, 13, 0, 0, TimeSpan.Zero), TimeSpan.FromHours(12));
        long startUnix = rotation.Start.ToUnixTimeSeconds();
        long periodSeconds = (long)rotation.Period.TotalSeconds;

        Assert.Equal(startUnix, rotation.WindowStart(0));
        Assert.Equal(startUnix + (3 * periodSeconds), rotation.WindowStart(3));
        Assert.Equal(startUnix - (2 * periodSeconds), rotation.WindowStart(-2));
    }

    [Theory]
    [InlineData(0, 4, 0)]
    [InlineData(1, 4, 1)]
    [InlineData(4, 4, 0)]
    [InlineData(7, 4, 3)]
    [InlineData(-1, 4, 3)]
    [InlineData(-4, 4, 0)]
    [InlineData(-5, 4, 3)]
    [InlineData(10, 1, 0)]
    public void Week_wraps_non_negative_and_negative_windows_into_rotation(long window, int weeks, int expected) =>
        Assert.Equal(expected, EnvoyRotation.Week(window, weeks));
}
