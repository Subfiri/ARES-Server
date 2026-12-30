using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.World;

/// <summary>The kind of placed actor inside a fallen Emperor interior (<c>LI_Walker_01_Int_04</c>).</summary>
public enum WalkerInteriorKind
{
    /// <summary>Laser trap deriving from <see cref="WalkerInteriorClasses.LaserClass"/>.</summary>
    Laser,

    /// <summary>Compactor trap deriving from <see cref="WalkerInteriorClasses.CompactorClass"/>.</summary>
    Compactor,

    /// <summary>Electrofield trap deriving from <see cref="WalkerInteriorClasses.ElectrofieldClass"/>.</summary>
    Electrofield,

    /// <summary>Piston lift deriving from <see cref="WalkerInteriorClasses.PlatformClass"/>.</summary>
    Lift,

    /// <summary>Movable payload platform deriving from <see cref="WalkerInteriorClasses.PlatformClass"/>.</summary>
    Platform,

    /// <summary>Interior door placed in the fallen Emperor.</summary>
    Door,
}

/// <summary>A placed lift, platform, door, or trap recognized in a fallen Emperor interior level.</summary>
/// <param name="Cell">Level package that places the actor.</param>
/// <param name="Actor">The actor's name in the level.</param>
/// <param name="DataLayer">Name of the data layer that streams it, or null when the level always has it.</param>
/// <param name="Kind">Which interior actor category the Blueprint belongs to.</param>
/// <param name="Blueprint">The actor's Blueprint package path.</param>
public sealed record WalkerInteriorActor(string Cell, string Actor, string? DataLayer, WalkerInteriorKind Kind, string Blueprint);

/// <summary>A single key in a cooked float curve driving a fallen Emperor interior trap or lift.</summary>
/// <param name="Time">Key time in seconds.</param>
/// <param name="Value">Key value (centimeters for translation curves, degrees for rotation curves).</param>
/// <param name="ArriveTangent">Incoming tangent slope.</param>
/// <param name="LeaveTangent">Outgoing tangent slope.</param>
public sealed record WalkerCurveKey(double Time, double Value, double ArriveTangent, double LeaveTangent);

/// <summary>Cooked float curve metadata extracted for a fallen Emperor interior trap or lift.</summary>
/// <param name="PackagePath">Curve asset package path.</param>
/// <param name="Interpolation">Cooked interpolation mode (<c>linear</c> or <c>cubic</c>).</param>
/// <param name="Keys">Ordered curve keys.</param>
public sealed record WalkerCurveDefinition(string PackagePath, string Interpolation, IReadOnlyList<WalkerCurveKey> Keys);

/// <summary>Verified cooked status effect parameters referenced by fallen Emperor interior traps.</summary>
/// <param name="PackagePath">GameplayEffect package path.</param>
/// <param name="DurationSeconds">Effect duration in seconds.</param>
/// <param name="PeriodSeconds">Periodic tick interval in seconds.</param>
/// <param name="ModifierMagnitude">Per-tick modifier magnitude, or <see langword="null"/> when absent.</param>
public sealed record WalkerStatusEffectDefaults(string PackagePath, double DurationSeconds, double PeriodSeconds, double? ModifierMagnitude);

/// <summary>Verified CDO runtime defaults for the <c>WalkerLaser</c> Blueprints in <c>LI_Walker_01_Int_04</c>.</summary>
/// <param name="DamagePerBeam">Damage per beam extracted from the Blueprint CDOs.</param>
/// <param name="BurnEffect">Paired burning status effect.</param>
/// <param name="BlockerBlueprint">Blueprint path of the beam blocker volume.</param>
/// <param name="BlockerExtentCm">Half-extents (X, Y, Z) in centimeters of the blocker box.</param>
/// <param name="Curves">Motion curves for the placed laser Blueprints.</param>
public sealed record WalkerLaserDefaults(
    double DamagePerBeam,
    WalkerStatusEffectDefaults BurnEffect,
    string BlockerBlueprint,
    (double X, double Y, double Z) BlockerExtentCm,
    IReadOnlyList<WalkerCurveDefinition> Curves);

/// <summary>Verified CDO runtime defaults for the <c>WalkerCompactor</c> Blueprints in <c>LI_Walker_01_Int_04</c>.</summary>
/// <param name="KillboxCompactorActivationOffset">Seconds before the compactor killbox activates.</param>
/// <param name="KillboxMachineryActivationOffset">Seconds before the machinery killbox activates.</param>
/// <param name="PauseTime">Pause duration in seconds, or <see langword="null"/> because it is not stored in the Blueprint CDOs.</param>
/// <param name="Curves">Motion curves for the compactor Blueprints.</param>
public sealed record WalkerCompactorDefaults(
    double KillboxCompactorActivationOffset,
    double KillboxMachineryActivationOffset,
    double? PauseTime,
    IReadOnlyList<WalkerCurveDefinition> Curves);

