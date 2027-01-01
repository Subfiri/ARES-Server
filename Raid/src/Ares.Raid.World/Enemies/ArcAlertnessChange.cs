using Ares.Common.Game.Enemies;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies;

/// <summary>What reached an ARC of a player, or what else changed its alertness or target.</summary>
public enum ArcSense
{
    /// <summary>It saw the player.</summary>
    Sight,

    /// <summary>It saw the player inside its sight cone within its instant radius.</summary>
    Instant,

    /// <summary>It heard the steps of a crouched player who moves.</summary>
    StepCrouchWalk,

    /// <summary>It heard walking steps.</summary>
    StepWalk,

    /// <summary>It heard running steps.</summary>
    StepRun,

    /// <summary>It heard sprinting steps.</summary>
    StepSprint,

    /// <summary>It heard a slide.</summary>
    Slide,

    /// <summary>It heard a landing from the air.</summary>
    Landing,

    /// <summary>It heard a shot.</summary>
    Gunshot,

    /// <summary>A bullet passed close to it.</summary>
    NearMiss,

    /// <summary>Another ARC of its spawner told it of the player.</summary>
    Group,

    /// <summary>The player's bullet hit another ARC nearby.</summary>
    Distress,

    /// <summary>A loud thing the world does (<see cref="ArcSensing.World"/>), with no player behind it.</summary>
    WorldNoise,

    /// <summary>Something called it to its place, with no player behind it.</summary>
    Called,

    /// <summary>The player's bullet hit it.</summary>
    Hit,

    /// <summary>A lure is near enough to be its target.</summary>
    Lure,

    /// <summary>The operator held or released it.</summary>
    Forced,

    /// <summary>Its awareness drained or the player left.</summary>
    Decay,
}

/// <summary>One thing an ARC sensed of a player, as the raid log names it.</summary>
/// <param name="Sense">What it was.</param>
/// <param name="Player">The player's <see cref="ArcAiState.TargetComponentName"/> component; 0 for none.</param>
/// <param name="Distance">Distance from the ARC to the player (or the noise's source), in centimetres; null when unknown.</param>
/// <param name="Angle">Angle between the ARC's heading and the way to the player (or the source), measured level, in degrees; null when unknown.</param>
/// <param name="Clearness">Share of the player the sight line showed (1 in the open, less through bushes); null for anything but sight.</param>
public readonly record struct ArcSensing(ArcSense Sense, ulong Player, double? Distance, double? Angle, double? Clearness)
{
    /// <summary>The loud thing the world did, for <see cref="ArcSense.WorldNoise"/>.</summary>
    public ArcWorldNoise World { get; init; }

    /// <summary>
    /// The log name of what it was: <c>sight</c>, <c>step-walk</c>, <c>near-miss</c>, <c>distress</c>, <c>world-elevator-call</c>
    /// and so on.
    /// </summary>
    public string Name => Sense switch
    {
        ArcSense.Sight => "sight",
        ArcSense.Instant => "instant",
        ArcSense.StepCrouchWalk => "step-crouch",
        ArcSense.StepWalk => "step-walk",
        ArcSense.StepRun => "step-run",
        ArcSense.StepSprint => "step-sprint",
        ArcSense.Slide => "slide",
        ArcSense.Landing => "landing",
        ArcSense.Gunshot => "gunshot",
        ArcSense.NearMiss => "near-miss",
        ArcSense.Group => "group",
        ArcSense.Distress => "distress",
        ArcSense.WorldNoise => World switch
        {
            ArcWorldNoise.ElevatorCall => "world-elevator-call",
            ArcWorldNoise.ElevatorDeparture => "world-elevator-departure",
            ArcWorldNoise.Noisemaker => "world-noisemaker",
            ArcWorldNoise.Throwable => "world-throwable",
            _ => "world-door-breach",
        },
        ArcSense.Called => "called",
        ArcSense.Hit => "hit",
        ArcSense.Lure => "lure",
        ArcSense.Forced => "forced",
        _ => "decay",
    };
}

/// <summary>A change of an ARC's alertness or target, and what caused it.</summary>
/// <param name="From">Its alertness before.</param>
/// <param name="To">Its alertness after.</param>
/// <param name="FromTarget">Its target before, 0 for none.</param>
/// <param name="ToTarget">Its target after, 0 for none.</param>
/// <param name="Cause">What caused it: what raised it, or what made it drop.</param>
/// <param name="Awareness">Its awareness of the cause's player after the change, rounded, from 0 to <see cref="ArcAiState.FullAwareness"/>.</param>
/// <param name="Clock">Raid clock, in seconds.</param>
public readonly record struct ArcAlertnessChange(int From, int To, ulong FromTarget, ulong ToTarget, ArcSensing Cause, int Awareness, double Clock)
{
    /// <summary>The log name of an alertness: <c>idle</c>, <c>alert</c>, <c>combat</c> or <c>dormant</c>.</summary>
    /// <param name="alertness">The alertness.</param>
    /// <returns>The name.</returns>
    public static string Name(int alertness) => alertness switch
    {
        ArcAiState.Dormant => "dormant",
        ArcAiState.Idle => "idle",
        ArcAiState.Alert => "alert",
        _ => "combat",
    };
}
