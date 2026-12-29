namespace Ares.Common.Game.Inventory;

/// <summary>
/// The catalogue items players hold and carry but loot never gives: the raid leaves them out of every loot roll (see
/// <see cref="LoadoutDefinitions.LootItems"/>).
/// </summary>
public static class ItemSupport
{
    /// <summary>The key of the Storm Huts.</summary>
    public const string BlizzardKey = "DA_Item_Salvage_BlizzardKeyItem";

    /// <summary>Items loot never gives, by technical name, with what they need first.</summary>
    public static IReadOnlyDictionary<string, string> NotLoot { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [BlizzardKey] = "key: the raid does not open the Storm Huts with it yet",
    };

    /// <summary>Whether loot may give the item named <paramref name="technicalName"/>.</summary>
    public static bool IsLoot(string technicalName) => !NotLoot.ContainsKey(technicalName);
}
