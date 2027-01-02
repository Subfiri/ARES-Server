using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Enemies;

/// <summary>Why an ARC died.</summary>
public enum ArcDeathCause
{
    /// <summary>A bullet broke its frame.</summary>
    Shot,

    /// <summary>A collision broke its frame.</summary>
    Collision,

    /// <summary>It destroyed itself after staying stuck on the ground.</summary>
    Stuck,

    /// <summary>It destroyed itself after staying upside down.</summary>
    UpsideDown,

    /// <summary>An explosion broke its frame: its own, or that of an ARC near it.</summary>
    Exploded,

    /// <summary>The explosion of a player's round broke its frame.</summary>
    Blasted,

    /// <summary>The fire a player's round set to it broke its frame.</summary>
    Burned,

    /// <summary>Lightning broke its frame.</summary>
    Lightning,

    /// <summary>A player's melee attack broke its frame.</summary>
    Struck,

    /// <summary>An operator destroyed it.</summary>
    Operator,
}

/// <summary>A line of the raid log about ARC damage.</summary>
/// <param name="Name">The event name.</param>
/// <param name="Entry">What happened.</param>
public readonly record struct ArcDamageLogEntry(string Name, string Entry);

/// <summary>Counts of the damage the raid's ARCs took.</summary>
/// <param name="Hits">Bullet hits that changed an ARC's health.</param>
/// <param name="Collisions">Collisions that damaged an ARC.</param>
/// <param name="PartsDestroyed">Parts broken by damage (not those broken with their health group).</param>
/// <param name="Deaths">ARCs that died.</param>
public readonly record struct ArcDamageCounts(int Hits, int Collisions, int PartsDestroyed, int Deaths);

/// <summary>One damage event an ARC took.</summary>
/// <param name="Arc">The ARC.</param>
/// <param name="Cause">What dealt it.</param>
/// <param name="Instigator">Network id of the pawn credited with it, 0 for none.</param>
/// <param name="FrameDamage">The health its frame lost, struck itself or through damage passed on from another part.</param>
/// <param name="Destroyed">Whether it killed the ARC.</param>
/// <param name="At">Raid clock.</param>
public sealed record ArcDamageTaken(WorldArc Arc, ArcDeathCause Cause, uint Instigator, double FrameDamage, bool Destroyed, double At)
{
    /// <summary>Technical name of the item that dealt it; null for none, or one that is not known.</summary>
    public string? Item { get; init; }

    /// <summary>Which throwable that was (<see cref="Actors.RaidGrenade.Index"/>), so that what a single one does can be added up; null for anything else.</summary>
    public int? Thrown { get; init; }

    /// <summary>The parts it broke off itself, without those that went along with them.</summary>
    public IReadOnlyList<ArcDamagePart> Broken { get; init; } = [];
}

/// <summary>The damage the raid's ARCs take: bullets, melee attacks, collisions, self-destruct and operator commands, and their deaths.</summary>
public sealed partial class WorldArcs
{
    /// <summary>Name of the log line of each damage event.</summary>
    public const string DamageEventName = "raid_arc_damage";

    /// <summary>Name of the log line of each part broken by damage.</summary>
    public const string PartDestroyedEventName = "raid_arc_part_destroyed";

    /// <summary>Name of the log line of each death.</summary>
    public const string DiedEventName = "raid_arc_died";

    private uint _eventCounter;

    /// <summary>Told of each damage event, once it is applied.</summary>
    public Action<ArcDamageTaken>? Damaged { get; init; }

    /// <summary>
    /// What the damage of an attack on an ARC is multiplied by, 0 or more, asked with the network id of the pawn it comes from; without,
    /// nothing is. An ARC's falls and its own end aren't attacks.
    /// </summary>
    public Func<WorldArc, uint, double>? DamageMultiplier { get; init; }

    /// <summary>The raid's ARC damage events to log.</summary>
    public EventLog<ArcDamageLogEntry> DamageEvents { get; } = [];

    /// <summary>Counts of the damage the raid's ARCs took.</summary>
    public ArcDamageCounts DamageCounts { get; private set; }