/// <summary>Verified CDO runtime defaults for the <c>WalkerElectrofield</c> Blueprint in <c>LI_Walker_01_Int_04</c>.</summary>
/// <param name="StunEffect">Paired stun status effect.</param>
/// <param name="BurnEffect">Paired burn status effect.</param>
/// <param name="SpinStart">Native-only <c>ElectrofieldSpinTiming.SpinStart</c>; <see langword="null"/> until decoded.</param>
/// <param name="SpinWindDownStart">Native-only <c>ElectrofieldSpinTiming.WindDownStart</c>; <see langword="null"/> until decoded.</param>
/// <param name="SpinSymmetryFoldCount">Native-only <c>SpinSymmetryFoldCount</c>; <see langword="null"/> until decoded.</param>
/// <param name="Curves">Rotation curves for the electrofield Blueprints.</param>
public sealed record WalkerElectrofieldDefaults(
    WalkerStatusEffectDefaults StunEffect,
    WalkerStatusEffectDefaults BurnEffect,
    double? SpinStart,
    double? SpinWindDownStart,
    int? SpinSymmetryFoldCount,
    IReadOnlyList<WalkerCurveDefinition> Curves);

/// <summary>Verified Blueprint packages, Angelscript super classes, and CDO runtime defaults for <c>LI_Walker_01_Int_04</c>.</summary>
public static class WalkerInteriorClasses
{
    /// <summary>Script super class of the interior laser traps (<c>BP_Collector_Laser_01</c>, <c>BP_Collector_Laser_02</c>).</summary>
    public const string LaserClass = "/Script/Angelscript.WalkerLaser";

    /// <summary>Script super class of the interior compactor traps (<c>BP_Collector_Compactor_01</c>, <c>BP_Collector_Compactor_02</c>).</summary>
    public const string CompactorClass = "/Script/Angelscript.WalkerCompactor";

    /// <summary>Script super class of the interior electrofield trap (<c>BP_Collector_Electrofield_01</c>).</summary>
    public const string ElectrofieldClass = "/Script/Angelscript.WalkerElectrofield";

    /// <summary>Script super class of the interior piston lift and payload magazine platforms.</summary>
    public const string PlatformClass = ClassPaths.MovablePlatform;

    /// <summary>Verified damage magnitude of <c>GE_WalkerPayload_Explosive</c>.</summary>
    public const double PayloadExplosiveDamageMagnitude = 60.0;

    /// <summary>Blueprint packages of the laser traps.</summary>
    public static IReadOnlyList<string> Lasers { get; } =
    [
        "/Game/Pioneer/Interactables/MovingPlatforms/Collector/BP_Collector_Laser_01",
        "/Game/Pioneer/Interactables/MovingPlatforms/Collector/BP_Collector_Laser_02",
    ];

    /// <summary>Blueprint packages of the compactor traps.</summary>
    public static IReadOnlyList<string> Compactors { get; } =
    [
        "/Game/Pioneer/Interactables/MovingPlatforms/Collector/BP_Collector_Compactor_01",
        "/Game/Pioneer/Interactables/MovingPlatforms/Collector/BP_Collector_Compactor_02",
    ];

    /// <summary>Blueprint packages of the electrofield traps.</summary>
    public static IReadOnlyList<string> Electrofields { get; } =
    [
        "/Game/Pioneer/Interactables/MovingPlatforms/Collector/BP_Collector_Electrofield_01",
    ];

    /// <summary>Blueprint packages of the piston lifts.</summary>
    public static IReadOnlyList<string> Lifts { get; } =
    [
        "/Game/Pioneer/Interactables/MovingPlatforms/Collector/BP_Collector_Piston_01",
    ];

    /// <summary>Blueprint packages of the movable payload magazine platforms.</summary>
    public static IReadOnlyList<string> Platforms { get; } =
    [
        "/Game/Pioneer/Interactables/MovingPlatforms/Collector/BP_Collector_PayloadMagazine_01",
    ];

    /// <summary>Blueprint packages of the fallen Emperor interior doors (the game spells motion as <c>Montion</c>).</summary>
    public static IReadOnlyList<string> Doors { get; } =
    [
        "/Game/Pioneer/Environment/POI/FrozenTrail/Walker_01/CarrierCoupler/BP_MontionSensorDoor_PowerEnabled",
        "/Game/Pioneer/Interactables/Doors/BP_InteractiveDoor_Walker_01",
        "/Game/Pioneer/Interactables/Doors/BP_InteractiveDoor_Walker_02",
    ];

    /// <summary>Verified burning status effect (<c>GE_Burning</c>) applied by interior laser beams.</summary>
    public static WalkerStatusEffectDefaults BurningEffect { get; } = new(
        "/Game/Pioneer/Core/Gameplay/StatusEffects/GE_Burning",
        DurationSeconds: 1.5,
        PeriodSeconds: 0.1,
        ModifierMagnitude: 1.125);

    /// <summary>Verified burning status effect (<c>GE_CollectorBurn_01</c>) applied by the electrofield.</summary>
    public static WalkerStatusEffectDefaults CollectorBurnEffect { get; } = new(
        "/Game/Pioneer/Core/Gameplay/StatusEffects/GE_CollectorBurn_01",
        DurationSeconds: 1.0,
        PeriodSeconds: 0.1,
        ModifierMagnitude: 0.5);

