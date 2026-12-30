using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Movement;

/// <summary>
/// The Grappling Hook's use in the character state: the aim, the hook it threw, the rope of a hook that holds on and the
/// swing on it. The client runs all of this itself; the server runs it along to know where the hook is, to wear the item and
/// to show it to the others. Where the client says that its hook is in another state for a few ticks in a row, the client's
/// counts: the level the server knows lacks what moves in it.
/// </summary>
/// <param name="Hook">The hook (stowed when none is out).</param>
/// <param name="Used">Whether the primary use runs: the raider aims, or reels in a hook that holds.</param>
/// <param name="CalledBack">Whether the secondary use, or the end of a swing, called the hook back that is out.</param>
/// <param name="RopeLength">How long the rope of a hook that holds may get.</param>
/// <param name="Swing">The swing on the rope, or null while the raider does not swing.</param>
public readonly record struct GrapplingHookUse(
    GrappleHookState Hook,
    bool Used = false,
    bool CalledBack = false,
    double RopeLength = GrapplingHookParameters.HookRange,
    RopeSwingState? Swing = null)
{
    // Ticks in a row the client's hook must be in another state before the server follows it: the two may be a tick or two apart.
    private const int TicksToFollow = 3;

    // How long a client is taken not to know that its use ended: a second, more than a round trip takes.
    private static readonly int s_mostUnawareTicks = (int)Math.Round(1 / PawnBlackboard.TickSeconds);

    // How far along its flight a hook is looked for something to hold on to once the client says it holds.
    private const double SurfaceReach = 200;

    /// <summary>No use yet.</summary>
    public static GrapplingHookUse None => new(GrappleHookState.Stowed);

    /// <summary>
    /// Whether the client may be ahead with a use of the item: it aims or has a hook out. A frame for the client lacks that
    /// state and would undo it.
    /// </summary>
    public bool Busy => Hook.Thrown || Used || ReportedOut;

    /// <summary>Whether the client says that a hook is out, which the server may not know of yet.</summary>
    private bool ReportedOut { get; init; }

    /// <summary>Whether the raider let go of the rope on the last tick: the hook comes back from the next one.</summary>
    public bool LetGo { get; init; }

    /// <summary>
    /// How many of the client's hooks held on to something and are back in hand. Each wears the item once, however often the
    /// server lost and found that hook meanwhile.
    /// </summary>
    public int Detaches { get; private init; }

    /// <summary>What the item was last used for, which stays known once the hook is back.</summary>
    private LastItemUseState LastUse { get; init; }

    /// <summary>When the latest primary use started, in simulation time, or null before the first.</summary>
    private int? UsedAt { get; init; }

    /// <summary>The graph-state tags of the tick's swing step.</summary>
    public ulong SwingTags { get; init; }

    /// <summary>What the tick's swing step costs in stamina.</summary>
    public double StaminaCost { get; init; }

    /// <summary>The rope of a hook that holds on: it ends just off the surface.</summary>
    public GrappleRope Rope
    {
        get
        {
            const double OffHook = GrapplingHookParameters.RopeAnchorOffset - GrapplingHookParameters.SurfaceOffset;
            Vector3D hook = Hook.Position;
            Vector3D normal = double.IsFinite(Hook.AttachmentNormal.X) && double.IsFinite(Hook.AttachmentNormal.Y) && double.IsFinite(Hook.AttachmentNormal.Z)
                ? Hook.AttachmentNormal
                : default;
            double length = double.IsFinite(RopeLength) && RopeLength >= 0 ? RopeLength : GrapplingHookParameters.HookRange;
            return new GrappleRope(
                new Vector3D(hook.X + (normal.X * OffHook), hook.Y + (normal.Y * OffHook), hook.Z + (normal.Z * OffHook)),
                length,
                AnchorVelocity: Hook.AnchorVelocity);
        }
    }

    // How many ticks in a row the client's hook has been in another state.
    private int Disagreements { get; init; }

    // Where the latest hook was when it started to come back, if any did.
    private Vector3D? LeftAt { get; init; }

    // Whether the client threw a hook that it has not said is back in hand. Without one, a held primary use aims.
    private bool ClientThrew { get; init; }

    // Whether the client's hook has held on to something.
    private bool ClientHeld { get; init; }

    // Ticks the client may still say that its hook is out after the server ended the use: it learns of that from a frame.
    private int UnawareTicks { get; init; }

    /// <summary>
    /// The use after something else ended it: the item was put away or lost, or its owner was knocked over, went down or was
    /// moved elsewhere.
    /// </summary>
    /// <returns>No use, which still counts the hook that let go.</returns>
    public GrapplingHookUse End() => None with { Detaches = ClientHeld ? Detaches + 1 : Detaches, UnawareTicks = Busy ? s_mostUnawareTicks : UnawareTicks };

    /// <summary>
    /// One tick of the item (<c>UGrapplingHookItem</c>), before the movement node runs. Letting go of the primary use throws the
    /// hook along the aim, the secondary use cancels an aim or calls the hook back. Then a hook that is out flies, holds on or
    /// comes back, and the rope of one that holds is reeled in while the primary use is held and the raider does not swing.
    /// </summary>
    /// <param name="controls">The tick's controls.</param>
    /// <param name="frame">Input frame of the tick.</param>
    /// <param name="character">The character before the tick.</param>
    /// <param name="world">The level's collision, or null when the hook hits nothing static.</param>
    /// <param name="targets">Moving targets (such as walking ARCs), or null when only static collision is traced.</param>
    /// <returns>The use after the tick.</returns>
    public GrapplingHookUse StepItem(GrapplingHookControls controls, uint frame, CharacterState character, CollisionWorld? world, GrappleTargets? targets = null)
    {
        if (controls.InHand is not { } item)
        {
            return End();
        }

        if (UnawareTicks > 0 && controls.Report != GrappleReport.Stowed)
        {
            return this with { UnawareTicks = UnawareTicks - 1 };
        }

        GrapplingHookTick tick = new(frame, character, world, targets);
        GrapplingHookUse next = Heed(controls).Follow(controls, tick) with { SwingTags = 0, StaminaCost = 0, UnawareTicks = 0 };
        // Whatever the controls do, a frame that did not arrive says nothing of them.
        next = controls.Report == GrappleReport.None ? next : next.Controlled(controls, item, tick);
        return next.StepHook(tick).Reel(controls, tick);
    }

    /// <summary>
    /// The item node's hook fields (<see cref="GrapplingHookNodeFields"/>), from which other clients draw the hook and its rope.
    /// </summary>
    /// <param name="nodeFrom">Input frame the item node was laid out at; a use before it is not in the node.</param>
    /// <returns>The field values.</returns>
    public IReadOnlyList<PendulumIntegerValue> ItemNodeValues(uint nodeFrom)
    {
        List<PendulumIntegerValue> values =
        [
            new(GrapplingHookNodeFields.BitsField, Bit(Used, GrapplingHookNodeFields.ItemBeingUsedBit) | Bit(CalledBack, GrapplingHookNodeFields.SecondaryBeingUsedBit)
                | Bit(Hook.Thrown, GrapplingHookNodeFields.HookThrownBit) | Bit(Hook.Attached, GrapplingHookNodeFields.HookAttachedBit)
                | Bit(Hook.HasTarget, GrapplingHookNodeFields.HasTargetBit)),
        ];
        if (UsedAt is { } used && used >= SnapHookUse.Time(nodeFrom))
        {
            values.Add(new PendulumIntegerValue(GrapplingHookNodeFields.UseStartTimeField, GrapplingHookNodeFields.Time(used)));
            values.Add(new PendulumIntegerValue(GrapplingHookNodeFields.LastUseStateField, (ulong)LastUse));
        }

        if (!Hook.Thrown)
        {
            return values;
        }

        Add(GrapplingHookNodeFields.HookPositionXField, Hook.Position);
        Add(GrapplingHookNodeFields.HookVelocityXField, Hook.Velocity);
        values.Add(new PendulumIntegerValue(GrapplingHookNodeFields.HookCreatedTimeField, GrapplingHookNodeFields.Time(SnapHookUse.Time((uint)Hook.CreatedTick))));
        if (Hook.Retracting)
        {
            values.Add(new PendulumIntegerValue(GrapplingHookNodeFields.RetractStartTimeField, GrapplingHookNodeFields.Time(SnapHookUse.Time((uint)Hook.RetractStartTick))));
            Add(GrapplingHookNodeFields.RetractStartXField, Hook.RetractStartLocation);
        }

        if (Hook.Attached)
        {
            Add(GrapplingHookNodeFields.AttachmentXField, Rope.Pivot);
            Add(GrapplingHookNodeFields.AttachmentNormalXField, Hook.AttachmentNormal);
            values.Add(new PendulumIntegerValue(GrapplingHookNodeFields.SurfaceField, (ulong)Hook.Surface));
        }

        if (Hook.HeldRopeLength < 0)
        {
            return values;
        }

        values.Add(new PendulumIntegerValue(GrapplingHookNodeFields.HeldRopeLengthField, GrapplingHookNodeFields.Number(Hook.HeldRopeLength)));
        values.Add(new PendulumIntegerValue(GrapplingHookNodeFields.HeldWinchSpeedField, GrapplingHookNodeFields.Number(Hook.HeldWinchSpeed)));
        return values;

        void Add(int first, Vector3D vector) =>
            values.AddRange(((double[])[vector.X, vector.Y, vector.Z]).Select((number, axis) => new PendulumIntegerValue(first + axis, GrapplingHookNodeFields.Number(number))));

        static ulong Bit(bool set, int bit) => set ? 1UL << bit : 0;
    }

    // Notes what the client says of its hook. One that held on counts once the client says that it is back in hand.
    private GrapplingHookUse Heed(GrapplingHookControls controls)
    {
        switch (controls.Report)
        {
            case GrappleReport.None:
                return this;
            case GrappleReport.Stowed:
                return this with { ReportedOut = false, ClientThrew = false, ClientHeld = false, Detaches = ClientHeld ? Detaches + 1 : Detaches };
            case GrappleReport.Flying:
                return this with { ReportedOut = true, ClientThrew = true };
            case GrappleReport.Holding:
                // The tick an aim is let go on looks like a hook that holds: the first such tick does not count as held.
                bool threw = ClientThrew || !controls.FireDown;
                return this with { ReportedOut = threw, ClientThrew = threw, ClientHeld = ClientHeld || ClientThrew };
            default:
                return this with { ReportedOut = false };
        }
    }

    // Follows the client's hook where it has been in another state for some ticks.
    private GrapplingHookUse Follow(GrapplingHookControls controls, GrapplingHookTick tick)
    {
        if (controls.Report == GrappleReport.None)
        {
            return this;
        }

        if (Agrees(controls))
        {
            return this with { Disagreements = 0 };
        }

        if (Disagreements + 1 < TicksToFollow)
        {
            return this with { Disagreements = Disagreements + 1 };
        }

        GrapplingHookUse next = this with { Disagreements = 0 };
        return controls.Report switch
        {
            GrappleReport.Stowed => next.Stow(),
            GrappleReport.Retracting => Hook.Committed ? next.CallBack(tick, skipDelay: !Hook.Attached) : next with { Used = false },
            // A hook that already comes back here flies on there.
            GrappleReport.Flying when Hook.Thrown => next with { Hook = Hook with { RetractStartTick = -1, CreatedTick = (int)tick.Frame }, CalledBack = false },
            GrappleReport.Flying => next.Throw(controls, tick),
            _ when !ClientThrew => next.Stow() with { Used = true, UsedAt = tick.Time, LastUse = LastItemUseState.PrimaryUse },
            _ => next.HoldOn(controls, tick),
        };
    }

    // Whether the hook is in the state the client says. A hook that holds on here may fly on there, past something the server
    // takes for solid or off a raider it glanced: where it goes the server cannot know, so it stays until the client's holds.
    private bool Agrees(GrapplingHookControls controls) => controls.Report switch
    {
        GrappleReport.Stowed => !Hook.Thrown && !Used,
        GrappleReport.Retracting => Hook.Retracting || !(Hook.Thrown || Used),
        GrappleReport.Flying => Hook.Committed,
        // Without a hook that held on the client aims, up to the tick it lets go on.
        _ => Hook.Attached || (!Hook.Thrown && Used && !ClientHeld),
    };

    // What the raider does with the item: the primary use first, then the secondary one, as the item node runs them.
    private GrapplingHookUse Controlled(GrapplingHookControls controls, GrapplingHookInHand item, GrapplingHookTick tick)
    {
        GrapplingHookUse next = this;
        if (item.UseStarted && (Hook.Attached || (!Hook.Thrown && !ClientThrew && item.Usable)))
        {
            next = this with { Used = true, UsedAt = tick.Time, LastUse = LastItemUseState.PrimaryUse };
        }
        else if (Used && !controls.FireDown)
        {
            // An aim something else ended on the client throws nothing: it says that nothing can be called back.
            next = !Hook.Thrown && item.Usable && controls.Report != GrappleReport.Stowed ? Throw(controls, tick) : this with { Used = false };
        }

        return !controls.SecondaryPressed ? next
            : next.Hook.Committed ? next.CallBack(tick, skipDelay: false)
            : next.Used ? next with { Used = false, LastUse = LastItemUseState.SecondaryUse }
            : next;
    }

    // The hook's own tick: it comes back, holds on or flies.
    private GrapplingHookUse StepHook(GrapplingHookTick tick)
    {
        if (!Hook.Thrown)
        {
            return this;
        }

        if (Hook.Retracting)
        {
            GrappleHookState back = GrapplingHookMovement.RetractStep(Hook, (int)tick.Frame, tick.ThrowOrigin);
            return back.Thrown ? this with { Hook = back } : Stow();
        }

        if (Hook.Attached)
        {
            if (LetGo)
            {
                return CallBack(tick, skipDelay: false);
            }

            if (Hook.Anchor is not { } binding)
            {
                return this;
            }

            if (tick.Targets?.Sample(binding) is not { } pose)
            {
                return CallBack(tick, skipDelay: true);
            }

            Vector3D previousSurface = new(
                Hook.Position.X - (Hook.AttachmentNormal.X * GrapplingHookParameters.SurfaceOffset),
                Hook.Position.Y - (Hook.AttachmentNormal.Y * GrapplingHookParameters.SurfaceOffset),
                Hook.Position.Z - (Hook.AttachmentNormal.Z * GrapplingHookParameters.SurfaceOffset));
            if (Distance(pose.Point, previousSurface) > MaxAnchorJumpPerTick || !HasLineOfSight(tick.World, tick.Centre, pose.Point))
            {
                return CallBack(tick, skipDelay: true);
            }

            Vector3D velocity = pose.Velocity != default
                ? pose.Velocity
                : new Vector3D(
                    (pose.Point.X - previousSurface.X) / PawnBlackboard.TickSeconds,
                    (pose.Point.Y - previousSurface.Y) / PawnBlackboard.TickSeconds,
                    (pose.Point.Z - previousSurface.Z) / PawnBlackboard.TickSeconds);
            return this with
            {
                Hook = Hook with
                {
                    Position = Along(pose.Point, pose.Normal, GrapplingHookParameters.SurfaceOffset),
                    AttachmentNormal = pose.Normal,
                    AnchorVelocity = velocity,
                },
            };
        }

        GrappleFlightStep flight = GrapplingHookMovement.Fly(Hook, (int)tick.Frame, tick.Centre, tick.HalfHeight, tick.InAir, PawnBlackboard.TickSeconds, tick.Trace);
        GrapplingHookUse next = this with { Hook = flight.State };
        return flight.Outcome switch
        {
            GrappleFlightOutcome.Attached => next with { RopeLength = GrapplingHookParameters.HookRange },
            GrappleFlightOutcome.Missed => next with
            {
                Hook = flight.State with { Velocity = default },
                CalledBack = true,
                LeftAt = flight.State.RetractStartLocation,
                LastUse = LastItemUseState.SecondaryUse,
            },
            _ => next,
        };
    }

    // The rope of a hook that holds while the raider does not swing: as long as it gets, or reeled in by the held primary use.
    private GrapplingHookUse Reel(GrapplingHookControls controls, GrapplingHookTick tick)
    {
        if (!Hook.Attached)
        {
            return this;
        }

        if (Swing is not null)
        {
            return this with { Hook = Hook with { HeldRopeLength = -1, HeldWinchSpeed = 0 } };
        }

        Vector3D pivot = Rope.Pivot;
        (double x, double y) = (pivot.X - tick.Centre.X, pivot.Y - tick.Centre.Y);
        double flat = Math.Sqrt((x * x) + (y * y));
        double speed = controls.FireDown
            ? GrapplingHookParameters.ReelSpeed * GrapplingHookMovement.ReelSpeedScale(controls.Direction, flat > 0 ? new Vector3D(x / flat, y / flat, 0) : default)
            : 0;
        double held = Hook.HeldRopeLength;
        double length = GrapplingHookMovement.HeldRopeLength(controls.FireDown, Distance(pivot, tick.Centre), speed * PawnBlackboard.TickSeconds, ref held);
        return this with { Hook = Hook with { HeldRopeLength = held, HeldWinchSpeed = speed }, RopeLength = length };
    }

    private GrapplingHookUse Throw(GrapplingHookControls controls, GrapplingHookTick tick) => this with
    {
        Hook = GrapplingHookMovement.Throw((int)tick.Frame, tick.ThrowOrigin, controls.Aim, tick.Character.Velocity),
        Used = false,
        CalledBack = false,
        LetGo = false,
        LeftAt = null,
    };

    // The client's hook holds on to something the server's did not: what lies on its way, else where it is.
    private GrapplingHookUse HoldOn(GrapplingHookControls controls, GrapplingHookTick tick)
    {
        Vector3D centre = tick.Centre;
        (Vector3D from, Vector3D to) = Hook.Committed
            ? (Hook.Position, Along(Hook.Position, Hook.Velocity, SurfaceReach))
            : (centre, LeftAt ?? Along(centre, controls.Aim, GrapplingHookParameters.HookRange));
        Vector3D nowhere = Hook.Committed ? from : to;
        GrappleHit hit = tick.Trace(from, to)
            ?? new GrappleHit(nowhere, Along(default, new Vector3D(centre.X - nowhere.X, centre.Y - nowhere.Y, centre.Z - nowhere.Z), 1));
        return this with
        {
            Hook = new GrappleHookState(Thrown: true, Attached: true, HasTarget: true, CreatedTick: Hook.Thrown ? Hook.CreatedTick : (int)tick.Frame,
                Position: Along(hit.Point, hit.Normal, GrapplingHookParameters.SurfaceOffset), AttachmentNormal: hit.Normal, Surface: hit.Surface,
                Anchor: hit.Anchor),
            Used = false,
            CalledBack = false,
            LetGo = false,
            RopeLength = GrapplingHookParameters.HookRange,
        };
    }

    // The hook starts to come back, which the game counts as a secondary use whatever the reason.
    private GrapplingHookUse CallBack(GrapplingHookTick tick, bool skipDelay) => this with
    {
        Hook = GrapplingHookMovement.Retract(Hook, (int)tick.Frame, skipDelay) with { Velocity = default },
        Used = false,
        CalledBack = true,
        LetGo = false,
        Swing = null,
        LeftAt = Hook.Position,
        LastUse = LastItemUseState.SecondaryUse,
    };

    // The hook is back in hand. Where it held on last stays known for a client whose hook still does.
    private GrapplingHookUse Stow() => this with
    {
        Hook = GrappleHookState.Stowed,
        Used = false,
        CalledBack = false,
        LetGo = false,
        RopeLength = GrapplingHookParameters.HookRange,
        Swing = null,
    };

    // Largest displacement (cm) a moving anchor may make in one tick before treating it as a teleport and detaching.
    private const double MaxAnchorJumpPerTick = 500;

    private static double Distance(Vector3D a, Vector3D b) =>
        Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)) + ((a.Z - b.Z) * (a.Z - b.Z)));

    // Whether static level geometry does not block the rope between the character's capsule centre and the anchor point.
    private static bool HasLineOfSight(CollisionWorld? world, Vector3D from, Vector3D to)
    {
        if (world is null)
        {
            return true;
        }

        Vector3D way = new(to.X - from.X, to.Y - from.Y, to.Z - from.Z);
        double length = Distance(way, default);
        double checkLength = length - GrapplingHookParameters.SurfaceOffset - 1;
        return checkLength <= 0 || SnapHookAim.Hit(world, from, way, checkLength, GameCollisionChannels.AiTraceProjectile) is null;
    }

    // The point a distance along a direction of any length.
    private static Vector3D Along(Vector3D from, Vector3D direction, double distance)
    {
        double length = Distance(direction, default);
        double share = length > 0 ? distance / length : 0;
        return new Vector3D(from.X + (direction.X * share), from.Y + (direction.Y * share), from.Z + (direction.Z * share));
    }

    /// <summary>Where a thrown hook or grenade leaves the raider: 18 cm to the side and 45 cm above the middle of the capsule, following shoulder swap and crouch.</summary>
    internal static Vector3D ThrownFrom(Vector3D feet, double halfHeight, double yawRadians, bool shoulderSwapped)
    {
        (double sinYaw, double cosYaw) = Math.SinCos(yawRadians);
        Vector3D side = SnapHookAim.Heading(new Vector3D(0, shoulderSwapped ? -GrapplingHookParameters.ThrowSide : GrapplingHookParameters.ThrowSide,
            GrapplingHookParameters.ThrowHeight), sinYaw, cosYaw);
        return new Vector3D(feet.X + side.X, feet.Y + side.Y, feet.Z + halfHeight + side.Z);
    }

    // Where the character is on the tick and what the hook meets in the level or among moving targets.
    private readonly record struct GrapplingHookTick(uint Frame, CharacterState Character, CollisionWorld? World, GrappleTargets? Targets)
    {
        public int Time => SnapHookUse.Time(Frame);

        public bool InAir => Character.Body is { Airborne: true };

        public double HalfHeight => Character.OnCrouchedCapsule ? GroundContactParameters.CrouchedHalfHeight : PlayerStartCapsule.Group.HalfHeight;

        /// <summary>The middle of the character's capsule, where the rope starts.</summary>
        public Vector3D Centre
        {
            get
            {
                Vector3D feet = Character.Body?.Position ?? Character.Position;
                return feet with { Z = feet.Z + HalfHeight };
            }
        }

        /// <summary>Where a hook leaves the raider and comes back to.</summary>
        public Vector3D ThrowOrigin => ThrownFrom(Character.Body?.Position ?? Character.Position, HalfHeight, Character.Yaw, Character.ShoulderSwapped);

        /// <summary>The first thing on a part of the hook's way: of static level geometry and moving targets, whichever is nearer.</summary>
        public GrappleHit? Trace(Vector3D from, Vector3D to)
        {
            Vector3D way = new(to.X - from.X, to.Y - from.Y, to.Z - from.Z);
            double length = Distance(way, default);
            if (length == 0)
            {
                return null;
            }

            GrappleHit? staticHit = null;
            if (World is { } world)
            {
                CollisionHit? climbable = SnapHookAim.Hit(world, from, way, length, GameCollisionChannels.Climbable, CollisionComplexity.Simple);
                CollisionHit? solid = SnapHookAim.Hit(world, from, way, length, GameCollisionChannels.AiTraceProjectile);
                CollisionHit? first = climbable is { } near && (solid is not { } far || near.Distance <= far.Distance) ? climbable : solid;
                if (first is { } hit)
                {
                    staticHit = new GrappleHit(hit.Point, new Vector3D(hit.Normal.X, hit.Normal.Y, hit.Normal.Z), hit.Surface);
                }
            }

            GrappleHit? movingHit = Targets?.Trace(from, to);
            if (movingHit is not { } arcHit)
            {
                return staticHit;
            }

            if (staticHit is not { } worldHit)
            {
                return arcHit;
            }

            return Distance(from, arcHit.Point) < Distance(from, worldHit.Point) ? arcHit : worldHit;
        }
    }
}
