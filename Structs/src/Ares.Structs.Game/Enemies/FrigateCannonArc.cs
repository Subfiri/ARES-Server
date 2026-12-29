using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// What the Frigate's cannon is: a gun with two barrels that hangs upside down under the ship and shells the ground below
/// (<see cref="FrigateArrival.CannonMount"/>).
/// </summary>
public static class FrigateCannonArc
{
    /// <summary>The frame, which the ship holds.</summary>
    public const int FramePartId = 0;

    /// <summary>The joint its barrels turn sideways with.</summary>
    public const int GimbalPartId = 1;

    /// <summary>The part its barrels are on, which turns up and down.</summary>
    public const int ReceiverPartId = 4;

    /// <summary>
    /// Its eye, whose aim the gun follows. It is no bone but a proxy on the sensor that takes no damage of its own, so its
    /// number comes after those of the seven bones.
    /// </summary>
    public const int EyePartId = 7;

    /// <summary>Slot of its animations (<see cref="ArcAnimations"/>).</summary>
    public const int AnimationsSlot = 6;

    /// <summary>The kick of the right barrel.</summary>
    public const int FireRightAnimation = 0;

    /// <summary>The kick of the left barrel.</summary>
    public const int FireLeftAnimation = 1;

    /// <summary>The way it comes out of its housing.</summary>
    public const int EmergeAnimation = 2;

    private const int AnimationCount = 3;

    /// <summary>
    /// The Frigate's cannon. It never moves, so it has no <see cref="ArcBlackboard.TransformSlot"/> and no
    /// <see cref="ArcBlackboard.CombatRecordSlot"/> (both -1): the last variable is its animations. Its barrels do not
    /// disperse, so it has no variable for that either.
    /// </summary>
    public static ArcClass Class { get; } = new(
        "frigatecannon",
        new ArchetypeClass("/Game/Pioneer/Enemies/Turret/Rose/C_Rose.C_Rose_C", "/Game/Pioneer/Enemies/Turret/Rose/C_Rose.Default__C_Rose_C"),
        "DA_EnemyType_Rose",
        new ArcBlackboard(14, 20, -1, 4, -1, 0, 2, 1, 0,
        [
            .. ArcBlackboard.Standing.InitialState.Where(variable => variable.Slot < AnimationsSlot),
            new PendulumVariable(AnimationsSlot, 20, 1, ArcAnimations.DescriptorId, ArcAnimations.Unplayed(AnimationCount).Values()),
        ]),
        ArcAttributeSets.OnePartSet,
        100000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal))
    {
        Barrage = FrigateBarrage.Ability,
        BarrageAimPartId = EyePartId,
        Animations = new ArcAnimationSet(AnimationsSlot, AnimationCount, []) { FromSpawn = [EmergeAnimation], OnMuzzle = [FireLeftAnimation, FireRightAnimation] },
    };
}

/// <summary>The barrage of the Frigate's cannon: its capability and its state machine.</summary>
public static class FrigateBarrage
{
    /// <summary>The barrage's capability id.</summary>
    public const byte CapabilityId = 0;

    /// <summary>The capability with the states of its state machine.</summary>
    public static ArcAbility Ability { get; } = new(CapabilityId, new AbilityStates(
        WindUp: new CapabilityStatePath([5]),
        Ready: new CapabilityStatePath([14]),
        Active: new CapabilityStatePath([28]),
        Success: new CapabilityStatePath([31]),
        Failure: new CapabilityStatePath([15]),
        Ending: new CapabilityStatePath([16]),
        EndingFailed: new CapabilityStatePath([6]),
        WindDown: new CapabilityStatePath([13]),
        WindDownFailed: new CapabilityStatePath([2]),
        Idle: new CapabilityStatePath([12])));
}
