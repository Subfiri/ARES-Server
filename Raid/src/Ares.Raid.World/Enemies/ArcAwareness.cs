using Ares.Common.Game.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Sight;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Enemies;

/// <summary>What ARCs sense of a player's character at one moment.</summary>
/// <param name="Target">The character's <see cref="ArcAiState.TargetComponentName"/> component, which names the player to ARCs.</param>
/// <param name="Location">Where its feet are, in world centimetres.</param>
/// <param name="Velocity">Its velocity, in centimetres per second.</param>
/// <param name="Stance">What it does: standing, sliding, in the air, downed and so on.</param>
/// <param name="Crouched">Whether it crouches.</param>
/// <param name="Locomotion">How fast it moves on the ground.</param>
/// <param name="SpawnedAt">Raid clock at which it spawned; null when unknown.</param>
public readonly record struct ArcSensedPlayer(ulong Target, Vector3D Location, Vector3D Velocity, CharacterStance Stance, bool Crouched, LocoMode Locomotion, double? SpawnedAt)
{
    /// <summary>Whether it came down from the air since the ARCs last sensed it.</summary>
    public bool Landed { get; init; }

    /// <summary>Whether it is in a dodge roll.</summary>
    public bool Rolls { get; init; }

    /// <summary>Its life state: up, downed or dead.</summary>
    public PlayerStateStatus Status { get; init; }

    /// <summary>Whether something hides it from ARCs: it is in the seat of an extraction capsule.</summary>
    public bool Covered { get; init; }

    /// <summary>Whether it stands on something that can move, such as an ARC, as its client says.</summary>
    public bool OnMovingObject { get; init; }

    /// <summary>Network id of the character, which damage names; 0 when unknown.</summary>
    public uint Pawn { get; init; }

    /// <summary>Whether the player has an active sight-suppressing gadget (such as Photoelectric Cloak).</summary>
    public bool Cloaked { get; init; }

    /// <summary>Whether ARCs go on at it while it is downed, as they do in a raid of the players against the ARCs only.</summary>
    public bool HuntedDowned { get; init; }

    /// <summary>
    /// Whether ARCs can perceive it and their shots reach it: only while it is up (it has health left), or downed where ARCs
    /// go on at downed players (<see cref="HuntedDowned"/>), and nothing hides it. ARCs neither see, hear nor shoot any other
    /// character.
    /// </summary>
    public bool Perceivable => (Status == PlayerStateStatus.Alive || (HuntedDowned && Status == PlayerStateStatus.Dbno)) && !Covered;
}

/// <summary>An alert an ARC passes to the other ARCs of its spawner.</summary>
/// <param name="Target">The player it is alert to.</param>
/// <param name="LastKnownLocation">Its last known location of the player (see <see cref="ArcPerception.LastKnownLocation"/>).</param>
/// <param name="Awareness">Its awareness of the player, which the receivers' rises toward.</param>
/// <param name="SensedAt">Raid clock at which it last sensed the player; the alert ages from then.</param>
public readonly record struct ArcGroupAlert(ulong Target, Vector3D LastKnownLocation, double Awareness, double SensedAt);

/// <summary>
/// One ARC's awareness of the players (see <see cref="ArcAwarenessProfile"/>). It keeps, for each player, an awareness
/// from 0 to <see cref="ArcAiState.FullAwareness"/>, where it last saw the player (or, until it sees them, where it last
/// heard or was told of them), when anything of the player last reached it, and whether it sees the player now. It looks
/// at every player each sight interval: a player it sees fills its awareness; a player's steps, slides and landings within
/// earshot bump it (no further than the hearing cap, short of combat), make the player its target when it has none and give
/// it their source to look at; a shot from close enough raises it to at least the shot awareness. A hit identifies the
/// shooter at once, as does a player it sees inside its sight cone within the instant radius; a hit on another ARC nearby
/// (a distress) raises its awareness of the shooter to the distress awareness. A loud thing the world does within its
/// range makes it alert with nobody to target, and gives it the source to fly to, for as long as a player it heard to its
/// alert awareness would. It turns alert at the alert awareness and goes into combat on its
/// target once it identifies it (full awareness). An awareness holds a while after the last thing the ARC sensed of the
/// player, then drains; draining ends the identification, so combat falls back to alert. Once every awareness is gone it
/// is idle, and it drops its target a little later. It picks a target at once when it has none, and then at the
/// target interval: an identified player first (the nearest), else the one it is most aware of, its current target keeping
/// an advantage. A player who goes down is out of the fight, in a raid against the ARCs only once they lie still (see
/// <see cref="ArcDownedTargets"/>): it stops fighting them at once and senses nothing more of them, but what it was aware of
/// them holds and drains like that of a player it lost, only slower (<see cref="ArcDownedProfile"/>). Each change of its
/// alertness or target is reported once, with its cause (<see cref="Changed"/>). It is driven from the thread that advances
/// the ARCs.
/// </summary>
public sealed partial class ArcAwareness
{
    // Looks closer together than their interval by less than this still count as due (clock rounding).
    private const double DueTolerance = 1e-6;

