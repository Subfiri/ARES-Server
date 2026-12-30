using Ares.Common.Game.Inventory;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using static Ares.Raid.World.Inventory.SimulationUnits;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// The switch of the item in hand, as the client's inventory state runs it: the item in hand is put away over its
/// put-away time, then the wanted one is drawn over its draw time. A switch is planned whole when it starts, so that any
/// frame's switch fields can be read from the plan.
/// </summary>
public sealed partial class RaidWeapons
{
    private readonly List<Era> _eras = [new(0, new HandState(new Held(null), null, new Held(null), null, null, WeaponProtocol.EquipPhaseIdle, 0), [])];
    private readonly List<ItemNode> _nodes = [];
    private readonly InventorySlots _slots = new();
    private Guid? _queued;
    private bool _reequipsGun;
    private uint _gunReturnedAt;

    /// <summary>
    /// A quick-use item's node in the character state: its layout, slot (the item's handle), lifetime in frames and the
    /// item's uses while it lives.
    /// </summary>
    private sealed class ItemNode(Guid item, int asset, QuickItemNodeLayout layout, int slot, uint from)
    {
        internal Guid Item { get; } = item;
        internal int Asset { get; } = asset;
        internal QuickItemNodeLayout Layout { get; } = layout;
        internal List<NodeUse> Uses { get; } = [];

        /// <summary>The uses of its secondary control; empty for an item without one.</summary>
        internal List<NodeUse> SecondaryUses { get; } = [];

        internal int Slot { get; } = slot;
        internal uint From { get; } = from;
        internal uint? To { get; set; }

        /// <summary>The frame from which the item in hand counts as gone from the belt; null while it is there.</summary>
        internal uint? InvalidFrom { get; set; }

        /// <summary>The camera the item is; null for other items.</summary>
        internal CameraNode? Camera { get; init; }

        internal bool Live(uint frame) => frame >= From && (To is not { } end || frame < end);
    }

    /// <summary>An item the inventory state names, with its node when it is a quick-use item; no item means the first carried gun.</summary>
    private readonly record struct Held(Guid? Item, ItemNode? Node = null);

    /// <summary>The inventory state's switch fields at one frame.</summary>
    private readonly record struct HandState(Held Current, Held? Target, Held PutAway, Guid? Offhand, Guid? LastWanted, int Phase, ulong Left);

    /// <summary>
    /// One step of a switch: the item in hand is put away over its put-away time, then the next one is drawn over its draw
    /// time. Each phase lasts at least one frame (a zero time shows the phase for one frame); the frame after the draw is idle.
    /// </summary>
    private sealed record Leg(uint Start, Held From, Held To, Held Target, ulong UnequipUnits, ulong EquipUnits, Guid? OffhandPuttingAway,
        Guid? OffhandAfter, Guid? LastWanted)
    {
        internal uint DrawStart => Start + Ticks(UnequipUnits);
        internal uint End => DrawStart + Ticks(EquipUnits);
    }

    /// <summary>A switch plan from <paramref name="Start"/>: the state it starts from, then its legs.</summary>
    private sealed record Era(uint Start, HandState Settled, IReadOnlyList<Leg> Legs)
    {
        /// <summary>The last leg, or <see langword="null"/> while the hand is settled.</summary>
        public Leg? LastLeg => Legs.Count == 0 ? null : Legs[^1];
    }

    private Era Latest => _eras[^1];

    /// <summary>The switch fields at a frame, from the latest plan that had started by then.</summary>
    private HandState State(uint frame)
    {
        Era era = _eras.LastOrDefault(entry => entry.Start <= frame) ?? _eras[0];
        if (era.Legs.LastOrDefault(entry => entry.Start <= frame) is not { } leg)
        {
            return era.Settled;
        }

        Held? shown = leg.To.Item == leg.Target.Item && leg.To.Node == leg.Target.Node ? null : leg.Target;
        if (frame < leg.DrawStart)
        {
            return new HandState(leg.From, leg.Target, leg.From, leg.OffhandPuttingAway, leg.LastWanted, WeaponProtocol.EquipPhaseUnequipping,
                leg.UnequipUnits - ((ulong)(frame - leg.Start) * PawnBlackboard.TimePerTick));
        }

        return frame < leg.End
            ? new HandState(leg.To, shown, leg.From, leg.OffhandAfter, leg.LastWanted, WeaponProtocol.EquipPhaseEquipping,
                leg.EquipUnits - ((ulong)(frame - leg.DrawStart) * PawnBlackboard.TimePerTick))
            : new HandState(leg.To, shown, leg.From, leg.OffhandAfter, leg.LastWanted, WeaponProtocol.EquipPhaseIdle, 0);
    }

    /// <summary>The leg under way at a frame (started and not yet idle), if any.</summary>
    private Leg? CurrentLeg(uint frame) => Latest.Legs.LastOrDefault(leg => leg.Start <= frame && frame < leg.End);

