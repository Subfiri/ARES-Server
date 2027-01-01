using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Ares.Common.Game.Identity;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Skills;
using Ares.Common.Logging;
using Ares.Host.Services.Content;
using Ares.Host.Services.Persistence;
using Ares.Host.Services.Plugins;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Cosmetics;

namespace Ares.Host.Services.Inventory;

/// <summary>The selected client loadout for an outstanding raid handoff.</summary>
public sealed record InventoryReservation(string TicketId, PlayerLoadout Loadout, bool IsFreeLoadout = false)
{
    /// <summary>Whether the raid is the onboarding raid, which gives the player only the items they carry out.</summary>
    public bool IsOnboarding { get; init; }

    /// <summary>The loadout persisted for a raid the equipped one stays home from: a free loadout, or none for onboarding. Null for a normal raid.</summary>
    public PlayerLoadoutState? SeparateLoadout { get; init; }
}

/// <summary>A new equipped look or emote wheel saved while the inventory is reserved for a raid.</summary>
/// <param name="TicketId">The reserved ticket.</param>
/// <param name="Appearance">The look and emotes from now on.</param>
public sealed record ReservedLook(string TicketId, PlayerAppearance Appearance);

/// <summary>A set of cosmetics an operator can grant at once.</summary>
public enum CosmeticSet
{
    /// <summary>The cosmetics a new inventory owns.</summary>
    Starter,

    /// <summary>Every cosmetic part and skin of the game data.</summary>
    All,
}

/// <summary>A bounded receipt for an already committed inventory request.</summary>
public sealed record InventoryOperationReceipt(string RequestId, string Sha256)
{
    /// <summary>Removed structural nodes to repeat when a client retries after losing the response.</summary>
    public IReadOnlyList<string> DeletedItemIds { get; init; } = [];

    /// <summary>The JSON body the request was answered with, for <see cref="InventoryStore.Once"/>; null when it is not kept.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Reply { get; init; }
}

/// <summary>Owns compact persistent inventory and projects the game's protocol tree on demand.</summary>
public sealed partial class InventoryStore
{
    internal static JsonSerializerOptions SerializationOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    // Room for the largest stash full of weapons with every mod and a skin, and for the replies kept with it. A raid's result must never be refused
    // because of it; the database takes 16 MiB.
    private const int MaximumSavedBytes = 6 * 1048576;

    private readonly Lock _lock = new();
    private readonly HostDatabase _database;
    private readonly long _userId;
    private readonly InventoryRules _rules;
    private readonly JsonEventLog? _log;
    private readonly HostPlugins? _plugins;
    private readonly HashSet<string> _logged = new(StringComparer.Ordinal);
    private long _version;
    private PlayerInventory _state;
    private InventoryProjection _projection;

    /// <summary>
    /// Opens the inventory of player <paramref name="userId"/>, served with the definitions and stash upgrade prices of
    /// <paramref name="catalog"/>. <paramref name="log"/> gets what was left out because the content no longer has it;
    /// <paramref name="plugins"/> change what the player owns after a raid.
    /// </summary>
    public InventoryStore(HostDatabase database, long userId, InventoryCatalog catalog, JsonEventLog? log = null, HostPlugins? plugins = null)
    {
        _log = log;
        _plugins = plugins;
        _database = database;
        _userId = userId;
        Catalog = catalog;
        _rules = new InventoryRules(catalog, plugins);
        (_state, _version) = Read();
        _projection = Project(_state);
    }

    /// <summary>The definitions the inventory is served with.</summary>
    public InventoryCatalog Catalog { get; }

    /// <summary>
    /// Raised after a save changed the equipped look or the emote wheel while a raid reservation is held (an equip or a
    /// cosmetic grant), outside the inventory lock. The reservation freezes neither.
    /// </summary>
    public event Action<ReservedLook>? ReservedLookChanged;

    private (PlayerInventory State, long Version) Read()
    {
        (PlayerInventory state, long version) = _database.Read<PlayerInventory>(_userId, "inventory", SerializationOptions);
        return (Fitting(state), version);
    }

