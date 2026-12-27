using Ares.Raid.World.Players;

namespace Ares.Raid.Tests.World;

/// <summary>Focused unit tests for <see cref="PlayerDeparture"/>.</summary>
public sealed class PlayerDepartureTests
{
    [Fact]
    public void New_departure_starts_idle_with_empty_summary()
    {
        PlayerDeparture departure = new();

        Assert.False(departure.Departed);
        Assert.False(departure.Transitioning);
        Assert.Equal(string.Empty, departure.Summary);
    }

    [Fact]
    public void Request_succeeds_once_and_rejects_duplicates()
    {
        PlayerDeparture departure = new();

        Assert.True(departure.Request());
        Assert.False(departure.Request());
        // Still waiting for the next Service tick before Departed turns true.
        Assert.False(departure.Departed);
    }

    [Fact]
    public void Copy_isolates_operator_request_state()
    {
        PlayerDeparture original = new();
        PlayerDeparture copy = original.Copy();

        Assert.True(copy.Request());
        Assert.False(copy.Request());
        Assert.True(original.Request());
    }
}
