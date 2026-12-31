using Ares.Structs.Core.Geometry;

namespace Ares.Structs.Game.World;

/// <summary>
/// What aboard the Frigate has a state, and how power gets from one to the other. Everything is relative to the ship, and by
/// the name of its actor in the ship's level.
/// </summary>
/// <param name="States">
/// The actors whose states the round's actor sends in one array (<c>AFrigateRoundManager.FrigateActorStates</c>), by index in
/// it: those the ship's own list of what is attached to it has, in its order.
/// </param>
/// <param name="Doors">The doors whose states it sends in another array (<c>FrigateDoorStates</c>), by index in that one.</param>
/// <param name="Shields">The shields around the power cores.</param>
/// <param name="Cores">The power cores.</param>
/// <param name="Hatches">The hatches that open once they get power.</param>
/// <param name="Relay">The relay that needs the power of several cores; null for a ship without one.</param>
public sealed record FrigateDevices(
    IReadOnlyList<string> States,
    IReadOnlyList<FrigateDoorStart> Doors,
    IReadOnlyList<FrigateShield> Shields,
    IReadOnlyList<FrigateCore> Cores,
    IReadOnlyList<FrigateHatch> Hatches,
    FrigateRelay? Relay)
{
    /// <summary>The core that raiders have to raise first; null for a ship without one, and in game data that does not hold it.</summary>
    public FrigateRisingCore? RisingCore { get; init; }

    /// <summary>The weak points raiders shoot to get through its panels and sealed doors; null in game data that does not hold them.</summary>
    public IReadOnlyList<FrigateWeakPoint>? WeakPoints { get; init; }

    /// <summary>The panels that open for good once their weak point is destroyed; null in game data that does not hold them.</summary>
    public IReadOnlyList<FrigatePanel>? Panels { get; init; }
}

/// <summary>A door aboard, as the ship arrives.</summary>
/// <param name="Actor">Its actor's name.</param>
/// <param name="State">Its state then (<see cref="DoorState.Pack"/>).</param>
public sealed record FrigateDoorStart(string Actor, ushort State);

/// <summary>
/// A shield of a power core (<c>AFrigatePowerCoreShield</c>): a shell around a cylinder. Bullets hurt it at the cylinder only,
/// and raiders can pry some of the shells aside.
/// </summary>
/// <param name="Actor">Its actor's name.</param>
/// <param name="Cylinder">Where its cylinder is.</param>
/// <param name="Health">Damage it takes until it is destroyed.</param>
/// <param name="MeleeReach">Distance from the cylinder up to which a melee blow hurts it.</param>
/// <param name="Breach">How raiders pry its shell aside; null for one they cannot.</param>
/// <param name="CutsPower">The actors that lose their power with it.</param>
public sealed record FrigateShield(
    string Actor,
    Vector3D Cylinder,
    double Health,
    double MeleeReach,
    FrigateBreach? Breach,
    IReadOnlyList<string> CutsPower);

/// <summary>How raiders pry the shell of a shield aside.</summary>
/// <param name="Interaction">The interaction.</param>
/// <param name="Location">Where it is.</param>
public sealed record FrigateBreach(BunkerInteraction Interaction, Vector3D Location);

/// <summary>A power core (<c>AFrigatePowerCore</c>), which goes out with the last of its shields.</summary>
/// <param name="Actor">Its actor's name.</param>
/// <param name="Location">Where it is.</param>
/// <param name="Shields">Its shields, by the names of their actors.</param>
/// <param name="GivesPower">The actors that get power once it is out.</param>
/// <param name="CutsPower">The actors that lose their power with it.</param>
public sealed record FrigateCore(
    string Actor,
    Vector3D Location,
    IReadOnlyList<string> Shields,
    IReadOnlyList<string> GivesPower,
    IReadOnlyList<string> CutsPower);

/// <summary>A hatch that opens once it gets power (<c>AFrigateProgressHatch</c>), and then stays open.</summary>
/// <param name="Actor">Its actor's name.</param>
/// <param name="DelaySeconds">Seconds from the power until it starts to open.</param>
public sealed record FrigateHatch(string Actor, double DelaySeconds);

/// <summary>
/// The relay of the ship's cores (<c>AFrigateRelay</c>): each core that gives it power opens one more of its pairs of hatches,
/// and once it has the power of enough of them, it gives power itself.
/// </summary>
/// <param name="Actor">Its actor's name.</param>
/// <param name="ActivationsRequired">How many cores it needs.</param>
/// <param name="GivesPower">The actors that get power from it then.</param>
public sealed record FrigateRelay(string Actor, int ActivationsRequired, IReadOnlyList<string> GivesPower);