    /// <summary>
    /// Takes the client's equip request, if a new one came: it names the item it wants in hand, a firearm, the Raider Tool,
    /// empty hands or a quick-use item in the belt. Other targets keep the current item.
    /// </summary>
    private void TakeEquipRequest(WeaponInput input, uint frame, IReadOnlyDictionary<Guid, ulong>? itemObjects)
    {
        if (input.EquipChange == _handledEquipChange)
        {
            return;
        }

        _handledEquipChange = input.EquipChange;
        Guid? target = itemObjects?.Where(entry => entry.Value == input.EquipTarget).Select(entry => (Guid?)entry.Key).FirstOrDefault();
        switch (target)
        {
            case { } wanted when Equipped().Any(item => item?.Id == wanted) || Hand(InventoryBlackboard.MeleeSlot)?.Id == wanted
                || Hand(InventoryBlackboard.UnarmedSlot)?.Id == wanted:
                Request(wanted, frame);
                break;
            case { } quick when IsQuick(quick):
                QuickItemRequests++;
                Request(quick, frame);
                break;
        }

        Version++;
    }

    /// <summary>
    /// The interaction the gun in hand was put away for is over: the gun comes back into the hands with the next input frame,
    /// also when nothing may be equipped then (as with an object in the hands), unless another choice waits to be drawn.
    /// </summary>
    public void ReequipGun() => _reequipsGun = true;

    /// <summary>Whether the gun that comes back (<see cref="ReequipGun"/>) had yet to do so after an input frame.</summary>
    /// <param name="frame">The input frame.</param>
    /// <returns>Whether it comes back with a later frame.</returns>
    public bool GunReturnsAfter(uint frame) => _reequipsGun || frame < _gunReturnedAt;

    /// <summary>Draws the gun put away last again when it is still carried (<see cref="ReequipGun"/>); it answers no equip request.</summary>
    private void DrawPutAwayGun(uint frame)
    {
        if (!_reequipsGun)
        {
            return;
        }

        _reequipsGun = false;
        _gunReturnedAt = frame;
        if (_queued is { } queued && queued != Hand(InventoryBlackboard.MeleeSlot)?.Id)
        {
            return;
        }

        if (State(frame).PutAway is { Node: null, Item: { } gun } && InSlot(gun) is not null)
        {
            Request(gun, frame);
        }
    }

    /// <summary>Starts a switch, retargets one that is still putting a plain item away, or queues the request behind it.</summary>
    private void Request(Guid wanted, uint frame)
    {
        HandState now = State(frame);
        if (frame < Latest.LastLeg?.End)
        {
            Leg? leg = CurrentLeg(frame);
            if (leg is not null && Latest.Legs.Count == 1 && frame < leg.DrawStart && leg.OffhandPuttingAway is null && leg.From.Node is null
                && leg.To.Node is null && !IsQuick(wanted))
            {
                _eras[^1] = Latest with { Legs = [leg with { To = new Held(wanted), Target = new Held(wanted), EquipUnits = Units(Times(wanted).Equip) }] };
                _queued = null;
                return;
            }

            _queued = wanted;
            return;
        }

        _queued = null;
        if ((now.Current.Item ?? DefaultItem()) == wanted)
        {
            return;
        }

        Plan(now, wanted, frame);
    }

