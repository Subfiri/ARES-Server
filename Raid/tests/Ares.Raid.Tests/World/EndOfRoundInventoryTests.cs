using System.Buffers.Binary;
using System.Globalization;
using Ares.Common.Game.Inventory;
using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;
// An item in a place of the loadout, with the ids of its mods and its skin by slot.
using Held = (string Place, int Slot, string Id, long Asset, long Amount, double Durability, string Mods);

namespace Ares.Raid.Tests.World;

/// <summary>The inventory a client gets at the end of its round, read from what the raid sent as the client reads it.</summary>
public sealed class EndOfRoundInventoryTests
{
    private const string Call = DepartureTests.EndOfRoundPrefix + FunctionNames.ClientFinalizeInventory;
    private const string None = "";

    // The engine takes no larger message, however many packets it comes in.
    private const int MostBytes = 64 * 1024;

    private static LoadoutDefinitions Rules => TestGameData.Items.Definitions;

    // An augment whose frame has a Safe Pocket and an auxiliary slot, the one with the largest backpack.
    private static long Augment => TestGameData.Data.Menu.Augments.Definitions.Select(item => item.GameAssetId).Where(Rules.SupportsAugment)
        .Where(augment => Rules.ExtraBranches(Rules.FrameAssetId(augment)).Count > 0 && Slots(augment, TestGameData.Loadout.Branches.SafePockets) > 0)
        .MaxBy(augment => Slots(augment, TestGameData.Loadout.Branches.Backpack));

    // The guns with at least three mod slots, those with the most first.
    private static long[] Guns => [.. Rules.All.Select(item => item.GameAssetId).Where(asset => Rules.ModSlots(asset).Count >= 3 && Rules.SupportsCarriedItem(asset))
        .OrderByDescending(asset => Rules.ModSlots(asset).Count)];

    [Fact]
    public void An_extracted_player_gets_every_item_in_its_place_before_and_after_the_raid()
    {
        Kit kit = new();
        (ScriptedPlayer session, double leaves) = DepartureTests.Departing(kit.Loadout);
        RaidInventory inventory = session.Member.Inventory;

        // In the raid the ducks move to another slot, and a gun turns up.
        double weight = inventory.Weight;
        Assert.True(inventory.Apply(ShieldTests.Swap(inventory.Backpack, 0, inventory.Backpack, 7)));
        ContainerItem found = new(checked((ushort)Rules.UsableIndex(Guns[0])), Guid.NewGuid(), 1, 0.25);
        WorldPickup pickup = session.Raid.Pickups.Spawn(42, found, new PickupRelease(session.Member.Spawn.Location, 90, 0), 0);
        Assert.Equal(1, session.Raid.Pickups.PickUp(pickup.Index, 42, inventory, 1, 1));
        Assert.Equal(found.Id, inventory.Containers[inventory.Backpack].Items[0]?.Id);

        (Shown start, Shown end) = Sent(session, leaves);

        Assert.Equal(Augment, start.AugmentAsset);
        Assert.Equal(kit.Items, start.Items);
        Assert.Equal(weight, start.Weight, precision: 3);
        Assert.Equal(inventory.MaxWeight, start.MaxWeight, precision: 3);

        Assert.Equal(Augment, end.AugmentAsset);
        HashSet<Held> home =
        [
            .. kit.Items.Where(item => item.Place != PropertyNames.BackpackIndices),
            (PropertyNames.BackpackIndices, 0, found.Id.ToString("D"), Guns[0], 1, 0.25, None),
            .. kit.Items.Where(item => item is { Place: PropertyNames.BackpackIndices, Slot: > 0 }),
            kit.Items.Single(item => item is { Place: PropertyNames.BackpackIndices, Slot: 0 }) with { Slot = 7 },
        ];
        Assert.True(home.SetEquals(end.Items));
        Assert.Equal(home.Count, end.Items.Count);
        Assert.Equal(inventory.Weight, end.Weight, precision: 3);
        Assert.Equal(inventory.MaxWeight, end.MaxWeight, precision: 3);
        Assert.Equal(inventory.FrameAssetId, start.Frame);
        Assert.Equal(inventory.FrameAssetId, end.Frame);

        // Every place of the loadout is there, also the empty ones, and the same ones before and after.
        Assert.Equal(Kit.Places, start.Places);
        Assert.Equal(Kit.Places, end.Places);

        // The mod slots of a gun keep their ids; the found one's have some.
        Assert.Equal(kit.ModSlotIds, start.ModSlotIds[kit.Main]);
        Assert.Equal(kit.ModSlotIds, end.ModSlotIds[kit.Main]);
        Assert.DoesNotContain(Guid.Empty.ToString("D"), end.ModSlotIds.Values.SelectMany(ids => ids));
    }