/// <summary>
/// The core that hangs under the floor until raiders raise it with all of its controls at once (<c>AFrigateBreachableCore</c>).
/// Its shields are on it and rise with it, and it goes out with the last of them.
/// </summary>
/// <param name="Actor">Its actor's name.</param>
/// <param name="Controls">Its controls. The state of the core has a bit for each, in this order.</param>
/// <param name="CompletionSeconds">Seconds the controls take to be done, all of them held.</param>
/// <param name="CancellationSeconds">Seconds until nothing is left of that once nobody holds any.</param>
/// <param name="BufferSeconds">Seconds the controls stay done before the core rises.</param>
/// <param name="Rise">How far it rises, from the ship.</param>
/// <param name="RiseSeconds">Seconds it takes to.</param>
/// <param name="Shields">Its shields, by the names of their actors.</param>
/// <param name="GivesPower">The actors that get power once it is out.</param>
public sealed record FrigateRisingCore(
    string Actor,
    IReadOnlyList<FrigateControl> Controls,
    double CompletionSeconds,
    double CancellationSeconds,
    double BufferSeconds,
    Vector3D Rise,
    double RiseSeconds,
    IReadOnlyList<string> Shields,
    IReadOnlyList<string> GivesPower);

/// <summary>A control that a raider holds.</summary>
/// <param name="Component">Name of its interaction, a component of the actor it raises.</param>
/// <param name="Interaction">The interaction.</param>
/// <param name="Location">Where it is.</param>
public sealed record FrigateControl(string Component, BunkerInteraction Interaction, Vector3D Location);

/// <summary>A weak point (<c>AFrigateWeakPoint</c>): what it is on opens or stops once it is destroyed, with all others there.</summary>
/// <param name="Actor">Its actor's name.</param>
/// <param name="Location">Where it is.</param>
/// <param name="Health">Damage it takes until it is destroyed.</param>
/// <param name="Opens">The panel or the sealed door it opens, by the name of its actor; null for one of a fan.</param>
/// <param name="StartsHidden">Whether nobody sees it until it gets power.</param>
public sealed record FrigateWeakPoint(string Actor, Vector3D Location, double Health, string? Opens, bool StartsHidden);

/// <summary>A panel between two rooms that opens for good once it gets power from its weak point (<c>AFrigateReplicatedMovablePlatform</c>).</summary>
/// <param name="Actor">Its actor's name.</param>
/// <param name="OpeningSeconds">Seconds it takes to.</param>
public sealed record FrigatePanel(string Actor, double OpeningSeconds);

/// <summary>What aboard the Frigate has a state: classes and their members, by script member name.</summary>
public static class FrigateDeviceMembers
{
    /// <summary>Script type name of what the ship's states are of (<c>AFrigateReplicatedActor</c>).</summary>
    public const string ReplicatedActor = "AFrigateReplicatedActor";

    /// <summary>Script type name of a door.</summary>
    public const string Door = "ADoorBase";

    /// <summary>Script path of a shield.</summary>
    public const string ShieldClass = "/Script/Angelscript.FrigatePowerCoreShield";

    /// <summary>Script path of a power core.</summary>
    public const string CoreClass = "/Script/Angelscript.FrigatePowerCore";

    /// <summary>Script path of a hatch that opens with power.</summary>
    public const string HatchClass = "/Script/Angelscript.FrigateProgressHatch";

    /// <summary>Script path of the relay.</summary>
    public const string RelayClass = "/Script/Angelscript.FrigateRelay";

    /// <summary>Script path of the core that raiders raise.</summary>
    public const string RisingCoreClass = "/Script/Angelscript.FrigateBreachableCore";

    /// <summary>Script path of a weak point.</summary>
    public const string WeakPointClass = "/Script/Angelscript.FrigateWeakPoint";

    /// <summary>Name of the root component of a shield, of a core, of a hatch and of a weak point.</summary>
    public const string Root = "Root";

    /// <summary>Name of the cylinder inside a shield, which bullets have to hit.</summary>
    public const string Cylinder = "CylinderMesh";

    /// <summary>Name of the shell around it.</summary>
    public const string Shell = "ShieldMesh";

    /// <summary>Name of the component that turns the shell aside once it is breached.</summary>
    public const string ShellAnimation = "ShieldRotateAnimation";

    /// <summary>Name of the interaction that breaches a shield.</summary>
    public const string Breach = "BreachInteraction";

    /// <summary><c>AFrigatePowerCoreShield.bInteractable</c>: whether raiders can breach the shield.</summary>
    public const string Breachable = "bInteractable";

    /// <summary>Its class default.</summary>
    public const bool DefaultBreachable = true;

