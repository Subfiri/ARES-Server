using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Game.Events;

namespace Ares.Common.Testing;

/// <summary>Made-up live events for tests.</summary>
public static class TestEvents
{
    /// <summary>Replaces the live events of a content folder.</summary>
    /// <param name="directory">The content folder.</param>
    /// <param name="events">Its new events.</param>
    public static void Write(string directory, params IReadOnlyList<LiveEvent> events) =>
        File.WriteAllText(Path.Combine(directory, AresContent.EventsFile), JsonSerializer.Serialize(new { events }));
}
