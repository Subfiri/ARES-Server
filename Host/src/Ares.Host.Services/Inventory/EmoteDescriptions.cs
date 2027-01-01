using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// The menu descriptions of the game's emotes and of the items of the expression tree that holds the wheels: one of each,
/// with base asset id 0 and no group, sale, recycling or upgrade. An emote is unique and has no slots. The root and the
/// wheels hold their slots in a fixed structure; a wheel slot requires its wheel, an action slot takes an emote or none.
/// </summary>
internal static class EmoteDescriptions
{
    private const string ExpressionItemTypeTagPrefix = "CharacterExpression.";

    /// <summary>The description of every emote of <paramref name="emotes"/>, then of every item of the expression tree, each ordered by technical name.</summary>
    public static IEnumerable<ItemDescription> Of(EmoteCatalog emotes) => emotes.All.Select(Description).Concat(emotes.Expressions.Select(Description));

    private static ItemDescription Description(EmoteDefinition emote) =>
        new(emote.AssetId, EmoteProtocol.ItemType, 1, Stackable: false, Unique: true, Tags(emote.Tags.Append(ItemDataRules.UniqueTag)), []);

    private static ItemDescription Description(ExpressionItem item) =>
        new(item.AssetId, EmoteProtocol.StructureItemType, 1, Stackable: false, item.Tags.Contains(ItemDataRules.UniqueTag), Tags(item.Tags), [])
        {
            SlotConfig = item.Kind is ExpressionItemKind.Root or ExpressionItemKind.Wheel ? new StructuralItemSlots(item.Children)
                : new SingleItemSlot(item.Children, IsRequired: item.Kind == ExpressionItemKind.WheelSlot, item.DefaultChild ?? 0),
        };

    private static string[] Tags(IEnumerable<string> tags) =>
        [.. tags.Where(tag => !tag.StartsWith(ExpressionItemTypeTagPrefix, StringComparison.Ordinal)).Distinct().Order(StringComparer.Ordinal)];
}
