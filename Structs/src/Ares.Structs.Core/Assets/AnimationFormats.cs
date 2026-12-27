namespace Ares.Structs.Core.Assets;

/// <summary>
/// Cooked animation data: the per-track bone codec's track words, the notify event structs and the curve keys of
/// curve assets.
/// </summary>
public static class AnimationFormats
{
    /// <summary>Name of the per-track bone codec object, followed by its decimal instance number.</summary>
    public const string PerTrackCodecPrefix = "AnimCompress_PerTrackCompression_";

    /// <summary>Bit position of a track word's key format (bits 28–31).</summary>
    public const int TrackFormatShift = 28;

    /// <summary>Bit position of a track word's format flags (bits 24–27).</summary>
    public const int TrackFlagsShift = 24;

    /// <summary>Mask of a track word's format flags after the shift.</summary>
    public const int TrackFlagsMask = 0xF;

    /// <summary>Mask of a track word's key count (bits 0–23).</summary>
    public const int TrackKeyCountMask = 0xFFFFFF;

    /// <summary>Key format of uncompressed float keys (three floats per translation key, no W).</summary>
    public const int Float96NoW = 1;

    /// <summary>Format flags of a track storing only its Y component (flags bits 0–2 select X, Y, Z; none set stores all three).</summary>
    public const int YComponentOnly = 2;

    /// <summary>Format flag of a track whose keys are followed by a frame table, one byte per key.</summary>
    public const int FrameTableFlag = 8;

    /// <summary>Track offset of a track without data (identity rotation, no translation).</summary>
    public const int NoTrack = -1;

    /// <summary>Bytes of a track-offset table entry per track: translation, rotation and scale offsets.</summary>
    public const int TrackOffsetEntrySize = 12;

    /// <summary>Unversioned header word of a stored <see cref="AnimNotifyEvent"/>: all 26 members listed in one last fragment with a zero mask.</summary>
    public const ushort NotifyEventHeader = 0x3580;

    /// <summary>Index of <c>NotifyStateClass</c> in <see cref="AnimNotifyEvent"/>'s chain.</summary>
    public const int NotifyStateClassIndex = 5;

    /// <summary>Bytes of one weighted rich-curve key: interpolation, tangent mode and weight mode bytes, then six floats.</summary>
    public const int RichCurveKeySize = 27;

    /// <summary>Rich-curve key interpolation <c>RCIM_Cubic</c>.</summary>
    public const byte CubicInterpolation = 2;

    /// <summary>Rich-curve key tangent weight mode <c>RCTWM_WeightedArrive</c>, a bit of <see cref="WeightedBothTangents"/>.</summary>
    public const byte WeightedArriveTangent = 1;

    /// <summary>Rich-curve key tangent weight mode <c>RCTWM_WeightedLeave</c>, a bit of <see cref="WeightedBothTangents"/>.</summary>
    public const byte WeightedLeaveTangent = 2;

    /// <summary>Rich-curve key tangent weight mode <c>RCTWM_WeightedBoth</c>.</summary>
    public const byte WeightedBothTangents = 3;

    /// <summary>Most zero bytes that follow the rich curves of a translate-rotate curve asset.</summary>
    public const int TranslateRotateCurveTrailer = 8;

    /// <summary>Member index of the first translation curve (X) of a translate-rotate curve asset; Y and Z follow, then the rotation.</summary>
    public const int TranslateRotateCurveTranslation = 0;

    /// <summary>Member index of the first rotation curve (roll, about X) of a translate-rotate curve asset; pitch (Y) and yaw (Z) follow.</summary>
    public const int TranslateRotateCurveRotation = 3;

    /// <summary>End of the object path of the codec that stores a sequence's float curves as compressed rich curves.</summary>
    public const string CurveCodecName = "DefaultAnimCurveCompressionSettings:CurveCompressionCodec";

