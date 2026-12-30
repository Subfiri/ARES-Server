using Ares.Host.Services.Accounts;
using Ares.Host.Services.Identity;
using Ares.Host.Services.Status;
using Ares.Host.Services.Voice;

namespace Ares.Host.Tests;

/// <summary>
/// Fast deterministic unit tests for standalone Host.Services components:
/// RegistrationRateLimiter, VoiceTickets, RegistrationModes, IdentityTokens.IsUserId, and ReadinessStatus.
/// Runs without MongoDB or ARES_GAMEDATA_DIR.
/// </summary>
public sealed class HostServicesEdgeTests
{
    [Fact]
    public void Rate_limiter_rejects_non_positive_capacity_and_doubles_wait_up_to_24_hours()
    {
        TestClock clock = new();
        Assert.Throws<ArgumentOutOfRangeException>(() => new RegistrationRateLimiter(clock, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RegistrationRateLimiter(clock, -5));

        Assert.Equal(TimeSpan.FromSeconds(1), RegistrationRateLimiter.WaitDuration(0));
        Assert.Equal(TimeSpan.FromSeconds(1), RegistrationRateLimiter.WaitDuration(1));
        Assert.Equal(TimeSpan.FromSeconds(2), RegistrationRateLimiter.WaitDuration(2));
        Assert.Equal(TimeSpan.FromSeconds(4), RegistrationRateLimiter.WaitDuration(3));
        Assert.Equal(TimeSpan.FromHours(24), RegistrationRateLimiter.WaitDuration(20));
        Assert.Equal(TimeSpan.FromHours(24), RegistrationRateLimiter.WaitDuration(int.MaxValue));

        RegistrationRateLimiter limiter = new(clock);
        Assert.True(limiter.TryAcquire("203.0.113.10", out long retry, out _));
        Assert.Equal(0, retry);

        Assert.False(limiter.TryAcquire("203.0.113.10", out retry, out _));
        Assert.Equal(1, retry);

        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(limiter.TryAcquire("203.0.113.10", out _, out _));
        Assert.False(limiter.TryAcquire("203.0.113.10", out retry, out _));
        Assert.Equal(2, retry);

        // After 24h quiet time measured from the end of the last wait, counter resets to 1s.
        clock.Advance(TimeSpan.FromSeconds(2) + TimeSpan.FromHours(24));
        Assert.True(limiter.TryAcquire("203.0.113.10", out _, out _));
        Assert.False(limiter.TryAcquire("203.0.113.10", out retry, out _));
        Assert.Equal(1, retry);
    }

    [Fact]
    public void Rate_limiter_release_rolls_back_active_reservation_and_ignores_stale_tokens()
    {
        TestClock clock = new();
        RegistrationRateLimiter limiter = new(clock);

        limiter.Release(default);

        Assert.True(limiter.TryAcquire("198.51.100.1", out _, out RegistrationRateLimiter.WaitReservation first));
        limiter.Release(first);
        // Rolling back the first attempt lets the next attempt succeed immediately with a 1s wait.
        Assert.True(limiter.TryAcquire("198.51.100.1", out _, out RegistrationRateLimiter.WaitReservation second));
        Assert.False(limiter.TryAcquire("198.51.100.1", out long retry, out _));
        Assert.Equal(1, retry);

        // Stale token from the rolled-back reservation has no effect.
        limiter.Release(first);
        Assert.False(limiter.TryAcquire("198.51.100.1", out _, out _));

        // Second attempt followed by Release restores the previous wait window.
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(limiter.TryAcquire("198.51.100.1", out _, out RegistrationRateLimiter.WaitReservation third));
        limiter.Release(third);
        clock.Advance(TimeSpan.Zero);
        Assert.True(limiter.TryAcquire("198.51.100.1", out _, out _));
        Assert.False(limiter.TryAcquire("198.51.100.1", out retry, out _));
        Assert.Equal(2, retry);
        _ = second;
    }

    [Fact]
    public void Rate_limiter_normalizes_ipv4_mapped_and_ipv6_prefix_and_evicts_at_capacity()
    {
        Assert.Equal("unknown", RegistrationRateLimiter.NormalizeAddress(null));
        Assert.Equal("unknown", RegistrationRateLimiter.NormalizeAddress("   "));
        Assert.Equal("not-an-ip", RegistrationRateLimiter.NormalizeAddress("  not-an-ip "));
        Assert.Equal("192.0.2.1", RegistrationRateLimiter.NormalizeAddress("::ffff:192.0.2.1"));
        Assert.Equal("2001:db8:abcd:12::/64", RegistrationRateLimiter.NormalizeAddress("2001:db8:abcd:12::1"));
        Assert.Equal("2001:db8:abcd:12::/64", RegistrationRateLimiter.NormalizeAddress("2001:db8:abcd:12:ffff:ffff:ffff:ffff"));

        TestClock clock = new();
        RegistrationRateLimiter limiter = new(clock, maxTrackedAddresses: 2);
        Assert.True(limiter.TryAcquire("2001:db8:abcd:12::1", out _, out _));
        Assert.False(limiter.TryAcquire("2001:db8:abcd:12::2", out _, out _));

        Assert.True(limiter.TryAcquire("192.0.2.10", out _, out _));
        // Inserting a third address evicts the earliest entry (2001:db8:abcd:12::/64).
        Assert.True(limiter.TryAcquire("192.0.2.20", out _, out _));
        Assert.True(limiter.TryAcquire("2001:db8:abcd:12::1", out _, out _));
    }

    [Fact]
    public void Voice_tickets_validate_inputs_expire_at_six_hours_and_prune_on_issue()
    {
        TestClock clock = new();
        VoiceTickets tickets = new(clock);

        Assert.Throws<ArgumentException>(() => tickets.Issue(" ", 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => tickets.Issue("room-1", 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => tickets.Issue("room-1", -1));
        Assert.Null(tickets.Find(null));
        Assert.Null(tickets.Find("   "));
        Assert.Null(tickets.Find("missing"));

        string token = tickets.Issue("room-a", 42);
        Assert.NotNull(tickets.Find(token));
        Assert.Equal(("room-a", 42L), (tickets.Find(token)!.RoomId, tickets.Find(token)!.UserId));

        // Exactly 6 hours is still valid; 1ms past expires.
        clock.Advance(TimeSpan.FromHours(6));
        Assert.NotNull(tickets.Find(token));
        clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Null(tickets.Find(token));

        // Issuing a fresh token prunes the expired one while keeping the new one.
        string fresh = tickets.Issue("room-b", 99);
        Assert.Null(tickets.Find(token));
        Assert.NotNull(tickets.Find(fresh));

        // Moving clock backward before issuance rejects the token.
        TestClock backwards = new();
        VoiceTickets backTickets = new(backwards);
        string backToken = backTickets.Issue("room-c", 7);
        backwards.Advance(TimeSpan.FromSeconds(-1));
        Assert.Null(backTickets.Find(backToken));
    }

    [Fact]
    public void Registration_modes_round_trip_and_reject_non_canonical_values()
    {
        Assert.Equal("off", RegistrationMode.Off.ToWireValue());
        Assert.Equal("invite", RegistrationMode.Invite.ToWireValue());
        Assert.Equal("open", RegistrationMode.Open.ToWireValue());
        Assert.Equal("off", ((RegistrationMode)999).ToWireValue());

        Assert.True(RegistrationModes.TryParse("off", out RegistrationMode off) && off == RegistrationMode.Off);
        Assert.True(RegistrationModes.TryParse("invite", out RegistrationMode invite) && invite == RegistrationMode.Invite);
        Assert.True(RegistrationModes.TryParse("open", out RegistrationMode open) && open == RegistrationMode.Open);
        Assert.False(RegistrationModes.TryParse("Open", out _));
        Assert.False(RegistrationModes.TryParse(" invite ", out _));
        Assert.False(RegistrationModes.TryParse(null, out _));
        Assert.False(RegistrationModes.TryParse("closed", out _));
    }

    [Fact]
    public void Identity_is_user_id_accepts_canonical_positive_longs_and_rejects_invalid_strings()
    {
        Assert.True(IdentityTokens.IsUserId("1", out long one) && one == 1);
        Assert.True(IdentityTokens.IsUserId(long.MaxValue.ToString(), out long max) && max == long.MaxValue);

        string[] invalid = [string.Empty, " ", "0", "01", "-1", "+1", "12a", "9223372036854775808", "123456789012345678901"];
        foreach (string candidate in invalid)
        {
            Assert.False(IdentityTokens.IsUserId(candidate, out _), $"Expected '{candidate}' to be rejected.");
        }

        Assert.False(IdentityTokens.IsUserId(null, out _));
    }

    [Fact]
    public void Readiness_status_evaluates_flags_and_swallows_mongo_probe_exceptions()
    {
        Assert.Throws<ArgumentNullException>(() => ReadinessStatus.Evaluate(null!, true, true, RegistrationMode.Open));

        ReadinessStatus ready = ReadinessStatus.Evaluate(() => true, true, true, RegistrationMode.Invite);
        Assert.True(ready.Ready);
        Assert.Equal("ready", ready.Status);
        Assert.True(ready.MongoReachable);
        Assert.True(ready.GameDataLoaded);
        Assert.True(ready.Config.MatchmakingEnabled);
        Assert.Equal("invite", ready.Config.Registration);

        ReadinessStatus noData = ReadinessStatus.Evaluate(() => true, false, false, RegistrationMode.Off);
        Assert.False(noData.Ready);
        Assert.Equal("not_ready", noData.Status);
        Assert.True(noData.MongoReachable);
        Assert.False(noData.GameDataLoaded);

        ReadinessStatus mongoDown = ReadinessStatus.Evaluate(() => throw new InvalidOperationException("secret-uri"), true, false, RegistrationMode.Open);
        Assert.False(mongoDown.Ready);
        Assert.Equal("not_ready", mongoDown.Status);
        Assert.False(mongoDown.MongoReachable);
        Assert.Equal("open", mongoDown.Config.Registration);
    }
}
