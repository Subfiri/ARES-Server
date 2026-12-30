using System.Collections.Immutable;

namespace Ares.Structs.Game.World;

/// <summary>
/// A kind of ARC wreck that spawners put on the maps, and every raid picks which ones place theirs. Couriers and Probes lie under
/// a plume of smoke: raiders breach the hatch, then anyone can search it. Rocketeers and Wasps are the same wrecks some maps also
/// place themselves (<see cref="HuskClasses"/>), and are searched right away.
/// </summary>
/// <param name="Husk">Its class, its breach and what can be searched on it, which work as on the wrecks the maps place.</param>
/// <param name="Breach">Where its hatch is breached, seen from the wreck; null for one that is searched right away.</param>
/// <param name="Searches">Where its containers are searched, seen from the wreck, in the order of <see cref="HuskModel.Containers"/>.</param>
public sealed record CrashedArc(HuskModel Husk, HuskPlace? Breach, ImmutableArray<HuskPlace> Searches)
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

    /// <summary>Packages of the Blueprints of every wreck that spawners put on the maps.</summary>
    public static IReadOnlyList<string> Blueprints { get; } = [Courier, Probe, HuskClasses.Rocketeer, HuskClasses.Wasp, HuskClasses.StunningRocketeer, HuskClasses.StunningWasp];

    /// <summary>Tags of what is inside a Courier and a Probe; the others have those of <see cref="HuskClasses.LootTypes"/>.</summary>
    public static IReadOnlyList<string> LootTypes { get; } = [CourierLoot, ProbeLoot];

    /// <summary>
    /// Names of the mesh components that move once a raider opens the wreck: the hatches a breach blows off, the Probe's head once
    /// it is cracked, which stands where the whole one does, a little askew, and the lids of the Rocketeers and Wasps.
    /// </summary>
    public static IReadOnlyList<string> PartsOfBreach { get; } =
        ["Hatch_01_A", "Hatch", "SM_ProbeCrashed_01_Head_01_A_Cracked", "SM_EnemyWreck_Lid_02", "SM_EnemyWreck_Lid_03_A", "Lid"];
}
