using System.Text.Json.Serialization;
using Ares.Common.Game.Skills;
using Ares.Host.Services.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>An owned item stack with identity, condition and an optional carried-container position.</summary>
public sealed record OwnedItem(string InstanceId, string Type, long Quantity, double Durability, double MaxDurability,
    [property: JsonPropertyName("etag")] string ETag, long UpdatedAt)
{
    /// <summary>Durability of a new item and of every structure node: durability is a fraction of a maximum of 1.</summary>
    public const double FullDurability = 1.0;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Slot { get; init; }

    /// <summary>
    /// The mods installed in this weapon's mod slots, each with <see cref="Slot"/> naming its mod-slot index; null when
    /// the item holds no mods. They travel with the weapon and are not counted against any container's capacity.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<OwnedItem>? Mods { get; init; }

    /// <summary>
    /// The skin this item wears; null for its own look. It belongs to the item: it goes where the item goes, stays when the
    /// item is repaired or upgraded, and is gone with it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OwnedSkin? Skin { get; init; }

    /// <summary>This item with <paramref name="mods"/> installed instead of the ones it holds.</summary>
    internal OwnedItem WithMods(IEnumerable<OwnedItem> mods) => this with { Mods = mods.ToArray() is [_, ..] installed ? installed : null };
}

/// <summary>A skin in the skin slot of an item, with its identity in the menu's inventory.</summary>
/// <param name="InstanceId">Id of the skin's own inventory item.</param>
/// <param name="AssetId">The skin. One the game data no longer has, or that the item cannot wear, is kept but not shown.</param>
/// <param name="ETag">Version of the skin's inventory item.</param>
/// <param name="UpdatedAt">When it was put on, in Unix milliseconds.</param>
public sealed record OwnedSkin(string InstanceId, long AssetId, [property: JsonPropertyName("etag")] string ETag, long UpdatedAt);

/// <summary>
/// The stash container tier the player owns and its unordered contents. <paramref name="ContainerAssetId"/> is zero
/// until the stash is initialized; the tier's definition gives the capacity.
/// </summary>
public sealed record PlayerStash(long ContainerAssetId, IReadOnlyList<OwnedItem> Items)
{
    /// <summary>
    /// The Bonus stash container tier the player owns, or zero until the stash gets one. Its slots add to the stash's:
    /// <see cref="Items"/> holds the contents of both.
    /// </summary>
    public long BonusContainerAssetId { get; init; }

    /// <summary>
    /// The Expedition stash container of the player's departures (<see cref="InventoryCatalog.ExpeditionContainer"/>), or zero before the first. Its
    /// slots add to the stash's too.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long ExpeditionContainerAssetId { get; init; }
}

/// <summary>Occupied positions in one carried container. Capacity comes from the loadout definition.</summary>
public sealed record PlayerItemContainer(IReadOnlyList<OwnedItem> Items);

/// <summary>Equipped items and carried containers. Single equipment slots are null when empty.</summary>
public sealed record PlayerLoadoutState(OwnedItem? Augment, OwnedItem? Shield, OwnedItem? MainWeapon, OwnedItem? SecondaryWeapon,
    PlayerItemContainer Backpack, PlayerItemContainer QuickUse, PlayerItemContainer SafePockets)
{
    /// <summary>Occupied positions in the augment's Auxiliary container; empty when unpopulated or for older saves.</summary>
    public PlayerItemContainer Auxiliary { get; init; } = new([]);
}

/// <summary>
/// Owned cosmetic items and the item chosen for each slot of the customization trees. The inventory's customization
/// branches derive from it.
/// </summary>
/// <param name="Owned">Asset ids of the owned cosmetic parts and skins, in the order they were granted.</param>
/// <param name="Equipped">The chosen item of each slot, by slot asset id; a slot without a valid choice holds its default.</param>
public sealed record PlayerCosmetics(IReadOnlyList<long> Owned, IReadOnlyDictionary<long, long> Equipped);

