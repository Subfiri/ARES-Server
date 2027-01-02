using System.Text.Json.Serialization;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Expeditions;

/// <summary>
/// The Expeditions (<see cref="AresContent.ExpeditionsFile"/>): who can go, when they depart, and what a departure gives and takes. The caravans
/// are projects of the type <see cref="ProjectTypes.Expedition"/>.
/// </summary>
public sealed class ExpeditionContent
{
    internal ExpeditionContent(ExpeditionsDocument file, Func<string, AresContentException> invalid)
    {
        (Currencies, Level, UnlockItem, SkillPoints, Buffs, Takes) = (file.Currencies, file.Level, file.UnlockItem, file.SkillPoints, file.Buffs, file.Takes);
        Windows = [.. file.Windows.OrderBy(window => window.EndAt)];
        if (Level < 1)
        {
            throw invalid("needs a level from 1");
        }

        if (UnlockItem is not { Unique: true, Stackable: false, MaxAmount: 1, SlotConfig: null })
        {
            throw invalid("needs an unlockItem that is unique, not stackable, at most 1 and without slots");
        }

        if (Windows.Any(window => window.Id is < 1 or > MaximumWindow || window.StartAt >= window.EndAt) || Windows.DistinctBy(window => window.Id).Count() != Windows.Count
            || Windows.Zip(Windows.Skip(1)).Any(windows => windows.Second.StartAt < windows.First.EndAt))
        {
            throw invalid($"needs windows with different ids from 1 to {MaximumWindow}, which end after they start and never overlap");
        }

        if (SkillPoints.Worth < 1 || SkillPoints.Most < 0 || SkillPoints.MostInAll < 0)
        {
            throw invalid("needs skillPoints with a worth from 1, and most and mostInAll from 0");
        }

        if (Buffs.Any(buff => buff is not { Experience: >= 1 and <= ExpeditionBuff.Most, Repair: >= 1 and <= ExpeditionBuff.Most, Scrappy: >= 1 and <= ExpeditionBuff.Most }))
        {
            throw invalid($"needs buffs with factors from 1 to {ExpeditionBuff.Most}");
        }
    }

    /// <summary>The highest id a window can have; Host names windows of its own above it.</summary>
    public const long MaximumWindow = 999_999;

    /// <summary>Technical names of the currencies only Expeditions give.</summary>
    public IReadOnlyList<string> Currencies { get; }

    /// <summary>The player level that opens the Expeditions, for good.</summary>
    public int Level { get; }

    /// <summary>The item by which the game opens them.</summary>
    public ItemDescription UnlockItem { get; }

    /// <summary>When players sign up, in order.</summary>
    public IReadOnlyList<ExpeditionSeason> Windows { get; }

    /// <summary>The skill points a departure gives for what the player had.</summary>
    public ExpeditionSkillPoints SkillPoints { get; }

    /// <summary>The buffs: the first one for a departure, the next ones for as many in a row.</summary>
    public IReadOnlyList<ExpeditionBuff> Buffs { get; }

    /// <summary>What a departure takes of the things whose fate is not known.</summary>
    public ExpeditionTakes Takes { get; }
}

/// <summary>A window to sign up for an Expedition, which departs at its end.</summary>
/// <param name="Id">Its id.</param>
/// <param name="StartAt">When it opens, in Unix seconds.</param>
/// <param name="EndAt">When it closes and the Expedition departs, in Unix seconds.</param>
public sealed record ExpeditionSeason(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("startAt")] long StartAt,
    [property: JsonPropertyName("endAt")] long EndAt);

/// <summary>The skill points for what a player had when they departed.</summary>
/// <param name="Worth">The coins each point takes.</param>
/// <param name="Most">The most points one departure gives.</param>
/// <param name="MostInAll">The most points all departures of a player give.</param>
public sealed record ExpeditionSkillPoints(
    [property: JsonPropertyName("worth")] long Worth,
    [property: JsonPropertyName("most")] int Most,
    [property: JsonPropertyName("mostInAll")] int MostInAll);

/// <summary>What a player has more of after departing, as factors.</summary>
/// <param name="Experience">Of the experience of a raid.</param>
/// <param name="Repair">What it has above 1 is added to the durability a repair restores.</param>
/// <param name="Scrappy">Of what Scrappy gathers.</param>
public sealed record ExpeditionBuff(
    [property: JsonPropertyName("experience")] double Experience,
    [property: JsonPropertyName("repair")] double Repair,
    [property: JsonPropertyName("scrappy")] double Scrappy)
{
    internal const int Most = 100;

    /// <summary>The factors by what they are for, as the game gets them.</summary>
    public IReadOnlyList<BonusEffect> Effects =>
        [new(BonusEffectKinds.Experience, Experience), new(BonusEffectKinds.Repair, Repair), new(BonusEffectKinds.Gathering, Scrappy)];
}

/// <summary>What a departure takes of the things whose fate is not known from the official game.</summary>
/// <param name="Currencies">The currencies it takes, by asset id.</param>
/// <param name="BonusStash">The Bonus stash goes back to its first size.</param>
/// <param name="Outpost">The Outpost goes, with the items on its furniture.</param>
/// <param name="LimitedOffers">What the player bought of limited offers is forgotten, so they can buy them again.</param>
public sealed record ExpeditionTakes(
    [property: JsonPropertyName("currencies")] IReadOnlyList<long> Currencies,
    [property: JsonPropertyName("bonusStash")] bool BonusStash,
    [property: JsonPropertyName("outpost")] bool Outpost,
    [property: JsonPropertyName("limitedOffers")] bool LimitedOffers);

/// <summary>The Expeditions file.</summary>
internal sealed record ExpeditionsDocument(
    [property: JsonPropertyName("currencies")] IReadOnlyList<string> Currencies,
    [property: JsonPropertyName("level")] int Level,
    [property: JsonPropertyName("unlockItem")] ItemDescription UnlockItem,
    [property: JsonPropertyName("windows")] IReadOnlyList<ExpeditionSeason> Windows,
    [property: JsonPropertyName("skillPoints")] ExpeditionSkillPoints SkillPoints,
    [property: JsonPropertyName("buffs")] IReadOnlyList<ExpeditionBuff> Buffs,
    [property: JsonPropertyName("takes")] ExpeditionTakes Takes);