    /// <summary>Name of the component with a shield's health.</summary>
    public const string HealthComponent = "HealthComponent";

    /// <summary><c>UActorHealthComponent.MaxHealth</c>.</summary>
    public const string MaxHealth = "MaxHealth";

    /// <summary><c>UActorHealthComponent.MaxMeleeRangeToDamageableMesh</c>.</summary>
    public const string MeleeReach = "MaxMeleeRangeToDamageableMesh";

    /// <summary><c>UActorHealthComponent.bIsTargetingOnCertainComponenet</c>: whether bullets have to hit the component <see cref="TargetComponent"/> names.</summary>
    public const string TargetsComponent = "bIsTargetingOnCertainComponenet";

    /// <summary><c>UActorHealthComponent.ComponentPicker</c>.</summary>
    public const string TargetComponent = "ComponentPicker";

    /// <summary>Name of the component that gives power, on a shield, on a core and on a hatch.</summary>
    public const string Power = "PowerComponent";

    /// <summary>Name of a core's component whose targets lose their power with it.</summary>
    public const string PowerCut = "DeactivationPowerComponent";

    /// <summary><c>AFrigatePowerCore.Shields</c>.</summary>
    public const string Shields = "Shields";

    /// <summary><c>AFrigateProgressHatch.AnimationStartDelay</c>.</summary>
    public const string HatchDelay = "AnimationStartDelay";

    /// <summary>Name of the component that opens a hatch.</summary>
    public const string HatchAnimation = "AnimationSequenceComponent";

    /// <summary>Name of the relay's component that counts the cores and gives power.</summary>
    public const string RelayPower = "MultiPowerComponent";

    /// <summary><c>UMultiPowerComponent.ActivationsRequired</c>.</summary>
    public const string ActivationsRequired = "ActivationsRequired";

    /// <summary>The value the script class of the relay gives it: one for each of its pairs of hatches.</summary>
    public const int DefaultActivationsRequired = RelayPairs;

    /// <summary>How many pairs of hatches the relay has.</summary>
    public const int RelayPairs = 6;

    /// <summary>Name of the relay's component that opens a pair of its hatches.</summary>
    /// <param name="pair">Index of the pair: that of the activation that opens it.</param>
    /// <returns>The name.</returns>
    public static string RelayPairAnimation(int pair) => $"HatchPairAnimation{pair + 1}";

    /// <summary>Name a pair of the relay's hatches has among the parts of doors in the ship's collision.</summary>
    /// <param name="relay">Name of the relay's actor.</param>
    /// <param name="pair">Index of the pair.</param>
    /// <returns>The name.</returns>
    public static string RelayPart(string relay, int pair) => $"{relay}.{RelayPairAnimation(pair)}";

    /// <summary>Name of the part of the rising core that moves, with the shields on it.</summary>
    public const string RisingPart = "Core";

    /// <summary>Name of the component that raises it.</summary>
    public const string RisingAnimation = "MoveUpAnimation";

    /// <summary><c>AFrigateBreachableCore.AttahedPowerCoreShields</c>, as the game spells it.</summary>
    public const string ShieldsOnRisingCore = "AttahedPowerCoreShields";

    /// <summary>Script path of the interactions of its controls.</summary>
    public const string ControlClass = "/Script/Angelscript.CoordinatedInteractionComponent";

    /// <summary>The members that pick the interactions of its controls, in the order of the bits of its state.</summary>
    public static IReadOnlyList<string> ControlPickers { get; } = ["InteractionAPicker", "InteractionBPicker", "InteractionCPicker"];

    /// <summary>Name of its component that has the controls work together (<c>UInteractionCoordinatorComponent</c>).</summary>
    public const string Coordinator = "InteractionCoordinatorComponent";

    /// <summary><c>UInteractionCoordinatorComponent.InteractionCompletionTime</c> and its class default.</summary>
    public static (string Member, double Default) CompletionTime => ("InteractionCompletionTime", 4);

    /// <summary><c>UInteractionCoordinatorComponent.InteractionCancellationTime</c> and its class default.</summary>
    public static (string Member, double Default) CancellationTime => ("InteractionCancellationTime", 2);

    /// <summary><c>UInteractionCoordinatorComponent.CoordinatorCompletionBufferTime</c> and its class default.</summary>
    public static (string Member, double Default) CompletionBufferTime => ("CoordinatorCompletionBufferTime", 1);

    /// <summary>Name a shield on the rising core has among the parts of doors in the ship's collision, for its bodies once it is up.</summary>
    /// <param name="shield">Name of the shield's actor.</param>
    /// <returns>The name.</returns>
    public static string RaisedShield(string shield) => $"{shield}.{RisingAnimation}";

