using Ares.Raid.World.Actors;
using Ares.Raid.World.Healing;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using static Ares.Raid.World.Inventory.SimulationUnits;

namespace Ares.Raid.World.Inventory;

/// <summary>A completed use of a healing item, waiting for its effect to be applied to the raider.</summary>
/// <param name="Item">What the item restores.</param>
/// <param name="ItemId">Inventory identity of the used item (a consumed item leaves its stack on the next frame).</param>
/// <param name="Frame">Input frame the use completed on.</param>
public sealed record CompletedUse(HealingItemDefinition Item, Guid ItemId, uint Frame)
{
    /// <summary>Network id of the other raider's character it was used on; null for a use on oneself or of a revive item.</summary>
    public ulong? Target { get; init; }
}

/// <summary>A standard timed grenade thrown by a raider, waiting to spawn in the raid world.</summary>
/// <param name="Definition">Extracted game data for the grenade.</param>
/// <param name="ItemId">Inventory identity of the consumed grenade item.</param>
/// <param name="Frame">Input frame the throw was released on.</param>
/// <param name="ChargeFactor">Share of its highest launch speed it is thrown with.</param>
public sealed record ThrownGrenade(ThrowableDefinition Definition, Guid ItemId, uint Frame, double ChargeFactor = 1);

/// <summary>The use state of an item as its item object shares it (<c>BeingUsedData</c>).</summary>
/// <param name="Item">Inventory identity of the item.</param>
/// <param name="BeingUsed">Whether the item's primary use runs.</param>
/// <param name="EndReason">Why the use ended; null while it runs.</param>
public readonly record struct ItemUseState(Guid Item, bool BeingUsed, ItemEndUseReason? EndReason)
{
    /// <summary>Whether the item's secondary use runs (<c>SecondaryBeingUsedData</c>); null before it ran.</summary>
    public bool? SecondaryBeingUsed { get; init; }

    /// <summary>Whether the item puts something down (<c>UDeployableItem</c>), whose object has members of its own.</summary>
    public bool PutsDown { get; init; }

    /// <summary>Whether the item is a Door Blocker (<c>UDoorBlockerItem</c>), whose object shares since when it is being put up.</summary>
    public bool BarsDoor { get; init; }

    /// <summary>What is being put down while the use runs; null for other items.</summary>
    public MineBeingPlaced? Placing { get; init; }
}

/// <summary>
/// The use of a healing item, a mine or an Emperor Beacon in hand. What is put down follows the same course: its place is found as the use starts, which
/// ends at once where there is none, and checked again at the end of the hold. A use starts from a buffered primary press (also one made while the item was being
/// drawn) on a frame the item runs its update, with the use allowed and the healing rules allowing it on the raider's
/// vitals; it lasts until the primary control is released. Releasing the control, putting the item away, a blocked
/// primary control or the client's cancel end it on that frame. After the item's hold time, counted in input frames, its
/// hold timer completes it: the rules are checked again, the use ends and the completion waits in
/// <see cref="TakeCompletedUses"/> for its effect. One item leaves the used stack with the completion, so that nothing
/// done to the stack afterwards can keep it; the item node shows that and the end one frame later.
/// </summary>
public sealed partial class RaidWeapons
{
    private readonly Func<RaiderVitals> _healingVitals = healingVitals ?? (() => UnmodelledVitals(inventory, data.PlayerHealth.MaxHealth));
    private readonly List<CompletedUse> _completedUses = [];
    private readonly List<PlacedMine> _placedMines = [];
    private readonly List<PlacedTrap> _placedTraps = [];
    private readonly List<PlacedDoorBlocker> _placedDoorBlockers = [];
    private readonly List<PlacedBeacon> _placedBeacons = [];
    private readonly List<PlacedBarricade> _placedBarricades = [];
    private readonly List<PutUpZipline> _putUpZiplines = [];
    private readonly List<ThrownGrenade> _thrownGrenades = [];
    private readonly Dictionary<Guid, uint> _lastCompletion = [];
    private readonly Dictionary<int, HandItemUse?> _itemUses = [];
    private ItemNode? _using;
    private Guid? _cancelRequested;
    private (Guid Item, NodeUse Use)? _latestUse;

