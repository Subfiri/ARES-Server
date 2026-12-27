using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Logging;

namespace Ares.Common.Tests;

public sealed class JsonEventLogTests
{
    [Fact]
    public void Write_emits_single_json_line_with_relaxed_escaping()
    {
        using StringWriter output = new();
        JsonEventLog log = new(output);

        log.Write(new JsonObject
        {
            ["event"] = "start",
            ["target"] = "http://127.0.0.1:8080/a?b=1&c=2",
        });

        string line = output.ToString().TrimEnd();
        Assert.DoesNotContain('\n', line);
        Assert.Contains("b=1&c=2", line, StringComparison.Ordinal);

        using JsonDocument doc = JsonDocument.Parse(line);
        Assert.Equal("start", doc.RootElement.GetProperty("event").GetString());
        Assert.Equal("http://127.0.0.1:8080/a?b=1&c=2", doc.RootElement.GetProperty("target").GetString());
    }

    [Fact]
    public void Write_name_value_emits_single_property_object_including_null()
    {
        using StringWriter output = new();
        JsonEventLog log = new(output);

        log.Write("listening", "127.0.0.1:18080");
        log.Write("error", null);

        string[] lines = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);

        using JsonDocument first = JsonDocument.Parse(lines[0]);
        Assert.Equal("127.0.0.1:18080", first.RootElement.GetProperty("listening").GetString());

        using JsonDocument second = JsonDocument.Parse(lines[1]);
        Assert.Equal(JsonValueKind.Null, second.RootElement.GetProperty("error").ValueKind);
    }

    [Fact]
    public void Write_is_thread_safe_and_keeps_each_event_on_its_own_line()
    {
        using StringWriter output = new();
        JsonEventLog log = new(output);
        const int Count = 64;

        Parallel.For(0, Count, i => log.Write("index", i));

        string[] lines = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(Count, lines.Length);

        HashSet<int> seen = [];
        foreach (string line in lines)
        {
            using JsonDocument doc = JsonDocument.Parse(line);
            Assert.True(seen.Add(doc.RootElement.GetProperty("index").GetInt32()));
        }
    }
}
