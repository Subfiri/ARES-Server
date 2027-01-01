using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Sight;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies;

/// <summary>A thing that ARCs take for a target although it is no player, such as a Lure Grenade.</summary>
/// <param name="Target">Its <see cref="ArcAiState.TargetComponentName"/> component.</param>
/// <param name="Location">Where it is, in world centimetres, which is also where ARCs aim.</param>
/// <param name="Reach">How near ARCs take it for a target, in centimetres.</param>
public readonly record struct ArcLure(ulong Target, Vector3D Location, double Reach)
{
    /// <summary>Index of the ARC it sticks to; null for none.</summary>
    public int? Holder { get; init; }
}

/// <content>
/// Lures. An ARC knows of every lure within its reach, seen or not, and goes into combat on it. It prefers a lure to any raider while it
/// sees the lure, and to those it neither saw nor was hit by lately while it does not. One that sticks to the ARC itself comes last.
/// That a lure takes an ARC into combat, and not only makes it alert, is a guess.
/// </content>
public sealed partial class ArcAwareness
{
    // For how long a raider it saw or was hit by comes before a lure it does not see, in seconds.
    private const double PressingSeconds = 3;

    // How far above a lure the point is that it also looks at, so that the ground the lure lies on does not hide it, in centimetres. A guess.
    private const double LureSightHeight = 30;

    // Whether it knows of a lure that does not stick to it, as of its latest choice.
    private bool _lured;

    /// <summary>The lures in the raid, which it looks for at each look.</summary>
    public IReadOnlyList<ArcLure> Lures { get; set; } = [];

    /// <summary>Its index, by which a lure names the ARC it sticks to (<see cref="ArcLure.Holder"/>).</summary>
    public int Index { get; init; } = -1;

    // Takes a lure within its reach for a target. It forgets one that is out of reach or gone, as it does a player who left.
    private void Find(ArcLure lure, ArcPose pose, SightLines? lines, double now, double sightScale)
    {
        double distance = DistanceBetween(pose.Location, lure.Location);
        if (!(distance <= lure.Reach))
        {
            return;
        }

        Knowledge known = Entry(lure.Target);
        (known.Present, known.Distance, known.Angle) = (true, distance, Gaze is { } gaze ? OffGaze(pose.Location, gaze, lure.Location) : OffHeading(pose, lure.Location));
        known.Lured = lure.Holder == Index ? Lure.OnItself : Lure.Elsewhere;
        (known.LastKnown, known.LastStimulus) = (lure.Location, now);
        known.Cause ??= new ArcSensing(ArcSense.Lure, lure.Target, distance, known.Angle, null);
        if (!known.Identified)
        {
            Identify(known);
        }

        // It sees as far and as wide as in combat, which it is in on the lure.
        double scaled = sightScale > 0 ? distance / sightScale : double.PositiveInfinity;
        if ((Profile.Sight.Gain(scaled) > 0 || scaled <= Profile.Sight.TrackRange) && known.Angle <= Profile.SightHalfAngle(ArcAiState.Combat)
            && (Clear(lure.Location) || Clear(lure.Location with { Z = lure.Location.Z + LureSightHeight })))
        {
            Saw(known, lure.Location, default, now);
        }

        return;

        bool Clear(Vector3D place) => (lines?.Clearness(pose.Location, place, 0) ?? 1) > 0;
    }

    // How a lure, or anyone beside one, ranks as its target: the higher comes first.
    private static int Rank(Knowledge known, double now) => known.Lured switch
    {
        Lure.Elsewhere => now - known.SeenAt <= PressingSeconds ? 3 : 1,
        Lure.OnItself => -1,
        _ => known.Identified && now - Math.Max(known.SeenAt, known.HitAt) <= PressingSeconds ? 2 : 0,
    };

    // Whether something it knows of is a lure, and where that is.
    private enum Lure
    {
        None,
        Elsewhere,
        OnItself,
    }
}