    /// <summary>
    /// Plans a switch from the settled state at <paramref name="start"/>. A firearm or hand item stays the offhand while a
    /// quick-use item is in hand. Another quick-use item replaces it directly and the offhand stays (another of the same item
    /// at once); for anything else, putting the quick-use item away draws the offhand back first, then switches on.
    /// </summary>
    private void Plan(HandState now, Guid wanted, uint start)
    {
        HeldFirearm? reloading = null;
        if (Active(Equipped(), now.Current.Item) is { } held && _guns.TryGetValue(held.Id, out HeldFirearm? gun))
        {
            // A reload or a bolt cycle stops running while the gun is put away; the end of the put-away interrupts it, also
            // when the switch turns back to the same gun. A bolt cycle still waited for stays waited for.
            if (gun.Reloading || gun.State == FirearmProtocol.BoltActionState)
            {
                gun.FrozenUnits ??= gun.Remaining(start - 1);
                reloading = gun;
            }
            else if (gun.State != FirearmProtocol.WaitForBoltActionState)
            {
                gun.State = WeaponProtocol.IdleState;
            }
        }

        Guid current = now.Current.Item ?? DefaultItem();
        List<Leg> legs = [];
        switch (now.Current.Node)
        {
            case { } from when now.Offhand is not null && Belt(wanted) is { } quick && QuickUseOf(quick.AssetIndex) is { } times:
            {
                if (quick.AssetIndex == from.Asset)
                {
                    Swap(now, from, new Held(wanted, Allocate(wanted, quick.AssetIndex, start)), start);
                    return;
                }

                // The item in hand is put away over its own put-away time, then the next one is drawn over its draw time.
                Held drawn = new(wanted, Allocate(wanted, quick.AssetIndex, start));
                legs.Add(new Leg(start, now.Current, drawn, drawn, Units(QuickUse(from.Asset).UnequipSeconds), Units(times.EquipSeconds), now.Offhand,
                    now.Offhand, now.LastWanted));
                break;
            }

            case { } node:
            {
                Guid offhand = now.Offhand ?? DefaultUnarmed();
                Guid target = IsQuick(wanted) ? offhand : wanted;
                Leg restore = new(start, now.Current, new Held(offhand), new Held(target), Units(QuickUse(node.Asset).UnequipSeconds), Units(ReEquipSeconds(offhand)),
                    now.Offhand, null, target);
                legs.Add(restore);
                if (IsQuick(wanted))
                {
                    _queued = wanted;
                }
                else if (wanted != offhand)
                {
                    legs.Add(Draw(offhand, wanted, restore.End + 1));
                }
                break;
            }

            default:
            {
                legs.Add(Draw(current, wanted, start));
                break;
            }
        }

        // A node lives while the inventory node names it: from its leg's start until a later leg puts something else away.
        foreach (Leg leg in legs)
        {
            foreach (ItemNode live in _nodes.Where(item => item.To is null && item != leg.From.Node && item != leg.To.Node && item.From <= leg.Start))
            {
                live.To = leg.Start;
            }
        }

        reloading?.PutAwayAt = legs[0].DrawStart;
        AddEra(new Era(start, now, legs));
    }

    /// <summary>
    /// Swaps the quick-use item in hand for another of the same item, with no put-away or draw: on the request frame the
    /// new one is in hand and still the target, the old one the item put away; from the next frame the new one is also the
    /// item put away and the old node is gone.
    /// </summary>
    private void Swap(HandState now, ItemNode from, Held drawn, uint start)
    {
        foreach (ItemNode live in _nodes.Where(item => item.To is null && item != from && item != drawn.Node && item.From <= start))
        {
            live.To = start;
        }

        from.To = start + 1;
        AddEra(new Era(start, now with { Current = drawn, Target = drawn, PutAway = now.Current }, []));
        AddEra(new Era(start + 1, now with { Current = drawn, PutAway = drawn }, []));
    }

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
    /// What becomes of a quick-use item that left the belt, used up or moved out of it. In hand, it stays until its use and any
    /// switch are over (<see cref="ReplaceItemInHand"/>); put away, its node is gone from this frame.
    /// </summary>
    private void DropQuickItemsOutsideTheBelt(uint frame)
    {
        if (_queued is { } queued && Belt(queued) is null && inventory.Containers[inventory.Loadout].Items.All(item => item?.Id != queued))
        {
            _queued = null;
        }

        HandState now = State(frame);
        ItemNode? left = now.Current.Node is { } held && Belt(held.Item) is null ? held : null;
        if (left is { InvalidFrom: null } && _using != left && now.Target is null)
        {
            left.InvalidFrom = frame;
            Version++;
        }

        if (frame < Latest.LastLeg?.End)
        {
            return;
        }

        if (left is not null)
        {
            if (_using != left && _queued is null)
            {
                ReplaceItemInHand(now, left, frame);
            }

            return;
        }

        List<ItemNode> gone = [.. _nodes.Where(node => node.Live(frame) && Belt(node.Item) is null)];
        if (gone.Count == 0)
        {
            return;
        }

        foreach (ItemNode node in gone)
        {
            node.To = frame;
        }

        AddEra(new Era(frame, now with { PutAway = now.PutAway.Node is { } away && gone.Contains(away) ? now.Current : now.PutAway }, []));
        Version++;
    }

    /// <summary>
    /// Replaces a quick-use item in hand that left the belt: another stack of the same item is in hand at once. Without one, the
    /// firearm or hand item held before is wanted again on this frame, and the switch to it starts with the next one: the item is
    /// put away over its own put-away time like any other.
    /// </summary>
    private void ReplaceItemInHand(HandState now, ItemNode left, uint frame)
    {
        if (inventory.Containers[inventory.Belt].Items.Concat(inventory.Containers[inventory.Auxiliary].Items)
            .FirstOrDefault(item => item?.AssetIndex == left.Asset) is { } another)
        {
            Swap(now, left, new Held(another.Id, Allocate(another.Id, left.Asset, frame)), frame);
        }
        else
        {
            Guid wanted = now.LastWanted is { } last && last != left.Item ? last : DefaultUnarmed();
            AddEra(new Era(frame, now with { Target = new Held(wanted) }, []));
            Plan(now, wanted, frame + 1);
        }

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
