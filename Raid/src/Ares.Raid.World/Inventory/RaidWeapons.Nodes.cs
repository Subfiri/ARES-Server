using Ares.Common.Game.Inventory;
using Ares.Raid.World.Movement;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using static Ares.Raid.World.Inventory.SimulationUnits;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// The simulation nodes that describe the items to the clients: the inventory node, one node per equipped firearm and
/// one per quick-use item in hand, with the slots and pages they take in the character state.
/// </summary>
public sealed partial class RaidWeapons
{
    private static readonly PendulumBitfieldField s_inventoryFlags =
        (PendulumBitfieldField)PendulumRegistry.Descriptors[WeaponProtocol.InventoryDescriptor].Fields[InventoryStateFields.FlagsField];

    /// <summary>
    /// Whether no frame may be sent for this tick: a thrown Snap Hook is out (its flight and pull are the client's own
    /// state until it is cleared or finished, <see cref="FinishHook"/>), or the inventory node would name an item without a node in the character state.
    /// </summary>
    /// <param name="frame">The frame's tick.</param>
    public bool HoldsFrames(uint frame) => _hookPower.HookOut(frame) || !Describable(frame);

    /// <summary>Something calls a thrown Snap Hook back without the client: the character is pushed.</summary>
    /// <param name="frame">Input frame from which no hook is out.</param>
    public void CallHookBack(uint frame)
    {
        if (_hookPower.CallBack(frame))
        {
            Version++;
        }
    }

    /// <summary>The input frame that threw the Snap Hook that is still out, or null when none is.</summary>
    public uint? HookThrownAt => _hookPower.ThrownAt;

    /// <summary>
    /// The character's movement was done with the thrown Snap Hook, which the client only says once it may throw the next one:
    /// not before its power is back, nor while a menu is open.
    /// </summary>
    /// <param name="frame">Input frame from which no hook is out.</param>
    public void FinishHook(uint frame)
    {
        if (_hookPower.Finish(frame))
        {
            Version++;
        }
    }

    /// <summary>
    /// Whether a frame can describe the tick: the inventory node names only items whose nodes the character state has.
    /// Frames for other clients need only this.
    /// </summary>
    /// <param name="frame">The frame's tick.</param>
    public bool Describable(uint frame) => Named(frame, State(frame));

    /// <summary>Whether the inventory state names an equip target at a frame: an item is being put away for another.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>Whether a target is set.</returns>
    public bool EquipTargetSet(uint frame) => State(frame).Target is not null;

    /// <summary>Weapon and item nodes and their references in the inventory simulation node.</summary>
    /// <exception cref="InvalidOperationException">No frame may be sent for this tick (<see cref="HoldsFrames"/>).</exception>
    public IReadOnlyList<PendulumVariable> Variables(uint frame, IReadOnlyDictionary<Guid, ulong>? itemObjects = null) =>
        HoldsFrames(frame)
            ? throw new InvalidOperationException("The inventory node would name an item without its node in the character state")
            : Nodes(frame, itemObjects, null, null);

    /// <summary>
    /// Weapon and item nodes as other clients see them: without item links, and with the node of a Snap Hook or a Grappling
    /// Hook carrying the hook's state (thrown, holding on, its target), which other clients draw the hook and its cable or
    /// rope from. Unlike the owner's frames, these go out while a hook is out.
    /// </summary>
    /// <param name="frame">The frame's tick.</param>
    /// <param name="hook">The character's Snap Hook use after the tick.</param>
    /// <param name="grapplingHook">The character's Grappling Hook use after the tick, or null for none.</param>
    /// <exception cref="InvalidOperationException">No frame may describe this tick (<see cref="Describable"/>).</exception>
    public IReadOnlyList<PendulumVariable> ObservedVariables(uint frame, SnapHookUse hook, GrapplingHookUse? grapplingHook = null) =>
        Describable(frame)
            ? Nodes(frame, null, hook, grapplingHook)
            : throw new InvalidOperationException("The inventory node would name an item without its node in the character state");

