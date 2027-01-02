using System.Globalization;
using System.Text.Json.Nodes;
using Ares.Common.Game.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Sight;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Enemies;

/// <summary>An alertness the operator holds an ARC at, and its target (0 for none).</summary>
/// <param name="Alertness">The alertness.</param>
/// <param name="Target">The target's <see cref="ArcAiState.TargetComponentName"/> component, or 0.</param>
public readonly record struct ArcForcedAlertness(int Alertness, ulong Target);

/// <summary>A line of the raid log about a change of an ARC's alertness or target.</summary>
/// <param name="Arc">The ARC's index in <see cref="WorldArcs.All"/>.</param>
/// <param name="Class">The ARC.</param>
/// <param name="Change">The change and its cause.</param>
public readonly record struct ArcAlertnessLogEntry(int Arc, ArcClass Class, ArcAlertnessChange Change)
{
    /// <summary>
    /// The line's fields: the ARC, its alertness and target before and after (targets and the player as hexadecimal
    /// <see cref="ArcAiState.TargetComponentName"/> components), the cause's name and player, its distance (metres) and
    /// angle off the ARC's heading (degrees) when known, the sight line's clearness for sight, the ARC's awareness of the
    /// player after the change, and the raid clock.
    /// </summary>
    /// <returns>The fields.</returns>
    public JsonObject ToJson()
    {
        ArcSensing cause = Change.Cause;
        return new JsonObject
        {
            ["arc"] = Arc,
            ["class"] = Class.Name,
            ["from"] = ArcAlertnessChange.Name(Change.From),
            ["to"] = ArcAlertnessChange.Name(Change.To),
            ["from_target"] = Hex(Change.FromTarget),
            ["target"] = Hex(Change.ToTarget),
            ["cause"] = cause.Name,
            ["player"] = Hex(cause.Player),
            ["distance_m"] = cause.Distance is { } distance ? Math.Round(distance / 100, 1) : null,
            ["angle_deg"] = cause.Angle is { } angle ? Math.Round(angle) : null,
            ["clearness"] = cause.Clearness is { } clearness ? Math.Round(clearness, 2) : null,
            ["awareness"] = Change.Awareness,
            ["clock"] = Math.Round(Change.Clock, 2),
        };
    }

    private static string Hex(ulong value) => string.Create(CultureInfo.InvariantCulture, $"0x{value:x}");
}

/// <summary>
/// What ARCs perceive and show of it. Each ARC with an awareness profile looks at and listens to the raid's players
/// (<see cref="Players"/>) every sight interval through the raid's sight lines (collision and <see cref="SightBlockers"/>),
/// hears shots (<see cref="HearShot"/>), bullets that fly past (<see cref="HearBullet"/>) and loud things the world does (<see cref="HearWorldNoise"/>), is provoked by hits
/// and answers hits on ARCs near it (<see cref="Provoke"/>), and passes alerts to the other ARCs of its spawner
/// (<see cref="ArcAwareness"/>). It shows its AI state (<see cref="ArcAiState"/>) and combat record
/// (<see cref="ArcCombatRecord"/>); the operator can hold it at any alertness, toward a target (<see cref="ForceAlertness"/>),
/// over what it perceives. Each change of the alertness or target it shows is logged with its cause
/// (<see cref="AlertnessEvents"/>). A wreck perceives no more.
/// </summary>
public sealed partial class WorldArcs
{
    /// <summary>Name of the log line of each change of an ARC's alertness or target.</summary>
    public const string AlertnessEventName = "raid_arc_alertness";

    // Awareness an ARC the operator holds alert shows of its target: past the point where an ARC turns alert, short of full.
    private const int AlertAwareness = 128;

    // The players that were in the air at the latest look.
    private readonly HashSet<ulong> _airborne = [];

    /// <summary>The raid's changes of ARC alertness and targets to log.</summary>
    public EventLog<ArcAlertnessLogEntry> AlertnessEvents { get; } = [];

    /// <summary>The players ARCs perceive, read at each look; without, ARCs perceive only hits and shots.</summary>
    public Func<IReadOnlyList<ArcSensedPlayer>>? Players { get; init; }

    /// <summary>Whether an ARC may sense, target, or be provoked by a player component; without, all players may be targeted.</summary>
    public Func<WorldArc, ulong, bool>? CanTarget { get; init; }

