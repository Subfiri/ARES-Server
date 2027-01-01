using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using Ares.Host.Services.Telemetry;
using Ares.Structs.Backend.Telemetry;

namespace Ares.Host.Tests;

/// <summary>Focused unit tests for <see cref="UiTelemetryLog"/>.</summary>
public sealed class UiTelemetryLogTests
{
    [Fact]
    public void Empty_body_projects_no_rows()
    {
        Assert.Empty(UiTelemetryLog.Project(ReadOnlyMemory<byte>.Empty));
    }

    [Fact]
    public void A_batch_projects_no_more_rows_than_the_maximum()
    {
        byte[] navigation = Record(UiTelemetry.NavigationEventId, StringField(2, "UI.Nav.MainMenu"));
        byte[] body = Frame([.. Enumerable.Repeat(navigation, UiTelemetryLog.MaximumEventsPerBatch + 25)]);

        Assert.Equal(UiTelemetryLog.MaximumEventsPerBatch, UiTelemetryLog.Project(body).Count);
    }

    [Fact]
    public void Navigation_event_projects_valid_tags_and_level()
    {
        byte[] body = Frame(Record(UiTelemetry.NavigationEventId,
            StringField(2, "UI.Nav.MainMenu"),
            StringField(3, "UI.Nav.Lobby"),
            StringField(4, "Dam_01")));

        JsonObject row = Assert.Single(UiTelemetryLog.Project(body));
        Assert.Equal(UiTelemetry.NavigationEventId, row["event"]!.GetValue<int>());
        Assert.Equal("UI.Nav.MainMenu", row["navigation"]!.GetValue<string>());
        Assert.Equal("UI.Nav.Lobby", row["previous_navigation"]!.GetValue<string>());
        Assert.Equal("Dam_01", row["level"]!.GetValue<string>());
    }

    [Fact]
    public void Navigation_event_drops_invalid_fields_and_empty_rows()
    {
        byte[] body = Frame(
            Record(UiTelemetry.NavigationEventId,
                StringField(2, "not-a-tag"),
                StringField(3, "UI.Bad.Tag"),
                StringField(4, "123invalid")),
            Record(UiTelemetry.NavigationEventId,
                StringField(2, "UI.Nav.Stash"),
                StringField(4, "bad level with spaces")));

        JsonObject row = Assert.Single(UiTelemetryLog.Project(body));
        Assert.Equal("UI.Nav.Stash", row["navigation"]!.GetValue<string>());
        Assert.Null(row["previous_navigation"]);
        Assert.Null(row["level"]);
    }

    [Fact]
    public void View_event_separates_modal_and_error_view_keys()
    {
        byte[] body = Frame(
            Record(UiTelemetry.ViewEventId,
                StringField(2, "UI.Modal.ConfirmQuit"),
                StringField(3, "UI.Nav.Settings")),
            Record(UiTelemetry.ViewEventId,
                StringField(2, "UI.Error.NetworkLost"),
                StringField(3, "UI.Nav.Play")));

        IReadOnlyList<JsonObject> rows = UiTelemetryLog.Project(body);
        Assert.Equal(2, rows.Count);

        Assert.Equal("UI.Modal.ConfirmQuit", rows[0]["modal"]!.GetValue<string>());
        Assert.Null(rows[0]["error_view"]);
        Assert.Equal("UI.Nav.Settings", rows[0]["navigation"]!.GetValue<string>());

        Assert.Equal("UI.Error.NetworkLost", rows[1]["error_view"]!.GetValue<string>());
        Assert.Null(rows[1]["modal"]);
        Assert.Equal("UI.Nav.Play", rows[1]["navigation"]!.GetValue<string>());
    }

    [Fact]
    public void Error_event_accepts_only_valid_error_codes()
    {
        byte[] body = Frame(
            Record(UiTelemetry.ErrorEventId, StringField(3, "ARSQ0003")),
            Record(UiTelemetry.ErrorEventId, StringField(3, "INVALID")),
            Record(UiTelemetry.ErrorEventId, StringField(3, "AR120003")),
            Record(UiTelemetry.ErrorEventId, StringField(3, "ARSQ003")));

        JsonObject row = Assert.Single(UiTelemetryLog.Project(body));
        Assert.Equal(UiTelemetry.ErrorEventId, row["event"]!.GetValue<int>());
        Assert.Equal("ARSQ0003", row["error_code"]!.GetValue<string>());
    }

    private static byte[] Frame(params byte[][] records)
    {
        byte[] message = Concat(records);
        byte[] frame = new byte[5 + message.Length];
        frame[0] = 0; // uncompressed data frame
        BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(1, 4), (uint)message.Length);
        message.CopyTo(frame, 5);
        return frame;
    }

    private static byte[] Record(int eventId, params byte[][] fields)
    {
        byte[] payload = Concat(fields);
        byte[] inner = BytesField(eventId, payload);
        return BytesField(1, inner);
    }

    private static byte[] StringField(int number, string value) => BytesField(number, Encoding.UTF8.GetBytes(value));

    private static byte[] BytesField(int number, byte[] data)
    {
        List<byte> bytes = [];
        WriteVarint(bytes, (ulong)((number << 3) | 2));
        WriteVarint(bytes, (ulong)data.Length);
        bytes.AddRange(data);
        return [.. bytes];
    }

    private static void WriteVarint(List<byte> target, ulong value)
    {
        while (value >= 0x80)
        {
            target.Add((byte)((value & 0x7F) | 0x80));
            value >>= 7;
        }

        target.Add((byte)value);
    }

    private static byte[] Concat(byte[][] parts) => [.. parts.SelectMany(part => part)];
}
