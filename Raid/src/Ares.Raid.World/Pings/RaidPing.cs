using Ares.Raid.World.Enemies;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Pings;

namespace Ares.Raid.World.Pings;

/// <summary>A squadmate's latest answer to a ping, or its maker taking it off.</summary>
/// <param name="Id">Its number among the raid's pings and answers.</param>
/// <param name="Player">User id of who answered.</param>
/// <param name="Intent">The answer.</param>
/// <param name="Broadcast">Who hears the line.</param>
public sealed record PingAnswer(int Id, long Player, PingIntent Intent, PingBroadcast Broadcast);

/// <summary>What a ping shows and how it holds on to its target, from the moment it is made.</summary>
/// <param name="Intent">Its kind.</param>
/// <param name="Position">Where it is made.</param>
/// <param name="Normal">Which way the surface it is on faces.</param>
/// <param name="Information">What it shows and says.</param>
public sealed record PingLook(PingIntent Intent, Vector3D Position, Vector3D Normal, PingInformation Information)
{
    /// <summary>The ARC it is on, whether it follows that or not; also a wreck.</summary>
    public WorldArc? Arc { get; init; }

    /// <summary>What it follows, or null when it stays where it is.</summary>
    public PingTarget? Follows { get; init; }

    /// <summary>The ARC's part it is on.</summary>
    public ushort Part { get; init; }

    /// <summary>Whether it lets go of its target once its maker does not see that any more.</summary>
    public bool RequiresSight { get; init; }

    /// <summary>Seconds after which it lets go of its target, or null for never.</summary>
    public double? AttachedLimit { get; init; }

    /// <summary>Whether it is on a wreck.</summary>
    public bool OnWreck { get; init; }

    /// <summary>Whether it is on a player of another squad.</summary>
    public bool OnStranger { get; init; }

    /// <summary>How far above an ARC it floats, in centimetres.</summary>
    public double VerticalOffset { get; init; }

    /// <summary>Whether it keeps to the ARC's own place rather than to where it was pinged.</summary>
    public bool FollowsPlace { get; init; }

    /// <summary>Names of the tags that add to its line.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];
}

/// <summary>A ping in the raid. Used on the game loop only.</summary>
public sealed class RaidPing
{
    private readonly Dictionary<long, PingAnswer> _answers = [];

    internal RaidPing(int id, long owner, PingBroadcast broadcast, PingLook look, double now)
    {
        Id = id;
        Owner = owner;
        Broadcast = broadcast;
        Look = look;
        MadeAt = now;
        Position = look.Position;
        Detached = look.Follows is null;
    }

    /// <summary>Its number in the raid.</summary>
    public int Id { get; }

    /// <summary>User id of its maker.</summary>
    public long Owner { get; }

    /// <summary>Who hears its line.</summary>
    public PingBroadcast Broadcast { get; }

    /// <summary>What it shows.</summary>
    public PingLook Look { get; }

    /// <summary>Raid clock at which it was made, in seconds.</summary>
    public double MadeAt { get; }

    /// <summary>Where it is, or was last while it followed its target.</summary>
    public Vector3D Position { get; internal set; }

    /// <summary>Whether it follows nothing, or let go of its target.</summary>
    public bool Detached { get; internal set; }

    /// <summary>Whether it is gone.</summary>
    public bool Ended { get; private set; }

    /// <summary>The maker's request to take it off, when that ended it.</summary>
    public PingAnswer? Removal { get; private set; }

    /// <summary>The latest answer of each squadmate, in no order.</summary>
    public IReadOnlyCollection<PingAnswer> Answers => _answers.Values;

    /// <summary>A player has one marker on the map and one other ping at a time.</summary>
    internal bool IsPin => Look.Intent == PingIntent.Pin;

    internal bool Answered(long player, PingIntent answer) => _answers.GetValueOrDefault(player)?.Intent == answer;

    internal void Answer(PingAnswer answer) => _answers[answer.Player] = answer;

    internal void End(PingAnswer? removal = null)
    {
        Ended = true;
        Removal = removal;
    }
}