    // Most intervals one look covers, so a stalled server does not turn a long gap into one large step.
    private const int MaxLookIntervals = 4;

    private readonly Dictionary<ulong, Knowledge> _known = [];
    private double _lookedAt = double.NegativeInfinity;
    private double _pickedAt = double.NegativeInfinity;
    private double _sharedAt = double.NegativeInfinity;
    private double? _emptySince;
    private bool _alert;
    private bool _repick;
    private Vector3D? _stimulus;
    private double _stimulatedAt = double.NegativeInfinity;
    private bool _investigate;
    private ArcSensing? _alertCause;

    // When it last heard a loud thing the world does, or until when it is on its way to where something called it.
    private double _worldHeardAt = double.NegativeInfinity;

    // The alertness and target it last reported: idle, without a target, as it starts.
    private int _reportedAlertness;
    private ulong _reportedTarget;

    /// <summary>Creates the awareness of an ARC that knows of no one.</summary>
    /// <param name="profile">How it perceives players.</param>
    public ArcAwareness(ArcAwarenessProfile profile)
    {
        Profile = profile ?? throw new ArgumentNullException(nameof(profile));
    }

    /// <summary>How it perceives players.</summary>
    public ArcAwarenessProfile Profile { get; }

    /// <summary>The point its sight cone points at, in world centimetres, for an ARC that sees through a scanner; null to see along its heading.</summary>
    public Vector3D? Gaze { get; set; }

    /// <summary>Called once for each change of its alertness or target, after the look, noise, hit or alert that made it.</summary>
    public Action<ArcAlertnessChange>? Changed { get; init; }

    /// <summary>Its alertness: combat while it has identified its target, alert while it is aware of anyone after turning alert, else idle.</summary>
    public int Alertness => Known(Target) is { Identified: true } ? ArcAiState.Combat : _alert ? ArcAiState.Alert : ArcAiState.Idle;

    /// <summary>The player it targets, 0 for none.</summary>
    public ulong Target { get; private set; }

    /// <summary>Its awareness of its target, rounded, from 0 to <see cref="ArcAiState.FullAwareness"/>.</summary>
    public int Awareness => (int)Math.Round(AwarenessOf(Target));

    /// <summary>Its awareness of a player.</summary>
    /// <param name="target">The player.</param>
    /// <returns>From 0 to <see cref="ArcAiState.FullAwareness"/>; 0 for a player it knows nothing of.</returns>
    public double AwarenessOf(ulong target) => Known(target)?.Awareness ?? 0;

    /// <summary>Whether its next look is due.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>True once a sight interval has passed since its last look.</returns>
    public bool Due(double now) => now - _lookedAt >= Profile.Sight.Interval - DueTolerance;

    /// <summary>What it knows of its target now.</summary>
    public ArcPerception Perception => PerceptionOf(Target);

    /// <summary>What it knows of a player now, with its own alertness and target.</summary>
    /// <param name="target">The player.</param>
    /// <returns>The perception; only its alertness, target and stimulus for a player it knows nothing of.</returns>
    public ArcPerception PerceptionOf(ulong target)
    {
        Knowledge? known = Known(target);
        return new ArcPerception(Alertness, Target, known is { Visible: true } ? known.Location : null, known?.Visible ?? false, known?.LastKnown,
            known?.LastStimulus ?? double.NegativeInfinity, _stimulus, _stimulus is not null && _investigate)
        {
            LastSeenVelocity = known is { Seen: true } ? known.Velocity : null,
            LastSeenTime = known is { Seen: true } ? known.SeenAt : null,
            IsPoint = known is { Lured: not Lure.None },
        };
    }

