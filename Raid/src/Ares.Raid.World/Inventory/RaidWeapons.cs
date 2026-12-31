using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Raid.World.Healing;
using Ares.Raid.World.Inventory.Firing;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// Server-owned choice of the item in hand, plus firearm magazines, fire cadence, reload transfers, gadget power and the
/// use of healing items.
/// </summary>
/// <param name="inventory">The player's inventory, with the raid's item rules.</param>
/// <param name="data">The game data: the snap hook item's activation cost.</param>
/// <param name="healingVitals">
/// The raider's vitals as the healing rules read them when a healing item's use starts and completes; null reads
/// <see cref="UnmodelledVitals"/>.
/// </param>
public sealed partial class RaidWeapons(RaidInventory inventory, GameDataSet data, Func<RaiderVitals>? healingVitals = null)
{
    // Frames the client skipped that still count: as many as fill the gadget power, which outlasts everything else here.
    private const uint MostSkippedFrames = (uint)(SnapHookParameters.PowerMaximum / SnapHookParameters.PowerRechargePerSecond / PawnBlackboard.TickSeconds) + 1;

    private readonly RaidItems _items = inventory.Items;
    private readonly SnapHookPower _hookPower = new(data ?? throw new ArgumentNullException(nameof(data)));
    private readonly Dictionary<Guid, HeldFirearm> _guns = [];
    private readonly Dictionary<uint, byte> _changeByFrame = [];
    private readonly FiredShots _shots = new();
    private Guid? _active;
    private Guid? _selected;
    private bool _switching;
    private byte _handledEquipChange;
    private bool _fireDown;
    private bool _reloadDown;
    private uint _frame;
    private uint _firedFrame;
    private WeaponAim? _lastAim;
    private (int, int, int, int, int, int, int) _signature;

    public uint Version { get; private set; }
    public int ShotsFired { get; private set; }
    public int ReloadsCompleted { get; private set; }

    /// <summary>Equip-time multiplier applied to pistols and hand cannons when a character has Quickdraw (<c>DA_CharacterSkill_Quickdraw</c>).</summary>
    public const double DefaultQuickdrawEquipMultiplier = 0.66;

    /// <summary>Multiplier applied to pistol and hand-cannon equip durations (lower is faster; 1 for no change).</summary>
    public double EquipTimeMultiplier { get; init; } = 1;

    /// <summary>Whether Running Repair (<c>CharacterSkillEffect.MobileRepair</c>) lifts the forced walk of shield rechargers.</summary>
    public bool CanMobileRepair { get; init; }

    /// <summary>Whether Quickdraw (<c>DA_CharacterSkill_Quickdraw</c>) speeds up equipping this firearm (pistols and hand cannons).</summary>
    private static bool IsQuickdrawWeapon(ItemDefinition item) =>
        item.TechnicalName.StartsWith("DA_Item_Pistol_", StringComparison.Ordinal)
        || item.TechnicalName.StartsWith("DA_Item_HandCannon_", StringComparison.Ordinal);

    /// <summary>The time to draw a firearm, in seconds. As in the game, Quickdraw shortens the item's own time, before the gun's modifiers.</summary>
    private double EquipSeconds(ItemDefinition item, FirearmStats stats) =>
        stats.EquipSeconds(IsQuickdrawWeapon(item) ? item.EquipSeconds * EquipTimeMultiplier : item.EquipSeconds);

    /// <summary>Accepted requests to draw a quick-use item.</summary>
    public int QuickItemRequests { get; private set; }

    /// <summary>Snap Hook throws: each costs gadget power.</summary>
    public int HookThrows => _hookPower.Throws;

    /// <summary>Gadget power after the latest applied input (0 to <see cref="SnapHookParameters.PowerMaximum"/>).</summary>
    public double GadgetPower => _hookPower.Power;

    /// <summary>
    /// Whether the character moves at armed speeds: anything but empty hands is in hand. Until the client picks an item
    /// the character holds the first equipped weapon, as a raid starts with it drawn.
    /// </summary>
    public bool Armed => _selected is { } chosen ? Hand(InventoryBlackboard.UnarmedSlot)?.Id != chosen : Active(Equipped(), null) is not null;

