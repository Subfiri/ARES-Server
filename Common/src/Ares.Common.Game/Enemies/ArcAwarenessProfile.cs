using Ares.Structs.Game.Enemies;

namespace Ares.Common.Game.Enemies;

/// <summary>
/// How an ARC perceives players, how its awareness of each rises and falls, and how clients draw what it perceives. It
/// keeps an awareness of each player from 0 to <see cref="ArcAiState.FullAwareness"/>: sight fills it, noises bump it,
/// and once nothing new reaches it for a while it drains.
/// </summary>
/// <param name="SightRange">Length of its sight cone as clients draw it, in centimetres.</param>
/// <param name="IdleSightHalfAngle">Half angle of its sight cone while idle, in degrees.</param>
/// <param name="AlertSightHalfAngle">Half angle of its sight cone while alert, in degrees.</param>
/// <param name="CombatSightHalfAngle">Half angle of its sight cone in combat, in degrees.</param>
/// <param name="Sight">How it sees players.</param>
/// <param name="Hearing">How it hears players.</param>
/// <param name="Alertness">How its awareness turns into alertness and a target, and how it fades.</param>
/// <param name="GroupShare">How it tells the other ARCs of its spawner about a player it is alert to.</param>
/// <param name="Distress">How it answers another ARC that a player's bullet hits nearby.</param>
public sealed record ArcAwarenessProfile(int SightRange, int IdleSightHalfAngle, int AlertSightHalfAngle, int CombatSightHalfAngle, ArcSightProfile Sight,
    ArcHearingProfile Hearing, ArcAlertnessProfile Alertness, ArcGroupShareProfile GroupShare, ArcDistressProfile Distress)
{
    /// <summary>Length of its sight cone in combat as clients draw it, in centimetres; null when it stays <see cref="SightRange"/>.</summary>
    public int? CombatSightRange { get; init; }

    /// <summary>
    /// How near a player must be for it to be awake while it is idle, in centimetres; null when it is awake as far away as a
    /// client can see it.
    /// </summary>
    public double? DormantDistance { get; init; }

    /// <summary>Length of its sight cone in an alertness, as clients draw it.</summary>
    /// <param name="alertness">The alertness (see <see cref="SightHalfAngle"/>).</param>
    /// <returns>The length, in centimetres.</returns>
    public int DrawnSightRange(int alertness) => alertness is ArcAiState.Idle or ArcAiState.Alert ? SightRange : CombatSightRange ?? SightRange;

    /// <summary>Half angle of its sight cone in an alertness.</summary>
    /// <param name="alertness">The alertness (<see cref="ArcAiState.Idle"/>, <see cref="ArcAiState.Alert"/> or <see cref="ArcAiState.Combat"/>).</param>
    /// <returns>The half angle, in degrees; alertnesses past combat use the combat one.</returns>
    public int SightHalfAngle(int alertness) => alertness switch
    {
        ArcAiState.Idle => IdleSightHalfAngle,
        ArcAiState.Alert => AlertSightHalfAngle,
        _ => CombatSightHalfAngle,
    };
}

/// <summary>
/// How an ARC sees players. Every <paramref name="Interval"/> it looks at each player: its awareness of a player it sees
/// rises by the gain of the player's distance band, times the share of its angle off the ARC's heading, times how visible
/// the player is, times how little bush hides the player. Nothing it collides with may lie on the sight line. Past the
/// last band it gains nothing, but while it is alert or in combat it keeps seeing its target out to
/// <paramref name="TrackRange"/>.
/// </summary>
/// <param name="Interval">Seconds between its looks.</param>
/// <param name="Gains">Awareness gained per second of seeing a player in full view, by distance band, nearest band first.</param>
/// <param name="FrontHalfAngle">Half angle around its heading, in degrees, measured level, inside which it sees fully.</param>
/// <param name="PeripheralFactor">Share of the gain it has for a player beyond the front angle and inside its sight cone's half angle.</param>
/// <param name="Visibility">How visible a player is by speed, stance and time since spawning.</param>
/// <param name="ConcealmentLength">Length of sight line through bushes and canopies, in centimetres, that hides a player completely; less hides in proportion.</param>
/// <param name="StandingHeight">Height above a standing player's feet it looks at, in centimetres.</param>
/// <param name="CrouchedHeight">Height above the feet of a crouched, sliding or downed player it looks at, in centimetres.</param>
/// <param name="InstantRadius">Distance, in centimetres, within which a player it sees inside its sight cone is identified at once; 0 for never.</param>
/// <param name="TrackRange">
/// Distance, in centimetres, out to which an alert or fighting ARC keeps seeing its target past the last band (where it, its
/// last known location and the hold refresh, without gain); at or below <see cref="MaxRange"/> it adds nothing.
/// </param>
public sealed record ArcSightProfile(double Interval, IReadOnlyList<ArcSightGain> Gains, double FrontHalfAngle, double PeripheralFactor, ArcVisibilityProfile Visibility,
    double ConcealmentLength, double StandingHeight, double CrouchedHeight, double InstantRadius, double TrackRange)
{
    /// <summary>Farthest distance at which it sees a player at all, in centimetres.</summary>
    public double MaxRange => Gains.Count == 0 ? 0 : Gains[^1].Within;

    /// <summary>The awareness it gains per second of a player in full view at a distance.</summary>
    /// <param name="distance">Distance to the player, in centimetres.</param>
    /// <returns>The gain of the nearest band that reaches that far; 0 beyond the last.</returns>
    public double Gain(double distance)
    {
        int band = 0;
        while (band < Gains.Count && distance > Gains[band].Within)
        {
            band++;
        }

        return band < Gains.Count ? Gains[band].PerSecond : 0;
    }
}

