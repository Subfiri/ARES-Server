using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Ares.Common.Logging;
using Ares.Host.Services;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Identity;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Players;
using Ares.Host.Services.Status;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Ares.Host.Tests;

public sealed class RegistrationTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly ManualClock _clock = new();
    private readonly AccountDirectory _accounts;
    private readonly InviteDirectory _invites;

    public RegistrationTests()
    {
        _database.Store.Initialize();
        _accounts = new AccountDirectory(_database.Store, _clock);
        _invites = new InviteDirectory(_database.Store, _clock);
    }

    public void Dispose() => _database.Dispose();

    private static RegisterRequest ValidRequest(string name, string? invite = null, int iterations = Srp.DefaultIterations)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(Srp.SaltBytes);
        byte[] verifier = Srp.Verifier("correct horse", salt, iterations);
        return new RegisterRequest(name, Convert.ToBase64String(salt), Convert.ToBase64String(verifier), iterations, invite);
    }

    private RegistrationService NewService(RegistrationMode mode, RegistrationRateLimiter? limiter = null) =>
        new(mode, _accounts, limiter ?? new RegistrationRateLimiter(_clock), new JsonEventLog(TextWriter.Null));

    [Fact]
    public void Off_mode_rejects_registration()
    {
        RegistrationService service = NewService(RegistrationMode.Off);

        ServiceReply reply = service.Register(ValidRequest("Alice"), "198.51.100.1");

        Assert.Equal(403, reply.StatusCode);
        Assert.Null(_accounts.Find("Alice"));
    }

    [Fact]
    public void Open_mode_creates_an_account_from_srp_verifier_and_allows_sign_in()
    {
        RegistrationService service = NewService(RegistrationMode.Open);
        SignInService signIn = new(_accounts, new LauncherTokens(RandomNumberGenerator.GetBytes(32), "http://host.test/", _accounts, _clock),
            new JsonEventLog(TextWriter.Null), _clock);

        ServiceReply reply = service.Register(ValidRequest("Alice"), "198.51.100.2");

        Assert.Equal(200, reply.StatusCode);
        Assert.Equal("Alice", Assert.IsType<RegisterResponse>(reply.Body).Name);
        Assert.Equal(200, SrpClient.SignIn(signIn, "alice", "correct horse").Reply.StatusCode);
        Assert.Equal(401, SrpClient.SignIn(signIn, "alice", "wrong horse").Reply.StatusCode);
    }

    [Fact]
    public void Open_mode_validates_fields_requires_exact_iterations_and_rejects_duplicate_names()
    {
        RegistrationService service = NewService(RegistrationMode.Open);
        byte[] validSalt = RandomNumberGenerator.GetBytes(Srp.SaltBytes);
        byte[] validVerifier = Srp.Verifier("correct horse", validSalt, Srp.DefaultIterations);

        Assert.Equal(400, service.Register(new RegisterRequest("ab", Convert.ToBase64String(validSalt), Convert.ToBase64String(validVerifier), Srp.DefaultIterations), "198.51.100.3").StatusCode);
        Assert.Equal(400, service.Register(new RegisterRequest("Alice", "AA==", Convert.ToBase64String(validVerifier), Srp.DefaultIterations), "198.51.100.3").StatusCode);
        Assert.Equal(400, service.Register(new RegisterRequest("Alice", Convert.ToBase64String(validSalt), Convert.ToBase64String(new byte[Srp.ModulusBytes]), Srp.DefaultIterations), "198.51.100.3").StatusCode);
        Assert.Equal(400, service.Register(new RegisterRequest("Alice", Convert.ToBase64String(validSalt), Convert.ToBase64String(validVerifier), Srp.DefaultIterations - 1), "198.51.100.3").StatusCode);
        Assert.Equal(400, service.Register(new RegisterRequest("Alice", Convert.ToBase64String(validSalt), Convert.ToBase64String(validVerifier), Srp.DefaultIterations + 1), "198.51.100.3").StatusCode);
        // Invalid requests do not start a throttle wait, so the duplicate check still runs immediately.
        Assert.Equal(409, service.Register(ValidRequest(TestDatabase.AccountName.ToUpperInvariant()), "198.51.100.3").StatusCode);
    }

    [Fact]
    public void Invite_mode_does_not_reveal_existing_names_without_a_valid_invite()
    {
        RegistrationService service = NewService(RegistrationMode.Invite);

        ServiceReply missing = service.Register(ValidRequest(TestDatabase.AccountName), "198.51.100.4");
        _clock.Advance(TimeSpan.FromSeconds(1));
        ServiceReply bogus = service.Register(ValidRequest(TestDatabase.AccountName, invite: "0000-0000-0000-0000"), "198.51.100.4");

        Assert.Equal(403, missing.StatusCode);
        Assert.Equal("invalid_invite", ErrorCode(missing));
        Assert.Equal(403, bogus.StatusCode);
        Assert.Equal("invalid_invite", ErrorCode(bogus));
    }

    [Fact]
    public void Invite_mode_checks_name_after_invite_without_consuming_it_and_consumes_once_on_success()
    {
        RegistrationService service = NewService(RegistrationMode.Invite);
        (_, string code) = _invites.Create();

        // Valid invite + taken name -> 409 name_taken, invite stays usable and counts against throttle.
        ServiceReply taken = service.Register(ValidRequest(TestDatabase.AccountName, invite: code), "198.51.100.5");
        Assert.Equal(409, taken.StatusCode);
        Assert.Equal("name_taken", ErrorCode(taken));
        Assert.Single(_invites.List());

        // After the 1 s wait, same invite + free name -> 200, invite consumed and wait rolled back.
        _clock.Advance(TimeSpan.FromSeconds(1));
        ServiceReply created = service.Register(ValidRequest("Alice", invite: code.ToLowerInvariant()), "198.51.100.5");
        Assert.Equal(200, created.StatusCode);
        Assert.Empty(_invites.List());

        // The player and their Embark account have ids of their own.
        Account alice = _accounts.Find("Alice")!;
        Assert.NotEqual(alice.UserId, alice.Record.EmbarkUserId);

        // Reusing the same invite -> 403 invalid_invite (even for an existing name).
        ServiceReply reused = service.Register(ValidRequest("Alice", invite: code), "198.51.100.6");
        Assert.Equal(403, reused.StatusCode);
        Assert.Equal("invalid_invite", ErrorCode(reused));
    }

    [Fact]
    public async Task Invite_consumption_is_atomic_under_concurrency()
    {
        RegistrationService service = NewService(RegistrationMode.Invite);
        (_, string code) = _invites.Create();
        RegisterRequest first = ValidRequest("PlayerOne", invite: code);
        RegisterRequest second = ValidRequest("PlayerTwo", invite: code);

        ServiceReply[] replies = await Task.WhenAll(
            Task.Run(() => service.Register(first, "198.51.100.10"), TestContext.Current.CancellationToken),
            Task.Run(() => service.Register(second, "198.51.100.11"), TestContext.Current.CancellationToken));

        Assert.Single(replies, reply => reply.StatusCode == 200);
        Assert.Single(replies, reply => reply.StatusCode == 403 && ErrorCode(reply) == "invalid_invite");
        Assert.Empty(_invites.List());
    }

    [Fact]
    public void Invites_are_hashed_in_storage_and_can_be_revoked_by_id_or_code()
    {
        (string id, string code) = _invites.Create();
        string stored = _database.Native.GetCollection<BsonDocument>("invites").Find(FilterDefinition<BsonDocument>.Empty).ToList(TestContext.Current.CancellationToken).ToJson();
        Assert.DoesNotContain(code, stored, StringComparison.OrdinalIgnoreCase);

        Assert.True(_invites.Revoke(id));
        Assert.False(_invites.Revoke(id));
        Assert.Empty(_invites.List());

        (_, string other) = _invites.Create();
        Assert.True(_invites.Revoke(other));
        Assert.Empty(_invites.List());
    }

    [Fact]
    public void Rate_limiter_backs_off_exponentially_returns_retry_after_and_resets_after_quiet_day()
    {
        RegistrationRateLimiter limiter = new(_clock);
        RegistrationService invite = NewService(RegistrationMode.Invite, limiter);

        // 1st counted failure -> 1 s wait.
        Assert.Equal(403, invite.Register(ValidRequest("UserFive", invite: "BAD-1"), "203.0.113.9").StatusCode);
        ServiceReply blocked = invite.Register(ValidRequest("UserFive", invite: "BAD-2"), "203.0.113.9");
        Assert.Equal(429, blocked.StatusCode);
        Assert.Equal("rate_limited", ErrorCode(blocked));
        Assert.Equal(1, RetryAfter(blocked));

        // 2nd counted failure -> 2 s wait.
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(403, invite.Register(ValidRequest("UserFive", invite: "BAD-2"), "203.0.113.9").StatusCode);
        blocked = invite.Register(ValidRequest("UserFive", invite: "BAD-3"), "203.0.113.9");
        Assert.Equal(429, blocked.StatusCode);
        Assert.Equal(2, RetryAfter(blocked));

        // Waiting 1 s and retrying during the wait does not change the counter.
        _clock.Advance(TimeSpan.FromSeconds(1));
        blocked = invite.Register(ValidRequest("UserFive", invite: "BAD-3"), "203.0.113.9");
        Assert.Equal(429, blocked.StatusCode);
        Assert.Equal(1, RetryAfter(blocked));

        // 3rd counted failure -> 4 s wait.
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(403, invite.Register(ValidRequest("UserFive", invite: "BAD-3"), "203.0.113.9").StatusCode);
        blocked = invite.Register(ValidRequest("UserFive", invite: "BAD-4"), "203.0.113.9");
        Assert.Equal(429, blocked.StatusCode);
        Assert.Equal(4, RetryAfter(blocked));

        // 24 hours after the end of the last wait resets back to 1 s.
        _clock.Advance(TimeSpan.FromSeconds(4) + TimeSpan.FromHours(24));
        Assert.Equal(403, invite.Register(ValidRequest("UserFive", invite: "BAD-4"), "203.0.113.9").StatusCode);
        blocked = invite.Register(ValidRequest("UserFive", invite: "BAD-5"), "203.0.113.9");
        Assert.Equal(429, blocked.StatusCode);
        Assert.Equal(1, RetryAfter(blocked));

        Assert.Equal(TimeSpan.FromHours(24), RegistrationRateLimiter.WaitDuration(30));
    }

    [Fact]
    public void Successful_invite_rolls_back_wait_while_open_creation_counts()
    {
        RegistrationRateLimiter limiter = new(_clock);
        RegistrationService invite = NewService(RegistrationMode.Invite, limiter);
        (_, string code1) = _invites.Create();
        (_, string code2) = _invites.Create();

        Assert.Equal(200, invite.Register(ValidRequest("InviteOne", invite: code1), "203.0.113.20").StatusCode);
        // No wait after successful invite sign-up.
        Assert.Equal(200, invite.Register(ValidRequest("InviteTwo", invite: code2), "203.0.113.20").StatusCode);

        RegistrationService open = NewService(RegistrationMode.Open, limiter);
        Assert.Equal(200, open.Register(ValidRequest("OpenOne"), "203.0.113.21").StatusCode);
        ServiceReply blocked = open.Register(ValidRequest("OpenTwo"), "203.0.113.21");
        Assert.Equal(429, blocked.StatusCode);
        Assert.Equal(1, RetryAfter(blocked));
    }

    [Fact]
    public void Rate_limiter_normalizes_ipv6_to_64_and_ipv4_mapped_to_ipv4()
    {
        Assert.Equal("2001:db8:abcd:1::/64", RegistrationRateLimiter.NormalizeAddress("2001:0db8:abcd:0001:1111:2222:3333:4444"));
        Assert.Equal("2001:db8:abcd:1::/64", RegistrationRateLimiter.NormalizeAddress("2001:db8:abcd:1::ffff"));
        Assert.Equal("203.0.113.5", RegistrationRateLimiter.NormalizeAddress("::ffff:203.0.113.5"));

        RegistrationRateLimiter limiter = new(_clock);
        Assert.True(limiter.TryAcquire("2001:db8:abcd:1::1", out _, out _));
        Assert.False(limiter.TryAcquire("2001:db8:abcd:1::2", out long retry, out _));
        Assert.Equal(1, retry);

        Assert.True(limiter.TryAcquire("::ffff:203.0.113.5", out _, out _));
        Assert.False(limiter.TryAcquire("203.0.113.5", out retry, out _));
        Assert.Equal(1, retry);
    }

    [Fact]
    public void Rate_limiter_evicts_entry_whose_wait_ends_first_when_full()
    {
        RegistrationRateLimiter limiter = new(_clock, maxTrackedAddresses: 2);

        // Address A gets a 1 s wait, then after 1 s a 2 s wait (ends at t=3).
        Assert.True(limiter.TryAcquire("198.51.100.1", out _, out _));
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(limiter.TryAcquire("198.51.100.1", out _, out _));
        // Address B gets a 1 s wait at t=1 (ends at t=2, earlier than A).
        Assert.True(limiter.TryAcquire("198.51.100.2", out _, out _));

        // Adding address C evicts B (wait ends at t=2) while keeping A (wait ends at t=3).
        Assert.True(limiter.TryAcquire("198.51.100.3", out _, out _));
        Assert.False(limiter.TryAcquire("198.51.100.1", out _, out _));
        Assert.True(limiter.TryAcquire("198.51.100.2", out _, out _));
    }

    [Fact]
    public void Host_commands_redact_invite_codes_in_command_and_reply()
    {
        Assert.Equal("invite revoke ********", HostCommands.Redact("invite revoke ABCD-1234-EF56-7890"));
        Assert.Null(HostCommands.Redact("invite revoke 1a2b3c4d"));
        Assert.Equal("Invite 1a2b3c4d created: ******** (one-time use)",
            HostCommands.RedactReply("invite create", "Invite 1a2b3c4d created: ABCD-1234-EF56-7890 (one-time use)"));
        Assert.Equal("Invite ******** revoked.",
            HostCommands.RedactReply("invite revoke ABCD-1234-EF56-7890", "Invite ABCD-1234-EF56-7890 revoked."));
    }

    [Fact]
    public void Console_invite_commands_create_list_and_revoke_codes()
    {
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        using PlayerRegistry players = new(_database.Store, _accounts, SyntheticHost.Catalog(Path.Combine(_database.Directory, "content")),
            new RaidScenarios([]), null, new JsonEventLog(TextWriter.Null), _clock);
        console.Attach(new HostServices(_accounts, players, null, Invites: _invites));

        console.ExecuteCommand("invite create", () => { });
        InviteSummary created = Assert.Single(_invites.List());
        console.ExecuteCommand("invite list", () => { });
        console.ExecuteCommand($"invite revoke {created.Id}", () => { });
        console.ExecuteCommand("invite revoke missing", () => { });

        string text = output.ToString();
        Assert.Contains($"Invite {created.Id} created:", text, StringComparison.Ordinal);
        Assert.Contains("(one-time use)", text, StringComparison.Ordinal);
        Assert.Contains("1 unused invite(s).", text, StringComparison.Ordinal);
        Assert.Contains($"Invite {created.Id} revoked.", text, StringComparison.Ordinal);
        Assert.Contains("No unused invite missing.", text, StringComparison.Ordinal);
        Assert.Empty(_invites.List());
    }

    private static string ErrorCode(ServiceReply reply) =>
        JsonSerializer.SerializeToElement(reply.Body).GetProperty("error").GetString()!;

    private static long RetryAfter(ServiceReply reply) =>
        JsonSerializer.SerializeToElement(reply.Body).GetProperty("retry_after").GetInt64();

    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now += delta;
    }
}

