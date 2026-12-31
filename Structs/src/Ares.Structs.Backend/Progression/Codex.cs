using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Progression;

/// <summary>
/// The Codex: what players can read about the world. Texts are keys into the backend's Codex strings
/// (<see cref="Platform.LocalizationNamespaces.Codex"/>).
/// </summary>
/// <param name="Categories">The categories, shown by <see cref="CodexCategory.SortIndex"/>.</param>
public sealed record CodexTable([property: JsonPropertyName("categories")] IReadOnlyList<CodexCategory> Categories);

/// <summary>A category of the Codex, such as its history.</summary>
/// <param name="Id">The category's id.</param>
/// <param name="HumanId">The category's name in the game's data.</param>
/// <param name="SortIndex">Its place among the categories.</param>
/// <param name="ImageAssetId">Asset id of its picture.</param>
/// <param name="SubCategories">Its parts, in order.</param>
public sealed record CodexCategory(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("humanId")] string HumanId,
    [property: JsonPropertyName("sortIndex")] int SortIndex,
    [property: JsonPropertyName("imageAssetId")] long ImageAssetId,
    [property: JsonPropertyName("subCategories")] IReadOnlyList<CodexSubcategory> SubCategories)
{
    /// <summary>Same as <see cref="HumanId"/>.</summary>
    [JsonPropertyName("name")]
    public string Name => HumanId;

    /// <summary>Text key of the title.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = "";

    /// <summary>Text key of the line about it.</summary>
    [JsonPropertyName("previewText")]
    public string PreviewText { get; init; } = "";
}

/// <summary>A part of a category, which lists entries.</summary>
/// <param name="Id">Its id.</param>
/// <param name="HumanId">Its name in the game's data.</param>
/// <param name="Entries">The entries, in order.</param>
public sealed record CodexSubcategory(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("humanId")] string HumanId,
    [property: JsonPropertyName("entries")] IReadOnlyList<CodexEntry> Entries)
{
    /// <summary>Same as <see cref="HumanId"/>.</summary>
    [JsonPropertyName("name")]
    public string Name => HumanId;

    /// <summary>Text key of the title.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = "";

    /// <summary>Text key of the line about it; empty for none.</summary>
    [JsonPropertyName("previewText")]
    public string PreviewText { get; init; } = "";
}

/// <summary>An entry of the Codex. A player can open it once any of its texts is unlocked.</summary>
/// <param name="Id">The entry's id.</param>
/// <param name="HumanId">The entry's name in the game's data.</param>
/// <param name="ImageAssetId">Asset id of its picture.</param>
/// <param name="SecondaryImageAssetId">Asset id of its second picture.</param>
/// <param name="MediaAssetIds">Asset ids of the pictures and films in it.</param>
/// <param name="RelatedEntries">Ids of the entries it points to.</param>
/// <param name="Blocks">Its paragraphs, in order.</param>
public sealed record CodexEntry(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("humanId")] string HumanId,
    [property: JsonPropertyName("imageAssetId")] long ImageAssetId,
    [property: JsonPropertyName("secondaryImageAssetId")] long SecondaryImageAssetId,
    [property: JsonPropertyName("mediaAssetIds")] IReadOnlyList<long> MediaAssetIds,
    [property: JsonPropertyName("relatedEntries")] IReadOnlyList<int> RelatedEntries,
    [property: JsonPropertyName("blocks")] IReadOnlyList<CodexBlock> Blocks)
{
    /// <summary>Same as <see cref="HumanId"/>.</summary>
    [JsonPropertyName("name")]
    public string Name => HumanId;

    /// <summary>Text key of the title.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = "";

    /// <summary>Text key of the line about it.</summary>
    [JsonPropertyName("previewText")]
    public string PreviewText { get; init; } = "";

    /// <summary>Same as <see cref="PreviewText"/> in every known entry.</summary>
    [JsonPropertyName("quote")]
    public string Quote => PreviewText;
}

/// <summary>A paragraph of an entry.</summary>
/// <param name="Id">The paragraph's id.</param>
/// <param name="TextEntries">Its texts, in order; the client shows the unlocked ones.</param>
public sealed record CodexBlock(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("textEntries")] IReadOnlyList<CodexText> TextEntries);