/// <summary>
/// A player's purchases of a limited offer in the period that started at <paramref name="StartTime"/>. The stock left
/// derives from it and the offer's limit; the transaction and owner ids derive from the player and the offer.
/// </summary>
/// <param name="OfferId">The limited offer.</param>
/// <param name="StartTime">Unix seconds at which the period started.</param>
/// <param name="Amount">Purchases in that period.</param>
public sealed record PlayerOfferTransaction(long OfferId, long StartTime, long Amount);

/// <summary>A workshop station the player owns. Its identity follows from the station, so it survives upgrades and moves.</summary>
/// <param name="AssetId">The station level.</param>
/// <param name="Slot">Index of the room slot holding it. A station past the room's last slot is kept but not shown.</param>
public sealed record PlayerStation(long AssetId, int Slot);

/// <summary>The player's workshop. A saved room is ignored: every workshop has the room of the content.</summary>
/// <param name="Stations">The owned stations, at most one of each and one per slot.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Skip)]
public sealed record PlayerWorkshop(IReadOnlyList<PlayerStation> Stations);

/// <summary>Persistent stash, equipped items and carried contents.</summary>
public sealed record PlayerInventory(long Revision, PlayerStash Stash, PlayerLoadoutState Loadout)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RaidTicketId { get; init; }

    public IReadOnlyList<InventoryOperationReceipt> OperationReceipts { get; init; } = [];

    /// <summary>Owned currency stacks, one per currency; they sit in no container.</summary>
    public IReadOnlyList<OwnedItem> Wallet { get; init; } = [];

    /// <summary>Owned cosmetics and the look; null until the inventory is first initialized.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlayerCosmetics? Cosmetics { get; init; }

    /// <summary>Owned weapon/item skin asset ids (<c>ItemSkin</c>), in the order they were granted.</summary>
    public IReadOnlyList<long> ItemSkins { get; init; } = [];

    /// <summary>Owned weapon/item skin unlock asset ids (<c>Unlock.ItemSkin</c>), in the order they were granted.</summary>
    public IReadOnlyList<long> ItemSkinUnlocks { get; init; } = [];

    /// <summary>Equipped weapon/item skin asset id per <c>ItemSkinSlot</c> asset id.</summary>
    public IReadOnlyDictionary<long, long> EquippedItemSkins { get; init; } = new Dictionary<long, long>();

    /// <summary>The workshop; null until the inventory is first initialized.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlayerWorkshop? Workshop { get; init; }

    /// <summary>The player's Outpost; null until they moved in.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlayerOutpost? Outpost { get; init; }

    /// <summary>Scrappy; null until the inventory is first initialized.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlayerScrappy? Scrappy { get; init; }

    /// <summary>
    /// Asset ids of the owned unlock items (<see cref="InventoryCatalog.UnlockItems"/>), recipe unlocks
    /// (<see cref="InventoryCatalog.RecipeUnlocks"/>) and emotes, in the order they were granted.
    /// </summary>
    public IReadOnlyList<long> Unlocks { get; init; } = [];

    /// <summary>
    /// Asset id of the emote in each slot of the emote wheel, in slot order, null for an empty slot; null until the player
    /// changes the default wheel. It may name emotes the content no longer has, which then are not shown.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<long?>? EmoteWheel { get; init; }

    /// <summary>The player's total experience. The player level follows from it (<see cref="InventoryCatalog.Levels"/>) and is not stored.</summary>
    public long Experience { get; init; }

    /// <summary>How many raids the player finished; null when saved before ARES counted them (<see cref="KnownRaidsPlayed"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? RaidsPlayed { get; init; }

    /// <summary>
    /// <see cref="RaidsPlayed"/>, where a player who earned experience before raids were counted is taken for one of a few raids: the
    /// client offers the raids with an optional map condition from there on.
    /// </summary>
    [JsonIgnore]
    public long KnownRaidsPlayed => RaidsPlayed ?? (Experience > 0 ? LevelTracks.FewRaids : 0);

    /// <summary>How many raids the player extracted from; null when saved before ARES counted them (<see cref="KnownRaidsExtracted"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? RaidsExtracted { get; init; }

    /// <summary><see cref="RaidsExtracted"/>, or 0 when saved before ARES counted them.</summary>
    [JsonIgnore]
    public long KnownRaidsExtracted => RaidsExtracted ?? 0;

    /// <summary>
    /// The unlocked skills, in the order they were unlocked. The points left to spend follow from them and the
    /// experience (<see cref="SkillTree.PointsEarned"/>) and are not stored.
    /// </summary>
    public IReadOnlyList<SkillRank> Skills { get; init; } = [];

    /// <summary>The purchases of each limited offer the player has bought, one transaction per offer.</summary>
    public IReadOnlyList<PlayerOfferTransaction> OfferTransactions { get; init; } = [];

    /// <summary>Per-account quest state and objective progress.</summary>
    public IReadOnlyList<PlayerQuestState> Quests { get; init; } = [];

    /// <summary>The feats of the day and the milestones of the week; null until the player first got some.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlayerFeats? Feats { get; init; }

    /// <summary>What the player has of the Reward Passes; null until they first got points.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlayerRewardPasses? RewardPasses { get; init; }

    /// <summary>What the player has of the projects; null until they began one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlayerProjects? Projects { get; init; }

    /// <summary>What the player has of the Expeditions; null until they signed up for one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlayerExpeditions? Expeditions { get; init; }

    /// <summary>What the player has of the Trials; null until they scored in one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlayerTrials? Trials { get; init; }

    /// <summary>
    /// The ids of the texts of the Codex the player unlocked, in the order they did. The ones quests unlock follow from
    /// <see cref="Quests"/> and are not stored.
    /// </summary>
    public IReadOnlyList<int> CodexTexts { get; init; } = [];

    /// <summary>What raids and the stations counted about the player since ARES counts it, added up.</summary>
    public IReadOnlyList<PlayerStat> Stats { get; init; } = [];

    /// <summary><see cref="Stats"/> when the last Raider left with an Expedition: what is counted since is the Raider's; null for the first one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<PlayerStat>? StatsOfEarlierRaiders { get; init; }

    /// <summary>The raids the player finished lately, the oldest first.</summary>
    public IReadOnlyList<PlayerRound> Rounds { get; init; } = [];

    /// <summary>The messages in the player's inbox, the oldest first. They are kept here so that claiming their items is one change.</summary>
    public IReadOnlyList<PlayerMessage> Messages { get; init; } = [];

    /// <summary>What the player has that the content does not know, which nothing shows or spends; null for nothing.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlayerSetAside? SetAside { get; init; }

    [JsonIgnore]
    public int ItemCount => Enum.GetValues<InventoryArea>().Sum(area => InventoryAreas.Items(this, area).Count);

    public static PlayerInventory Empty { get; } = new(0, new PlayerStash(0, []),
        new PlayerLoadoutState(null, null, null, null, new PlayerItemContainer([]), new PlayerItemContainer([]), new PlayerItemContainer([])))
    {
        RaidsPlayed = 0,
    };
}

internal enum InventoryArea
{
    Stash,
    Augment,
    Shield,
    MainWeapon,
    SecondaryWeapon,
    Backpack,
    QuickUse,
    SafePockets,
    Auxiliary,
    Wallet,

    /// <summary>What stands on the furniture of the Outpost. The last area, so that nothing is paid from there while the player has it elsewhere.</summary>
    Outpost,
}

/// <summary>Where a slot of the client's inventory tree keeps its item.</summary>
/// <param name="Area">The area holding the item, or the weapon the slot belongs to.</param>
/// <param name="Index">Index of the slot in the area, or of the mod slot in its weapon.</param>
/// <param name="FrameAssetId">The loadout frame holding the slot; null for a slot that belongs to no frame.</param>
/// <param name="WeaponId">Instance id of the weapon whose mod slot this is; null for any other slot.</param>
/// <param name="HolderId">Instance id of the piece of the Outpost whose slot this is; null for any other slot.</param>
internal sealed record InventoryPosition(InventoryArea Area, int Index, long? FrameAssetId = null, string? WeaponId = null, string? HolderId = null);
