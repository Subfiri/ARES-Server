using System.Text.Json.Serialization;
using Ares.Structs.Core.Assets;

namespace Ares.Common.GameData;

/// <summary>How a giant finds the place a move goes to.</summary>
/// <param name="Rings">Where the places are that it looks at.</param>
/// <param name="Tests">What makes one better than another, or none at all.</param>
public sealed record ArcPlaces(IReadOnlyList<ArcPlaceRing> Rings, IReadOnlyList<ArcPlaceTest> Tests)
{
    /// <summary>It takes any place whose score is at most this share lower than the best one's; 0 takes the best.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double AnyOf { get; init; }

    /// <summary>How far from the middle of its rings a place is at most, in centimetres.</summary>
    [JsonIgnore]
    public double Reach => Rings.SelectMany(static ring => ring.Most).Select(static key => (double)key.Value).DefaultIfEmpty(0).Max();
}

/// <summary>Rings of places around something. Their curves go by how far the ARC is from their middle, as a share of <paramref name="Span"/>.</summary>
/// <param name="Around">Their middle.</param>
/// <param name="Toward">Which way the middle of their arc is.</param>
/// <param name="Span">How far the ARC is from their middle at the end of the curves, in centimetres.</param>
/// <param name="Least">The smallest ring, in centimetres.</param>
/// <param name="Most">The largest ring, in centimetres.</param>
/// <param name="Arc">How much of a full turn they have, in degrees.</param>
/// <param name="Spacing">How far the places are from each other, in centimetres.</param>
public sealed record ArcPlaceRing(
    ArcPlacePoint Around,
    ArcPlacePoint Toward,
    double Span,
    IReadOnlyList<FloatCurveKey> Least,
    IReadOnlyList<FloatCurveKey> Most,
    IReadOnlyList<FloatCurveKey> Arc,
    IReadOnlyList<FloatCurveKey> Spacing);

/// <summary>Something a place is compared with.</summary>
/// <param name="Of">What.</param>
/// <param name="Seconds">For <see cref="ArcPlaceOf.Target"/>, where it will be in this many seconds.</param>
public readonly record struct ArcPlacePoint(ArcPlaceOf Of, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Seconds = 0);

/// <summary>What a place is compared with.</summary>
public enum ArcPlaceOf
{
    /// <summary>The place itself.</summary>
    Place,

    /// <summary>The ARC.</summary>
    Self,

    /// <summary>Somewhere ahead of the ARC, the way it faces.</summary>
    Ahead,

    /// <summary>Somewhere left of it.</summary>
    LeftOf,

    /// <summary>Somewhere right of it.</summary>
    RightOf,

    /// <summary>Where it belongs.</summary>
    Home,

    /// <summary>Its target, as far as it knows where that is.</summary>
    Target,
}

/// <summary>One thing that makes a place better or worse.</summary>
/// <param name="Measure">What it goes by.</param>
/// <param name="Scoring">How that becomes a score of 0 to 1, or null for a test that only says which places are none.</param>
public sealed record ArcPlaceTest(ArcPlaceMeasure Measure, ArcPlaceScoring? Scoring)
{
    /// <summary>What <see cref="ArcPlaceMeasure.Distance"/> and <see cref="ArcPlaceMeasure.Sight"/> are to.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ArcPlacePoint To { get; init; }

    /// <summary>The two directions of <see cref="ArcPlaceMeasure.Direction"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcPlaceLines? Lines { get; init; }

    /// <summary>The least it may be for a place to be one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Least { get; init; }

    /// <summary>The most it may be for a place to be one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Most { get; init; }

    /// <summary>For <see cref="ArcPlaceMeasure.Sight"/>, how far above the place it looks from, in centimetres.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Height { get; init; }

    /// <summary>For <see cref="ArcPlaceMeasure.Sight"/>, how far above what it looks at, in centimetres.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double AimHeight { get; init; }
}

/// <summary>Two directions, each from one point to another.</summary>
/// <param name="From">Where the first starts.</param>
/// <param name="To">Where it ends.</param>
/// <param name="OtherFrom">Where the second starts.</param>
/// <param name="OtherTo">Where it ends.</param>
public sealed record ArcPlaceLines(ArcPlacePoint From, ArcPlacePoint To, ArcPlacePoint OtherFrom, ArcPlacePoint OtherTo);

/// <summary>How the value of a test becomes a score: as a share of the highest one there is, or of <paramref name="Most"/>.</summary>
/// <param name="Falls">Whether the lowest value is best, not the highest.</param>
/// <param name="Factor">How much it counts.</param>
/// <param name="Least">What is lower counts as this.</param>
/// <param name="Most">What is higher counts as this.</param>
public sealed record ArcPlaceScoring(bool Falls, double Factor, double? Least, double? Most);

/// <summary>What a test of a place goes by.</summary>
public enum ArcPlaceMeasure
{
    /// <summary>How far away it is, in centimetres.</summary>
    Distance,

    /// <summary>How much two directions agree, level: 1 for the same, -1 for opposite ones.</summary>
    Direction,

    /// <summary>Whether nothing solid is in between.</summary>
    Sight,
}