    /// <summary>
    /// Slots an earlier quick-use item node laid out that hold no node at this tick: the client keeps their place in the
    /// layout (a later node reuses the lowest free one).
    /// </summary>
    public IReadOnlyList<PendulumSlot> EmptyItemSlots(uint frame) => Slots().Empty(frame, slot => _nodes.Any(node => node.Slot == slot && node.Live(frame)));

    private List<PendulumVariable> Nodes(uint frame, IReadOnlyDictionary<Guid, ulong>? itemObjects, SnapHookUse? hook, GrapplingHookUse? grapplingHook)
    {
        ContainerItem?[] equipped = Equipped();
        List<PendulumVariable> result = [InventoryNode(frame, equipped, itemObjects, owned: hook is null)];
        // The Raider Tool and empty hands nodes link their item objects once the client knows them; the tool's also has its attack.
        foreach ((int slot, int handle, int field) in ((int, int, int)[])[(InventoryBlackboard.MeleeSlot, HandItemFields.RaiderToolHandle, HandItemFields.RaiderToolItemInstanceField),
            (InventoryBlackboard.UnarmedSlot, WeaponProtocol.UnarmedHandle, HandItemFields.UnarmedItemInstanceField)])
        {
            if (Hand(slot) is not { } item)
            {
                continue;
            }

            PendulumValue[] own =
            [
                .. itemObjects?.GetValueOrDefault(item.Id) is { } link and not 0 ? [new PendulumIntegerValue(field, link)] : Array.Empty<PendulumValue>(),
                .. handle == HandItemFields.RaiderToolHandle ? SwingValues(frame) : [],
            ];
            if (own.Length == 0)
            {
                continue;
            }

            PendulumVariable node = PawnBlackboard.InitialState.Single(variable => variable.Slot == handle);
            result.Add(node with { Values = [.. node.Values.Where(value => own.All(changed => changed.Field != value.Field)), .. own] });
        }

        InventorySlots slots = Slots();
        for (int index = 0; index < equipped.Length; index++)
        {
            if (equipped[index] is { } item)
            {
                result.Add(FirearmNode(index, slots.GunPosition(index), item, frame, itemObjects?.GetValueOrDefault(item.Id) ?? 0));
            }
        }

        // A quick-use item in hand, or being drawn or put away, has its own node.
        result.AddRange(_nodes.Where(node => node.Live(frame)).Select(node => new PendulumVariable(node.Slot, slots.ItemPosition(node.Slot),
            node.Layout.Pages, node.Layout.Descriptor,
            [
                new PendulumIntegerValue(node.Layout.NodeDataField, Signed(QuickItemProtocol.ItemNodeDataId)),
                new PendulumIntegerValue(node.Layout.AssetField, (ulong)node.Asset),
                new PendulumIntegerValue(node.Layout.DurabilityField, NodeDurability(node)),
                new PendulumIntegerValue(node.Layout.ItemInstanceField, itemObjects?.GetValueOrDefault(node.Item) ?? 0),
                .. hook is { } use && node.Asset == _items.SnapHookIndex ? use.ItemNodeValues(node.From) : [],
                .. grapplingHook is { } rope && node.Asset == _items.GrapplingHookIndex ? rope.ItemNodeValues(node.From) : [],
                .. UseValues(node, frame),
                .. DetectionValues(node, frame),
                .. CameraValues(node, frame),
            ])));
        return result;
    }

