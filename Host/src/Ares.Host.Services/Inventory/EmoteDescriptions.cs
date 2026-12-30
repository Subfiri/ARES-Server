using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// The menu descriptions of the game's emotes: each emote is unique, non-stackable and has base asset id 0, with no slots,
/// group, sale, recycling or upgrade.
/// </summary>
internal static class EmoteDescriptions
{
    private const string ExpressionItemTypeTagPrefix = "CharacterExpression.ItemType";

    /// <summary>The description of every emote of <paramref name="emotes"/>, ordered by technical name.</summary>
    public static IEnumerable<ItemDescription> Of(EmoteCatalog emotes)
    {
        ArgumentNullException.ThrowIfNull(emotes);
        return emotes.All.Select(Description);
    }

    private static ItemDescription Description(EmoteDefinition emote) => new(emote.AssetId, EmoteProtocol.ItemType, 1, Stackable: false, Unique: true,
        [.. emote.Tags.Where(tag => !tag.StartsWith(ExpressionItemTypeTagPrefix, StringComparison.Ordinal)).Append(ItemDataRules.UniqueTag).Distinct().Order(StringComparer.Ordinal)], [])
    {
        BaseGameAssetId = 0,
    };
}
