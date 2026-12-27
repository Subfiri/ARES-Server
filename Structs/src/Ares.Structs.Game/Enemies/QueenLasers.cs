namespace Ares.Structs.Game.Enemies;

/// <summary>
/// The lasers the Queen fires from the barrel on its head: their capabilities and how their state machines number the
/// states. Each machine stays in <see cref="AbilityStates.Success"/> until its beam is out, unlike that of any other ability.
/// </summary>
public static class QueenLasers
{
    /// <summary>The capability id of the beam that follows its target.</summary>
    public const byte TrackingCapabilityId = 0;

    /// <summary>The capability id of the beam that sweeps over the place its target was at.</summary>
    public const byte SwipeCapabilityId = 3;

    /// <summary>The capability id of the short beams around its target.</summary>
    public const byte FocusedCapabilityId = 5;

    /// <summary>The lasers.</summary>
    public static IReadOnlyList<ArcAbility> All { get; } =
    [
        new(TrackingCapabilityId, States(2, windUp: 20, ready: 9, active: 4, success: 7, failure: 13, ending: 25, windDown: 0, end: 14)),
        new(SwipeCapabilityId, States(9, windUp: 27, ready: 28, active: 36, success: 13, failure: 25, ending: 40, windDown: 18, end: 42)),
        new(FocusedCapabilityId, States(40, windUp: 48, ready: 36, active: 22, success: 5, failure: 21, ending: 14, windDown: 17, end: 45)),
    ];

    // A beam that fails ends and winds down like one that does not.
    private static AbilityStates States(byte machine, byte windUp, byte ready, byte active, byte success, byte failure, byte ending, byte windDown, byte end) => new(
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
