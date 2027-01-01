using Ares.Raid.Transport;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The gameplay objects of the character's items on a player's connection: every held item and the equipped shield get one
/// on the player controller's channel, owned by the character. The objects of the items the character joins with are
/// created together once the client has the populated containers, and frames wait until they are linked; an item that
/// gains an object later (picked up, or a newly equipped shield) gets it once the client has the inventory that shows it.
/// The inventory then names the objects (its known items and equipped armor) and the frames link them by network id. Once
/// it names many, those of items the character no longer carries are forgotten; such an item gets a new one when it is
/// picked up again.
/// </summary>
internal sealed partial class PlayerPawnFrames
{
    // Most item objects created in one bunch, which keeps the bunch well inside a packet.
    private const int ItemObjectsPerBunch = 12;

    // Objects the inventory names before those of items the character no longer carries are left out of it. The list holds
    // PropertyCodec.MaxArrayElements; what a character can carry at once stays far below this.
    private const int MostItemObjects = 96;

    // The held items' objects the client has, by item, and each object's class; the item classes exported to the client.
    private IReadOnlyDictionary<Guid, ulong> _itemObjects = new Dictionary<Guid, ulong>();
    private Dictionary<ulong, ulong> _itemObjectClasses = new();
    private IReadOnlyList<ulong> _exportedItemClasses = [];

    // The client's object of the equipped shield item, once linked; the item objects being created and linked.
    private ArmorItemShown? _armor;
    private ItemObjectBatch? _itemBatch;

    /// <summary>Whether the client has the objects of the items the character joined with created and linked.</summary>
    public bool ItemsLinked { get; private set; }

    /// <summary>Network ids of the held items' objects the client has linked, by item; null before the join's are linked.</summary>
    public IReadOnlyDictionary<Guid, ulong>? ItemObjects => ItemsLinked ? _itemObjects : null;

    /// <summary>Network id of the client's object of the equipped shield item, once its creation started; null without one.</summary>
    public ulong? ArmorItemObject => _itemBatch is { ShieldChanged: true } batch ? batch.Armor?.Object : _armor?.Object;

    /// <summary>
    /// The classes of the objects the character joins with, which the join exports: those of its held items and of its
    /// equipped shield. They count as exported from then on.
    /// </summary>
    /// <param name="raid">The raid.</param>
    /// <param name="actors">The player's actors.</param>
    /// <param name="member">The player.</param>
    /// <returns>The classes' static ids.</returns>
    public IReadOnlyList<ulong> JoinItemClasses(RaidWorld raid, WorldPlayer actors, RaidPlayer member)
    {
        ArgumentNullException.ThrowIfNull(raid);
        ArgumentNullException.ThrowIfNull(actors);
        ArgumentNullException.ThrowIfNull(member);
        IEnumerable<ulong> held = Items(member).Where(item => actors.HeldItems.ContainsKey(item.Id)).Select(item => HeldClass(raid, item));
        _exportedItemClasses = [.. held.Concat(member.Vitals.ShieldItem is { } shield ? (ulong[])[ShieldClass(raid, shield)] : []).Distinct()];
        return _exportedItemClasses;
    }

    /// <summary>
    /// Moves the item objects on, once the client acknowledged the newest frame: starts creating the objects the client
    /// lacks (at join, once the populated containers are sent; later, once the client has the inventory as it is), and
    /// takes a running creation to its next step once the client has the step before.
    /// </summary>
    /// <returns>True while the objects the character joined with are not linked: no frame goes out before them.</returns>
    private bool ItemObjectsHoldFrames(IPlayerChannelsContext player, ReliableSender sender)
    {
        // Item initialization caches its inventory owner even when FindSlotOf fails. Registering before populated
        // containers arrive leaves the item permanently assigned to an invalid slot.
        if (!_populatedInventorySent)
        {
            return false;
        }

        if (_itemBatch is null && (!ItemsLinked || _inventoryVersion == player.Member.Inventory.Version))
        {
            _itemBatch = NewItemObjects(player, sender);
        }

        if (_itemBatch is { } batch && !batch.Pending.Any(sender.Pending))
        {
            _itemBatch = AdvanceItemObjects(player, sender, batch);
        }

        return !ItemsLinked;
    }

