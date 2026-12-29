using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.World;

/// <summary>
/// A lift: a platform that goes between two places, down at <see cref="MovablePlatformState.Start"/> and up at
/// <see cref="MovablePlatformState.End"/>. Its two buttons are components of its own, not switches beside it.
/// </summary>
/// <param name="Cell">Level that places it.</param>
/// <param name="Actor">Its actor's name.</param>
/// <param name="DataLayer">Name of the data layer that streams it, or null when the map always has it.</param>
/// <param name="StartState">Whether it is down or up when a raid starts.</param>
/// <param name="MoveSeconds">Seconds it takes from one place to the other.</param>
/// <param name="PlatformButton">The button on the platform (<see cref="MovableLiftClasses.PlatformButton"/>).</param>
/// <param name="BaseButton">The button at its foot (<see cref="MovableLiftClasses.BaseButton"/>).</param>
public sealed record MovableLift(string Cell, string Actor, string? DataLayer, MovablePlatformState StartState, double MoveSeconds, LiftButton PlatformButton, LiftButton BaseButton);

/// <summary>A button of a lift. That on the platform moves with it.</summary>
/// <param name="Lowered">Where its prompt is while the lift is down; a player has to be near.</param>
/// <param name="Raised">Where its prompt is while the lift is up.</param>
/// <param name="Interaction">The press.</param>
/// <param name="StartsEnabled">Whether it can be pressed before the lift moved for the first time.</param>
public sealed record LiftButton(Vector3D Lowered, Vector3D Raised, BunkerInteraction Interaction, bool StartsEnabled);

/// <summary>The classes of the lifts, their components and the members the table reads. What moves them is the same as for the bridges (<see cref="MovableBridgeClasses"/>).</summary>
public static class MovableLiftClasses
{
    /// <summary>Class whose replication layout the lifts use: their Blueprint adds no replicated member.</summary>
    public const string PlatformClass = ClassPaths.MovablePlatform;

    /// <summary>Packages of the Blueprints of the lifts that go up and down with a press.</summary>
    public static IReadOnlyList<string> Lifts { get; } = ["/Game/Pioneer/Interactables/MovingPlatforms/MastLift/BP_MovablePlatform_MastLift"];

    /// <summary>
    /// Packages of the Blueprints of the lifts that work in other ways: the damaged one has to be repaired and then moves only
    /// while its button is held, and the one for cargo belongs to a quest and has no such buttons.
    /// </summary>
    public static IReadOnlyList<string> OtherLifts { get; } =
    [
        "/Game/Pioneer/Interactables/MovingPlatforms/MastLift/BP_MovablePlatform_MastLift_Damaged",
        "/Game/Pioneer/Environment/Props/Interactables/Quests/Release2_0/BP_MovablePlatform_Cargo",
    ];

    /// <summary>The component that moves the lift; the lift is down where its animation starts.</summary>
    public const string Animation = MovableBridgeClasses.Animation;

    /// <summary>The state it starts in (<see cref="MovablePlatformState"/>).</summary>
    public const string StartState = MovableBridgeClasses.StartState;

    /// <summary>The interaction component of the button on the platform.</summary>
    public const string PlatformButton = "StandardInteractionComponent";

    /// <summary>The interaction component of the button at the foot.</summary>
    public const string BaseButton = "StandardInteractionComponent1";

    /// <summary><c>UBaseInteractionComponent.bStartEnabled</c>.</summary>
    public const string StartsEnabled = "bStartEnabled";

    /// <summary>What a button that does not store <see cref="StartsEnabled"/> takes.</summary>
    public const bool DefaultStartsEnabled = true;

    /// <summary>
    /// Seconds after a press of either button at which the button on the platform is on again (the delay in the lift's
    /// Blueprint). A press while they run does not start them again.
    /// </summary>
    public const double PlatformButtonSeconds = 1;

    /// <summary>The platforms' state enum as replication needs it.</summary>
    public static EnumDefinition StateEnum => MovableBridgeClasses.StateEnum;
}
