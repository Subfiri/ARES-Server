using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.World;

/// <summary>A kind of extraction point that players call, wait for and leave with together.</summary>
public enum ExtractionPointKind
{
    /// <summary>A cargo elevator.</summary>
    Elevator,

    /// <summary>A metro station: a train arrives and departs.</summary>
    Metro,

    /// <summary>An airshaft with its fan in the floor.</summary>
    FanVertical,

    /// <summary>An airshaft with its fan in a wall.</summary>
    FanHorizontal,

    /// <summary>The cargo elevator of the onboarding raid.</summary>
    OnboardingElevator,
}

/// <summary>A button of an extraction point class.</summary>
/// <param name="Component">Component name on the extraction point.</param>
/// <param name="Role">What the button does.</param>
/// <param name="AlignmentSeconds">
/// Seconds the character aligns with the button, where the script class sets them and the Blueprint may not; null for the
/// standard interaction's default.
/// </param>
public readonly record struct ExtractionButtonClass(string Component, ExtractionButtonRole Role, double? AlignmentSeconds = null);

/// <summary>The Blueprint of a kind of extraction point, and what the server drives of it.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Package">Package of the Blueprint.</param>
/// <param name="ActorClass">Class whose replication layout the Blueprint uses.</param>
/// <param name="ExtractionType">Extraction type tag its script class assigns.</param>
/// <param name="ClosingAnimation">
/// The animation component of the doors that let players in: players have left once these doors are closed.
/// </param>
/// <param name="Buttons">Its buttons, in table order.</param>
public sealed record ExtractionPointClass(
    ExtractionPointKind Kind,
    string Package,
    string ActorClass,
    string ExtractionType,
    string ClosingAnimation,
    IReadOnlyList<ExtractionButtonClass> Buttons)
{
    /// <summary>The Blueprint's name: that of its package.</summary>
    public string Name => Package[(Package.LastIndexOf('/') + 1)..];

    /// <summary>The Blueprint class, with its class default.</summary>
    public ArchetypeClass Blueprint => new($"{Package}.{Name}_C", $"{Package}.Default__{Name}_C");
}

/// <summary>The extraction point classes, the buttons the server drives and the enums they use.</summary>
public static class ExtractionClasses
{
    private const string Folder = "/Game/Pioneer/Core/GameModes/Scavenge/";
    private const string ElevatorDoors = "ElevatorDoorAnimationComponent";

    private static readonly ExtractionButtonClass[] s_repairs =
    [
        new("RepairInteraction_A", ExtractionButtonRole.Repair),
        new("RepairInteraction_B", ExtractionButtonRole.Repair),
        new("RepairInteraction_C", ExtractionButtonRole.Repair),
    ];

    private static readonly ExtractionButtonClass[] s_descents =
    [
        new("DescendInteraction_A", ExtractionButtonRole.Descend),
        new("DescendInteraction_B", ExtractionButtonRole.Descend),
    ];

    private static readonly ExtractionButtonClass[] s_elevatorButtons =
        [new("ElevatorSummonInteraction", ExtractionButtonRole.Summon), .. s_descents, .. s_repairs];

    private static readonly ExtractionButtonClass[] s_fanButtons = [new("FanBreaksInteraction", ExtractionButtonRole.Summon), .. s_descents, .. s_repairs];

