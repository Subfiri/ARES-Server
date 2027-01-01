using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Testing;

/// <summary>A small Outpost for tests.</summary>
public static class TestOutpost
{
    /// <summary>The first room: two slots for <see cref="Chair"/>, <see cref="Table"/> and the fittings, and a door.</summary>
    public const long Hall = 4_100_001;

    /// <summary>A room to build at the door, with one slot.</summary>
    public const long Attic = 4_100_002;

    /// <summary>A chair without slots.</summary>
    public const long Chair = 4_100_003;

    /// <summary>A table with a slot for a chair or a table.</summary>
    public const long Table = 4_100_004;

    /// <summary>The item that counts the rooms.</summary>
    public const long Rooms = 4_100_005;

    /// <summary>Who sells the move.</summary>
    public const long Seller = 4_100_006;

    /// <summary>The offer that moves a player in. The hall has a table in its first slot, and a chair on it.</summary>
    public const long MoveIn = 4_100_010;

    /// <summary>A shelf with two slots for items, which goes where a table goes.</summary>
    public const long Shelf = 4_100_009;

    private const long Display = 4_100_011;
    private const long Place = 4_100_007;
    private const long Door = 4_100_008;

    /// <summary>The offer that moves a player in.</summary>
    /// <param name="rewards">What it gives.</param>
    public static OfferDescription Move(params IReadOnlyList<OfferRewardedItem> rewards) => new(MoveIn, "NPC", "Move", "", Seller, 0, true, [], new OfferCostPackage([]),
        new ItemAmountsOfferCost([]), new OfferRewardPackage(rewards), 0, OfferDescription.NoDate, OfferDescription.NoDate, new OfferLimit(0, 0));

    /// <summary>What <see cref="Move"/> gives in the small Outpost.</summary>
    public static IReadOnlyList<OfferRewardedItem> First { get; } =
    [
        Reward(Hall, "", "table", "", ""), Reward(Rooms), Reward(Table, "table", "chair"), Reward(Chair, "chair"),
    ];

    /// <summary>A reward of one item.</summary>
    /// <param name="asset">The item.</param>
    /// <param name="name">What slots call it.</param>
    /// <param name="slots">What its slots hold.</param>
    public static OfferRewardedItem Reward(long asset, string name = "", params IReadOnlyList<string> slots) => new(asset, 1, 1.0, slots, name, 0, HideInUi: false);

    /// <summary>Replaces the Outpost of a content folder.</summary>
    /// <param name="directory">The content folder.</param>
    /// <param name="fittings">The stations and levels of Scrappy the slots take too.</param>
    /// <param name="project">The project that comes before it.</param>
    /// <param name="levels">Its levels; one without rewards when there are none.</param>
    /// <param name="offers">What it sells.</param>
    /// <param name="moveIn">The offer that moves a player in.</param>
    /// <param name="displayed">The items a shelf takes.</param>
    public static void Write(string directory, IReadOnlyList<long>? fittings = null, int project = 0, IReadOnlyList<OutpostLevel>? levels = null,
        IReadOnlyList<object>? offers = null, OfferDescription? moveIn = null, IReadOnlyList<long>? displayed = null)
    {
        File.WriteAllText(Path.Combine(directory, AresContent.OutpostFile), JsonSerializer.Serialize(new
        {
            project,
            levelGroup = 77,
            roomCounter = Rooms,
            levels = levels ?? [new OutpostLevel(1, [])],
            moveIn = moveIn ?? Move(First),
            definitions = new[]
            {
                new ItemDescription(Seller, "OnlineItem", 1, Stackable: false, Unique: false, [], []),
                Piece(Hall, OutpostItemTypes.Room, Place, Place, Door), Piece(Attic, OutpostItemTypes.Room, Place),
                Piece(Chair, OutpostItemTypes.Furniture), Piece(Table, OutpostItemTypes.Furniture, Place),
                Piece(Shelf, OutpostItemTypes.Furniture, Display, Display),
                Slot(Place, [Chair, Table, Shelf, .. fittings ?? []]), Slot(Door, [Attic]), Slot(Display, displayed ?? []),
            },
        }));
        File.WriteAllText(Path.Combine(directory, AresContent.OutpostOffersFile), JsonSerializer.Serialize(new[] { new { owner = Seller, name = "Outpost", offerType = "Chamber", offers = offers ?? [] } }));
    }

    private static ItemDescription Piece(long asset, string type, params IReadOnlyList<long> slots) =>
        new(asset, type, 1, Stackable: false, Unique: false, [], []) { SlotConfig = new StructuralItemSlots(slots) };

    private static ItemDescription Slot(long asset, IReadOnlyList<long> allowed) =>
        new(asset, OutpostItemTypes.Slot, 1, Stackable: false, Unique: false, [], []) { SlotConfig = new SingleItemSlot(allowed, false, 0) };
}
