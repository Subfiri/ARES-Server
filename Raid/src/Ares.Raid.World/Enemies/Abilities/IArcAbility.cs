using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// The kinds of abilities, in the order they are moved on within a tick: one kind for every ARC, then the next. What one does
/// may destroy an ARC that is due later in the same tick, so the order is part of how they behave. ARCs on fire take their
/// damage after the weapons, before all others.
/// </summary>
internal enum ArcAbilityKind
{
    /// <summary>A gun, mortar or launcher (<see cref="ArcGun"/>), a weapon.</summary>
    Gun,

    /// <summary>A shotgun next to its gun (<see cref="ArcShotgun"/>), a weapon.</summary>
    Shotgun,

    /// <summary>A flamethrower (<see cref="ArcFlamer"/>), a weapon.</summary>
    Flamethrower,

    /// <summary>Its body and legs, which hurt players they run into (<see cref="ArcBodyHits"/>).</summary>
    BodyHits,

    /// <summary>A charge at its target (<see cref="ArcRamming"/>).</summary>
    Ram,

    /// <summary>Fragments thrown all around (<see cref="ArcShrapnelBlast"/>).</summary>
    Shrapnel,

    /// <summary>Blowing itself up (<see cref="ArcSelfDestruct"/>).</summary>
    SelfDestruct,

    /// <summary>A stomp with one foot (<see cref="ArcStomping"/>), before the shockwaves: the foot reaches only a few places, so it goes first where it does.</summary>
    Stomp,

    /// <summary>Shockwaves around itself and jumps (<see cref="ArcShockwavesAndJumps"/>).</summary>
    ShockwavesAndJumps,

    /// <summary>Laser beams from its head (<see cref="ArcLasers"/>), after the stomp and the shockwaves: those reach only who is near.</summary>
    Laser,

    /// <summary>A jump at its target, which it holds on to (<see cref="ArcPounce"/>).</summary>
    Pounce,

    /// <summary>Its feet, which hurt those near them (<see cref="ArcTrampling"/>).</summary>
    Trample,

    /// <summary>Throwing players off who stand on it (<see cref="ArcThrowingOff"/>).</summary>
    ThrowOff,

    /// <summary>A dome around itself (<see cref="ArcShield"/>).</summary>
    Shield,

    /// <summary>What an ARC that lands does: its mines, its trails, its shock, its take-offs and its hot hull (<see cref="Hazards.ArcMineLaying"/> and the others there).</summary>
    Hazard,

    /// <summary>Alerting other ARCs and calling more in (<see cref="ArcBackup"/>, <see cref="ArcCaller"/>).</summary>
    Call,
}

/// <summary>
/// Something an ARC does by itself, such as a charge. The raid moves it on in every tick and asks it what the ARC has to know;
/// what it does to others goes through the <see cref="IArcSurroundings"/>.
/// </summary>
internal interface IArcAbility
{
    /// <summary>Which kind it is, which says when in a tick it is its turn.</summary>
    ArcAbilityKind Kind { get; }

    /// <summary>Whether it neither runs nor winds down. While its ARC sleeps, only one that is not idle is moved on, until it is.</summary>
    bool Idle { get; }

    /// <summary>Whether the ARC keeps its place for it.</summary>
    bool HoldsStill { get; }

    /// <summary>Whether the ARC's other abilities find themselves held meanwhile (<see cref="ArcSituation.Held"/>).</summary>
    bool HoldsOthers { get; }

    /// <summary>What it makes the ARC be or do that clients pose and sound the ARC by.</summary>
    ArcStatuses Statuses => ArcStatuses.None;

    /// <summary>Moves it on to a time; it starts by itself when it is time for it.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="arc">The ARC.</param>
    /// <param name="situation">What it knows of the ARC and its target now.</param>
    /// <param name="world">What it does to others goes there.</param>
    void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world);

    /// <summary>Its ARC is gone from the raid, which is said again in every tick: it stops, telling no client, and lets go of whom it holds on to.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="arc">The ARC.</param>
    /// <param name="world">What it does to others goes there.</param>
    void Abandon(double now, WorldArc arc, IArcSurroundings world)
    {
        // Most abilities hold on to no one, and are not moved on any more.
    }
}

/// <summary>An ability with attacks a giant chooses among its moves (<see cref="ArcSituation.Choice"/>).</summary>
internal interface IArcAttack : IArcAbility
{
    /// <summary>Where one of its attacks is.</summary>
    /// <param name="capabilityId">The capability.</param>
    /// <param name="health">The health of the ARC's parts.</param>
    /// <returns>The state; null for a capability that is none of its attacks.</returns>
    ArcAttackState? StateOf(int capabilityId, IReadOnlyList<double> health);
}

/// <summary>An ability that fires a weapon whose stages can play animations of its ARC (<see cref="ArcAnimationSet.OnWeapon"/>).</summary>
internal interface IArcWeaponAbility : IArcAbility
{
    /// <summary>The weapon's capability.</summary>
    int CapabilityId { get; }

    /// <summary>Where it is in its attack.</summary>
    ArcWeaponStage Stage { get; }
}
