using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>What the readers of quest objects, areas and photo targets share.</summary>
internal static class QuestAssets
{
    private const int LocationDigits = 2;
    private const int MaxDepth = 32;

    /// <summary>The assets <paramref name="holder"/> counts as, a component or an actor with <see cref="InteractQuestMembers.Quests"/>. A slot may be empty.</summary>
    /// <exception cref="InvalidDataException">The member does not decode, or no container has an asset.</exception>
    public static ExportRef[] Of(MapRuleSources sources, ExportRef holder) => sources.Nearest(holder, InteractQuestMembers.Quests) is not ({ } values, { } package) ? [] :
    [
        .. values.Get<object[]>(InteractQuestMembers.Quests, []).Cast<ObjectReference>().Where(quest => quest.Value != 0)
            .Select(quest => sources.Packages.Reference(package, quest.Value) ?? throw new InvalidDataException($"{holder.Path} counts for an asset no container has")),
    ];

    /// <summary>The world location, in centimetres, of a placed actor: that of the component <paramref name="component"/> is attached to in the end, or its own.</summary>
    /// <param name="scenes">Resolves the components.</param>
    /// <param name="package">The level.</param>
    /// <param name="component">One of the actor's components.</param>
    /// <exception cref="InvalidDataException">A component does not decode, or they are attached in a circle.</exception>
    public static Vector3D ActorLocation(SceneResolver scenes, CookedPackage package, ZenExport component)
    {
        ZenExport root = component;
        for (int depth = 0; depth < MaxDepth; depth++)
        {
            // The parent can be a component of another actor.
            if (scenes.AttachParent(package, root) is not { } parent || parent.Outer != component.Outer)
            {
                return DecimalRounding.Round(scenes.WorldTransform(package, root).Translation, LocationDigits);
            }

            root = parent;
        }

        throw new InvalidDataException($"{package.Header.ExportPath(component.Index)} is attached too deep");
    }
}