    // The saved inventory as it fits the content (InventoryFit). The save itself changes with the player's next inventory change.
    private PlayerInventory Fitting(PlayerInventory saved)
    {
        FittedInventory fitted = InventoryFit.Of(Catalog, _userId, saved);
        if (fitted.Inventory.Stash is var stash && (stash.ContainerAssetId, stash.BonusContainerAssetId) != (saved.Stash.ContainerAssetId, saved.Stash.BonusContainerAssetId))
        {
            LogOnce("unknown_stash_container", new JsonObject { ["containers"] = new JsonArray(saved.Stash.ContainerAssetId, saved.Stash.BonusContainerAssetId) });
        }

        if (fitted.Moved > 0)
        {
            LogOnce("carried_without_slot", new JsonObject { ["count"] = fitted.Moved });
        }

        if (fitted.Split.Count > 0)
        {
            LogOnce("stack_over_limit", new JsonObject { ["items"] = Array(fitted.Split) });
        }

        if (fitted.SetAside.Count > 0)
        {
            LogOnce("set_aside", new JsonObject
            {
                ["items"] = Array(fitted.SetAside.Items.Select(item => item.Type).Distinct()),
                ["unlocks"] = Array(fitted.SetAside.Unlocks),
                ["stations"] = Array(fitted.SetAside.Stations.Select(station => station.AssetId)),
                ["offers"] = Array(fitted.SetAside.OfferTransactions.Select(transaction => transaction.OfferId)),
                ["scrappy"] = Array(fitted.SetAside.ScrappyLevels.Select(level => level.Level).Concat(fitted.SetAside.ScrappyFinds.Select(find => find.OfferId))
                    .Concat(fitted.SetAside.ScrappyFood.Select(food => food.OfferId)).Distinct()),
            });
        }

        return fitted.Inventory;

        static JsonArray Array<T>(IEnumerable<T> values) => new([.. values.Select(value => JsonValue.Create(value))]);
    }

    // Logs what was changed to load the player, once: the save is read again and again until it changes.
    private void LogOnce(string what, JsonObject details)
    {
        if (!_logged.Add(what))
        {
            return;
        }

        JsonObject line = new() { ["player_data"] = what, ["player"] = _userId };
        foreach ((string name, JsonNode? value) in details)
        {
            line[name] = value?.DeepClone();
        }

        _log?.Write(line);
    }

    private void Refresh()
    {
        // A request that is carried out goes on from what it changed already.
        if (_held is not null)
        {
            return;
        }

        (_state, _version) = Read();
        _projection = Project(_state);
    }

    // The projection of what is stored or comes after it, which may fill the stash no further than it is when it has more items than slots.
    private InventoryProjection Project(PlayerInventory inventory) => InventoryProjection.Create(Catalog, _userId, inventory, _state.Stash.Items.Count);

    /// <summary>
    /// Gives a missing stash its first container tier once, a missing Bonus stash its first Bonus container tier, missing
    /// cosmetics the seed's owned items and look, a missing workshop its starting stations, a missing Scrappy his first level,
    /// every unlock item and starting emote the player lacks and the Codex texts of the items they have, and takes back the
    /// points of skills the tree no longer has. The tiers survive emptying the inventory. What was set aside and is known by now comes back first.
    /// </summary>
    public void InitializeLayout(DateTimeOffset now)
    {
        lock (_lock)
        {
            Refresh();
            PlayerInventory candidate = WithLayout(WithReturned(_state, now), now);
            if (candidate != _state)
            {
                Save(candidate with { Revision = checked(_state.Revision + 1) });
            }

            int slots = Catalog.StashCapacity(_state.Stash);
            if (_state.Stash.Items.Count > slots)
            {
                _log?.Write(new JsonObject { ["player_data"] = "fuller_than_stash", ["player"] = _userId, ["stash_items"] = _state.Stash.Items.Count, ["stash_slots"] = slots });
            }
        }
    }

