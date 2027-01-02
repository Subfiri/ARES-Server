using System.Text.Json;
using Ares.Host.Services.Accounts;
using Ares.Structs.Backend.Accounts;
using Ares.Structs.Backend.Bootstrap;
using Ares.Structs.Backend.Platform;
using Ares.Structs.Backend.Progression;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Ares.Host.Tests;

/// <summary>The first start of a new player: the account's mark for it, the keys and flags the client gets, and the console command.</summary>
public sealed class FirstStartTests : IAsyncLifetime
{
    private const string GraduatedAb = "UI.PersistentPlayerKey.FTUE.Graduated_AB";
    private const string MenuIntroduction = "UI.PersistentPlayerKey.FTUE.FE.Workshop";

    private readonly HostHarness _host = HostHarness.Synthetic();

    public ValueTask InitializeAsync() => _host.InitializeAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task An_account_from_before_first_starts_gets_the_same_keys_and_flags_as_ever()
    {
        BsonDocument settings = new()
        {
            ["persistentPlayerKeys"] = new BsonDocument
            {
                [MenuIntroduction] = new BsonDocument { ["value"] = "true", ["etag"] = "ares-host-1" },
                [PersistentPlayerKeyNames.Video1ASeen] = new BsonDocument { ["value"] = "false", ["etag"] = "ares-host-2" },
            },
            ["revision"] = 2L,
        };
        await _host.RestartAsync(() => _host.Database.Accounts.UpdateOne(FilterDefinition<BsonDocument>.Empty, Builders<BsonDocument>.Update.Set("settings", settings)));

        string keys = await Text(AccountPaths.GetPersistentPlayerKeys, new { });
        JsonElement manifest = await HostHarness.Json(await _host.Post(BootstrapPaths.Manifest, new { }));

        Assert.Equal("""
            {"persistentPlayerKeys":[
            {"key":"UI.PersistentPlayerKey.Account.HasSeenUpdateEmailModal","value":"true","etag":"ares-host-initial"},
            {"key":"UI.PersistentPlayerKey.FTUE.FE.Workshop","value":"true","etag":"ares-host-1"},
            {"key":"UI.PersistentPlayerKey.FTUE.FirstStartup.AccountCreatedSeen","value":"true","etag":"ares-host-initial"},
            {"key":"UI.PersistentPlayerKey.FTUE.FirstStartup.CharacterCreatorSeen","value":"true","etag":"ares-host-initial"},
            {"key":"UI.PersistentPlayerKey.FTUE.FirstStartup.Done","value":"true","etag":"ares-host-initial"},
            {"key":"UI.PersistentPlayerKey.FTUE.FirstStartup.Extracted","value":"true","etag":"ares-host-initial"},
            {"key":"UI.PersistentPlayerKey.FTUE.FirstStartup.OnboardingLevelFinished","value":"true","etag":"ares-host-initial"},
            {"key":"UI.PersistentPlayerKey.FTUE.FirstStartup.SettingsSeen","value":"true","etag":"ares-host-initial"},
            {"key":"UI.PersistentPlayerKey.FTUE.FirstStartup.Video1aSeen","value":"false","etag":"ares-host-2"},
            {"key":"UI.PersistentPlayerKey.FTUE.FirstStartup.Video1bSeen","value":"true","etag":"ares-host-initial"},
            {"key":"UI.PersistentPlayerKey.FTUE.Graduated","value":"true","etag":"ares-host-initial"}]}
            """.ReplaceLineEndings(""), keys);
        const string Flags = """{"gameflags.enable_skilltree_reset_ui":"true","gameflags.field_repair":"true","gameflags.enable_weapon_skins":"true","gameflags.enable_skilltree_revamp":"true","gameflags.turbulence_variable_wind_intensity":"true","gameflags.extractor_cycle_exposure":"true","gameflags.sprint_sustained_scramble":"true"}""";
        Assert.Equal((Flags, Flags), (manifest.GetProperty("partitioningBody").GetRawText(), manifest.GetProperty("nonPartitioningBody").GetRawText()));
        Assert.Equal(settings, _host.Database.Account["settings"]);
        await Text(AccountPaths.SetPersistentPlayerKeys, new { persistentPlayerKeys = new[] { new { key = MenuIntroduction, value = "2" } } });
        Assert.Equal(["persistentPlayerKeys", "revision"], _host.Database.Account["settings"].AsBsonDocument.Names);
    }

    [Fact]
    public async Task A_first_start_leaves_its_steps_open_and_turns_the_onboarding_on_until_long_after_it()
    {
        AccountStore account = _host.Players.Find(TestDatabase.UserId)!.Settings;
        Write(account, (PersistentPlayerKeyNames.FirstStartupExtracted, "true"), (MenuIntroduction, "true"), (GraduatedAb, "true"), ("UI.Other", "1"));

        account.BeginFirstStart();

        // The message about a created Embark ID is the one step that is never open.
        Assert.Equal(
            ["UI.Other", PersistentPlayerKeyNames.HasSeenUpdateEmailModal, PersistentPlayerKeyNames.AccountCreatedSeen, PersistentPlayerKeyNames.Graduated, GraduatedAb],
            account.GetKeys().Select(key => key.Key));
        Assert.Equal("true", account.GetKeys().Single(key => key.Key == PersistentPlayerKeyNames.AccountCreatedSeen).Value);
        Assert.Equal("true", await OnboardingFlag());
        Assert.False(await Extracted());

        // The client stores each step it finishes; the menu's introductions after the last one still need the flag.
        Write(account, (PersistentPlayerKeyNames.FirstStartupExtracted, "true"), (PersistentPlayerKeyNames.FirstStartupDone, "true"));

        Assert.True(account.HasFirstStart);
        Assert.Equal("true", await OnboardingFlag());
        Assert.True(await Extracted());
        Assert.True(new AccountStore(_host.Database.Store, TestDatabase.UserId).HasFirstStart);
    }

