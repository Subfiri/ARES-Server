using System.Collections.Frozen;

namespace Ares.Structs.Game.World;

/// <summary>What a quest's goal can name an ARC by.</summary>
/// <param name="ArcClass">The ARC's class path.</param>
/// <param name="AssetId">Asset id of its enemy type.</param>
/// <param name="Groups">The groups it belongs to (<see cref="QuestGroups"/>), each as the ARC stores it, without its parents.</param>
public sealed record QuestEnemy(string ArcClass, long AssetId, IReadOnlyList<string> Groups);

/// <summary>The groups of items an item belongs to for quests: a goal can name one of them instead of the item.</summary>
/// <param name="Item">The item's technical name.</param>
/// <param name="Groups">The groups (<see cref="QuestGroups"/>), each as the item stores it, without its parents.</param>
public sealed record QuestItemGroups(string Item, IReadOnlyList<string> Groups);

/// <summary>
/// The gameplay tags a quest's goal can name instead of an asset: groups of ARCs and items, and kinds of ARC parts. A goal holds
/// a number the game computes from the tag, which no asset stores; these are the ones known.
/// </summary>
/// <remarks>
/// Every number here is inferred, none is computed or read: how the game makes them is unknown, and each was matched to the tag
/// that fits what the goals that use it ask for. The least certain is that of the head, because ARCs have other tags for parts of it.
/// </remarks>
public static class QuestGroups
{
    /// <summary>The numbers of the tags, by tag name; all inferred.</summary>
    public static FrozenDictionary<string, long> Ids { get; } = new Dictionary<string, long>(StringComparer.Ordinal)
    {
        ["Quest.Groups.Enemies.AllARC"] = 414712737,
        ["Quest.Groups.Enemies.Flying"] = 396135371,
        ["Quest.Groups.Enemies.Ground"] = -1036297175,
        ["Quest.Groups.Enemies.Queen&Matriarch"] = 1527988154,
        ["Quest.Groups.Enemies.Bastion&Leaper&Rocketeer"] = -223952518,
        ["Quest.Groups.Enemies.Tick&Fireball&Pop"] = -1240201443,
        ["Quest.Groups.Enemies.ARCDealingFireDamage"] = 1389899795,
        ["Quest.Groups.Items.Grenade"] = -1667984521,
        ["Quest.Groups.Items.StickyGrenade"] = 245433212,
        ["Quest.Groups.Items.LightAmmoWeapon"] = 2065297926,
        ["Quest.Groups.Items.MediumAmmoWeapon"] = 642801527,
        ["Quest.Groups.Items.HeavyAmmoWeapon"] = -989972283,
        ["Quest.Groups.Items.Shotguns"] = -262573609,
        ["Quest.Groups.Items.ShotgunAmmoWeapon"] = -263835738,
        ["Quest.Groups.Items.WeaponBurstResearch"] = -1074467577,
        ["Quest.Groups.Items.SpecificWeapon.Anvil"] = -838460087,
        ["Quest.Groups.Items.SpecificWeapon.Kettle"] = -398670150,
        ["Quest.Groups.Items.SpecificWeapon.Rascal"] = -1942351881,
        ["Quest.Groups.Items.SpecificWeapon.Osprey"] = 1366965753,
        ["Quest.Groups.Items.SpecificWeapon.Hairpin"] = 1922053211,
        ["Quest.Groups.Items.SpecificWeapon.Rattler"] = 31087175,
        ["Quest.Groups.Items.SpecificWeapon.Equalizer"] = 879898612,
        ["Quest.Groups.Items.SpecificWeapon.Hullcracker"] = -1499020574,
        ["Part.Decorator.ID.Leg"] = 1285824505,
        ["Part.Decorator.ID.Head"] = -2000972627,
        ["Part.Decorator.ID.Thruster"] = 673744527,
    }.ToFrozenDictionary(StringComparer.Ordinal);
}

/// <summary>Script members that say how quests name ARCs and items.</summary>
public static class QuestGroupMembers
{
    /// <summary><c>APioneerConstructablePawn.EnemyTypeDataAsset</c>: the ARC's enemy type.</summary>
    public const string EnemyType = "EnemyTypeDataAsset";

    /// <summary><c>APioneerConstructablePawn.QuestGroupTags</c>: the groups the ARC belongs to.</summary>
    public const string EnemyGroups = "QuestGroupTags";

    /// <summary>Script class of enemy types.</summary>
    public const string EnemyTypeClass = "UEnemyTypeDataAsset";

    /// <summary><c>UEnemyTypeDataAsset.EnemyTypeId</c>: the asset id goals name the ARC by.</summary>
    public const string EnemyTypeId = "EnemyTypeId";

    /// <summary><c>UItemDataAssetBase.QuestTags</c>: the groups the item belongs to.</summary>
    public const string ItemGroups = "QuestTags";
}