    /// <summary>
    /// Looks at and listens to every player: sight and steps, then the drain of what it no longer senses and the fill of
    /// alerts its group shared; then its alertness and target. Players no longer listed, and dead or hidden ones, are
    /// forgotten.
    /// </summary>
    /// <param name="pose">Where it is and where it faces.</param>
    /// <param name="players">The players in the raid.</param>
    /// <param name="lines">What blocks and conceals its sight lines; null when nothing does.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="sightScale">Share of its normal sight range it keeps now (1 for clear weather).</param>
    /// <param name="hearingScale">Share of its normal hearing range it keeps now (1 for calm weather).</param>
    public void Look(ArcPose pose, IReadOnlyList<ArcSensedPlayer> players, SightLines? lines, double now, double sightScale = 1, double hearingScale = 1)
    {
        ArgumentNullException.ThrowIfNull(players);
        double interval = Profile.Sight.Interval;
        double elapsed = double.IsFinite(_lookedAt) ? Math.Min(now - _lookedAt, MaxLookIntervals * interval) : interval;
        if (!(elapsed > 0))
        {
            return;
        }

        _lookedAt = now;
        foreach (Knowledge known in _known.Values)
        {
            known.Visible = false;
            known.Present = false;
        }

        // A dead or hidden player is forgotten below like one no longer listed, and of one out of the fight it senses nothing.
        foreach (ArcSensedPlayer player in players)
        {
            if (player is { Covered: false, Status: PlayerStateStatus.Alive or PlayerStateStatus.Dbno } && InFight(player, elapsed))
            {
                Sense(pose, player, lines, now, elapsed, sightScale, hearingScale);
            }
        }

        foreach (ArcLure lure in Lures)
        {
            Find(lure, pose, lines, now, sightScale);
        }

        ArcAlertnessProfile alertness = Profile.Alertness;
        foreach (Knowledge known in _known.Values.ToArray())
        {
            if (!known.Present)
            {
                _known.Remove(known.Target);
                continue;
            }

            if (now <= known.SharedUntil && known.Awareness < known.SharedCeiling)
            {
                known.Awareness = Math.Min(known.SharedCeiling, known.Awareness + (Profile.GroupShare.FillPerSecond * elapsed));
                known.Cause = known.SharedCause ?? known.Cause;
            }

            (double hold, double decay) = known.OutOfFight ? (alertness.Downed.HoldSeconds, alertness.Downed.DecayPerSecond) : (alertness.HoldSeconds, alertness.DecayPerSecond);
            if (!known.Visible && now - known.LastStimulus > hold)
            {
                known.Identified = false;
                known.Awareness = Math.Max(0, known.Awareness - (decay * elapsed));
                // Drained, it has lost the player: what it hears next places the player again.
                known.Seen &= known.Awareness > 0;
            }

            Rise(known);
        }

        Settle(now);
        Report(now);
    }

    /// <summary>
    /// A noise from a player: a shot, or a bullet passing close. It gives it the source to look at; from within the gunshot
    /// target range it also bumps its awareness of the player (up to the hearing cap) and makes the player its target when
    /// it has none.
    /// </summary>
    /// <param name="target">The player who made it.</param>
    /// <param name="source">Where the player was, in world centimetres.</param>
    /// <param name="pose">Where the ARC is and where it faces.</param>
    /// <param name="noise">What it heard: <see cref="ArcSense.Gunshot"/> or <see cref="ArcSense.NearMiss"/>.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Hear(ulong target, Vector3D source, ArcPose pose, ArcSense noise, double now)
    {
        if (target == 0)
        {
            return;
        }

        if (DistanceBetween(pose.Location, source) > Profile.Hearing.GunshotTargetRange)
        {
            Stimulate(source, pose.Location, now);
            return;
        }

        Heard(Entry(target), source, pose, noise, now);
        Report(now);
    }

    /// <summary>A hit from a player: it identifies the player at once and targets it, unless the player is out of the fight.</summary>
    /// <param name="target">The shooter; 0 for an unknown shooter, which changes nothing.</param>
    /// <param name="source">Where the shooter was, in world centimetres; null when unknown.</param>
    /// <param name="pose">Where the ARC is and where it faces.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Provoke(ulong target, Vector3D? source, ArcPose pose, double now)
    {
        if (target == 0)
        {
            return;
        }

        Knowledge known = Entry(target);
        (known.LastStimulus, known.HitAt) = (now, now);
        known.Cause = new ArcSensing(ArcSense.Hit, target, null, null, null);
        if (source is { } from)
        {
            Told(known, from, now);
            Stimulate(from, pose.Location, now);
            known.Cause = Noise(ArcSense.Hit, target, from, pose);
        }

        Identify(known);
        _emptySince = null;
        if ((known.Identified || Target == 0) && !(Known(Target) is { Lured: not Lure.None } lure && Rank(lure, now) > Rank(known, now)))
        {
            Target = target;
            _pickedAt = now;
            _repick = false;
        }

        Report(now);
    }

