using Ares.Common.Game.Inventory;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// How the use of an item in hand runs, whatever it does at its end: it heals, puts down a mine, a trap, a barricade or an Emperor Beacon,
/// or puts up a zipline. A metal detector's and a Powered Descender's never completes: it works for as long as it runs.
/// </summary>
/// <param name="HoldDuration">Seconds the control is held before the use completes; infinite for one that never does.</param>
/// <param name="Consumes">Whether a completed use takes one from the stack.</param>
/// <param name="WalkOnPrimaryUse">Whether the raider can only walk meanwhile.</param>
/// <param name="BlockSprintDuringPrimaryUse">Whether the raider cannot sprint meanwhile.</param>
internal sealed record HandItemUse(double HoldDuration, bool Consumes, bool WalkOnPrimaryUse, bool BlockSprintDuringPrimaryUse)
{
    /// <summary>What it restores; null for an item that does not heal.</summary>
    public HealingItemDefinition? Healing { get; private init; }

    /// <summary>The mine it puts down; null for an item that puts down none.</summary>
    public JumpMineDefinition? Mine { get; private init; }

    /// <summary>The trap, flag or box it puts down; null for an item that puts down none.</summary>
    public DeployableTrapDefinition? Trap { get; private init; }

    /// <summary>The barricade it puts down; null for an item that puts down none.</summary>
    public BarricadeDefinition? Barricade { get; private init; }

    /// <summary>
    /// The zipline it puts up; null for an item that puts up none. It does not count as putting something down: the game's item does
    /// it at once, and its object has no members for it.
    /// </summary>
    public DeployableZiplineDefinition? Zipline { get; private init; }

    /// <summary>The Door Blocker it is; null for other items. It does not count as putting something down either: its object has members of its own.</summary>
    public DoorBlockerDefinition? DoorBlocker { get; private init; }

    /// <summary>The standard timed grenade it throws; null for items that throw none.</summary>
    public ThrowableDefinition? Throwable { get; private init; }

    /// <summary>The Emperor Beacon it sets down; null for an item that sets down none.</summary>
    public EmperorBeaconDefinition? Beacon { get; private init; }

    /// <summary>The metal detector it is; null for other items.</summary>
    public MetalDetector? Detector { get; private init; }

    /// <summary>The Powered Descender it is; null for other items.</summary>
    public GadgetItemDefinition? Descender { get; private init; }

    /// <summary>The spray that heals it is; null for other items.</summary>
    public HealthSprayDefinition? Spray { get; private init; }

    /// <summary>The spray that burns it is; null for other items.</summary>
    public FlameSprayDefinition? Flame { get; private init; }

    /// <summary>
    /// How a spray works off: the seconds between two applications and the share of its durability a second of each use takes; null for
    /// other items.
    /// </summary>
    public (double Period, double Wear, double SecondaryWear)? SprayPace => this switch
    {
        { Spray: { } heals } => (heals.ApplicationPeriod, heals.WearPerSecond, heals.SecondaryWearPerSecond),
        { Flame: { } burns } => (burns.Burn.Definition.Period, burns.WearPerSecond, 0),
        _ => null,
    };

    /// <summary>
    /// Whether it restores health, stamina or shield by its secondary use, held as long as the primary one, to the raider in front of who holds
    /// it instead of to themselves. One of the two uses runs at a time.
    /// </summary>
    public bool OnOthers => Healing is { Kind: HealingEffectKind.Health or HealingEffectKind.Stamina or HealingEffectKind.Shield };

    /// <summary>Whether it has a secondary use, which runs for as long as the secondary control is held or until it completes.</summary>
    public bool HasSecondary => Spray is not null || OnOthers || Remote;

    /// <summary>
    /// Whether its secondary use is a remote, which sets off everything of its kind the raider put down the moment it starts. Its stack
    /// stays in the belt, empty, while something waits for the remote.
    /// </summary>
    public bool Remote => Trap is { RemoteTrigger: true, UsableWhenPutDown: true };

