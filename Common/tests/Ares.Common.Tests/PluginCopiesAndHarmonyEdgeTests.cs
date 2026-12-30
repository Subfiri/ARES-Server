using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Plugins;

namespace Ares.Common.Tests;

public sealed class PluginCopiesAndHarmonyEdgeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ares-plugin-copies-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string Dir(string name)
    {
        string path = Path.Combine(_root, name);
        Directory.CreateDirectory(path);
        return path;
    }

    private InstalledPlugin Plugin(string id, string? settingsJson = null, string? raid = null)
    {
        string dir = Dir(Path.Combine("plugins", id));
        if (settingsJson is not null)
        {
            File.WriteAllText(Path.Combine(dir, InstalledPlugin.SettingsFile), settingsJson);
        }

        return new InstalledPlugin(new PluginManifest(id, id, "1.0", Hooks: raid is null ? null : 1, Raid: raid), dir);
    }

    private ContentLayer Changes(string pluginId, string json)
    {
        string layerDir = Dir("changes");
        string pluginsDir = Dir(Path.Combine("changes", PluginCopies.ChangesFolder));
        File.WriteAllText(Path.Combine(pluginsDir, $"{pluginId}.json"), json);
        return new ContentLayer("my-changes", layerDir);
    }

    [Fact]
    public void Write_merges_settings_even_for_codeless_plugin()
    {
        InstalledPlugin plugin = Plugin("content-only", """{"rate": 1, "enabled": true}""");
        ContentLayer layer = Changes("content-only", """{"rate": 3}""");
        string target = Path.Combine(_root, "copies");

        InstalledPlugins result = PluginCopies.Write(new InstalledPlugins([plugin], []), layer, target);

        InstalledPlugin copied = Assert.Single(result.On);
        Assert.Equal(1, copied.ChangedSettings);
        Assert.NotEqual(plugin.Directory, copied.Directory);
        JsonObject merged = JsonNode.Parse(File.ReadAllText(Path.Combine(copied.Directory, InstalledPlugin.SettingsFile)))!.AsObject();
        Assert.Equal(3, (int)merged["rate"]!);
        Assert.True((bool)merged["enabled"]!);
    }

    [Fact]
    public void Write_skips_copying_when_no_enabled_plugin_has_code_or_settings_override()
    {
        InstalledPlugin plugin = Plugin("plain", """{"rate": 1}""");
        ContentLayer layer = Changes("disabled-plugin", """{"rate": 2}""");
        string target = Path.Combine(_root, "copies");

        InstalledPlugins input = new([plugin], ["disabled-plugin"]);
        InstalledPlugins result = PluginCopies.Write(input, layer, target);

        Assert.Same(input, result);
        Assert.False(Directory.Exists(target));
    }

    [Fact]
    public void Write_rejects_unknown_plugin_missing_settings_unknown_key_and_non_object_json()
    {
        Assert.Throws<ArgumentNullException>(() => PluginCopies.Write(null!, null, Path.Combine(_root, "c0")));

        InstalledPlugin noSettings = Plugin("no-settings");
        Assert.Throws<AresContentException>(() =>
            PluginCopies.Write(new InstalledPlugins([noSettings], []), Changes("missing", """{}"""), Path.Combine(_root, "c1")));
        Assert.Throws<AresContentException>(() =>
            PluginCopies.Write(new InstalledPlugins([noSettings], []), Changes("no-settings", """{}"""), Path.Combine(_root, "c2")));

        InstalledPlugin withSettings = Plugin("with-settings", """{"rate": 1}""");
        Assert.Throws<AresContentException>(() =>
            PluginCopies.Write(new InstalledPlugins([withSettings], []), Changes("with-settings", """{"typo": 2}"""), Path.Combine(_root, "c3")));
        Assert.Throws<AresContentException>(() =>
            PluginCopies.Write(new InstalledPlugins([withSettings], []), Changes("with-settings", """[1, 2]"""), Path.Combine(_root, "c4")));

        InstalledPlugin badShipped = Plugin("bad-shipped", """[1, 2]""");
        Assert.Throws<AresContentException>(() =>
            PluginCopies.Write(new InstalledPlugins([badShipped], []), Changes("bad-shipped", """{}"""), Path.Combine(_root, "c5")));
    }

    [Fact]
    public void Harmony_use_returns_false_for_non_dotnet_file_and_plugins_without_raid_code()
    {
        string fakeDll = Path.Combine(Dir("fake"), "not-managed.dll");
        File.WriteAllText(fakeDll, "not a PE file");

        Assert.False(HarmonyUse.In(fakeDll));
        Assert.Throws<ArgumentNullException>(() => HarmonyUse.InRaids(null!));

        InstalledPlugin hostOnly = Plugin("host-only");
        File.WriteAllText(Path.Combine(hostOnly.Directory, "dummy.dll"), "not a PE file");
        Assert.False(HarmonyUse.InRaids(hostOnly));
    }
}
