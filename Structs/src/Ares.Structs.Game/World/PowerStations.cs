using System.Collections.Immutable;
using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.World;

/// <summary>
/// A power station that gives doors power when raiders put carried objects (such as fuel cells or field crates) into its
/// drop box(es), without a separate switch. Stella Montis places single-slot and three-slot stations.
/// </summary>
/// <param name="DataLayer">Name of the data layer that streams it, or null when the map always has it.</param>
/// <param name="Cell">Level that places it.</param>
/// <param name="Actor">Its actor's name.</param>
/// <param name="Blueprint">Its Blueprint class path (<see cref="PowerStationClasses"/>).</param>
/// <param name="Slots">Number of carried objects it takes before giving power to its doors.</param>
/// <param name="HatchSeconds">Seconds its hatch takes to shut once it is full.</param>
/// <param name="Box">Its drop box description (shared across slots for a multi-slot station).</param>
/// <param name="Doors">The doors it powers, in its order.</param>
public sealed record PowerStation(string? DataLayer, string Cell, string Actor, string Blueprint, int Slots, double HatchSeconds, DropBox Box,
    ImmutableArray<PoweredDoor> Doors)
{
    /// <summary>Whether this station uses the <c>AMultiPowerStation</c> replication layout.</summary>
    public bool IsMulti => Blueprint == ClassPaths.BpMultiPowerStationC;
}

/// <summary>The classes of the power stations ARES serves and their component names.</summary>
public static class PowerStationClasses
{
    /// <summary>Packages of the power station Blueprints.</summary>
    public static IReadOnlyList<string> Stations { get; } =
    [
        "/Game/Pioneer/Environment/Props/Interactables/PowerStation_01/BP_PowerStation",
        "/Game/Pioneer/Environment/Props/Interactables/PowerStation_01/BP_PowerStation_Clean",
        "/Game/Pioneer/Environment/Props/Interactables/MultiPowerStation_01/BP_MultiPowerStation",
    ];

    /// <summary>The single-slot drop box component.</summary>
    public const string BoxComponent = "DropzoneComponent";

    /// <summary>Prefix of the drop box components on <c>BP_MultiPowerStation</c> (<c>DropzoneComponent_1</c>, ...).</summary>
    public const string MultiBoxPrefix = "DropzoneComponent_";

    /// <summary>The interaction that puts a carried object into the station.</summary>
    public const string BoxInteraction = "DropInteractionComponent";

    /// <summary>The component that shuts the hatch of a station or of a signal drop zone.</summary>
    public const string HatchAnimation = "HatchAnimationComponent";

    /// <summary>The component by which the station powers doors.</summary>
    public const string Power = "PowerComponent";

    /// <summary>Returns the drop box component name for a slot index (0-based).</summary>
    /// <param name="station">The station.</param>
    /// <param name="slot">Zero-based slot index.</param>
    /// <returns>The component name.</returns>
    public static string BoxName(PowerStation station, int slot) =>
        station.IsMulti ? $"{MultiBoxPrefix}{slot + 1}" : BoxComponent;
}
