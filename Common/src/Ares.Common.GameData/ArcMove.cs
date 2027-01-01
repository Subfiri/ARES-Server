using System.Text.Json.Serialization;
using Ares.Structs.Core.Assets;

namespace Ares.Common.GameData;

/// <summary>How a giant goes somewhere of its own choice.</summary>
/// <param name="Speed">The speed it is told to go at, in centimetres per second.</param>
/// <param name="Arrives">How near to the place it is there, in centimetres.</param>
/// <param name="Places">How it finds the place.</param>
public sealed record ArcTrip(double Speed, double Arrives, ArcPlaces Places)
{
    /// <summary>How long it stands there before it does something else, in seconds.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Rest { get; init; }

    /// <summary>It counts as standing while it is slower than this, in centimetres per second.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double RestSpeed { get; init; }
}

/// <summary>One of the moves and attacks a giant chooses from in combat: it does the one with the highest score, and sees it through.</summary>
/// <param name="Name">Its name, such as <c>Charge</c> or <c>Stomp</c>.</param>
/// <param name="Scores">Its scores, of which the lowest counts.</param>
/// <param name="Factors">What that one is multiplied by, one after the other.</param>
public sealed record ArcMove(string Name, IReadOnlyList<ArcMoveScore> Scores, IReadOnlyList<ArcMoveScore> Factors)
{
    /// <summary>How it turns to its target first; null when it does not.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcMoveTurn? Turn { get; init; }

    /// <summary>Where it goes; null for an attack it stands for.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcTrip? Trip { get; init; }

    /// <summary>What it attacks with, on the way if it goes somewhere; null for a move without an attack.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcMoveAttack? Attack { get; init; }

    /// <summary>Whether its shield does not go up meanwhile.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool KeepsShieldDown { get; init; }
}

/// <summary>An attack a giant chooses from among its moves.</summary>
/// <param name="CapabilityId">The capability it uses.</param>
public sealed record ArcMoveAttack(int CapabilityId)
{
    /// <summary>Whether it chooses again as soon as the attack cools down, instead of when it is over.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UntilCooling { get; init; }
}

/// <summary>How a giant turns to its target before it does the rest of a move.</summary>
/// <param name="Within">It faces the target when it is off by less than this, in degrees.</param>
/// <param name="Hold">For how long it has to face it, in seconds.</param>
/// <param name="Timeout">It gives up after this many seconds.</param>
/// <param name="Anyway">Whether it goes on with the move although it gave up.</param>
public sealed record ArcMoveTurn(double Within, double Hold, double Timeout, bool Anyway)
{
    /// <summary>With fewer lower legs than this it does not turn first.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LeastLegs { get; init; }
}

/// <summary>Where a giant goes by itself.</summary>
/// <param name="Calm">Where it goes while it knows of no one.</param>
/// <param name="Alert">Where it goes while it looks for someone.</param>
/// <param name="Combat">The moves it chooses from in combat, by name (ordinal).</param>
public sealed record ArcMoves(ArcTrip Calm, ArcTrip Alert, IReadOnlyList<ArcMove> Combat);

/// <summary>One score of a move or an attack.</summary>
/// <param name="Measure">What it goes by.</param>
/// <param name="Curve">The score (0 to 1) by that.</param>
public sealed record ArcMoveScore(ArcMoveMeasure Measure, IReadOnlyList<FloatCurveKey> Curve)
{
    /// <summary>For <see cref="ArcMoveMeasure.Hurt"/>, how far back it looks, in seconds.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Seconds { get; init; }

    /// <summary>For <see cref="ArcMoveMeasure.Best"/>, the scores the highest of which counts.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ArcMoveScore>? Others { get; init; }
}

/// <summary>What a score of a move goes by.</summary>
public enum ArcMoveMeasure
{
    /// <summary>Nothing: it is always the same.</summary>
    Always,

    /// <summary>How far the target's feet are from its middle, in centimetres.</summary>
    Distance,

    /// <summary>How far the target's feet are above its middle, in centimetres.</summary>
    Height,

    /// <summary>For how long the ARC has been in combat, in seconds.</summary>
    InCombat,

    /// <summary>For how long it has not seen its target, in seconds.</summary>
    Unseen,

    /// <summary>For how long its target has not touched it, in seconds.</summary>
    Untouched,

    /// <summary>How long ago it ended this move, in seconds.</summary>
    SinceLast,

    /// <summary>How many of its lower legs are left.</summary>
    LowerLegs,

    /// <summary>The damage it took in the last <see cref="ArcMoveScore.Seconds"/>.</summary>
    Hurt,

    /// <summary>1 while its shield is up or its core is open, otherwise 0.</summary>
    Guarded,

    /// <summary>How far the target is from its front feet on average, in centimetres.</summary>
    FrontFeet,

    /// <summary>How high the target is above it as an angle, in degrees.</summary>
    UpAngle,

    /// <summary>For how long it has not sensed its target in any way, in seconds.</summary>
    Unsensed,

    /// <summary>For how long its target has not hurt it, in seconds.</summary>
    Unhurt,

    /// <summary>For how long it has sensed someone without a break, in seconds; 0 while it senses no one.</summary>
    Sensing,

    /// <summary>The share of its target it has a clear line to, 0 to 1.</summary>
    ClearShot,

    /// <summary>How many other ARCs fight its target.</summary>
    Crowd,

    /// <summary>The highest of several other scores.</summary>
    Best,

    /// <summary>How far the target's feet are from its middle seen from above, in centimetres.</summary>
    LevelDistance,
}