    /// <summary>Every kind of extraction point, in <see cref="ExtractionPointKind"/> order.</summary>
    public static IReadOnlyList<ExtractionPointClass> All { get; } =
    [
        new(ExtractionPointKind.Elevator, Folder + "BP_SalvageExtractionPoint_Elevator", ClassPaths.SalvageExtractionPointElevator,
            ScriptWiring.ElevatorExtractionType, ElevatorDoors, s_elevatorButtons),
        new(ExtractionPointKind.Metro, Folder + "BP_SalvageExtractionPoint_Metro", ClassPaths.SalvageExtractionPointMetro,
            ScriptWiring.MetroExtractionType, "MetroDoorAnimationComponent",
            [
                new ExtractionButtonClass("MetroSummonInteraction_A", ExtractionButtonRole.Summon, ExtractionDefaults.MetroSummonAlignmentSeconds),
                new ExtractionButtonClass("MetroSummonInteraction_B", ExtractionButtonRole.Summon, ExtractionDefaults.MetroSummonAlignmentSeconds),
                new ExtractionButtonClass("DepartureInteraction_A", ExtractionButtonRole.Descend),
                new ExtractionButtonClass("DepartureInteraction_B", ExtractionButtonRole.Descend),
                .. s_repairs,
            ]),
        new(ExtractionPointKind.FanVertical, Folder + "BP_SalvageExtractionPoint_FanVertical", ClassPaths.SalvageExtractionPointFan,
            ScriptWiring.ElevatorExtractionType, ExtractionMembers.FanOuterDoorAnimation, s_fanButtons),
        new(ExtractionPointKind.FanHorizontal, Folder + "BP_SalvageExtractionPoint_FanHorizontal", ClassPaths.SalvageExtractionPointFan,
            ScriptWiring.ElevatorExtractionType, ExtractionMembers.FanOuterDoorAnimation, s_fanButtons),
        new(ExtractionPointKind.OnboardingElevator, Folder + "BP_SalvageExtractionPoint_ElevatorOnboarding", ClassPaths.SalvageExtractionPointElevator,
            ScriptWiring.ElevatorExtractionType, ElevatorDoors, s_elevatorButtons),
    ];

    /// <summary>The extraction-state enum (<c>EExtractionState</c>) as replication needs it.</summary>
    public static EnumDefinition StateEnum { get; } = new("/Script/Angelscript.EExtractionState", 8,
        ["Dormant", "Disabled", "Broken", "Closed", "Closing", "Requested", "Arriving", "Ready"]);

    /// <summary>Script name of the interaction type enum (<see cref="StandardInteractionType"/>).</summary>
    public const string InteractionTypeEnum = "EStandardInteractionType";

    /// <summary>The class of a kind of extraction point.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The class.</returns>
    public static ExtractionPointClass Of(ExtractionPointKind kind) => All[(int)kind];
}

/// <summary>Script members of the extraction point classes the tables read, by name.</summary>
public static class ExtractionMembers
{
    /// <summary><c>ASalvageExtractionPointBase.ExtractionDataAsset</c>: the placed extraction point's data asset.</summary>
    public const string ExtractionDataAsset = "ExtractionDataAsset";

    /// <summary><c>ASalvageExtractionPoint_Metro.MetroTag</c>: the actor tag of the station's shutdown barriers.</summary>
    public const string MetroTag = "MetroTag";

    /// <summary><c>SettingsDataAsset</c>: the settings asset an extraction point's Blueprint default names.</summary>
    public const string SettingsDataAsset = "SettingsDataAsset";

    /// <summary>The extraction zone trigger component (a box).</summary>
    public const string ExtractionZoneTrigger = "ExtractionZoneTrigger";

    /// <summary><c>UExtractionPointDataAsset.TitleText</c>: string-table title.</summary>
    public const string TitleText = "TitleText";

    /// <summary><c>UExtractionPointDataAsset.DescriptiveText</c>: string-table description.</summary>
    public const string DescriptiveText = "DescriptiveText";

    /// <summary><c>UExtractionPointDataAsset.DialogueTag</c>: dialogue tag of the location.</summary>
    public const string DialogueTag = "DialogueTag";

    /// <summary><c>UStandardInteractionComponent.InteractionType</c>.</summary>
    public const string InteractionType = "InteractionType";

    /// <summary><c>UStandardInteractionComponent.HoldDuration</c>.</summary>
    public const string HoldDuration = "HoldDuration";

    /// <summary><c>UStandardInteractionComponent.AlignmentTime</c>.</summary>
    public const string AlignmentTime = "AlignmentTime";

    /// <summary><c>UStandardInteractionComponent.AnimationContainer</c>, the last standard member the tables read.</summary>
    public const string AnimationContainer = "AnimationContainer";

