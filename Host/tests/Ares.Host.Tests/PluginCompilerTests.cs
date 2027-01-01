using System.Net;
using System.Reflection;
using Ares.Common.Game;
using Ares.Common.Game.Plugins;
using Ares.Common.Logging;
using Ares.Common.Testing;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Ares.Host.Tests;

/// <summary>Plugins that come as source code, which Host compiles when it starts.</summary>
public sealed class PluginCompilerTests : IDisposable
{
    private const string Hosts = """, "hooks": 1, "host": "Tested.cs" """;

    private readonly string _directory = Directory.CreateTempSubdirectory("ares-plugin-source-").FullName;
    private readonly StringWriter _log = new();

    // The folder of the ARES-Raid that was built with these tests, which the project file names.
    private static string Raid { get; } = typeof(PluginCompilerTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(metadata => metadata.Key == "RaidDirectory").Value!;

    public void Dispose()
    {
        _log.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    [RealDataFact]
    public void Raids_load_what_Host_compiled()
    {
        InstallSource(_directory, "permadeath");
        InstallSource(_directory, "softer-falls");

        InstalledPlugins compiled = PluginCompiler.Compile(Load(), Raid);

        Assert.Equal([("AresHostPlugin.dll", "AresRaidPlugin.dll"), (null, "AresRaidPlugin.dll")], compiled.On.Select(plugin => (plugin.Manifest.Host, plugin.Manifest.Raid)));
        Assert.Equal([false, true], compiled.On.Select(HarmonyUse.InRaids));
        string token = Path.Combine(_directory, "token");
        File.WriteAllText(token, new string('t', 64));
        RaidLaunch launch = new(Path.Combine(Raid, OperatingSystem.IsWindows() ? "ARES-Raid.exe" : "ARES-Raid"), token, "secret", IPAddress.Loopback, "127.0.0.1", 7777, 17778, 16, null, null,
            RaidSettings.Default, RealGameData.Directory, ShippedContent.Directory)
        {
            PluginsDirectory = _directory,
            HasPatches = true,
        };
        IReadOnlyDictionary<string, string> patches = RaidPluginCheck.Run(launch, RaidScenarios.Of(RealGameData.Data, MapConditionPlan.None), new JsonEventLog(_log));

        Assert.Equal("Ares.Raid.World.Movement.FallDamage.Damage", Assert.Single(patches).Value);
        Assert.Contains("\"plugin\":\"softer-falls\",\"plugin_message\":\"a fall of 20 m takes", _log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Errors_name_the_plugin_the_file_and_the_line()
    {
        Install("tested", """, "hooks": 1, "host": "Host" """, ("Host/Broken.cs", "class Broken\n{\n    int _a = Gone.Member;\n}\n"), ("Shared.cs", "class Shared { string _b = 1; }"),
            ("Host/obj/Generated.cs", "generated"));

        string message = Assert.Throws<PluginException>(() => PluginCompiler.Compile(Load(), Raid)).Message;

        Assert.Equal("""
            plugin tested: its code does not compile with this version of ARES:
              Host/Broken.cs(3,14): CS0103: The name 'Gone' does not exist in the current context
              Shared.cs(1,28): CS0029: Cannot implicitly convert type 'int' to 'string'
            """, message, ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void Of_many_errors_only_the_first_are_shown()
    {
        Install("tested", Hosts, ("Tested.cs", string.Join('\n', Enumerable.Range(0, 12).Select(number => $"class C{number} : Gone{number};"))));

        Assert.EndsWith("\n  and 2 more", Assert.Throws<PluginException>(() => PluginCompiler.Compile(Load(), raid: null)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_half_has_its_own_files_and_the_shared_ones_and_can_use_what_is_internal()
    {
        // With a warning, and with an internal member of Host. The half for raids would not compile in Host.
        Install("tested", """, "hooks": 1, "host": "Tested.cs", "raid": "Other.cs" """,
            ("Tested.cs", """
                #warning on purpose
                public sealed class Tested : Ares.Host.Services.Plugins.HostPlugin
                {
                    public override void OnStarted(IServiceProvider services) => Plugin.Log(Shared.Text + Ares.Host.RaidProcesses.StartInfo(null!, []));
                }
                """),
            ("Shared.cs", "static class Shared { public const string Text = nameof(Shared); }"),
            ("Other.cs", "class Tested : Ares.Raid.World.Plugins.RaidPlugin;"));

        InstalledPlugins compiled = PluginCompiler.Compile(Load(), Raid);
        HostPlugins plugins = HostPlugins.Load(compiled, new JsonEventLog(_log));

        // The internal method is called with nothing, so it throws, and the plugin's file is named.
        using ServiceProvider services = new ServiceCollection().BuildServiceProvider();
        PluginException error = Assert.Throws<PluginException>(() => plugins.Start(services, _ => null!));
        Assert.StartsWith("plugin tested: OnStarted threw NullReferenceException", error.Message, StringComparison.Ordinal);
        Assert.Contains("Tested.cs:line 4", error.ToString(), StringComparison.Ordinal);
        Assert.Equal("AresRaidPlugin.dll", Assert.Single(Load().On).Manifest.Raid);
    }

    [Fact]
    public void A_raid_server_that_brings_its_own_dotnet_has_more_than_plugins_need()
    {
        Install("tested", """, "hooks": 1, "raid": "Tested.cs" """, ("Tested.cs", "class Tested : Ares.Raid.World.Plugins.RaidPlugin { public object Set { get; } = new HashSet<int>(); }"));
        DirectoryInfo raid = Directory.CreateTempSubdirectory("ares-raid-");
        try
        {
            foreach (string dll in Directory.EnumerateFiles(Raid, "*.dll").Append(typeof(object).Assembly.Location).Append(typeof(HashSet<>).Assembly.Location).Distinct())
            {
                File.Copy(dll, Path.Combine(raid.FullName, Path.GetFileName(dll)));
            }

            File.WriteAllText(Path.Combine(raid.FullName, "coreclr.dll"), "not a DLL of .NET");

            Assert.Equal("AresRaidPlugin.dll", Assert.Single(PluginCompiler.Compile(Load(), raid.FullName).On).Manifest.Raid);
        }
        finally
        {
            raid.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task A_compiled_plugin_that_hangs_is_named()
    {
        Install("tested", Hosts, ("Tested.cs", "class Tested : Ares.Host.Services.Plugins.HostPlugin { public Tested() => Thread.Sleep(1000); }"));
        InstalledPlugins compiled = PluginCompiler.Compile(Load(), raid: null);
        JsonEventLog log = new(_log);

        await Task.Run(() => PluginLoader.Load<HostPlugin>(compiled, manifest => manifest.Host, log, new PluginWatch(log, TimeSpan.FromMilliseconds(50))), TestContext.Current.CancellationToken);

        Assert.Contains("\"plugin\":\"tested\",\"hook\":\"constructor\"", _log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Source_code_that_Host_did_not_compile_is_refused()
    {
        Install("tested", Hosts, ("Tested.cs", ""));

        Assert.Contains("Tested.cs is source code", Assert.Throws<PluginException>(() => HostPlugins.Load(Load(), new JsonEventLog(_log))).Message, StringComparison.Ordinal);
    }

    /// <summary>Installs a sample as source code.</summary>
    /// <param name="plugins">The plugins folder.</param>
    /// <param name="id">The sample.</param>
    internal static void InstallSource(string plugins, string id)
    {
        string from = Path.Combine(AppContext.BaseDirectory, "sources", id);
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(plugins, id, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        string manifest = Path.Combine(plugins, id, PluginManifest.FileName);
        File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("Permadeath.Host.dll", "Host", StringComparison.Ordinal)
            .Replace("Permadeath.Raid.dll", "Raid", StringComparison.Ordinal).Replace("SofterFalls.dll", "SofterFallsPlugin.cs", StringComparison.Ordinal)
            .Replace("RanksByPoints.dll", "RanksByPointsPlugin.cs", StringComparison.Ordinal));
    }

    private void Install(string id, string members, params (string Name, string Text)[] files)
    {
        foreach ((string name, string text) in files.Append((PluginManifest.FileName, $$"""{"id": "{{id}}", "name": "Plugin {{id}}", "version": "1.0"{{members}}}""")))
        {
            string path = Path.Combine(_directory, id, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
    }

    private InstalledPlugins Load() => InstalledPlugins.Load(_directory, []);
}
