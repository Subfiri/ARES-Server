using System.Text.Json.Serialization;
using Ares.Common.Game.Content;

namespace Ares.Host.Services.Inventory;

/// <summary>The player's Scrappy: his level, and what waits to be collected or eaten.</summary>
/// <param name="Level">Asset id of his level's item. His identity in the inventory stays the same across upgrades.</param>
/// <param name="Finds">What he gathered since the player last collected, one entry per kind of find.</param>
/// <param name="Food">What the player fed him, oldest first: still waiting, or eaten and not collected yet.</param>
public sealed record PlayerScrappy(long Level, IReadOnlyList<ScrappyFind> Finds, IReadOnlyList<ScrappyFood> Food)
{
    /// <summary>The levels below his when the content last had it, the first one first. They tell where he belongs once it has not.</summary>
    [JsonInclude]
    public IReadOnlyList<long> Below { get; private init; } = [];

    /// <summary>Scrappy at <paramref name="level"/> of the content; the same one when he is there already.</summary>
    internal PlayerScrappy At(ScrappyContent content, long level)
    {
        long[] below = [.. content.Levels.TakeWhile(other => other != level)];
        return Level == level && Below.SequenceEqual(below) ? this : this with { Level = level, Below = below };
    }
}

/// <summary>A find Scrappy keeps for the player.</summary>
/// <param name="OfferId">The find of the content.</param>
/// <param name="Rounds">How many raids gave it.</param>
/// <param name="FoundAt">Unix seconds at which the first of them ended.</param>
public sealed record ScrappyFind(long OfferId, int Rounds, long FoundAt);

/// <summary>One piece of food given to Scrappy.</summary>
/// <param name="Id">Its own id (a GUID), since several pieces of the same food can wait.</param>
/// <param name="OfferId">The food of the content.</param>
/// <param name="FedAt">Unix seconds at which the player gave it.</param>
/// <param name="Eaten">Whether he ate it, so what it brought can be collected.</param>
public sealed record ScrappyFood(string Id, long OfferId, long FedAt, bool Eaten);
