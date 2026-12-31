namespace Ares.Common.Maps;

/// <summary>
/// What a placed body is of the door, of the bridge that moves, of the lift, or of the ice wall it belongs to. The hatches and
/// panels of the Frigate have leaves as doors do, and the shell of a shield aboard is one that opens once it is breached.
/// </summary>
public enum DoorPartKind : byte
{
    /// <summary>A board or bar nailed over the door: it is there only while the door is barricaded.</summary>
    Barricade = 0,

    /// <summary>A moving part of the door, where it is while the door is closed.</summary>
    ClosedLeaf = 1,

    /// <summary>A moving part of the door, where it is once the door is open.</summary>
    OpenLeaf = 2,

    /// <summary>A bridge that moves, where it is while it lies flat.</summary>
    FlatBridge = 3,

    /// <summary>A bridge that moves, where it is while it stands upright.</summary>
    RaisedBridge = 4,

    /// <summary>A wall of ice, while all of it is in the way.</summary>
    WholeIceWall = 5,

    /// <summary>A wall of ice, while only its upper part is in the way.</summary>
    HalfIceWall = 6,

    /// <summary>A moving part of a lift, where it is while the lift is down.</summary>
    LoweredLift = 7,

    /// <summary>A moving part of a lift, where it is while the lift is up.</summary>
    RaisedLift = 8,

    /// <summary>A part of something raiders can destroy, which goes with it.</summary>
    Breakable = 9,
}

/// <summary>A placed body that collides only while its door, or the bridge, lift or ice wall it is of, is in some state.</summary>
/// <param name="Placement">Index in <see cref="MapCollision.Placements"/>; the door, bridge, lift or wall is in the placement's cell.</param>
/// <param name="Door">Name of the actor of the door, bridge, lift or wall in that cell.</param>
/// <param name="Kind">What the body is of the door, bridge, lift or wall.</param>
public readonly record struct DoorPart(int Placement, string Door, DoorPartKind Kind);
