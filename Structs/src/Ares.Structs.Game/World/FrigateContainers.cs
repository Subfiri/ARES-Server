using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.World;

/// <summary>The loot containers aboard the Frigate (<c>AFrigateLootContainer</c>), which its level places like any other actor of it.</summary>
public static class FrigateContainerClasses
{
    /// <summary>Script path of a container.</summary>
    public const string ActorClass = "/Script/Angelscript.FrigateLootContainer";

    /// <summary>Class whose replication layout a container uses: neither its script nor its Blueprints add a replicated member.</summary>
    public const string ReplicatedClass = ClassPaths.LootContainerSingle;

    /// <summary>Tags of what is inside: that of the Blueprints, and the one the level gives about half of the containers instead.</summary>
    public static IReadOnlyList<string> LootTypes { get; } = ["Loot.Activity.Frigate.Hatches", "Loot.Activity.Frigate.HatchesLow"];
}