    [Fact]
    public void A_dead_player_gets_empty_places_and_keeps_the_Safe_Pocket()
    {
        Kit kit = new();
        ScriptedPlayer session = new(loadout: kit.Loadout);
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        RaidInventory inventory = session.Member.Inventory;
        double weight = inventory.Weight;
        Assert.True(session.Member.Vitals.Kill());

        (Shown start, Shown end) = Sent(session, at);

        Assert.Equal(kit.Items, start.Items);
        Assert.Equal(Augment, start.AugmentAsset);
        Assert.Equal(kit.Items.Where(item => item.Place == PropertyNames.SafePocketIndices), end.Items);
        Assert.Equal(0, end.AugmentAsset);
        Assert.Equal(inventory.FrameAssetId, end.Frame);
        Assert.Equal(Kit.Places, end.Places);
        Assert.Equal(weight, end.Weight, precision: 3);
        Assert.Equal(inventory.MaxWeight, end.MaxWeight, precision: 3);
    }

    [Fact]
    public void A_player_who_brought_nothing_gets_empty_places()
    {
        (ScriptedPlayer session, double leaves) = DepartureTests.Departing(new PlayerLoadout(42, 0, []));

        (Shown start, Shown end) = Sent(session, leaves);

        Assert.Empty(start.Items);
        Assert.Empty(end.Items);
        Assert.Equal(0, start.AugmentAsset);
        Assert.Equal(start.Places, end.Places);
        Assert.Equal(session.Member.Inventory.Containers[session.Member.Inventory.Backpack].Items.Count, end.Places[PropertyNames.BackpackIndices]);
    }

    [Fact]
    public void The_inventory_waits_until_the_client_has_the_assets_it_names()
    {
        (ScriptedPlayer session, double leaves) = DepartureTests.Departing(new Kit().Loadout);
        session.HoldAcknowledgements = true;
        session.Sent.Clear();
        session.Service(leaves + 0.05);
        Assert.NotEmpty(Named(session));

        // The packet with the last of the names is lost; the controller's component came with the first one.
        session.AcknowledgeAllButLast();
        session.Service(leaves + 0.1);
        Assert.DoesNotContain(DepartureTests.Calls(session), call => call.Name == Call);

        session.AcknowledgeSent();
        session.HoldAcknowledgements = false;
        session.Service(leaves + 0.15);
        Assert.Contains(DepartureTests.Calls(session), call => call.Name == Call);
    }

    [Fact]
    public void A_raid_without_a_result_shows_what_the_player_brought()
    {
        ScriptedPlayer session = new(loadout: new Kit().Loadout);
        Assert.Null(session.Member.End);

        EndOfRoundInventory inventory = EndOfRoundInventory.Of(session.Raid, session.Member);

        Assert.NotEmpty(Assert.IsType<object[]>(Assert.IsType<Dictionary<string, object?>>(inventory.Data[PropertyNames.LoadoutEndOfRound])[PropertyNames.Items]));
        Assert.Same(inventory.Data[PropertyNames.LoadoutStartOfRound], inventory.Data[PropertyNames.LoadoutEndOfRound]);
    }

    [Fact]
    public void The_fullest_loadout_arrives_whole()
    {
        Kit kit = new(full: true);
        (ScriptedPlayer session, double leaves) = DepartureTests.Departing(kit.Loadout);

        (Shown start, Shown end) = Sent(session, leaves);

        Assert.Equal(kit.Items, start.Items);
        Assert.Equal(kit.Items, end.Items);
        ChannelBunch call = session.Sent.Where(bunch => bunch is { Channel: DepartureTests.ControllerChannel, PackageExports: false }).MaxBy(bunch => bunch.PayloadBits)!;
        Assert.InRange(call.PayloadBits, RaidConnections.MaxPacketBytes * 8, MostBytes * 8 / 2);
    }

    private static int Slots(long augment, long branch) => Rules.ContainerSlots(Rules.FrameAssetId(augment), branch);

