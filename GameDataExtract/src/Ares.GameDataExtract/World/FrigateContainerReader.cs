using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;
using B = Ares.Structs.Game.Loot.LootContainerBlueprintMembers;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads the loot containers in the Frigate's level (<see cref="FrigateArrival.Containers"/>): how raiders search them from their
/// Blueprints, and from the level where they are, what is inside and where their prompt is.
/// </summary>
internal static class FrigateContainerReader
{
    private const int Digits = 4;

    /// <summary>The containers in <paramref name="level"/>, ordered by actor name (ordinal).</summary>
    /// <param name="sources">The packages and script layouts.</param>
    /// <param name="level">The ship's level.</param>
    /// <exception cref="InvalidDataException">A container does not decode as expected.</exception>
    public static Husks Read(MapRuleSources sources, CookedPackage level)
    {
        SceneResolver scenes = new ComponentReader(sources.Packages).Scenes;
        BeaconContainerReader reader = new(sources, scenes);
        (string Actor, Kind Kind, HuskPlace Place)[] containers =
        [
            .. PlacedActors.Actors(level)
                .Where(actor => actor.Class.Kind == PackageObjectKind.PackageImport && sources.NativeClassOf(level, actor.Class, level.Name) == FrigateContainerClasses.ActorClass)
                .OrderBy(actor => actor.Name, StringComparer.Ordinal)
                .Select(Container),
        ];
        Kind[] kinds = [.. containers.Select(container => container.Kind).Distinct().OrderBy(kind => kind.Class, StringComparer.Ordinal).ThenBy(kind => kind.LootType, StringComparer.Ordinal)];
        return new Husks(
            [.. kinds.Select(Model)],
            [.. containers.Select(container => new Husk(level.Name, null, container.Actor, Array.IndexOf(kinds, container.Kind), null, [container.Place]))]);

        (string, Kind, HuskPlace) Container(ZenExport actor)
        {
            ExportRef search = PoweredActors.Component(level, actor, B.InteractionComponent);
            ExportRef type = sources.Packages.Resolve(level, actor.Class) ?? throw new InvalidDataException($"{level.Name}: {actor.Name} has no class");
            string lootType = MapRuleSources.Tag(sources.Members(PoweredActors.Component(level, actor, B.ItemContainerComponent), ItemContainerComponentMembers.LootType)
                .Get<PropertyBag>(ItemContainerComponentMembers.LootType));
            (Vector3D location, Rotator rotation) = PlacedRoot.Read(scenes, search, tilted: true);
            return (actor.Name, new Kind(type.Package.Name, type.Path, lootType, DecimalRounding.Round(scenes.RelativePlace(level, search.Export).Location, Digits)),
                new HuskPlace(location, rotation.Yaw));
        }

        HuskModel Model(Kind kind)
        {
            CookedPackage blueprint = sources.Load(kind.Blueprint);
            bool holdsOnce = sources.Members(BeaconContainerReader.Component(blueprint, B.InteractionComponent), B.DisableHoldAfterFirstOpen)
                .Get(B.DisableHoldAfterFirstOpen, LootInteractionDefaults.DisablesHoldAfterFirstOpen);
            return new HuskModel(kind.Class, null,
                [new HuskContainer(reader.Read(blueprint, B.QuestComponent, alignedApart: false) with { LootType = kind.LootType, Location = kind.Prompt }, !holdsOnce)]);
        }
    }

    // Containers that are searched the same way: of one Blueprint, with the same inside and the prompt at the same place of them.
    private sealed record Kind(string Blueprint, string Class, string LootType, Vector3D Prompt);
}