    /// <summary>Technical name of the gun in hand after the latest applied input, or null when no gun is.</summary>
    public string? Firearm => Active(Equipped(), _selected) is { } gun ? Name(gun) : null;

    /// <summary>Takes the client's report of what a projectile hit: each projectile of a shot is reported once.</summary>
    /// <param name="projectile">The projectile's number.</param>
    /// <param name="received">The newest input frame that had arrived with the report.</param>
    /// <returns>The shot it was fired with, or null when no shot has it in flight yet or that input is still to be applied.</returns>
    public FiredShot? Report(int projectile, uint received) => _frame < received ? null : _shots.Report(projectile, received);

    /// <summary>Whether a projectile is a launcher's round: the raid flies those itself, whatever a client says they hit.</summary>
    /// <param name="projectile">The projectile's number.</param>
    /// <returns>True when a launcher fired it lately.</returns>
    public bool FromLauncher(int projectile) => _shots.FromLauncher(projectile);

    /// <summary>Seconds to put away the item in hand after the latest applied input: its authored put-away time.</summary>
    public double PutAwaySeconds => State(_frame).Current is { Node: { } node } ? QuickUse(node.Asset).UnequipSeconds
        : Times(State(_frame).Current.Item ?? DefaultItem()).Unequip;

    /// <summary>
    /// The item in hand after the latest applied input, as the movement rules read it: its movement members and the
    /// weapon's state. A firearm, the Raider Tool and empty hands keep the item defaults their classes leave; a press of the
    /// Raider Tool's or empty hands' control does not block sprinting. What an attack costs stays in it until
    /// <see cref="TakeHeldItem"/>.
    /// </summary>
    public HeldItemInput HeldItem
    {
        get
        {
            HandState hand = State(_frame);
            HeldItemInput held = new(ItemMovement(Armed ? HeldItemMovementParameters.Default : HeldItemMovementParameters.Unarmed, hand))
            {
                Changing = _switching,
                SnapHookReady = HookInHand(hand),
                GrapplingHook = GrapplingHook(hand),
                BeingUsed = _latestUse is { } latest && latest.Use.Running(_frame),
                SecondaryBeingUsed = _usingSecondary is not null,
                PrimaryUseBuffered = _buffer.Buffered,
                UseDecidesWalk = UseInHand(hand) is not null,
                AllowMobileRepair = CanMobileRepair && inventory.ShieldType?.AllowMobileRepair == true,
                ShieldRecharger = UseInHand(hand)?.Healing?.Kind == HealingEffectKind.Shield,
                Melee = SwingMovement,
                Descender = Descent,
            };
            // The gun may have left its slot since the latest input: nothing is in hand then.
            if (_active is not { } active || !_guns.TryGetValue(active, out HeldFirearm? gun) || InSlot(active) is not { } item)
            {
                return WithBinoculars(WithCamera(held, hand), hand);
            }

            return Aimed(held, gun, Stats(item)) with
            {
                Weapon = true,
                Fired = _firedFrame != 0 && _firedFrame == _frame,
                Firing = gun.State == WeaponProtocol.FiringState,
                Reloading = gun.Reloading,
                Bash = BashEffect(gun),
            };
        }
    }

    /// <summary>
    /// <see cref="HeldItem"/> for one tick of the movement, which pays for the attacks that started since the last one: a
    /// tick without an input of its own reads the same item again, but pays nothing.
    /// </summary>
    /// <returns>The item in hand.</returns>
    public HeldItemInput TakeHeldItem()
    {
        HeldItemInput held = HeldItem;
        (_swingCost, _bashCost) = (0, 0);
        _grapplingHookUsed = 0;
        return held;
    }