    /// <summary>Packages of the Blueprints of the rising core.</summary>
    public static IReadOnlyList<string> RisingCoreBlueprints { get; } = ["/Game/Pioneer/Interactables/FlyingPlatforms/BP_Frigate_BreachableCore"];

    /// <summary>Name of the component with a weak point's health.</summary>
    public const string WeakPointHealth = "ActorHealthComponent";

    /// <summary>Name of what one sees of a weak point, which goes with it.</summary>
    public const string WeakPointMesh = "Mesh";

    /// <summary><c>AFrigateWeakPoint.bHiddenUntilPowered</c>; <c>false</c> when nothing sets it.</summary>
    public const string HiddenUntilPowered = "bHiddenUntilPowered";

    /// <summary>Name of the component that opens a panel.</summary>
    public const string PanelAnimation = "PlatformAnimationComponent";

    /// <summary>Packages of the Blueprints of the weak points.</summary>
    public static IReadOnlyList<string> WeakPointBlueprints { get; } = ["/Game/Pioneer/Interactables/Frigate/BP_FrigateWeakPoint"];

    /// <summary>Packages of the Blueprints of the panels.</summary>
    public static IReadOnlyList<string> PanelBlueprints { get; } = ["/Game/Pioneer/Interactables/FlyingPlatforms/BP_FrigatePanel_Breakable"];

    /// <summary>Packages of the Blueprints of the shields.</summary>
    public static IReadOnlyList<string> ShieldBlueprints { get; } = ["/Game/Pioneer/Interactables/Frigate/BP_FrigatePowerCoreShield"];

    /// <summary>Packages of the Blueprints of the hatches that open with power.</summary>
    public static IReadOnlyList<string> HatchBlueprints { get; } =
    [
        "/Game/Pioneer/Interactables/Frigate/BP_Frigate_ProgressHatch_Top",
        "/Game/Pioneer/Interactables/Frigate/BP_Frigate_ProgressHatch_Interior",
        "/Game/Pioneer/Interactables/Frigate/BP_Frigate_ProgressHatch_Bottom",
    ];

    /// <summary>Packages of the Blueprints of the relay.</summary>
    public static IReadOnlyList<string> RelayBlueprints { get; } = ["/Game/Pioneer/Interactables/Frigate/BP_FrigateHatchRelay"];
}

/// <summary>The states of what is aboard the Frigate, as <c>AFrigateRoundManager.FrigateActorStates</c> has them: a byte each.</summary>
public static class FrigateDeviceState
{
    /// <summary>The state of an exhaust without power, and of an open hatch.</summary>
    public const byte Switched = 1;

    /// <summary>Set in the state of a breached shield.</summary>
    public const byte Breached = 1 << 0;

    /// <summary>Set in the state of a destroyed shield.</summary>
    public const byte Destroyed = 1 << 1;

    private const byte Raised = 1 << 0;
    private const byte CoreOut = 1 << 1;
    private const int ControlShift = 2;
    private const int ProgressShift = 5;
    private const int ProgressSteps = 7;
    private const int DamageShift = 2;
    private const int DamageSteps = 63;

    /// <summary>The state of a shield.</summary>
    /// <param name="breached">Whether it is breached.</param>
    /// <param name="destroyed">Whether it is destroyed.</param>
    /// <param name="damaged">The share of its health it lost, from 0 to 1, which shows on its cylinder.</param>
    /// <returns>The state.</returns>
    public static byte Shield(bool breached, bool destroyed, double damaged) =>
        (byte)((breached ? Breached : 0) | (destroyed ? Destroyed : 0) | ((int)((Math.Clamp(damaged, 0, 1) * DamageSteps) + 0.5) << DamageShift));

    /// <summary>
    /// The state of a panel (<c>AFrigateReplicatedMovablePlatform</c>). The bits above tell how far it was when it set off,
    /// which is always from its start.
    /// </summary>
    /// <param name="state">Where it is or goes.</param>
    /// <returns>The state.</returns>
    public static byte Panel(MovablePlatformState state) => (byte)state;

    /// <summary>The state of the core that raiders raise.</summary>
    /// <param name="raised">Whether it rises or is up.</param>
    /// <param name="isOut">Whether it is out.</param>
    /// <param name="controls">A bit for each control that is held, by its index.</param>
    /// <param name="progress">How far the controls are, from 0 to 1.</param>
    /// <returns>The state.</returns>
    public static byte RisingCore(bool raised, bool isOut, int controls, double progress) =>
        (byte)((raised ? Raised : 0) | (isOut ? CoreOut : 0) | (controls << ControlShift) | ((int)((Math.Clamp(progress, 0, 1) * ProgressSteps) + 0.5) << ProgressShift));
}
