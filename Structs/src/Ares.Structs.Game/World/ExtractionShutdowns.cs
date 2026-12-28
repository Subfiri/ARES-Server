using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.World;

/// <summary>
/// How clients learn that extraction points shut down during a raid: the game state's component lists when each one does,
/// which their map shows, and an announcement warns of each one ahead of time.
/// </summary>
public static class ExtractionShutdowns
{
    /// <summary>Name of the game state's component that lists the times (class <c>ExtractionPointInfoComponent</c>).</summary>
    public const string InfoComponentName = "ExtractionPointInfoComponent";

    /// <summary>Seconds before an extraction point shuts down that the warning is made (<c>SecondsBeforeShutdownAnnouncementTime</c>).</summary>
    public const double WarningSeconds = 90;

    /// <summary>Seconds a client shows a warning (<c>ShutdownAnnouncementDuration</c>).</summary>
    public const double DisplaySeconds = 10;

    /// <summary>Tag of the warnings, by which a client picks their voice line.</summary>
    public const string WarningTag = "GameMode.Salvage.Announcement.ExtractionPointShutdown.Start";

    private const string GameModeTexts = "/Game/Pioneer/UI/Localization/ST_GameMode.ST_GameMode";
    private const string ExtractionPointTexts = "/Game/Pioneer/UI/Localization/ST_ExtractionPoints.ST_ExtractionPoints";

    /// <summary>The warnings' title.</summary>
    public static StringTableText WarningTitle { get; } = new(GameModeTexts, "ID_GAMEMODE_EXTRACTION_POINT_SHUTDOWN_IMMINENT");

    /// <summary>
    /// The text of an extraction point's warning: which one closes, and in how long. The client fills in the time, so the
    /// text still has a placeholder for it.
    /// </summary>
    /// <param name="titleKey">The extraction point's name, as its key in their string table (<see cref="ExtractionPointPlacement.TitleKey"/>).</param>
    /// <returns>The text.</returns>
    public static LocalizedText WarningText(string titleKey) => new OrderedFormatText(
        new StringTableText(GameModeTexts, "ID_GAMEMODE_EXTRACTION_POINT_CLOSING_IN_FORMAT"),
        [NameOf(titleKey), new InvariantText("{0}")]);

    /// <summary>An extraction point's name, which the client shows in its own language.</summary>
    /// <param name="titleKey">The name's key in their string table (<see cref="ExtractionPointPlacement.TitleKey"/>).</param>
    /// <returns>The text.</returns>
    public static LocalizedText NameOf(string titleKey) => new StringTableText(ExtractionPointTexts, titleKey);
}
