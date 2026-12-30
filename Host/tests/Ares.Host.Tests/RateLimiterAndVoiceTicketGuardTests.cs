using Ares.Host.Services.Accounts;
using Ares.Host.Services.Voice;

namespace Ares.Host.Tests;

/// <summary>
/// Deterministic synthetic unit tests for <see cref="RegistrationRateLimiter"/> bounds/eviction and
/// <see cref="VoiceTickets"/> input and clock-skew guards.
/// </summary>
public sealed class RateLimiterAndVoiceTicketGuardTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void RegistrationRateLimiter_rejects_non_positive_max_tracked_addresses(int invalidMax)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new RegistrationRateLimiter(new MutableTimeProvider(DateTimeOffset.UnixEpoch), invalidMax));
    }

    [Fact]
    public void RegistrationRateLimiter_evicts_oldest_when_at_capacity()
    {
        MutableTimeProvider clock = new(new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero));
        RegistrationRateLimiter limiter = new(clock, maxTrackedAddresses: 1);

        Assert.True(limiter.TryAcquire("203.0.113.1", out _, out _));
        Assert.False(limiter.TryAcquire("203.0.113.1", out long retryAfter, out _));
        Assert.Equal(1, retryAfter);

        // Acquiring a new address evicts the single existing slot.
        Assert.True(limiter.TryAcquire("203.0.113.2", out _, out _));
        Assert.True(limiter.TryAcquire("203.0.113.1", out _, out _));
    }

    [Fact]
    public void RegistrationRateLimiter_WaitDuration_caps_at_24_hours()
    {
        Assert.Equal(TimeSpan.FromSeconds(1), RegistrationRateLimiter.WaitDuration(0));
        Assert.Equal(TimeSpan.FromSeconds(1), RegistrationRateLimiter.WaitDuration(1));
        Assert.Equal(TimeSpan.FromSeconds(2), RegistrationRateLimiter.WaitDuration(2));
        Assert.Equal(TimeSpan.FromHours(24), RegistrationRateLimiter.WaitDuration(int.MaxValue));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void VoiceTickets_Issue_rejects_blank_room_id(string invalidRoom)
    {
        VoiceTickets tickets = new(new MutableTimeProvider(DateTimeOffset.UnixEpoch));

        Assert.ThrowsAny<ArgumentException>(() => tickets.Issue(invalidRoom, 42));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-7)]
    public void VoiceTickets_Issue_rejects_non_positive_user_id(long invalidUserId)
    {
        VoiceTickets tickets = new(new MutableTimeProvider(DateTimeOffset.UnixEpoch));

        Assert.Throws<ArgumentOutOfRangeException>(() => tickets.Issue("room-1", invalidUserId));
    }

    [Fact]
    public void VoiceTickets_Find_handles_valid_expired_blank_and_backward_clock_tickets()
    {
        DateTimeOffset start = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        MutableTimeProvider clock = new(start);
        VoiceTickets tickets = new(clock);

        Assert.Null(tickets.Find(null));
        Assert.Null(tickets.Find(""));
        Assert.Null(tickets.Find("   "));

        string token = tickets.Issue("raid-alpha", 101);
        VoiceTicket? valid = tickets.Find(token);
        Assert.NotNull(valid);
        Assert.Equal("raid-alpha", valid.RoomId);
        Assert.Equal(101, valid.UserId);

        // Backward clock skew should not leave ticket valid.
        clock.Now = start.AddSeconds(-1);
        Assert.Null(tickets.Find(token));

        // Exactly at 6h is still valid; past 6h is expired.
        clock.Now = start.AddHours(6);
        Assert.NotNull(tickets.Find(token));

        clock.Now = start.AddHours(6).AddSeconds(1);
        Assert.Null(tickets.Find(token));
    }

    private sealed class MutableTimeProvider(DateTimeOffset initial) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = initial;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
