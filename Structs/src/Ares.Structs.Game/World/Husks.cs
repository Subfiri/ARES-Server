using System.Collections.Immutable;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.World;

/// <summary>The wrecks of ARCs a map places for raiders to search.</summary>
/// <param name="Models">The kinds of wreck the map places, ordered by class (ordinal).</param>
/// <param name="Placed">The wrecks, ordered by level, then by actor name (ordinal).</param>
public sealed record Husks(ImmutableArray<HuskModel> Models, ImmutableArray<Husk> Placed);

/// <summary>A kind of wreck.</summary>
/// <param name="Class">Class path of its Blueprint.</param>
/// <param name="Breach">How raiders breach its hatch before anyone can search it; null for one that is searched right away.</param>
/// <param name="Containers">What can be searched on it; a pile has one container for each of its wrecks.</param>
public sealed record HuskModel(string Class, HuskBreach? Breach, ImmutableArray<HuskContainer> Containers);

/// <summary>The breach of a wreck's hatch.</summary>
/// <param name="Interaction">What the character does.</param>
/// <param name="KeepsProgress">Whether a breach goes on where the last one stopped.</param>
/// <param name="BreachItems">Asset name of the breach items it draws from, or null.</param>
public sealed record HuskBreach(BunkerInteraction Interaction, bool KeepsProgress, string? BreachItems);

/// <summary>A container of a wreck.</summary>
/// <param name="Container">What it holds and how raiders search it.</param>
/// <param name="HoldsEverySearch">Whether every search takes the hold of the first, instead of opening at once.</param>
public sealed record HuskContainer(BeaconContainer Container, bool HoldsEverySearch);

/// <summary>A wreck the map places.</summary>
/// <param name="Cell">Package of the level it is in.</param>
/// <param name="DataLayer">Data layer it is part of, or null when it is always there.</param>
/// <param name="Actor">Name of its actor.</param>
/// <param name="Model">Its kind, as an index in <see cref="Husks.Models"/>.</param>
/// <param name="Breach">Where its hatch is breached; null for one that is searched right away.</param>
/// <param name="Searches">Where its containers are searched, in the order of <see cref="HuskModel.Containers"/>.</param>
public sealed record Husk(string Cell, string? DataLayer, string Actor, int Model, HuskPlace? Breach, ImmutableArray<HuskPlace> Searches);

/// <summary>Where an interaction of a wreck is in the world, which the character lines up with.</summary>
/// <param name="Location">The place.</param>
/// <param name="Yaw">Its heading, in degrees.</param>
public sealed record HuskPlace(Vector3D Location, double Yaw);

/// <summary>The classes of the wrecks, their components and the script members the tables read.</summary>
public static class HuskClasses
{
    private const string Folder = "/Game/Pioneer/Interactables/LootActivity/";

    /// <summary>Package of the Blueprint of a Rocketeer's wreck.</summary>
    public const string Rocketeer = $"{Folder}BP_ARCHusk_Medium_WA";

    /// <summary>Package of the Blueprint of a Wasp's wreck.</summary>
    public const string Wasp = $"{Folder}BP_ARCHusk_Small_WA";

    /// <summary>Package of the Blueprint of a Rocketeer's wreck that shocks whoever comes close. Only spawners have it.</summary>
    public const string StunningRocketeer = $"{Folder}BP_StunningHuskMedium_WA_01";

    /// <summary>Package of the Blueprint of a Wasp's wreck that shocks whoever comes close. Only spawners have it.</summary>
    public const string StunningWasp = $"{Folder}BP_StunningHuskSmall_WA";

    /// <summary>Packages of the Blueprints of the wrecks the maps place: a Rocketeer, a Wasp, a pile of both and a Baron's head.</summary>
    public static IReadOnlyList<string> Blueprints { get; } =
        [Rocketeer, Wasp, $"{Folder}BP_HuskPile", "/Game/Pioneer/Items/LootSpawners/SpacerTech/BP_Husk_BaronHead_WA"];

    /// <summary>Tags of what is inside: that of a Rocketeer, of a Wasp, of any other wreck, and of the two that shock.</summary>
    public static IReadOnlyList<string> LootTypes { get; } =
        ["Loot.Activity.Husk.Rocketeer", "Loot.Activity.Husk.Wasp", "Loot.Activity.Husk", "Loot.Activity.Husk.Stunning.Rocketeer", "Loot.Activity.Husk.Stunning.Wasp"];

    /// <summary>Whether a class is one of the wrecks that shock whoever comes close.</summary>
    /// <param name="type">Class path.</param>
    /// <returns>True when it is.</returns>
    public static bool IsStunning(string type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type.StartsWith($"{StunningRocketeer}.", StringComparison.Ordinal) || type.StartsWith($"{StunningWasp}.", StringComparison.Ordinal);
    }

    /// <summary>Class whose replication layout a wreck uses: its Blueprint adds no replicated member.</summary>
    public const string HuskClass = ClassPaths.SimpleLootActivity;

    /// <summary>The interaction that breaches a hatch. Every wreck has one, also those whose hatch needs no breach.</summary>
    public const string BreachInteraction = "UnlockInteraction";

    /// <summary>The component that says what a search counts as.</summary>
    public const string Quests = "LootQuestComponent";

    /// <summary><c>ULootStateMachineComponent.bUseDedicatedUnlockInteraction</c>: whether a hatch is breached before the search.</summary>
    public const string BreachesFirst = "bUseDedicatedUnlockInteraction";

    /// <summary><c>ULootStateMachineComponent.bUseDedicatedUnlockInteraction</c> when no Blueprint sets it.</summary>
    public const bool DefaultBreachesFirst = true;

    /// <summary><c>ULootStateMachineComponent.bInChargeOfLootInteractions</c>: whether the breach is what makes a wreck searchable.</summary>
    public const string EnablesSearch = "bInChargeOfLootInteractions";

    /// <summary><c>ULootStateMachineComponent.bInChargeOfLootInteractions</c> when no Blueprint sets it.</summary>
    public const bool DefaultEnablesSearch = true;

    /// <summary>The component that says what is inside a wreck whose item container does not.</summary>
    public const string Loot = "DynamicLootComponent";

    /// <summary><c>UDynamicLootComponent.LootType</c>: tag of what is inside.</summary>
    public const string LootType = "LootType";

    /// <summary><c>ULootInteractionComponent.LootComponentSelector</c>: the item container a search opens, on a wreck with several.</summary>
    public const string SearchedContainer = "LootComponentSelector";

    /// <summary>The name of the component in such a selector.</summary>
    public const string SelectedComponent = "Unknown1";
}
