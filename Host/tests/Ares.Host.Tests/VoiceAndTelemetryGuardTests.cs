using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Logging;
using Ares.Host.Services.Telemetry;
using Ares.Host.Services.Voice;

namespace Ares.Host.Tests;

/// <summary>
/// Deterministic synthetic unit tests for <see cref="UiTelemetryLog"/>, <see cref="VoiceRoom"/>,
/// and <see cref="VoiceServer"/> input, port, and batch-size guards.
/// </summary>
public sealed class VoiceAndTelemetryGuardTests
{
    [Fact]
    public void UiTelemetryLog_Project_handles_empty_body_and_caps_batch_size()
    {
        Assert.Empty(UiTelemetryLog.Project(ReadOnlyMemory<byte>.Empty));

        object[] events = [.. Enumerable.Range(0, UiTelemetryLog.MaximumEventsPerBatch + 25).Select(i => new
        {
            event_id = "evt-" + i,
            navigation = "UI.Nav.Home",
        })];
        byte[] payload = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { events }));

        IReadOnlyList<JsonObject> rows = UiTelemetryLog.Project(payload);
        Assert.InRange(rows.Count, 0, UiTelemetryLog.MaximumEventsPerBatch);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(65536)]
    public void VoiceServer_rejects_out_of_range_port(int invalidPort)
    {
        JsonEventLog log = new(TextWriter.Null);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new VoiceServer(IPAddress.Loopback, invalidPort, IPAddress.Loopback, "wss://voice.local", log, TimeProvider.System));
    }

    [Fact]
    public void VoiceServer_rejects_null_and_blank_arguments()
    {
        JsonEventLog log = new(TextWriter.Null);
        Assert.Throws<ArgumentNullException>(() =>
            new VoiceServer(null!, 0, IPAddress.Loopback, "wss://voice.local", log, TimeProvider.System));
        Assert.Throws<ArgumentNullException>(() =>
            new VoiceServer(IPAddress.Loopback, 0, null!, "wss://voice.local", log, TimeProvider.System));
        Assert.ThrowsAny<ArgumentException>(() =>
            new VoiceServer(IPAddress.Loopback, 0, IPAddress.Loopback, "   ", log, TimeProvider.System));
        Assert.Throws<ArgumentNullException>(() =>
            new VoiceServer(IPAddress.Loopback, 0, IPAddress.Loopback, "wss://voice.local", null!, TimeProvider.System));
        Assert.Throws<ArgumentNullException>(() =>
            new VoiceServer(IPAddress.Loopback, 0, IPAddress.Loopback, "wss://voice.local", log, null!));
    }

    [Fact]
    public void VoiceRoom_Find_returns_null_for_null_or_empty_token()
    {
        using VoiceServer server = new(IPAddress.Loopback, 0, IPAddress.Loopback, "wss://voice.local", new JsonEventLog(TextWriter.Null), TimeProvider.System);
        VoiceRoom room = new("room-1", server);

        Assert.Null(room.Find(null!));
        Assert.Null(room.Find(""));
    }
}
