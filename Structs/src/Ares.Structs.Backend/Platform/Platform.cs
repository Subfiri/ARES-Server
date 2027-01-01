using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Platform;

/// <summary>Response of <c>GET /v1/shared/anticheat/config</c>.</summary>
public sealed record AnticheatConfigResponse(
    [property: JsonPropertyName("data")] string Data,
    [property: JsonPropertyName("signature")] string Signature);

/// <summary>Response of <c>GET /v1/shared/anticheat/config/is-anybrain-eligible</c>.</summary>
public sealed record AnybrainEligibilityResponse(
    [property: JsonPropertyName("eligible")] bool Eligible,
    [property: JsonPropertyName("isEligible")] bool IsEligible);

/// <summary>Response of <c>POST /v1/shared/anticheat/restrictions</c> and <c>GET /v1/shared/is-restricted</c>.</summary>
public sealed record RestrictionsResponse([property: JsonPropertyName("restrictions")] IReadOnlyList<UnknownRestriction> Restrictions);

/// <summary>Response of <c>GET /v1/shared/video-encryption-keys</c>.</summary>
public sealed record VideoEncryptionKeysResponse([property: JsonPropertyName("keys")] UnknownVideoEncryptionKeys Keys);

/// <summary>Response of <c>GET /v1/shared/game-settings</c>: settings of the menus, which keep their defaults for the ones left out.</summary>
public sealed record GameSettingsResponse([property: JsonPropertyName("entries")] IReadOnlyList<GameSetting> Entries);

/// <summary>One setting of the menus.</summary>
/// <param name="Key">See <see cref="GameSettingKeys"/>.</param>
/// <param name="Value">The value as text.</param>
public sealed record GameSetting(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("value")] string Value);

/// <summary>Keys of <see cref="GameSetting"/>.</summary>
public static class GameSettingKeys
{
    /// <summary>How many raids of finds Scrappy keeps until the player collects them.</summary>
    public const string ScrappyStoredRounds = "max_queued_unclaimed_round_crafting_offers";

    /// <summary>How much food can wait for Scrappy.</summary>
    public const string ScrappyFoodQueue = "max_queued_optional_round_crafting_offers";

    /// <summary>Coins a skill tree reset costs per point spent, a whole number; the client's default is 2000.</summary>
    public const string SkillRefundCoinCost = "skill_refund_coin_cost";

    /// <summary>Share of a workshop repair's durability that a repair in a raid restores; the client's default is 1.</summary>
    public const string FieldRepairMultiplier = "in_round_repair_durability_reward_multiplier";
}

/// <summary>Request of <c>POST /v1/shared/localizations</c>, sent once after sign-in.</summary>
/// <param name="Locale">The language of the client, such as <c>en</c> or <c>pt-BR</c>.</param>
public sealed record LocalizationRequest([property: JsonPropertyName("locale")] string? Locale);

/// <summary>Response of <c>POST /v1/shared/localizations</c>: the texts that are not in the game's files.</summary>
public sealed record LocalizationResponse([property: JsonPropertyName("entries")] IReadOnlyList<LocalizationEntry> Entries);

/// <summary>A text of the backend in the language of the client.</summary>
/// <param name="Namespace">What it is about, see <see cref="LocalizationNamespaces"/>: each has its own string table in the client.</param>
/// <param name="Key">The key definitions name it by.</param>
/// <param name="Source">The original text, which <paramref name="Value"/> translates.</param>
/// <param name="Value">The text the client shows, also when it is the original one. Without it the client shows nothing.</param>
public sealed record LocalizationEntry(
    [property: JsonPropertyName("namespace")] string Namespace,
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("value")] string Value);

/// <summary>Values of <see cref="LocalizationEntry.Namespace"/>.</summary>
public static class LocalizationNamespaces
{
    /// <summary>The quests; the client's string table <c>ST_QuestDescription</c>.</summary>
    public const string Quest = "Quest";

    /// <summary>The Codex; the client's string table <c>ST_CodexDescription</c>.</summary>
    public const string Codex = "Codex";

    /// <summary>The projects.</summary>
    public const string Projects = "RaiderProjects";

    /// <summary>The Trials and their ranks.</summary>
    public const string Trials = "Mastery";

    /// <summary>The store.</summary>
    public const string Store = "Store";

    /// <summary>The messages in the inbox; the client's string table <c>ST_InboxDescription</c>.</summary>
    public const string Inbox = "Inbox";
}

public sealed record UnknownRestriction;

public sealed record UnknownVideoEncryptionKeys;
