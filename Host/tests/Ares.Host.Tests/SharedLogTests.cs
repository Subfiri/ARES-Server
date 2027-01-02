using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Ares.Common.Logging;
using Ares.Host.Services.SharedLogs;

namespace Ares.Host.Tests;

/// <summary>The copy of a log without personal data. Every name, id and address here is made up.</summary>
public sealed partial class SharedLogTests : IDisposable
{
    private const string Id = "1234567890123456789";
    private const string Raid = "0a1b2c3d-1111-2222-3333-444455556666";

    // Names of objects in the code that no log holds: tokens, stored documents, content files and answers to the game.
    private static readonly HashSet<string> s_notLogged = [.. "aud durability exp iat iss jti nbf sub requester since state_ settings inventory loadout bonuses skills quests _id played_at hash json until".Split(' ')];

    private static readonly JsonSerializerOptions s_relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly string _directory = Directory.CreateTempSubdirectory("ares-shared-log-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void A_player_has_one_made_up_name_whether_the_log_says_the_id_or_the_name()
    {
        IReadOnlyList<string?> shared = SharedLog.Rewrite(
        [
            $$"""{"host_admin":"raid {{Raid}} heal kaltorak","status":200}""",
            $$$"""{"voice_join":{"room":"proximity-vc-{{{Raid}}}","user":"{{{Id}}}","remote":"203.0.113.7:50123"}}""",
            """{"launcher_sign_in":{"name":"Kaltorak","result":"signed_in"}}""",
            $$$"""{"raid":0,"event":{"raid_player_damage":"player {{{Id}}} hit by wasp 12 on Body with Blunt 4 (dominant Blunt)"}}""",
            $$$"""{"raid":0,"event":{"raid_admin":"players","arguments":[],"result":"{{{Id}}} Kaltorak Possessed at (1, 2, 3) yaw 4 | 9876543210987654321 Bez.Imienia Possessed at (1, 2, 3) yaw 4"}}""",
            """{"player":9876543210987654321,"local_party":"0a1b2c3d111122223333444455556666"}""",
        ]);

        Assert.Equal(
        [
            """{"host_admin":"raid id-1 heal player-1","status":200}""",
            """{"voice_join":{"room":"proximity-vc-id-1","user":"player-1","remote":"address-1:port-1"}}""",
            """{"launcher_sign_in":{"name":"player-1","result":"signed_in"}}""",
            """{"raid":0,"event":{"raid_player_damage":"player player-1 hit by wasp 12 on Body with Blunt 4 (dominant Blunt)"}}""",
            """{"raid":0,"event":{"raid_admin":"players","arguments":[],"result":"player-1 player-1 Possessed at (1, 2, 3) yaw 4 | player-2 player-2 Possessed at (1, 2, 3) yaw 4"}}""",
            """{"player":"player-2","local_party":"id-1"}""",
        ], shared);
    }

    [Fact]
    public void An_account_keeps_its_made_up_name_when_it_is_renamed_but_not_when_the_new_name_is_taken()
    {
        Assert.Equal(
        [
            """{"host_admin":"account rename player-1 player-1","result":"Account player-1 renamed to player-1. Players see the new name after restarting the game."}""",
            """{"launcher_friends":{"name":"player-1","other":"player-2","action":"request"}}""",
            """{"host_admin":"account rename player-1 player-2","result":"An account named player-2 already exists."}""",
        ], SharedLog.Rewrite(
        [
            """{"host_admin":"account rename Kaltorak Velmira","result":"Account Kaltorak renamed to Velmira. Players see the new name after restarting the game."}""",
            """{"launcher_friends":{"name":"velmira","other":"Ostrogar","action":"request"}}""",
            """{"host_admin":"account rename Velmira Ostrogar","result":"An account named Ostrogar already exists."}""",
        ]));
    }

    [Fact]
    public void A_sign_in_and_the_console_lists_tell_which_name_belongs_to_which_id()
    {
        Assert.Equal(
        [
            """{"player":"player-1"}""",
            """{"game_sign_in":{"name":"player-1","user":"player-1","grant":"refresh_token"}}""",
            """{"player":"player-2"}""",
            """{"host_admin":"account list","result":"player-2  id player-2 | player-3  id player-3  banned"}""",
            """{"host_admin":"raid list","result":"id-1  slot 0  TheDam  players: player-2, player-3"}""",
        ], SharedLog.Rewrite(
        [
            """{"player":1234567890123456789}""",
            """{"game_sign_in":{"name":"Kaltorak","user":1234567890123456789,"grant":"refresh_token"}}""",
            """{"player":1111111111111111111}""",
            """{"host_admin":"account list","result":"Velmira  id 1111111111111111111 | Bez.Imienia  id 2222222222222222222  banned"}""",
            """{"host_admin":"raid list","result":"0a1b2c3d-1111-2222-3333-444455556666  slot 0  TheDam  players: Velmira, Bez.Imienia"}""",
        ]));
    }

    [Fact]
    public void What_is_wrong_with_a_players_data_is_told_in_full()
    {
        Assert.Equal(
        [
            """{"player_data":"unreadable","player":"player-1","problem":"Invalid item quantity: 500 of DA_Item_Gone in Backpack, at most 100"}""",
            """{"player_data":"unreadable","player":"player-1","problem":"Unknown unlock items: -1837396810, 1735689600"}""",
            """{"player_data":"unreadable","player":"player-1","problem":"The saved PlayerInventory has a member that is missing, unknown or of another kind at $.stash.containerAssetId"}""",
            """{"player_data":"set_aside","player":"player-1","items":["DA_Item_Gone"],"unlocks":[-1837396810],"stations":[1735689600],"offers":[-464533975]}""",
        ], SharedLog.Rewrite(
        [
            """{"player_data":"unreadable","player":1234567890123456789,"problem":"Invalid item quantity: 500 of DA_Item_Gone in Backpack, at most 100"}""",
            """{"player_data":"unreadable","player":1234567890123456789,"problem":"Unknown unlock items: -1837396810, 1735689600"}""",
            """{"player_data":"unreadable","player":1234567890123456789,"problem":"The saved PlayerInventory has a member that is missing, unknown or of another kind at $.stash.containerAssetId"}""",
            """{"player_data":"set_aside","player":1234567890123456789,"items":["DA_Item_Gone"],"unlocks":[-1837396810],"stations":[1735689600],"offers":[-464533975]}""",
        ]));
    }

    [Fact]
    public void A_party_log_tells_who_left_why_and_whose_request_was_refused()
    {
        Assert.Equal(
        [
            """{"local_party":"id-1","invited":"player-1","by":"player-2","delivered":false}""",
            """{"local_party":"id-1","left":"player-1","reason":"signed_in_again"}""",
            """{"response":"POST /v1/shared/social/party/v2/join","player":"player-1","status":403,"error":"local_party_invite_required"}""",
            """{"local_matchmaking":"started","player":"player-1","party":"id-2"}""",
        ], SharedLog.Rewrite(
        [
            """{"local_party":"0a1b2c3d-1111-2222-3333-444455556666","invited":1234567890123456789,"by":1111111111111111111,"delivered":false}""",
            """{"local_party":"0a1b2c3d-1111-2222-3333-444455556666","left":1234567890123456789,"reason":"signed_in_again"}""",
            """{"response":"POST /v1/shared/social/party/v2/join","player":1234567890123456789,"status":403,"error":"local_party_invite_required"}""",
            """{"local_matchmaking":"started","player":1234567890123456789,"party":"0a1b2c3d-9999-2222-3333-444455556666"}""",
        ]));
    }

    [Fact]
    public void A_slip_in_a_command_makes_no_player_of_a_word()
    {
        Assert.Equal(["""{"host_admin":"skills reset"}""", """{"result":"100 of 100, reset"}"""],
            SharedLog.Rewrite(["""{"host_admin":"skills reset"}""", """{"result":"100 of 100, reset"}"""]));
    }

    [Theory]
    [InlineData("""{"host_admin":"account onboarding Kaltorak off"}""", """{"host_admin":"account onboarding player-1 off"}""")]
    [InlineData("""{"host_admin":"account onboarding Kaltorak","result":"Account Kaltorak goes through the first start of a new account. Its inventory stays as it is."}""",
        """{"host_admin":"account onboarding player-1","result":"Account player-1 goes through the first start of a new account. Its inventory stays as it is."}""")]
    public void The_onboarding_command_is_readable_without_the_name_of_its_player(string logged, string shared)
    {
        Assert.Equal([shared], SharedLog.Rewrite([logged]));
    }

    [Fact]
    public void A_line_with_a_broken_text_is_hidden_and_the_others_are_not()
    {
        Assert.Equal([null, """{"status":200}"""], SharedLog.Rewrite(["""{"player":"\ud800"}""", """{"status":200}"""]));
    }

    [Theory]
    [InlineData("listening", "0.0.0.0:18080", "0.0.0.0:port-1")]
    [InlineData("public_origin", "http://play.example.net:18080", "http://address-1:port-1")]
    [InlineData("public_origin", "http://127.0.0.1:18080", "http://127.0.0.1:port-1")]
    [InlineData("endpoint", "[2001:db8::7]:50123", "address-1:port-1")]
    [InlineData("endpoint", "[::ffff:203.0.113.7]:50123", "address-1:port-1")]
    [InlineData("signalling", "ws://203.0.113.7:18080/ares/v1/voice", "ws://address-1:port-1")]
    [InlineData("bind", "::1", "::1")]
    [InlineData("configuration_file", @"C:\Users\Kaltorak\ares\ares-host.conf", "[folder]/ares-host.conf")]
    [InlineData("content", "/home/kaltorak/ares/content", "[folder]")]
    [InlineData("mongodb_database", "kaltorak_ares", "[hidden]")]
    [InlineData("raid_error", "Game data table /home/kaltorak/my data/player-downed.json is malformed", "Game data table [folder] data/player-downed.json is malformed")]
    [InlineData("raid_error", "No connection to db.example.net:27017 (203.0.113.7:27017)", "No connection to address-1:port-1 (address-2:port-1)")]
    [InlineData("raid_error", "No reply from http://[2001:db8::7]:18080/health", "No reply from http://address-1:port-1")]
    [InlineData("grant", "refresh_token", "refresh_token")]
    [InlineData("grant", "Kaltorak Main Street 1", "[hidden] Main [hidden] 1")]
    [InlineData("unknown_level", "player 1234567890123456789: /Temp/Game/Maps/Dam/LI_Walker_01 from /Game/Maps/Dam or Kaltorak", "player player-1: /Temp/Game/Maps/Dam/LI_Walker_01 from /Game/Maps/Dam or [hidden]")]
    [InlineData("version", "203.0.113.7", "[hidden]")]
    [InlineData("version", "Kaltorak", "[hidden]")]
    [InlineData("rich_presence", "J4n3 R2D2 a1b2c3d4 (at Kaltorak) (at Some.Body) ip203.0.113.7 203-0-113-7", "[hidden] (at [hidden]) (at [hidden]) [hidden]")]
    [InlineData("detail", "Wrong name (at Some.Body) of a packet", "Wrong name (at [hidden]) of a packet")]
    [InlineData("content_type", "application/x-www-form-urlencoded", "application/x-www-form-urlencoded")]
    [InlineData("path", "/v1/pioneer/stats/rounds-v2", "/v1/pioneer/stats/rounds-v2")]
    [InlineData("database_error", "command insert failed on kaltorak-pc for mail@example.net with eyJhbGciOi.eyJzdWIi.c2ln", "command [hidden] failed on [hidden] for [hidden] with [hidden]")]
    [InlineData("rich_presence", "#Status_Queue", "#Status_Queue")]
    [InlineData("rich_presence", "hello from Zoë", "hello from [hidden]")]
    [InlineData("error", "player_not_found", "player_not_found")]
    [InlineData("detail", "Trailing parameter bits (at RpcCodec.ReadParameters < PlayerChannels.Receive)", "Trailing parameter bits (at RpcCodec.ReadParameters < PlayerChannels.Receive)")]
    [InlineData("admin_command", "0a1b spawn-item Kaltorak DA_Item_Bandage 5", "[hidden] spawn-item player-1 DA_Item_Bandage 5")]
    [InlineData("admin_command", "0a1b god Kaltorak on", "[hidden] god player-1 on")]
    [InlineData("result", "Kaltor", "[hidden]")]
    [InlineData("version", "1.19.2.1-58105819", "1.19.2.1-58105819")]
    [InlineData("version", "dev", "dev")]
    [InlineData("commit", "9e6c9f4f5 of 2027-01-01", "9e6c9f4f5 of 2027-01-01")]
    [InlineData("commit", "unknown", "unknown")]
    [InlineData("commit", "9e6c9f4f5 of Kaltorak", "[hidden]")]
    [InlineData("raid_player_life", "player 1234567890123456789 downed Damage world 10.5 utc 2026-01-02T10:11:12.123Z", "player player-1 downed Damage world 10.5 utc 2026-01-02T10:11:12.123Z")]
    [InlineData("raid_loot_open", "open #4 BP_SocketContainer_Desk id X_UAID_0123456789ABCDEF0123456789ABCDEF_1234567890123456789/Mesh", "open #4 BP_SocketContainer_Desk id X_UAID_0123456789ABCDEF0123456789ABCDEF_1234567890123456789/Mesh")]
    public void Only_what_says_nothing_about_a_person_is_left_of_a_text(string field, string text, string shown)
    {
        Assert.Equal(new JsonObject { [field] = shown }.ToJsonString(s_relaxed), Assert.Single(SharedLog.Rewrite([new JsonObject { [field] = text }.ToJsonString()])));
    }

    [Fact]
    public void A_name_that_is_a_plain_word_is_hidden_where_people_write_and_left_where_only_the_server_does()
    {
        Assert.Equal(
        [
            """{"launcher_sign_in":{"name":"player-1"}}""",
            """{"host_admin":"inventory player-1 add player-1 5"}""",
            """{"raid_player_damage":"hit on Body with Blunt 4"}""",
        ], SharedLog.Rewrite(
        [
            """{"launcher_sign_in":{"name":"body"}}""",
            """{"host_admin":"inventory body add Body 5"}""",
            """{"raid_player_damage":"hit on Body with Blunt 4"}""",
        ]));
    }

    [Fact]
    public void Unknown_fields_are_left_out_and_counted_and_what_a_client_named_is_hidden()
    {
        Assert.Equal(
        [
            """{"status":200,"voice_join":{},"hidden_fields":2}""",
            """{"body_types":{"platform":"string","[hidden]":"string"},"undecoded_batch_operation":"[hidden]","players":3}""",
            """{"placeholder_classes":{"BP_Sock_C":2},"raid_bullet_call_hex":"[hidden]","game_port":"port-1"}""",
            """{"refused_quest_change":"accept","quest_request_body":"[hidden]"}""",
            null,
        ], SharedLog.Rewrite(
        [
            """{"status":200,"home_address":"Main Street 1","voice_join":{"shoe_size":44}}""",
            """{"body_types":{"platform":"string","kaltorak":"string","velmira":"string"},"undecoded_batch_operation":{"name":"Kaltorak"},"players":3}""",
            """{"placeholder_classes":{"BP_Sock_C":2},"raid_bullet_call_hex":"00ff","game_port":7777}""",
            """{"refused_quest_change":"accept","quest_request_body":{"kind":"Jane Doe","ids":[5]}}""",
            "ARES-Host: error: Kaltorak",
        ]));
    }

    [Fact]
    public void An_exception_keeps_its_types_and_places_but_not_its_messages_and_folders()
    {
        JsonObject logged = new()
        {
            ["exception"] = "System.InvalidOperationException: No seat for Kaltorak\n ---> System.IO.IOException: /home/kaltorak/x\n"
                + "   at Ares.Host.Seats.Take(String name) in /home/kaltorak/ares/Seats.cs:line 12\n   --- End of inner exception stack trace ---\n"
                + "   at Kaltorak.Own.Code()\n   at System.Threading.Tasks.Task.Run()",
        };

        JsonObject shared = JsonNode.Parse(Assert.Single(SharedLog.Rewrite([logged.ToJsonString()]))!)!.AsObject();
        Assert.Equal("System.InvalidOperationException\nSystem.IO.IOException\nat Ares.Host.Seats.Take(String name)\nat System.Threading.Tasks.Task.Run()", (string?)shared["exception"]);
    }

    [Fact]
    public void A_log_that_is_still_written_is_copied_beside_it_and_an_older_copy_replaced()
    {
        string path = Path.Combine(_directory, "host.log");
        string copy = Path.Combine(_directory, "host-shared.log");
        File.WriteAllText(copy, "older");
        using StreamWriter writer = new(path, append: true);
        writer.WriteLine("""Jan 02 10:11:12 kaltorak-pc ares[12]: {"launcher_sign_in":{"name":"Kaltorak"}}""");
        writer.WriteLine("Unhandled exception for Kaltorak");
        writer.Write("""{"player":12345""");
        writer.Flush();

        Assert.Equal(new SharedLogCopy(copy, 3, 2, 0, 1, 0), SharedLog.Create(path));
        Assert.Equal(["""{"launcher_sign_in":{"name":"player-1"}}""", """{"hidden_line":"not a log event"}""", """{"hidden_line":"not a log event"}"""], File.ReadAllLines(copy));
        Assert.Equal(2, Directory.GetFiles(_directory).Length);
    }

    [Fact]
    public void The_console_tells_where_the_copy_is_or_why_there_is_none()
    {
        string path = Path.Combine(_directory, "host.log");
        File.WriteAllText(path, """{"service":"ARES-Host"}""");
        Assert.Equal(Path.Combine(_directory, "host-shared.log"), (string?)HostCommands.CopySharedLog(path)["shared_log"]);

        File.WriteAllText(path, "Dear diary");
        Assert.Contains("not a log of ARES", (string?)HostCommands.CopySharedLog(path)["shared_log_failed"], StringComparison.Ordinal);
        Assert.NotNull(HostCommands.CopySharedLog(Path.Combine(_directory, "none.log"))["shared_log_failed"]);

        List<string> replies = [];
        new HostCommands(new JsonEventLog(TextWriter.Null)).All.Single(command => command.Name == HostCommands.ShareLog).Run(["share-log"], "share-log", replies.Add);
        Assert.Contains("log-file", Assert.Single(replies), StringComparison.Ordinal);
    }

    /// <summary>
    /// A field that is not in <see cref="SharedLogFields"/> is missing from every shared log. When this test fails, list the new
    /// field there under what it holds, or here if no log holds it.
    /// </summary>
    [Fact]
    public void Every_field_the_servers_log_is_known()
    {
        string root = FindSourceDirectory();
        string[] sources = [Path.Combine(root, "Host/src"), Path.Combine(root, "Raid/src"), Path.Combine(root, "Common/src")];
        SortedSet<string> unknown = [.. sources.SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(file => FieldPattern().Matches(File.ReadAllText(file))).Select(match => match.Groups["field"].Value)
            .Where(field => SharedLogFields.Of(field) is null && !s_notLogged.Contains(field))];
        Assert.Empty(unknown);
    }

    // The tests run from a folder below the source code, or below the folder that holds it when the build output is elsewhere.
    private static string FindSourceDirectory()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            string[] candidates = [directory.FullName, Path.Combine(directory.FullName, "ARES-Server")];
            if (candidates.FirstOrDefault(candidate => Directory.Exists(Path.Combine(candidate, "Host/src"))) is { } found)
            {
                return found;
            }
        }

        throw new DirectoryNotFoundException("Could not find the source code of ARES-Server");
    }

    [GeneratedRegex("""\["(?<field>[a-z_][a-z0-9_]*)"\] = |[Ll]og\??\.Write\("(?<field>[a-z_][a-z0-9_]*)", |EventName = "(?<field>[a-z_][a-z0-9_]*)";""")]
    private static partial Regex FieldPattern();
}