    /// <summary>
    /// A distress: a player's bullet hit another ARC nearby. Its awareness of the shooter rises to at least the distress
    /// awareness, it looks at the source and takes it as the shooter's last known location until it sees them, and the
    /// shooter becomes its target when it has none.
    /// </summary>
    /// <param name="target">The shooter; 0 for an unknown shooter, which changes nothing.</param>
    /// <param name="source">Where the shooter was, or else where the hit ARC was, in world centimetres.</param>
    /// <param name="pose">Where the ARC is and where it faces.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Distress(ulong target, Vector3D source, ArcPose pose, double now)
    {
        if (target == 0)
        {
            return;
        }

        Knowledge known = Entry(target);
        double before = known.Awareness;
        known.Awareness = Math.Max(known.Awareness, Profile.Distress.Awareness);
        Told(known, source, now);
        Stimulate(source, pose.Location, now);
        if (known.Awareness > before || Target == 0)
        {
            known.Cause = Noise(ArcSense.Distress, target, source, pose);
        }

        Noticed(known);
        Rise(known);
        Report(now);
    }

    /// <summary>
    /// A loud thing the world does: within its range (<see cref="ArcHearingProfile.WorldNoises"/>) it turns alert with
    /// nobody to target and takes the source to fly to and search around, until a player it heard to its alert awareness
    /// would have drained away since the last time it heard it.
    /// </summary>
    /// <param name="noise">What it is.</param>
    /// <param name="source">Where it is, in world centimetres.</param>
    /// <param name="pose">Where the ARC is and where it faces.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="hearingScale">Share of its normal hearing range it keeps now (1 for calm weather).</param>
    /// <param name="reach">How far a throwable carries, against a gun of ordinary loudness (<see cref="GunshotLoudness"/>).</param>
    public void HearWorld(ArcWorldNoise noise, Vector3D source, ArcPose pose, double now, double hearingScale = 1, double reach = 0)
    {
        double distance = DistanceBetween(pose.Location, source);
        double range = noise switch
        {
            ArcWorldNoise.Noisemaker => Profile.Hearing.GunshotRange * GunshotLoudness.Noisemaker,
            ArcWorldNoise.Throwable => Profile.Hearing.GunshotRange * reach,
            _ => Profile.Hearing.WorldNoises.Of(noise),
        };
        if (!(distance <= range * hearingScale))
        {
            return;
        }

        GoTo(source, new ArcSensing(ArcSense.WorldNoise, 0, distance, OffHeading(pose, source), null) { World = noise }, now, now);
    }

    /// <summary>
    /// Something calls it to a place, however far: it turns alert with nobody to target and takes the place to go to and search
    /// around, as for a loud thing the world does.
    /// </summary>
    /// <param name="place">The place, in world centimetres.</param>
    /// <param name="seconds">How long it stays on its way before that starts to wear off.</param>
    /// <param name="pose">Where the ARC is and where it faces.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Follow(Vector3D place, double seconds, ArcPose pose, double now) =>
        GoTo(place, new ArcSensing(ArcSense.Called, 0, DistanceBetween(pose.Location, place), OffHeading(pose, place), null), now + seconds, now);

    // Turns it alert with nobody to target and a place to go to. That wears off from a time on.
    private void GoTo(Vector3D place, ArcSensing cause, double lastsUntil, double now)
    {
        _worldHeardAt = Math.Max(_worldHeardAt, lastsUntil);
        _emptySince = null;
        (_stimulus, _stimulatedAt, _investigate) = (place, now, true);
        Alarm(cause);
        Report(now);
    }

    /// <summary>
    /// The alert it passes to its group: at most once per share interval, while what it knows of its target is fresh, it is
    /// alert to it and the target is in the fight.
    /// </summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>The alert, or null when it has none to pass now.</returns>
    public ArcGroupAlert? Share(double now)
    {
        ArcGroupShareProfile share = Profile.GroupShare;
        if (!(share.Range > 0) || now - _sharedAt < share.Interval - DueTolerance || Known(Target) is not { Lured: Lure.None, OutOfFight: false, LastKnown: { } location } known
            || !(known.Identified || known.Awareness >= Profile.Alertness.AlertAwareness) || now - known.LastStimulus > share.MaxAge)
        {
            return null;
        }

        _sharedAt = now;
        return new ArcGroupAlert(Target, location, known.Awareness, known.LastStimulus);
    }