    /// <summary>The members of <c>UStandardInteractionComponent</c> that hold who listens for its end, which a placed button may have of its own.</summary>
    public static IReadOnlyList<string> ButtonListeners { get; } = ["OnInteractionEndedSuccessfully_Server", "OnInteractionEndedSuccessfully_Client"];

    /// <summary><c>ASalvageExtractionPoint_Metro.ArrivalAnimationDelayOnInteraction</c>: seconds from the call until the train starts to arrive.</summary>
    public const string MetroArrivalDelay = "ArrivalAnimationDelayOnInteraction";

    /// <summary><c>ASalvageExtractionPoint_Metro.MetroArrivalAnimationComponent</c>: the train's arrival.</summary>
    public const string MetroArrivalAnimation = "MetroArrivalAnimationComponent";

    /// <summary><c>ASalvageExtractionPoint_Fan.IrisDoorAnimationComponent</c>: the door between the fan and the raid, open while players can enter.</summary>
    public const string FanOuterDoorAnimation = "IrisDoorAnimationComponent";

    /// <summary><c>ASalvageExtractionPoint_Fan.FanStartAnimationComponent</c>: the fan speeding up.</summary>
    public const string FanStartAnimation = "FanStartAnimationComponent";

    /// <summary><c>ASalvageExtractionPoint_Fan.FanLoopAnimationComponent</c>: one turn of the running fan.</summary>
    public const string FanLoopAnimation = "FanLoopAnimationComponent";

    /// <summary><c>ASalvageExtractionPoint_Fan.FanStopAnimationComponent</c>: the fan slowing down.</summary>
    public const string FanStopAnimation = "FanStopAnimationComponent";

    /// <summary>Script class of the animation components.</summary>
    public const string AnimationComponentClass = "USimpleAnimationSequenceComponent";

    /// <summary><c>USimpleAnimationSequenceComponent.AnimationTracks</c>: its tracks, the first reflected member.</summary>
    public const string AnimationTracks = "AnimationTracks";

    /// <summary><c>USimpleAnimationSequenceComponent.StandardPlaySpeed</c>: the play speed, the second reflected member.</summary>
    public const string StandardPlaySpeed = "StandardPlaySpeed";
}

/// <summary>Class defaults of the extraction points that no asset of the game stores.</summary>
public static class ExtractionDefaults
{
    /// <summary>Script class of the settings assets, whose class defaults are their hold times.</summary>
    public const string SettingsClass = "USalvageExtractionPointSettingsDataAsset_Major";

    /// <summary><c>SummonHoldDuration</c> of <see cref="SettingsClass"/>: the call button's hold time, in seconds.</summary>
    public const double SummonHoldSeconds = 0;

    /// <summary><c>ExtractionHoldDuration</c> of <see cref="SettingsClass"/>: a descend switch's hold time, in seconds.</summary>
    public const double ExtractionHoldSeconds = 5;

    /// <summary>
    /// <c>ShutdownMaxExtractionTime</c> of <see cref="SettingsClass"/>: the longest time an extraction point that is shut down
    /// while called stays ready, in seconds.
    /// </summary>
    public const double ShutdownMaxExtractionSeconds = 30;

    /// <summary><c>FExtractionInfo.ExtractionStartedTS</c>: the start time of an extraction timer that does not run.</summary>
    public const double NoExtractionStartedTime = -1;

    /// <summary><c>USimpleAnimationSequenceComponent.StandardPlaySpeed</c>: the animations' play speed.</summary>
    public const double AnimationPlaySpeed = 1;

    /// <summary>Seconds a character aligns with a metro station's call buttons (<c>AlignmentTime</c>).</summary>
    public const double MetroSummonAlignmentSeconds = 0.2;

    /// <summary><c>ASalvageExtractionPoint_Metro.ArrivalAnimationDelayOnInteraction</c>, in seconds.</summary>
    public const double MetroArrivalDelaySeconds = 30;

    /// <summary><c>ASalvageExtractionPoint_Fan.BrakeDelayOnInteraction</c>: seconds from the call until the fan's brakes engage. Not a reflected member.</summary>
    public const double FanBrakeDelaySeconds = 34;
}
