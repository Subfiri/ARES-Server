using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Content;

/// <summary>
/// Scrappy, the rooster who gathers materials while his owner is in a raid (<see cref="AresContent.ScrappyFile"/>). Each of his
/// levels is an item of its own that upgrades into the next. A raid gives one find: the longest of his level the player stayed
/// for, which also depends on whether they extracted. He keeps the finds of a few raids until the player collects them.
/// Food the player queues is eaten one a raid and gives more, with an extra item drawn for each piece.
/// </summary>
public sealed class ScrappyContent
{
    /// <summary>The offer type the game's screens recognize finds and food by.</summary>
    private const string OfferType = "RoundCrafting";

    private const long SecondsPerMinute = 60;

    private readonly Dictionary<long, IReadOnlyList<ScrappyFindRow>> _finds;
    private readonly Dictionary<long, OfferDescription> _offers;
    private readonly Dictionary<long, IReadOnlyList<ScrappyExtraRow>> _foods;

    internal ScrappyContent(ScrappyDocument file, Func<string, AresContentException> invalid)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(invalid);
        if (file.StoredRounds <= 0 || file.FoodQueue < 0)
        {
            throw invalid("storedRounds must be positive, and foodQueue zero or more");
        }

        if (file.Levels is null || file.Levels.Count == 0 || file.Levels.Any(level => level is null)
            || file.Levels.DistinctBy(level => level.GameAssetId).Count() != file.Levels.Count)
        {
            throw invalid("levels must list at least one level, each another item");
        }

        if (file.Foods is null || file.Foods.Any(food => food is null))
        {
            throw invalid("foods must be an array without null entries");
        }

        if (file.Levels.SelectMany(level => level.UpgradeCost).Concat(file.Levels.SelectMany(level => level.Finds).SelectMany(find => find.Items))
                .Concat(file.Foods.SelectMany(food => food.Items)).Any(item => item.Amount <= 0)
            || file.Levels.SkipLast(1).Any(level => level.UpgradeCost.Count == 0) || file.Levels[^1].UpgradeCost.Count > 0)
        {
            throw invalid("amounts must be positive, and every level but the last needs an upgradeCost");
        }

        if (file.Levels.SelectMany(level => level.Finds).Any(find => find.Minutes < 0) || file.Foods.Any(food => food.Minutes < 0))
        {
            throw invalid("minutes must be zero or more");
        }

        if (file.Foods.SelectMany(food => food.Extras ?? []).Any(extra => extra.Amount <= 0 || !(extra.Weight > 0) || !double.IsFinite(extra.Weight)))
        {
            throw invalid("the extras of a food need a positive amount and weight");
        }

        if (file.Levels.Any(level => level.Finds.DistinctBy(find => (find.Minutes, find.Extracted)).Count() != level.Finds.Count))
        {
            throw invalid("a level must have one find for the same minutes and extracted");
        }

        StoredRounds = file.StoredRounds;
        FoodQueue = file.FoodQueue;
        Levels = [.. file.Levels.Select(level => level.GameAssetId)];
        Definitions = [.. file.Levels.Select((level, index) => Definition(level, Levels[0], index, index + 1 < file.Levels.Count ? file.Levels[index + 1].GameAssetId : null))];
        _finds = file.Levels.ToDictionary(level => level.GameAssetId, IReadOnlyList<ScrappyFindRow> (level) => [.. level.Finds.OrderByDescending(find => find.Minutes)]);
        Offers =
        [
            .. file.Levels.SelectMany((level, index) => level.Finds.Select(find => Offer(find.OfferId, $"Scrappy {index + 1}, {find.Minutes} minutes{(find.Extracted ? ", extracted" : "")}",
                level.GameAssetId, 0, find.Minutes, [], find.Items))),
            .. file.Foods.Select((food, index) => Offer(food.OfferId, food.Title, Levels[0], index + 1, food.Minutes, [new ItemAssetAmount(food.Food, 1)], food.Items)),
        ];
        if (Offers.GroupBy(offer => offer.OfferId).FirstOrDefault(group => group.Count() > 1) is { } repeated)
        {
            throw invalid($"lists offer {repeated.Key} twice");
        }

