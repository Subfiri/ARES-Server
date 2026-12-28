using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace Ares.Raid.Tests;

public sealed class ConsoleTests
{
    [Fact]
    public void Json_mode_preserves_machine_readable_events()
    {
        using StringWriter output = new();
        using RaidConsole console = new("json", output);
        console.Log.Write(new JsonObject { ["player_phase"] = "Ready", ["count"] = 2 });

        JsonObject value = JsonNode.Parse(output.ToString())!.AsObject();
        Assert.Equal("Ready", value["player_phase"]!.GetValue<string>());
        Assert.Equal(2, value["count"]!.GetValue<int>());
    }

    [Fact]
    public void Framework_warnings_use_the_same_log_and_low_levels_are_ignored()
    {
        using StringWriter output = new();
        using RaidConsole console = new("plain", output);
        ILogger logger = console.CreateLogger("Test");
        logger.LogInformation("not displayed");
        logger.LogWarning("visible warning");

        Assert.Contains("WARNING", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("visible warning", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("not displayed", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Concurrent_events_remain_complete()
    {
        await using StringWriter output = new();
        using RaidConsole console = new("plain", output);
        Task[] workers = new Task[4];
        for (int worker = 0; worker < workers.Length; worker++)
        {
            workers[worker] = WriteEvents(console, worker);
        }

        await Task.WhenAll(workers);
        Assert.Equal(400, output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Length);
    }

    private static Task WriteEvents(RaidConsole console, int worker)
    {
        return Task.Run(() =>
        {
            for (int index = 0; index < 100; index++)
            {
                console.Log.Write(new JsonObject { ["worker"] = worker, ["index"] = index });
            }
        });
    }
}
