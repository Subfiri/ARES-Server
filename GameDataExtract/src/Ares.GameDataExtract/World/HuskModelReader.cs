using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;
using B = Ares.Structs.Game.Loot.LootContainerBlueprintMembers;

namespace Ares.GameDataExtract.World;

/// <summary>Reads how raiders breach and search a kind of wreck (<see cref="HuskModel"/>) from its Blueprint.</summary>
/// <param name="sources">The packages and script layouts.</param>
/// <param name="scenes">Resolves scene components.</param>
internal sealed class HuskModelReader(MapRuleSources sources, SceneResolver scenes)
{
    private const string TemplateSuffix = "_GEN_VARIABLE";
    private const string ClassSuffix = "_C";
    private const int Digits = 4;

    private readonly BeaconContainerReader _containers = new(sources, scenes);

    /// <summary>The kind of wreck a Blueprint is.</summary>
    /// <param name="blueprint">The Blueprint's package.</param>
    /// <exception cref="InvalidDataException">It does not decode as expected.</exception>
    public HuskModel Read(CookedPackage blueprint)
    {
        ExportRef state = BeaconContainerReader.Component(blueprint, HarvesterClasses.LootState);
        PropertyBag settings = sources.Members(state, HuskClasses.BreachesFirst, HuskClasses.EnablesSearch, LaunchTowerBoxClasses.Waits);
        bool breaches = settings.Get(HuskClasses.BreachesFirst, HuskClasses.DefaultBreachesFirst);
        if (settings.Get(LaunchTowerBoxClasses.Waits, false) || !settings.Get(HuskClasses.EnablesSearch, HuskClasses.DefaultEnablesSearch))
        {
            throw new InvalidDataException($"{state.Path} does not open right after its breach");
        }

        string[] containers = Components(blueprint, B.ItemContainerClassPath);
        return new HuskModel(
            $"{blueprint.Name}.{blueprint.Name[(blueprint.Name.LastIndexOf('/') + 1)..]}{ClassSuffix}",
            breaches ? Breach(BeaconContainerReader.Component(blueprint, HuskClasses.BreachInteraction)) : null,
            [.. Components(blueprint, B.InteractionClassPath).Select(search => Container(blueprint, search, containers))]);
    }

    /// <summary>Where a component is: in the world for one a level places, seen from the actor for one of a Blueprint.</summary>
    /// <param name="component">The component.</param>
    /// <exception cref="InvalidDataException">It does not decode.</exception>
    public HuskPlace Place(ExportRef component)
    {
        (Vector3D location, Rotator rotation) = PlacedRoot.Read(scenes, component, tilted: true);
        return new HuskPlace(location, rotation.Yaw);
    }

    // Names of a Blueprint's components of a class: its own, and those it adds for the other wrecks of a pile.
    private string[] Components(CookedPackage blueprint, string type) =>
    [
        .. blueprint.Exports.Where(export => sources.Packages.ScriptPath(export.Class) == type)
            .Select(export => export.Name.EndsWith(TemplateSuffix, StringComparison.Ordinal) ? export.Name[..^TemplateSuffix.Length] : export.Name).Order(StringComparer.Ordinal),
    ];

    private HuskBreach Breach(ExportRef interaction)
    {
        PropertyBag settings = sources.Members(interaction, ExtractorClasses.PersistHoldProgress, B.EquipRaiderTool);
        return settings.Get(B.EquipRaiderTool, false)
            ? new HuskBreach(BunkerInteractionReader.Read(sources, interaction), settings.Get(ExtractorClasses.PersistHoldProgress, false),
                sources.Nearest(interaction, B.BreachItems) is { } stored
                    ? sources.Packages.Reference(stored.Package, stored.Values.Get(B.BreachItems, default(ObjectReference)).Value)?.Export.Name : null)
            : throw new InvalidDataException($"{interaction.Path} is not breached with the raider tool");
    }

    private HuskContainer Container(CookedPackage blueprint, string search, string[] containers)
    {
        ExportRef interaction = BeaconContainerReader.Component(blueprint, search);
        PropertyBag settings = sources.Members(interaction, HuskClasses.SearchedContainer, B.DisableHoldAfterFirstOpen);

        // The selection may name some other component, such as the mesh: the game then takes the first container the actor has.
        string? selected = settings.Contains(HuskClasses.SearchedContainer) ? settings.Get<PropertyBag>(HuskClasses.SearchedContainer).Get(HuskClasses.SelectedComponent, B.ItemContainerComponent) : null;
        string container = containers is [{ } only] ? only : containers.FirstOrDefault(name => name == selected) ?? B.ItemContainerComponent;
        if (!containers.Contains(container, StringComparer.Ordinal))
        {
            throw new InvalidDataException($"{interaction.Path} searches {container}, which is no item container");
        }

        return new HuskContainer(
            _containers.Read(blueprint, HuskClasses.Quests, search, container, alignedApart: false) with
            {
                Location = DecimalRounding.Round(PlacedRoot.Read(scenes, interaction, tilted: true).Location, Digits),
            },
            !settings.Get(B.DisableHoldAfterFirstOpen, LootInteractionDefaults.DisablesHoldAfterFirstOpen));
    }
}
