using System.Globalization;
using Ares.Common.Game.Skills;
using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Inventory;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// The skill tree as Host serves it. The client reads a player's skills and points from their inventory: it holds one item
/// per unlocked skill, whose amount is the rank, and the skill points left to spend. Neither is stored: both follow from
/// the player's level and ranks.
/// </summary>
public sealed class SkillCatalog
{
    private readonly CharacterSkillCatalog _skills;
    private readonly ItemDefinition _points;

    /// <summary>Builds the catalogue.</summary>
    /// <param name="tree">The skill tree.</param>
    /// <param name="data">The game data: the skills and the skill points item.</param>
    /// <param name="resetCoins">Coins a reset costs per point spent.</param>
    public SkillCatalog(SkillTree tree, GameDataSet data, long resetCoins)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegative(resetCoins);
        Tree = tree;
        ResetCoins = resetCoins;
        _skills = data.Skills;
        _points = data.Names.SkillPoints;
    }

    /// <summary>The skill tree.</summary>
    public SkillTree Tree { get; }

    /// <summary>Coins a reset costs per point spent.</summary>
    public long ResetCoins { get; }

    /// <summary>What reaching a level gives: its skill points, which the client lists among the level's rewards.</summary>
    internal OfferRewardPackage LevelReward => new(Tree.PointsPerLevel == 0 ? []
        : [new OfferRewardedItem(_points.AssetId, Tree.PointsPerLevel, OwnedItem.FullDurability, [], "", 0, HideInUi: false)]);

    /// <summary>The definitions of the skill points item and of each skill of the tree.</summary>
    internal IReadOnlyList<ItemDescription> Descriptions =>
    [
        new(_points.AssetId, _points.ItemType, _points.MaxStack, _points.Stackable, _points.Unique, [.. _points.DescriptionTags], []) { BaseGameAssetId = _points.AssetId },
        .. Tree.Table.Nodes.Select(node =>
            new ItemDescription(node.CharacterSkillId, CharacterSkillItem.ItemType, node.MaxLevel, Stackable: true, Unique: true, [], []) { BaseGameAssetId = node.CharacterSkillId }),
    ];

    /// <summary>The display name of the skill with asset id <paramref name="skillAssetId"/>, or its asset name when the menu does not name it.</summary>
    public string NameOf(long skillAssetId) =>
        _skills.Find(skillAssetId) is { } skill ? skill.DisplayName ?? skill.Name : skillAssetId.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The items that show a player who earned <paramref name="earned"/> points their <paramref name="ranks"/> and points left.
    /// An inventory holds no item with amount 0: without points left there is no skill points item.
    /// </summary>
    internal IEnumerable<InventoryItem> Items(long userId, int earned, IReadOnlyList<SkillRank> ranks)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);
        ArgumentOutOfRangeException.ThrowIfNegative(earned);
        ArgumentNullException.ThrowIfNull(ranks);
        int left = SkillTree.PointsLeft(earned, ranks);
        if (left > 0)
        {
            yield return Item(_points.AssetId, left, "skill-points");
        }

        foreach (SkillRank skill in ranks)
        {
            yield return Item(skill.SkillAssetId, skill.Rank, "skills/" + skill.SkillAssetId.ToString(CultureInfo.InvariantCulture));
        }

        yield break;

        InventoryItem Item(long assetId, int amount, string path) => new(InventoryProjection.StructuralId(userId, path), assetId, amount, [], OwnedItem.FullDurability,
            OwnedItem.FullDurability, "", "ares-skill-" + amount.ToString(CultureInfo.InvariantCulture), 0);
    }
}