    /// <summary>
    /// The inventory node: the equipped handles, the switch, gadget power, the fire buffer, the spread and recoil, and the
    /// ammunition reserve. Other clients are never sent the values of the spread and recoil, only their flags, so a node for
    /// them (not <paramref name="owned"/>) goes without.
    /// </summary>
    private PendulumVariable InventoryNode(uint frame, ContainerItem?[] equipped, IReadOnlyDictionary<Guid, ulong>? itemObjects, bool owned)
    {
        HandState hand = State(frame);
        PendulumVariable template = PawnBlackboard.InitialState.Single(item => item.Slot == WeaponProtocol.InventorySlot);
        List<PendulumValue> values = [.. template.Values];
        int main = equipped[0] is null ? WeaponProtocol.InvalidHandle : WeaponProtocol.FirstWeaponSlot;
        int secondary = equipped[1] is null ? WeaponProtocol.InvalidHandle : WeaponProtocol.FirstWeaponSlot + 1;
        Set(WeaponProtocol.InventoryPrimaryField, (ulong)main);
        Set(WeaponProtocol.InventorySecondaryField, (ulong)secondary);
        Set(WeaponProtocol.InventoryCurrentField, (ulong)Handle(hand.Current));
        Set(WeaponProtocol.InventoryTargetField, hand.Target is { } target ? (ulong)Handle(target) : WeaponProtocol.NoItemHandle);
        Set(WeaponProtocol.InventoryUnequipFromField, (ulong)Handle(hand.PutAway));
        // An empty offhand is the no-item handle (254); the invalid handle makes the client draw the Raider Tool.
        Set(WeaponProtocol.InventoryOffhandField, hand.Offhand is { } offhand ? (ulong)Handle(offhand) : WeaponProtocol.NoItemHandle);
        Set(WeaponProtocol.InventoryEquipPhaseField, (ulong)hand.Phase);
        Set(WeaponProtocol.InventoryEquipTimerField, Signed(checked((int)hand.Left)));
        Set(WeaponProtocol.InventoryLastWantedField, (ulong)Handle(hand.LastWanted));
        Set(WeaponProtocol.InventoryEquipChangeField, _changeByFrame.GetValueOrDefault(frame, _handledEquipChange));
        Set(QuickItemProtocol.GadgetPowerField, _hookPower.FieldValue(frame));
        foreach (PendulumIntegerValue buffered in FireBufferValues(frame, Flags()))
        {
            Set(buffered.Field, buffered.Value);
        }

        Set(InventoryStateFields.FlagsField, HandlingFlags(frame, Flags()));
        if (owned)
        {
            foreach (PendulumIntegerValue handling in HandlingValues(frame, itemObjects))
            {
                Set(handling.Field, handling.Value);
            }
        }

        // The reserve holds the carried rounds of each ammunition the inventory state counts, in its order.
        Set(WeaponProtocol.ReserveCountField, checked((ulong)_items.AmmoTypes.Count));
        values.RemoveAll(value => value.Field == WeaponProtocol.ReserveArrayField);
        values.Add(new PendulumArrayValue(WeaponProtocol.ReserveArrayField,
            [.. _items.AmmoTypes.Select((ammo, index) => new PendulumArrayElement(index,
                [new PendulumIntegerValue(0, Signed(ammo is { } rounds ? inventory.Rounds(rounds) : 0))]))]));
        return template with { Values = values };

        ulong Flags() => values.OfType<PendulumIntegerValue>().LastOrDefault(value => value.Field == InventoryStateFields.FlagsField)?.Value ?? s_inventoryFlags.Default;

        void Set(int field, ulong value)
        {
            values.RemoveAll(item => item.Field == field);
            values.Add(new PendulumIntegerValue(field, value));
        }
    }

    /// <summary>
    /// The node of the firearm in weapon slot <paramref name="index"/>: what every firearm has, at the fields its kind has
    /// it, and the values of its kind.
    /// </summary>
    private PendulumVariable FirearmNode(int index, int position, ContainerItem item, uint frame, ulong itemObject)
    {
        HeldFirearm gun = Get(item);
        FirearmNodeLayout layout = NodeLayout(item);
        return new PendulumVariable(WeaponProtocol.FirstWeaponSlot + index, position, layout.Pages, layout.Descriptor,
            [.. FirearmValues(gun, item, frame, itemObject).Select(value => value with { Field = layout.Field(value.Field) }), .. gun.Firing.NodeValues()]);
    }