    // The player's round ends; what the client reads from the inventory it is sent then, knowing only the objects it was told of.
    private static (Shown Start, Shown End) Sent(ScriptedPlayer session, double at)
    {
        session.Service(at + 0.05);
        Dictionary<ulong, string> named = Named(session);
        session.Sent.Clear();
        session.Service(at + 0.1);
        HashSet<string> items = [.. TestGameData.Data.Items.All.Select(item => item.DataAsset)];
        Dictionary<ulong, string> classes = named.ToDictionary(pair => pair.Key, pair => items.Contains(pair.Value) ? ClassPaths.ItemDataAsset : ClassPaths.ItemDataAssetBase);
        Dictionary<string, object?> data = Assert.IsType<Dictionary<string, object?>>(
            Assert.Single(DepartureTests.Calls(session, classes), call => call.Name == Call).Parameters[PropertyNames.InData]);
        return (Shown.Of(data[PropertyNames.LoadoutStartOfRound], named), Shown.Of(data[PropertyNames.LoadoutEndOfRound], named));
    }

    // The assets of items, mod slots, skin slots and skins the client was told of, by id.
    private static Dictionary<ulong, string> Named(ScriptedPlayer session)
    {
        HashSet<string> items =
        [
            .. TestGameData.Data.Items.All.Select(item => item.DataAsset),
            .. Rules.Skins.Slots.Select(slot => slot.DataAsset),
            .. Rules.Skins.All.Select(skin => skin.DataAsset),
        ];
        Dictionary<ulong, string> named = [];
        foreach (ChannelBunch bunch in session.Sent.Where(bunch => bunch.PackageExports))
        {
            IReadOnlyDictionary<ulong, ObjectExport> records = ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Exports.Records;
            foreach (StaticObjectExport record in records.Values.OfType<StaticObjectExport>().Where(record => record.OuterGuid != 0))
            {
                string path = $"{((StaticObjectExport)records[record.OuterGuid]).Path}.{record.Path}";
                if (items.Contains(path) || path.StartsWith(GameNames.ItemStructures.ModSlotFolder, StringComparison.Ordinal))
                {
                    named[record.Guid] = path;
                }
            }
        }

        return named;
    }

