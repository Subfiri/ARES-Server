namespace Ares.Structs.Game.Enemies;

/// <summary>
/// The states of a capability that winds up, runs one ability and winds down, such as a jump or a grab. One that works goes
/// through <see cref="Success"/> and <see cref="Ending"/>, where it stays for as long as the ability runs; one that does not
/// goes through <see cref="Failure"/> and <see cref="EndingFailed"/>.
/// </summary>
/// <param name="WindUp">Winding up.</param>
/// <param name="Ready">Wound up.</param>
/// <param name="Active">The ability starts.</param>
/// <param name="Success">The ability works.</param>
/// <param name="Failure">The ability does not work.</param>
/// <param name="Ending">The ability that works runs to its end.</param>
/// <param name="EndingFailed">The ability that does not work ends.</param>
/// <param name="WindDown">Winding down after one that worked.</param>
/// <param name="WindDownFailed">Winding down after one that did not.</param>
/// <param name="Idle">Not running (sent with Stop).</param>
public sealed record AbilityStates(
    CapabilityStatePath WindUp,
    CapabilityStatePath Ready,
    CapabilityStatePath Active,
    CapabilityStatePath Success,
    CapabilityStatePath Failure,
    CapabilityStatePath Ending,
    CapabilityStatePath EndingFailed,
    CapabilityStatePath WindDown,
    CapabilityStatePath WindDownFailed,
    CapabilityStatePath Idle)
{
    /// <summary>The states of a capability that ends and winds down the same way whether its ability worked or not, all in one state machine.</summary>
    /// <param name="machine">The number of the state machine.</param>
    /// <param name="windUp">The number of its state for <see cref="WindUp"/>; the others follow in the same way.</param>
    /// <param name="ready">For <see cref="Ready"/>.</param>
    /// <param name="active">For <see cref="Active"/>.</param>
    /// <param name="success">For <see cref="Success"/>.</param>
    /// <param name="failure">For <see cref="Failure"/>.</param>
    /// <param name="ending">For <see cref="Ending"/> and <see cref="EndingFailed"/>.</param>
    /// <param name="windDown">For <see cref="WindDown"/> and <see cref="WindDownFailed"/>.</param>
    /// <param name="end">For <see cref="Idle"/>.</param>
    /// <returns>The states.</returns>
    public static AbilityStates Of(byte machine, byte windUp, byte ready, byte active, byte success, byte failure, byte ending, byte windDown, byte end) => new(
        WindUp: new CapabilityStatePath([machine, windUp]),
        Ready: new CapabilityStatePath([machine, ready]),
        Active: new CapabilityStatePath([machine, active]),
        Success: new CapabilityStatePath([machine, success]),
        Failure: new CapabilityStatePath([machine, failure]),
        Ending: new CapabilityStatePath([machine, ending]),
        EndingFailed: new CapabilityStatePath([machine, ending]),
        WindDown: new CapabilityStatePath([machine, windDown]),
        WindDownFailed: new CapabilityStatePath([machine, windDown]),
        Idle: new CapabilityStatePath([machine, end]));
}