    // The inventory with what was set aside, is known by now and has room; the same one when there is nothing to give back.
    private PlayerInventory WithReturned(PlayerInventory inventory, DateTimeOffset now)
    {
        (PlayerInventory given, int returned) = InventoryFit.GiveBack(Catalog, _userId, inventory);
        if (returned == 0)
        {
            return given;
        }

        _log?.Write(new JsonObject { ["player_data"] = "set_aside_returned", ["player"] = _userId, ["count"] = returned });

        // A stack of the wallet that grew is another version of it.
        return given with
        {
            Wallet = [.. given.Wallet.Select(stack => inventory.Wallet.Contains(stack) ? stack : stack with { ETag = NextETag(), UpdatedAt = now.ToUnixTimeMilliseconds() })],
        };
    }

    // The inventory with what every account has and this one lacks; the same one when it lacks nothing.
    private PlayerInventory WithLayout(PlayerInventory inventory, DateTimeOffset now)
    {
        PlayerInventory candidate = inventory;
        if (candidate.Stash.ContainerAssetId == 0)
        {
            IReadOnlyList<OwnedItem> contents = candidate.Stash.Items.Count == 0
                ? [new OwnedItem(Guid.NewGuid().ToString("D"), ItemTechnicalNames.RubberDuck, 1,
                    OwnedItem.FullDurability, OwnedItem.FullDurability, "ares-initial", now.ToUnixTimeMilliseconds())]
                : candidate.Stash.Items;
            candidate = candidate with { Stash = new PlayerStash(Catalog.FirstStashContainerAssetId, contents) };
        }

        if (candidate.Stash.BonusContainerAssetId == 0)
        {
            candidate = candidate with { Stash = candidate.Stash with { BonusContainerAssetId = Catalog.FirstBonusContainerAssetId } };
        }

        if (candidate.Cosmetics is null)
        {
            candidate = candidate with { Cosmetics = Catalog.CosmeticRules.Initial };
        }

        candidate = candidate with
        {
            Workshop = candidate.Workshop ?? new PlayerWorkshop([.. Catalog.Workshop.StartingStations.Select((station, slot) => new PlayerStation(station, slot))]),
            Scrappy = candidate.Scrappy is { } scrappy ? scrappy.At(Catalog.Scrappy, scrappy.Level) : new PlayerScrappy(Catalog.Scrappy.Levels[0], [], []),
            Skills = Catalog.Skills.Tree.Fit(candidate.Skills),
        };
        candidate = WithCodexOfItems(candidate);
        candidate = _rules.CompleteRemovedStepProjects(candidate, ItemETag(checked(candidate.Revision + 1)), now.ToUnixTimeMilliseconds());

        // Every account owns the emotes of the default wheel, and every unlock item: officially those are rewards of player
        // levels and quests, of which ARES grants only those of quests.
        return Catalog.UnlockItems.Concat(Catalog.EmoteRules.Starting).Except(candidate.Unlocks).ToList() is [_, ..] missing
            ? candidate with { Unlocks = [.. candidate.Unlocks, .. missing] }
            : candidate;
    }

    /// <summary>The player's current owned-item state.</summary>
    public PlayerInventory Inventory
    {
        get
        {
            lock (_lock)
            {
                Refresh();
                return _state;
            }
        }
    }

    /// <summary>Current client-facing graph, generated with stable structural identities.</summary>
    public InventorySnapshot Snapshot
    {
        get
        {
            lock (_lock)
            {
                Refresh();
                return _projection.Snapshot;
            }
        }
    }

    /// <summary>The player's state in every level group (<c>GET /v1/pioneer/levels/list</c>).</summary>
    public IReadOnlyList<LevelState> Levels
    {
        get
        {
            PlayerInventory inventory = Inventory;
            return Catalog.Levels.States(inventory.Experience, inventory.KnownRaidsPlayed, inventory.Outpost?.Rooms ?? 0);
        }
    }