    /// <summary>
    /// Bytes of one curve's description in the curve codec's stream: key format, key time format and two extrapolation
    /// bytes, the key count (or a constant curve's value), then the offset of its keys in the stream.
    /// </summary>
    public const int CurveDescriptionSize = 12;

    /// <summary>Offset of the key count, or a constant curve's value, in a curve description.</summary>
    public const int CurveKeyCountOffset = 4;

    /// <summary>Offset of the keys' offset in a curve description.</summary>
    public const int CurveKeyOffsetOffset = 8;

    /// <summary>Key format <c>RCCF_Constant</c>: the curve has one value.</summary>
    public const byte ConstantCurve = 1;

    /// <summary>Key format <c>RCCF_Linear</c>: key times, then key values, linear in between.</summary>
    public const byte LinearCurve = 2;

    /// <summary>Key time format <c>RCKTCF_float32</c>.</summary>
    public const byte SingleKeyTimes = 1;

    /// <summary>
    /// Name of a notify-state object an animation package holds for its gameplay tags (<c>UPendulumAnimTag</c>), with an underscore
    /// and a number after it unless it has none.
    /// </summary>
    public const string AnimTagExport = "PendulumAnimTag";

    /// <summary><c>UPendulumAnimTag</c>: a notify state that raises gameplay tags while it lasts.</summary>
    public static StructSchema PendulumAnimTag { get; } = new("PendulumAnimTag",
        [new PropertyField("GameplayTags", PropertyType.StructOf(EngineStructs.GameplayTagContainer))]);

    /// <summary><c>FAnimLinkableElement</c>: where a notify or its end is linked in a montage or sequence.</summary>
    public static StructSchema AnimLinkableElement { get; } = new("AnimLinkableElement",
    [
        new PropertyField("LinkedMontage", PropertyType.Object),
        new PropertyField("SlotIndex", PropertyType.Int32),
        new PropertyField("SegmentIndex", PropertyType.Int32),
        new PropertyField("LinkMethod", PropertyType.ByteEnum),
        new PropertyField("CachedLinkMethod", PropertyType.ByteEnum),
        new PropertyField("SegmentBeginTime", PropertyType.Float),
        new PropertyField("SegmentLength", PropertyType.Float),
        new PropertyField("LinkValue", PropertyType.Float),
        new PropertyField("LinkedSequence", PropertyType.Object),
    ]);

    /// <summary><c>FAnimNotifyEvent</c>: a notify of an animation; its own start is the linkable element's <c>LinkValue</c>.</summary>
    public static StructSchema AnimNotifyEvent { get; } = new("AnimNotifyEvent",
    [
        new PropertyField("TriggerTimeOffset", PropertyType.Float),
        new PropertyField("EndTriggerTimeOffset", PropertyType.Float),
        new PropertyField("TriggerWeightThreshold", PropertyType.Float),
        new PropertyField("NotifyName", PropertyType.Name),
        new PropertyField("Notify", PropertyType.Object),
        new PropertyField("NotifyStateClass", PropertyType.Object),
        new PropertyField("Duration", PropertyType.Float),
        new PropertyField("EndLink", PropertyType.StructOf(AnimLinkableElement)),
        new PropertyField("bConvertedFromBranchingPoint", PropertyType.Bool),
        new PropertyField("MontageTickType", PropertyType.ByteEnum),
        new PropertyField("NotifyTriggerChance", PropertyType.Float),
        new PropertyField("NotifyFilterType", PropertyType.ByteEnum),
        new PropertyField("NotifyFilterLOD", PropertyType.Int32),
        new PropertyField("bCanBeFilteredViaRequest", PropertyType.Bool),
        new PropertyField("bTriggerOnDedicatedServer", PropertyType.Bool),
        new PropertyField("bTriggerOnFollower", PropertyType.Bool),
        new PropertyField("TrackIndex", PropertyType.Int32),
    ], AnimLinkableElement);
}