    /// <summary>An ARC's health.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>Its health, or null when it takes no damage.</returns>
    public ArcHealth? Health(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _motions[arc.Index].Health;
    }

    /// <summary>
    /// A projectile of a gun hits an ARC on a bone (<see cref="ArcDamageCalculator.Shoot"/>): the hit part and the parts
    /// it passes damage on to lose health, a broken thruster stops pushing (the ARC is then in its hit flight for good) and
    /// a broken frame kills it. A hit on a part already broken lands on what that part sat on, until it lies on the ground.
    /// Such a part, a wreck, a bone of no part and an unknown shot take no damage.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="bone">The bone the hit names.</param>
    /// <param name="shot">The shot the projectile comes from; null when it is unknown.</param>
    /// <param name="distance">Distance from the shooter to the impact, in centimetres.</param>
    /// <param name="impactPoint">Where the bullet hit it, in world centimetres.</param>
    /// <param name="instigator">Network id of the shooter's pawn, 0 when unknown.</param>
    public void Shoot(WorldArc arc, string bone, FiredShot? shot, double distance, Vector3D impactPoint, uint instigator)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArgumentNullException.ThrowIfNull(bone);
        ArcMotion motion = _motions[arc.Index];
        if (_arcs[arc.Index].Destroyed || motion.Health is not { Life: not ArcLife.Dead } health
            || shot is null || ArcDamageCalculator.HitPart(health.Model, bone) is not { } part
            || (health.IsBroken(part.PartId) && motion.Ground?.Lies(part.PartId) == true))
        {
            return;
        }

        ArcDamageOutcome outcome = ArcDamageCalculator.Shoot(_damage, health.Model, health.Health, StandingPart(health, part.PartId), shot.Damage, distance);
        if (outcome.Changes.Count == 0)
        {
            return;
        }

