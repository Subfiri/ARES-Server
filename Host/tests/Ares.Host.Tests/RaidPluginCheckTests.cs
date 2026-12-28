using System.Net;
using Ares.Common.Game;
using Ares.Common.Game.Plugins;
using Ares.Common.Logging;
using Ares.Common.Testing;
using Ares.Host.Services.Matchmaking;

namespace Ares.Host.Tests;

/// <summary>What Host makes of the answers of an ARES-Raid that checks plugins, with a script in its place.</summary>
public sealed class RaidPluginCheckTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("ares-plugin-check-").FullName;
    private readonly StringWriter _log = new();

    public void Dispose()
    {
        _log.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void Plugins_that_work_are_checked_with_the_arguments_of_a_raid()
    {
        Check($$"""
            printf '%s\n' "$@" > '{{_directory}}/arguments'
            echo '{"game_data":"loaded"}'
            echo '{"plugin":"tested","plugin_message":"hello"}'
            """);

        string[] arguments = File.ReadAllLines(Path.Combine(_directory, "arguments"));
        Assert.Equal("--check-plugins", arguments[^1]);
        Assert.Equal(["--plugins-dir", "copies"], arguments[^3..^1]);
        Assert.Contains("TheDam", arguments);
        string log = _log.ToString();
        Assert.Contains("\"plugin_message\":\"hello\"", log, StringComparison.Ordinal);
        Assert.Contains("\"plugin_check\":\"passed\"", log, StringComparison.Ordinal);
        Assert.DoesNotContain("game_data", log, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_raids_with_patches_run_without_what_loses_them()
    {
        const string Script = """
            echo "{\"plugin\":\"tested\",\"patched_methods\":\"Some.Method $DOTNET_ReadyToRun $DOTNET_TieredCompilation\"}"
            """;

        Assert.Equal("Some.Method 0 0", Check(Script, patches: true)["tested"]);
        Assert.Equal("Some.Method", Check(Script)["tested"].Trim());
    }

    [Theory]
    [InlineData("""echo '{"level":"ERROR","plugin_exception":"plugin tested: broken"}'; echo 'ARES-Raid: cannot start' >&2; exit 2""", "plugin tested: broken")]
    [InlineData("echo 'ARES-Raid: cannot start: no game data' >&2; exit 2", "could not check the plugins with code for raids: ARES-Raid: cannot start: no game data")]
    [InlineData("exit 7", "it ended with code 7")]
    [InlineData("""echo '{"plugin":"tested","hook":"OnStarted","stuck_seconds":5}'; exec sleep 60""", "plugin tested: OnStarted did not finish within 2 seconds", 2)]
    public void A_check_that_fails_stops_Host_and_says_why(string script, string expected, int limit = 60) =>
        Assert.Contains(expected, Assert.Throws<PluginException>(() => Check(script, limit)).Message, StringComparison.Ordinal);

    [Fact]
    public void Without_plugins_for_raids_nothing_is_started()
    {
        RaidPluginCheck.Run(Launch("missing", plugins: null), Scenarios(), new JsonEventLog(_log));
        Assert.Empty(_log.ToString());

        Assert.Contains("could not be started", Assert.Throws<PluginException>(() => RaidPluginCheck.Run(Launch("missing"), Scenarios(), new JsonEventLog(_log))).Message, StringComparison.Ordinal);
    }

    private IReadOnlyDictionary<string, string> Check(string script, int limit = 60, bool patches = false)
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("The stand-in for ARES-Raid is a shell script.");
            return null!;
        }

        string file = Path.Combine(_directory, "raid.sh");
        File.WriteAllText(file, "#!/bin/sh\n" + script);
        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return RaidPluginCheck.Run(Launch(file) with { HasPatches = patches }, Scenarios(), new JsonEventLog(_log), TimeSpan.FromSeconds(limit));
    }

    private static RaidScenarios Scenarios() => RaidScenarios.Of(SyntheticGameData.Create(), MapConditionPlan.None);

    private RaidLaunch Launch(string executable, string? plugins = "copies") =>
        new(executable, "token", "secret", IPAddress.Loopback, "host", 7777, 17778, 16, null, null, RaidSettings.Default, null, _directory) { PluginsDirectory = plugins };
}