    /// <summary>Whether the raider can only walk during its secondary use.</summary>
    public bool WalkOnSecondaryUse => Spray is { WalkOnSecondaryUse: true };

    /// <summary>Whether it puts something down.</summary>
    public bool PutsDown => Mine is not null || Trap is not null || Beacon is not null || Barricade is not null;

    /// <summary>Whether its use begins with finding the place it goes to, and ends at once without one.</summary>
    public bool NeedsPlace => PutsDown || DoorBlocker is not null;

    /// <summary>Whether the control was held long enough for the use to complete.</summary>
    /// <param name="frames">How many input frames ago it started.</param>
    /// <returns>Whether it completes; never for one without an end.</returns>
    public bool Completes(uint frames) => double.IsFinite(HoldDuration) && frames >= SimulationUnits.Frames(HoldDuration);

    /// <summary>Seconds between two uses of an item that puts something down or throws.</summary>
    public double Cooldown => Mine?.Cooldown ?? Trap?.Cooldown ?? Beacon?.Cooldown ?? Barricade?.Cooldown ?? Throwable?.ThrowingDuration ?? 0;

    /// <summary>Why the use ends when the control is released too early: the data of all that is put down says it is cancelled then.</summary>
    public ItemEndUseReason ReleaseReason => NeedsPlace ? ItemEndUseReason.Cancelled : ItemUseProtocol.InputReleasedEndUseReason;

    /// <summary>The use of an item.</summary>
    /// <param name="traits">The item.</param>
    /// <returns>Its use, or null for an item whose use the server does not run this way.</returns>
    public static HandItemUse? Of(ItemTraits traits) => traits switch
    {
        { Healing: { } item } => new HandItemUse(item.HoldDuration, item is { ConsumedOnUse: true, InfiniteUses: false }, item.WalkOnPrimaryUse, item.BlockSprintDuringPrimaryUse)
        {
            Healing = item,
        },
        // A mine that only leaves something Raid does not know stays in the stack.
        { Mine: { Burst: var burst } mine } when burst is { Blast: not null } or { Push: not null } || GasClouds.Of(burst.Leaves) is not null => new HandItemUse(mine.HoldDuration, mine.ConsumedOnUse, mine.WalkOnPrimaryUse, mine.BlockSprintDuringPrimaryUse)
        {
            Mine = mine,
        },
        { Trap: { } trap } when WorldTraps.IsSupported(trap, traits.TrapGrenade)
            || ((ItemTraitsTable.IsHealthTriggeredTrap(trap) || ItemTraitsTable.IsEmitterTrap(trap))
                && (trap.Blast is not null || trap.Push is not null || GasClouds.Of(trap.Leaves) is not null)) =>
            new HandItemUse(trap.HoldDuration, trap.ConsumedOnUse, trap.WalkOnPrimaryUse, trap.BlockSprintDuringPrimaryUse)
            {
                Trap = trap,
            },
        // Throwables charge while fire is held and leave when released; ThrowingDuration is the post-throw cooldown.
        { Throwable: { } throwable } when WorldGrenades.IsSupported(throwable) || TriggerNadeDefaults.IsTriggerNade(throwable) => new HandItemUse(double.PositiveInfinity, true, false, false)
        {
            Throwable = throwable,
        },
        { Beacon: { } beacon } => new HandItemUse(beacon.HoldDuration, beacon.ConsumedOnUse, beacon.WalkOnPrimaryUse, beacon.BlockSprintDuringPrimaryUse)
        {
            Beacon = beacon,
        },
        { Barricade: { } barricade } => new HandItemUse(barricade.HoldDuration, barricade.ConsumedOnUse, barricade.WalkOnPrimaryUse, barricade.BlockSprintDuringPrimaryUse)
        {
            Barricade = barricade,
        },
        { DoorBlocker: { } blocker } => new HandItemUse(blocker.HoldDuration, blocker.ConsumedOnUse, blocker.WalkOnPrimaryUse, blocker.BlockSprintDuringPrimaryUse)
        {
            DoorBlocker = blocker,
        },
        { Zipline: { } zipline } => new HandItemUse(0, zipline.ConsumedOnUse, false, false)
        {
            Zipline = zipline,
        },
        { Detector: { } detector } => new HandItemUse(double.PositiveInfinity, false, detector.WalkOnPrimaryUse, false)
        {
            Detector = detector,
        },
        { Descender: { } descender } => new HandItemUse(double.PositiveInfinity, false, false, false)
        {
            Descender = descender,
        },
        { Spray: { } spray } => new HandItemUse(double.PositiveInfinity, false, spray.WalkOnPrimaryUse, spray.BlockSprintDuringUse)
        {
            Spray = spray,
        },
        { Flame: { } flame } => new HandItemUse(double.PositiveInfinity, false, flame.WalkOnPrimaryUse, flame.BlockSprintDuringUse)
        {
            Flame = flame,
        },
        _ => null,
    };
}

