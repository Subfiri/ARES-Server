using System.Collections.Frozen;
using System.Text.Json.Serialization;
using Ares.Common.Game.Raids;

namespace Ares.Common.Game.Content;

/// <summary><c>map-conditions.json</c> (see <see cref="MapConditionSchedule"/>, <see cref="MapConditionClock"/> and <see cref="StormSenses"/>).</summary>
internal sealed record MapConditionDocument(
    [property: JsonPropertyName("turnMinutes")] int TurnMinutes,
    [property: JsonPropertyName("maps")] IReadOnlyDictionary<string, MapConditionRotationsDocument> Maps,
    [property: JsonPropertyName("dailyShift")] int DailyShift = 0,
    [property: JsonPropertyName("utcOffsetHours")] int UtcOffsetHours = 0,
    [property: JsonPropertyName("stormArcSight")] double StormArcSight = 1,
    [property: JsonPropertyName("stormArcHearing")] double StormArcHearing = 1,
    [property: JsonPropertyName("placeholders")] IReadOnlyList<string>? Placeholders = null,
    [property: JsonPropertyName("noFreeLoadout")] IReadOnlyList<string>? NoFreeLoadout = null);

/// <summary>One of the <c>maps</c> of <c>map-conditions.json</c> (see <see cref="MapConditionRotations"/>).</summary>
internal sealed record MapConditionRotationsDocument(
    [property: JsonPropertyName("regular")] IReadOnlyList<string?> Regular,
    [property: JsonPropertyName("optional")] IReadOnlyList<string?> Optional,
    [property: JsonPropertyName("offRotation")] IReadOnlyList<string>? OffRotation = null);

/// <summary>Turns <c>map-conditions.json</c> into the schedule, refusing values out of range.</summary>
internal static class MapConditionContent
{
    private const int DayMinutes = 24 * 60;
    private const int LongestTurnMinutes = 7 * DayMinutes;

    /// <summary>Checks what a storm leaves ARCs of their senses: shares from 0 to 1.</summary>
    /// <param name="document">The file.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The shares.</returns>
    public static StormSenses Senses(MapConditionDocument document, Func<string, AresContentException> invalid) =>
        document is { StormArcSight: >= 0 and <= 1, StormArcHearing: >= 0 and <= 1 }
            ? new StormSenses(document.StormArcSight, document.StormArcHearing)
            : throw invalid("stormArcSight and stormArcHearing must be shares from 0 to 1");

    /// <summary>
    /// Checks the file: a turn from a minute to a week, a daily shift only with turns that fill a day, a time zone that exists,
    /// and no blank condition name. The names are checked against the game data later. The turns of a placeholder, a condition
    /// ARES cannot run yet, become turns without one.
    /// </summary>
    /// <param name="document">The file.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The schedule.</returns>
    public static MapConditionSchedule Schedule(MapConditionDocument document, Func<string, AresContentException> invalid)
    {
        if (document.TurnMinutes is < 1 or > LongestTurnMinutes)
        {
            throw invalid($"turnMinutes must be from 1 to {LongestTurnMinutes}");
        }

        if (document.DailyShift is < 0 or > DayMinutes || (document.DailyShift > 0 && DayMinutes % document.TurnMinutes != 0))
        {
            throw invalid($"dailyShift must be from 0 to {DayMinutes}, and needs a turnMinutes that divides a day evenly");
        }

        if (document.UtcOffsetHours is < -12 or > 14)
        {
            throw invalid("utcOffsetHours must be from -12 to 14");
        }

        foreach ((string map, MapConditionRotationsDocument? rotations) in document.Maps)
        {
            if (rotations is null || rotations.Regular.Concat(rotations.Optional).Any(name => name is not null && string.IsNullOrWhiteSpace(name)))
            {
                throw invalid($"{map}: needs a regular and an optional list of condition names, with null for a turn without a condition");
            }

            if (rotations.Regular.Count == 0 || rotations.Optional.Count == 0)
            {
                throw invalid($"{map}: regular and optional rotations must contain at least one entry");
            }

            if (rotations.OffRotation?.Any(string.IsNullOrWhiteSpace) ?? false)
            {
                throw invalid($"{map}: offRotation must be a list of condition names");
            }

            IReadOnlyList<string> offRotation = rotations.OffRotation ?? [];
            string? overlap = rotations.Regular.OfType<string>().Intersect(rotations.Optional.OfType<string>().Concat(offRotation), StringComparer.Ordinal)
                .Concat(rotations.Optional.OfType<string>().Intersect(offRotation, StringComparer.Ordinal))
                .FirstOrDefault();
            if (overlap is not null)
            {
                throw invalid($"{map}: condition {overlap} cannot appear in more than one of regular, optional, and offRotation");
            }
        }

        return new MapConditionSchedule(
            new MapConditionClock(TimeSpan.FromMinutes(document.TurnMinutes), document.DailyShift, TimeSpan.FromHours(document.UtcOffsetHours)),
            document.Maps.ToFrozenDictionary(pair => pair.Key,
                pair => new MapConditionRotations(Playable(pair.Value.Regular), Playable(pair.Value.Optional), pair.Value.OffRotation ?? []), StringComparer.Ordinal),
            document.NoFreeLoadout);

        string?[] Playable(IReadOnlyList<string?> names) => [.. names.Select(name => name is not null && (document.Placeholders?.Contains(name) ?? false) ? null : name)];
    }
}
