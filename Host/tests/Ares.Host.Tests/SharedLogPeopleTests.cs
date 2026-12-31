using System.Text.Json;
using Ares.Host.Services.SharedLogs;

namespace Ares.Host.Tests;

public sealed class SharedLogPeopleTests
{
    [Fact]
    public void Learn_collects_player_names_and_non_numeric_hosts_while_skipping_account_ids()
    {
        SharedLogPseudonyms pseudonyms = new();
        SharedLogPeople people = new(pseudonyms);
        using JsonDocument doc = JsonDocument.Parse("""
            {
              "name": "AliceSmith",
              "host": "game.example.com:7777",
              "remote": "198.51.100.7:8080",
              "other": "123456789012345678"
            }
            """);

        people.Learn(doc.RootElement);

        Assert.Contains("AliceSmith", people.Names);
        Assert.Contains("game.example.com", people.Hosts);
        Assert.DoesNotContain("198.51.100.7", people.Hosts);
        Assert.DoesNotContain("123456789012345678", people.Names);
    }

    [Fact]
    public void Learn_links_sign_in_name_and_user_id_as_same_player()
    {
        SharedLogPseudonyms pseudonyms = new();
        SharedLogPeople people = new(pseudonyms);
        using JsonDocument doc = JsonDocument.Parse("""
            {"name": "BobTest", "user": 1234567890123456}
            """);

        people.Learn(doc.RootElement);

        Assert.Contains("BobTest", people.Names);
        Assert.Equal(pseudonyms.Player("1234567890123456"), pseudonyms.Player("BobTest"));
    }

    [Fact]
    public void Learn_extracts_names_from_host_admin_commands_and_skips_plain_words()
    {
        SharedLogPseudonyms pseudonyms = new();
        SharedLogPeople people = new(pseudonyms);
        using JsonDocument doc = JsonDocument.Parse("""
            [
              {"host_admin": "account show AliceXYZ"},
              {"host_admin": "station Velmira set DA_Item_Smelter_02"},
              {"host_admin": "research Tamsin points 5000"},
              {"host_admin": "inventory player"}
            ]
            """);

        people.Learn(doc.RootElement);

        Assert.Contains("AliceXYZ", people.Names);
        Assert.Contains("Velmira", people.Names);
        Assert.Contains("Tamsin", people.Names);
        Assert.DoesNotContain("player", people.Names);
    }

    [Fact]
    public void Learn_skips_hidden_and_members_subtrees()
    {
        SharedLogPseudonyms pseudonyms = new();
        SharedLogPeople people = new(pseudonyms);
        using JsonDocument doc = JsonDocument.Parse("""
            {
              "mongodb_database": {"name": "HiddenAlice"},
              "name": "VisibleBob"
            }
            """);

        people.Learn(doc.RootElement);

        Assert.DoesNotContain("HiddenAlice", people.Names);
        Assert.Contains("VisibleBob", people.Names);
    }

    [Fact]
    public void Learn_links_players_and_names_from_result_lines()
    {
        SharedLogPseudonyms pseudonyms = new();
        SharedLogPeople people = new(pseudonyms);
        using JsonDocument doc = JsonDocument.Parse("""
            {
              "result": "1234567890123456789 CharlieX Possessed at (1,2,3)\nDeltaY  id 9876543210987654321\nAccount OldNameX renamed to NewNameY. Done\n  players: EchoZ, FoxtrotW | ok"
            }
            """);

        people.Learn(doc.RootElement);

        Assert.Contains("CharlieX", people.Names);
        Assert.Contains("DeltaY", people.Names);
        Assert.Contains("NewNameY", people.Names);
        Assert.Contains("EchoZ", people.Names);
        Assert.Contains("FoxtrotW", people.Names);
        Assert.Equal(pseudonyms.Player("1234567890123456789"), pseudonyms.Player("CharlieX"));
        Assert.Equal(pseudonyms.Player("9876543210987654321"), pseudonyms.Player("DeltaY"));
        Assert.Equal(pseudonyms.Player("OldNameX"), pseudonyms.Player("NewNameY"));
    }
}