    // A loadout as the client reads it.
    private sealed record Shown(long Frame, long AugmentAsset, IReadOnlyList<Held> Items, IReadOnlyDictionary<string, int> Places, double Weight, double MaxWeight,
        IReadOnlyDictionary<string, string[]> ModSlotIds)
    {
        public static Shown Of(object? value, Dictionary<ulong, string> named)
        {
            Dictionary<string, object?> snapshot = Assert.IsType<Dictionary<string, object?>>(value);
            object[] trees = Assert.IsType<object[]>(snapshot[PropertyNames.Items]);
            List<Held> items = [];
            Dictionary<string, string[]> modSlotIds = [];
            foreach (string place in (string[])[PropertyNames.Weapon0Index, PropertyNames.Weapon1Index, PropertyNames.ArmorIndex])
            {
                Add(place, 0, snapshot[place]);
            }

            Dictionary<string, int> places = [];
            foreach (string place in (string[])[PropertyNames.BackpackIndices, PropertyNames.BeltIndices, PropertyNames.AuxiliaryIndices, PropertyNames.SafePocketIndices])
            {
                object[] indices = Assert.IsType<object[]>(snapshot[place]);
                places[place] = indices.Length;
                for (int slot = 0; slot < indices.Length; slot++)
                {
                    Add(place, slot, indices[slot]);
                }
            }

            // No item is left without a place.
            Assert.Equal(trees.Length, items.Count);
            return new Shown((long)snapshot[PropertyNames.LoadoutFrameItemAssetId]!, (long)snapshot[PropertyNames.AugmentItemAssetId]!, items, places,
                Number(snapshot[PropertyNames.LoadoutWeight]), Number(snapshot[PropertyNames.MaxLoadoutWeight]), modSlotIds);

            void Add(string place, int slot, object? index)
            {
                if (index is -1)
                {
                    return;
                }

                Dictionary<string, object?>[] tree =
                [
                    .. Assert.IsType<object[]>(Assert.IsType<Dictionary<string, object?>>(trees[Assert.IsType<int>(index)])[PropertyNames.Items]).Cast<Dictionary<string, object?>>(),
                ];
                Assert.All(tree, item => Assert.Equal(AssetOf((long)item[PropertyNames.ItemAssetId]!), named[(ulong)item[PropertyNames.ItemDataAssetBase]!]));

                // The mod slots in the order the item has them, then its skin slot, each with its asset.
                Dictionary<string, object?>[] modSlots = [.. Assert.IsType<object[]>(tree[0][PropertyNames.Slots]).Cast<Dictionary<string, object?>>()];
                long asset = (long)tree[0][PropertyNames.ItemAssetId]!;
                IEnumerable<string> expected = Rules.ModSlots(asset).Select(modSlot => TestGameData.Data.Menu.Weapons.Items.Single(row => row.Description.GameAssetId == modSlot).TechnicalName)
                    .Select(name => $"{GameNames.ItemStructures.ModSlotFolder}/{name}.{name}");
                Assert.Equal(Rules.Skins.SlotOf(asset) is { } skinSlot ? expected.Append(skinSlot.DataAsset) : expected,
                    modSlots.Select(modSlot => named[(ulong)modSlot[PropertyNames.SlotAsset]!]));
                string id = Id(tree[0][PropertyNames.ItemInstanceId]);
                modSlotIds[id] = [.. modSlots.Select(modSlot => Id(modSlot[PropertyNames.InstanceId]))];
                IEnumerable<string> mods = modSlots.Index().Where(modSlot => modSlot.Item[PropertyNames.ItemIndex] is not -1)
                    .Select(modSlot => $"{modSlot.Index}:{Id(tree[(int)modSlot.Item[PropertyNames.ItemIndex]!][PropertyNames.ItemInstanceId])}");
                items.Add((place, slot, id, (long)tree[0][PropertyNames.ItemAssetId]!, (long)tree[0][PropertyNames.Amount]!,
                    Math.Round(Number(tree[0][PropertyNames.Durability]), 4), string.Join(' ', mods)));
            }
        }

        // The data asset of an item, or of a skin.
        private static string AssetOf(long asset) => Rules.Skins.Find(asset)?.DataAsset ?? TestGameData.Data.Items.All[Rules.UsableIndex(asset)].DataAsset;

        private static double Number(object? value) => Convert.ToDouble(value, CultureInfo.InvariantCulture);

        // The four numbers of an id hold its hexadecimal digits in order.
        private static string Id(object? value)
        {
            Dictionary<string, object?> words = Assert.IsType<Dictionary<string, object?>>(value);
            byte[] bytes = new byte[16];
            foreach ((int index, string word) in ((string[])[PropertyNames.A, PropertyNames.B, PropertyNames.C, PropertyNames.D]).Index())
            {
                BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(index * 4), Assert.IsType<int>(words[word]));
            }

            return new Guid(bytes, bigEndian: true).ToString("D");
        }
    }

    // What the player brings: a gun with mods in its second and third slot, one without, a worn shield, a stack, a gap and a modded gun
    // in the backpack, a stack in the second quick-use slot, and something in the auxiliary slot and in the Safe Pocket. A full
    // one has a gun with a mod in every mod slot wherever one fits, in the backpack those with three: the client has no room for more.
    // Every modded gun wears a skin too.
    private sealed class Kit
    {
        private readonly Dictionary<string, InventoryItem> _skins = new(StringComparer.Ordinal);
        private readonly Dictionary<long, IReadOnlyList<InventoryItem?>> _branches = [];
        private readonly Dictionary<string, IReadOnlyList<InventoryItem?>> _mods = new(StringComparer.Ordinal);
        private readonly List<Held> _items = [];

        public Kit(bool full = false)
        {
            ItemDefinition duck = TestGameData.RubberDuck;
            InventoryItem main = Gun(full ? 0 : 1);
            Main = main.InstanceId;
            Put(PropertyNames.Weapon0Index, TestGameData.Loadout.Branches.MainWeapon, main);
            Put(PropertyNames.Weapon1Index, TestGameData.Loadout.Branches.SecondaryWeapon, full ? Gun(0) : New(Guns[^1], 1, 1, 1));
            Put(PropertyNames.ArmorIndex, TestGameData.Loadout.Branches.Shield, New(TestGameData.Data.Names.LightShield.AssetId, 1, 50, 100));
            Put(PropertyNames.BackpackIndices, TestGameData.Loadout.Branches.Backpack, full
                ? [.. Enumerable.Range(0, Places[PropertyNames.BackpackIndices]).Select(_ => Gun(0, Guns[^1]))]
                : [New(duck.AssetId, 3, 50, 100), null, null, Gun(2)]);
            Put(PropertyNames.BeltIndices, TestGameData.Loadout.Branches.QuickUse, null, New(QuickUse, 2, 0, 0));
            long auxiliary = Rules.ExtraBranches(Rules.FrameAssetId(Augment))[0];
            Put(PropertyNames.AuxiliaryIndices, auxiliary, New(Allowed(auxiliary), 1, 1, 1));
            Put(PropertyNames.SafePocketIndices, TestGameData.Loadout.Branches.SafePockets, New(duck.AssetId, 2, 1, 1));

            LoadoutTree tree = LoadoutTree.Build(Rules, new LoadoutContents(New(Augment, 1, 1, 1), _branches) { Mods = _mods, Skins = _skins },
                (asset, _, children) => new InventoryItem(Guid.NewGuid().ToString("D"), asset, 1, children, 1, 1, "", "structure", 0));
            Dictionary<string, InventoryItem> nodes = tree.Items.ToDictionary(item => item.InstanceId, StringComparer.Ordinal);
            Loadout = new PlayerLoadout(42, 7, [.. tree.Roots.SelectMany(Under)]);
            ModSlotIds = [.. nodes[Main].Slots];
            return;

            IEnumerable<InventoryItem> Under(string id) => nodes[id].Slots.SelectMany(Under).Append(nodes[id]);
        }

        // How many of each place the loadout has.
        public static Dictionary<string, int> Places => new()
        {
            [PropertyNames.BackpackIndices] = Slots(Augment, TestGameData.Loadout.Branches.Backpack),
            [PropertyNames.BeltIndices] = Slots(Augment, TestGameData.Loadout.Branches.QuickUse),
            [PropertyNames.AuxiliaryIndices] = Slots(Augment, Rules.ExtraBranches(Rules.FrameAssetId(Augment))[0]),
            [PropertyNames.SafePocketIndices] = Slots(Augment, TestGameData.Loadout.Branches.SafePockets),
        };

        public PlayerLoadout Loadout { get; }

        public IReadOnlyList<Held> Items => _items;

        // The gun in the first weapon slot, and the ids of its mod slots.
        public string Main { get; }

        public string[] ModSlotIds { get; }

        private static long QuickUse => TestGameData.Data.Items.ByTechnicalName["DA_Item_HealingHoT_Small"].AssetId;

        private static long Allowed(long branch) => Rules.ByAsset[Rules.Container(Rules.FrameAssetId(Augment), branch).SlotAssetId].SlotConfig is SingleItemSlot slot
            ? slot.AllowedSlotAssetIds.First(Rules.SupportsCarriedItem) : throw new InvalidOperationException("No item goes there");

        private static InventoryItem New(long asset, long amount, double durability, double most) =>
            new(Guid.NewGuid().ToString("D"), asset, amount, [], durability, most, "", "test", 0);

        // A gun with a skin, and a mod in each of its mod slots from this one on.
        private InventoryItem Gun(int firstMod, long? asset = null)
        {
            InventoryItem gun = New(asset ?? Guns[0], 1, 65, 100);
            _skins[gun.InstanceId] = New(Rules.Skins.SlotOf(gun.GameAssetId)!.Skins[^1], 1, 1, 1);
            IReadOnlyList<long> modSlots = Rules.ModSlots(gun.GameAssetId);
            _mods[gun.InstanceId] =
            [
                .. modSlots.Select((modSlot, slot) => slot < firstMod ? null
                    : New(((SingleItemSlot)Rules.ByAsset[modSlot].SlotConfig!).AllowedSlotAssetIds.First(Rules.SupportsCarriedItem), 1, 80, 100)),
            ];
            return gun;
        }

        private void Put(string place, long branch, params InventoryItem?[] items)
        {
            _branches[branch] = items;
            foreach ((int slot, InventoryItem? item) in items.Index())
            {
                if (item is null)
                {
                    continue;
                }

                IEnumerable<string> mods = (_mods.GetValueOrDefault(item.InstanceId) ?? []).Index().Where(mod => mod.Item is not null).Select(mod => $"{mod.Index}:{mod.Item!.InstanceId}");
                mods = _skins.TryGetValue(item.InstanceId, out InventoryItem? skin) ? mods.Append($"{Rules.ModSlots(item.GameAssetId).Count}:{skin.InstanceId}") : mods;
                _items.Add((place, slot, item.InstanceId, item.GameAssetId, item.Amount, item.MaxDurability == 0 ? 1 : item.Durability / item.MaxDurability,
                    string.Join(' ', mods)));
            }
        }
    }
}
