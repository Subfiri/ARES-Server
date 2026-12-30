using Ares.Structs.Core.Assets;

namespace Ares.Structs.Game.World;

/// <summary>
/// The hole the Frigate leaves in the clouds on its way down (<c>UCloudPassthroughComponent</c> of the actor that flies it):
/// just before the ship comes out below them, an actor appears there that opens the clouds on each client, with a sound and a
/// shake of the camera, and closes them again.
/// </summary>
/// <param name="Actor">Class path of that actor.</param>
/// <param name="LeadSeconds">How long before the ship is at the underside of the clouds it appears.</param>
/// <param name="Seconds">How long the clouds take to open and close again.</param>
/// <param name="Forward">The ship's way down over its seconds, seen from the place it stays over: how far ahead of it the ship is, in the ship's heading.</param>
/// <param name="Right">How far to the right of it.</param>
/// <param name="Up">How far above it.</param>
public sealed record FrigateCloudHole(
    string Actor,
    double LeadSeconds,
    double Seconds,
    IReadOnlyList<FloatCurveKey> Forward,
    IReadOnlyList<FloatCurveKey> Right,
    IReadOnlyList<FloatCurveKey> Up);

/// <summary>What opens the clouds for the Frigate, and its members, by script member name.</summary>
public static class FrigateCloudMembers
{
    /// <summary>Script path of the component (<c>UCloudPassthroughComponent</c>) of the actor that flies the ship down.</summary>
    public const string ComponentClass = "/Script/Angelscript.CloudPassthroughComponent";

    /// <summary><c>CloudDispersionClass</c>: the class of the actor that opens the clouds.</summary>
    public const string Actor = "CloudDispersionClass";

    /// <summary><c>bTriggerOnPathPenetration</c>: whether the ship's way through the clouds says when, instead of the ship's hull.</summary>
    public const string FollowsPath = "bTriggerOnPathPenetration";

    /// <summary><c>SecondsBeforeBottomCloudLayerPenetrationToTriggerAt</c>.</summary>
    public const string LeadSeconds = "SecondsBeforeBottomCloudLayerPenetrationToTriggerAt";

    /// <summary><c>PenetrationDispersionOffset</c>: how far from the ship's way the actor appears.</summary>
    public const string Offset = "PenetrationDispersionOffset";

    /// <summary><c>AReplicatedCloudDispersionActor.DisperseCurve</c>: how far the clouds are open over time.</summary>
    public const string Opening = "DisperseCurve";
}
