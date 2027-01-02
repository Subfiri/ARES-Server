using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Expeditions;
using Ares.Common.Testing;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Tests;

/// <summary><c>expeditions.json</c>, the caravans of <c>projects.json</c> and the Expedition stash of <c>stash.json</c>.</summary>
public sealed class ExpeditionContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-expeditions-" + Guid.NewGuid().ToString("N"));

    public ExpeditionContentTests() => ShippedContent.CopyTo(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void The_shipped_Expeditions_have_a_window_for_every_caravan()
    {
        AresContent content = ShippedContent.Value;
        ProjectDescription[] caravans = [.. content.Projects.All.Where(project => project.IsExpedition).Select(project => project.Description)];

        Assert.Equal(caravans.Select(caravan => caravan.StartDate), content.Expeditions.Windows.Select(window => window.StartAt));
        Assert.Equal((3, 20), (content.Expeditions.Buffs.Count, content.Expeditions.Level));
        Assert.Equal([12L, 24, 36, 48, 60], content.Stash.ExpeditionTiers.Select(tier => Assert.IsType<ItemSlotArray>(tier.SlotConfig).NumberOfSlots));
    }

    [Fact]
    public void A_contradictory_file_is_refused()
    {
        Refused("level", file => file["level"] = 0);
        Refused("unlockItem", file => file["unlockItem"]!["maxAmount"] = 2);
        Refused("windows", file => file["windows"]![0]!["id"] = 2);
        Refused("windows", file => file["windows"]![0]!["id"] = ExpeditionContent.MaximumWindow + 1);
        Refused("windows", file => file["windows"]![0]!["endAt"] = 1);
        Refused("windows", file => file["windows"]![0]!["endAt"] = (long)file["windows"]![1]!["startAt"]! + 1);
        Refused("skillPoints", file => file["skillPoints"]!["worth"] = 0);
        Refused("buffs", file => file["buffs"]![0]!["repair"] = 0.5);
        return;

        void Refused(string problem, Action<JsonObject> change) => Broken(AresContent.ExpeditionsFile, problem, change);
    }

    [Fact]
    public void A_contradictory_Expedition_stash_is_refused()
    {
        Refused("needs an expeditionStashSlot", file => file["expeditionStashSlot"] = null);
        Refused("not required", file => file["expeditionStashSlot"] = (long)file["stashSlot"]!);
        Refused("defined once as a slot array", file => file["expeditionContainers"]!.AsArray().Add(5L));
        Refused("defined once as a slot array", file => file["expeditionContainers"]!.AsArray().Add((long)file["expeditionContainers"]![0]!));
        return;

        void Refused(string problem, Action<JsonObject> change) => Broken(AresContent.StashFile, problem, change);
    }

    [Fact]
    public void A_caravan_without_a_departure_is_refused() =>
        Broken(AresContent.ProjectsFile, "whose last step has one goal", file => file["projects"]!.AsArray()
            .First(project => (string)project!["projectType"]! == ProjectTypes.Expedition)!["phases"]![0]!["steps"]!.AsArray().RemoveAt(5));

    // Changes a shipped file, loads the content, and puts the file back.
    private void Broken(string file, string problem, Action<JsonObject> change)
    {
        string path = Path.Combine(_directory, file);
        string shipped = File.ReadAllText(path);
        JsonObject content = JsonNode.Parse(shipped)!.AsObject();
        change(content);
        File.WriteAllText(path, content.ToJsonString());

        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));

        Assert.Contains(file, error.Message, StringComparison.Ordinal);
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
        File.WriteAllText(path, shipped);
    }
}
