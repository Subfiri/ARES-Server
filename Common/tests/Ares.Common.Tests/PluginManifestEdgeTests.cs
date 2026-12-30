using Ares.Common.Game.Plugins;

namespace Ares.Common.Tests;

public sealed class PluginManifestEdgeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ares-plugin-manifest-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string CreatePlugin(string folder, string? json)
    {
        string dir = Path.Combine(_root, folder);
        Directory.CreateDirectory(dir);
        if (json is not null)
        {
            File.WriteAllText(Path.Combine(dir, PluginManifest.FileName), json);
        }

        return dir;
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("host.dll", false)]
    [InlineData("HOST.DLL", false)]
    [InlineData("plugin.cs", true)]
    [InlineData("src", true)]
    [InlineData("", true)]
    public void Is_source_detects_non_dll_entries(string? value, bool expected)
    {
        Assert.Equal(expected, PluginManifest.IsSource(value));
    }

    [Fact]
    public void Read_rejects_missing_null_unknown_and_duplicate_manifest_json()
    {
        Assert.Throws<PluginException>(() => PluginManifest.Read(CreatePlugin("missing-file", null)));
        Assert.Throws<PluginException>(() => PluginManifest.Read(CreatePlugin("null-json", "null")));
        Assert.Throws<PluginException>(() => PluginManifest.Read(CreatePlugin("unknown-field",
            """{"id":"unknown-field","name":"Test","version":"1.0","extra":true}""")));
        Assert.Throws<PluginException>(() => PluginManifest.Read(CreatePlugin("dup-field",
            """{"id":"dup-field","id":"dup-field","name":"Test","version":"1.0"}""")));
    }

    [Theory]
    [InlineData("BadCase", """{"id":"BadCase","name":"Test","version":"1.0"}""")]
    [InlineData("bad_underscore", """{"id":"bad_underscore","name":"Test","version":"1.0"}""")]
    [InlineData("mismatch", """{"id":"other","name":"Test","version":"1.0"}""")]
    [InlineData("empty-name", """{"id":"empty-name","name":"  ","version":"1.0"}""")]
    [InlineData("empty-version", """{"id":"empty-version","name":"Test","version":""}""")]
    [InlineData("blank-requires", """{"id":"blank-requires","name":"Test","version":"1.0","requires":[""]}""")]
    [InlineData("blank-after", """{"id":"blank-after","name":"Test","version":"1.0","after":["   "]}""")]
    [InlineData("blank-incompat", """{"id":"blank-incompat","name":"Test","version":"1.0","incompatible":[""]}""")]
    public void Read_rejects_invalid_ids_names_versions_and_dependency_lists(string folder, string json)
    {
        Assert.Throws<PluginException>(() => PluginManifest.Read(CreatePlugin(folder, json)));
    }

    [Theory]
    [InlineData("future-hook", """{"id":"future-hook","name":"Test","version":"1.0","hooks":99}""")]
    [InlineData("missing-hook", """{"id":"missing-hook","name":"Test","version":"1.0","host":"host.dll"}""")]
    [InlineData("zero-hook", """{"id":"zero-hook","name":"Test","version":"1.0","hooks":0,"raid":"raid.cs"}""")]
    [InlineData("empty-host", """{"id":"empty-host","name":"Test","version":"1.0","hooks":1,"host":""}""")]
    [InlineData("dot-host", """{"id":"dot-host","name":"Test","version":"1.0","hooks":1,"host":"."}""")]
    [InlineData("parent-host", """{"id":"parent-host","name":"Test","version":"1.0","hooks":1,"host":".."}""")]
    [InlineData("slash-host", """{"id":"slash-host","name":"Test","version":"1.0","hooks":1,"host":"sub/host.dll"}""")]
    [InlineData("backslash-host", """{"id":"backslash-host","name":"Test","version":"1.0","hooks":1,"host":"sub\\host.dll"}""")]
    [InlineData("colon-host", """{"id":"colon-host","name":"Test","version":"1.0","hooks":1,"host":"C:host.dll"}""")]
    [InlineData("missing-dll", """{"id":"missing-dll","name":"Test","version":"1.0","hooks":1,"host":"missing.dll"}""")]
    [InlineData("missing-src", """{"id":"missing-src","name":"Test","version":"1.0","hooks":1,"raid":"missing-dir"}""")]
    public void Read_rejects_invalid_hooks_paths_and_missing_code_targets(string folder, string json)
    {
        Assert.Throws<PluginException>(() => PluginManifest.Read(CreatePlugin(folder, json)));
    }

    [Fact]
    public void Read_accepts_valid_manifest_with_dll_and_source_directory()
    {
        string dir = CreatePlugin("valid-plugin",
            """{"id":"valid-plugin","name":"Valid","version":"1.0.0","hooks":1,"host":"host.dll","raid":"raid-src","requires":["dep-a"]}""");
        File.WriteAllText(Path.Combine(dir, "host.dll"), "");
        Directory.CreateDirectory(Path.Combine(dir, "raid-src"));

        PluginManifest manifest = PluginManifest.Read(dir);

        Assert.Equal("valid-plugin", manifest.Id);
        Assert.True(manifest.HasCode);
        Assert.True(manifest.HasSource);
        Assert.Equal(["dep-a"], manifest.Requires);
    }
}