    /// <summary>Whether an ARC may sense and target another live, non-wreck ARC; without, ARCs never target other ARCs.</summary>
    public Func<WorldArc, WorldArc, bool>? CanTargetArc { get; init; }

    /// <summary>The bushes and tree canopies that conceal players from ARCs; without, none does.</summary>
    public VisibilityBlockerIndex? SightBlockers { get; init; }

    /// <summary>Active smoke volumes that block ARC sight lines; without, none does.</summary>
    public Func<IReadOnlyList<SightVolume>>? SmokeVolumes { get; init; }

    /// <summary>The clouds of smoke ARCs cannot see through, read at each look; without, there is none.</summary>
    public Func<IReadOnlyList<SmokeBall>>? Smoke { get; init; }

    /// <summary>What ARCs take for targets besides players, read at each look; without, there is nothing.</summary>
    public Func<IReadOnlyList<ArcLure>>? Lures { get; init; }

    /// <summary>Share of their normal sight range ARCs keep at a raid clock reading; without, 1.</summary>
    public Func<double, double>? SightScale { get; init; }

    /// <summary>Share of their normal hearing range ARCs keep at a raid clock reading; without, 1.</summary>
    public Func<double, double>? HearingScale { get; init; }

    // What blocks and conceals the ARCs' sight lines, built on first use.
    private SightLines Lines => field ??= new SightLines(Collision, SightBlockers, Smoke, SmokeVolumes);

    /// <summary>
    /// An ARC's AI state now: the alertness and target the operator holds it at, else what it perceives; its sight cone
    /// from its awareness profile.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The state.</returns>
    public ArcAiState AiState(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArcMotion motion = _motions[arc.Index];
        ArcAwarenessProfile? profile = motion.Awareness;
        (int alertness, int awareness, ulong target) = motion.Forced is { } forced
            ? (forced.Alertness, forced.Alertness switch
            {
                ArcAiState.Idle => 0,
                ArcAiState.Alert => AlertAwareness,
                _ => ArcAiState.FullAwareness,
            }, forced.Target)
            : motion.Dormant && !IsWreck(arc) ? (ArcAiState.Dormant, 0, 0UL)
            : motion.Senses is { } senses ? (senses.Alertness, senses.Awareness, senses.Target) : (ArcAiState.Idle, 0, 0UL);
        return new ArcAiState(alertness, profile?.DrawnSightRange(alertness) ?? 0, profile?.SightHalfAngle(alertness) ?? 0, awareness, target);
    }

    /// <summary>
    /// What an ARC knows of its target now (see <see cref="ArcPerception"/>). While the operator holds it, the held
    /// alertness and target; a held target it has neither seen nor heard is last known where the player was when held.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The perception; <see cref="ArcPerception.None"/> for an ARC that perceives no one.</returns>
    public ArcPerception Perception(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArcMotion motion = _motions[arc.Index];
        if (motion.Forced is not { } forced)
        {
            return motion.Senses?.Perception ?? ArcPerception.None;
        }

        ArcPerception known = motion.Senses?.PerceptionOf(forced.Target) ?? ArcPerception.None;
        return known with
        {
            Alertness = forced.Alertness,
            Target = forced.Target,
            LastKnownLocation = known.LastKnownLocation ?? motion.ForcedAt,
        };
    }

    // What an ability of an ARC knows of the ARC and its target now; whether something else the ARC does holds the ability is
    // for whoever moves it on to say.
    private ArcSituation SituationOf(WorldArc arc)
    {
        ArcPerception perception = Perception(arc);
        bool fights = perception.Alertness == ArcAiState.Combat;
        Vector3D? target = fights ? perception.TargetLocation ?? perception.LastKnownLocation : null;
        return new ArcSituation(IsWreck(arc), _motions[arc.Index].Health?.Health ?? [], fights, Pose(arc).Location)
        {
            Lifted = LiftOf(arc) is not null,
            Silenced = _motions[arc.Index].Shield is { Silences: true, View.Up: true },
            Target = target is null ? 0 : perception.Target,
            TargetLocation = target,
            TargetIsPoint = perception.IsPoint,
            TargetVisible = perception.TargetVisible,
            TargetVelocity = perception.LastSeenVelocity ?? default,
            SensedAt = perception.LastKnownTime,
        };
    }