        _offers = Offers.ToDictionary(offer => offer.OfferId);
        _foods = file.Foods.ToDictionary(food => food.OfferId, food => food.Extras ?? []);
    }

    /// <summary>How many raids of finds Scrappy keeps; then he gathers nothing until the player collects.</summary>
    public int StoredRounds { get; }

    /// <summary>How much food can wait to be eaten.</summary>
    public int FoodQueue { get; }

    /// <summary>The item of each level, in order.</summary>
    public IReadOnlyList<long> Levels { get; }

    /// <summary>The definition of each level, with the upgrade into the next.</summary>
    public IReadOnlyList<ItemDescription> Definitions { get; }

    /// <summary>Every find and food as an offer, the way the game reads them.</summary>
    public IReadOnlyList<OfferDescription> Offers { get; }

    /// <summary>Whether <paramref name="offerId"/> feeds Scrappy.</summary>
    public bool IsFood(long offerId) => _foods.ContainsKey(offerId);

    /// <summary>Every item the food <paramref name="offerId"/> can bring as its extra; none for a find.</summary>
    public IEnumerable<long> Extras(long offerId) => _foods.GetValueOrDefault(offerId, []).Select(extra => extra.GameAssetId);

    /// <summary>
    /// The extra item one eaten piece of food brings, drawn by the weights; null for food without extras. The same piece always
    /// brings the same, so asking again after a full stash changes nothing.
    /// </summary>
    /// <param name="offerId">The food.</param>
    /// <param name="piece">The id of the piece.</param>
    public ItemAssetAmount? Extra(long offerId, string piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        IReadOnlyList<ScrappyExtraRow> extras = _foods[offerId];
        if (extras.Count == 0)
        {
            return null;
        }

        double share = BinaryPrimitives.ReadUInt64LittleEndian(SHA256.HashData(Encoding.UTF8.GetBytes(piece))) / Math.Pow(2, 64);
        double left = share * extras.Sum(extra => extra.Weight);
        ScrappyExtraRow drawn = extras.FirstOrDefault(extra => (left -= extra.Weight) < 0) ?? extras[^1];
        return new ItemAssetAmount(drawn.GameAssetId, drawn.Amount);
    }

    /// <summary>Whether <paramref name="offerId"/> is something Scrappy finds in a raid; players cannot buy it.</summary>
    public bool IsFind(long offerId) => _offers.ContainsKey(offerId) && !IsFood(offerId);

    /// <summary>The offer of a find or food.</summary>
    public OfferDescription Offer(long offerId) => _offers[offerId];

    /// <summary>The offer Scrappy at <paramref name="level"/> finds in a raid the player was in for <paramref name="seconds"/>; null when it was too short.</summary>
    public long? Find(long level, double seconds, bool extracted) =>
        !double.IsFinite(seconds) || seconds < 0
            ? null
            : _finds[level].FirstOrDefault(find => find.Extracted == extracted && seconds >= find.Minutes * SecondsPerMinute)?.OfferId;

    // Every level names the first as its base item.
    private static ItemDescription Definition(ScrappyLevelRow level, long first, int index, long? next) =>
        new(level.GameAssetId, "Generator", MaxAmount: 1, Stackable: false, Unique: false, ["Online.Release.Base"], [])
        {
            BaseGameAssetId = first,
            QualityLevel = index,
            SlotConfig = new NoItemSlots(),
            Upgrade = next is { } asset ? new ItemUpgradeDescription(asset,
                new OfferCostPackage([.. level.UpgradeCost.Select(price => new OfferCostItem(price.GameAssetId, price.Amount, 1.0))]),
                new ItemAmountsOfferCost(level.UpgradeCost), new ItemUpgradeRequirements([], [])) : null,
        };

    private static OfferDescription Offer(long offerId, string title, long owner, int order, int minutes, IReadOnlyList<ItemAssetAmount> cost, IReadOnlyList<ItemAssetAmount> items) =>
        new WorkshopOfferRow(offerId, title, order, cost, items).Description(owner, OfferType) with { DurationInSeconds = minutes * SecondsPerMinute };
}

/// <summary><c>scrappy.json</c>: what Scrappy gathers and eats.</summary>
/// <param name="StoredRounds">Raids of finds he keeps until the player collects them.</param>
/// <param name="FoodQueue">Food that can wait to be eaten.</param>
/// <param name="Levels">His levels, in order.</param>
/// <param name="Foods">What he eats.</param>
internal sealed record ScrappyDocument(
    [property: JsonPropertyName("storedRounds")] int StoredRounds,
    [property: JsonPropertyName("foodQueue")] int FoodQueue,
    [property: JsonPropertyName("levels")] IReadOnlyList<ScrappyLevelRow> Levels,
    [property: JsonPropertyName("foods")] IReadOnlyList<ScrappyFoodRow> Foods);

/// <summary>One level of Scrappy.</summary>
/// <param name="GameAssetId">The level's item.</param>
/// <param name="UpgradeCost">Price of the next level; empty for the last.</param>
/// <param name="Finds">What a raid gives.</param>
internal sealed record ScrappyLevelRow(
    [property: JsonPropertyName("gameAssetId")] long GameAssetId,
    [property: JsonPropertyName("upgradeCost")] IReadOnlyList<ItemAssetAmount> UpgradeCost,
    [property: JsonPropertyName("finds")] IReadOnlyList<ScrappyFindRow> Finds);

/// <summary>What one raid gives.</summary>
/// <param name="OfferId">The game's id of the find.</param>
/// <param name="Minutes">How long the player must have been in the raid.</param>
/// <param name="Extracted">Whether it is for raids the player extracted from, or for the others.</param>
/// <param name="Items">What he brings.</param>
internal sealed record ScrappyFindRow(
    [property: JsonPropertyName("offerId")] long OfferId,
    [property: JsonPropertyName("minutes")] int Minutes,
    [property: JsonPropertyName("extracted")] bool Extracted,
    [property: JsonPropertyName("items")] IReadOnlyList<ItemAssetAmount> Items);

/// <summary>Something Scrappy eats.</summary>
/// <param name="OfferId">The game's id of the food.</param>
/// <param name="Title">Internal title.</param>
/// <param name="Minutes">How long the player must be in a raid for him to eat it.</param>
/// <param name="Food">The item he eats, one at a time.</param>
/// <param name="Items">What he brings for it.</param>
/// <param name="Extras">What else he may bring for it, one of them each time; null for nothing.</param>
internal sealed record ScrappyFoodRow(
    [property: JsonPropertyName("offerId")] long OfferId,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("minutes")] int Minutes,
    [property: JsonPropertyName("food")] long Food,
    [property: JsonPropertyName("items")] IReadOnlyList<ItemAssetAmount> Items,
    [property: JsonPropertyName("extras")] IReadOnlyList<ScrappyExtraRow>? Extras = null);

/// <summary>An extra item food can bring.</summary>
/// <param name="GameAssetId">The item.</param>
/// <param name="Amount">How many of it.</param>
/// <param name="Weight">How likely it is next to the food's other extras.</param>
internal sealed record ScrappyExtraRow(
    [property: JsonPropertyName("gameAssetId")] long GameAssetId,
    [property: JsonPropertyName("amount")] long Amount,
    [property: JsonPropertyName("weight")] double Weight);
