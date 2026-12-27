using System.Collections.Immutable;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.World;

/// <summary>State of a <c>USignalComponent</c> (<c>ESignalState</c>).</summary>
public enum SignalState
{
    /// <summary>Not set up yet.</summary>
    Uninitialized = 0,

    /// <summary>Waiting for its required progress.</summary>
    Inactive = 1,

    /// <summary>Moving to active.</summary>
    Transitioning = 2,

    /// <summary>Satisfied and active.</summary>
    Active = 3,

    /// <summary>Resetting back to inactive.</summary>
    Resetting = 4,
}

/// <summary>
/// A signal drop zone circuit: one or more <c>ASignalDropzone</c> actors that feed either a <c>ASignalRelay</c> (such as
/// the three fuse boxes and triple relay of the Ancient Fort on The Blue Gate) or doors directly (such as a standalone
/// <c>BP_SignalMultiDropzone</c>).
/// </summary>
/// <param name="DataLayer">Name of the data layer that streams it, or null when the map always has it.</param>
/// <param name="Relay">The relay between the drop zones and the doors, or null when a drop zone powers its doors directly.</param>
/// <param name="Dropzones">The drop zones, ordered by level and actor name (ordinal).</param>
/// <param name="Doors">The doors powered when the circuit activates, in order.</param>
public sealed record SignalCircuit(
    string? DataLayer,
    SignalRelayPlacement? Relay,
    ImmutableArray<SignalDropzonePlacement> Dropzones,
    ImmutableArray<PoweredDoor> Doors);

/// <summary>The relay of a signal circuit (<c>ASignalRelay</c>).</summary>
/// <param name="Cell">Level that places it.</param>
/// <param name="Actor">Its actor's name.</param>
/// <param name="Blueprint">Its Blueprint class path.</param>
/// <param name="SourcesRequired">Number of source drop zones that must be active before it propagates power.</param>
public sealed record SignalRelayPlacement(string Cell, string Actor, string Blueprint, int SourcesRequired);

/// <summary>A drop zone of a signal circuit (<c>ASignalDropzone</c>).</summary>
/// <param name="Cell">Level that places it.</param>
/// <param name="Actor">Its actor's name.</param>
/// <param name="Blueprint">Its Blueprint class path.</param>
/// <param name="Box">Its drop box.</param>
/// <param name="Required">Number of carried objects required to satisfy this drop zone.</param>
/// <param name="HatchSeconds">Seconds its hatch takes to shut once it is satisfied, after which it is active.</param>
public sealed record SignalDropzonePlacement(string Cell, string Actor, string Blueprint, DropBox Box, int Required, double HatchSeconds);

/// <summary>The classes of the signal drop zones and relays ARES serves and their component/member names.</summary>
public static class SignalCircuitClasses
{
    /// <summary>Packages of the signal drop zone Blueprints.</summary>
    public static IReadOnlyList<string> Dropzones { get; } =
    [
        "/Game/Pioneer/Interactables/Puzzles/BP_SignalDropzone",
        "/Game/Pioneer/Interactables/Puzzles/BP_SignalMultiDropzone",
    ];

    /// <summary>Packages of the signal relay Blueprints.</summary>
    public static IReadOnlyList<string> Relays { get; } =
    [
        "/Game/Pioneer/Interactables/Puzzles/BP_SignalRelay_Triple",
    ];

    /// <summary>Class path of <c>USignalComponent</c>.</summary>
    public const string SignalComponentClass = ClassPaths.SignalComponent;

    /// <summary>The drop box component on a signal drop zone.</summary>
    public const string BoxComponent = "DropzoneComponent";

    /// <summary>The interaction component on a signal drop zone.</summary>
    public const string InteractionComponent = "InteractionComponent";

    /// <summary>The signal component on a signal drop zone or relay.</summary>
    public const string SignalComponent = "SignalComponent";

    /// <summary>Subobject name of the threshold listener on a relay's signal component.</summary>
    public const string ListenerProperty = "Listener";

    /// <summary>Subobject name of the propagator on a drop zone or relay's signal component.</summary>
    public const string PropagatorProperty = "Propagator";

    /// <summary>Property listing source actors on a <c>USignalListener_Threshold</c>.</summary>
    public const string SourcesProperty = "Sources";

    /// <summary>Property naming whether every source on a <c>USignalListener_Threshold</c> is required.</summary>
    public const string RequireAllSourcesProperty = "bRequireAllSources";

    /// <summary>Property naming how many sources a <c>USignalListener_Threshold</c> requires.</summary>
    public const string SourcesRequiredProperty = "SourcesRequired";

    /// <summary>Property listing the visual slots on a <c>DropzoneComponent</c>.</summary>
    public const string MeshSlotsProperty = "MeshSlots";

    /// <summary>Property listing target actors on a <c>USignalPropagator</c>.</summary>
    public const string TargetsProperty = "Targets";

    /// <summary>Property naming initial required progress on a <c>USignalComponent</c>.</summary>
    public const string InitialRequiredProperty = "InitialRequired";

    /// <summary>The signal state enum as replication needs it.</summary>
    public static EnumDefinition SignalStateEnum { get; } = new(EnumPaths.ESignalState, 5, Enum.GetNames<SignalState>());
}
