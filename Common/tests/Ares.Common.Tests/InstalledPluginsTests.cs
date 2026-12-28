using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Plugins;
using Ares.Common.Testing;

namespace Ares.Common.Tests;

/// <summary>Which plugins of a folder load, in what order, and what their content does below the operator's.</summary>
public sealed class InstalledPluginsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-plugins-" + Guid.NewGuid().ToString("N"));

    private string Plugins => Path.Combine(_directory, "plugins");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Without_a_plugins_folder_there_are_none()
    {
        Assert.Empty(Load().On);
        Assert.Empty(InstalledPlugins.Load(null, []).On);
    }

    [Fact]
    public void Plugins_load_after_what_they_require_or_come_after_and_else_by_id()
    {
        Install("a-first", """, "after": ["z-last", "not-installed"]""");
        Install("b-second", """, "requires": ["c-third"]""");
        Install("c-third");
        Install("z-last");
        Directory.CreateDirectory(Path.Combine(Plugins, ".git"));

        Assert.Equal(["c-third", "b-second", "z-last", "a-first"], Ids(Load()));
    }

    [Fact]
    public void A_plugin_that_is_turned_off_is_not_even_read()
    {
        Install("good");
        Install("broken");
        File.WriteAllText(Path.Combine(Plugins, "broken", PluginManifest.FileName), "{");

        InstalledPlugins plugins = Load("broken");

        Assert.Equal(["good"], Ids(plugins));
        Assert.Equal(["broken"], plugins.Off);
        Assert.Contains("plugin broken", Refused(), StringComparison.Ordinal);
        Assert.Contains("plugins-off names brokne", Refused("brokne"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(""", "requires": ["missing"]""", "plugin tested requires the plugin missing, which is not installed")]
    [InlineData(""", "requires": ["off"]""", "plugin tested requires the plugin off, which is turned off")]
    [InlineData(""", "incompatible": ["other"]""", "plugin tested does not work with the plugin other")]
    [InlineData(""", "after": ["other"]""", "other, tested cannot be put in order")]
    [InlineData(""", "requires": [null]""", "only ids in its lists")]
    [InlineData(""", "raids": "Tested.dll" """, "plugin tested")]
    public void Plugins_that_do_not_fit_together_are_refused(string members, string expected)
    {
        Install("other", """, "after": ["tested"]""");
        Install("off");
        Install("tested", members);

        Assert.Contains(expected, Refused("off"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tested", "Tested")]
    [InlineData("tested", "../tested")]
    [InlineData("Tested", "Tested")]
    public void An_id_is_the_name_of_the_folder_in_a_form_every_system_takes(string folder, string id)
    {
        Install(folder);
        File.WriteAllText(Path.Combine(Plugins, folder, PluginManifest.FileName), $$"""{"id": "{{id}}", "name": "Tested", "version": "1"}""");

        Assert.Contains($"plugin {folder}: the id in", Refused(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_folder_without_a_manifest_is_refused()
    {
        Directory.CreateDirectory(Path.Combine(Plugins, "unpacked-wrong", "inner"));
        Assert.Contains("plugin unpacked-wrong", Refused(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_operator_wins_over_two_plugins_that_change_the_same_value()
    {
        Install("one", content: """{"damageMultiplier": 2, "healthFloor": 2, "downed": {"immunitySeconds": 2}}""");
        Install("two", content: """{"damageMultiplier": 3, "healthFloor": 3}""");
        string mine = Path.Combine(_directory, "my-changes");
        Directory.CreateDirectory(mine);
        File.WriteAllText(Path.Combine(mine, AresContent.PlayerDamageFile), """{"damageMultiplier": 4}""");
        ContentLayers layers = new(ShippedContent.Directory, [.. Load().On.Select(plugin => plugin.Content), new ContentLayer("my-changes", mine)], Path.Combine(_directory, "merged"));

        AresContent content = layers.Load();

        JsonNode damage = JsonNode.Parse(File.ReadAllText(Path.Combine(content.Directory, AresContent.PlayerDamageFile)))!;
        Assert.Equal((4, 3, 2), ((int)damage["damageMultiplier"]!, (int)damage["healthFloor"]!, (int)damage["downed"]!["immunitySeconds"]!));
        Assert.Equal(["plugin one", "plugin two", "my-changes"], layers.Files.Select(file => file.Layer));
    }

    [Fact]
    public void A_mistake_in_the_content_of_a_plugin_names_the_plugin()
    {
        Install("one", content: """{"damageMultiplyer": 2}""");
        ContentLayers layers = new(ShippedContent.Directory, [.. Load().On.Select(plugin => plugin.Content)], Path.Combine(_directory, "merged"));

        Assert.StartsWith($"plugin one: {Path.Combine(Plugins, "one", "content", AresContent.PlayerDamageFile)}: damageMultiplyer", Assert.Throws<AresContentException>(layers.Load).Message,
            StringComparison.Ordinal);
    }

    private static IEnumerable<string> Ids(InstalledPlugins plugins) => plugins.On.Select(plugin => plugin.Manifest.Id);

    private InstalledPlugins Load(params string[] off) => InstalledPlugins.Load(Plugins, off);

    private string Refused(params string[] off) => Assert.Throws<PluginException>(() => Load(off)).Message;

    private void Install(string id, string members = "", string? content = null)
    {
        string folder = Path.Combine(Plugins, id);
        Directory.CreateDirectory(Path.Combine(folder, "content"));
        File.WriteAllText(Path.Combine(folder, PluginManifest.FileName), $$"""{"id": "{{id}}", "name": "Plugin {{id}}", "version": "1.0"{{members}} }""");
        if (content is not null)
        {
            File.WriteAllText(Path.Combine(folder, "content", AresContent.PlayerDamageFile), content);
        }
    }
}