    /// <summary>
    /// An alert from another ARC of its group: it turns alert, and its awareness rises toward the sender's while the alert
    /// is fresh. Unless it knows something as recent of the player, it also takes the player's shared location as their
    /// last known one (unless it has seen them since it last lost them).
    /// </summary>
    /// <param name="alert">The alert.</param>
    /// <param name="pose">Where the ARC is and where it faces.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Receive(ArcGroupAlert alert, ArcPose pose, double now)
    {
        if (alert.Target == 0 || now - alert.SensedAt > Profile.GroupShare.MaxAge)
        {
            return;
        }

        Knowledge known = Entry(alert.Target);
        known.SharedUntil = Math.Max(known.SharedUntil, alert.SensedAt + Profile.GroupShare.MaxAge);
        known.SharedCeiling = alert.Awareness;
        known.SharedCause = Noise(ArcSense.Group, alert.Target, alert.LastKnownLocation, pose);
        if (known.LastStimulus < alert.SensedAt)
        {
            if (!known.Seen)
            {
                known.LastKnown = alert.LastKnownLocation;
            }

            known.LastStimulus = alert.SensedAt;
            known.Cause = known.SharedCause;
        }

        Alarm(known.SharedCause);
        Noticed(known);
        Report(now);
    }

    private Knowledge? Known(ulong target) => target == 0 ? null : _known.GetValueOrDefault(target);

    private Knowledge Entry(ulong target)
    {
        if (_known.TryGetValue(target, out Knowledge? known))
        {
            return known;
        }

        known = new Knowledge(target);
        _known[target] = known;
        return known;
    }

    // Whether a player takes part in the fight: one who is up does, and a downed one only where ARCs go on at downed players
    // and while they move. One who drops out is no longer identified, but the ARC keeps what it was aware of them.
    private bool InFight(ArcSensedPlayer player, double elapsed)
    {
        bool downed = player.Status == PlayerStateStatus.Dbno;
        Knowledge? known = downed && !player.HuntedDowned ? Known(player.Target) : Entry(player.Target);
        if (known is null)
        {
            return false;
        }

        known.Present = true;
        known.DownedSpeed = downed ? DownedSpeed(known.DownedSpeed, player.Velocity, elapsed) : null;
        bool fights = !downed || (player.HuntedDowned && known.DownedSpeed >= (known.Identified ? ArcDownedTargets.IdentifiedSpeed : ArcDownedTargets.UnidentifiedSpeed));
        if (fights != known.OutOfFight)
        {
            return fights;
        }

        known.OutOfFight = !fights;
        known.Identified = false;
        _repick = true;
        // Back in the fight, a player is no better known than one it heard: it has to see them to identify them.
        known.Awareness = fights ? Math.Min(known.Awareness, Profile.Hearing.MaxAwareness) : known.Awareness;
        return fights;
    }

    // The average speed of a downed player after another look at them. How fast they fell does not count.
    private double DownedSpeed(double? average, Vector3D velocity, double elapsed)
    {
        double speed = Math.Min(DistanceBetween(default, velocity), DownedMovementParameters.CrawlSpeed);
        return average is { } before ? double.Lerp(speed, before, Math.Exp(-elapsed / Profile.Alertness.Downed.SpeedSeconds)) : speed;
    }

    // Steps, then sight, of one player.
    private void Sense(ArcPose pose, ArcSensedPlayer player, SightLines? lines, double now, double elapsed, double sightScale, double hearingScale)
    {
        Knowledge known = Entry(player.Target);
        ArcSightProfile sight = Profile.Sight;
        bool low = player.Crouched || player.Stance is CharacterStance.Slide or CharacterStance.Dbno;
        Vector3D eye = pose.Location;
        Vector3D point = player.Location with { Z = player.Location.Z + (low ? sight.CrouchedHeight : sight.StandingHeight) };
        double distance = DistanceBetween(eye, point);
        double off = Gaze is { } gaze ? OffGaze(pose.Location, gaze, point) : OffHeading(pose, point);
        known.Distance = distance;
        known.Angle = off;
        Listen(pose, player, known, now, hearingScale);
        if (player.Cloaked)
        {
            return;
        }

        double scaledDistance = sightScale > 0 ? distance / sightScale : double.PositiveInfinity;
        int alertness = Alertness;
        double band = sight.Gain(scaledDistance);
        bool tracked = !(band > 0) && scaledDistance <= sight.TrackRange && player.Target == Target && alertness > ArcAiState.Idle;
        double halfAngle = Profile.SightHalfAngle(alertness);
        double angle = off <= sight.FrontHalfAngle ? 1 : off <= halfAngle ? sight.PeripheralFactor : 0;
        if (!(band > 0 || tracked) || !(angle > 0))
        {
            return;
        }

        double speed = DistanceBetween(default, player.Velocity);
        double visibility = sight.Visibility.Of(speed, low, player.Status == PlayerStateStatus.Dbno, player.SpawnedAt is { } spawned ? now - spawned : null);
        double clearness = visibility > 0 ? lines?.Clearness(eye, point, sight.ConcealmentLength) ?? 1 : 0;
        if (!(clearness > 0))
        {
            return;
        }

        bool instant = scaledDistance <= sight.InstantRadius && off <= halfAngle;
        double before = known.Awareness;
        known.Awareness = Math.Min(ArcAiState.FullAwareness, known.Awareness + (band * angle * visibility * clearness * elapsed));
        Saw(known, player.Location, player.Velocity, now);
        if (known.Awareness > before || instant)
        {
            known.Cause = new ArcSensing(instant ? ArcSense.Instant : ArcSense.Sight, player.Target, distance, off, clearness);
        }

        if (instant)
        {
            Identify(known);
        }
    }

