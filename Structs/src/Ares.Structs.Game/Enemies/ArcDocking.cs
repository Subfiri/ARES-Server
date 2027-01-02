using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.Enemies;

/// <summary>What an ARC that docks at a ship is up to.</summary>
public enum ArcDockingState : byte
{
    /// <summary>It has nothing to do with the ship: it goes about below it, or stands on the ground.</summary>
    Landed = 1,

    /// <summary>It wants to dock.</summary>
    Waiting = 2,

    /// <summary>It is on its way to its place aboard.</summary>
    Docking = 4,

    /// <summary>It hangs at its place aboard.</summary>
    Docked = 8,
}

/// <summary>What an ARC that docks is up to as a variable of its blackboard.</summary>
public static class ArcDockingStatus
{
    /// <summary>Descriptor of the variable.</summary>
    public const int DescriptorId = 26;

    private const int StateField = 1;

    private static IReadOnlyList<PendulumField> Fields => PendulumRegistry.Descriptors[DescriptorId].Fields;

    /// <summary>The variable's values that differ from its defaults.</summary>
    /// <param name="state">What it is up to.</param>
    /// <returns>The values.</returns>
    public static IReadOnlyList<PendulumValue> Values(ArcDockingState state) => ArcSlotValues.Changed(Fields, [state == ArcDockingState.Docked ? 1UL : 0UL, (ulong)state]);

    /// <summary>Reads the state from the variable's value bytes.</summary>
    /// <param name="value">The value bytes (the descriptor's size).</param>
    /// <returns>What it is up to.</returns>
    public static ArcDockingState Read(byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return (ArcDockingState)PendulumCodec.Integer(Fields[StateField], value);
    }
}

/// <summary>What an ARC that carries raiders to a ship has for it: where its blackboard holds what it is up to, and its capabilities.</summary>
/// <param name="StateSlot">Slot of its <see cref="ArcDockingStatus"/>.</param>
public sealed record ArcDockingClass(int StateSlot)
{
    /// <summary>
    /// Name of the component inside the ARC that raiders hold to breach it. It adds nothing that is replicated to
    /// <see cref="BreachComponentClass"/>.
    /// </summary>
    public const string BreachComponent = "ConstructableStandardInteractionComponent";

    /// <summary>Class whose replication layout that component uses.</summary>
    public const string BreachComponentClass = ClassPaths.StandardInteractionComponent;

    /// <summary>Export checksum of that component. Its own is not known; 0 makes the client skip the check.</summary>
    public const uint BreachExportChecksum = 0;

    /// <summary>Its take-off.</summary>
    public required ArcAbility Takeoff { get; init; }

    /// <summary>Its take-off in a hurry, to the ship.</summary>
    public required ArcAbility EmergencyTakeoff { get; init; }

    /// <summary>Its call to the ARCs around it.</summary>
    public required ArcAbility Alert { get; init; }

    /// <summary>Its landing.</summary>
    public required ArcAbility Land { get; init; }

    /// <summary>Its docking.</summary>
    public required ArcAbility Dock { get; init; }
}
