using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies;

/// <summary>What an ARC knows of its target this tick, which its engaged flight reads.</summary>
/// <param name="Alertness"><see cref="ArcAiState.Idle"/>, <see cref="ArcAiState.Alert"/> or <see cref="ArcAiState.Combat"/>.</param>
/// <param name="Target">The target player's <see cref="ArcAiState.TargetComponentName"/> component, 0 for none.</param>
/// <param name="TargetLocation">
/// Where the target's feet were at the ARC's latest look while it sees the target (<paramref name="TargetVisible"/>), else
/// null: an unseen target's live position never reaches the ARC.
/// </param>
/// <param name="TargetVisible">Whether the ARC saw the target with a clear sight line at its latest look.</param>
/// <param name="LastKnownLocation">
/// Where the ARC last saw the target; when it has not seen the target since it last lost track of them (noises, hits or
/// shared alerts only), the source of the latest of those (the noise's or shooter's location, or the shared location) as
/// it was then. Null when it knows of no location.
/// </param>
/// <param name="LastStimulusTime">Raid clock of the last sight, noise, hit or shared alert of the target; negative infinity when none.</param>
/// <param name="Stimulus">The source of the latest noise or hit to look at (shots from far off included), null when none.</param>
/// <param name="Investigate">Whether that stimulus is close enough to fly to.</param>
public readonly record struct ArcPerception(
    int Alertness,
    ulong Target,
    Vector3D? TargetLocation,
    bool TargetVisible,
    Vector3D? LastKnownLocation,
    double LastStimulusTime,
    Vector3D? Stimulus,
    bool Investigate)
{
    /// <summary>
    /// How the target moved, in centimetres per second, when the ARC last saw it; null when it has not seen the target since
    /// it last lost track of them.
    /// </summary>
    public Vector3D? LastSeenVelocity { get; init; }

    /// <summary>
    /// Raid clock at which the ARC last saw the target; null when it has not seen the target since it last lost track of
    /// them.
    /// </summary>
    public double? LastSeenTime { get; init; }

    /// <summary>Whether the target is a lure: its location is where to aim, and not the feet of a character.</summary>
    public bool IsPoint { get; init; }

    /// <summary>The same for a weapon that aims a height above its target's feet, so that it aims at a lure itself.</summary>
    /// <param name="height">The height, in centimetres.</param>
    /// <returns>This perception, with a lure that much lower.</returns>
    public ArcPerception AimedAbove(double height)
    {
        return IsPoint ? this with { TargetLocation = Lowered(TargetLocation), LastKnownLocation = Lowered(LastKnownLocation) } : this;

        Vector3D? Lowered(Vector3D? place) => place is { } at ? at with { Z = at.Z - height } : null;
    }

    /// <summary>Where it knows the target to be: where it sees them, else where it last knew them to be, if anywhere.</summary>
    public Vector3D? KnownLocation => TargetVisible ? TargetLocation : LastKnownLocation;

    /// <summary>
    /// Raid clock from which <see cref="LastKnownLocation"/> dates. Older than <see cref="LastStimulusTime"/> when the ARC
    /// has only heard the target since it last saw them: a noise does not move where it last saw them.
    /// </summary>
    public double LastKnownTime => LastSeenTime ?? LastStimulusTime;

    /// <summary>An idle ARC that knows of no one.</summary>
    public static ArcPerception None { get; } = new(ArcAiState.Idle, 0, null, false, null, double.NegativeInfinity, null, false);
}