    // The steps, slide or landing of one player within earshot.
    private void Listen(ArcPose pose, ArcSensedPlayer player, Knowledge known, double now, double hearingScale)
    {
        ArcHearingProfile hearing = Profile.Hearing;
        double heard = DistanceBetween(pose.Location, player.Location);
        (ArcSense noise, double range) = Steps(hearing, player);
        if (range > 0 && heard <= range * hearingScale && now - known.SteppedAt >= hearing.StepInterval - DueTolerance)
        {
            known.SteppedAt = now;
            Heard(known, player.Location, pose, noise, now);
        }

        if (player.Landed && heard <= hearing.LandingRange * hearingScale)
        {
            Heard(known, player.Location, pose, ArcSense.Landing, now);
        }
    }

    // What a player's movement sounds like and how far it carries: a slide, else its steps while it moves on the ground.
    private (ArcSense Noise, double Range) Steps(ArcHearingProfile hearing, ArcSensedPlayer player)
    {
        if (player.Stance == CharacterStance.Slide)
        {
            return (ArcSense.Slide, hearing.SlideRange);
        }

        double speed = Math.Sqrt((player.Velocity.X * player.Velocity.X) + (player.Velocity.Y * player.Velocity.Y));
        if (player.Stance is not (CharacterStance.Stand or CharacterStance.Crouch) || !(speed > Profile.Sight.Visibility.StillSpeed))
        {
            return (ArcSense.StepWalk, 0);
        }

        return player.Crouched ? (ArcSense.StepCrouchWalk, hearing.CrouchWalkRange) : player.Locomotion switch
        {
            LocoMode.Sprinting => (ArcSense.StepSprint, hearing.SprintRange),
            LocoMode.Running => (ArcSense.StepRun, hearing.RunRange),
            LocoMode.Walking => (ArcSense.StepWalk, hearing.WalkRange),
            _ => (ArcSense.StepWalk, 0),
        };
    }

    private void Heard(Knowledge known, Vector3D source, ArcPose pose, ArcSense noise, double now)
    {
        ArcHearingProfile hearing = Profile.Hearing;
        double before = known.Awareness;
        double least = noise is ArcSense.Gunshot or ArcSense.NearMiss ? Math.Min(hearing.ShotAwareness, hearing.MaxAwareness) : 0;
        known.Awareness = Math.Max(Math.Max(known.Awareness, least), Math.Min(known.Awareness + hearing.Bump, hearing.MaxAwareness));
        Told(known, source, now);
        Stimulate(source, pose.Location, now);
        if (known.Awareness > before || Target == 0)
        {
            known.Cause = Noise(noise, known.Target, source, pose);
        }

        Noticed(known);
        Rise(known);
    }

    // Something of a player reached it: it is no longer empty, and the player becomes its target when it has none.
    private void Noticed(Knowledge known)
    {
        _emptySince = null;
        if (Target == 0)
        {
            Target = known.Target;
        }
    }

    private void Stimulate(Vector3D source, Vector3D at, double now)
    {
        double range = Profile.Hearing.InvestigateRange;
        _stimulus = source;
        _stimulatedAt = now;
        _investigate = range > 0 && DistanceBetween(at, source) <= range;
    }

    // It saw the player's feet there, moving so.
    private static void Saw(Knowledge known, Vector3D location, Vector3D velocity, double now)
    {
        known.Visible = true;
        known.Seen = true;
        known.Location = location;
        known.Velocity = velocity;
        known.LastKnown = location;
        known.SeenAt = now;
        known.LastStimulus = now;
    }

    // It heard (or was hit from) a source: the player's last known location until it sees them.
    private static void Told(Knowledge known, Vector3D source, double now)
    {
        if (!known.Seen)
        {
            known.LastKnown = source;
        }

        known.LastStimulus = now;
    }