    [Fact]
    public async Task A_skipped_first_start_counts_as_done_whatever_the_client_stored_of_it()
    {
        AccountStore account = _host.Players.Find(TestDatabase.UserId)!.Settings;
        IReadOnlyList<PersistentPlayerKey> before = account.GetKeys();
        account.BeginFirstStart();
        Write(account, (PersistentPlayerKeyNames.SettingsSeen, "true"), (PersistentPlayerKeyNames.FirstStartupExtracted, "false"));

        Assert.True(account.SkipFirstStart());

        Assert.Equal(before, account.GetKeys());
        Assert.Null(await OnboardingFlag());
        Assert.False(_host.Database.Account["settings"].AsBsonDocument.Contains("firstStart"));
        Assert.False(account.SkipFirstStart());
    }

    [Fact]
    public async Task The_console_sends_an_account_through_its_first_start_and_leaves_the_inventory_alone()
    {
        await using StringWriter output = new();
        using HostConsole console = Console(output);
        AccountStore account = _host.Players.Find(TestDatabase.UserId)!.Settings;
        string inventory = _host.Database.InventoryJson;

        console.ExecuteCommand("account onboarding TESTER", () => { });
        Assert.True(account.HasFirstStart);
        console.ExecuteCommand("account onboarding tester OFF", () => { });
        Assert.False(account.HasFirstStart);
        console.ExecuteCommand("account onboarding tester off", () => { });
        console.ExecuteCommand("account onboarding nobody", () => { });
        console.ExecuteCommand("account onboarding tester on", () => { });

        string log = output.ToString();
        Assert.Contains("Account tester goes through the first start of a new account. Its inventory stays as it is.", log, StringComparison.Ordinal);
        Assert.Contains("The first start of account tester is done.", log, StringComparison.Ordinal);
        Assert.Contains("Account tester has no first start to skip.", log, StringComparison.Ordinal);
        Assert.Contains("No account nobody.", log, StringComparison.Ordinal);
        Assert.Contains("Use account ", log, StringComparison.Ordinal);
        Assert.DoesNotContain("restart the game", log, StringComparison.Ordinal);
        Assert.Equal(inventory, _host.Database.InventoryJson);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" off")]
    public async Task The_console_says_that_a_signed_in_player_has_to_restart_the_game(string off)
    {
        await using StringWriter output = new();
        using HostConsole console = Console(output);
        _host.Players.Find(TestDatabase.UserId)!.Settings.BeginFirstStart();
        await Text(PlatformPaths.Heartbeat, new { });

        console.ExecuteCommand("account onboarding tester" + off, () => { });

        Assert.Contains("tester is signed in and has to restart the game before anything changes.", output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("account onb", "account onboarding")]
    [InlineData("account onboarding tester o", "account onboarding tester off")]
    [InlineData("account ban tester o", "account ban tester o")]
    public async Task The_console_completes_the_command(string input, string expected)
    {
        await using StringWriter output = new();
        using HostConsole console = Console(output);
        foreach (char character in input)
        {
            console.HandleKey(new ConsoleKeyInfo(character, ConsoleKey.NoName, false, false, false), () => { }, 24);
        }

        console.HandleKey(new ConsoleKeyInfo('\0', ConsoleKey.Tab, false, false, false), () => { }, 24);

        Assert.Contains("> " + expected + "\e[0m", console.Render(120, 24), StringComparison.Ordinal);
    }

    private HostConsole Console(StringWriter output)
    {
        HostConsole console = new("plain", output);
        console.Attach(new HostServices(new AccountDirectory(_host.Database.Store, TimeProvider.System), _host.Players, null));
        return console;
    }

    private static void Write(AccountStore account, params (string Key, string Value)[] keys) =>
        Assert.Null(account.SetKeys([.. keys.Select(key => new PersistentPlayerKeyWrite(key.Key, key.Value))]).Error);

    private async Task<string> Text(string path, object body) =>
        await (await _host.Post(path, body)).EnsureSuccessStatusCode().Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

    private async Task<string?> OnboardingFlag()
    {
        JsonElement manifest = await HostHarness.Json(await _host.Post(BootstrapPaths.Manifest, new { }));
        return manifest.GetProperty("nonPartitioningBody").TryGetProperty("gameflags.enable_onboarding", out JsonElement flag) ? flag.GetString() : null;
    }

    private async Task<bool> Extracted() => (await _host.GetJson(ProgressionPaths.Ftue)).EnumerateObject().Single().Value.GetBoolean();
}