    /// <summary>One use of an item while its node lives, from its start frame to the frame its node shows its end.</summary>
    private sealed class NodeUse(HandItemUse item, uint start, MineBeingPlaced? placing)
    {
        internal HandItemUse Item { get; } = item;
        internal uint Start { get; } = start;

        /// <summary>Where the item is being put down, found as the use started; null for other items, or where it cannot go.</summary>
        internal MineBeingPlaced? Placing { get; } = placing;

        /// <summary>Where the zipline goes that is put up; null for other items, or where it cannot go.</summary>
        internal ZiplinePlace? Zipline { get; init; }

        /// <summary>Network id of the character a secondary use is on, or of the door a Door Blocker goes on; 0 for none.</summary>
        internal ulong Target { get; init; }

        /// <summary>Whether the item puts something down or up that cannot go where the raider aims at.</summary>
        internal bool Misplaced => (Item.NeedsPlace && Placing is null) || (Item.Zipline is not null && Zipline is null);

        /// <summary>The frame the use ended on, which its item object shows.</summary>
        internal uint? End { get; private set; }

        /// <summary>
        /// The frame the item node shows the end from: the end frame for an end the frame's input decides, the frame after
        /// for one the hold timer decides.
        /// </summary>
        internal uint? NodeEnd { get; private set; }

        internal ItemEndUseReason Reason { get; private set; }

        /// <summary>Whether the frame the node shows the end from was applied.</summary>
        internal bool Shown { get; set; }

        /// <summary>The frame the node shows that one item left the stack for the use, or null when none did.</summary>
        internal uint? TakenAt { get; set; }

        /// <summary>The frame a Powered Descender's use paid its switch-on cost on, which its node shows until the end; null before.</summary>
        internal uint? CostPaidAt { get; set; }

        internal bool Running(uint frame) => frame >= Start && (NodeEnd is not { } end || frame < end);

        internal void Finish(uint frame, ItemEndUseReason reason, bool timed)
        {
            End = frame;
            NodeEnd = timed ? frame + 1 : frame;
            Reason = reason;
        }
    }

    /// <summary>Item uses that ran to their end.</summary>
    public int CompletedItemUses { get; private set; }

    /// <summary>
    /// Supplies the vitals of the downed player a revive item targets (<see cref="HealingEffectKind.Revive"/>). When null,
    /// <c>_healingVitals</c> is checked instead.
    /// </summary>
    public Func<HealingItemDefinition, RaiderVitals>? DefibTargetVitals { get; set; }

    // The latest primary use as the used item's object shares it, or null before any.
    private ItemUseState? PrimaryUseState => _latestUse is { } latest
        ? new ItemUseState(latest.Item, latest.Use.End is null, latest.Use.End is null ? null : latest.Use.Reason)
        {
            PutsDown = latest.Use.Item.PutsDown,
            BarsDoor = latest.Use.Item.DoorBlocker is not null,
            Placing = latest.Use.End is null ? latest.Use.Placing : null,
        }
        : null;