    // A noise, hit or alert from a source, with where the source lies from the ARC.
    private static ArcSensing Noise(ArcSense sense, ulong target, Vector3D source, ArcPose pose) =>
        new(sense, target, DistanceBetween(pose.Location, source), OffHeading(pose, source), null);

    // Full awareness identifies a player in the fight, and the alert awareness makes the ARC alert.
    private void Rise(Knowledge known)
    {
        if (known is { OutOfFight: false, Awareness: >= ArcAiState.FullAwareness })
        {
            Identify(known);
        }
        else if (known.Awareness >= Profile.Alertness.AlertAwareness)
        {
            Alarm(known.Cause);
        }
    }

    private void Identify(Knowledge known)
    {
        known.Identified = !known.OutOfFight;
        known.Awareness = ArcAiState.FullAwareness;
        Alarm(known.Cause);
        _repick |= known.Target != Target;
    }

    // It turns alert, keeping what turned it so.
    private void Alarm(ArcSensing? cause)
    {
        if (_alert)
        {
            return;
        }

        _alert = true;
        _alertCause = cause;
    }

    // Idle once every awareness is gone and no loud thing the world did holds it alert, dropping the target after a while
    // (and the stimulus once it is old too); then the pick of a target.
    private void Settle(double now)
    {
        ArcAlertnessProfile alertness = Profile.Alertness;
        bool aware = _known.Values.Any(known => known.Awareness > 0 || known.Identified)
            || now - _worldHeardAt <= alertness.HoldSeconds + (alertness.AlertAwareness / alertness.DecayPerSecond);
        if (aware)
        {
            _emptySince = null;
        }
        else
        {
            _alert = false;
            _emptySince ??= now;
            if (now - _emptySince >= alertness.TargetClearSeconds)
            {
                Target = 0;
                if (now - _stimulatedAt >= alertness.HoldSeconds)
                {
                    _stimulus = null;
                    _investigate = false;
                }
            }
        }

        if (Target != 0 && Known(Target) is null)
        {
            Target = 0;
        }

        Pick(now);
    }

    // Reports a change of its alertness or target since the last report: a rise by what raised it (the target's latest
    // sensing for combat, what turned it alert for alert), a drop by decay, a new target by its latest sensing.
    private void Report(double now)
    {
        int alertness = Alertness;
        if (alertness == _reportedAlertness && Target == _reportedTarget)
        {
            return;
        }

        Knowledge? target = Known(Target);
        ArcSensing cause = alertness > _reportedAlertness ? (alertness == ArcAiState.Combat ? target?.Cause : _alertCause) ?? Decayed(Target)
            : alertness < _reportedAlertness || target is null ? Decayed(_reportedTarget)
            : target.Cause ?? Decayed(Target);
        Changed?.Invoke(new ArcAlertnessChange(_reportedAlertness, alertness, _reportedTarget, Target, cause, (int)Math.Round(AwarenessOf(cause.Player)), now));
        (_reportedAlertness, _reportedTarget) = (alertness, Target);
    }

    // A drop: where the player was at the latest look, when it knows of them.
    private ArcSensing Decayed(ulong player) => Known(player) is { } known && double.IsFinite(known.Distance)
        ? new ArcSensing(ArcSense.Decay, player, known.Distance, known.Angle, null)
        : new ArcSensing(ArcSense.Decay, player, null, null, null);

    private void Pick(double now)
    {
        if (!_repick && Target != 0 && now - _pickedAt < Profile.Alertness.TargetInterval - DueTolerance)
        {
            return;
        }

        Knowledge? current = Known(Target);
        Knowledge? best = current is not null && Candidate(current) ? current : null;
        _lured = Lures.Count > 0 && _known.Values.Any(static known => known.Lured == Lure.Elsewhere);
        Dictionary<ulong, Knowledge>.ValueCollection.Enumerator known = _known.Values.GetEnumerator();
        while (known.MoveNext())
        {
            best = Preferred(known.Current, best, current, now);
        }

        if (best is not null)
        {
            Target = best.Target;
        }

        _pickedAt = now;
        _repick = false;
    }

    // The better of a player and the best so far: the player only if it is a candidate other than the current target and beats it.
    private Knowledge? Preferred(Knowledge known, Knowledge? best, Knowledge? current, double now) =>
        known != current && Candidate(known) && (best is null || Better(known, best, best == current, now)) ? known : best;

    private static bool Candidate(Knowledge known) => known.Awareness > 0 || known.Identified;