        DamageCounts = DamageCounts with { Hits = DamageCounts.Hits + 1 };
        Apply(arc, motion, health, outcome, impactPoint, instigator, _now ?? 0,
            string.Create(CultureInfo.InvariantCulture, $"shot by 0x{instigator:x} ({shot.Firearm}) bone {bone} part {part.PartId} at {distance / 100:0.0} m: raw {outcome.RawDamage:0.0} taken {outcome.TakenDamage:0.0} {outcome.Severity}"),
            ArcDeathCause.Shot, item: shot.Firearm);
        if (shot.Stats.TaggingSeconds > 0)
        {
            _ = Tag(arc, shot.Stats.TaggingSeconds, _now ?? 0);
        }
    }

    /// <summary>
    /// Breaks one of an ARC's parts outright on an operator's command, whatever its immunity
    /// (<see cref="ArcDamageCalculator.DestroyPart"/>); breaking the frame kills it. It is credited to the pawn last credited
    /// with damage.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="part">The part: its bone name or part id.</param>
    /// <returns>The broken part's id, or null when the ARC takes no damage, is dead, has no such part or the part is broken.</returns>
    public int? Break(WorldArc arc, string part)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArgumentNullException.ThrowIfNull(part);
        ArcMotion motion = _motions[arc.Index];
        if (_arcs[arc.Index].Destroyed || motion.Health is not { Life: not ArcLife.Dead } health)
        {
            return null;
        }

        ArcDamageModel model = health.Model;
        int partId = ArcDamageCalculator.PartOfBone(model, part)?.PartId
            ?? (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id < model.Parts.Count ? id : -1);
        if (partId < 0 || health.IsBroken(partId))
        {
            return null;
        }

        ArcDamageOutcome outcome = ArcDamageCalculator.DestroyPart(model, health.Health, partId);
        Apply(arc, motion, health, outcome, Pose(arc).Location, health.LastInstigator, _now ?? 0,
            string.Create(CultureInfo.InvariantCulture, $"operator break of part {partId} {model.Parts[partId].Bone}"), ArcDeathCause.Operator);
        return partId;
    }

    // What follows an advance of a hit ARC: a wreck's piece follows it until it comes to rest, and is placed once more where
    // it fell asleep; a live one takes the damage of each collision by its class, and a broken one destroys itself (its
    // frame broken outright, once) when stuck or upside down for long enough.
    private void Advanced(WorldArc arc, ArcMotion motion, ArcHitFlight hit)
    {
        Watch(arc, motion, hit, _now ?? 0);
        if (motion.Health is not { } health)
        {
            return;
        }

        ArcDamageProfile profile = _builds[arc.Class].Profile.Damage;
        if (health.Life == ArcLife.Dead)
        {
            if (hit.Asleep && motion.WreckSettled)
            {
                return;
            }

            PlaceWreck(arc, health);
            motion.WreckSettled = hit.Asleep;
            return;
        }

        foreach (ArcImpact impact in hit.Impacts)
        {
            TakeCollision(arc, motion, health, profile, impact);
            if (health.Life == ArcLife.Dead)
            {
                return;
            }
        }

        if (motion.Stunned)
        {
            // It lies there because of the shock: its times count from the end of that.
            hit.StartTimesOver();
            return;
        }

        bool stuck = hit.StuckSeconds >= profile.StuckSelfDestructSeconds;
        if (health.Life != ArcLife.Broken || (!stuck && hit.UpsideDownSeconds < profile.UpsideDownSelfDestructSeconds))
        {
            return;
        }

        ArcDamageOutcome destroyed = ArcDamageCalculator.DestroyPart(health.Model, health.Health, health.Model.FramePartId);
        Apply(arc, motion, health, destroyed, Pose(arc).Location, health.LastInstigator, _now ?? 0,
            stuck ? "self-destruct, stuck" : "self-destruct, upside down", stuck ? ArcDeathCause.Stuck : ArcDeathCause.UpsideDown);
    }

    // A live ARC takes the damage of a collision by its class; one too gentle for a class does nothing.
    private void TakeCollision(WorldArc arc, ArcMotion motion, ArcHealth health, ArcDamageProfile profile, ArcImpact impact)
    {
        if (ArcDamageCalculator.CollisionClass(health.Model, impact.Speed) is not { } collision
            || !profile.CollisionDamage.TryGetValue(collision.Type, out double damage) || !(damage > 0))
        {
            return;
        }

        ArcDamageOutcome outcome = ArcDamageCalculator.DamageFrame(health.Model, health.Health, damage);
        DamageCounts = DamageCounts with { Collisions = DamageCounts.Collisions + 1 };
        Apply(arc, motion, health, outcome, impact.Point, health.LastInstigator, impact.Time,
            string.Create(CultureInfo.InvariantCulture, $"{collision.Type} collision with {impact.Struck} at {impact.Speed:0} cm/s: {damage:0.0}"), ArcDeathCause.Collision);
    }

    // Applies one damage event to an ARC and logs it: its table entries, a broken thruster stops pushing, and a broken frame
    // kills it (with the given cause).
    private void Apply(WorldArc arc, ArcMotion motion, ArcHealth health, ArcDamageOutcome outcome, Vector3D impact, uint instigator, double now, string what,
        ArcDeathCause cause, ArcDamageType type = ArcDamageType.Blunt, string? item = null, int? thrown = null)
    {
        if (outcome.Changes.Count == 0)
        {
            return;
        }

        ForgetStates();
        _eventCounter++;
        HashSet<int> hung = [.. _builds[arc.Class].Profile.Staggers.Count == 0 ? [] : health.Model.Parts.Select(part => part.PartId).Where(part => Attached(health, part))];
        ArcDamageEvent damageEvent = new(ArcDamageEntry.EventIdFlag | _eventCounter, Math.Max(0, now - _worldStart), impact, instigator, type);
        health.Apply(outcome, damageEvent);
        if (outcome.FrameDestroyed && arc.Class.WreckPartId is { } root && !health.IsBroken(root))
        {
            // The part its wreck's piece names goes with the frame, by the ARC itself. The frame hangs from it, so a client only
            // lets it fall and be searched when it is told that it broke too.
            ArcPartChange chained = new(root, 0, 0, 0, ArcDamageReason.ChainDestroyed, ArcDamageSeverity.Normal, Propagated: false);
            health.Apply(new ArcDamageOutcome(0, 0, ArcDamageSeverity.Normal, [chained], false),
                damageEvent with { Instigator = OwnInstigator(arc), DamageType = ArcDamageType.Blunt });
        }

        ArcDamageModel model = health.Model;
        DamageEvents.Add(new ArcDamageLogEntry(DamageEventName, string.Create(CultureInfo.InvariantCulture,
            $"{Describe(arc)} {what}; event 0x{damageEvent.EventId:x8}: {Changes(model, outcome)}; part hp {(outcome.Changes.FirstOrDefault(change => !change.Propagated) is { } changed ? changed.Health : 0):0.0}, frame hp {health.FrameHealth:0.0}/{model.Parts[model.FramePartId].MaxHealth:0}")));
        bool killed = outcome.FrameDestroyed;
        List<ArcDamagePart> broken = [];
        foreach (ArcPartChange change in outcome.Changes.Where(change => change.Reason == ArcDamageReason.Destroyed && change.PartId != model.FramePartId))
        {
            Broke(arc, motion, model.Parts[change.PartId], instigator);
            broken.Add(model.Parts[change.PartId]);
            if (!outcome.FrameDestroyed)
            {
                BreakOff(arc, motion, change.PartId, now);
                if (arc.Class == BullyArc.Class && change.PartId == BullyEnrage.EnragePartId
                    && (motion.BullyEnrage ??= new BullyEnrageState()).OnPartBroken(change.PartId, now))
                {
                    DamageEvents.Add(new ArcDamageLogEntry("raid_arc_enraged", string.Create(CultureInfo.InvariantCulture,
                        $"{Describe(arc)} enraged on part {change.PartId} break at t={now:0.00}")));
                }
            }

            foreach (int chained in arc.Class.ChainedParts.GetValueOrDefault(change.PartId) ?? [])
            {
                // Each part that goes along is an event of its own, by the ARC itself; nothing is passed on.
                if (health.IsBroken(chained))
                {
                    continue;
                }

                _eventCounter++;
                ArcPartChange gone = new(chained, 0, 0, 0, ArcDamageReason.ChainDestroyed, ArcDamageSeverity.Normal, Propagated: false);
                bool frame = chained == model.FramePartId;
                health.Apply(new ArcDamageOutcome(0, 0, ArcDamageSeverity.Normal, [gone], frame),
                    damageEvent with { EventId = ArcDamageEntry.EventIdFlag | _eventCounter, Instigator = OwnInstigator(arc) });
                if (frame)
                {
                    // It cannot live without that part: whoever broke it killed the ARC.
                    killed = true;
                    continue;
                }

                Broke(arc, motion, model.Parts[chained], OwnInstigator(arc));
                broken.Add(model.Parts[chained]);
            }
        }

        motion.Ground?.Broke(part => Attached(health, part), health.IsBroken);
        if (killed)
        {
            Die(arc, motion, health, cause, instigator);
            LeaveFire(arc, motion, now);
            FallApart(arc, motion, now);
            WreckLoot?.Died(arc.Index, arc.Class.EnemyType, now, SearchedParts(arc));
        }
        else
        {
            LoseParts(arc, health);

            // What breaks on a leg that already lies on the ground staggers it no more.
            Stagger(arc, motion, broken.Where(part => hung.Contains(part.PartId)), now);
        }

        double frameDamage = -outcome.Changes.Where(change => change.PartId == model.FramePartId && change.Reason != ArcDamageReason.GroupDestroyed).Sum(change => change.Change);
        motion.ThrowingOff?.Hurt(instigator, frameDamage);
        (motion.Shield as ArcReactiveShield)?.Hurt(now, frameDamage / model.Parts[model.FramePartId].MaxHealth);
        motion.Ground?.Hurt(now, -outcome.Changes.Where(static change => change.Reason != ArcDamageReason.GroupDestroyed).Sum(static change => change.Change));

        Damaged?.Invoke(new ArcDamageTaken(arc, cause, instigator, frameDamage, killed, now)
        {
            Item = item,
            Thrown = thrown,
            Broken = [.. outcome.Changes.Where(change => change.Reason == ArcDamageReason.Destroyed && change.PartId != model.FramePartId).Select(change => model.Parts[change.PartId])],
        });
    }

    // Counts and logs a broken part; a broken thruster stops pushing.
    private void Broke(WorldArc arc, ArcMotion motion, ArcDamagePart part, uint instigator)
    {
        DamageCounts = DamageCounts with { PartsDestroyed = DamageCounts.PartsDestroyed + 1 };
        string effect = "";
        if (motion is { Ground: { } ground, Health: { } health })
        {
            // A part that thrusters sit on takes them along.
            bool[] working = [.. health.Model.Parts.Where(each => each.Thruster).Select(thruster => Attached(health, thruster.PartId))];
            effect = ground.KeepThrusters(working) ? " (slower)" : "";
        }
        else if (part.Thruster)
        {
            effect = HitFlight(arc, motion)?.BreakThruster(part.Bone) == true ? " (thruster, stopped)" : " (thruster, no flight to stop)";
        }

        DamageEvents.Add(new ArcDamageLogEntry(PartDestroyedEventName, string.Create(CultureInfo.InvariantCulture,
            $"{Describe(arc)} part {part.PartId} {part.Bone}{effect} by 0x{instigator:x}")));
    }

    // A dead ARC becomes a wreck: its power goes for good and it flies no engaged flight, so it falls and tumbles until it
    // comes to rest, its piece in the debris list following it.
    private void Die(WorldArc arc, ArcMotion motion, ArcHealth health, ArcDeathCause cause, uint instigator)
    {
        Disengage(motion);
        motion.DiedOf = cause;
        motion.Ground?.Die(_now ?? 0);
        HitFlight(arc, motion)?.PowerOff();
        PlaceWreck(arc, health);
        DamageCounts = DamageCounts with { Deaths = DamageCounts.Deaths + 1 };
        Vector3D at = Pose(arc).Location;
        DamageEvents.Add(new ArcDamageLogEntry(DiedEventName, string.Create(CultureInfo.InvariantCulture,
            $"{Describe(arc)} cause {cause} by 0x{instigator:x} at ({at.X:0}, {at.Y:0}, {at.Z:0})")));
    }

    // Its hit flight, started from its pose when it has none yet; null for an ARC that cannot react (no movement profile).
    private ArcHitFlight? HitFlight(WorldArc arc, ArcMotion motion)
    {
        if (motion.Hit is null && motion.Profile is { } profile)
        {
            motion.Hit = HitReaction(arc, motion, profile);
        }

        return motion.Hit;
    }

    private void PlaceWreck(WorldArc arc, ArcHealth health)
    {
        ArcPose pose = Pose(arc);
        health.PlaceWreck(_motions[arc.Index].Ground?.Rotation(ArcDebrisEntry.RotationField)
            ?? PendulumRotations.FromRotation(pose.Yaw, pose.Pitch, pose.Roll, ArcDebrisEntry.RotationField), pose.Location, arc.Class.WreckPartId);
    }

    private ArcHealth HealthOf(ArcClass arc) =>
        new(_builds[arc].DamageModel, ArcDamageTable.CapacityOf(arc.Blackboard.InitialState.First(variable => variable.Slot == arc.Blackboard.DamageSlot).DescriptorId));

    private static string Describe(WorldArc arc) => string.Create(CultureInfo.InvariantCulture, $"arc #{arc.Index} {arc.Class.Name}");

    private static string Changes(ArcDamageModel model, ArcDamageOutcome outcome) => string.Join(", ", outcome.Changes.Select(change =>
        string.Create(CultureInfo.InvariantCulture, $"{model.Parts[change.PartId].Bone} {change.Change:0.0} to {change.Health:0.0} ({change.Reason})")));
}