    /// <summary>Sets the player's total experience from the local operator console, also while a raid is reserved: the raid adds its own to it.</summary>
    /// <exception cref="InvalidDataException">The total is negative or above <see cref="LevelTracks.MaximumAmount"/>.</exception>
    public void SetExperience(long total)
    {
        lock (_lock)
        {
            Refresh();
            if (total != _state.Experience)
            {
                Save(_state with { Revision = checked(_state.Revision + 1), Experience = total });
            }
        }
    }

    /// <summary>The raider's appearance and emotes as the inventory equips them, for a raid allocation.</summary>
    public PlayerAppearance Appearance()
    {
        lock (_lock)
        {
            Refresh();
            return Appearance(_state);
        }
    }

    private PlayerAppearance Appearance(PlayerInventory inventory) => Catalog.CosmeticRules.Appearance(_userId, inventory.Cosmetics) with
    {
        Emotes = [.. Catalog.EmoteRules.Wheel(inventory).OfType<long>()],
    };

    public string? ReservedTicketId
    {
        get
        {
            lock (_lock)
            {
                Refresh();
                return _state.RaidTicketId;
            }
        }
    }

    /// <summary>
    /// Shared definition tables at <paramref name="now"/>, including every supported item and stash tier with its upgrade
    /// price and the offers on sale (<see cref="InventoryCatalog.GameData"/>).
    /// </summary>
    public GameDataResponse GameData(DateTimeOffset now) => Catalog.GameData(now);

    /// <summary>The hash of <see cref="GameData"/> at <paramref name="now"/>.</summary>
    public string DefinitionHash(DateTimeOffset now) => Catalog.DefinitionHash(now);

    public void ImportFile(string path, long expectedRevision)
    {
        using FileStream stream = File.OpenRead(path);
        if (stream.Length > MaximumSavedBytes)
        {
            throw new InvalidDataException("Inventory import is too large");
        }

        Import(JsonSerializer.Deserialize<PlayerInventory>(stream, SerializationOptions)
            ?? throw new InvalidDataException("Inventory import is empty"), expectedRevision);
    }

    /// <summary>
    /// Adds one supported item stack to the idle player's stash from the local operator console. A currency joins its
    /// wallet stack instead; a cosmetic part or skin becomes owned once (<see cref="CosmeticRules.Grant"/>), also while
    /// a raid is reserved; a workshop station level takes a free slot of the workshop, or replaces the owned level of the
    /// station; a level of Scrappy becomes his.
    /// </summary>
    public void AddItem(string technicalName, DateTimeOffset now, long quantity = 1, IReadOnlyList<string>? mods = null)
    {
        bool hasMods = mods is { Count: > 0 };
        if (Catalog.CosmeticRules.Catalog.ByName.TryGetValue(technicalName, out CosmeticItem? cosmetic) && cosmetic.Kind is CosmeticKind.Part or CosmeticKind.Skin)
        {
            if (hasMods)
            {
                throw new InvalidDataException($"{technicalName} has no mod slots");
            }

            if (quantity != 1)
            {
                throw new InvalidDataException("Invalid item quantity");
            }

            _ = GrantCosmetics([cosmetic]);
            return;
        }

        if (Catalog.StationAssetId(technicalName) is { } station)
        {
            if (hasMods)
            {
                throw new InvalidDataException($"{technicalName} has no mod slots");
            }

            GiveStation(station, quantity);
            return;
        }

        if (Catalog.ScrappyLevel(technicalName) is { } level)
        {
            if (hasMods)
            {
                throw new InvalidDataException($"{technicalName} has no mod slots");
            }

            SetScrappyLevel(level, quantity);
            return;
        }

        ItemDescription definition = Catalog.ByAsset[Catalog.AssetId(technicalName)];
        if (quantity <= 0 || quantity > definition.MaxAmount || !definition.Stackable && quantity != 1)
        {
            throw new InvalidDataException("Invalid item quantity");
        }

        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId is not null)
            {
                throw new InvalidOperationException("The inventory is reserved for a raid");
            }

