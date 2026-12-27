using System.Collections.Immutable;

namespace Ares.Structs.Game.World;

/// <summary>
/// A kind of ARC that lies crashed on the maps, under a plume of smoke: raiders breach its hatch, then anyone can search it.
/// The maps do not place these wrecks. They have spawners for them, and every raid picks which ones place theirs.
/// </summary>
/// <param name="Husk">Its class, its breach and what can be searched on it, which work as on the wrecks the maps place.</param>
/// <param name="Breach">Where its hatch is breached, seen from the wreck.</param>
/// <param name="Searches">Where its containers are searched, seen from the wreck, in the order of <see cref="HuskModel.Containers"/>.</param>
public sealed record CrashedArc(HuskModel Husk, HuskPlace Breach, ImmutableArray<HuskPlace> Searches)
{
    /// <summary>What a breach sets off around it, or null for one that stays quiet. Game data older than the alarms has none.</summary>
    public ProbeAlarm? Alarm { get; init; }
}

/// <summary>The classes of the crashed ARCs and the tags of what is inside.</summary>
public static class CrashedArcClasses
{
    /// <summary>Package of the Blueprint of a crashed ARC Courier.</summary>
    public const string Courier = "/Game/Pioneer/Interactables/LootActivity/BP_ARC_CargoShip";

    /// <summary>Package of the Blueprint of a crashed ARC Probe.</summary>
    public const string Probe = "/Game/Pioneer/Environment/Props/Interactables/ProbeCrashed_01/BP_ProbeCrashed_02";

    /// <summary>Tag of what is inside a crashed ARC Courier.</summary>
    public const string CourierLoot = "Loot.Activity.CourierWreckage";

    /// <summary>Tag of what is inside a crashed ARC Probe.</summary>
    public const string ProbeLoot = "Loot.Activity.ARCProbeCrashed";

    /// <summary>Distance within which a wreck is relevant to a player, in centimetres: that of any actor whose class sets none.</summary>
    public const double NetCullDistance = 15000;

    /// <summary>Packages of their Blueprints.</summary>
    public static IReadOnlyList<string> Blueprints { get; } = [Courier, Probe];

    /// <summary>Tags of what is inside.</summary>
    public static IReadOnlyList<string> LootTypes { get; } = [CourierLoot, ProbeLoot];

    /// <summary>
    /// Names of the mesh components the breach changes: the hatches it blows off, and the Probe's head once it is cracked. It
    /// stands where the whole one does, a little askew.
    /// </summary>
    public static IReadOnlyList<string> PartsOfBreach { get; } = ["Hatch_01_A", "Hatch", "SM_ProbeCrashed_01_Head_01_A_Cracked"];
}