public sealed class RegistrationEndpointTests
{
    [Theory]
    [InlineData(RegistrationMode.Off, "off")]
    [InlineData(RegistrationMode.Invite, "invite")]
    [InlineData(RegistrationMode.Open, "open")]
    public async Task Status_endpoint_reports_registration_mode(RegistrationMode mode, string expected)
    {
        await using HostHarness host = HostHarness.SyntheticWith(mode);
        await host.InitializeAsync();
        using HttpClient client = host.Anonymous();

        JsonElement status = await HostHarness.Json(await client.GetAsync(PublicStatus.Path, TestContext.Current.CancellationToken));

        Assert.Equal(expected, status.GetProperty("registration").GetString());
    }

    [Fact]
    public async Task Http_register_endpoint_works_end_to_end_in_invite_mode()
    {
        await using HostHarness host = HostHarness.SyntheticWith(RegistrationMode.Invite);
        await host.InitializeAsync();
        using HttpClient client = host.Anonymous();
        (_, string code) = host.Invites.Create();

        byte[] salt = RandomNumberGenerator.GetBytes(Srp.SaltBytes);
        byte[] verifier = Srp.Verifier("correct horse", salt, Srp.DefaultIterations);
        HttpResponseMessage response = await client.PostAsJsonAsync(RegistrationService.Path,
            new { name = "NewRaider", salt = Convert.ToBase64String(salt), verifier = Convert.ToBase64String(verifier), iterations = Srp.DefaultIterations, invite = code },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        (string bearer, _) = await host.LauncherSignIn("NewRaider", "correct horse");
        Assert.NotEmpty(bearer);
    }
}
