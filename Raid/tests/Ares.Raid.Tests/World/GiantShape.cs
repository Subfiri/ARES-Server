using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>A made-up giant with the Queen's parts, for tests without the game's data: six legs that end at an ankle, knees with a little play to the sides, and a head right on its body.</summary>
internal static class GiantShape
{
    public const double UpperLength = 680;
    public const double LowerLength = 985;

    /// <summary>The two parts of the front left leg, the armour on them and the cover of the knee, which the made-up giant does not have by itself.</summary>
    public const int UpperLeg = 21;
    public const int LowerLeg = UpperLeg + 3;
    public const int LowerArmour = UpperLeg + 8;
    public const int UpperArmour = UpperLeg + 10;
    public const int KneeCover = UpperLeg + 2;

    // How far the upper part rises and the lower one falls at rest, in degrees, and where the armour is on them.
    private const double Rise = 20;
    private const double Fall = -57;
    private static readonly Double3 s_armour = new(300, 0, 50);

    private static readonly (string Side, double X, double Y, double Yaw)[] s_hips =
        [("L_01", 550, -610, -14), ("L_02", 0, -815, -94), ("L_03", -680, -610, -165), ("R_01", 550, 610, 14), ("R_02", 0, 815, 94), ("R_03", -680, 610, 165)];

    /// <summary>Where the head is on the body.</summary>
    public static Vector3D Head { get; } = new(0, 0, 157);

    public static ArcWalker Walker { get; } = new(QueenArc.Class.Class.Class,
    [
        new ArcWalkerBody(QueenArc.FramePartId, "Body_01", null, Quaternion.Identity, null),
        new ArcWalkerBody(QueenArc.HeadPartId, "Head_01", new ArcWalkerJoint(QueenArc.FramePartId, Frame(default), Frame(Head), 0, 0, 180), Quaternion.Identity, null),
        .. s_hips.SelectMany((hip, index) => Leg(UpperLeg + (11 * index), hip.Side, new Vector3D(hip.X, hip.Y, 200), hip.Yaw)),
    ])
    {
        Carried =
        [
            new ArcWalkerPart(QueenArc.CorePartId, QueenArc.HeadPartId, new Vector3D(27, 0, 257)),
            .. s_hips.SelectMany((hip, index) => Armour(UpperLeg + (11 * index), new Double3(hip.X, hip.Y, 200), hip.Yaw)),
        ],
    };

    /// <summary>How far from where it came to it goes while it is calm, in centimetres, and how long it stands at each place, in seconds.</summary>
    public const double Around = 5000;
    public const double Rest = 5;

    /// <summary>It chooses where it goes and what it does.</summary>
    /// <param name="combat">What it chooses from in combat.</param>
    /// <returns>The giant.</returns>
    public static ArcWalker Choosing(params IReadOnlyList<ArcMove> combat)
    {
        ArcTrip calm = new(200, 500, Ring(ArcPlaceOf.Home, Around / 2, Around)) { Rest = Rest, RestSpeed = 100 };
        return Walker with { Moves = new ArcMoves(calm, calm, combat) };
    }

    /// <summary>Places all around something, the farthest from the giant the best.</summary>
    /// <param name="around">Their middle.</param>
    /// <param name="least">The smallest ring, in centimetres.</param>
    /// <param name="most">The largest ring, in centimetres.</param>
    /// <returns>The places.</returns>
    public static ArcPlaces Ring(ArcPlaceOf around, double least, double most) => new(
        [new ArcPlaceRing(new ArcPlacePoint(around), new ArcPlacePoint(ArcPlaceOf.Self), 10000, Always(least), Always(most), Always(360), Always(1000))],
        [new ArcPlaceTest(ArcPlaceMeasure.Distance, new ArcPlaceScoring(false, 1, null, null)) { To = new ArcPlacePoint(ArcPlaceOf.Self) }])
    {
        AnyOf = 0.25,
    };

    /// <summary>A curve that is the same everywhere.</summary>
    /// <param name="value">What it is.</param>
    /// <returns>The curve.</returns>
    public static FloatCurveKey[] Always(double value) => [new(0, (float)value, CurveInterpolation.Linear, 0, 0)];

    /// <summary>A joint's end whose second axis lies across the leg: a knee bends about that one.</summary>
    private static ArcJointFrame Frame(Vector3D place) => new(place, new Vector3D(1, 0, 0), new Vector3D(0, 1, 0));

    private static Quaternion Upper(double yaw) => ArcHoverMath.FromRotator(new Rotator(Rise, yaw, 0));

    private static Quaternion Bend() => ArcHoverMath.FromRotator(new Rotator(Fall - Rise, 0, 0));

    private static ArcWalkerBody[] Leg(int part, string side, Vector3D hip, double yaw)
    {
        ArcJointFrame knee = new(new Vector3D(UpperLength, 0, 0), ArcHoverMath.Rotate(Bend(), new Double3(1, 0, 0)).ToVector3D(), new Vector3D(0, 1, 0));
        return
        [
            new ArcWalkerBody(part, "UpperLeg_01_" + side, new ArcWalkerJoint(QueenArc.FramePartId, Frame(default), Frame(hip), 100, 100, 25), Upper(yaw), null),
            new ArcWalkerBody(part + 3, "LowerLeg_01_" + side, new ArcWalkerJoint(part, Frame(default), knee, 10, 73, 5), Bend(), new Vector3D(LowerLength, 0, 0)),
        ];
    }

    private static ArcWalkerPart[] Armour(int part, Double3 hip, double yaw)
    {
        Double3 knee = hip + ArcHoverMath.Rotate(Upper(yaw), new Double3(UpperLength, 0, 0));
        return
        [
            new ArcWalkerPart(part + 8, part + 3, (knee + ArcHoverMath.Rotate(ArcHoverMath.Multiply(Upper(yaw), Bend()), s_armour)).ToVector3D()),
            new ArcWalkerPart(part + 10, part, (hip + ArcHoverMath.Rotate(Upper(yaw), s_armour)).ToVector3D()),
        ];
    }
}