    /// <summary>What a firearm's node holds, by the fields of the plain weapon node.</summary>
    private PendulumValue[] FirearmValues(HeldFirearm gun, ContainerItem item, uint frame, ulong itemObject)
    {
        ItemDefinition row = _items.Carried[item.AssetIndex];
        FirearmStats stats = Stats(item);
        return
        [
            new PendulumIntegerValue(WeaponProtocol.WeaponNodeDataField, Signed(WeaponProtocol.WeaponNodeDataId)),
            new PendulumIntegerValue(WeaponProtocol.WeaponAssetField, item.AssetIndex),
            new PendulumIntegerValue(WeaponProtocol.WeaponItemInstanceField, itemObject),
            // The skin the item wears; -1 selects the item's own model rather than the first skin.
            new PendulumIntegerValue(WeaponProtocol.WeaponVisualIndexField, Signed(item.Skin?.Index ?? inventory.WeaponVisualIndex(item))),
            new PendulumIntegerValue(WeaponProtocol.WeaponItemCountField, Signed(1)),
            new PendulumIntegerValue(WeaponProtocol.WeaponDurabilityField, (ulong)(item.Durability * WeaponProtocol.DurabilityMaximum)),
            new PendulumIntegerValue(WeaponProtocol.WeaponFlagsField, WeaponProtocol.ConsumeAmmoMask | WeaponProtocol.PlayFiringEffectsMask
                | (stats.BlocksSprint ? (ulong)WeaponProtocol.BlockSprintMask : 0) | (gun.WantExitReload ? FirearmProtocol.WantExitReloadMask : 0)
                | gun.Firing.NodeFlags),
            new PendulumIntegerValue(WeaponProtocol.WeaponEquipTimeField, Units(EquipSeconds(row, stats))),
            new PendulumIntegerValue(WeaponProtocol.WeaponUnequipTimeField, Units(stats.UnequipSeconds(row.UnequipSeconds))),
            new PendulumIntegerValue(WeaponProtocol.WeaponOffhandEquipTimeField, Units(stats.EquipSeconds(row.ReEquipFromItemSeconds))),
            new PendulumIntegerValue(WeaponProtocol.WeaponOffhandUnequipTimeField, Units(stats.UnequipSeconds(row.UnequipToItemsSeconds))),
            new PendulumIntegerValue(WeaponProtocol.WeaponReloadTimeField, Units(stats.ReloadSeconds)),
            new PendulumIntegerValue(WeaponProtocol.WeaponZoomTimeField, Units(stats.ZoomSeconds)),
            new PendulumIntegerValue(WeaponProtocol.WeaponAmmoField, (ulong)item.AmmoInClip),
            new PendulumIntegerValue(WeaponProtocol.WeaponReadyTimeField, Signed(checked((int)gun.Remaining(frame)))),
            new PendulumIntegerValue(WeaponProtocol.WeaponFireCooldownField, gun.FireCooldown(frame)),
            new PendulumIntegerValue(WeaponProtocol.WeaponShotCountField, Signed(gun.Shots)),
            new PendulumIntegerValue(WeaponProtocol.WeaponAmmoIndexField, checked((ulong)AmmoIndex(item))),
            new PendulumIntegerValue(FirearmProtocol.ConsecutiveShotsField, checked((ulong)gun.ConsecutiveShots)),
            new PendulumIntegerValue(WeaponProtocol.WeaponBurstSizeField, checked((ulong)gun.BurstSize)),
            new PendulumIntegerValue(WeaponProtocol.WeaponClipSizeField, checked((ulong)stats.ClipSize)),
            new PendulumIntegerValue(WeaponProtocol.WeaponStateField, (ulong)gun.State),
            new PendulumIntegerValue(WeaponProtocol.WeaponFiringModeField, (ulong)stats.FiringMode),
            new PendulumIntegerValue(WeaponProtocol.WeaponReloadStepField, checked((ulong)(gun.ReloadStep + WeaponProtocol.ReloadStepBias))),
            new PendulumIntegerValue(FirearmProtocol.ChargeProgressField, FirearmProtocol.ChargeProgress(gun.Firing.ChargeProgress)),
            new PendulumIntegerValue(WeaponProtocol.WeaponFireRateField, (ulong)Math.Round(stats.FireRate * WeaponProtocol.FireRateSteps / WeaponProtocol.FireRateMaximum)),
            new PendulumIntegerValue(FirearmProtocol.CooldownTimeField, FirearmProtocol.CooldownTime(stats.CooldownSeconds)),
            new PendulumIntegerValue(WeaponProtocol.WeaponQualityField, checked((ulong)(item.Quality + WeaponProtocol.QualityBias))),
            // The client indexes one state per authored mod slot of the linked item, and works the weapon's values out of them.
            new PendulumIntegerValue(WeaponProtocol.WeaponModSlotCountField, checked((ulong)stats.Firearm.ModSlots.Count)),
            new PendulumIntegerValue(FirearmProtocol.ModStatesVersionField, (ulong)gun.ModStatesVersion),
            new PendulumArrayValue(WeaponProtocol.WeaponModSlotStatesField,
                [.. inventory.ModStates(item).Select((state, entry) => new PendulumArrayElement(entry, [new PendulumIntegerValue(0, state)]))]),
            .. BashValues(gun, frame),
        ];
    }