    // The objects to create: the held items without one and a newly equipped shield, or a removed shield's unlinking; null
    // when nothing changed. Item classes the client lacks are exported first.
    private ItemObjectBatch? NewItemObjects(IPlayerChannelsContext player, ReliableSender sender)
    {
        RaidWorld raid = player.Raid;
        WorldPlayer actors = player.Player;
        RaidPlayer member = player.Member;
        List<HeldItemObject> held = [.. Items(member).Where(item => raid.Imports.HeldItemClasses.ContainsKey(item.AssetIndex) && !_itemObjects.ContainsKey(item.Id))
            .Select(item => new HeldItemObject(item, !ItemsLinked && actors.HeldItems.TryGetValue(item.Id, out ulong joined) ? joined : raid.State.NewItemObject(), HeldClass(raid, item)))];
        ContainerItem? shield = member.Vitals.ShieldItem;
        bool shieldChanged = shield?.Id != _armor?.Item;
        if (ItemsLinked && held.Count == 0 && !shieldChanged)
        {
            return null;
        }

        ArmorItemShown? armor = shieldChanged && shield is not null
            ? new ArmorItemShown(shield.Id, raid.State.NewItemObject(), ShieldClass(raid, shield), new ArmorItemProperties(shield.Durability, member.Vitals.Shield.Health))
            : null;
        ulong[] exports = [.. held.Select(item => item.Class).Concat(armor is null ? [] : (ulong[])[armor.Class]).Distinct().Where(itemClass => !_exportedItemClasses.Contains(itemClass))];
        _exportedItemClasses = [.. _exportedItemClasses, .. exports];
        return new ItemObjectBatch(held, shieldChanged, shieldChanged ? shield : null, armor,
            exports.Length == 0 ? [] : [sender.Queue(Bunches.Exports(raid.Imports.Exports, exports))], ItemObjectStage.Exporting);
    }

    // The next step of a creation: the objects (a shield's with its durability and armor value), then the inventory's
    // known items and equipped armor, then the objects are linked. Returns null once linked.
    private ItemObjectBatch? AdvanceItemObjects(IPlayerChannelsContext player, ReliableSender sender, ItemObjectBatch batch)
    {
        RaidWorld raid = player.Raid;
        WorldPlayer actors = player.Player;
        if (batch.Stage == ItemObjectStage.Exporting)
        {
            List<Action<BitWriter>> creations = [.. batch.Held.Select(item => (Action<BitWriter>)raid.State.HeldItemCreation(actors, item.Item, item.Object).Write)];
            if (batch is { Armor: { } shield, ShieldItem: { } shieldItem })
            {
                creations.Add(writer =>
                {
                    raid.State.ArmorItemCreation(actors, shieldItem, shield.Object).Write(writer);
                    new DynamicSubobjectContent(shield.Object, shield.Class, shield.Values.ToBlock(), actors.Pawn).Write(writer);
                });
            }

            ReliableKey[] created = [.. creations.Chunk(ItemObjectsPerBunch).Select(chunk => sender.Queue(Bunches.Actor(ChannelLayout.Controller, writer =>
            {
                foreach (Action<BitWriter> write in chunk)
                {
                    write(writer);
                }
            })))];
            batch = batch with { Pending = created, Stage = ItemObjectStage.Created };
            if (created.Length > 0)
            {
                return batch;
            }
        }

        if (batch.Stage == ItemObjectStage.Created)
        {
            ForgetItemObjects(player.Member, batch.Held.Count);
            ulong? armor = batch.ShieldChanged ? batch.Armor?.Object : _armor?.Object;
            StableSubobjectContent references = raid.State.ItemObjectReferences(actors, [.. _itemObjects.Values, .. batch.Held.Select(item => item.Object)], armor);
            return batch with { Pending = [sender.Queue(Bunches.Actor(ChannelLayout.Pawn, references.Write))], Stage = ItemObjectStage.Named };
        }

        _itemObjects = new Dictionary<Guid, ulong>([.. _itemObjects, .. batch.Held.Select(item => KeyValuePair.Create(item.Item.Id, item.Object))]);
        _itemObjectClasses = new Dictionary<ulong, ulong>([.. _itemObjectClasses, .. batch.Held.Select(item => KeyValuePair.Create(item.Object, item.Class))]);
        _armor = batch.ShieldChanged ? batch.Armor : _armor;
        if (batch.Held.Count > 0)
        {
            // The next frame names the new objects.
            _weaponVersion = uint.MaxValue;
        }

        ItemsLinked = true;
        return null;
    }