/// <summary>Where a raider can put a mine, a barricade, a zipline or an Emperor Beacon down on one input frame.</summary>
/// <param name="collision">The raid's collision.</param>
/// <param name="view">Where the raider looks from and to.</param>
/// <param name="characters">Middles of the characters near them that stand up.</param>
/// <param name="world">The raid world's clock, in seconds.</param>
/// <param name="beacons">Where Emperor Beacons stand; null in a raid where none can be set down.</param>
public sealed class MinePlacing(CollisionWorld collision, CameraView view, Func<IEnumerable<Vector3D>> characters, double world, IEnumerable<Vector3D>? beacons = null)
{
    // A raider can aim at any spot of a door, while the places a Door Blocker hangs at are in its middle.
    private const double DoorLeeway = 150;

    /// <summary>Where a Door Blocker can hang now on a door by its network id; null for a door that takes none.</summary>
    public Func<ulong, DoorBlockerPlaces?> Doors { get; init; } = _ => null;

    /// <summary>The barricades that stand: another lines up with one it touches.</summary>
    public IReadOnlyList<RaidBarricade> Barricades { get; init; } = [];

    /// <summary>Whether an ARC is in a box on what stands at a place.</summary>
    public Func<DeployPlacement, LocalBox, bool> Arcs { get; init; } = (_, _) => false;

    /// <summary>Whether an ARC is between two places.</summary>
    public Func<Vector3D, Vector3D, bool> ArcBetween { get; init; } = (_, _) => false;

    /// <summary>Where the raider stands; null while that is not known, when no zipline can be put up.</summary>
    public Vector3D? Feet { get; init; }

    /// <summary>Package of something that came down on which no zipline can be put up, besides what the zipline itself names; null for nothing.</summary>
    public string? NoAnchorOn { get; init; }

    /// <summary>The place for a zipline the raider aims at.</summary>
    /// <param name="zipline">The zipline.</param>
    /// <returns>The place, or null when the zipline cannot go there.</returns>
    public ZiplinePlace? Find(DeployableZiplineDefinition zipline)
    {
        ArgumentNullException.ThrowIfNull(zipline);
        return Feet is { } feet ? new ZiplineSite(collision, zipline, Blocked, ArcBetween).Find(view.From, view.Aim, feet) : null;

        bool Blocked(CollisionHit hit) => collision.ArrivalPackage(hit) is { } arrival && (arrival == NoAnchorOn || zipline.BlockedOn.Contains(arrival, StringComparer.Ordinal));
    }

    /// <summary>Begins to set an Emperor Beacon down at the place the raider aims at.</summary>
    /// <param name="beacon">The beacon.</param>
    /// <param name="height">Its height, in centimetres.</param>
    /// <returns>The place and the time, or null when the beacon cannot go there.</returns>
    public MineBeingPlaced? Begin(EmperorBeaconDefinition beacon, double height)
    {
        ArgumentNullException.ThrowIfNull(beacon);
        return DeployPlacement.Find(collision, view.From, view.Aim, beacon.Placement, height, characters()) is { } place && Clear(beacon, place)
            ? new MineBeingPlaced(world, place)
            : null;
    }

