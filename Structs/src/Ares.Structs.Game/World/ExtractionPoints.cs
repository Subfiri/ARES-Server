using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Ares.Structs.Core.Geometry;

namespace Ares.Structs.Game.World;

/// <summary>State of an extraction point (<c>EExtractionState</c>).</summary>
public enum ExtractionState : byte
{
    Dormant = 0,
    Disabled = 1,
    Broken = 2,
    Closed = 3,
    Closing = 4,
    Requested = 5,
    Arriving = 6,
    Ready = 7,
}

/// <summary>What an extraction point's interaction component does.</summary>
public enum ExtractionButtonRole
{
    /// <summary>Calls the extraction point: its elevator or train, or the brakes of its fan.</summary>
    Summon,

    /// <summary>Sends it off with the players inside (they leave the raid).</summary>
    Descend,

    /// <summary>Repairs a broken extraction point.</summary>
    Repair,
}

/// <summary>An interaction component of an extraction point.</summary>
/// <param name="Component">Component name on the extraction point actor.</param>
/// <param name="Role">What the button does.</param>
/// <param name="Class">Class of the component.</param>
/// <param name="InteractionType">Press or hold; null for repair buttons.</param>
/// <param name="HoldSeconds">Seconds the button is held, after its alignment (0 for a press).</param>
/// <param name="AlignmentSeconds">Seconds the character aligns with the button before the hold starts.</param>
/// <param name="AnimationContainer">Package of the interaction animation container, or null.</param>
public readonly record struct ExtractionButton(
    string Component,
    ExtractionButtonRole Role,
    string Class,
    StandardInteractionType? InteractionType,
    double HoldSeconds,
    double AlignmentSeconds,
    string? AnimationContainer);

/// <summary>
/// What the extraction points of one kind share: the settings asset their Blueprint names and its hold times, the
/// extraction zone trigger, their buttons, how long their animations take, and the "not set" times of the replicated timers.
/// </summary>
/// <param name="Kind">The kind.</param>
/// <param name="ExtractionType">Gameplay tag naming their extraction type.</param>
/// <param name="SettingsAsset">Settings asset the Blueprint points at.</param>
/// <param name="Settings">Hold times of the settings asset.</param>
/// <param name="ZoneHalfExtent">Half-extents of the extraction zone trigger (a box), in centimetres.</param>
/// <param name="ZoneLocation">Centre of the extraction zone trigger relative to the extraction point, in centimetres.</param>
/// <param name="ZoneRotation">Rotation of the extraction zone trigger relative to the extraction point, in degrees.</param>
/// <param name="NoHoldStartedTime">Hold start time of a button nobody holds (<c>InteractionServerHoldStartedTime</c> default).</param>
/// <param name="NoExtractionStartedTime">Start time of an extraction timer that does not run (<c>ExtractionStartedTS</c> default).</param>
/// <param name="DoorsSeconds">
/// Seconds the doors take to open or to close: the latest key of the curves the door animation's tracks use, at the
/// animation's default play speed.
/// </param>
/// <param name="ArrivalSeconds">
/// Seconds from the call until a metro station's train or an airshaft's fan stands still: the doors cannot open earlier.
/// 0 for the other kinds, whose arrival has no such end.
/// </param>
/// <param name="Fan">The times of its fan, or null when it has none.</param>
/// <param name="Buttons">Its buttons, in <see cref="ExtractionPointClass.Buttons"/> order.</param>
public sealed record ExtractionPointModel(
    ExtractionPointKind Kind,
    string ExtractionType,
    string SettingsAsset,
    ExtractionSettings Settings,
    Vector3D ZoneHalfExtent,
    Vector3D ZoneLocation,
    Rotator ZoneRotation,
    double NoHoldStartedTime,
    double NoExtractionStartedTime,
    double DoorsSeconds,
    double ArrivalSeconds,
    ExtractionFan? Fan,
    ImmutableArray<ExtractionButton> Buttons);

/// <summary>
/// The fan of an airshaft: it turns while the airshaft is closed and stands still while players can enter. Clients turn it by
/// themselves from the time the server gives them for its last start or its last turn.
/// </summary>
/// <param name="BrakeDelaySeconds">Seconds from the call until the brakes engage; the fan then finishes its turn and slows down.</param>
/// <param name="StartSeconds">Seconds it takes to speed up.</param>
/// <param name="TurnSeconds">Seconds of one turn at full speed.</param>
/// <param name="StopSeconds">Seconds it takes to slow down.</param>
public sealed record ExtractionFan(double BrakeDelaySeconds, double StartSeconds, double TurnSeconds, double StopSeconds);

/// <summary>An extraction point placed in the map.</summary>
/// <param name="Kind">Its kind.</param>
/// <param name="Cell">Package of the level that holds it: a cell, or the map package itself (the persistent level).</param>
/// <param name="Actor">Actor name in that level.</param>
/// <param name="DataAsset">Package of the extraction data asset.</param>
/// <param name="TitleKey">String-table key of the title.</param>
/// <param name="DescriptionKey">String-table key of the description, or empty when the data asset has none.</param>
/// <param name="DialogueTag">Dialogue tag of the location, or empty when the data asset has none.</param>
/// <param name="Location">World location of the extraction point (its root component), in centimetres.</param>
/// <param name="Rotation">World rotation of the extraction point, in degrees.</param>
public readonly record struct ExtractionPointPlacement(
    ExtractionPointKind Kind,
    string Cell,
    string Actor,
    string DataAsset,
    string TitleKey,
    string DescriptionKey,
    string DialogueTag,
    Vector3D Location,
    Rotator Rotation)
{
    /// <summary>
    /// The name a metro station finds its shutdown barriers by (<see cref="DoorPlacement.MetroTag"/>); <see langword="null"/>
    /// (left out of the table) for a station that sets none and for the other kinds.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? MetroTag { get; init; }
}

/// <summary>Times of an extraction point settings asset, in seconds.</summary>
/// <param name="SummonHoldSeconds">Hold time of the call button.</param>
/// <param name="ExtractionHoldSeconds">Hold time of a descend switch.</param>
/// <param name="ShutdownMaxExtractionSeconds">Longest time an extraction point that is shut down while called stays ready.</param>
public sealed record ExtractionSettings(
    double SummonHoldSeconds,
    double ExtractionHoldSeconds,
    double ShutdownMaxExtractionSeconds = ExtractionDefaults.ShutdownMaxExtractionSeconds);
