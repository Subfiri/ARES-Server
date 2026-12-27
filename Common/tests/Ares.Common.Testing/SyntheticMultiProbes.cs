using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.World;

namespace Ares.Common.Testing;

/// <summary>
/// Made-up MultiProbe extraction points for a test map: two consoles, the first with four landing spots east of it and the
/// second with one. The times are round, so that a test can tell them apart.
/// </summary>
public static class SyntheticMultiProbes
{
    /// <summary>What the points share.</summary>
    public static MultiProbeModel Model { get; } = new(
        ScriptWiring.MultiProbeExtractionType,
        Press(0.5, null),
        ArrivalDelaySeconds: 6,
        ArrivalSeconds: 30,
        OpenSeconds: 120,
        EarlyDepartureSeconds: 12,
        WarningSeconds: 6,
        GraceSeconds: 5,
        MaxGraceSeconds: 20,
        DepartureSeconds: 60,
        ExtractionDelaySeconds: 10,
        AbortDelaySeconds: 4,
        ReenterDelaySeconds: 2,
        OutsideCenter: new Vector3D(0, 100, 4000),
        OutsideRadius: 300,
        Enter: new MultiProbeInteraction(StandardInteractionType.Hold, 5, 1, "/Game/Synthetic/DA_Enter", "/Game/Synthetic/DA_EnterDowned"),
        Abort: Press(0.25, "/Game/Synthetic/DA_Exit"),
        Reenter: Press(0.1, "/Game/Synthetic/DA_EnterQuick"),
        SeatYaws: [-90, 0, 90],
        DepartureTilt: new MultiProbeTilt([new FloatCurveKey(0, 0, CurveInterpolation.Linear, 0, 0), new FloatCurveKey(10, 60, CurveInterpolation.Linear, 0, 0)], [], []));

    /// <summary>The consoles.</summary>
    public static ImmutableArray<MultiProbePlacement> Points { get; } =
    [
        new("/Game/Synthetic/Maps/Map", "Console_1", new Vector3D(1000, 0, 0),
            [.. Enumerable.Range(1, 4).Select(index => new MultiProbeLandingSpot($"Spot_{index}", new Vector3D(1000 + (2000 * index), 0, 50), new Rotator(0, 90 * index, 0)))]),
        new("/Game/Synthetic/Maps/Map", "Console_2", new Vector3D(-1000, 0, 0), [new MultiProbeLandingSpot("Spot_5", new Vector3D(-1000, -5000, 0), default)]),
    ];

    /// <summary>Puts the points on a map.</summary>
    /// <param name="map">The map.</param>
    /// <returns>The map with the points.</returns>
    public static MapContent On(MapContent map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return map with { MultiProbeModel = Model, MultiProbes = Points };
    }

    private static MultiProbeInteraction Press(double alignmentSeconds, string? container) => new(StandardInteractionType.Press, 0, alignmentSeconds, container, null);
}
