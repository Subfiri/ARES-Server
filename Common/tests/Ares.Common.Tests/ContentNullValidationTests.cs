using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Testing;

namespace Ares.Common.Tests;

/// <summary>A <c>null</c> inside a content file's list or group fails cleanly with the file and path.</summary>
public sealed class ContentNullValidationTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-null-content-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void A_null_inside_a_free_loadout_kit_list_names_the_file_and_path()
    {
        ShippedContent.CopyTo(_directory);
        EditJson(AresContent.FreeLoadoutFile, root => root["kits"]![0]!["backpack"]!.AsArray()[0] = null);

        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));

        Assert.Contains(AresContent.FreeLoadoutFile, error.Message, StringComparison.Ordinal);
        Assert.Contains("kits[0].backpack[0]", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AresContent.FreeLoadoutFile, "kits", "kits[0]")]
    [InlineData(AresContent.StoreFile, "products", "products[0]")]
    [InlineData(AresContent.TrialsFile, "trials", "trials[0]")]
    [InlineData(AresContent.ProjectsFile, "projects", "projects[0]")]
    [InlineData(AresContent.ScrappyFile, "levels", "levels[0]")]
    public void A_null_element_in_a_content_list_names_the_file_and_position(string file, string arrayProperty, string expectedPath)
    {
        ShippedContent.CopyTo(_directory);
        EditJson(file, root => root[arrayProperty]!.AsArray()[0] = null);

        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));

        Assert.Contains(file, error.Message, StringComparison.Ordinal);
        Assert.Contains(expectedPath, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_null_value_in_a_named_group_names_the_file_and_key()
    {
        ShippedContent.CopyTo(_directory);
        EditJson(AresContent.CosmeticSeedFile, root => root["look"]!["DA_OI_Body"] = null);

        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));

        Assert.Contains(AresContent.CosmeticSeedFile, error.Message, StringComparison.Ordinal);
        Assert.Contains("look.DA_OI_Body", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Nullable_list_entries_such_as_map_condition_schedule_slots_remain_allowed()
    {
        AresContent content = ShippedContent.Value;

        Assert.NotNull(content.MapConditions);
    }

    private void EditJson(string file, Action<JsonNode> edit)
    {
        string path = Path.Combine(_directory, file);
        JsonNode root = JsonNode.Parse(File.ReadAllText(path))!;
        edit(root);
        File.WriteAllText(path, root.ToJsonString());
    }
}