/// <summary>One distance band of an ARC's sight.</summary>
/// <param name="Within">The band reaches out to this distance, in centimetres.</param>
/// <param name="PerSecond">Awareness gained per second of seeing a player in full view in the band.</param>
public readonly record struct ArcSightGain(double Within, double PerSecond);

/// <summary>
/// How visible a player is to an ARC: from <paramref name="Still"/> at or below <paramref name="StillSpeed"/> up to
/// <paramref name="Moving"/> at <paramref name="SpeedRange"/> above it, along the square of the share; crouching (or
/// sliding) scales it, a downed player who keeps still is unseen, and a freshly spawned player fades in.
/// </summary>
/// <param name="Still">Visibility of a player at rest.</param>
/// <param name="Moving">Visibility of a player at full speed.</param>
/// <param name="StillSpeed">Speed up to which a player counts as still, in centimetres per second.</param>
/// <param name="SpeedRange">Speed above <paramref name="StillSpeed"/> at which a player is fully visible, in centimetres per second.</param>
/// <param name="CrouchedStill">Factor for a crouched player keeping still.</param>
/// <param name="CrouchedMoving">Factor for a crouched, sliding or crawling player who moves.</param>
/// <param name="SpawnRampSeconds">Seconds after spawning over which a player fades in, by the square of the elapsed share; 0 for none.</param>
public sealed record ArcVisibilityProfile(double Still, double Moving, double StillSpeed, double SpeedRange, double CrouchedStill, double CrouchedMoving, double SpawnRampSeconds)
{
    /// <summary>How visible a player is.</summary>
    /// <param name="speed">The player's speed, in centimetres per second.</param>
    /// <param name="crouched">Whether the player crouches or slides.</param>
    /// <param name="downed">Whether the player is downed.</param>
    /// <param name="sinceSpawn">Seconds since the player spawned; null when unknown, which counts as long ago.</param>
    /// <returns>The visibility, 0 for unseen.</returns>
    public double Of(double speed, bool crouched, bool downed, double? sinceSpawn)
    {
        bool still = !(speed > StillSpeed);
        double share = still ? 0 : Math.Clamp((speed - StillSpeed) / SpeedRange, 0, 1);
        double visibility = Still + ((Moving - Still) * share * share);
        if (downed)
        {
            visibility *= still ? 0 : CrouchedMoving;
        }
        else if (crouched)
        {
            visibility *= still ? CrouchedStill : CrouchedMoving;
        }

        if (SpawnRampSeconds <= 0 || sinceSpawn is not { } elapsed)
        {
            return visibility;
        }

        double ramp = Math.Clamp(elapsed / SpawnRampSeconds, 0, 1);
        return visibility * (ramp * ramp);
    }
}

/// <summary>
/// How an ARC hears players and the world: how far each noise carries, in centimetres, and what a noise it hears does. A
/// heard noise gives it the noise's source to look at; it also bumps its awareness of the player (never past
/// <paramref name="MaxAwareness"/>, so noises alone can make it alert but not identify anyone) and gives it the player as
/// its target when it has none, except for a shot farther than <paramref name="GunshotTargetRange"/>, which only makes it
/// look. A shot or near miss from within that range raises its awareness to at least <paramref name="ShotAwareness"/>. A
/// loud thing the world does within its range (<paramref name="WorldNoises"/>) makes it alert with nobody to target, and it
/// flies over to look.
/// </summary>
/// <param name="CrouchWalkRange">How far the steps of a crouched player who moves carry.</param>
/// <param name="WalkRange">How far walking steps carry.</param>
/// <param name="RunRange">How far running steps carry.</param>
/// <param name="SprintRange">How far sprinting steps carry.</param>
/// <param name="SlideRange">How far a slide carries.</param>
/// <param name="LandingRange">How far a landing from the air carries.</param>
/// <param name="GunshotRange">How far a shot of a gun of ordinary loudness carries, from the shooter (<see cref="GunshotLoudness"/>).</param>
/// <param name="NearMissRadius">A shot whose bullet passes within this distance of the ARC is heard wherever the shooter is, in centimetres.</param>
/// <param name="GunshotTargetRange">Distance from the shooter, in centimetres, out to which a shot (or near miss) it hears tells it of the shooter; farther, it only looks at the source.</param>
/// <param name="StepInterval">Seconds between the step noises of a moving player.</param>
/// <param name="Bump">Awareness one noise adds.</param>
/// <param name="MaxAwareness">Awareness noises raise it to at most.</param>
/// <param name="InvestigateRange">A player's noise within this distance is close enough to fly to; 0 for never.</param>
/// <param name="ShotAwareness">Awareness a shot or near miss from within <paramref name="GunshotTargetRange"/> raises it to at least (never past <paramref name="MaxAwareness"/>).</param>
/// <param name="WorldNoises">How far each loud thing the world does carries.</param>
public sealed record ArcHearingProfile(double CrouchWalkRange, double WalkRange, double RunRange, double SprintRange, double SlideRange, double LandingRange,
    double GunshotRange, double NearMissRadius, double GunshotTargetRange, double StepInterval, double Bump, double MaxAwareness, double InvestigateRange,
    double ShotAwareness, ArcWorldNoiseRanges WorldNoises);

