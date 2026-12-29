using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Loot;

/// <summary>A component of a loot container the client knows by name: replicated, or the attach parent of one.</summary>
/// <param name="Name">Component name (a stable subobject of the container).</param>
/// <param name="Class">Component class.</param>
/// <param name="AttachParent">Name of the component it is attached to, or null for the root.</param>
public sealed record LootContainerComponent(string Name, string Class, string? AttachParent);

/// <summary>How a loot container gives its contents (<c>ELootAcquisitionMethod</c>).</summary>
public enum LootAcquisitionMethod : byte
{
    /// <summary>The loot screen opens, where the raider takes what they want.</summary>
    LootUi = 0,

    /// <summary>The contents go into the raider's backpack by themselves.</summary>
    AutoFill = 1,

    /// <summary>The contents fall out next to the container.</summary>
    Dispenser = 2,
}

/// <summary>How one loot container class is searched.</summary>
/// <param name="Container">Container class, with its class default.</param>
/// <param name="ActorClass">Replication layout of the container actor.</param>
/// <param name="Components">Components the client knows by name, in the order the container sends them.</param>
/// <param name="PromptLocation">The search prompt (the interaction component) relative to the container.</param>
/// <param name="SearchLocation">Where the character's search starts, in the space of the container, as the interactor reports it.</param>
/// <param name="SearchAnimation">Animation set the character plays while searching, or null.</param>
/// <param name="AlignmentSeconds">Time the character takes to line up with the container before the hold starts.</param>
/// <param name="HoldSeconds">Hold time of a first search.</param>
/// <param name="OpenDelaySeconds">
/// Wait after a first search's hold before the contents show (the lid opening); the hidden items start revealing then.
/// </param>
/// <param name="EquipsRaiderTool">Whether a first search draws the raider tool (breach and search).</param>
/// <param name="PromptDistance">Prompt distance while the character searches.</param>
/// <param name="OpenedPromptDistance">Prompt distance once the container has been opened (no hold).</param>
/// <param name="SlotCount">Slots of the container's item container.</param>
/// <param name="RequiredSkill">Asset name of the character skill a raider needs to use the container, or null when anyone may.</param>
/// <param name="BreachItems">Asset name of the <see cref="BreachItemList"/> a breach of the container draws from, or null.</param>
/// <param name="Interactions">Asset names of the interactions a search counts as for quests and experience, in the order the class lists them.</param>
public sealed record LootContainerClass(
    ArchetypeClass Container,
    string ActorClass,
    IReadOnlyList<LootContainerComponent> Components,
    Vector3D PromptLocation,
    Vector3D SearchLocation,
    string? SearchAnimation,
    double AlignmentSeconds,
    double HoldSeconds,
    double OpenDelaySeconds,
    bool EquipsRaiderTool,
    double PromptDistance,
    double OpenedPromptDistance,
    int SlotCount,
    string? RequiredSkill,
    string? BreachItems,
    IReadOnlyList<string> Interactions)
{
    /// <summary>How a raider gets the contents at the end of the hold.</summary>
    public LootAcquisitionMethod Acquisition { get; init; }

    /// <summary>
    /// Where the contents of a <see cref="LootAcquisitionMethod.Dispenser"/> fall from, relative to the container. Null for any other container,
    /// and in game data from before ARES read these places.
    /// </summary>
    public IReadOnlyList<Vector3D>? DispenserLocations { get; init; }

    /// <summary>Whether every search has the hold and the animation of the first, instead of opening at once.</summary>
    public bool HoldsEverySearch { get; init; }

    /// <summary>Seconds from when the container is emptied until it can be searched like new; null when it stays empty.</summary>
    public double? ResetSeconds { get; init; }

    /// <summary>Whether the container disappears once a raider has collected all of it: a plant, whose fruit is the container.</summary>
    public bool HiddenOnceCollected { get; init; }

    /// <summary>Whether players can only take items out of it, not put any in.</summary>
    public bool TakeOnly { get; init; }
}