    /// <summary>Whether every quick-use item the frame's inventory node names has its node at that frame.</summary>
    private bool Named(uint frame, HandState hand)
    {
        InventorySlots slots = Slots();
        return new[] { hand.Current, hand.Target ?? default, hand.PutAway }.All(held => held.Node is { } node
            ? node.Live(frame) && !slots.HoldsGun(node.Slot)
            : held.Item is not { } item || !IsQuick(item))
            && _nodes.Where(node => node.Live(frame)).All(node => !slots.HoldsGun(node.Slot));
    }

    private (int, int, int, int, int, int, int) Signature(uint frame, HandState hand) =>
        (Handle(hand.Current), hand.Target is { } target ? Handle(target) : WeaponProtocol.NoItemHandle, Handle(hand.PutAway),
            hand.Offhand is { } offhand ? Handle(offhand) : WeaponProtocol.NoItemHandle, hand.Phase, Handle(hand.LastWanted),
            _nodes.Where(node => node.Live(frame)).Aggregate(0, (mask, node) => mask | (1 << (node.Slot & 31))));

    /// <summary>The slots of the guns and quick-use items, with the guns the loadout holds now.</summary>
    private InventorySlots Slots()
    {
        ContainerItem?[] equipped = Equipped();
        for (int index = 0; index < equipped.Length; index++)
        {
            _slots.SetGun(index, equipped[index] is { } gun ? NodeLayout(gun) : null);
        }

        return _slots;
    }

    private FirearmNodeLayout NodeLayout(ContainerItem gun) => FirearmNodes.ByScriptClass[Stats(gun).Firearm.ScriptClass];

    private int Handle(Held held) => held.Node?.Slot ?? Handle(held.Item);

    /// <summary>Inventory node handle of a firearm or hand item; no choice means the first carried gun, else empty hands.</summary>
    private int Handle(Guid? item)
    {
        ContainerItem?[] equipped = Equipped();
        int held = Active(equipped, item) is { } gun ? Array.IndexOf(equipped, gun) : -1;
        return held >= 0 ? WeaponProtocol.FirstWeaponSlot + held
            : item is { } chosen && Hand(InventoryBlackboard.MeleeSlot)?.Id == chosen ? HandItemFields.RaiderToolHandle
            : WeaponProtocol.UnarmedHandle;
    }
}