    /// <summary>An ARC's combat record: whether it has fought since it spawned, and whether it still is.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns><see cref="ArcCombatRecord.NeverFought"/>, <see cref="ArcCombatRecord.Fighting"/> or <see cref="ArcCombatRecord.LeftCombat"/>.</returns>
    public int CombatRecord(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _motions[arc.Index].CombatRecord;
    }

    /// <summary>
    /// Holds an ARC at an alertness, toward a target, until the operator changes or releases it; its combat record follows
    /// at once, and a change of what it shows is logged as forced. It keeps perceiving underneath, and shows what it
    /// perceives once released.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="forced">The alertness and target; null releases the ARC to its own alertness.</param>
    /// <returns>False for a despawned ARC or a wreck.</returns>
    public bool ForceAlertness(WorldArc arc, ArcForcedAlertness? forced)
    {
        ArgumentNullException.ThrowIfNull(arc);
        if (forced is { Alertness: < ArcAiState.Idle or > ArcAiState.Combat })
        {
            throw new ArgumentOutOfRangeException(nameof(forced), forced, "Not an idle, alert or combat alertness");
        }

        if (_arcs[arc.Index].Destroyed || IsWreck(arc))
        {
            return false;
        }

        ForgetStates();
        ArcMotion motion = _motions[arc.Index];
        ArcAiState before = AiState(arc);
        motion.Forced = forced;
        motion.ForcedAt = forced is { Target: not 0 } held && Players?.Invoke().FirstOrDefault(player => player.Target == held.Target) is { Target: not 0 } found
            ? found.Location
            : null;
        ArcAiState after = AiState(arc);
        if (after.Alertness != before.Alertness || after.Target != before.Target)
        {
            AlertnessEvents.Add(new ArcAlertnessLogEntry(arc.Index, arc.Class, new ArcAlertnessChange(before.Alertness, after.Alertness, before.Target, after.Target,
                new ArcSensing(ArcSense.Forced, after.Target, null, null, null), after.Awareness, _now ?? _worldStart)));
        }

        RecordCombat(arc, motion);
        return true;
    }

    /// <summary>The player an ARC targets now.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The player's <see cref="ArcAiState.TargetComponentName"/> component, or 0 for none.</returns>
    public ulong Target(WorldArc arc) => AiState(arc).Target;

    /// <summary>
    /// A player's bullet hit an ARC: it identifies the shooter at once, goes into combat on them and looks where they
    /// shot from. Its combat record follows at once. Every other ARC within its distress range of the hit ARC answers
    /// the distress (<see cref="ArcAwareness.Distress"/>) from the shooter's location, or the hit ARC's when that is unknown.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="shooter">The shooter's <see cref="ArcAiState.TargetComponentName"/> component; 0 for an unknown shooter, which changes nothing.</param>
    /// <param name="from">Where the shooter was, in world centimetres; null when unknown.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Provoke(WorldArc arc, ulong shooter, Vector3D? from, double now)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArcMotion motion = _motions[arc.Index];
        if (_arcs[arc.Index].Destroyed || IsWreck(arc) || motion.Senses is not { } senses)
        {
            return;
        }

        ForgetStates();
        ArcPose pose = Pose(arc);
        senses.Provoke(shooter, from, pose, now);
        RecordCombat(arc, motion);
        if (shooter == 0)
        {
            return;
        }

