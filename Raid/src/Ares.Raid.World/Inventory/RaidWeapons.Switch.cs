using Ares.Common.Game.Inventory;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using static Ares.Raid.World.Inventory.SimulationUnits;

namespace Ares.Raid.World.Inventory;

    private void AddEra(Era era)
    {
        _eras.Add(era);
        if (_eras.Count > 8)
        {
            _eras.RemoveAt(0);
        }
    }

    /// <summary>One leg from a firearm or hand item to the wanted item; a quick-use item gets a new node.</summary>
    private Leg Draw(Guid from, Guid wanted, uint start)
    {
        if (Belt(wanted) is not { } quick || QuickUseOf(quick.AssetIndex) is not { } times)
        {
            return new Leg(start, new Held(from), new Held(wanted), new Held(wanted), Units(Times(from).Unequip), Units(Times(wanted).Equip), null, null, from);
        }

        ItemNode node = Allocate(wanted, quick.AssetIndex, start);
        Held drawn = new(wanted, node);
        return new Leg(start, new Held(from), drawn, drawn, Units(UnequipToItemsSeconds(from)), Units(times.EquipSeconds), from, from, from);
    }

    /// <summary>A new node for a quick-use item, in a slot no other node holds (<see cref="InventorySlots.Allocate"/>).</summary>
    private ItemNode Allocate(Guid item, int asset, uint frame)
    {
        CameraNode? camera = DrawnCamera(item, asset);
        QuickItemNodeLayout layout = camera is not null ? QuickItemNodes.CameraNode
            : asset == _items.SnapHookIndex ? QuickItemNodes.SnapHookNode
            : asset == _items.GrapplingHookIndex ? QuickItemNodes.GrapplingHookNode
            : _items.Traits.Of(asset).Detector is not null ? QuickItemNodes.MetalDetectorNode
            : QuickItemNodes.PlainItemNode;
        int slot = Slots().Allocate(layout.Pages, frame, slot => _nodes.Any(node => node.Slot == slot && (node.To is null || node.Live(frame))));
        _nodes.RemoveAll(node => node.To is { } end && end + 64 < frame);
        ItemNode created = new(item, asset, layout, slot, frame) { Camera = camera };
        _nodes.Add(created);
        return created;
    }

    /// <summary>
    /// A quick-use item that left the belt ends whatever named it: in hand it leaves empty hands; put away or being drawn,
    /// the item in hand stays. Its node is gone from this frame.
    /// </summary>
    private void DropQuickItemsOutsideTheBelt(uint frame)
    {
        if (_queued is { } queued && Belt(queued) is null && inventory.Containers[inventory.Loadout].Items.All(item => item?.Id != queued))
        {
            _queued = null;
        }

        List<ItemNode> gone = [.. _nodes.Where(node => (node.To is null || node.Live(frame)) && Belt(node.Item) is null)];
        if (gone.Count == 0)
        {
            return;
        }

        HandState now = State(frame);
        Held current = now.Current.Node is { } held && gone.Contains(held) ? new Held(DefaultUnarmed()) : now.Current;
        Held putAway = now.PutAway.Node is { } away && gone.Contains(away) ? current : now.PutAway;
        HandState settled = new(current, null, putAway, current.Node is null ? null : now.Offhand, now.LastWanted, WeaponProtocol.EquipPhaseIdle, 0);
        foreach (ItemNode node in _nodes.Where(node => node.To is null || node.To > frame))
        {
            if (node != settled.Current.Node && node != settled.PutAway.Node)
            {
                node.To = frame;
            }
        }

        AddEra(new Era(frame, settled, []));
        Version++;
    }

    /// <summary>
    /// A firearm that left the loadout's two weapon slots ends whatever named it: a queued switch to it is cleared, and a
    /// hand state or running switch that names it settles to the remaining carried firearm or empty hands from this frame.
    /// </summary>
    private void DropFirearmsOutsideTheLoadout(uint frame)
    {
        if (_queued is { } queued && IsDroppedFirearm(queued))
        {
            _queued = null;
        }

        HandState now = State(frame);
        bool currentGone = now.Current.Node is null && IsDroppedFirearm(now.Current.Item);
        bool targetGone = now.Target is { Node: null } target && IsDroppedFirearm(target.Item);
        bool putAwayGone = now.PutAway.Node is null && IsDroppedFirearm(now.PutAway.Item);
        bool offhandGone = IsDroppedFirearm(now.Offhand);
        bool lastWantedGone = IsDroppedFirearm(now.LastWanted);
        bool legGone = Latest.Legs.Any(leg => leg.Start <= frame && frame < leg.End
            && ((leg.From.Node is null && IsDroppedFirearm(leg.From.Item))
                || (leg.To.Node is null && IsDroppedFirearm(leg.To.Item))
                || (leg.Target.Node is null && IsDroppedFirearm(leg.Target.Item))
                || IsDroppedFirearm(leg.OffhandPuttingAway)
                || IsDroppedFirearm(leg.OffhandAfter)
                || IsDroppedFirearm(leg.LastWanted)));
        if (!currentGone && !targetGone && !putAwayGone && !offhandGone && !lastWantedGone && !legGone)
        {
            return;
        }

        Guid fallback = DefaultItem();
        Held current = currentGone ? new Held(fallback) : now.Current;
        Held putAway = putAwayGone ? current : now.PutAway;
        Guid? offhand = offhandGone ? (current.Node is null ? null : fallback) : now.Offhand;
        Guid? lastWanted = lastWantedGone ? current.Item : now.LastWanted;
        HandState settled = new(current, null, putAway, offhand, lastWanted, WeaponProtocol.EquipPhaseIdle, 0);
        AddEra(new Era(frame, settled, []));
        Version++;
    }

    private bool IsDroppedFirearm(Guid? item) =>
        item is { } id
        && InSlot(id) is null
        && Hand(InventoryBlackboard.MeleeSlot)?.Id != id
        && Hand(InventoryBlackboard.UnarmedSlot)?.Id != id
        && _nodes.All(node => node.Item != id);

    /// <summary>A request that arrived during a switch starts the frame after that switch is over.</summary>
    private void StartQueuedSwitch(uint frame)
    {
        uint start = Latest.LastLeg is { } last ? last.End + 1 : frame;
        if (_queued is not { } wanted || start > frame)
        {
            return;
        }

        _queued = null;
        HandState now = State(start);
        if (now.Current.Item is { } held && held == wanted)
        {
            return;
        }

        Plan(now, wanted, start);
    }

    /// <summary>Authored put-away and draw durations of a firearm or hand item.</summary>
    private (double Unequip, double Equip) Times(Guid item) => Handle(item) switch
    {
        HandItemFields.RaiderToolHandle => (_items.RaiderTool.UnequipSeconds, _items.RaiderTool.EquipSeconds),
        WeaponProtocol.UnarmedHandle => (_items.Unarmed.UnequipSeconds, _items.Unarmed.EquipSeconds),
        _ => (Stats(Gun(item)).UnequipSeconds(GunItem(item).UnequipSeconds), EquipSeconds(GunItem(item), Stats(Gun(item)))),
    };

    /// <summary>Time to put a firearm or hand item away for a quick-use item (a firearm's from its node's offhand unequip time).</summary>
    private double UnequipToItemsSeconds(Guid item) => Handle(item) switch
    {
        HandItemFields.RaiderToolHandle => _items.RaiderTool.UnequipToItemsSeconds,
        WeaponProtocol.UnarmedHandle => _items.Unarmed.UnequipToItemsSeconds,
        _ => Stats(Gun(item)).UnequipSeconds(GunItem(item).UnequipToItemsSeconds),
    };

    /// <summary>Time to draw a firearm or hand item back after a quick-use item (a firearm's from its node's offhand equip time).</summary>
    private double ReEquipSeconds(Guid item) => Handle(item) switch
    {
        HandItemFields.RaiderToolHandle => _items.RaiderTool.ReEquipFromItemSeconds,
        WeaponProtocol.UnarmedHandle => _items.Unarmed.ReEquipFromItemSeconds,
        _ => Stats(Gun(item)).EquipSeconds(GunItem(item).ReEquipFromItemSeconds),
    };

    private QuickUseTimes QuickUse(int asset) => QuickUseOf(asset) ?? throw new InvalidOperationException("Not a quick-use item");

    private QuickUseTimes? QuickUseOf(int asset) =>
        _items.Traits.Of(asset).QuickUse
        ?? (asset is >= 0 and <= ushort.MaxValue
            && _items.Gadgets.ContainsKey((ushort)asset)
            && _items.Carried.TryGetValue((ushort)asset, out ItemDefinition? item)
                ? new QuickUseTimes(item.UnequipSeconds, item.EquipSeconds)
                : null);
}
