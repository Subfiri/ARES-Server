using Ares.Common.Game.Content;

namespace Ares.Host.Services.Inventory;

internal sealed partial class InventoryFit
{
    // What of Scrappy the content does not know.
    private PlayerSetAside Unknown(PlayerScrappy? scrappy) => scrappy is null ? new PlayerSetAside() : new PlayerSetAside
    {
        ScrappyLevels = _catalog.Scrappy.Levels.Contains(scrappy.Level) ? [] : [new PlayerScrappyLevel(scrappy.Level, scrappy.Below, StandIn(scrappy))],
        ScrappyFinds = [.. scrappy.Finds.Where(find => !_catalog.Scrappy.IsFind(find.OfferId))],
        ScrappyFood = [.. scrappy.Food.Where(food => !_catalog.Scrappy.IsFood(food.OfferId))],
    };

    // Where Scrappy is while the content does not know his level: at the highest it has of those below, or else at its first.
    private long StandIn(PlayerScrappy scrappy) => _catalog.Scrappy.Levels.LastOrDefault(scrappy.Below.Contains, _catalog.Scrappy.Levels[0]);

    // Scrappy without what the content does not know.
    private PlayerScrappy Known(PlayerScrappy scrappy)
    {
        ScrappyContent content = _catalog.Scrappy;
        PlayerScrappy known = scrappy with
        {
            Finds = [.. scrappy.Finds.Where(find => content.IsFind(find.OfferId))],
            Food = [.. scrappy.Food.Where(food => content.IsFood(food.OfferId))],
        };
        return content.Levels.Contains(scrappy.Level) ? known : known.At(content, StandIn(scrappy));
    }

    // Scrappy with what of him was set aside and is known by now, and what that is. While his level is still unknown, a level below it can be known
    // again. He keeps a higher level he reached since, but not one he only got for want of his own.
    private (PlayerScrappy? Scrappy, PlayerSetAside Returned) WithReturned(PlayerScrappy? scrappy, PlayerSetAside aside)
    {
        if (scrappy is null)
        {
            return (null, new PlayerSetAside());
        }

        ScrappyContent content = _catalog.Scrappy;
        PlayerSetAside returned = new()
        {
            ScrappyLevels = [.. aside.ScrappyLevels.Where(own => content.Levels.Contains(own.Level))],
            ScrappyFinds = [.. aside.ScrappyFinds.Where(find => content.IsFind(find.OfferId))],
            ScrappyFood = [.. aside.ScrappyFood.Where(food => content.IsFood(food.OfferId) && scrappy.Food.All(other => other.Id != food.Id))],
        };
        HashSet<long> had = [.. aside.ScrappyLevels.SelectMany(own => own.Below.Append(own.Level))];
        if (aside.ScrappyLevels.All(own => own.StandIn != scrappy.Level))
        {
            had.Add(scrappy.Level);
        }

        long level = content.Levels.LastOrDefault(had.Contains, scrappy.Level);
        if (returned.Count == 0 && level == scrappy.Level)
        {
            return (scrappy, returned);
        }

        return (scrappy.At(content, level) with
        {
            Finds =
            [
                .. scrappy.Finds.Concat(returned.ScrappyFinds).GroupBy(find => find.OfferId)
                    .Select(same => new ScrappyFind(same.Key, same.Sum(find => find.Rounds), same.Min(find => find.FoundAt))).OrderBy(find => find.FoundAt),
            ],
            Food = [.. scrappy.Food.Concat(returned.ScrappyFood).OrderBy(food => food.FedAt)],
        }, returned);
    }
}
