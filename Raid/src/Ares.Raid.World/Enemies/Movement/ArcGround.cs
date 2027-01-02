using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Physics;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>
/// How one ARC that does not fly is moved: it stands in for the idle flight, the hit reaction and the engaged flight of a
/// flying one. A way of moving says where the ARC is, what it does about what it perceives, and what its blackboard shows
/// of that; its weapons, its health and its wreck are the same as any other ARC's.
/// </summary>
internal abstract class ArcGround
{
    /// <summary>Where it is and how it moves.</summary>
    public abstract ArcPose Pose { get; }

    /// <summary>What other ARCs push as they bump into it, or null for one they cannot push.</summary>
    public abstract IArcPushable? Body { get; }

    /// <summary>Where its legs are, for their blackboard variable (<see cref="ArcClass.PartPosesSlot"/>), or null for an ARC without legs that the server moves.</summary>
    /// <param name="gone">The parts of its wreck that were searched empty.</param>
    /// <returns>The poses.</returns>
    public virtual ArcPartPoses? PartPoses(IReadOnlyList<int> gone) => null;

    /// <summary>Where its feet are and how it steps, for an ARC whose legs clients work out from that (<see cref="ArcClass.Feet"/>); null for any other.</summary>
    public virtual (ArcFeet Feet, ArcStepCycle Cycle)? Steps => null;

    /// <summary>How the legs of a hovering ARC are turned to the ground (<see cref="ArcClass.LegAnglesSlot"/>); null for any other.</summary>
    public virtual ArcLegAngles? LegAngles => null;

    /// <summary>Where one of its parts is, when the server knows it apart from the body.</summary>
    /// <param name="partId">The part.</param>
    /// <returns>The place, or null.</returns>
    public virtual Vector3D? PartLocation(int partId) => null;

    /// <summary>Whether one of its parts fell off it and lies still.</summary>
    /// <param name="partId">The part.</param>
    /// <returns>Whether it does.</returns>
    public virtual bool Lies(int partId) => false;

    /// <summary>Where the middle of one of its parts is: a leg's place is the joint it starts at, up to 10 m from its other end.</summary>
    /// <param name="partId">The part.</param>
    /// <returns>The place, or null when the server doesn't know the part apart from the body.</returns>
    public virtual Vector3D? PartMiddle(int partId) => PartLocation(partId);

    /// <summary>Whether it lies still, for a wreck.</summary>
    public abstract bool AtRest { get; }

    /// <summary>Whether it fell out of the map.</summary>
    public virtual bool Lost => false;

    /// <summary>Whether it may sleep where it is while no player is near: clients that still have it see it as it fell asleep, so it lies or stands still.</summary>
    public abstract bool Settled { get; }

    /// <summary>Whether it goes on while it lives wherever the players are, as one that is seen across the map does.</summary>
    public virtual bool NeverSettles => false;

    /// <summary>Whether it is to settle, since no player is near and it has nothing else to do.</summary>
    public bool Settles { get; set; }

    /// <summary>Where it faces, when its body's rotation does not tell (<see cref="ArcClass.FacingPartId"/>); null when it does.</summary>
    public virtual Rotator? Facing => null;

    /// <summary>How its body is turned, for one that rolls over; null for any other.</summary>
    public virtual Quaternion? Attitude => null;

    /// <summary>Where it sees from and a point on the line it looks along, when its body does not tell; null when it does.</summary>
    public virtual (Vector3D Eye, Vector3D Gaze)? Sight => null;

    /// <summary>The pose its guns and the parts around them have: its body's, unless they turn on it.</summary>
    public virtual ArcPose GunPose => Pose;

    /// <summary>Where its gun is to point for its next shot, which its head turns to before anything else; null while it is not about to fire one.</summary>
    public Vector3D? Aim { get; set; }

    /// <summary>The place its head looks at, when that turns on its body (<see cref="ArcClass.HeadPartId"/>); null for any other.</summary>
    public virtual Vector3D? LooksAt => null;

    /// <summary>Whether it goes on moving while its gun fires.</summary>
    public virtual bool FiresOnTheMove => false;

    /// <summary>Whether it is a wreck.</summary>
    protected bool Dead { get; private set; }

    /// <summary>Moves it on to a time on the raid clock.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="perception">What it perceives.</param>
    /// <param name="holdsStill">Whether it is to stop where it is, because of what it does.</param>
    public abstract void Advance(double now, ArcPerception perception, bool holdsStill);

    /// <summary>Wakes it up: it goes on from now, not from when it fell asleep.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    public abstract void Wake(double now);

