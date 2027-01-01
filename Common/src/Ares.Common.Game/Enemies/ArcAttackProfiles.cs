namespace Ares.Common.Game.Enemies;

/// <summary>When an ARC lets out one of its shockwaves at a target; what the shockwave does comes from the game data (<see cref="Ares.Common.GameData.ArcExplosion"/>).</summary>
/// <param name="CapabilityId">The shockwave's capability.</param>
/// <param name="MaxDistance">Farthest target it starts for, as seen from above, in centimetres.</param>
/// <param name="SensedSeconds">It starts only for a target sensed at most this many seconds ago.</param>
/// <param name="AgainSeconds">It starts at the earliest this many seconds after it last went off.</param>
public sealed record ArcShockwaveProfile(int CapabilityId, double MaxDistance, double SensedSeconds, double AgainSeconds = 0)
{
    /// <summary>Seconds added to its wind-up before it is ready.</summary>
    public double WindUpExtraSeconds { get; init; }

    /// <summary>Seconds added to its wind-down before it stops.</summary>
    public double WindDownExtraSeconds { get; init; }
}

/// <summary>When an ARC jumps; how it jumps comes from the game data (<see cref="Ares.Common.GameData.ArcJump"/>). Distances are as seen from above.</summary>
/// <param name="Attack">When it jumps at a target it senses.</param>
/// <param name="Gap">When it jumps to get to a target its way to is long, or that it has no way to.</param>
/// <param name="GapDetour">How many times longer than the straight line the way must be for that.</param>
/// <param name="CombatSeconds">It fights this long before its first jump, in seconds.</param>
/// <param name="AfterShockwaveSeconds">After a shockwave it does not jump at a target for this long, in seconds.</param>
/// <param name="MaxTilt">It does not jump while its body is tilted more than this, in degrees.</param>
/// <param name="Stuck">When it is stuck, and what it does about it.</param>
public sealed record ArcJumpProfile(ArcJumpRange Attack, ArcJumpRange Gap, double GapDetour, double CombatSeconds, double AfterShockwaveSeconds, double MaxTilt, ArcStuckProfile Stuck)
{
    /// <summary>Seconds added to the wind-up of each jump before it is ready.</summary>
    public double WindUpExtraSeconds { get; init; }

    /// <summary>Seconds added to the wind-down of each jump before it stops.</summary>
    public double WindDownExtraSeconds { get; init; }
}

/// <summary>For which targets an ARC jumps.</summary>
/// <param name="MinDistance">Nearest one, in centimetres.</param>
/// <param name="MaxDistance">Farthest one, in centimetres.</param>
/// <param name="SensedSeconds">It was sensed at most this many seconds ago.</param>
public readonly record struct ArcJumpRange(double MinDistance, double MaxDistance, double SensedSeconds);

/// <summary>
/// When a walking ARC is stuck: it wants to go somewhere, and stays near the middle of where it lately was. It then jumps
/// somewhere around it, and blows itself up when that did not help a few times.
/// </summary>
/// <param name="Distance">How near, in centimetres; less with legs lost, and never with all of them lost.</param>
/// <param name="Seconds">For how long, in seconds.</param>
/// <param name="Jumps">How many jumps it tries.</param>
/// <param name="FreeSeconds">Once it was not stuck for this long after a jump, it counts from none again, in seconds.</param>
public sealed record ArcStuckProfile(double Distance, double Seconds, int Jumps, double FreeSeconds);

/// <summary>When a giant stomps at a target; how it stomps comes from the game data (<see cref="Ares.Common.GameData.ArcStomp"/>).</summary>
/// <param name="MaxDistance">Farthest its target is from the nearest foot it stomps with, as seen from above, in centimetres. Its leg must reach there as well.</param>
/// <param name="SensedSeconds">It starts only for a target sensed at most this many seconds ago.</param>
/// <param name="AgainSeconds">It starts at the earliest this many seconds after its foot last came down.</param>
public sealed record ArcStompProfile(double MaxDistance, double SensedSeconds, double AgainSeconds);

/// <summary>How the feet of a giant hurt players near them, beyond the game data (<see cref="Ares.Common.GameData.ArcTrample"/>).</summary>
/// <param name="OriginHeight">How far above the ground under a foot it comes from, in centimetres.</param>
public sealed record ArcTrampleProfile(double OriginHeight);
