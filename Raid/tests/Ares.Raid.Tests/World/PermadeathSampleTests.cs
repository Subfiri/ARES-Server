using Ares.Common.Game.Plugins;
using Ares.Common.Logging;
using Ares.Raid.World.Players;
using Ares.Raid.World.Plugins;

namespace Ares.Raid.Tests.World;

/// <summary>The half in the raids of the permadeath sample, installed as an operator would.</summary>
public sealed class PermadeathSampleTests : IDisposable
{
    private const string Sample = "permadeath";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-raid-permadeath-" + Guid.NewGuid().ToString("N"));
    private readonly StringWriter _log = new();

    public void Dispose()
    {
        _log.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    [Theory]
    [InlineData(PlayerDeathCause.Damage, null, "Damage")]
    [InlineData(PlayerDeathCause.Operator, null, null)]
    [InlineData(null, null, "Abandoned")]
    [InlineData(null, """{"leavingCounts": false, "keepCosmetics": true}""", null)]
    public void It_tells_Host_who_lost_their_raider(PlayerDeathCause? cause, string? settings, string? expected)
    {
        ScriptedPlayer session = new(plugins: Load(settings));
        session.Possess();
        if (cause is { } killed)
        {
            Assert.True(session.Member.Vitals.Kill(killed));
        }

        session.Worlds.Leave(session.Raid.MatchId, [42]);
        session.Raid.Tick(session.Now + 0.1);

        PlayerRaidEnd result = session.Worlds.Result(session.Raid.MatchId, 42)!;
        Assert.Equal(expected, result.Plugins?[Sample].GetProperty("Cause").GetString());
        Assert.Empty(_log.ToString());
    }

    // As its build leaves it, in a plugins folder.
    private RaidPlugins Load(string? settings)
    {
        string folder = Path.Combine(_directory, Sample);
        Directory.CreateDirectory(folder);
        foreach (string file in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, Sample)))
        {
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
        }

        // Its half in Host, which a raid does not load.
        File.WriteAllText(Path.Combine(folder, "Permadeath.Host.dll"), "");
        if (settings is not null)
        {
            File.WriteAllText(Path.Combine(folder, InstalledPlugin.SettingsFile), settings);
        }

        RaidPlugins plugins = RaidPlugins.Load(InstalledPlugins.Load(_directory, []), new JsonEventLog(_log));
        plugins.Start(TestGameData.Raid);
        return plugins;
    }
}
