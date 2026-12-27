using System.Collections.Immutable;

namespace Ares.Structs.Game.Inventory;

/// <summary>A range of a camera's lens that its controls go through, and how fast.</summary>
/// <param name="Minimum">The lowest value.</param>
/// <param name="Maximum">The highest value.</param>
/// <param name="StopsPerSecond">How often a gamepad's control doubles or halves the value in a second.</param>
/// <param name="ScrollNotches">Notches of the mouse wheel from one end to the other.</param>
public sealed record CameraLensRange(double Minimum, double Maximum, double StopsPerSecond, int ScrollNotches);

/// <summary>A camera a raider takes photos with (<c>UCameraItem</c>): what its lens can do, from its Blueprint class.</summary>
/// <param name="TechnicalName">The item's technical name.</param>
/// <param name="ItemClass">The item's Blueprint class path.</param>
/// <param name="FocalLength">Focal lengths, in millimetres.</param>
/// <param name="DefaultFocalLength">The focal length it has when it is drawn first, in millimetres.</param>
/// <param name="SensorWidth">Width of its sensor in millimetres, which makes a focal length an angle.</param>
/// <param name="FocusDistance">Distances in focus, in centimetres.</param>
/// <param name="Apertures">The apertures it goes through, as f-numbers.</param>
/// <param name="DefaultAperture">The aperture it has when it is drawn first: the one of <paramref name="Apertures"/> nearest to this.</param>
/// <param name="ApertureStepSeconds">Seconds between two steps while a gamepad's control of the aperture is held.</param>
/// <param name="ManualFocus">Whether the player may set the focus distance (<c>bAllowManualFocus</c>).</param>
/// <param name="ApertureControl">Whether the player may set the aperture (<c>bAllowApertureControl</c>).</param>
/// <param name="Filters">How many filters it has.</param>
/// <param name="BlockSprintDuringUse">Whether its holder cannot sprint while it is up (<c>bBlockSprintDuringPrimaryUse</c>).</param>
/// <param name="WalkOnSecondaryUse">Whether its holder can only walk while it is up (<c>bWalkOnSecondaryUse</c>).</param>
/// <param name="SecondaryUseSeconds">Seconds after it went down before its holder may put it away (<c>SecondaryUseDuration</c>).</param>
public sealed record CameraItemDefinition(
    string TechnicalName,
    string ItemClass,
    CameraLensRange FocalLength,
    double DefaultFocalLength,
    double SensorWidth,
    CameraLensRange FocusDistance,
    ImmutableArray<double> Apertures,
    double DefaultAperture,
    double ApertureStepSeconds,
    bool ManualFocus,
    bool ApertureControl,
    int Filters,
    bool BlockSprintDuringUse,
    bool WalkOnSecondaryUse,
    double SecondaryUseSeconds)
{
    /// <summary>How wide a photo is at a focal length.</summary>
    /// <param name="focalLength">The focal length, in millimetres.</param>
    /// <returns>The angle from its left edge to its right one, in degrees.</returns>
    public double HorizontalFieldOfView(double focalLength) => double.RadiansToDegrees(2 * Math.Atan(SensorWidth * 0.5 / Math.Max(focalLength, 1)));
}