    /// <summary>Whether the beacon can still go where the raider began to set it down.</summary>
    /// <param name="beacon">The beacon.</param>
    /// <param name="height">Its height, in centimetres.</param>
    /// <param name="place">The place found when they began.</param>
    /// <returns>Whether it can.</returns>
    public bool StillAllowed(EmperorBeaconDefinition beacon, double height, DeployPlacement place)
    {
        ArgumentNullException.ThrowIfNull(beacon);
        return place.StillAllowed(collision, view.From, beacon.Placement, height, characters()) && Clear(beacon, place);
    }

    private bool Clear(EmperorBeaconDefinition beacon, DeployPlacement place) => beacons is not null && BeaconSite.Allows(collision, place.Location, beacon.Clearance, beacons);

    /// <summary>Begins to put a mine or a trap down at the place the raider aims at.</summary>
    /// <param name="rules">Where it can go.</param>
    /// <param name="height">Its height, in centimetres.</param>
    /// <returns>The place and the time, or null when it cannot go there.</returns>
    public MineBeingPlaced? Begin(DeployPlacementRules rules, double height) =>
        DeployPlacement.Find(collision, view.From, view.Aim, rules, height, characters()) is { } place ? new MineBeingPlaced(world, place) : null;

    /// <summary>Whether a mine or a trap can still go where the raider began to put it down.</summary>
    /// <param name="rules">Where it can go.</param>
    /// <param name="height">Its height, in centimetres.</param>
    /// <param name="place">The place found when they began.</param>
    /// <returns>Whether it can.</returns>
    public bool StillAllowed(DeployPlacementRules rules, double height, DeployPlacement place) =>
        place.StillAllowed(collision, view.From, rules, height, characters());

    /// <summary>Begins to put a deployable trap down at the place the raider aims at.</summary>
    /// <param name="trap">The trap.</param>
    /// <param name="height">Its height, in centimetres.</param>
    /// <returns>The place and the time, or null when the trap cannot go there.</returns>
    public MineBeingPlaced? Begin(DeployableTrapDefinition trap, double height)
    {
        ArgumentNullException.ThrowIfNull(trap);
        return DeployPlacement.Find(collision, view.From, view.Aim, trap.Placement, height, characters()) is { } place ? new MineBeingPlaced(world, place) : null;
    }

    /// <summary>Whether the trap can still go where the raider began to put it down.</summary>
    /// <param name="trap">The trap.</param>
    /// <param name="height">Its height, in centimetres.</param>
    /// <param name="place">The place found when they began.</param>
    /// <returns>Whether it can.</returns>
    public bool StillAllowed(DeployableTrapDefinition trap, double height, DeployPlacement place)
    {
        ArgumentNullException.ThrowIfNull(trap);
        return place.StillAllowed(collision, view.From, trap.Placement, height, characters());
    }

    /// <summary>Begins to put a barricade down at the place the raider aims at.</summary>
    /// <param name="barricade">The barricade.</param>
    /// <returns>The place and the time, or null when the barricade cannot go there.</returns>
    public MineBeingPlaced? Begin(BarricadeDefinition barricade)
    {
        ArgumentNullException.ThrowIfNull(barricade);
        return Site(barricade).Find(view.From, view.Aim) is { } place ? new MineBeingPlaced(world, place) : null;
    }

    /// <summary>Whether the barricade can still go where the raider began to put it down.</summary>
    /// <param name="barricade">The barricade.</param>
    /// <param name="place">The place found when they began.</param>
    /// <returns>Whether it can.</returns>
    public bool StillAllowed(BarricadeDefinition barricade, DeployPlacement place)
    {
        ArgumentNullException.ThrowIfNull(barricade);
        return Site(barricade).StillAllowed(place, view.From);
    }

