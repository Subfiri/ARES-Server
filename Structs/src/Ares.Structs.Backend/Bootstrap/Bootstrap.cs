using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Bootstrap;

/// <summary>Request of <c>POST /v1/shared/manifest</c>.</summary>
public sealed record ManifestRequest(
    [property: JsonPropertyName("app_id")] string? AppId,
    [property: JsonPropertyName("artifact_id")] string? ArtifactId,
    [property: JsonPropertyName("build_id")] string? BuildId,
    [property: JsonPropertyName("manifest_id")] long? ManifestId,
    [property: JsonPropertyName("playtest_id")] long? PlaytestId,
    [property: JsonPropertyName("store_deployment_target")] string? StoreDeploymentTarget);

/// <summary>Response of <c>POST /v1/shared/manifest</c>: the remote build manifest.</summary>
public sealed record ManifestResponse(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("buildId")] string BuildId,
    [property: JsonPropertyName("playtestId")] long PlaytestId,
    [property: JsonPropertyName("partitioningHash")] string PartitioningHash,
    [property: JsonPropertyName("nonPartitioningHash")] string NonPartitioningHash,
    [property: JsonPropertyName("partitioningBody")] IReadOnlyDictionary<string, string> PartitioningBody,
    [property: JsonPropertyName("nonPartitioningBody")] IReadOnlyDictionary<string, string> NonPartitioningBody,
    [property: JsonPropertyName("retrievedAt")] long RetrievedAt,
    [property: JsonPropertyName("validFrom")] long ValidFrom,
    [property: JsonPropertyName("validUntil")] long ValidUntil);

/// <summary>Keys of the manifest bodies (<see cref="ManifestResponse.PartitioningBody"/>, <see cref="ManifestResponse.NonPartitioningBody"/>).</summary>
public static class ManifestKeys
{
    /// <summary>
    /// Prefix of a game flag: the prefix plus the name. A client feature flag named this way, valued <c>true</c> or
    /// <c>false</c>, overrides the client's default for that flag.
    /// </summary>
    public const string GameFlagPrefix = "gameflags.";
}

/// <summary>Client feature flags a backend can override through <see cref="ManifestKeys.GameFlagPrefix"/>.</summary>
public static class ClientFeatureFlagNames
{
    /// <summary>Main menu timer that fetches the whole inventory again every 15 seconds.</summary>
    public const string PeriodicSyncOfInventory = "periodic_sync_of_inventory";

    /// <summary>The HUD's own warning for a load far above the carrying limit.</summary>
    public const string SuperOverEncumbered = "super_over_encumbered";

    /// <summary>
    /// The revamped skill tree. With it on, the client leaves the skills of the first tree out of its skill numbering, which
    /// the raid server must do the same way.
    /// </summary>
    public const string SkillTreeRevamp = "enable_skilltree_revamp";

    /// <summary>The skill tree's reset button.</summary>
    public const string SkillTreeResets = "enable_skilltree_reset_ui";

    /// <summary>Repairing items during a raid.</summary>
    public const string FieldRepair = "field_repair";

    /// <summary>
    /// Weapon skins: learning stencils, putting skins on weapons and showing them, in the menu and in a raid. With it off, the
    /// client shows every weapon in its own look.
    /// </summary>
    public const string WeaponSkins = "enable_weapon_skins";

    /// <summary>
    /// The calm phases of a wind storm. With it off, the client takes the wind for strong all the time and moves its character
    /// that way, which the raid server must do the same way.
    /// </summary>
    public const string VariableWind = "turbulence_variable_wind_intensity";

    /// <summary>
    /// The hatches of a landed extractor opening in turn. With it off, the client shows every hatch open whenever one is, though
    /// the raid server lets raiders breach only one.
    /// </summary>
    public const string ExtractorHatchTurns = "extractor_cycle_exposure";

    /// <summary>
    /// A sprint that keeps a raider climbing steep ground for a while (the skill Sure-Footed Scrambler makes it longer). With it
    /// off, the client lets its character slip at once, and the raid server moves it on.
    /// </summary>
    public const string SprintScramble = "sprint_sustained_scramble";

    /// <summary>
    /// The onboarding of new players: the steps of the first start that their keys (<see cref="Accounts.PersistentPlayerKeyNames"/>)
    /// don't say are done, with the onboarding raid, and the menu's introductions after it.
    /// </summary>
    public const string Onboarding = "enable_onboarding";
}

/// <summary>Request of <c>POST /v1/shared/build/v2/latest</c>.</summary>
public sealed record LatestBuildRequest(
    [property: JsonPropertyName("appId")] string? AppId,
    [property: JsonPropertyName("buildId")] string? BuildId,
    [property: JsonPropertyName("storeDeploymentTarget")] string? StoreDeploymentTarget);

/// <summary>Response of <c>POST /v1/shared/build/v2/latest</c>.</summary>
public sealed record LatestBuildResponse(
    [property: JsonPropertyName("buildId")] string BuildId,
    [property: JsonPropertyName("updateAvailable")] bool UpdateAvailable);
