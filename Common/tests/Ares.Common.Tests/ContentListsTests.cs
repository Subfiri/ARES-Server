using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Testing;

namespace Ares.Common.Tests;

/// <summary>What <see cref="ContentLists"/> says of the lists in the shipped content.</summary>
public sealed class ContentListsTests
{
    public static TheoryData<string> Files => [.. AresContent.FileNames];

    /// <summary>
    /// When this fails for a new content file or a new list, declare it in <see cref="ContentLists"/>: with the member that tells its entries
    /// apart, or as whole.
    /// </summary>
    [Theory]
    [MemberData(nameof(Files))]
    public void Every_shipped_list_is_declared_and_its_key_names_each_entry_once(string file)
    {
        ContentLists lists = ContentLists.Of(file);
        Check(JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedContent.Directory, file))), "$");
        return;

        void Check(JsonNode? node, string path)
        {
            switch (node)
            {
                case JsonObject members:
                    foreach ((string name, JsonNode? value) in members)
                    {
                        Check(value, lists.Member(path, name));
                    }

                    break;
                case JsonArray entries:
                    Assert.True(lists.Declares(path), $"{file}: {path} is not declared");
                    if (lists.Key(path) is not { } key)
                    {
                        break;
                    }

                    string?[] ids = [.. entries.Select(entry => entry?[key]?.ToJsonString())];
                    Assert.All(ids, Assert.NotNull);
                    Assert.Equal(ids.Distinct(), ids);
                    foreach (JsonNode? entry in entries)
                    {
                        Check(entry, $"{path}[]");
                    }

                    break;
            }
        }
    }
}
