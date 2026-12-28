using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.Json.Nodes;
using Ares.Common.Game.Plugins;
using Ares.Common.Logging;
using Ares.Common.Testing;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Plugins;
using HarmonyLib;

namespace Ares.Raid.Tests.World;

/// <summary>Plugins that change methods of ARES with Harmony.</summary>
public sealed class PluginPatchTests : IDisposable
{
    private const string Sample = "softer-falls";
    private const string Patched = "Ares.Raid.World.Movement.FallDamage.Damage";

    private readonly string _directory = Directory.CreateTempSubdirectory("ares-plugin-patches-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public async Task Two_plugins_patch_one_method_and_the_log_says_which()
    {
        _ = TestGameData.Data;
        InstallHalving(nameof(FallDamage.Damage));
        string sample = Path.Combine(_directory, Sample);
        Directory.CreateDirectory(sample);
        foreach (string file in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, Sample)))
        {
            File.Copy(file, Path.Combine(sample, Path.GetFileName(file)));
        }

        JsonNode[] log = await Check();

        // The sample leaves half of the half the other one leaves.
        double left = FallDamage.Damage(2000, 100, 1) / 2;
        Assert.Equal(FormattableString.Invariant($"a fall of 20 m takes {left / 2:0.#} health instead of {left:0.#}"),
            Assert.Single(log, line => line["plugin_message"] is not null)["plugin_message"]!.ToString());
        Assert.Equal([("halving", Patched), (Sample, Patched)],
            log.Where(line => line["patched_methods"] is not null).Select(line => (line["plugin"]!.ToString(), line["patched_methods"]!.ToString())).Order());
    }

    [Fact]
    public void A_patch_whose_method_is_gone_names_the_plugin_and_the_method()
    {
        InstallHalving("Gone");
        InstalledPlugins installed = InstalledPlugins.Load(_directory, []);

        using StringWriter log = new();
        string message = Assert.Throws<PluginException>(() => RaidPlugins.Load(installed, new JsonEventLog(log))).Message;

        Assert.StartsWith("plugin halving: the patch HalfDamage (FallDamage.Gone) does not fit this version of ARES: ", message, StringComparison.Ordinal);
        Assert.True(HarmonyUse.InRaids(installed.On[0]));
    }

    // A plugin that halves what a method of FallDamage returns.
    private void InstallHalving(string method)
    {
        string folder = Path.Combine(_directory, "halving");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, PluginManifest.FileName), """{"id": "halving", "name": "Halving", "version": "1.0", "hooks": 1, "raid": "Halving.dll"}""");
        PersistedAssemblyBuilder assembly = new(new AssemblyName("Halving"), typeof(object).Assembly);
        ModuleBuilder module = assembly.DefineDynamicModule("Halving");
        module.DefineType("HalvingPlugin", TypeAttributes.Public, typeof(RaidPlugin)).CreateType();
        TypeBuilder patch = module.DefineType("HalfDamage", TypeAttributes.Public);
        patch.SetCustomAttribute(new CustomAttributeBuilder(typeof(HarmonyPatch).GetConstructor([typeof(Type), typeof(string)])!, [typeof(FallDamage), method]));
        MethodBuilder postfix = patch.DefineMethod("Postfix", MethodAttributes.Public | MethodAttributes.Static, typeof(double), [typeof(double)]);
        postfix.DefineParameter(1, ParameterAttributes.None, "damage");
        ILGenerator il = postfix.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldc_R8, 0.5);
        il.Emit(OpCodes.Mul);
        il.Emit(OpCodes.Ret);
        patch.CreateType();
        assembly.Save(Path.Combine(folder, "Halving.dll"));
    }

    // Loads the plugins in an ARES-Raid of its own, as Host does to check them, and returns its log. Here a patch would reach every test.
    private async Task<JsonNode[]> Check()
    {
        string token = Path.Combine(_directory, "token");
        await File.WriteAllTextAsync(token, new string('t', 64), TestContext.Current.CancellationToken);
        ProcessStartInfo info = new(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "ARES-Raid.exe" : "ARES-Raid"),
        [
            "--map", TestGameData.Dam.WorldName, "--scenario", "TheDam", "--port", "7777", "--bind", "127.0.0.1", "--advertise-host", "127.0.0.1", "--control-port", "17778",
            "--control-token-file", token, "--console", "json", "--game-data-dir", RealGameData.Directory!,
            "--content-dir", ShippedContent.Directory, "--plugins-dir", _directory, "--check-plugins",
        ])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            Environment = { ["DOTNET_ReadyToRun"] = "0", ["DOTNET_TieredCompilation"] = "0" },
        };
        using Process raid = Process.Start(info)!;
        Task<string> errors = raid.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        string output = await raid.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.Equal("", await errors);
        await raid.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, raid.ExitCode);
        return [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonNode.Parse(line)!)];
    }
}