    /// <summary>Applies each accepted input frame once; packet retries cannot duplicate a shot or reload.</summary>
    /// <param name="input">The client's weapon controls.</param>
    /// <param name="itemObjects">Network ids of the held item objects the client can name as an equip target.</param>
    /// <param name="equipBlocked">
    /// Whether the character's movement blocks equipping (ladder, roll, vault, heavy landing). The request then stays
    /// unhandled, as the client's inventory node leaves it, and goes through on the first frame the block has ended.
    /// </param>
    /// <param name="reloadBlocked">
    /// Whether the character's movement blocks reloading (heavy landing, roll, vault, ladder, zipline): a reload press does
    /// nothing and a running reload is interrupted.
    /// </param>
    /// <param name="mood">What the character's mood reads from the movement on the tick before.</param>
    /// <param name="aim">Where the item in hand shoots from and what it points at; null while the client says none.</param>
    /// <param name="pellets">What the client says the shot of its energy shotgun hit; null on a frame that says nothing.</param>
    /// <param name="bashAim">Which way a bash of the gun in hand goes, a unit vector; null while the client says none.</param>
    /// <param name="placing">Where a mine in hand can be put down; null while the client says no camera.</param>
    public void Apply(WeaponInput input, IReadOnlyDictionary<Guid, ulong>? itemObjects = null, bool equipBlocked = false, bool reloadBlocked = false,
        MoodInput mood = default, WeaponAim? aim = null, PelletHits? pellets = null, Vector3D? bashAim = null, MinePlacing? placing = null)
    {
        if (input.Frame <= _frame)
        {
            return;
        }

        uint previous = _frame;
        uint frame = input.Frame;
        _frame = frame;
        uint first = Math.Max(previous + 1, frame - Math.Min(frame, MostSkippedFrames));
        for (uint skipped = first; previous != 0 && skipped < frame; skipped++)
        {
            _hookPower.Recharge(skipped, pauseRecharge: GadgetPowerPaused || DescentHoldsPower(skipped));
            AdvanceMood(skipped, mood);
        }

        AdvanceMood(frame, mood);

        ShowEndedUses(frame);
        DropQuickItemsOutsideTheBelt(frame);
        DropFirearmsOutsideTheLoadout(frame);
        StartQueuedSwitch(frame);
        DrawPutAwayGun(frame);
        if (!equipBlocked && !CameraKeepsHands(frame))
        {
            TakeEquipRequest(input, frame, itemObjects);
        }

        HandState hand = State(frame);
        _selected = hand.Current.Item;
        _grapplingHook = GrapplingHookNode(hand)?.Item ?? _grapplingHook;
        _switching = frame < Latest.LastLeg?.End || _queued is not null;
        _zoomed = false;
        FireBuffer buffer = _buffer;
        BufferFire(input, frame);
        if (_hookPower.Update(input, frame, hand.Current.Node?.Asset == _items.SnapHookIndex, HookInHand(hand),
            pauseRecharge: GadgetPowerPaused || DescentHoldsPower(frame)))
        {
            Version++;
        }

        double elapsed = previous == 0 ? 0 : (frame - first + 1) * PawnBlackboard.TickSeconds;
        UpdateGadget(input, frame, hand, elapsed, mood);
        UpdateCamera(input, frame, hand, mood, elapsed);
        Guid? cancelled = _cancelRequested;
        _cancelRequested = null;
        UseItem(input, frame, hand, placing, cancelled);
        UseSecondary(input, frame, hand, mood, cancelled);
        Spray(frame);
        Descend(frame);
        CancelThrow(input, frame, hand, mood);
        UpdateSwing(input, frame, hand, mood);
        TakeBufferedFireForHandItem(input, frame, hand);
        UpdateFirearm(input, hand, reloadBlocked, mood, aim, pellets, bashAim);
        AdvanceHandling(input, previous == 0 ? frame : first, mood);

        // Each change of the switch fields (a phase, an item in hand, a node) gets a frame.
        (int, int, int, int, int, int, int) signature = Signature(frame, hand);
        if (signature != _signature)
        {
            _signature = signature;
            Version++;
        }

        _changeByFrame[frame] = _handledEquipChange;
        _changeByFrame.Remove(frame - 64);
        RecordFireBuffer(frame, buffer);
        _fireDown = input.FireDown;
        _reloadDown = input.ReloadDown;
    }

