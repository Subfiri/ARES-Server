using Ares.Raid.World.Loot;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Actors;

/// <summary>A wreck as one player sees it.</summary>
/// <param name="Shared">The wreck.</param>
/// <param name="Container">Index of the container they have open, or null.</param>
/// <param name="ItemContainer">Its id among the player's containers while they have it open, else null.</param>
public readonly record struct HuskView(HuskState Shared, int? Container = null, int? ItemContainer = null);

/// <summary>What a player uses at a wreck.</summary>
/// <param name="Husk">Wreck index.</param>
/// <param name="Container">Index of the container they search, or null for the hatch they breach.</param>
public readonly record struct HuskTarget(int Husk, int? Container);

/// <summary>The ids of the wrecks of one kind of place: those the map has, or those a raid puts there.</summary>
internal interface IWreckNames
{
    /// <summary>Id of an interaction of a wreck.</summary>
    /// <param name="target">The wreck, and its container or its hatch.</param>
    /// <returns>The id.</returns>
    ulong Interaction(HuskTarget target);

    /// <summary>What an interaction id belongs to.</summary>
    /// <param name="interaction">Interaction id.</param>
    /// <returns>The wreck and what a player uses there, or null when it is none of a wreck.</returns>
    HuskTarget? Find(ulong interaction);

    /// <summary>Id of an animation set of the wrecks' interactions.</summary>
    /// <param name="container">The set as the game data names it, or null for none.</param>
    /// <returns>The id, or 0 for none.</returns>
    ulong Animation(string? container);
}

/// <summary>A component of a wreck that clients hear of.</summary>
internal enum WreckPart
{
    /// <summary>Whether the wreck is open.</summary>
    LootState = 0,

    /// <summary>The interaction that breaches the hatch.</summary>
    Breach = 1,

    /// <summary>The interaction that searches a container.</summary>
    Search = 2,

    /// <summary>What is in a container.</summary>
    Items = 3,
}

/// <summary>What clients get of a wreck, however they got the wreck itself.</summary>
internal static class WreckContents
{
    /// <summary>The components of a wreck that differ from what a client shows, or all of them for a client that has none yet.</summary>
    /// <param name="replication">Replication context (knows the interaction and loot-state enums).</param>
    /// <param name="model">The wreck's kind.</param>
    /// <param name="shown">What the client shows, or null for nothing yet.</param>
    /// <param name="view">The wreck as the player sees it now.</param>
    /// <returns>The components, each with the index of its container (0 for one of the wreck itself).</returns>
    public static IEnumerable<(WreckPart Part, int Container, ActorContentBlock Content)> Of(ReplicationContext replication, HuskModel model, HuskView? shown, HuskView view)
    {
        HuskState state = view.Shared;
        HuskState? before = shown?.Shared;
        if (before is null || (before.Loot, before.ChangedAt) != (state.Loot, state.ChangedAt))
        {
            yield return (WreckPart.LootState, 0, replication.Encode(HarvesterClasses.LootStateClass, new Dictionary<string, object?>
            {
                [PropertyNames.LootState] = (ulong)state.Loot,
                [PropertyNames.StateChangeTimestamp] = state.ChangedAt,
            }));
        }

        if (before is null || (before.Breach, before.Hold, before.KeptSeconds) != (state.Breach, state.Hold, state.KeptSeconds))
        {
            yield return (WreckPart.Breach, 0, replication.Encode(MultiProbeClasses.InteractionClass, new Dictionary<string, object?>
            {
                [PropertyNames.CurrentInteractionState] = (ulong)state.Breach,
                [PropertyNames.InteractionServerHoldStartedTime] = state.Hold?.StartsAt ?? LootInteractions.NoHoldStartedTime,
                [PropertyNames.PersistedTime] = state.KeptSeconds,
            }));
        }

        for (int container = 0; container < model.Containers.Length; container++)
        {
            LootView now = Search(view, container);
            LootView? last = shown is { } old ? Search(old, container) : null;
            double kept = state.Containers[container].KeptSeconds;
            double keptBefore = before?.Containers[container].KeptSeconds ?? 0;
            if (now == last && kept.Equals(keptBefore))
            {
                continue;
            }

            Dictionary<string, object?> search = LootSearchValues.Interaction(now, last, model.Containers[container].HoldsEverySearch);
            if (!kept.Equals(keptBefore))
            {
                search[PropertyNames.PersistedTime] = kept;
            }

            yield return (WreckPart.Search, container, replication.Encode(HarvesterClasses.SearchClass, search));
            if (LootSearchValues.ItemContainer(now, last) is { Count: > 0 } items)
            {
                yield return (WreckPart.Items, container, replication.Encode(HarvesterClasses.ContainerClass, items));
            }
        }
    }

    /// <summary>The animation sets of a kind of wreck's interactions, as the game data names them.</summary>
    /// <param name="model">The kind.</param>
    /// <returns>The sets: the breach's first.</returns>
    public static IEnumerable<string> Animations(HuskModel model) =>
        model.Containers.Select(container => container.Container.AnimationContainer).Prepend(model.Breach?.Interaction.AnimationContainer).OfType<string>();

    /// <summary>Exports the animation sets of kinds of wreck.</summary>
    /// <param name="models">The kinds.</param>
    /// <param name="exports">Where to add them.</param>
    /// <returns>The id of each set, by its name in the game data.</returns>
    public static Dictionary<string, ulong> Export(IEnumerable<HuskModel> models, NamedExports exports)
    {
        Dictionary<string, ulong> animations = new(StringComparer.Ordinal);
        foreach (string animation in models.SelectMany(Animations))
        {
            // The data names the animations of a breach by their package, those of a search by their object path.
            animations.TryAdd(animation, animation.Contains('.', StringComparison.Ordinal) ? exports.Add(animation) : exports.AddAsset(animation));
        }

        return animations;
    }

    private static LootView Search(HuskView view, int container) =>
        view.Shared.Containers[container].Shared.Search(view.Shared.Searchable, view.Container == container ? view.ItemContainer : null);
}
