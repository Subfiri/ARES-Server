using System.Collections.Immutable;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;
using Q = Ares.Structs.Game.World.InteractQuestMembers;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads the objects a map places whose use counts for a quest (<see cref="QuestObject"/>): those with a component of
/// <see cref="Q.ClassPath"/>. An interaction that counts for an asset with <see cref="Q.LimitsToQuestHavers"/> is for quests
/// alone; the others, such as the search of a container, are for everyone. Read the persistent level, every cell and every
/// placed level with <see cref="ReadLevel"/>, then <see cref="Build"/>.
/// </summary>
/// <param name="sources">The packages and script layouts.</param>
/// <param name="scenes">Resolves the interactions' world transforms.</param>
internal sealed class QuestObjectReader(MapRuleSources sources, SceneResolver scenes)
{
    private const int LocationDigits = 2;
    private const int SecondsDigits = 4;

    private readonly QuestInteractionReader _interactions = new(sources);
    private readonly List<QuestObject> _objects = [];

    /// <summary>Reads the quest objects placed in <paramref name="package"/>, the level <paramref name="cell"/>.</summary>
    /// <exception cref="InvalidDataException">An object's quest component does not decode, limits an interaction the object does not have, or gives an item for one that counts for nothing.</exception>
    public void ReadLevel(string cell, CookedPackage package)
    {
        HashSet<int> levels = PlacedActors.Levels(package);
        foreach (IGrouping<int, ZenExport> actor in package.Exports.Where(_interactions.IsQuestComponent)
            .Where(export => PlacedActors.ActorOf(package, export, levels) is not null).GroupBy(export => export.Outer.ExportIndex))
        {
            QuestInteraction[] interactions = _interactions.Read(
                package.Header.ExportPath(actor.Key),
                package.Exports[actor.Key].Class is { Kind: PackageObjectKind.PackageImport } type ? sources.Packages.Resolve(package, type) : null,
                actor.Select(export => new ExportRef(package, export)),
                name => package.Child(actor.Key, name) is { } found ? new ExportRef(package, found) : null,
                component => DecimalRounding.Round(scenes.WorldTransform(package, component.Export).Translation, LocationDigits));
            if (interactions.Length > 0)
            {
                _objects.Add(new QuestObject(cell, package.Exports[actor.Key].Name, [.. interactions], ActorLocation(package, actor.Key), State(package, actor.Key)));
            }
        }
    }

    /// <summary>The objects read so far, ordered by cell and actor name (ordinal).</summary>
    public ImmutableArray<QuestObject> Build() =>
        [.. _objects.OrderBy(row => row.Cell, StringComparer.Ordinal).ThenBy(row => row.Actor, StringComparer.Ordinal)];

    // Every component is attached to the actor's root, some by way of others. A level leaves out those that are as in the class.
    private Vector3D? ActorLocation(CookedPackage package, int actor) =>
        package.ChildrenOf(actor).FirstOrDefault(SceneResolver.IsScene) is { } component ? QuestAssets.ActorLocation(scenes, package, component) : null;

    private QuestObjectState? State(CookedPackage package, int actor)
    {
        ZenExport[] components = [.. package.ChildrenOf(actor).Where(child => sources.Packages.ScriptPath(child.Class) == Q.StateClassPath)];
        if (components is not [{ } component])
        {
            return components.Length == 0 ? null : throw new InvalidDataException($"{package.Header.ExportPath(actor)} has {components.Length} states");
        }

        PropertyBag state = sources.Members(new ExportRef(package, component), Q.RunDuration, Q.StartsActive, Q.StartDelay);
        double seconds = state.Get(Q.RunDuration, -1.0);
        return new QuestObjectState(
            component.Name,
            seconds < 0 ? null : DecimalRounding.Round(seconds, SecondsDigits),
            state.Get(Q.StartsActive, false),
            DecimalRounding.Round(state.Get(Q.StartDelay, 0.0), SecondsDigits));
    }
}
