using Ares.Structs.Net.GameplayTags;

namespace Ares.Structs.Game.World;

/// <summary>
/// An authored round configuration: the rules of a regular raid or of a map condition. Only the values set on the asset
/// itself are included; inherited defaults are resolved for the plain numbers only.
/// </summary>
/// <param name="Name">Short name, e.g. <c>Default</c>.</param>
/// <param name="Package">Asset package.</param>
/// <param name="Identifier">Online identifier tag.</param>
/// <param name="AssetId">Numeric asset id, by which clients find the condition's title and rules; it can be negative.</param>
/// <param name="FilterPlayerStarts">Whether player starts are filtered by <paramref name="ContentQuery"/>.</param>
/// <param name="ContentQuery">Tag query for regular rounds.</param>
/// <param name="ContentQueryPvE">Tag query for PvE rounds.</param>
/// <param name="DataLayers">Data layers the round enables.</param>
/// <param name="Tags">Additional round tags.</param>
/// <param name="MaxSessionLength">Seconds the raid lasts, grace period included.</param>
/// <param name="GracePeriod">Seconds the raid goes on after the time players see reached zero.</param>
/// <param name="FirstExtractionShutdown">Seconds into the raid the first extraction point shuts down.</param>
/// <param name="ExtractionShutdownSound">Object path of the sound of the warnings of extraction points about to shut down; null for none.</param>
/// <param name="LightingGroup">Tag of the round lighting group its lighting comes from (<see cref="RoundLightingGroup"/>); null for the map's own lightings.</param>
/// <param name="ActiveExtractionPoints">How many extraction points are in service, the others being shut down from the start; null for all of them.</param>
/// <param name="ArcBudgetFactor">Factor on the raid's ARC spawn budget.</param>
/// <param name="LateJoinSeconds">Seconds into the raid after which no other party joins it.</param>
/// <param name="ExcludedDataLayers">Data layers the round keeps out of the raid, even those it or the map would turn on; null for none.</param>
/// <param name="Actors">The actors the round adds to the raid, which bring its own events; null for none.</param>
/// <param name="PlayerComponents">Class paths of the components the round adds to every player's character; null for none.</param>
/// <param name="Cold">How the cold works on the players; null for a round without it.</param>
/// <param name="Wind">The wind storm that pushes the players; null for a round without one.</param>
/// <param name="Lightning">The lightning storms that strike the players and ARCs; null for a round without them.</param>
/// <param name="Frigate">The Frigate that comes down to the map; null for a round without it.</param>
/// <param name="PvE">Whether one of its session modifiers makes the raid one of the players against the ARCs only.</param>
/// <param name="AllowsFreeLoadout">Whether players may queue into this round with a free loadout.</param>
public sealed record RoundConfiguration(
    string Name,
    string Package,
    string Identifier,
    long AssetId,
    bool FilterPlayerStarts,
    GameplayTagQuery ContentQuery,
    GameplayTagQuery ContentQueryPvE,
    IReadOnlyList<RoundDataLayer> DataLayers,
    IReadOnlyList<string> Tags,
    double MaxSessionLength = RoundSessionDefaults.MaxSessionLength,
    double GracePeriod = RoundSessionDefaults.GracePeriod,
    double FirstExtractionShutdown = RoundSessionDefaults.FirstExtractionShutdown,
    string? ExtractionShutdownSound = null,
    string? LightingGroup = null,
    int? ActiveExtractionPoints = null,
    double ArcBudgetFactor = RoundSessionDefaults.ArcBudgetFactor,
    double LateJoinSeconds = RoundSessionDefaults.LateJoinSeconds,
    IReadOnlyList<RoundDataLayer>? ExcludedDataLayers = null,
    IReadOnlyList<RoundActor>? Actors = null,
    IReadOnlyList<string>? PlayerComponents = null,
    ColdExposure? Cold = null,
    WindExposure? Wind = null,
    LightningStorm? Lightning = null,
    FrigateArrival? Frigate = null,
    bool PvE = false,
    bool AllowsFreeLoadout = true)
{
    private const string IdentifierPrefix = "Online.RoundConfiguration.";

    /// <summary>
    /// What settings and content files call it: its online identifier without the family, e.g. <c>NightRaid</c>. The menu can
    /// show another name, and so can <see cref="Name"/>.
    /// </summary>
    public string Key => Identifier.StartsWith(IdentifierPrefix, StringComparison.Ordinal) ? Identifier[IdentifierPrefix.Length..] : Identifier;
}

/// <summary>
/// The script defaults of a round configuration's numbers (<c>URoundConfigurationDataAsset</c>, with its session times,
/// <c>FRoundConfigurationSessionTimeConfig</c>, and the time its extraction points start to shut down,
/// <c>FExtractionPointShutdownSettings</c>), which a round that sets none takes.
/// </summary>
public static class RoundSessionDefaults
{
    /// <summary><c>MaxSessionLength</c>, in seconds.</summary>
    public const double MaxSessionLength = 1895;

    /// <summary><c>GracePeriod</c>, in seconds.</summary>
    public const double GracePeriod = 95;

    /// <summary><c>FirstExtractionPointShutdownTime</c>, in seconds.</summary>
    public const double FirstExtractionShutdown = 900;

    /// <summary><c>MaxAISpawnBudgetMultiplier</c>.</summary>
    public const double ArcBudgetFactor = 1;

    /// <summary><c>DisallowLatejoinsAfter</c>, in seconds.</summary>
    public const double LateJoinSeconds = 720;
}

/// <summary>An actor a round configuration adds to the raid.</summary>
/// <param name="Class">Its class path.</param>
/// <param name="ScriptClass">Path of the script class its class derives from, which says what the actor does.</param>
public sealed record RoundActor(string Class, string ScriptClass);

/// <summary>A data layer a round configuration names.</summary>
/// <param name="Package">Data layer asset package.</param>
/// <param name="ExportHash">Public export hash of the asset.</param>
public readonly record struct RoundDataLayer(string Package, ulong ExportHash);
