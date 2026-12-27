using System.Collections.Immutable;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Game.Inventory;

namespace Ares.GameDataExtract.Items;

/// <summary>
/// Reads the cameras of the catalogue (<see cref="CameraItemDefinition"/>): every item whose class derives from
/// <c>UCameraItem</c>, with the members of its class default object, or what the script class sets where its chain stores none.
/// </summary>
internal static class CameraItemReader
{
    private const string CameraScriptClass = "UCameraItem";

    private static readonly double[] s_apertures = [0.7, 1.4, 2, 2.8, 4, 5.6, 8, 11, 16];

    /// <summary>Every camera of the catalogue, ordered by technical name (ordinal).</summary>
    /// <exception cref="InvalidDataException">A class default object cannot be read.</exception>
    public static ImmutableArray<CameraItemDefinition> Read(ItemSources sources, ItemClasses classes, IEnumerable<ItemAsset> items) =>
    [
        .. items.Where(item => sources.Derives(item.Class.ScriptClass, CameraScriptClass))
            .OrderBy(item => item.Row.TechnicalName, StringComparer.Ordinal)
            .Select(item => Definition(sources, item.Row.TechnicalName, item.Class.Path, item.Class.ScriptClass, classes.Defaults(item.Class))),
    ];

    /// <summary>A camera from the resolved class default object <paramref name="values"/> of its item class.</summary>
    /// <exception cref="InvalidDataException">A member holds a value of the wrong type.</exception>
    public static CameraItemDefinition Definition(ItemSources sources, string technicalName, string itemClass, string scriptClass, PropertyBag values)
    {
        return new CameraItemDefinition(
            technicalName,
            itemClass,
            new CameraLensRange(
                Number("MinFocalLengthMM", 24),
                Number("MaxFocalLengthMM", 200),
                Number("FocalLengthZoomRateStopsPerSec", 1.22),
                Notches("FocalLengthLabelIntervals", 6, "FocalLengthMouseScrollStepsPerLabelInterval")),
            Number("DefaultFocalLengthMM", 40),
            Number("SensorWidthMM", 36),
            new CameraLensRange(
                Number("MinFocusDistanceCM", 30),
                Number("MaxFocusDistanceCM", 10000),
                Number("FocusDistanceRackRateStopsPerSec", 3.35),
                Notches("FocusDistanceLabelIntervals", 8, "FocusDistanceMouseScrollStepsPerLabelInterval")),
            values.Contains("AperturePresets") ? [.. values.Get<object[]>("AperturePresets").Select(stop => Convert.ToDouble(stop, null))] : [.. s_apertures],
            Number("DefaultApertureFStop", 1.4),
            Number("ApertureHoldStepTime", 0.4),
            Flag("bAllowManualFocus", true),
            Flag("bAllowApertureControl", true),
            values.Get<object[]>("CameraFilters", []).Length,
            Flag("bBlockSprintDuringPrimaryUse", true),
            Flag("bWalkOnSecondaryUse", false),
            Number("SecondaryUseDuration", 1));

        double Number(string member, double fallback) => sources.Number(values, scriptClass, member, fallback);

        bool Flag(string member, bool fallback) => sources.Flag(values, scriptClass, member, fallback);

        // The marks of the lens's scale, and the notches of the mouse wheel between two of them.
        int Notches(string marks, int fallback, string between) =>
            Math.Max(1, sources.Integer(values, scriptClass, marks, fallback) * sources.Integer(values, scriptClass, between, 4));
    }
}