    // Makes room for new objects among those the inventory names: the ones of items the character neither carries nor uses go.
    private void ForgetItemObjects(RaidPlayer member, int added)
    {
        if (_itemObjects.Count + added <= MostItemObjects)
        {
            return;
        }

        HashSet<Guid> kept = [.. Items(member).Select(item => item.Id)];
        if (member.Weapons.UseState is { } use)
        {
            kept.Add(use.Item);
        }

        _itemObjects = _itemObjects.Where(entry => kept.Contains(entry.Key)).ToDictionary();
        _itemObjectClasses = _itemObjects.Values.ToDictionary(item => item, item => _itemObjectClasses[item]);
    }

    /// <summary>
    /// Keeps the client's linked object of the equipped shield item equal to the shield: every change of the shield's
    /// durability or armor value (which the client's HUD and shield rechargers read from it) goes out as it is stored,
    /// between frames too. The key is added to a frame's keys.
    /// </summary>
    private void QueueArmorItem(WorldPlayer actors, PlayerVitals vitals, ReliableSender sender, List<ReliableKey>? keys)
    {
        if (_armor is not { } armor || vitals.ShieldItem is not { } shield || shield.Id != armor.Item)
        {
            return;
        }

        ArmorItemProperties values = new(shield.Durability, vitals.Shield.Health);
        if (values == armor.Values)
        {
            return;
        }

        ReliableKey key = sender.Queue(Bunches.Actor(ChannelLayout.Controller, new DynamicSubobjectContent(armor.Object, armor.Class, values.ToBlock(), actors.Pawn).Write));
        keys?.Add(key);
        _armor = armor with { Values = values };
    }

    // The items the character carries (not those of an open world container).
    private static IEnumerable<ContainerItem> Items(RaidPlayer member) => member.Inventory.Carried.SelectMany(container => container.Items).OfType<ContainerItem>();

    private static ulong HeldClass(RaidWorld raid, ContainerItem item) => raid.Imports.Classes[raid.Imports.HeldItemClasses[item.AssetIndex]];

    private static ulong ShieldClass(RaidWorld raid, ContainerItem shield) => raid.Imports.Classes[raid.Imports.ShieldItemClasses[shield.AssetIndex]];

    // A held item whose object is being created: the item, the object's network id and class.
    private sealed record HeldItemObject(ContainerItem Item, ulong Object, ulong Class);

    // Item objects being created: the held items', whether the equipped shield changed with the newly equipped shield's
    // item and object (none when it was removed), the keys of the step it waits for and how far it got.
    private sealed record ItemObjectBatch(IReadOnlyList<HeldItemObject> Held, bool ShieldChanged, ContainerItem? ShieldItem, ArmorItemShown? Armor,
        IReadOnlyList<ReliableKey> Pending, ItemObjectStage Stage);

    // The client's object of a shield item: the item, the object's network id and class, and the values the client has.
    private sealed record ArmorItemShown(Guid Item, ulong Object, ulong Class, ArmorItemProperties Values);

    // How far a creation got: its classes' export sent, its objects' creation sent, the inventory's naming sent.
    private enum ItemObjectStage
    {
        Exporting,
        Created,
        Named,
    }
}