            OwnedItem item = new(Guid.NewGuid().ToString("D"), technicalName, quantity,
                OwnedItem.FullDurability, OwnedItem.FullDurability, "ares-operator", now.ToUnixTimeMilliseconds());
            if (hasMods)
            {
                item = item.WithMods(BuildMods(technicalName, mods!, item.ETag, item.UpdatedAt));
            }

            if (Catalog.IsCurrency(technicalName))
            {
                // A currency has one stack, which the added amount joins.
                OwnedItem? owned = _state.Wallet.SingleOrDefault(stack => stack.Type == technicalName);
                if (owned is not null && quantity > definition.MaxAmount - owned.Quantity)
                {
                    throw new InvalidDataException("Invalid item quantity");
                }

                OwnedItem stack = owned is null ? item : owned with { Quantity = owned.Quantity + quantity, ETag = item.ETag, UpdatedAt = item.UpdatedAt };
                Save(_state with
                {
                    Revision = checked(_state.Revision + 1),
                    Wallet = [.. _state.Wallet.Where(other => other.Type != technicalName), stack],
                });
                return;
            }

            Save(_state with
            {
                Revision = checked(_state.Revision + 1),
                Stash = _state.Stash with { Items = [.. _state.Stash.Items, item] },
            });
        }
    }

    // Validates each mod against the weapon's mod slots and builds installed OwnedItem entries in slot order.
    private OwnedItem[] BuildMods(string technicalName, IReadOnlyList<string> mods, string etag, long updatedAt)
    {
        IReadOnlyList<long> slots = Catalog.Items.ModSlots(Catalog.AssetId(technicalName));
        if (slots.Count == 0)
        {
            throw new InvalidDataException($"{technicalName} has no mod slots");
        }

        List<OwnedItem> installed = new(mods.Count);
        HashSet<int> usedSlots = [];
        foreach (string modName in mods)
        {
            if (!Catalog.Items.AssetIds.TryGetValue(modName, out long modAsset))
            {
                throw new InvalidDataException($"Unknown mod: {modName}");
            }

            bool fitsAnySlot = false;
            int freeSlot = -1;
            for (int index = 0; index < slots.Count; index++)
            {
                if (Catalog.ByAsset[slots[index]].SlotConfig is not SingleItemSlot single
                    || !single.AllowedSlotAssetIds.Contains(modAsset))
                {
                    continue;
                }

                fitsAnySlot = true;
                if (usedSlots.Contains(index))
                {
                    continue;
                }

                freeSlot = index;
                break;
            }

            if (freeSlot < 0)
            {
                throw new InvalidDataException(fitsAnySlot
                    ? $"Duplicate mod slot for {modName}"
                    : $"{modName} does not fit any mod slot on {technicalName}");
            }

            usedSlots.Add(freeSlot);
            installed.Add(new OwnedItem(Guid.NewGuid().ToString("D"), modName, 1,
                OwnedItem.FullDurability, OwnedItem.FullDurability, etag, updatedAt)
            {
                Slot = freeSlot,
            });
        }

        return [.. installed];
    }

    // Sets the level of an owned station, or puts a new station in a free slot.
    private void GiveStation(long assetId, long quantity)
    {
        lock (_lock)
        {
            Refresh();
            if (quantity != 1 || _state.Workshop is not { } workshop)
            {
                throw new InvalidDataException("Invalid workshop station");
            }

            if (_state.RaidTicketId is not null)
            {
                throw new InvalidOperationException("The inventory is reserved for a raid");
            }

            long firstLevel = Catalog.Workshop.FirstLevel(assetId);
            PlayerStation[] leveled = [.. workshop.Stations.Select(station => Catalog.Workshop.FirstLevel(station.AssetId) == firstLevel ? station with { AssetId = assetId } : station)];
            PlayerInventory candidate = leveled.Any(station => station.AssetId == assetId) ? _state with { Workshop = new PlayerWorkshop(leveled) }
                : _rules.GiveOnce(_state, new OfferRewardedItem(assetId, 1, OwnedItem.FullDurability, [], "", 0, false), 1, out _)
                    ?? throw new InvalidDataException("The workshop has no free slot");
            Save(WithCodexOfItems(candidate) with { Revision = checked(_state.Revision + 1) });
        }
    }

    /// <summary>
    /// Makes the player own every cosmetic of <paramref name="set"/> from the local operator console, each as
    /// <see cref="AddItem"/> grants one, also while a raid is reserved; the equipped look stays as it is.
    /// </summary>
    /// <returns>How many cosmetics became owned, and how many were owned already.</returns>
    public (int Granted, int AlreadyOwned) GrantCosmetics(CosmeticSet set)
    {
        IReadOnlyList<CosmeticItem> items = Catalog.CosmeticRules.Items(set);
        int granted = GrantCosmetics(items);
        return (granted, items.Count - granted);
    }

    // Owns the parts and skins in one save; returns how many became owned.
    private int GrantCosmetics(IReadOnlyList<CosmeticItem> items)
    {
        int granted;
        ReservedLook? look = null;
        lock (_lock)
        {
            Refresh();
            PlayerInventory before = _state;
            PlayerCosmetics result = Catalog.CosmeticRules.Grant(before.Cosmetics ?? Catalog.CosmeticRules.Initial, items, out granted);
            if (result != before.Cosmetics)
            {
                Save(_state with { Revision = checked(_state.Revision + 1), Cosmetics = result });
                look = ReservedLookChange(before);
            }
        }

        if (look is not null)
        {
            ReservedLookChanged?.Invoke(look);
        }

        return granted;
    }

    // The new look and emotes after a save that replaced the inventory before it while a raid reservation is held; null when
    // nothing is reserved or both are the same.
    private ReservedLook? ReservedLookChange(PlayerInventory before)
    {
        if (_state.RaidTicketId is not { } ticket
            || ReferenceEquals(before.Cosmetics, _state.Cosmetics) && ReferenceEquals(before.EmoteWheel, _state.EmoteWheel))
        {
            return null;
        }

        PlayerAppearance look = Appearance(_state);
        return look == Appearance(before) ? null : new ReservedLook(ticket, look);
    }

    public void Import(PlayerInventory inventory, long expectedRevision)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId is not null)
            {
                throw new InvalidOperationException("The inventory is reserved for a raid");
            }

            if (_state.Revision != expectedRevision)
            {
                throw new InvalidOperationException("The inventory revision changed");
            }

            if (inventory.RaidTicketId is not null)
            {
                throw new InvalidDataException("Inventory import cannot create a raid reservation");
            }

            PlayerInventory imported = inventory with { Revision = checked(expectedRevision + 1), Skills = Catalog.Skills.Tree.Fit(SkillRanks.Copy(inventory.Skills)) };
            Save(imported, InventoryProjection.Create(Catalog, _userId, imported));
        }
    }

    /// <summary>Reserves the inventory for a raid, or finds that reservation again.</summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="freeLoadout">The free loadout to go with; null for the player's own.</param>
    /// <param name="now">The time, which says what Trials and quests of projects the player takes along; null for no Trials, and the projects open at the moment.</param>
    /// <returns>What the player takes into the raid.</returns>
    public PlayerLoadout Reserve(string ticketId, PlayerLoadoutState? freeLoadout = null, DateTimeOffset? now = null)
    {
        if (!Guid.TryParseExact(ticketId, "D", out Guid ticket) || ticket.ToString("D") != ticketId)
        {
            throw new ArgumentException("A reservation needs a canonical ticket id", nameof(ticketId));
        }

        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId is { } existing)
            {
                return existing == ticketId
                    ? (_database.ReadReservation(Catalog, _userId, existing)
                        ?? throw new InvalidDataException($"Reservation {existing} is missing for player {_userId}")).Loadout
                    : throw new InvalidOperationException("The inventory is reserved for another ticket");
            }

            IReadOnlyList<long> recipeUnlocks = [.. _state.Unlocks.Where(Catalog.RecipeUnlocks.Contains)];
            if (freeLoadout is not null)
            {
                PlayerInventory synthetic = new(_state.Revision, new PlayerStash(0, []), freeLoadout);
                PlayerLoadout free = WithGoals(InventorySnapshots.Loadout(InventoryProjection.Create(Catalog, _userId, synthetic).Snapshot, _state.Skills, recipeUnlocks), now) with
                {
                    EquippedItemSkins = _state.EquippedItemSkins,
                };
                Save(_state with { RaidTicketId = ticketId }, new InventoryReservation(ticketId, free, IsFreeLoadout: true) { SeparateLoadout = freeLoadout });
                return free;
            }

            PlayerLoadout loadout = WithGoals(InventorySnapshots.Loadout(_projection.Snapshot, _state.Skills, recipeUnlocks), now) with
            {
                EquippedItemSkins = _state.EquippedItemSkins,
            };
            Save(_state with { RaidTicketId = ticketId }, new InventoryReservation(ticketId, loadout));
            return loadout;
        }
    }

    /// <summary>
    /// Reserves the inventory for the onboarding raid, or finds that reservation again. The player goes there with nothing of their own: no items,
    /// skills, learned recipes or quests (a guess for all but the items, which a new player has none of).
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <returns>The empty loadout.</returns>
    /// <exception cref="InvalidOperationException">The inventory is reserved for another ticket.</exception>
    public PlayerLoadout ReserveOnboarding(string ticketId)
    {
        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId is not null)
            {
                return Reserve(ticketId);
            }

            PlayerInventory nothing = new(_state.Revision, new PlayerStash(0, []), PlayerInventory.Empty.Loadout);
            PlayerLoadout loadout = InventorySnapshots.Loadout(InventoryProjection.Create(Catalog, _userId, nothing).Snapshot, [], []);
            Save(_state with { RaidTicketId = ticketId }, new InventoryReservation(ticketId, loadout) { IsOnboarding = true, SeparateLoadout = nothing.Loadout });
            return loadout;
        }
    }

    /// <summary>The ticket of the onboarding raid the inventory is reserved for, or null when it is not reserved for one.</summary>
    public string? ReservedOnboardingTicketId
    {
        get
        {
            lock (_lock)
            {
                Refresh();
                return _database.ReadReservation(Catalog, _userId, _state.RaidTicketId) is { IsOnboarding: true } reservation ? reservation.TicketId : null;
            }
        }
    }

    /// <summary>Releases an outstanding handoff after Raid reports it lost.</summary>
    public void Release(string ticketId)
    {
        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId == ticketId)
            {
                Save(_state with { RaidTicketId = null });
            }
        }
    }

    private void Save(PlayerInventory candidate, InventoryReservation? reservation = null) =>
        Save(candidate, Project(candidate), reservation);

    private static byte[] Serialize(PlayerInventory inventory)
    {
        byte[] serialized = JsonSerializer.SerializeToUtf8Bytes(inventory, SerializationOptions);
        return serialized.Length <= MaximumSavedBytes ? serialized : throw new InvalidDataException("Inventory save is too large");
    }

    private void Save(PlayerInventory candidate, InventoryProjection projection, InventoryReservation? reservation = null)
    {
        if (_held is null)
        {
            Write(candidate, projection, reservation);
            return;
        }

        if (reservation is not null || candidate.RaidTicketId != _state.RaidTicketId)
        {
            throw new InvalidOperationException("A request of the game cannot reserve or release a raid");
        }

        _ = Serialize(candidate);
        _held.HasSaved = true;
        _state = candidate;
        _projection = projection;
    }

    private void Write(PlayerInventory candidate, InventoryProjection projection, InventoryReservation? reservation = null)
    {
        using JsonDocument document = JsonDocument.Parse(Serialize(candidate));
        _database.SaveInventory(Catalog, _userId, candidate, _version, reservation, _state.RaidTicketId, document.RootElement);
        _version = checked(_version + 1);
        _state = candidate;
        _projection = projection;
    }
}
