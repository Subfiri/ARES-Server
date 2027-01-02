using System.Text.Json.Serialization;

namespace Ares.Host.Services.Inventory;

/// <summary>What a player has of the Expeditions.</summary>
/// <param name="Departed">How many they departed with.</param>
/// <param name="Tier">How many of them in a row, up to the last buff there is: the buff they have while it lasts.</param>
/// <param name="SkillPoints">The skill points they got for what they had.</param>
/// <param name="DepartedAt">When the last one departed, in Unix seconds: the end of its window.</param>
public sealed record PlayerExpeditions(int Departed, int Tier, int SkillPoints, long DepartedAt)
{
    internal static PlayerExpeditions None { get; } = new(0, 0, 0, 0);

    /// <summary>The window of the content the last one departed with; zero for none, as when the Expeditions were on by hand.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long DepartedWindow { get; init; }

    /// <summary>The Expedition they leave with next; null until they signed up.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ExpeditionSignUp? SignedUp { get; init; }
}

/// <summary>A player's place in an Expedition.</summary>
/// <param name="ProjectId">The caravan they built.</param>
/// <param name="WindowId">The window they signed up in, at whose end they leave.</param>
public sealed record ExpeditionSignUp(int ProjectId, long WindowId);