    /// <summary>Begins to hang a Door Blocker on the door the raider's client says they aim at.</summary>
    /// <param name="blocker">The Door Blocker.</param>
    /// <param name="door">Network id of the door.</param>
    /// <returns>The nearer of the door's two places and the time, or null when it is no door near them that takes one.</returns>
    public MineBeingPlaced? Begin(DoorBlockerDefinition blocker, ulong door)
    {
        ArgumentNullException.ThrowIfNull(blocker);
        if (Doors(door) is not { } places)
        {
            return null;
        }

        Vector3D raider = Feet ?? view.From;
        DoorBlockerPlace nearer = ArcRoutes.Distance(places.Second.Location, raider) < ArcRoutes.Distance(places.First.Location, raider) ? places.Second : places.First;
        return ArcRoutes.Distance(nearer.Location, view.From) <= blocker.Range + DoorLeeway ? new MineBeingPlaced(world, new DeployPlacement(nearer.Location, nearer.Rotation)) : null;
    }

    /// <summary>Whether a Door Blocker can still go where the raider began to hang it up.</summary>
    /// <param name="blocker">The Door Blocker.</param>
    /// <param name="door">Network id of the door.</param>
    /// <returns>Whether the door still takes one and the raider is still near it.</returns>
    public bool StillAllowed(DoorBlockerDefinition blocker, ulong door) => Begin(blocker, door) is not null;

    private BarricadeSite Site(BarricadeDefinition barricade) => new(collision, barricade, Barricades, characters(), Arcs);
}

/// <summary>A mine a raider put down, which the raid has yet to set up.</summary>
/// <param name="Mine">The mine.</param>
/// <param name="Place">Where it stands.</param>
/// <param name="Frame">Input frame the hold ended on.</param>
public sealed record PlacedMine(JumpMineDefinition Mine, DeployPlacement Place, uint Frame);

/// <summary>A trap, a flag or a box a raider put down, which the raid has yet to set up.</summary>
/// <param name="Trap">What it is.</param>
/// <param name="Kind">What it does.</param>
/// <param name="Place">Where it stands.</param>
/// <param name="Frame">Input frame the hold ended on.</param>
public sealed record PlacedTrap(DeployableTrapDefinition Trap, TrapKind Kind, DeployPlacement Place, uint Frame);

/// <summary>A Door Blocker a raider put up, which the raid has yet to hang on its door.</summary>
/// <param name="Blocker">The Door Blocker.</param>
/// <param name="Door">Network id of the door.</param>
/// <param name="Place">Where it hangs.</param>
/// <param name="Frame">Input frame the hold ended on.</param>
public sealed record PlacedDoorBlocker(DoorBlockerDefinition Blocker, ulong Door, DeployPlacement Place, uint Frame);

/// <summary>An Emperor Beacon a raider set down, which the raid has yet to set up.</summary>
/// <param name="Beacon">The beacon.</param>
/// <param name="Place">Where it stands.</param>
/// <param name="Frame">Input frame the hold ended on.</param>
public sealed record PlacedBeacon(EmperorBeaconDefinition Beacon, DeployPlacement Place, uint Frame);

/// <summary>A barricade a raider put down, which the raid has yet to set up.</summary>
/// <param name="Barricade">The barricade.</param>
/// <param name="Place">Where it stands.</param>
/// <param name="Frame">Input frame the hold ended on.</param>
public sealed record PlacedBarricade(BarricadeDefinition Barricade, DeployPlacement Place, uint Frame);

/// <summary>A zipline a raider put up, which the raid has yet to set up.</summary>
/// <param name="Zipline">The zipline.</param>
/// <param name="Place">Where its anchors stand.</param>
/// <param name="Frame">Input frame it was put up on.</param>
public sealed record PutUpZipline(DeployableZiplineDefinition Zipline, ZiplinePlace Place, uint Frame);

/// <summary>A mine or an Emperor Beacon being put down, as its item shares it: the client shows it there while the control is held.</summary>
/// <param name="StartedAt">When the hold began, on the raid world's clock in seconds.</param>
/// <param name="Place">Where it will stand.</param>
public readonly record struct MineBeingPlaced(double StartedAt, DeployPlacement Place);