        for (int index = 0; index < _arcs.Count; index++)
        {
            WorldArc other = _arcs[index];
            if (index != arc.Index && !other.Destroyed && !IsWreck(other) && _motions[index].Senses is { } near
                && ArcRoutes.Distance(Pose(other).Location, pose.Location) <= near.Profile.Distress.Range)
            {
                near.Distress(shooter, from ?? pose.Location, Pose(other), now);
            }
        }
    }

    /// <summary>A loud thing the world does: every ARC within its range of it hears it (<see cref="ArcAwareness.HearWorld"/>).</summary>
    /// <param name="noise">What it is.</param>
    /// <param name="source">Where it is, in world centimetres.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="reach">How far a throwable carries, against a gun of ordinary loudness (<see cref="GunshotLoudness"/>).</param>
    public void HearWorldNoise(ArcWorldNoise noise, Vector3D source, double now, double reach = 0)
    {
        ForgetStates();
        double hearingScale = HearingScale?.Invoke(now) ?? 1;
        for (int index = 0; index < _arcs.Count; index++)
        {
            WorldArc arc = _arcs[index];
            if (!arc.Destroyed && !IsWreck(arc) && _motions[index].Senses is { } senses)
            {
                senses.HearWorld(noise, source, Pose(arc), now, hearingScale, reach);
            }
        }
    }

    /// <summary>
    /// A player fired a shot: every ARC within its gunshot range of the shooter, times how far the gun carries, hears it from
    /// the shooter's location.
    /// </summary>
    /// <param name="shooter">The shooter's <see cref="ArcAiState.TargetComponentName"/> component; 0 for an unknown shooter, whom no ARC hears.</param>
    /// <param name="from">Where the shooter was, in world centimetres.</param>
    /// <param name="reach">How far the gun carries, against one of ordinary loudness (<see cref="GunshotLoudness"/>).</param>
    /// <param name="now">Raid clock, in seconds.</param>
    public void HearShot(ulong shooter, Vector3D from, double reach, double now) => Hear(shooter, from, reach, null, now);

    /// <summary>
    /// A player's bullet flew past: every ARC whose body it passed within its near-miss radius of hears it from the shooter's
    /// location, unless it was close enough to hear the shot itself.
    /// </summary>
    /// <param name="shooter">The shooter's <see cref="ArcAiState.TargetComponentName"/> component; 0 for an unknown shooter, whom no ARC hears.</param>
    /// <param name="from">Where the shooter was, in world centimetres.</param>
    /// <param name="reach">How far the gun carries, against one of ordinary loudness (<see cref="GunshotLoudness"/>).</param>
    /// <param name="traceStart">Where the bullet's flight started, in world centimetres.</param>
    /// <param name="impact">Where the bullet hit, in world centimetres.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    public void HearBullet(ulong shooter, Vector3D from, double reach, Vector3D traceStart, Vector3D impact, double now) =>
        Hear(shooter, from, reach, (traceStart, impact), now);

    // The ARCs that hear a shot, or without hearing it the bullet that passes them.
    private void Hear(ulong shooter, Vector3D from, double reach, (Vector3D Start, Vector3D End)? bullet, double now)
    {
        if (shooter == 0)
        {
            return;
        }

        ForgetStates();
        double hearingScale = HearingScale?.Invoke(now) ?? 1;
        for (int index = 0; index < _arcs.Count; index++)
        {
            WorldArc arc = _arcs[index];
            if (arc.Destroyed || IsWreck(arc) || _motions[index].Senses is not { } senses)
            {
                continue;
            }

            ArcHearingProfile hearing = senses.Profile.Hearing;
            ArcPose pose = Pose(arc);
            bool heard = ArcRoutes.Distance(pose.Location, from) <= hearing.GunshotRange * reach * hearingScale;
            switch (heard)
            {
                case true when bullet is null:
                    senses.Hear(shooter, from, pose, ArcSense.Gunshot, now);
                    break;
                case false when bullet is { } path && PassDistance(path.Start, path.End, pose.Location) <= hearing.NearMissRadius * hearingScale:
                    senses.Hear(shooter, from, pose, ArcSense.NearMiss, now);
                    break;
            }
        }
    }

    // Each ARC whose look is due looks at the players; then those alert to someone pass it to their group.
    private void Sense(double now)
    {
        IReadOnlyList<ArcSensedPlayer>? players = null;
        IReadOnlyList<ArcLure> lures = [];
        double sightScale = 1;
        double hearingScale = 1;
        for (int index = 0; index < _arcs.Count; index++)
        {
            WorldArc arc = _arcs[index];
            if (arc.Destroyed || IsPossessed(arc) || _motions[index] is not { Dormant: false, Senses: { } senses } || !senses.Due(now) || IsWreck(arc))
            {
                continue;
            }

            if (players is null)
            {
                players = PlayersNow();
                lures = Lures?.Invoke() ?? [];
                sightScale = SightScale?.Invoke(now) ?? 1;
                hearingScale = HearingScale?.Invoke(now) ?? 1;
            }

            ArcPose pose = Pose(arc);
            if (_motions[index].Ground?.Sight is { } sight)
            {
                senses.Gaze = sight.Gaze;
                pose = pose with { Location = sight.Eye };
            }

            senses.Lures = lures;
            IReadOnlyList<ArcSensedPlayer> visible = CanTarget is null ? players : [.. players.Where(player => CanTarget(arc, player.Target))];
            if (CanTargetArc is not null)
            {
                List<ArcSensedPlayer>? hostiles = null;
                for (int otherIndex = 0; otherIndex < _arcs.Count; otherIndex++)
                {
                    WorldArc other = _arcs[otherIndex];
                    if (otherIndex == index || other.Destroyed || IsWreck(other) || !CanTargetArc(arc, other))
                    {
                        continue;
                    }

                    ArcPose otherPose = Pose(other);
                    hostiles ??= [.. visible];
                    hostiles.Add(new ArcSensedPlayer(other.Guid, otherPose.Location, default, CharacterStance.Stand, Crouched: false, LocoMode.Running, SpawnedAt: null)
                    {
                        Status = Structs.Game.Characters.PlayerStateStatus.Alive,
                    });
                }

                if (hostiles is not null)
                {
                    visible = hostiles;
                }
            }

            senses.Look(pose, visible, Lines, now, sightScale, hearingScale);
        }

        if (players is null)
        {
            return;
        }

        for (int index = 0; index < _arcs.Count; index++)
        {
            if (_arcs[index] is { Destroyed: false, Spawner: { } group } arc && !IsWreck(arc) && _motions[index].Senses?.Share(now) is { } alert)
            {
                Alert(arc, group, alert, now);
            }
        }
    }

    // The players at this look, each marked when it came down from the air since the last one.
    private ArcSensedPlayer[] PlayersNow()
    {
        IReadOnlyList<ArcSensedPlayer> listed = Players?.Invoke() ?? [];
        ArcSensedPlayer[] players = new ArcSensedPlayer[listed.Count];
        for (int index = 0; index < listed.Count; index++)
        {
            ArcSensedPlayer player = listed[index];
            bool airborne = player.Stance == CharacterStance.InAir;
            bool landed = !airborne && _airborne.Contains(player.Target);
            players[index] = player with { Landed = player.Landed || landed };
        }

        _airborne.Clear();
        _airborne.UnionWith(listed.Where(player => player.Stance == CharacterStance.InAir).Select(player => player.Target));
        return players;
    }

    // Passes an ARC's alert to the other ARCs of its spawner within its share range.
    private void Alert(WorldArc sender, ArcSpawner group, ArcGroupAlert alert, double now)
    {
        Vector3D from = Pose(sender).Location;
        double range = _motions[sender.Index].Senses!.Profile.GroupShare.Range;
        foreach (WorldArc arc in _arcs)
        {
            if (arc.Index != sender.Index && !arc.Destroyed && ReferenceEquals(arc.Spawner, group) && !IsWreck(arc) && _motions[arc.Index].Senses is { } senses
                && ArcRoutes.Distance(Pose(arc).Location, from) <= range)
            {
                senses.Receive(alert, Pose(arc), now);
            }
        }
    }

    // The awareness of a new ARC, whose changes are logged while the operator does not hold it.
    private ArcAwareness SensesOf(WorldArc arc) => new(_builds[arc.Class].Profile.Awareness) { Index = arc.Index, Changed = change => Sensed(arc, change) };

    private void Sensed(WorldArc arc, ArcAlertnessChange change)
    {
        if (_motions[arc.Index].Forced is null)
        {
            AlertnessEvents.Add(new ArcAlertnessLogEntry(arc.Index, arc.Class, change));
        }
    }

    // Distance from a point to a segment.
    private static double PassDistance(Vector3D start, Vector3D end, Vector3D point)
    {
        double ex = end.X - start.X;
        double ey = end.Y - start.Y;
        double ez = end.Z - start.Z;
        double length = (ex * ex) + (ey * ey) + (ez * ez);
        double share = length > 0 ? Math.Clamp((((point.X - start.X) * ex) + ((point.Y - start.Y) * ey) + ((point.Z - start.Z) * ez)) / length, 0, 1) : 0;
        return ArcRoutes.Distance(new Vector3D(start.X + (ex * share), start.Y + (ey * share), start.Z + (ez * share)), point);
    }

    // The combat record follows the alertness: fighting while in combat, left combat once out of it.
    private void RecordCombat(WorldArc arc, ArcMotion motion)
    {
        bool fighting = AiState(arc).Alertness == ArcAiState.Combat;
        motion.CombatRecord = fighting ? ArcCombatRecord.Fighting
            : motion.CombatRecord == ArcCombatRecord.Fighting ? ArcCombatRecord.LeftCombat
            : motion.CombatRecord;
    }
}
