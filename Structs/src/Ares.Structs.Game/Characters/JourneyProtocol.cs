using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.Characters;

/// <summary>Whose place an entry of a player's journey is, seen from that player (<c>EPlayerRelationEORD</c>).</summary>
public enum JourneyRelation : byte
{
    Self = 0,
    SquadMember = 1,
    Enemy = 2,
}

/// <summary>What a player did at an extraction point (<c>EExtractionPointEventType</c>).</summary>
public enum ExtractionPointEvent : byte
{
    /// <summary>They called it.</summary>
    Summoned = 0,

    /// <summary>They unlocked it.</summary>
    Unlocked = 1,

    /// <summary>They left the raid with it.</summary>
    Extracted = 2,
}

/// <summary>
/// The journey on the end-of-round screen: where a player went in the raid and what happened to them on the way. After the
/// transition to the end of the round the server sends the player's controller how much there is, then the journey itself in
/// parts, then that it is complete.
/// </summary>
public static class JourneyProtocol
{
    /// <summary>Seconds between two places of a player's way (<c>PlayerLocationRegistrationFrequency</c>).</summary>
    public const double PlaceSeconds = 10;

    /// <summary>How near a raider of another squad is noted along with a player's own place, in centimetres (<c>SphereCheckRadiusForEnemies</c>).</summary>
    public const double EnemyDistance = 3500;

    /// <summary>Most entries in a part of a journey, those of all its lists together (<c>MaxElementsPerBatch</c>).</summary>
    public const int PartSize = 96;

    /// <summary>The body location of a hit that names none (<c>EBodyLocation::AnyBodyPart</c>).</summary>
    public const byte AnyBodyPart = 8;

    /// <summary>The spawn number of no ARC.</summary>
    public const int NoArc = -1;

    /// <summary><see cref="JourneyRelation"/> as replication needs it. The appended native maximum (3) sets the wire width of two bits.</summary>
    public static EnumDefinition RelationEnum { get; } = new(EnumPaths.EPlayerRelationEord, 3, ["Self", "SquadMember", "Enemy"]);

    /// <summary><see cref="ExtractionPointEvent"/> as replication needs it. The appended native maximum (3) sets the wire width of two bits.</summary>
    public static EnumDefinition ExtractionPointEventEnum { get; } =
        new(EnumPaths.EExtractionPointEventType, 3, ["ExtractionPointSummoned", "ExtractionPointUnlocked", "ExtractionSuccessful"]);

    /// <summary>Where on the body a hit landed, as replication needs it. The appended native maximum (9) needs four bits, like the largest value.</summary>
    public static EnumDefinition BodyLocationEnum { get; } = new(EnumPaths.EBodyLocation, 9,
        ["_DoNotUse_", "Head", "ChestOrBack", "StomachOrLowerBack", "LeftArm", "RightArm", "LeftLeg", "RightLeg", "AnyBodyPart"]);
}
