using System.Text.Json.Serialization;
using Ares.Structs.Core.Assets;

namespace Ares.Structs.Game.World;

/// <summary>The sphere a blast reaches (a Blueprint deriving from <c>UPioneerSphereTargetType</c>).</summary>
/// <param name="TargetClass">Class path of the target type.</param>
/// <param name="Radius">The sphere's radius, in centimetres (<c>Radius</c>).</param>
/// <param name="Falloff">
/// Share of the damage by distance over <paramref name="Radius"/>, 0 to 1 (<c>DamageFalloffCurve</c>); empty when the share
/// drops evenly from 1 at the centre to 0 at the radius.
/// </param>
/// <param name="Occluded">Whether what stands behind the world's collision is spared (<c>bAffectedByOcclusion</c>).</param>
/// <param name="Source">
/// The ball the blast starts from, so that a character who is only half covered takes a share of it
/// (<c>bUseSphericOcclusionSource</c>); null when it starts from a point.
/// </param>
public sealed record BlastArea(
    string TargetClass,
    double Radius,
    IReadOnlyList<FloatCurveKey> Falloff,
    bool Occluded,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BlastSource? Source = null)
{
    /// <summary>
    /// Whether a character who is only partly covered takes a share of it, by how many of the lines that look at them are
    /// clear; else one clear line is as good as all. A blast that starts from a ball has its own shares.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ByExposure { get; init; }
}

/// <summary>The ball a blast starts from, and how far out on it the lines that look at a character start.</summary>
/// <param name="Radius">Its radius, in centimetres (<c>SphereSourceRadius</c>).</param>
/// <param name="Top">Share of the radius the line to the character's head starts above the middle.</param>
/// <param name="Side">Share of the radius the lines to the character's sides start to the side.</param>
/// <param name="Bottom">Share of the radius the line to the character's feet starts below the middle.</param>
public sealed record BlastSource(double Radius, double Top, double Side, double Bottom)
{
    /// <summary>What each of those lines counts (<c>OcclusionEffectContribution</c>); null for what the script of the target type says.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BlastLines? Lines { get; init; }
}

/// <summary>The share of a blast that each clear line from its ball to a character lets through; together at most all of it.</summary>
/// <param name="Middle">The line to the middle.</param>
/// <param name="Head">The line to the head.</param>
/// <param name="Other">The lines to the feet and to both sides, each.</param>
public sealed record BlastLines(double Middle, double Head, double Other);