    /// <summary>The item in hand with what the gun in it says about aiming: every gun aims, and its holder walks meanwhile.</summary>
    private static HeldItemInput Aimed(HeldItemInput held, HeldFirearm gun, FirearmStats stats) => held with
    {
        Item = held.Item with { WalkOnSecondaryUse = true, ZoomRetriggerDelaySeconds = stats.Firearm.ZoomRetriggerSeconds },
        EnablesZoom = true,
        ZoomAllowed = gun.AimAllowed,
    };

    /// <summary>Puts away the guns that left the hand, then runs the reload, the trigger and the bash of the one in it.</summary>
    private void UpdateFirearm(WeaponInput input, HandState hand, bool reloadBlocked, MoodInput mood, WeaponAim? aim, PelletHits? pellets, Vector3D? bashAim)
    {
        uint frame = input.Frame;
        _bashStroke = null;
        LandPellets(aim, pellets, frame);
        foreach (HeldFirearm putAway in _guns.Values.Where(gun => gun.PutAwayAt <= frame))
        {
            PutAway(putAway, putAway.PutAwayAt!.Value);
        }

        ContainerItem? equipped = Active(Equipped(), _selected);
        if (_active != equipped?.Id)
        {
            if (_active is { } old && _guns.TryGetValue(old, out HeldFirearm? previousGun))
            {
                PutAway(previousGun, frame);
                EndBash(previousGun, frame);
                if (hand.Offhand != old)
                {
                    // Behind a quick-use item, or drawn again at once, a gun keeps its cooldown.
                    previousGun.FireCooldownUnits = 0;
                }
            }

            _active = equipped?.Id;
            if (equipped is not null)
            {
                // The draw itself keeps the gun from firing (no weapon update while switching); its time until ready stays
                // zero through the draw, as the official server sends it.
                HeldFirearm next = Get(equipped);
                next.ReadyAt = 0;
                next.SlackUnits = 0;
                next.State = next.State == FirearmProtocol.WaitForBoltActionState ? next.State : WeaponProtocol.IdleState;
                next.ResumeReload = next.ReloadStep != NoReloadStep;
            }

            Version++;
        }

        // An interaction blocks reloading from its press; it interrupts only the reload running then.
        bool interacting = _interactionBlocksReloadAt is { } blockedAt && frame >= blockedAt;
        _interactionBlocksReloadAt = interacting ? null : _interactionBlocksReloadAt;
        if (equipped is null)
        {
            return;
        }

        HeldFirearm gun = Get(equipped);
        if (_switching)
        {
            EndBash(gun, frame);
            return;
        }

        FirearmStats stats = Stats(equipped);
        gun.AimAllowed = gun.AllowsAim(mood.Zoom);
        HeldItemInput aimed = Aimed(new HeldItemInput(HeldItemMovementParameters.Default), gun, stats).With(input);
        _zoomed = !mood.AimBlocked && HeldItemMovement.Aims(mood.Zoom, mood.SecondsSinceAim, aimed);
        Reload(gun, input, frame, reloadBlocked || interacting);
        (int, uint, int, int, int, int) shown = gun.Shown;
        // A gun that bashes fires nothing; a buffered press keeps waiting.
        WeaponInput trigger = gun.Bash.Running ? input with { Flags = input.Flags & ~(1UL << WeaponProtocol.AllowPrimaryBit) } : input;
        FiringTick tick = new(frame, gun, stats, trigger, _zoomed, _mood.Combat, aim, this);
        if (frame >= gun.ReadyAt)
        {
            Dispatch(gun, tick, TakeBufferedFireForGun(gun, trigger, frame, hand));
        }
        else
        {
            DropEarlyPress(gun, frame, tick.Stats.Firearm.InputBufferSeconds);
        }

        gun.Firing.Update(tick);
        if (gun.Shown != shown)
        {
            Version++;
        }

        UpdateBash(gun, equipped, input, frame, hand, mood, bashAim);
    }