    /// <summary>Verified stun status effect (<c>GE_CollectorStun</c>) applied by the electrofield.</summary>
    public static WalkerStatusEffectDefaults CollectorStunEffect { get; } = new(
        "/Game/Pioneer/Core/Gameplay/StatusEffects/GE_CollectorStun",
        DurationSeconds: 2.0,
        PeriodSeconds: 0.1,
        ModifierMagnitude: null);

    /// <summary>Verified laser curve for <c>BP_Collector_Laser_01</c> (<c>C_Collector_Laser_01</c>).</summary>
    public static WalkerCurveDefinition Laser01Curve { get; } = new(
        "/Game/Pioneer/Interactables/MovingPlatforms/Collector/C_Collector_Laser_01",
        "cubic",
        [
            new WalkerCurveKey(0.0, 0.0, 0.0, 0.0),
            new WalkerCurveKey(3.0, 580.0, 0.0, 0.0),
            new WalkerCurveKey(8.0, 0.0, 0.0, 0.0),
        ]);

    /// <summary>Verified laser curve for <c>BP_Collector_Laser_02</c> (<c>C_Collector_Laser_02</c>).</summary>
    public static WalkerCurveDefinition Laser02Curve { get; } = new(
        "/Game/Pioneer/Interactables/MovingPlatforms/Collector/C_Collector_Laser_02",
        "linear",
        [
            new WalkerCurveKey(0.0, 0.0, 0.0, 0.0),
            new WalkerCurveKey(25.0, 360.0, 0.0, 0.0),
        ]);

    /// <summary>Laser motion curves keyed by their owning laser Blueprint package path so the two classes are never mixed up.</summary>
    public static IReadOnlyDictionary<string, WalkerCurveDefinition> LaserCurvesByBlueprint { get; } =
        new Dictionary<string, WalkerCurveDefinition>(StringComparer.Ordinal)
        {
            [Lasers[0]] = Laser01Curve,
            [Lasers[1]] = Laser02Curve,
        };

    /// <summary>Verified CDO runtime defaults for <c>BP_Collector_Laser_01</c> and <c>BP_Collector_Laser_02</c>.</summary>
    public static WalkerLaserDefaults LaserDefaults { get; } = new(
        DamagePerBeam: 5.0,
        BurnEffect: BurningEffect,
        BlockerBlueprint: "/Game/Pioneer/Interactables/MovingPlatforms/Collector/BP_LaserBlocker",
        BlockerExtentCm: (160.0, 60.0, 60.0),
        Curves:
        [
            Laser01Curve,
            Laser02Curve,
        ]);

    /// <summary>Verified CDO runtime defaults for <c>BP_Collector_Compactor_01</c> and <c>BP_Collector_Compactor_02</c>.</summary>
    public static WalkerCompactorDefaults CompactorDefaults { get; } = new(
        KillboxCompactorActivationOffset: 3.0,
        KillboxMachineryActivationOffset: 5.5,
        PauseTime: null,
        Curves:
        [
            new WalkerCurveDefinition(
                "/Game/Pioneer/Interactables/MovingPlatforms/Collector/C_Collector_Compactor_01",
                "cubic",
                [
                    new WalkerCurveKey(0.0, 0.0, 0.0, 0.0),
                    new WalkerCurveKey(30.0, 945.0, 8.68565e-06, 8.68565e-06),
                ]),
        ]);

    /// <summary>Verified CDO runtime defaults for <c>BP_Collector_Electrofield_01</c>.</summary>
    public static WalkerElectrofieldDefaults ElectrofieldDefaults { get; } = new(
        StunEffect: CollectorStunEffect,
        BurnEffect: CollectorBurnEffect,
        SpinStart: null,
        SpinWindDownStart: null,
        SpinSymmetryFoldCount: null,
        Curves:
        [
            new WalkerCurveDefinition(
                "/Game/Pioneer/Interactables/MovingPlatforms/Collector/C_Collector_Electrofield_01",
                "linear",
                [
                    new WalkerCurveKey(0.0, 0.0, 0.0, 0.0),
                    new WalkerCurveKey(2.0, 360.0, 0.0, 0.0),
                ]),
            new WalkerCurveDefinition(
                "/Game/Pioneer/Interactables/MovingPlatforms/Collector/C_Collector_Electrofield_02",
                "cubic",
                [
                    new WalkerCurveKey(0.0, 0.0, 128.034, 128.034),
                    new WalkerCurveKey(12.0, 360.0, 1.11931e-05, 1.11931e-05),
                ]),
        ]);

    /// <summary>Verified travel curve for <c>BP_Collector_Piston_01</c>.</summary>
    public static WalkerCurveDefinition PistonLiftCurve { get; } = new(
        "/Game/Pioneer/Interactables/MovingPlatforms/Collector/C_Collector_Piston_01",
        "cubic",
        [
            new WalkerCurveKey(0.0, 0.0, -113.199, 0.0),
            new WalkerCurveKey(8.0, -1800.0, 0.0, 0.0),
        ]);
}