    /// <summary>
    /// The vitals the healing rules read when no raider's vitals are given: no health of the raider's maximum, so health
    /// items can be used, and the equipped shield's charge of its maximum.
    /// </summary>
    /// <param name="inventory">The raider's inventory.</param>
    /// <param name="maxHealth">The raider's maximum health.</param>
    /// <returns>The vitals.</returns>
    public static RaiderVitals UnmodelledVitals(RaidInventory inventory, double maxHealth)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        double shieldMax = inventory.Shield is { } shield && inventory.Items.Shields.TryGetValue(shield.AssetIndex, out ShieldDefinition? type)
            ? type.MaxArmorHealth
            : 0;
        return new RaiderVitals(0, maxHealth, false, inventory.ShieldHealth, shieldMax, false, false);
    }

    /// <summary>The client cancelled the use of an item (<c>Server_CancelUse</c>): a running use of it ends with the next input frame.</summary>
    /// <param name="item">Inventory identity of the item.</param>
    public void CancelUse(Guid item) => _cancelRequested = item;

    /// <summary>Whether the item in hand is one the raider can put down or up, so that <see cref="Apply"/> needs to know where.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>True when it is.</returns>
    public bool PutsDownInHand(uint frame) => UseInHand(State(frame)) is { NeedsPlace: true } or { Zipline: not null };

    /// <summary>The healing item uses that completed since the last call, oldest first.</summary>
    /// <returns>The completed uses.</returns>
    public IReadOnlyList<CompletedUse> TakeCompletedUses()
    {
        CompletedUse[] completed = [.. _completedUses];
        _completedUses.Clear();
        return completed;
    }

    /// <summary>The mines put down since the last call, oldest first.</summary>
    /// <returns>The mines.</returns>
    public IReadOnlyList<PlacedMine> TakePlacedMines()
    {
        PlacedMine[] placed = [.. _placedMines];
        _placedMines.Clear();
        return placed;
    }

    /// <summary>The traps, flags and boxes put down since the last call, oldest first.</summary>
    /// <returns>The traps.</returns>
    public IReadOnlyList<PlacedTrap> TakePlacedTraps()
    {
        PlacedTrap[] placed = [.. _placedTraps];
        _placedTraps.Clear();
        return placed;
    }

    /// <summary>The Door Blockers put up since the last call, oldest first.</summary>
    /// <returns>The Door Blockers.</returns>
    public IReadOnlyList<PlacedDoorBlocker> TakePlacedDoorBlockers()
    {
        PlacedDoorBlocker[] placed = [.. _placedDoorBlockers];
        _placedDoorBlockers.Clear();
        return placed;
    }
    /// <summary>The Emperor Beacons set down since the last call, oldest first.</summary>
    /// <returns>The beacons.</returns>
    public IReadOnlyList<PlacedBeacon> TakePlacedBeacons()
    {
        PlacedBeacon[] placed = [.. _placedBeacons];
        _placedBeacons.Clear();
        return placed;
    }

    /// <summary>The barricades put down since the last call, oldest first.</summary>
    /// <returns>The barricades.</returns>
    public IReadOnlyList<PlacedBarricade> TakePlacedBarricades()
    {
        PlacedBarricade[] placed = [.. _placedBarricades];
        _placedBarricades.Clear();
        return placed;
    }

    /// <summary>The ziplines put up since the last call, oldest first.</summary>
    /// <returns>The ziplines.</returns>
    public IReadOnlyList<PutUpZipline> TakePutUpZiplines()
    {
        PutUpZipline[] placed = [.. _putUpZiplines];
        _putUpZiplines.Clear();
        return placed;
    }

    /// <summary>The standard timed grenades thrown since the last call, oldest first.</summary>
    /// <returns>The thrown grenades.</returns>
    public IReadOnlyList<ThrownGrenade> TakeThrownGrenades()
    {
        ThrownGrenade[] thrown = [.. _thrownGrenades];
        _thrownGrenades.Clear();
        return thrown;
    }

    /// <summary>Ends, completes or starts the use of the item in hand for one input frame.</summary>
    private void UseItem(WeaponInput input, uint frame, HandState hand, MinePlacing? placing, Guid? cancelled)
    {
        if (_using is { } node && node.Uses[^1] is { End: null } running)
        {
            if (cancelled == node.Item || hand.Current.Node != node || hand.Phase == WeaponProtocol.EquipPhaseUnequipping || Belt(node.Item) is null
                || input.FireBlocked || (running.Item.Detector is { } detector && !KeepDetecting(detector, node.Item, frame))
                || (running.Item.Throwable is { } charging && ChargeOf(charging, HeldSeconds(running, frame)).GivesUp))
            {
                End(node, running, frame, ItemEndUseReason.Cancelled, timed: false);
            }
            else if (running.Item.Completes(frame - running.Start))
            {
                Complete(node, running, frame, placing);
            }
            else if (_fireDown && !input.FireDown)
            {
                if (running.Item.Throwable is { } throwable)
                {
                    ReleaseThrowable(node, running, frame, throwable);
                }
                else
                {
                    // A release ends the use; a use started from a press released before the item could take it runs on.
                    End(node, running, frame, running.Item.ReleaseReason, timed: false);
                }
            }
        }

        if (_using is not null || !_buffer.Buffered || hand.Current.Node is not { } held || UseOf(held) is not { } item
            || (item.OnOthers && _usingSecondary is not null) || !ItemUpdates(frame, hand) || input is not { AllowPrimary: true, FireBlocked: false }
            || Belt(held.Item) is not { Amount: > 0 } || !MayUse(item, held.Item, frame)
            || (item.DoorBlocker is { } bar && placing?.Begin(bar, input.ItemUseTarget) is null))
        {
            return;
        }

        TakeBufferedFire();

        int stale = held.Uses.FindLastIndex(use => use.End is { } end && end + 64 < frame);
        if (stale > 0)
        {
            held.Uses.RemoveRange(0, stale);
        }

        NodeUse started = new(item, frame, item switch
        {
            { Mine: { } mine } => placing?.Begin(mine.Placement, Height(held)),
            { Trap: { } trap } => placing?.Begin(trap.Placement, Height(held)),
            { Beacon: { } beacon } => placing?.Begin(beacon, Height(held)),
            { Barricade: { } barricade } => placing?.Begin(barricade),
            { DoorBlocker: { } blocker } => placing?.Begin(blocker, input.ItemUseTarget),
            _ => null,
        })
        {
            Target = item.DoorBlocker is null ? 0 : input.ItemUseTarget,
            Zipline = item.Zipline is { } zipline ? placing?.Find(zipline) : null,
        };
        held.Uses.Add(started);
        _using = held;
        _latestUse = (held.Item, started);
        Version++;
        if (started.Misplaced)
        {
            // The item gives up at once where it cannot go.
            End(held, started, frame, ItemEndUseReason.Cancelled, timed: false);
        }
        else if (item.Completes(0))
        {
            Complete(held, started, frame, placing);
        }
        else if (item.Detector is { } switchedOn)
        {
            StartDetecting(switchedOn, held.Item, frame);
        }
        else if (item.Descender is not null)
        {
            _wornUntil = frame;
        }
    }

    private bool MayUse(HandItemUse item, Guid id, uint frame) => item.Detector is { } detector ? MayDetect(detector, id)
        : item.SprayPace is not null ? Belt(id) is { Durability: > 0 }
        : item.Descender is { } descender ? MayDescend(descender, id)
        : item.Healing is { } healing ? HealingRules.CanUse(healing,
            healing.Kind == HealingEffectKind.Revive && DefibTargetVitals is { } target ? target(healing) : _healingVitals(),
            SecondsSinceLastUse(id, frame)) == HealingRefusal.None
        : SecondsSinceLastUse(id, frame) >= item.Cooldown;

    // Whether what is being put down can still go where its place was found.
    private bool StillAllowed(ItemNode node, NodeUse use, MinePlacing? placing) => (use.Item, use.Placing, placing) switch
    {
        ({ Mine.Placement: { } rules }, { Place: var place }, { } now) => now.StillAllowed(rules, Height(node), place),
        ({ Trap.Placement: { } rules }, { Place: var place }, { } now) => now.StillAllowed(rules, Height(node), place),
        ({ Beacon: { } beacon }, { Place: var place }, { } now) => now.StillAllowed(beacon, Height(node), place),
        ({ Barricade: { } barricade }, { Place: var place }, { } now) => now.StillAllowed(barricade, place),
        ({ DoorBlocker: { } blocker }, not null, { } now) => now.StillAllowed(blocker, use.Target),
        _ => !use.Item.NeedsPlace,
    };

    // How much room an item needs above the place it is put down at.
    private double Height(ItemNode node) => _items.PickupBodies.TryGetValue(checked((ushort)node.Asset), out PickupBody? body) && !body.Points.IsEmpty
        ? body.Points.Max(point => point.Z) - body.Points.Min(point => point.Z)
        : 0;

    /// <summary>
    /// The hold timer of a use whose hold time passed: with the rules still allowing it, the place of what is put down still free and the
    /// stack holding an item to consume, the use finishes and its item leaves the stack; otherwise it is cancelled.
    /// </summary>
    private void Complete(ItemNode node, NodeUse use, uint frame, MinePlacing? placing)
    {
        HandItemUse item = use.Item;
        if (!MayUse(item, node.Item, frame) || !StillAllowed(node, use, placing) || (item.Consumes && !inventory.TakeFrom(node.Item, 1, keepsEmpty: item.Remote)))
        {
            End(node, use, frame, ItemEndUseReason.Cancelled, timed: true);
            return;
        }

        _lastCompletion[node.Item] = frame;
        if (item.Healing is { } healing)
        {
            _completedUses.Add(new CompletedUse(healing, node.Item, frame));
        }

        if (item.Mine is { } mine && use.Placing is { Place: var at })
        {
            _placedMines.Add(new PlacedMine(mine, at, frame));
        }

        if (item.Trap is { } trap && DeployedTraps.KindOf(trap.ActorClass) is { } kind && use.Placing is { Place: var ground })
        {
            _placedTraps.Add(new PlacedTrap(trap, kind, ground, frame));
        }

        if (item.Beacon is { } beacon && use.Placing is { Place: var site })
        {
            _placedBeacons.Add(new PlacedBeacon(beacon, site, frame));
        }

        if (item.Barricade is { } barricade && use.Placing is { Place: var spot })
        {
            _placedBarricades.Add(new PlacedBarricade(barricade, spot, frame));
        }

        if (item.DoorBlocker is { } blocker && use.Placing is { Place: var hung })
        {
            _placedDoorBlockers.Add(new PlacedDoorBlocker(blocker, use.Target, hung, frame));
        }

        if (item.Zipline is { } zipline && use.Zipline is { } span)
        {
            _putUpZiplines.Add(new PutUpZipline(zipline, span, frame));
        }

        CompletedItemUses++;
        End(node, use, frame, ItemEndUseReason.Finished, timed: true);
        use.TakenAt = item.Consumes ? use.NodeEnd : null;
    }

    /// <summary>
    /// What holding a throwable gives a throw (<c>UThrowableItem</c>): its curve, read at the share of the charge time held, says
    /// which share of the highest launch speed. Without a curve every throw is at full speed.
    /// </summary>
    /// <param name="throwable">The throwable.</param>
    /// <param name="heldSeconds">How long it has been held.</param>
    /// <returns>
    /// The share of the speed, whether letting go throws it, and whether it is put down by itself: past half of the charge time,
    /// once the curve is below the lowest share.
    /// </returns>
    internal static (double Factor, bool Throws, bool GivesUp) ChargeOf(ThrowableDefinition throwable, double heldSeconds)
    {
        double progress = throwable.ChargeTimerDuration > 0 ? Math.Clamp(heldSeconds / throwable.ChargeTimerDuration, 0, 1) : 1;
        double factor = throwable.LaunchVelocityChargeCurve is { Count: > 0 } curve ? FloatCurve.Evaluate(curve, progress, 1) : 1;
        return (factor, factor > throwable.LowestLaunchVelocityFactor, progress > 0.5 && factor < throwable.LowestLaunchVelocityFactor);
    }

    private static double HeldSeconds(NodeUse use, uint frame) => (frame - use.Start) * PawnBlackboard.TickSeconds;

    // Lets go of a held throwable, which throws it when its charge allows.
    private void ReleaseThrowable(ItemNode node, NodeUse use, uint frame, ThrowableDefinition throwable)
    {
        (double chargeFactor, bool throws, _) = ChargeOf(throwable, HeldSeconds(use, frame));
        if (!throws || !MayUse(use.Item, node.Item, frame)
            || (use.Item.Consumes && !inventory.TakeFrom(node.Item, 1)))
        {
            End(node, use, frame, ItemEndUseReason.Cancelled, timed: false);
            return;
        }

        _lastCompletion[node.Item] = frame;
        _thrownGrenades.Add(new ThrownGrenade(throwable, node.Item, frame, chargeFactor));
        CompletedItemUses++;
        End(node, use, frame, ItemEndUseReason.Finished, timed: false);
        use.TakenAt = use.NodeEnd;
    }

    private bool _remoteDetonateRequested;

    /// <summary>Returns whether a remote detonation input was pressed for a Trigger 'Nade since the last call.</summary>
    public bool TakeRemoteDetonate()
    {
        if (!_remoteDetonateRequested)
        {
            return false;
        }

        _remoteDetonateRequested = false;
        return true;
    }

    /// <summary>
    /// A press of the secondary control cancels the throw of a throwable that is held ready, which stays in hand
    /// (<c>UThrowableItem.BeginUseSecondary</c>). It comes after the primary control: a release on the same frame has thrown it already,
    /// and a press on the same frame is cancelled at once. A new primary press readies it again without a wait. With nothing held ready
    /// for a remote-triggered throwable, the secondary press triggers remote detonation.
    /// </summary>
    private void CancelThrow(WeaponInput input, uint frame, HandState hand, MoodInput mood)
    {
        if (!_buffer.Secondary || UseInHand(hand) is not { Throwable: { } throwable } || !ItemUpdates(frame, hand) || !input.AllowSecondary
            || mood.AimBlocked || mood.ItemUseBlocked)
        {
            return;
        }

        _buffer = _buffer with { Secondary = false };
        if (_using is { } node && node.Uses[^1] is { End: null } running)
        {
            End(node, running, frame, ItemEndUseReason.Cancelled, timed: false);
            return;
        }

        if (throwable.RemoteTrigger)
        {
            _remoteDetonateRequested = true;
        }
    }

    private void End(ItemNode node, NodeUse use, uint frame, ItemEndUseReason reason, bool timed)
    {
        use.Finish(frame, reason, timed);
        _using = _using == node ? null : _using;
        if (use.Item.Detector is not null)
        {
            StopDetecting(node.Item, frame);
        }

        if (use.Item.Descender is { } descender)
        {
            StopDescending(descender, node.Item, use, frame);
        }

        StopSpraying(node, frame);
        Version++;
    }

    /// <summary>
    /// Ends whose node frame came: the node's change gets a frame.
    /// </summary>
    private void ShowEndedUses(uint frame)
    {
        foreach (NodeUse use in _nodes.SelectMany(node => node.Uses.Concat(node.SecondaryUses.Where(use => use.Item.OnOthers)))
            .Where(use => use.NodeEnd <= frame && !use.Shown))
        {
            use.Shown = true;
            Version++;
        }
    }

    private double SecondsSinceLastUse(Guid item, uint frame) =>
        _lastCompletion.TryGetValue(item, out uint completed) ? (frame - completed) * PawnBlackboard.TickSeconds : double.PositiveInfinity;

    /// <summary>
    /// The held item's movement members, with a healing item's or a mine's own walk and sprint rules, or a gun's sprint rule, while it
    /// is in hand. The Raider Tool's attack, not its control, blocks sprinting.
    /// </summary>
    private HeldItemMovementParameters ItemMovement(HeldItemMovementParameters parameters, HandState hand) =>
        UseInHand(hand) is { } item
            ? parameters with
            {
                WalkOnPrimaryUse = item.WalkOnPrimaryUse,
                WalkOnSecondaryUse = item.WalkOnSecondaryUse,
                BlockSprintDuringPrimaryUse = item.BlockSprintDuringPrimaryUse,
            }
            : ToolInHand(hand) ? parameters with { BlockSprintDuringPrimaryUse = false }
            : hand.Current.Node is null && Active(Equipped(), hand.Current.Item) is { } gun ? parameters with { BlockSprintDuringPrimaryUse = Stats(gun).BlocksSprint }
            : parameters;

    /// <summary>How the healing item or mine in hand is used, or null when the item in hand is neither.</summary>
    private HandItemUse? UseInHand(HandState hand) => hand.Current.Node is { } node ? UseOf(node) : null;

    // Asked for on every input frame, so each kind of item says it once.
    private HandItemUse? UseOf(ItemNode node)
    {
        if (_itemUses.TryGetValue(node.Asset, out HandItemUse? use))
        {
            return use;
        }

        use = HandItemUse.Of(_items.Traits.Of(node.Asset));
        _itemUses.Add(node.Asset, use);
        return use;
    }

    /// <summary>A quick-use item node's durability: the item's own, or full for an item that does not wear.</summary>
    private ulong NodeDurability(ItemNode node) =>
        _items.Carried.TryGetValue(checked((ushort)node.Asset), out ItemDefinition? definition) && !definition.HasDurability
            ? WeaponProtocol.DurabilityMaximum
            : (ulong)((Belt(node.Item)?.Durability ?? 1) * WeaponProtocol.DurabilityMaximum);

    /// <summary>
    /// A plain item node's stack and use fields at a frame: the stack's amount (one more
    /// until the frame the node shows what its completed use took), the latest use's start, whether it runs, and the reason of the latest
    /// use the node shows ended. The latest use's end time keeps its default.
    /// </summary>
    private List<PendulumIntegerValue> UseValues(ItemNode node, uint frame)
    {
        QuickItemNodeLayout layout = node.Layout;
        List<PendulumIntegerValue> values = [];
        if (layout.ItemCountField is { } countField)
        {
            int taken = node.Uses.Concat(node.SecondaryUses).Count(use => use.TakenAt > frame);
            values.Add(new PendulumIntegerValue(countField, Signed((Belt(node.Item)?.Amount ?? 0) + taken)));
        }

        ulong always = (node.InvalidFrom <= frame ? 1UL << QuickItemNodes.InvalidBit : 0)
            | (UseOf(node)?.Trap is { RemoteTrigger: true } ? 1UL << QuickItemNodes.RemoteTriggeredBit : 0);
        if (node.Uses.LastOrDefault(use => use.Start <= frame) is { } latest)
        {
            Add(layout.UseStartTimeField, NodeTime(latest.Start));
            Add(layout.LastUseStateField, (ulong)LastItemUseState.PrimaryUse);
            Add(layout.UseBitsField, always | (latest.Running(frame)
                ? (1UL << QuickItemNodes.ItemBeingUsedBit) | (latest.CostPaidAt <= frame ? 1UL << QuickItemNodes.SwitchOnCostPaidBit : 0)
                : 0));
        }
        else if (always != 0)
        {
            Add(layout.UseBitsField, always);
        }

        if (node.Uses.LastOrDefault(use => use.NodeEnd <= frame) is { } last)
        {
            Add(layout.LastEndUseReasonField, (ulong)last.Reason);
        }

        return WithSecondaryUse(node, frame, values);

        void Add(int? field, ulong value)
        {
            if (field is { } index)
            {
                values.Add(new PendulumIntegerValue(index, value));
            }
        }
    }

    // A frame's simulation time as an item node holds it.
    private static ulong NodeTime(uint at) => PawnSlideState.TimeBias + (ulong)SnapHookUse.Time(at);
}