/// <summary>
/// How an ARC's awareness turns into alertness and a target. It turns alert at <paramref name="AlertAwareness"/> (or on an
/// alert of its group) and identifies a player, going into combat, at full awareness. A player's awareness holds for
/// <paramref name="HoldSeconds"/> after the last thing the ARC sensed of the player, then drains; an identified player is
/// no longer identified once it drains. The ARC is idle again once every awareness is gone, and drops its target
/// <paramref name="TargetClearSeconds"/> later.
/// </summary>
/// <param name="AlertAwareness">Awareness of a player at which it turns alert.</param>
/// <param name="HoldSeconds">Seconds an awareness holds after the last sight, noise, hit or shared alert.</param>
/// <param name="DecayPerSecond">Awareness lost per second once it drains.</param>
/// <param name="TargetClearSeconds">Seconds after it turns idle that it drops its target.</param>
/// <param name="TargetInterval">Seconds between its picks of a target.</param>
/// <param name="TargetStickiness">
/// Advantage its current target keeps over the others (1 or more): its awareness counts this many times, its distance this
/// many times less.
/// </param>
public sealed record ArcAlertnessProfile(double AlertAwareness, double HoldSeconds, double DecayPerSecond, double TargetClearSeconds, double TargetInterval, double TargetStickiness)
{
    /// <summary>How it treats a player who goes down.</summary>
    public ArcDownedProfile Downed { get; init; } = new(20, 13, 2);
}

/// <summary>
/// How an ARC treats a player who goes down and is out of the fight: it stops fighting them at once and senses nothing more
/// of them, but stays alert. What it was aware of them holds for <paramref name="HoldSeconds"/> after the last thing it
/// sensed, then drains.
/// </summary>
/// <param name="HoldSeconds">Seconds its awareness of them holds.</param>
/// <param name="DecayPerSecond">Awareness lost per second once it drains.</param>
/// <param name="SpeedSeconds">
/// Seconds over which it averages how fast a downed player moves, which decides whether they are out of the fight in a raid
/// where ARCs go on at downed players (<see cref="ArcDownedTargets"/>).
/// </param>
public sealed record ArcDownedProfile(double HoldSeconds, double DecayPerSecond, double SpeedSeconds);

/// <summary>
/// How an ARC answers a distress: when a player's bullet hits another ARC (of any group) within <paramref name="Range"/>
/// of it, its awareness of the shooter rises to at least <paramref name="Awareness"/>, and it takes the shooter's location
/// (or, unknown, the hit ARC's) as where to look and the shooter's last known location, so it comes over to help.
/// </summary>
/// <param name="Range">Distance from the hit ARC, in centimetres, within which it answers; 0 for never. Nothing needs to be in sight.</param>
/// <param name="Awareness">Awareness of the shooter it rises to at least.</param>
public sealed record ArcDistressProfile(double Range, double Awareness);

/// <summary>
/// How an ARC tells the other ARCs of its spawner about the player it is alert to: every <paramref name="Interval"/> while
/// what it knows is fresh, to those within <paramref name="Range"/>. Each receiver's awareness of the player rises toward
/// the sender's at <paramref name="FillPerSecond"/> while the news is younger than <paramref name="MaxAge"/>, and it takes
/// the player's last known location.
/// </summary>
/// <param name="Interval">Seconds between its alerts.</param>
/// <param name="Range">Distance to the receivers, in centimetres; 0 shares with none.</param>
/// <param name="FillPerSecond">Awareness a receiver gains per second.</param>
/// <param name="MaxAge">Age, in seconds, past which an alert is no longer passed on or acted on.</param>
public sealed record ArcGroupShareProfile(double Interval, double Range, double FillPerSecond, double MaxAge);