    /// <summary>The pellets of the latest shot of the gun in hand hit what its client says, even when the gun is on its way out of it.</summary>
    private void LandPellets(WeaponAim? aim, PelletHits? pellets, uint frame)
    {
        if (aim is not null)
        {
            _lastAim = aim;
        }

        if (pellets is null || _active is not { } active || !_guns.TryGetValue(active, out HeldFirearm? gun))
        {
            return;
        }

        if ((aim ?? _lastAim) is not { } from || _shots.Latest(active) is not { } shot)
        {
            return;
        }

        if (gun.Firing.Land(pellets, frame) is not { } range)
        {
            return;
        }

        Version++;
        Struck?.Invoke(new PelletStrike(shot, from, pellets, range));
    }

    /// <summary>Whether a Snap Hook is in hand and not being put away.</summary>
    private bool HookInHand(HandState hand) => hand.Current.Node?.Asset == _items.SnapHookIndex && hand.Phase != WeaponProtocol.EquipPhaseUnequipping;

    /// <summary>The item row of the gun an item choice resolves to (<see cref="Handle(Guid?)"/>).</summary>
    private ItemDefinition GunItem(Guid item) => _items.Carried[Gun(item).AssetIndex];

    /// <summary>The gun an item choice resolves to.</summary>
    private ContainerItem Gun(Guid item) => Active(Equipped(), item)!;

    private string Name(ContainerItem gun) => _items.Carried[gun.AssetIndex].TechnicalName;

    /// <summary>Whether the item is a quick-use item in the belt.</summary>
    private bool IsQuick(Guid item) => Belt(item) is { } carried && QuickUseOf(carried.AssetIndex) is not null;

    private Guid DefaultItem() => Active(Equipped(), null)?.Id ?? DefaultUnarmed();

    private Guid DefaultUnarmed() => Hand(InventoryBlackboard.UnarmedSlot)?.Id ?? Guid.Empty;

    /// <summary>
    /// The gun in hand: the selected one; else, unless the Raider Tool, empty hands or a quick-use item were chosen, the
    /// first carried.
    /// </summary>
    private ContainerItem? Active(ContainerItem?[] equipped, Guid? selected) =>
        equipped.FirstOrDefault(item => item is not null && item.Id == selected)
        ?? (selected is { } chosen && (Hand(InventoryBlackboard.MeleeSlot)?.Id == chosen || Hand(InventoryBlackboard.UnarmedSlot)?.Id == chosen
            || _nodes.Any(node => node.Item == chosen))
            ? null
            : equipped.FirstOrDefault(item => item is not null));

    private ContainerItem? Hand(int slot) => inventory.Containers[inventory.Loadout].Items[slot];

    private ContainerItem? Belt(Guid item) =>
        inventory.Containers[inventory.Belt].Items.FirstOrDefault(entry => entry?.Id == item)
        ?? inventory.Containers[inventory.Auxiliary].Items.FirstOrDefault(entry => entry?.Id == item);

    /// <summary>The loadout's two weapon slots, each holding a firearm a character can draw (one with a held class), or null.</summary>
    private ContainerItem?[] Equipped() => [.. inventory.Containers[inventory.Loadout].Items.Take(2)
        .Select(item => item is not null && _items.Firearms.ContainsKey(item.AssetIndex) && _items.HeldItemClasses.ContainsKey(item.AssetIndex) ? item : null)];

    /// <summary>The item with an identity in one of the loadout's two weapon slots, or null.</summary>
    private ContainerItem? InSlot(Guid id) =>
        Hand(InventoryBlackboard.Firearm1Slot) is { } first && first.Id == id ? first
        : Hand(InventoryBlackboard.Firearm2Slot) is { } second && second.Id == id ? second
        : null;

    private HeldFirearm Get(ContainerItem item)
    {
        if (!_guns.TryGetValue(item.Id, out HeldFirearm? gun))
        {
            gun = new HeldFirearm(item.Id, FirearmFiring.Of(Stats(item).Firearm));
            _guns.Add(item.Id, gun);
        }

        gun.SetMods(inventory.ModSlots(item));
        return gun;
    }
}