/// <summary>A text of the Codex: what players unlock.</summary>
/// <param name="Id">The text's id, unique over the whole Codex.</param>
public sealed record CodexText([property: JsonPropertyName("id")] int Id)
{
    /// <summary>Text key of its words.</summary>
    [JsonPropertyName("text")]
    public string Text { get; init; } = "";

    /// <summary>What a player has to do in a raid for it.</summary>
    [JsonPropertyName("unlockObjective")]
    public CodexUnlockObjective UnlockObjective { get; init; } = CodexUnlockObjective.None;

    /// <summary>The quest that unlocks it.</summary>
    [JsonPropertyName("unlockQuest")]
    public CodexUnlockQuest UnlockQuest { get; init; } = CodexUnlockQuest.None;
}

/// <summary>What a player has to do once in a raid to unlock a text.</summary>
/// <param name="Type">What to do, see <see cref="CodexObjectiveTypes"/>; empty for nothing.</param>
/// <param name="Parameters">What to do it with, and where.</param>
public sealed record CodexUnlockObjective(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("parameters")] IReadOnlyList<QuestObjectiveParameter> Parameters)
{
    /// <summary>Raids don't unlock the text.</summary>
    public static CodexUnlockObjective None { get; } = new("", []);
}

/// <summary>What unlocks texts of the Codex in raids. Each counts at once, whatever becomes of the raider afterwards.</summary>
public static class CodexObjectiveTypes
{
    /// <summary>Hurting an ARC of a type, or a raider of another squad.</summary>
    public const string Damage = "Damage";

    /// <summary>Leaving a raid alive.</summary>
    public const string Extract = "Extract";

    /// <summary>Using something.</summary>
    public const string Interact = "Interact";

    /// <summary>Destroying an ARC of a type.</summary>
    public const string KillEnemy = "KillEnemy";

    /// <summary>Having an item.</summary>
    public const string Obtain = "Obtain";

    /// <summary>Pinging something, or answering a ping on it.</summary>
    public const string Ping = "Ping";

    /// <summary>Being hurt by an ARC of a type.</summary>
    public const string ReceiveDamage = "ReceiveDamage";

    /// <summary>Using an item. The game itself has nothing that follows it.</summary>
    public const string Use = "Use";

    /// <summary>Being in an area.</summary>
    public const string VisitPoi = "VisitPOI";
}

/// <summary>The quest that unlocks a text of the Codex.</summary>
/// <param name="QuestId">The quest; zero for none.</param>
/// <param name="UnlockOn">What the player has to do with it, see <see cref="CodexQuestSteps"/>.</param>
public sealed record CodexUnlockQuest(
    [property: JsonPropertyName("questId")] int QuestId,
    [property: JsonPropertyName("unlockOn")] string UnlockOn)
{
    /// <summary>No quest unlocks the text.</summary>
    public static CodexUnlockQuest None { get; } = new(0, CodexQuestSteps.Complete);
}

/// <summary>Values of <see cref="CodexUnlockQuest.UnlockOn"/>.</summary>
public static class CodexQuestSteps
{
    /// <summary>Accepting the quest unlocks the text.</summary>
    public const string Accept = "ACCEPT";

    /// <summary>Completing the quest unlocks the text.</summary>
    public const string Complete = "COMPLETE";
}

/// <summary>
/// Response of <c>GET /v1/pioneer/codex/entries/list</c>: every text of the Codex. Raids follow only the texts a player's list has
/// as locked.
/// </summary>
public sealed record CodexEntriesResponse([property: JsonPropertyName("entries")] IReadOnlyList<CodexTextState> Entries);

/// <summary>Whether a player has unlocked a text of the Codex.</summary>
/// <param name="EntryAssetId">The text (<see cref="CodexText.Id"/>).</param>
/// <param name="Unlocked">Whether they have.</param>
public sealed record CodexTextState(
    [property: JsonPropertyName("entryAssetId")] long EntryAssetId,
    [property: JsonPropertyName("unlocked")] bool Unlocked);
