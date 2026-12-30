namespace Ares.Structs.Game.World;

/// <summary>
/// Members of the animation that opens a door (<c>USimpleAnimationSequenceComponent</c>): each track moves one component of
/// the door along a curve, with everything attached to it. Played backwards it closes the door.
/// </summary>
public static class DoorAnimationMembers
{
    /// <summary>Name of the component that opens a door (<c>ADoorBase.DoorAnimation</c>).</summary>
    public const string Component = "DoorAnimation";

    /// <summary>
    /// Name of the component that lowers a metro station's barrier (<c>AMetroShutdownDoor.MetroShutdownDoorAnimation</c>). The
    /// level places the barrier raised; the <see cref="Component"/> of a barrier ends where it starts.
    /// </summary>
    public const string BarrierComponent = "MetroShutdownDoorAnimation";

    /// <summary><c>USimpleAnimationSequenceComponent.AnimationTracks</c>.</summary>
    public const string Tracks = "AnimationTracks";

    /// <summary><c>USimpleAnimationSequenceComponent.StandardPlaySpeed</c>, which no door sets.</summary>
    public const string PlaySpeed = "StandardPlaySpeed";

    /// <summary><c>FSimpleAnimationSequenceTrack.ComponentIdentificationType</c>: how the track names its component.</summary>
    public const string IdentifiedBy = "ComponentIdentificationType";

    /// <summary>The <see cref="IdentifiedBy"/> of a track that names its component in <see cref="NamedComponent"/>, as those of a gate of the Frigate do.</summary>
    public const byte ByName = 0;

    /// <summary>The <see cref="IdentifiedBy"/> of a track that names its component in <see cref="Picker"/>, as those of all other doors do.</summary>
    public const byte ByPicker = 2;

    /// <summary><c>FSimpleAnimationSequenceTrack.TrackForComponentName</c>.</summary>
    public const string NamedComponent = "TrackForComponentName";

    /// <summary><c>FSimpleAnimationSequenceTrack.ComponentPicker</c>.</summary>
    public const string Picker = "ComponentPicker";

    /// <summary>The picker's member with the component's name in the placed actor; the one before it is its name in the Blueprint.</summary>
    public const string PickedName = "Unknown1";

    /// <summary><c>FSimpleAnimationSequenceTrack.CurveTranslateRotate</c>: the curves of the component's place and rotation.</summary>
    public const string Curve = "CurveTranslateRotate";

    /// <summary><c>FSimpleAnimationSequenceTrack.ScaleCurve</c>: the curves of the component's scale; a track without it keeps the scale.</summary>
    public const string ScaleCurve = "ScaleCurve";

    /// <summary><c>FSimpleAnimationSequenceTrack.TranslationCurveInterpretation</c>: the axes whose translation is mirrored, bit 0 for X.</summary>
    public const string MirroredTranslation = "TranslationCurveInterpretation";

    /// <summary><c>FSimpleAnimationSequenceTrack.RotationCurveInterpretation</c>: the axes whose rotation is mirrored, bit 0 for X.</summary>
    public const string MirroredRotation = "RotationCurveInterpretation";

    /// <summary><c>FSimpleAnimationSequenceTrack.bApplyTranslationScaling</c>, which no door sets.</summary>
    public const string ScalesTranslation = "bApplyTranslationScaling";

    /// <summary><c>FSimpleAnimationSequenceTrack.bApplyRotationScaling</c>, which no door sets.</summary>
    public const string ScalesRotation = "bApplyRotationScaling";

    /// <summary><c>FSimpleAnimationSequenceTrack.AnimationTrackApplicationMode</c>: what the curve's values are relative to.</summary>
    public const string Mode = "AnimationTrackApplicationMode";

    /// <summary>The <see cref="Mode"/> of a curve whose values replace the component's relative place and scale; with any other they add to the place and multiply the scale.</summary>
    public const byte Replaces = 0;

    /// <summary>
    /// How many curves a translate-rotate curve asset has: translation X, Y and Z, then the rotation about X (roll), Y
    /// (pitch) and Z (yaw).
    /// </summary>
    public const int CurveAxes = 6;

    /// <summary>How many curves a scale curve asset has: X, Y and Z.</summary>
    public const int ScaleCurveAxes = 3;
}
