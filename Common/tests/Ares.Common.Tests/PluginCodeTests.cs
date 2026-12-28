using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Plugins;
using Ares.Common.Logging;

namespace Ares.Common.Tests;

/// <summary>How the code of plugins is copied, loaded and called, and what happens when it is broken.</summary>
public sealed class PluginCodeTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-plugin-code-" + Guid.NewGuid().ToString("N"));
    private readonly StringWriter _log = new();

    private string Copies => Path.Combine(_directory, "copies");

    private ContentLayer Changes => new("my-changes", Path.Combine(_directory, "my-changes"));

    private JsonNode[] Logged => [.. _log.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonNode.Parse(line)!)];

    public void Dispose()
    {
        _log.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Plugins_without_code_stay_where_they_are()
    {
        Install("values", dll: null);
        Directory.CreateDirectory(Path.Combine(Copies, "of-the-last-start"));

        InstalledPlugins installed = Load();

        Assert.Equal(installed.On, PluginCopies.Write(installed, Changes, Copies).On);
        Assert.False(Directory.Exists(Copies));
    }

    [Fact]
    public void A_copy_has_the_settings_of_the_plugin_with_the_operators_on_top()
    {
        Install("tested", settings: """{"speed": 1, "names": ["a", "b"], "inner": {"kept": 1, "changed": 1}}""");
        Change("tested", """{"names": ["c"], "inner": {"changed": 2}}""");
        InstalledPlugins installed = Load();

        InstalledPlugin copy = Assert.Single(PluginCopies.Write(installed, Changes, Copies).On);
        TestedSettings settings = new PluginContext(copy, new JsonEventLog(_log)).Settings<TestedSettings>();

        Assert.Equal(Path.Combine(Copies, "tested"), copy.Directory);
        Assert.True(File.Exists(Path.Combine(copy.Directory, "Tested.dll")));
        Assert.Equal((1, 1, 2, 2), (settings.Speed, settings.Inner.Kept, settings.Inner.Changed, copy.ChangedSettings));
        Assert.Equal(["c"], settings.Names);
        Assert.Contains("\"a\"", File.ReadAllText(Path.Combine(installed.On[0].Directory, InstalledPlugin.SettingsFile)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tested", """{"sped": 2}""", "sped: the plugin tested 1.0 has no such setting")]
    [InlineData("tested", "[]", "must be an object")]
    [InlineData("tested", "{", "tested.json")]
    [InlineData("no-settings", """{"speed": 2}""", "the plugin no-settings has no settings")]
    [InlineData("missing", """{"speed": 2}""", "no plugin missing is installed")]
    [InlineData("inner/tested", """{"speed": 2}""", "no plugin inner/tested is installed")]
    public void Settings_that_fit_no_plugin_are_refused(string id, string text, string expected)
    {
        Install("tested", settings: """{"speed": 1}""");
        Install("no-settings");
        Change(id, text);

        string message = Assert.Throws<AresContentException>(() => PluginCopies.Write(Load(), Changes, Copies)).Message;

        Assert.StartsWith("my-changes: ", message, StringComparison.Ordinal);
        Assert.Contains(expected, message.Replace('\\', '/'), StringComparison.Ordinal);
    }

    [Fact]
    public void The_settings_of_a_plugin_that_is_off_may_stay()
    {
        Install("tested", settings: """{"speed": 1}""");
        Change("tested", """{"sped": 2}""");

        Assert.Empty(PluginCopies.Write(Load("tested"), Changes, Copies).On);
        Assert.Empty(new ContentLayers(ShippedContentDirectory(), [Changes with { OtherFolder = PluginCopies.ChangesFolder }], Path.Combine(_directory, "merged")).Load().Directory
            .Replace(ShippedContentDirectory(), "", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""{"speed": "fast"}""")]
    [InlineData("""{"speed": 1, "unknown": 1}""")]
    [InlineData("null")]
    public void Settings_that_do_not_fit_the_plugins_type_are_refused(string settings)
    {
        Install("tested", settings: settings);
        PluginContext context = new(Load().On[0], new JsonEventLog(_log));

        Assert.Contains(InstalledPlugin.SettingsFile, Assert.Throws<PluginException>(context.Settings<TestedSettings>).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(""", "hooks": 1, "host": "../Tested.dll" """, "in the plugin's own folder")]
    [InlineData(""", "hooks": 1, "host": "bin\\Tested.dll" """, "in the plugin's own folder")]
    [InlineData(""", "hooks": 1, "raid": "../Tested.dll" """, "in the plugin's own folder")]
    [InlineData(""", "raid": "Tested.dll" """, "needs \"hooks\"")]
    [InlineData(""", "hooks": 1, "host": "" """, "in the plugin's own folder")]
    [InlineData(""", "hooks": 1, "host": ".." """, "in the plugin's own folder")]
    [InlineData(""", "hooks": 1, "raid": "." """, "in the plugin's own folder")]
    [InlineData(""", "hooks": 1, "host": "Tested.exe" """, "has no folder Tested.exe")]
    [InlineData(""", "hooks": 1, "host": "Missing.dll" """, "has no Missing.dll")]
    [InlineData(""", "hooks": 1, "host": "Missing.cs" """, "has no Missing.cs")]
    [InlineData(""", "host": "Tested.dll" """, "needs \"hooks\"")]
    [InlineData(""", "hooks": 0, "host": "Tested.dll" """, "needs \"hooks\"")]
    [InlineData(""", "hooks": 99, "host": "Tested.dll" """, "needs hook level 99")]
    public void A_manifest_names_code_in_its_folder_and_a_hook_level_this_ares_has(string members, string expected)
    {
        Install("tested", members: members);
        string message = Assert.Throws<PluginException>(() => Load()).Message;
        Assert.StartsWith("plugin tested", message, StringComparison.Ordinal);
        Assert.Contains(expected, message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_plugin_is_loaded_with_its_id_log_and_settings()
    {
        Install("tested", dll: folder => Emit(folder, "Tested", module => Plugin(module, "Works")));

        AresPlugin plugin = Assert.Single(LoadCode());
        plugin.Plugin.Log("hello");

        Assert.Equal("tested", plugin.Plugin.Id);
        Assert.Equal("""{"plugin":"tested","plugin_message":"hello"}""", Without(Logged[0], "time").ToJsonString());
    }

    [Fact]
    public void A_broken_dll_stops_the_server_with_the_name_of_its_plugin()
    {
        Refused("exactly one class that extends AresPlugin, and has 0", folder => Emit(folder, "Tested", _ => { }));
        Refused("exactly one class that extends AresPlugin, and has 2", folder => Emit(folder, "Tested", module =>
        {
            Plugin(module, "One");
            Plugin(module, "Two");
        }));
        Refused("its constructor threw InvalidOperationException: on purpose", folder => Emit(folder, "Tested", module => Plugin(module, "Throws", il =>
        {
            il.Emit(OpCodes.Ldstr, "on purpose");
            il.Emit(OpCodes.Newobj, typeof(InvalidOperationException).GetConstructor([typeof(string)])!);
            il.Emit(OpCodes.Throw);
        })));
        Refused("cannot load Tested.dll", folder => File.WriteAllText(Path.Combine(folder, "Tested.dll"), "no DLL"));
        return;

        void Refused(string expected, Action<string> dll)
        {
            // In a folder of its own each time: a process loads what is at a path only once.
            string plugins = Path.Combine(_directory, "broken", Guid.NewGuid().ToString("N"));
            Install("tested", dll: dll);
            Directory.CreateDirectory(plugins);
            Directory.Move(Path.Combine(_directory, "plugins", "tested"), Path.Combine(plugins, "tested"));
            InstalledPlugins installed = InstalledPlugins.Load(plugins, []);
            string message = Assert.Throws<PluginException>(() => LoadCode(installed)).Message;
            Assert.StartsWith("plugin tested: ", message, StringComparison.Ordinal);
            Assert.Contains(expected, message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_plugin_made_for_another_version_is_refused_with_what_it_misses()
    {
        const string Plugins = "Ares.Common.Game.Plugins.";
        Assembly old = OldAres(module =>
        {
            TypeBuilder plugin = module.DefineType(Plugins + "AresPlugin", TypeAttributes.Public | TypeAttributes.Abstract);
            plugin.DefineDefaultConstructor(MethodAttributes.Family);
            Method(plugin, "OnOldHook", MethodAttributes.Virtual | MethodAttributes.NewSlot);
            Method(plugin, "get_Old");
            plugin.CreateType();
            Static(module, Plugins + "Gone", "Use");
            Static(module, Plugins + "PluginLoadContext", "Use");
            Static(module, Plugins + "Zone", "Use");
            Static(module, Plugins + "PluginResults", "Add");
        });
        Install("tested", dll: folder => Emit(folder, "Tested", module =>
        {
            Type plugin = old.GetType(Plugins + "AresPlugin")!;
            TypeBuilder type = module.DefineType("Tested", TypeAttributes.Public, plugin);
            Method(type, "OnOldHook", MethodAttributes.Virtual);
            Method(type, "NeverCalled", code: il =>
            {
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Call, plugin.GetMethod("get_Old")!);
                foreach ((string name, string method) in new[] { ("Gone", "Use"), ("PluginLoadContext", "Use"), ("Zone", "Use"), ("PluginResults", "Add") })
                {
                    il.Emit(OpCodes.Call, old.GetType(Plugins + name)!.GetMethod(method)!);
                }
            });
            type.CreateType();
        }));

        string message = Assert.Throws<PluginException>(() => LoadCode()).Message;

        const string Missing = $"{Plugins}AresPlugin.Old, {Plugins}AresPlugin.OnOldHook, {Plugins}Gone, {Plugins}PluginLoadContext (not public), {Plugins}PluginResults.Add (changed) and 1 more.";
        Assert.StartsWith("plugin tested: Tested.dll was made for another version of ARES", message, StringComparison.Ordinal);
        Assert.Contains(Missing, message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_library_of_a_plugin_is_checked_too_and_a_dll_of_ares_that_is_gone_is_named()
    {
        Assembly old = OldAres(module => Static(module, "Ares.Common.Game.Plugins.Gone", "Use"));
        Assembly gone = OldAres(module => Static(module, "Ares.Gone.Thing", "Use"), "Ares.Gone");
        Install("tested", dll: folder =>
        {
            Emit(folder, "Library", module => Static(module, "Library", "Help", il => il.Emit(OpCodes.Call, old.GetType("Ares.Common.Game.Plugins.Gone")!.GetMethod("Use")!)));
            Type library = new AssemblyLoadContext("library").LoadFromAssemblyPath(Path.Combine(folder, "Library.dll")).GetType("Library")!;
            Emit(folder, "Tested", module => Plugin(module, "Works", il =>
            {
                il.Emit(OpCodes.Call, library.GetMethod("Help")!);
                il.Emit(OpCodes.Call, gone.GetType("Ares.Gone.Thing")!.GetMethod("Use")!);
            }));
        });

        Assert.Contains("is not here: Ares.Common.Game.Plugins.Gone, Ares.Gone.dll.", Assert.Throws<PluginException>(() => LoadCode()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Plugins_whose_dll_has_the_name_for_it_can_use_what_is_internal_but_not_what_is_private()
    {
        Install("one", dll: folder => Calls(folder, "AresHostPlugin", "ValidId"), members: Named("AresHostPlugin"));
        Install("two", dll: folder => Calls(folder, "AresHostPlugin", "ValidId"), members: Named("AresHostPlugin"));
        Assert.Equal(["one", "two"], LoadCode().Select(plugin => plugin.Plugin.Id));

        Install("other-name", dll: folder => Calls(folder, "Tested", "ValidId"));
        Assert.Contains("InventorySnapshots.ValidId (not public)", Assert.Throws<PluginException>(() => LoadCode(Load("one", "two"))).Message, StringComparison.Ordinal);

        Install("private", dll: folder => Calls(folder, "AresHostPlugin", "ValidText"), members: Named("AresHostPlugin"));
        Assert.Contains("InventorySnapshots.ValidText (not public)", Assert.Throws<PluginException>(() => LoadCode(Load("one", "two", "other-name"))).Message, StringComparison.Ordinal);
        return;

        static string Named(string dll) => $""", "hooks": 1, "host": "{dll}.dll" """;

        // The constructor calls a method of ARES that takes a text.
        static void Calls(string folder, string name, string method) => Emit(folder, name, module => Plugin(module, "Works", il =>
        {
            il.Emit(OpCodes.Ldnull);
            il.Emit(OpCodes.Call, typeof(InventorySnapshots).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)!);
            il.Emit(OpCodes.Pop);
        }));
    }

    [Fact]
    public void A_call_that_does_not_come_back_is_logged_once()
    {
        using SignalingWriter output = new();
        PluginWatch watch = new(new JsonEventLog(output), TimeSpan.FromMilliseconds(50));
        watch.Exit(watch.Enter("quick", "OnTick"));

        int call = watch.Enter("stuck", "OnTick");
        Assert.True(output.Written.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        Thread.Sleep(100);
        watch.Exit(call);

        JsonNode line = JsonNode.Parse(output.ToString())!;
        Assert.Equal(("WARNING", "stuck", "OnTick"), ((string)line["level"]!, (string)line["plugin"]!, (string)line["hook"]!));
    }

    [Fact]
    public void The_servers_own_assemblies_win_over_copies_in_the_plugins_folder()
    {
        Install("tested", dll: folder =>
        {
            Emit(folder, "Tested", module => Plugin(module, "Works"));
            Emit(folder, "OnlyThePluginHasIt", module => module.DefineType("Library", TypeAttributes.Public).CreateType());
            foreach (Assembly own in new[] { typeof(AresPlugin).Assembly, typeof(JsonEventLog).Assembly })
            {
                File.Copy(own.Location, Path.Combine(folder, Path.GetFileName(own.Location)));
            }
        });
        string folder = Load().On[0].Directory;
        PluginLoadContext context = new("tested", Path.Combine(folder, "Tested.dll"));

        Assembly library = context.LoadFromAssemblyName(new AssemblyName("OnlyThePluginHasIt"));

        // Loading works only if the plugin's base is the server's AresPlugin, and not the one of the copy next to it.
        Assert.Single(LoadCode());
        Assert.Same(typeof(AresPlugin).Assembly, context.LoadFromAssemblyName(new AssemblyName("Ares.Common.Game, Version=99.0.0.0")));
        Assert.Same(typeof(object).Assembly, context.LoadFromAssemblyName(typeof(object).Assembly.GetName()));
        Assert.Same(context, AssemblyLoadContext.GetLoadContext(library));
        Assert.Equal(folder, Path.GetDirectoryName(library.Location));
    }

    [Fact]
    public void Each_plugin_changes_what_the_one_before_it_made()
    {
        PluginHook<Hooked> hook = Hook(new Appends("a"), new Unhooked(), new Appends("b"));
        Assert.Equal("ares-1-a-b", hook.Change("ares-1", 0, static (plugin, value, _) => plugin.Name(value)));
        Assert.Empty(Logged);
    }

    [Fact]
    public void What_a_plugin_throws_is_logged_once_and_its_answer_left_out()
    {
        PluginHook<Hooked> hook = Hook(new Appends("a"), new Throws(), new ReturnsNull(), new Appends("b"));
        for (int call = 0; call < 3; call++)
        {
            Assert.Equal("ares-a-b", hook.Change("ares", 0, static (plugin, value, _) => plugin.Name(value)));
        }

        Assert.Equal(["Throws", "ReturnsNull"], Logged.Select(line => (string)line["plugin"]!));
        Assert.All(Logged, line => Assert.Equal(("ERROR", "Name", 1), ((string)line["level"]!, (string)line["hook"]!, (int)line["times"]!)));
        Assert.Contains("on purpose", (string)Logged[0]["plugin_exception"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void What_plugins_add_to_a_result_is_small_and_plain_json()
    {
        Dictionary<string, JsonElement> results = [];
        JsonObject value = new() { ["kills"] = 3 };
        PluginResults.Add(results, "a", value);
        value["kills"] = 4;
        PluginResults.Add(results, "full-1", Text(PluginResults.MaximumBytes));
        PluginResults.Add(results, "full-2", Text(PluginResults.MaximumBytes));
        PluginResults.Add(results, "full-3", Text(PluginResults.MaximumBytes));
        JsonNode nested = new JsonArray();
        for (int depth = 0; depth < 40; depth++)
        {
            nested = new JsonArray(nested);
        }

        Assert.Contains("has 4097 bytes", Assert.Throws<PluginException>(() => PluginResults.Add(results, "b", Text(PluginResults.MaximumBytes + 1))).Message, StringComparison.Ordinal);
        Assert.Contains("more than 16384", Assert.Throws<PluginException>(() => PluginResults.Add(results, "b", Text(PluginResults.MaximumBytes))).Message, StringComparison.Ordinal);
        Assert.ThrowsAny<JsonException>(() => PluginResults.Add(results, "b", nested));

        Assert.Equal(["a", "full-1", "full-2", "full-3"], results.Keys.Order());
        Assert.Equal("""{"kills":3}""", results["a"].GetRawText());
        return;

        static JsonNode Text(int bytes) => JsonValue.Create(new string('x', bytes - 2));
    }

    private PluginHook<Hooked> Hook(params Hooked[] plugins)
    {
        foreach (Hooked plugin in plugins)
        {
            plugin.Plugin = new NamedContext(plugin.GetType().Name);
        }

        JsonEventLog log = new(_log);
        return new PluginHook<Hooked>(nameof(Hooked.Name), plugins, new PluginFailures(log), new PluginWatch(log));
    }

    private static string ShippedContentDirectory() => Testing.ShippedContent.Directory;

    private static JsonObject Without(JsonNode line, string field)
    {
        JsonObject copy = line.DeepClone().AsObject();
        copy.Remove(field);
        return copy;
    }

    private InstalledPlugins Load(params string[] off) => InstalledPlugins.Load(Path.Combine(_directory, "plugins"), off);

    private IReadOnlyList<AresPlugin> LoadCode(InstalledPlugins? plugins = null)
    {
        JsonEventLog log = new(_log);
        return PluginLoader.Load<AresPlugin>(plugins ?? Load(), manifest => manifest.Host, log, new PluginWatch(log));
    }

    private void Change(string id, string text)
    {
        string file = Path.Combine(Changes.Directory, PluginCopies.ChangesFolder, id + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    private void Install(string id, string members = """, "hooks": 1, "host": "Tested.dll" """, string? settings = null) =>
        Install(id, folder => File.WriteAllText(Path.Combine(folder, "Tested.dll"), ""), members, settings);

    private void Install(string id, Action<string>? dll, string members = """, "hooks": 1, "host": "Tested.dll" """, string? settings = null)
    {
        string folder = Path.Combine(_directory, "plugins", id);
        Directory.CreateDirectory(folder);
        dll?.Invoke(folder);
        File.WriteAllText(Path.Combine(folder, PluginManifest.FileName), $$"""{"id": "{{id}}", "name": "Plugin {{id}}", "version": "1.0"{{(dll is null ? "" : members)}}}""");
        if (settings is not null)
        {
            File.WriteAllText(Path.Combine(folder, InstalledPlugin.SettingsFile), settings);
        }
    }

    // Writes a DLL, as a plugin's author would compile one.
    private static void Emit(string folder, string name, Action<ModuleBuilder> types)
    {
        PersistedAssemblyBuilder assembly = new(new AssemblyName(name), typeof(object).Assembly);
        types(assembly.DefineDynamicModule(name));
        assembly.Save(Path.Combine(folder, name + ".dll"));
    }

    private static void Plugin(ModuleBuilder module, string name, Action<ILGenerator>? constructor = null)
    {
        TypeBuilder type = module.DefineType(name, TypeAttributes.Public, typeof(AresPlugin));
        ILGenerator il = type.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, []).GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, typeof(AresPlugin).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, [])!);
        constructor?.Invoke(il);
        il.Emit(OpCodes.Ret);
        type.CreateType();
    }

    // A DLL of an ARES that has what this one does not, to compile a plugin with.
    private Assembly OldAres(Action<ModuleBuilder> types, string name = "Ares.Common.Game")
    {
        string folder = Path.Combine(_directory, "old");
        Directory.CreateDirectory(folder);
        Emit(folder, name, types);
        return new AssemblyLoadContext("old").LoadFromAssemblyPath(Path.Combine(folder, name + ".dll"));
    }

    private static void Static(ModuleBuilder module, string type, string method, Action<ILGenerator>? code = null)
    {
        TypeBuilder builder = module.DefineType(type, TypeAttributes.Public);
        Method(builder, method, MethodAttributes.Static, code);
        builder.CreateType();
    }

    private static void Method(TypeBuilder type, string name, MethodAttributes attributes = 0, Action<ILGenerator>? code = null)
    {
        ILGenerator il = type.DefineMethod(name, MethodAttributes.Public | attributes, typeof(void), []).GetILGenerator();
        code?.Invoke(il);
        il.Emit(OpCodes.Ret);
    }

    private sealed class SignalingWriter : StringWriter
    {
        public ManualResetEventSlim Written { get; } = new();

        public override void Flush() => Written.Set();

        protected override void Dispose(bool disposing)
        {
            Written.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed record TestedSettings(int Speed, IReadOnlyList<string> Names, InnerSettings Inner);

    internal sealed record InnerSettings(int Kept, int Changed);

    private abstract class Hooked : AresPlugin
    {
        public virtual string Name(string value) => throw new InvalidOperationException("a plugin that does not override a hook is not called");
    }

    private sealed class Unhooked : Hooked;

    private sealed class Appends(string text) : Hooked
    {
        public override string Name(string value) => $"{value}-{text}";
    }

    private sealed class Throws : Hooked
    {
        public override string Name(string value) => throw new InvalidOperationException("on purpose");
    }

    private sealed class ReturnsNull : Hooked
    {
        public override string Name(string value) => null!;
    }

    private sealed class NamedContext(string id) : IPluginContext
    {
        public string Id => id;

        public void Log(string message)
        {
        }

        public T Settings<T>()
            where T : class => throw new NotSupportedException();
    }
}
