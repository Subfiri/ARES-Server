using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.Enemies;

/// <summary>How much a mine that feels people move feels now (<c>EMotionDetectionState</c>).</summary>
public enum ArcMineState : byte
{
    /// <summary>Nothing.</summary>
    Inactive = 0,

    /// <summary>Something.</summary>
    Low = 1,

    /// <summary>So much that it is about to blow up. Clients only show its explosion when they were told this before.</summary>
    High = 2,
}

/// <summary>What clients know the things as that an ARC lays or sends and that do harm later: mines, pods and seekers.</summary>
public static class ArcWorldHazards
{
    /// <summary>Name of a mine's component that says how much it feels.</summary>
    public const string MineSensor = "MotionDetectionWorldItemComponent";

    /// <summary>The component's class.</summary>
    public const string MineSensorClass = ClassPaths.MotionDetectionWorldItemComponent;

    /// <summary>Its state as an enum for the property codecs; the scripts add a maximum after its last value.</summary>
    public static EnumDefinition MineStateEnum { get; } = new(EnumPaths.EMotionDetectionState, 3, Enum.GetNames<ArcMineState>());

    /// <summary>The points of a seeker's trail, as a member of its actor.</summary>
    public const string TrailPoints = PropertyNames.TrailReplicationData + "." + PropertyNames.TrailPoints;

    /// <summary>When lightning started to run along the trail, in seconds of the raid's world time, as a member of its actor.</summary>
    public const string IgnitionTime = PropertyNames.TrailReplicationData + "." + PropertyNames.IgnitionTimeStamp;

    /// <summary>What a client is told as the time of a trail that is not lit.</summary>
    public const double NotIgnited = -1;

    /// <summary>How near a client's character has to be to one for the client to get it, in centimetres.</summary>
    public const double NetCullDistance = 20000;

    /// <summary>Seconds a seeker stays after the lightning went through its trail, for clients to show its end.</summary>
    public const double TrailShowSeconds = 2;
}
