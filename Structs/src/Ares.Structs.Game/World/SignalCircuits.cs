using System.Collections.Immutable;
using Ares.Structs.Core.Geometry;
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
/// A signal circuit: one or more <c>ASignalDropzone</c> actors that feed either a <c>ASignalRelay</c> (such as
/// the three fuse boxes and triple relay of the Ancient Fort on The Blue Gate) or doors directly (such as a standalone
/// <c>BP_SignalMultiDropzone</c>), or the hidden <c>ASignalButton</c> actors that feed a relay (such as the four of the
/// Raider's Refuge on The Blue Gate).
/// </summary>
/// <param name="DataLayer">Name of the data layer that streams it, or null when the map always has it.</param>
/// <param name="Relay">The relay between the drop zones and the doors, or null when a drop zone powers its doors directly.</param>
/// <param name="Dropzones">The drop zones, ordered by level and actor name (ordinal).</param>
/// <param name="Doors">The doors powered when the circuit activates, in order.</param>
/// <param name="Buttons">The spawners of its buttons, in the relay's order; null for none.</param>
public sealed record SignalCircuit(
    string? DataLayer,
    SignalRelayPlacement? Relay,
    ImmutableArray<SignalDropzonePlacement> Dropzones,
    ImmutableArray<PoweredDoor> Doors,
    ImmutableArray<SignalButtonSpawner>? Buttons = null);

/// <summary>The relay of a signal circuit (<c>ASignalRelay</c>).</summary>
/// <param name="Cell">Level that places it.</param>
/// <param name="Actor">Its actor's name.</param>
/// <param name="Blueprint">Its Blueprint class path.</param>
/// <param name="SourcesRequired">Number of source drop zones or buttons that must be active before it propagates power.</param>
public sealed record SignalRelayPlacement(string Cell, string Actor, string Blueprint, int SourcesRequired);

/// <summary>A drop zone of a signal circuit (<c>ASignalDropzone</c>).</summary>
/// <param name="Cell">Level that places it.</param>
/// <param name="Actor">Its actor's name.</param>
/// <param name="Blueprint">Its Blueprint class path.</param>
/// <param name="Box">Its drop box.</param>
/// <param name="Required">Number of carried objects required to satisfy this drop zone.</param>
/// <param name="HatchSeconds">Seconds its hatch takes to shut once it is satisfied, after which it is active.</param>
public sealed record SignalDropzonePlacement(string Cell, string Actor, string Blueprint, DropBox Box, int Required, double HatchSeconds);

/// <summary>What puts one button of a signal circuit (<c>ASignalButton</c>) at one of several places in each raid.</summary>
/// <param name="Cell">Level that places the spawner.</param>
/// <param name="Actor">The spawner's name.</param>
/// <param name="Blueprint">Blueprint class path of the button.</param>
/// <param name="Interaction">The interaction that presses it.</param>
/// <param name="Prompt">Where that interaction is, relative to the button; a player has to be near.</param>
/// <param name="Points">Where the button can be.</param>
public sealed record SignalButtonSpawner(string Cell, string Actor, string Blueprint, BunkerInteraction Interaction, Vector3D Prompt, ImmutableArray<DynamicLootPoint> Points);

/// <summary>The classes of the signal drop zones, buttons and relays ARES serves and their component/member names.</summary>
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
        "/Game/Pioneer/Interactables/Puzzles/BP_SignalRelay_Quad",
    ];

    /// <summary>Package of the signal button Blueprint, which the maps only place through spawners.</summary>
    public const string Button = "/Game/Pioneer/Interactables/Puzzles/BP_SignalButton";

    /// <summary>Script classes of the actors that spawn the buttons.</summary>
    public static IReadOnlyList<string> ButtonSpawners { get; } = ["/Script/Angelscript.ActorSpawner", HiddenBunkerClasses.SpawnerClass];

    /// <summary>Component of a spawner that has the places it chooses from.</summary>
    public const string SpawnerComponent = "ActorSpawnerComponent";

    /// <summary><c>UActorSpawnerComponent.PlacementMethod</c>.</summary>
    public const string PlacementMethodProperty = "PlacementMethod";

    /// <summary>The <see cref="PlacementMethodProperty"/> that takes one place of <see cref="PlacementPointsProperty"/>.</summary>
    public const byte PointListPlacement = 1;

    /// <summary><c>UActorSpawnerComponent.PlacementPointList</c>: the places, relative to the spawner.</summary>
    public const string PlacementPointsProperty = "PlacementPointList";

    /// <summary>Distance in centimetres from which clients get a button (<c>AActor.NetCullDistanceSquared</c>, which the button leaves at its default).</summary>
    public const double ButtonCullDistance = 15000;

    /// <summary>Class path of <c>USignalComponent</c>.</summary>
    public const string SignalComponentClass = ClassPaths.SignalComponent;

    /// <summary>The drop box component on a signal drop zone.</summary>
    public const string BoxComponent = "DropzoneComponent";

    /// <summary>The interaction component on a signal drop zone or button.</summary>
    public const string InteractionComponent = "InteractionComponent";

    /// <summary>The signal component on a signal drop zone, button or relay.</summary>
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