    /// <summary>
    /// Lets what lies still of it fall again, when it lay on placed bodies that are gone: its wreck, and the parts that came
    /// off it.
    /// </summary>
    /// <param name="gone">The bodies, by index in the map's placements.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>Whether anything falls again.</returns>
    public virtual bool DropFrom(IReadOnlyList<int> gone, double now) => false;

    /// <summary>Pushes it by a bullet.</summary>
    /// <param name="direction">The way the bullet flew (any length).</param>
    /// <param name="magnitude">The bullet's force class.</param>
    /// <returns>Whether that moved it.</returns>
    public abstract bool Hit(Vector3D direction, ForceMagnitude magnitude);

    /// <summary>Makes it shake its head from side to side: once to its left, once to its right. An ARC whose head does not turn on its body does nothing.</summary>
    /// <param name="degrees">How far the head leans to each side.</param>
    /// <param name="seconds">How long that takes.</param>
    public virtual void ShakeHead(double degrees, double seconds)
    {
    }

    /// <summary>Lets its head hang, or hold itself up again. An ARC whose head does not hang does nothing.</summary>
    /// <param name="hangs">Whether it hangs.</param>
    public virtual void Slump(bool hangs)
    {
    }

    /// <summary>Takes the strength from its joints, such as while it is stunned, or gives it back. Only an ARC that stands by that strength falls.</summary>
    /// <param name="limp">Whether it has none.</param>
    public virtual void Limp(bool limp)
    {
    }

    /// <summary>Tells it which of its thrusters still push, after a part of it broke.</summary>
    /// <param name="working">Whether each of them does, in the order of their parts.</param>
    /// <returns>Whether that slows it down; false for an ARC that does not hover.</returns>
    public virtual bool KeepThrusters(IReadOnlyList<bool> working) => false;

    /// <summary>Tells it that a part of it broke, so it can go on without what is gone.</summary>
    /// <param name="attached">Whether a part is still on it.</param>
    /// <param name="broken">Whether a part broke itself; one that did not may still be gone with what it sat on.</param>
    public virtual void Broke(Func<int, bool> attached, Func<int, bool> broken)
    {
    }

    /// <summary>Tells it that it was hurt. Most ARCs do nothing about it by themselves.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="damage">How much health its parts lost, without what went along with the part they sat on.</param>
    public virtual void Hurt(double now, double damage)
    {
    }

    /// <summary>Makes it a wreck: it no longer moves by itself.</summary>
    /// <param name="now">Raid clock, in seconds: it may have slept until then.</param>
    public virtual void Die(double now) => Dead = true;

    /// <summary>How its body is turned, for a rotation field.</summary>
    /// <param name="field">The field.</param>
    /// <returns>The rotation.</returns>
    public virtual PendulumQuaternion Rotation(PendulumQuaternionField field)
    {
        ArcPose pose = Pose;
        return PendulumRotations.FromRotation(pose.Yaw, pose.Pitch, pose.Roll, field);
    }

    /// <summary>Whether its guns point at a point, or near enough to it.</summary>
    /// <param name="point">The point, in world centimetres.</param>
    /// <param name="within">How far off they may point, in degrees.</param>
    /// <returns>True for an ARC that turns its guns as fast as it likes.</returns>
    public virtual bool PointsAt(Vector3D point, double within) => true;

    /// <summary>Whether its gun cannot fire at a point from where it is: it points elsewhere, or something is between the ARC and its muzzle.</summary>
    /// <param name="muzzle">The muzzle, in world centimetres.</param>
    /// <param name="point">The point, in world centimetres.</param>
    /// <param name="within">How far off its gun a shot may go, in degrees.</param>
    /// <returns>False for an ARC that starts to fire whenever it may.</returns>
    public virtual bool HoldsFire(Vector3D muzzle, Vector3D point, double within) => false;

    /// <summary>Where a shot meant for a point goes: there, or straight ahead of its guns when they do not point near enough to it.</summary>
    /// <param name="muzzle">The muzzle, in world centimetres.</param>
    /// <param name="point">The point, in world centimetres.</param>
    /// <param name="within">How far off its guns a shot may go, in degrees.</param>
    /// <returns>The aim point, in world centimetres.</returns>
    public virtual Vector3D AimPoint(Vector3D muzzle, Vector3D point, double within) => point;

    /// <summary>The values of its blackboard's transform variable.</summary>
    /// <param name="pose">Where it is shown and how it moves: its own <see cref="Pose"/>, unless something else carries it.</param>
    /// <param name="index">Its number in the raid.</param>
    /// <returns>The values, or null for an ARC without that variable.</returns>
    public virtual IReadOnlyList<PendulumValue>? Transform(ArcPose pose, int index) => null;
}