    // With a lure about everybody goes by their rank, and one that sticks to the ARC always does. Then identified first, those who are up before the downed ones, the nearest of them; else the most aware, then the nearest.
    // The current target's awareness counts the stickiness times more and its distance that many times less, and the
    // awareness of a downed player counts little.
    private bool Better(Knowledge challenger, Knowledge holder, bool current, double now)
    {
        if ((_lured || challenger.Lured != Lure.None || holder.Lured != Lure.None) && Rank(challenger, now) != Rank(holder, now))
        {
            return Rank(challenger, now) > Rank(holder, now);
        }

        double sticky = current ? Profile.Alertness.TargetStickiness : 1;
        if (challenger.Identified != holder.Identified)
        {
            return challenger.Identified;
        }

        if (challenger.Identified && challenger.Downed != holder.Downed)
        {
            return holder.Downed;
        }

        double held = Weight(holder) * sticky;
        bool nearer = challenger.Distance < holder.Distance / sticky;
        return challenger.Identified ? nearer : Weight(challenger).CompareTo(held) switch
        {
            > 0 => true,
            < 0 => false,
            _ => nearer,
        };
    }

    private static double Weight(Knowledge known) => known.Downed ? known.Awareness * ArcDownedTargets.AwarenessFactor : known.Awareness;

    // Degrees, measured level, between the ARC's heading and the way to a point; 0 for a point straight above or below.
    private static double OffHeading(ArcPose pose, Vector3D point)
    {
        double dx = point.X - pose.Location.X;
        double dy = point.Y - pose.Location.Y;
        if ((dx * dx) + (dy * dy) < 1)
        {
            return 0;
        }

        return Math.Abs(Math.IEEERemainder(Math.Atan2(dy, dx) - pose.Yaw, 2 * Math.PI)) * 180 / Math.PI;
    }

    // Degrees between the way it looks and the way to a point.
    private static double OffGaze(Vector3D eye, Vector3D gaze, Vector3D point)
    {
        double lengths = DistanceBetween(eye, gaze) * DistanceBetween(eye, point);
        double dot = ((gaze.X - eye.X) * (point.X - eye.X)) + ((gaze.Y - eye.Y) * (point.Y - eye.Y)) + ((gaze.Z - eye.Z) * (point.Z - eye.Z));
        return lengths < 1 ? 0 : Math.Acos(Math.Clamp(dot / lengths, -1, 1)) * 180 / Math.PI;
    }

    private static double DistanceBetween(Vector3D from, Vector3D to)
    {
        double dx = to.X - from.X;
        double dy = to.Y - from.Y;
        double dz = to.Z - from.Z;
        return Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
    }

    // What it knows of one player.
    private sealed class Knowledge(ulong target)
    {
        public ulong Target { get; } = target;

        // From 0 to full awareness.
        public double Awareness { get; set; }

        // Whether it has identified the player (full awareness, a hit or the instant radius) and not lost track since.
        public bool Identified { get; set; }

        // Seen with a clear sight line at its latest look.
        public bool Visible { get; set; }

        // Listed among the players at its latest look.
        public bool Present { get; set; }

        // How fast the player has moved on average since they went down; null while they are up.
        public double? DownedSpeed { get; set; }

        public bool Downed => DownedSpeed is not null;

        // Down, and no longer someone it fights.
        public bool OutOfFight { get; set; }

        // Seen since it last lost track of the player (its awareness drained to nothing).
        public bool Seen { get; set; }

        // When it last saw the player.
        public double SeenAt { get; set; } = double.NegativeInfinity;

        // When the player last hit it.
        public double HitAt { get; set; } = double.NegativeInfinity;

        // Whether it is no player but a lure.
        public Lure Lured { get; set; }

        // Where the player's feet were when it last saw them, and how they moved.
        public Vector3D? Location { get; set; }

        public Vector3D Velocity { get; set; }

        // Where it last saw the player, or until it sees them where it last heard or was told of them; and when anything
        // last reached it.
        public Vector3D? LastKnown { get; set; }

        public double LastStimulus { get; set; } = double.NegativeInfinity;

        // Distance (centimetres) and angle off its heading (degrees) at its latest look.
        public double Distance { get; set; } = double.PositiveInfinity;

        public double Angle { get; set; }

        // The latest thing that raised its awareness of the player or made the player its target.
        public ArcSensing? Cause { get; set; }

        // When it last heard the player's steps.
        public double SteppedAt { get; set; } = double.NegativeInfinity;

        // A group alert's fill: until when, and up to what.
        public double SharedUntil { get; set; } = double.NegativeInfinity;

        public double SharedCeiling { get; set; }

        // What the latest group alert about the player was.
        public ArcSensing? SharedCause { get; set; }
    }
}
