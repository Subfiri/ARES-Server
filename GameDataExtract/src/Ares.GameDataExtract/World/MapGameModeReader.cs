using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Game;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads a map's game mode (<see cref="MapGameMode"/>) and its level script's lighting assets: the game mode class its
/// world settings name, the game state class that game mode creates (<see cref="ScriptWiring"/>), the data layers it
/// activates, and the location tag and lighting asset references of its level script class default.
/// </summary>
internal static class MapGameModeReader
{
    private const string ClassDefaultPrefix = "Default__";
    private const string ActorPrefix = "A";

    /// <summary>
    /// The game mode of <paramref name="mapPackage"/> and its level script class default's lighting assets, null on a map
    /// whose levels hold their only lighting.
    /// </summary>
    /// <exception cref="InvalidDataException">A value is missing or does not decode.</exception>
    public static (MapGameMode GameMode, ExportRef? Lighting, ExportRef? RoundLighting) Read(MapRuleSources sources, string mapPackage, MapWorldObjects world)
    {
        CookedPackage map = sources.Load(mapPackage);
        string gameMode = GameModeClass(sources, map, world);
        PropertyBag level = sources.Members(
            sources.Export(mapPackage, "." + ClassDefaultPrefix + world.LevelScriptClass[(world.LevelScriptClass.LastIndexOf('.') + 1)..]),
            LevelScriptMembers.LevelLightingScenariosDataAsset, LevelScriptMembers.LocationTag, LevelScriptMembers.RoundConfigurationLightingScenarios);
        bool lit = ScriptClass(sources, gameMode) == ScriptWiring.SalvageGameMode;
        ExportRef? lighting = lit ? Referenced(sources, map, level, LevelScriptMembers.LevelLightingScenariosDataAsset) : null;
        ExportRef? roundLighting = lit ? Referenced(sources, map, level, LevelScriptMembers.RoundConfigurationLightingScenarios) : null;
        string location = MapRuleSources.Tag(level.Get<PropertyBag>(LevelScriptMembers.LocationTag));
        return (new MapGameMode(gameMode, GameState(sources, gameMode), location) { DataLayers = DataLayers(sources, gameMode) }, lighting, roundLighting);
    }

    /// <summary>The class default of the game mode class <paramref name="gameModeClass"/>.</summary>
    /// <exception cref="InvalidDataException">The game has no such class.</exception>
    public static ExportRef ClassDefault(MapRuleSources sources, string gameModeClass)
    {
        int split = gameModeClass.LastIndexOf('.');
        return sources.Export(gameModeClass[..split], "." + ClassDefaultPrefix + gameModeClass[(split + 1)..]);
    }

    /// <summary>The name of the first script class of the chain of the game mode class <paramref name="gameModeClass"/>.</summary>
    /// <exception cref="InvalidDataException">The game has no such class, or it derives from no script class.</exception>
    public static string ScriptClass(MapRuleSources sources, string gameModeClass)
    {
        int split = gameModeClass.LastIndexOf('.');
        ExportRef type = sources.Export(gameModeClass[..split], gameModeClass[split..]);
        return sources.ScriptClassOf(type.Package, PackageObjectIndex.FromExport(type.Export.Index), gameModeClass).Name;
    }

    /// <summary>The game mode class that the world settings actor of the persistent level of <paramref name="map"/> names.</summary>
    /// <exception cref="InvalidDataException">The level has no single world settings actor, or it names no class.</exception>
    public static string GameModeClass(MapRuleSources sources, CookedPackage map, MapWorldObjects world)
    {
        ZenExport level = map.Exports.Single(export => map.Header.ExportPath(export.Index) == $"{map.Name}.{world.WorldName}:{world.PersistentLevelName}");
        ZenExport[] settings = [.. map.ChildrenOf(level.Index).Where(actor => IsWorldSettings(sources, actor.Class)).Take(2)];
        if (settings.Length != 1)
        {
            throw new InvalidDataException($"{map.Name}: the persistent level has {settings.Length} world settings actors");
        }

        PropertyBag bag = sources.Own(new ExportRef(map, settings[0]), [WorldSettingsMembers.DefaultGameMode]);
        ObjectReference reference = bag.Get<ObjectReference>(WorldSettingsMembers.DefaultGameMode);
        return sources.Packages.Reference(map, reference.Value) is { } mode && reference.Value < 0
            ? mode.Path
            : throw new InvalidDataException($"{map.Name}: the world settings name no imported game mode class");
    }

    private static bool IsWorldSettings(MapRuleSources sources, PackageObjectIndex index)
    {
        if (index.Kind != PackageObjectKind.ScriptImport || sources.Packages.ScriptPath(index) is not { } path
            || sources.Layouts.NameOf(path, ActorPrefix) is not { } name)
        {
            return false;
        }

        _ = sources.Layouts.Chain(name, out string? native);
        return native == WorldSettingsMembers.NativeBase;
    }

    /// <summary>
    /// The game state class <paramref name="gameModeClass"/> creates, with its class default object: the first script
    /// class of the game mode's chain must be <see cref="ScriptWiring.SalvageGameMode"/>, which creates
    /// <see cref="ScriptWiring.SalvageGameState"/>, or <see cref="ScriptWiring.OnboardingGameMode"/>, which creates
    /// <see cref="ScriptWiring.OnboardingGameState"/>.
    /// </summary>
    private static ArchetypeClass GameState(MapRuleSources sources, string gameModeClass)
    {
        string script = ScriptClass(sources, gameModeClass);
        string? state = script switch
        {
            ScriptWiring.SalvageGameMode => ScriptWiring.SalvageGameState,
            ScriptWiring.OnboardingGameMode => ScriptWiring.OnboardingGameState,
            _ => null,
        };
        if (state is null || !sources.Layouts.Contains(state))
        {
            throw new InvalidDataException($"No game state class is known for the game mode {gameModeClass} (script class {script})");
        }

        string name = state[1..];
        return new ArchetypeClass(ScriptLayouts.ScriptPackage + name, ScriptLayouts.ScriptPackage + ClassDefaultPrefix + name);
    }

    /// <summary>The packages of the data layers the class default of <paramref name="gameModeClass"/> names.</summary>
    private static string[] DataLayers(MapRuleSources sources, string gameModeClass)
    {
        return sources.Nearest(ClassDefault(sources, gameModeClass), GameModeMembers.DependentDataLayers) is { } found
            ? [.. found.Values.Get<object[]>(GameModeMembers.DependentDataLayers).Cast<ObjectReference>().Select(layer => sources.PublicExport(found.Package, layer).Package)]
            : [];
    }

    private static ExportRef Referenced(MapRuleSources sources, CookedPackage map, PropertyBag bag, string member)
    {
        return sources.Packages.Reference(map, bag.Get<ObjectReference>(member).Value)
            ?? throw new InvalidDataException($"{map.Name}: the level script's {member} is none");
    }
}
