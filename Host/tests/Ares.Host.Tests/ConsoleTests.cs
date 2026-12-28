using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Game.Identity;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Plugins;
using Ares.Common.GameData;
using Ares.Common.Logging;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Players;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Cosmetics;
using Microsoft.Extensions.Logging;

namespace Ares.Host.Tests;

public sealed class ConsoleTests
{
    [Theory]
    [InlineData("inv", "inventory")]
    [InlineData("INV", "inventory")]
    [InlineData("he", "help")]
    [InlineData("cl", "clear")]
    [InlineData("inventory tester a", "inventory tester add")]
    [InlineData("inventory tester im", "inventory tester import")]
    [InlineData("  INVENTORY  tester  a", "  INVENTORY  tester  add")]
    [InlineData("inventory tester import inv", "inventory tester import inv")]
    [InlineData("inventory tester c", "inventory tester cosmetics")]
    [InlineData("inventory tester cosmetics s", "inventory tester cosmetics starter")]
    [InlineData("inventory tester cosmetics A", "inventory tester cosmetics all")]
    [InlineData("unknown inv", "unknown inv")]
    [InlineData("raid l", "raid list")]
    [InlineData("raid 0a spawn-l", "raid 0a spawn-loot")]
    [InlineData("raid 0a desp", "raid 0a despawn-arcs")]
    [InlineData("raid 0a arc-k", "raid 0a arc-kill")]
    [InlineData("raid 0a arc-s", "raid 0a arc-shoot")]
    [InlineData("raid 0a spawn-arc w", "raid 0a spawn-arc wasp")]
    [InlineData("raid 0a g", "raid 0a god")]
    [InlineData("raid 0a god tester of", "raid 0a god tester off")]
    [InlineData("raid list sp", "raid list sp")]
    [InlineData("raid notanid sp", "raid notanid sp")]
    public void Completion_uses_the_command_context(string input, string expected)
    {
        using HostConsole console = new("plain", TextWriter.Null);
        Type(console, input);
        Key(console, ConsoleKey.Tab);
        Assert.Contains("> " + expected + "\e[0m", console.Render(120, 24), StringComparison.Ordinal);
    }

    [Fact]
    public void Command_completion_cycles_ambiguous_matches_and_preserves_the_remaining_arguments()
    {
        using HostConsole console = new("plain", TextWriter.Null);
        Type(console, "st");
        Key(console, ConsoleKey.Tab);
        Assert.Contains("> station\e[0m", console.Render(120, 24), StringComparison.Ordinal);
        Key(console, ConsoleKey.Tab);
        Assert.Contains("> status\e[0m", console.Render(120, 24), StringComparison.Ordinal);
        Key(console, ConsoleKey.Tab);
        Assert.Contains("> stop\e[0m", console.Render(120, 24), StringComparison.Ordinal);
        Key(console, ConsoleKey.Tab, shift: true);
        Assert.Contains("> status\e[0m", console.Render(120, 24), StringComparison.Ordinal);
        Key(console, ConsoleKey.Escape);
        Type(console, "invINVALID add augment");
        Key(console, ConsoleKey.Home, control: true);
        for (int i = 0; i < 3; i++)
        {
            Key(console, ConsoleKey.RightArrow);
        }

        Key(console, ConsoleKey.Tab);
        Assert.Contains("> inventory add augment\e[0m", console.Render(120, 24), StringComparison.Ordinal);
    }

    [Fact]
    public void Completion_can_build_a_command_then_subcommand_then_match_an_item()
    {
        using TestDatabase database = new();
        using HostConsole console = new("plain", TextWriter.Null);
        using PlayerRegistry players = AttachSynthetic(console, database);
        Type(console, "inv");
        Key(console, ConsoleKey.Tab);
        Type(console, " tester ");
        Key(console, ConsoleKey.Tab);
        Type(console, " augment");
        Key(console, ConsoleKey.Tab);
        Assert.Contains("> inventory tester add " + ItemTechnicalNames.CombatMk1 + "\e[0m", console.Render(120, 24), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("augment_")]
    [InlineData("AuGmEnT_")]
    public void Partial_name_completion_cycles_all_matching_items_and_excludes_unrelated_items(string query)
    {
        using TestDatabase database = new();
        using HostConsole console = new("plain", TextWriter.Null);
        using PlayerRegistry players = AttachSynthetic(console, database);
        Type(console, "inventory tester add " + query);
        string[] matches = [ItemTechnicalNames.CombatMk1, ItemTechnicalNames.LootingMk1, ItemTechnicalNames.TacticalMk1, ItemTechnicalNames.CombatMk1];
        foreach (string name in matches)
        {
            Key(console, ConsoleKey.Tab);
            Assert.Contains("> inventory tester add " + name, console.Render(120, 24), StringComparison.Ordinal);
        }

        Key(console, ConsoleKey.Tab, shift: true);
        Assert.Contains("> inventory tester add " + ItemTechnicalNames.TacticalMk1, console.Render(120, 24), StringComparison.Ordinal);
    }

    [Fact]
    public void Spawn_item_completes_item_technical_names()
    {
        using TestDatabase database = new();
        using HostConsole console = new("plain", TextWriter.Null);
        using PlayerRegistry players = AttachSynthetic(console, database);
        Type(console, "raid 0a spawn-item tester " + ItemTechnicalNames.HeavyAmmo[..^2].ToLowerInvariant());
        Key(console, ConsoleKey.Tab);
        Assert.Contains("> raid 0a spawn-item tester " + ItemTechnicalNames.HeavyAmmo + "\e[0m", console.Render(120, 24), StringComparison.Ordinal);
    }

    [Fact]
    public void Item_name_completion_extends_the_common_prefix_then_cycles_in_both_directions()
    {
        using TestDatabase database = new();
        using HostConsole console = new("plain", TextWriter.Null);
        using PlayerRegistry players = AttachSynthetic(console, database);
        Type(console, "inventory tester add da_item_aug");
        Key(console, ConsoleKey.Tab);
        Assert.Contains("> inventory tester add DA_Item_Augment_", console.Render(120, 24), StringComparison.Ordinal);
        Key(console, ConsoleKey.Tab);
        Assert.Contains("> inventory tester add " + ItemTechnicalNames.CombatMk1, console.Render(120, 24), StringComparison.Ordinal);
        Key(console, ConsoleKey.Tab);
        Assert.Contains("> inventory tester add " + ItemTechnicalNames.LootingMk1, console.Render(120, 24), StringComparison.Ordinal);
        Key(console, ConsoleKey.Tab, shift: true);
        Assert.Contains("> inventory tester add " + ItemTechnicalNames.CombatMk1, console.Render(120, 24), StringComparison.Ordinal);
        Key(console, ConsoleKey.Tab, shift: true);
        Assert.Contains("> inventory tester add " + ItemTechnicalNames.TacticalMk1, console.Render(120, 24), StringComparison.Ordinal);
    }

    [Fact]
    public void Completion_replaces_the_whole_name_at_the_cursor_and_resets_after_editing()
    {
        using TestDatabase database = new();
        using HostConsole console = new("plain", TextWriter.Null);
        using PlayerRegistry players = AttachSynthetic(console, database);
        Type(console, "inventory tester add da_item_augment_combINVALID suffix");
        Key(console, ConsoleKey.Home, control: true);
        for (int i = 0; i < "inventory tester add da_item_augment_comb".Length; i++)
        {
            Key(console, ConsoleKey.RightArrow);
        }

        Key(console, ConsoleKey.Tab);
        Assert.Contains("> inventory tester add " + ItemTechnicalNames.CombatMk1 + " suffix", console.Render(120, 24), StringComparison.Ordinal);
        Key(console, ConsoleKey.Escape);
        Type(console, "inventory tester add no_match");
        Key(console, ConsoleKey.Tab);
        Assert.Contains("> inventory tester add no_match", console.Render(120, 24), StringComparison.Ordinal);
    }

    [Fact]
    public void Completing_an_item_name_does_not_add_it_until_the_command_is_submitted()
    {
        using TestDatabase database = new();
        InventoryStore inventory = new(database.Store, TestDatabase.UserId, TestCatalog.Real);
        inventory.InitializeLayout(DateTimeOffset.UnixEpoch);
        using HostConsole console = new("plain", TextWriter.Null);
        using PlayerRegistry players = Attach(console, database);
        Type(console, "inventory tester add combat");
        Key(console, ConsoleKey.Tab);
        Assert.Single(inventory.Inventory.Stash.Items);
        Key(console, ConsoleKey.Enter);
        Assert.Contains(new InventoryStore(database.Store, TestDatabase.UserId, TestCatalog.Real).Inventory.Stash.Items, item => item.Type == ItemTechnicalNames.CombatMk1);
    }

    [Fact]
    public void Cosmetic_grants_own_the_item_once_with_default_choices_and_complete_by_name()
    {
        using TestDatabase database = new();
        InventoryStore inventory = new(database.Store, TestDatabase.UserId, TestCatalog.Real);
        inventory.InitializeLayout(DateTimeOffset.UnixEpoch);
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        using PlayerRegistry players = Attach(console, database);
        CosmeticCatalog cosmetics = TestCatalog.Data.Cosmetics;
        CosmeticItem enforcer = cosmetics.ByName["DA_OI_Outfit_Enforcer"];
        long colour = cosmetics.ByName["DA_OI_Outfit_Recruit_Color_White"].AssetId;

        console.ExecuteCommand("inventory tester add DA_OI_Outfit_Enforcer", () => { });
        string saved = database.InventoryJson;
        console.ExecuteCommand("inventory tester add DA_OI_Outfit_Enforcer", () => { });
        Assert.Equal(saved, database.InventoryJson);
        console.ExecuteCommand("inventory tester add DA_OI_Outfit_Recruit_Color_White", () => { });
        console.ExecuteCommand("inventory tester add DA_OI_Outfit_Recruit_Color_White 2", () => { });
        Type(console, "inventory tester add DA_OI_Outfit_Enforc");
        Key(console, ConsoleKey.Tab);

        PlayerCosmetics owned = inventory.Inventory.Cosmetics!;
        Assert.Single(owned.Owned, asset => asset == enforcer.AssetId);
        Assert.Single(owned.Owned, asset => asset == colour);
        Assert.All(enforcer.Children, slot => Assert.Equal(cosmetics.Get(slot).DefaultChild, owned.Equipped[slot]));
        InventoryItem branch = inventory.Snapshot.Items.Single(item => item.GameAssetId == enforcer.AssetId);
        Assert.Equal(enforcer.Children.Count, branch.Slots.Count);
        Assert.Contains("Added 1 x DA_OI_Outfit_Enforcer.", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Inventory add rejected: Invalid item quantity", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("> inventory tester add DA_OI_Outfit_Enforcer", console.Render(120, 24), StringComparison.Ordinal);
    }

    [Fact]
    public void Cosmetics_complete_and_grant_by_their_in_game_name_and_ambiguous_names_list_the_matches()
    {
        using TestDatabase database = new();
        InventoryStore inventory = new(database.Store, TestDatabase.UserId, TestCatalog.Real);
        inventory.InitializeLayout(DateTimeOffset.UnixEpoch);
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        using PlayerRegistry players = Attach(console, database);
        CosmeticCatalog cosmetics = TestCatalog.Data.Cosmetics;

        Type(console, "inventory tester add nessu");
        Key(console, ConsoleKey.Tab);
        string frame = console.Render(120, 24);
        Assert.Contains("> inventory tester add DA_OI_Outfit_Bandit\e[0m", frame, StringComparison.Ordinal);
        Assert.Contains("Tab 1/1 | DA_OI_Outfit_Bandit: Nessuno", frame, StringComparison.Ordinal);
        Key(console, ConsoleKey.Escape);
        Type(console, "inventory tester add DA_OI_Outfit_Butter");
        Key(console, ConsoleKey.Tab);
        Assert.Contains("> inventory tester add DA_OI_Outfit_Buttero\e[0m", console.Render(120, 24), StringComparison.Ordinal);
        Key(console, ConsoleKey.Tab);
        Assert.Matches(@"Tab 1/\d+ \| DA_OI_Outfit_Buttero: Dead Eye", console.Render(120, 24));

        console.ExecuteCommand("inventory tester add dead eye", () => { });
        string saved = database.InventoryJson;
        console.ExecuteCommand("inventory tester add White", () => { });

        Assert.Contains(cosmetics.ByName["DA_OI_Outfit_Buttero"].AssetId, inventory.Inventory.Cosmetics!.Owned);
        Assert.Contains("Added 1 x DA_OI_Outfit_Buttero.", output.ToString(), StringComparison.Ordinal);
        int whites = cosmetics.All.Count(item => item.Kind is CosmeticKind.Part or CosmeticKind.Skin && item.DisplayName == "White");
        Assert.Contains($"White names {whites} items: DA_OI_", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Use its technical name.", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(saved, database.InventoryJson);
    }

    [Fact]
    public void Items_complete_and_add_by_their_in_game_name_with_a_quantity()
    {
        using TestDatabase database = new();
        InventoryStore inventory = new(database.Store, TestDatabase.UserId, TestCatalog.Real);
        inventory.InitializeLayout(DateTimeOffset.UnixEpoch);
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        using PlayerRegistry players = Attach(console, database);
        long shot = TestCatalog.Definitions.AssetIds["DA_Item_AdrenalinShot"];

        Type(console, "inventory tester add aline");
        Key(console, ConsoleKey.Tab);
        string frame = console.Render(120, 24);
        Assert.Contains("> inventory tester add DA_Item_AdrenalinShot\e[0m", frame, StringComparison.Ordinal);
        Assert.Contains("Tab 1/1 | DA_Item_AdrenalinShot: Adrenaline Shot", frame, StringComparison.Ordinal);

        console.ExecuteCommand("inventory tester add adrenaline shot 3", () => { });
        console.ExecuteCommand("inventory tester add Adrenaline Shot", () => { });
        string saved = database.InventoryJson;
        console.ExecuteCommand("inventory tester add No Such Item 2", () => { });

        Assert.Equal(4, inventory.Snapshot.Items.Where(item => item.GameAssetId == shot).Sum(item => item.Amount));
        Assert.Contains("Added 3 x DA_Item_AdrenalinShot.", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Added 1 x DA_Item_AdrenalinShot.", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("No item is named No Such Item.", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(saved, database.InventoryJson);
    }

    [Fact]
    public void Cosmetic_sets_grant_each_missing_item_once_in_one_save_and_keep_the_look()
    {
        using TestDatabase database = new();
        InventoryStore inventory = new(database.Store, TestDatabase.UserId, TestCatalog.Real);
        inventory.InitializeLayout(DateTimeOffset.UnixEpoch);
        PlayerInventory initial = inventory.Inventory;
        inventory.Import(initial with { Cosmetics = new PlayerCosmetics([], new Dictionary<long, long>()) }, initial.Revision);
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        using PlayerRegistry players = Attach(console, database);
        CosmeticCatalog cosmetics = TestCatalog.Data.Cosmetics;
        IReadOnlyList<long> starter = TestCatalog.Content.CosmeticSeed(TestCatalog.Data).Owned;
        int grantable = TestCatalog.Real.CosmeticNames.Count;
        PlayerAppearance look = inventory.Appearance();
        long revision = inventory.Inventory.Revision;

        console.ExecuteCommand("inventory tester cosmetics starter", () => { });
        PlayerCosmetics owned = inventory.Inventory.Cosmetics!;
        Assert.Equal(starter, owned.Owned);
        Assert.Equal(revision + 1, inventory.Inventory.Revision);
        Assert.All(starter.Select(cosmetics.Get).SelectMany(item => item.Children), slot => Assert.Equal(cosmetics.Get(slot).DefaultChild, owned.Equipped[slot]));
        Assert.Equal(look, inventory.Appearance());
        Assert.Contains($"Granted {starter.Count} cosmetics (0 already owned).", output.ToString(), StringComparison.Ordinal);

        console.ExecuteCommand("inventory tester cosmetics ALL", () => { });
        owned = inventory.Inventory.Cosmetics!;
        Assert.Equal(grantable, owned.Owned.Count);
        Assert.Equal(grantable, owned.Owned.Distinct().Count());
        Assert.Equal(starter, owned.Owned.Take(starter.Count));
        Assert.Equal(revision + 2, inventory.Inventory.Revision);
        Assert.All(owned.Owned.Select(cosmetics.Get).SelectMany(item => item.Children), slot => Assert.True(owned.Equipped.ContainsKey(slot)));
        Assert.Equal(look, inventory.Appearance());
        Assert.Contains($"Granted {grantable - starter.Count} cosmetics ({starter.Count} already owned).", output.ToString(), StringComparison.Ordinal);

        string saved = database.InventoryJson;
        console.ExecuteCommand("inventory tester cosmetics all", () => { });
        console.ExecuteCommand("inventory tester cosmetics starter", () => { });
        Assert.Equal(saved, database.InventoryJson);
        Assert.Contains($"Granted 0 cosmetics ({grantable} already owned).", output.ToString(), StringComparison.Ordinal);
        Assert.Contains($"Granted 0 cosmetics ({starter.Count} already owned).", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Cosmetics_are_granted_while_a_raid_holds_the_inventory_and_unknown_sets_and_stash_items_are_refused()
    {
        using TestDatabase database = new();
        InventoryStore inventory = new(database.Store, TestDatabase.UserId, TestCatalog.Real);
        inventory.InitializeLayout(DateTimeOffset.UnixEpoch);
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        using PlayerRegistry players = Attach(console, database);
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = inventory.Reserve(ticket);
        PlayerAppearance look = inventory.Appearance();
        string skin = TestCatalog.Real.CosmeticNames.First(name => !inventory.Inventory.Cosmetics!.Owned.Contains(TestCatalog.Data.Cosmetics.ByName[name].AssetId));

        console.ExecuteCommand($"inventory tester add {skin}", () => { });
        console.ExecuteCommand("inventory tester cosmetics all", () => { });
        string saved = database.InventoryJson;
        console.ExecuteCommand($"inventory tester add {ItemTechnicalNames.CombatMk1}", () => { });
        console.ExecuteCommand("inventory tester cosmetics", () => { });
        console.ExecuteCommand("inventory tester cosmetics everything", () => { });
        console.ExecuteCommand("inventory tester cosmetics all extra", () => { });

        Assert.Equal(saved, database.InventoryJson);
        Assert.Equal(TestCatalog.Real.CosmeticNames.Count, inventory.Inventory.Cosmetics!.Owned.Count);
        Assert.Equal(look, inventory.Appearance());
        Assert.Equal(ticket, inventory.ReservedTicketId);
        Assert.True(InventorySnapshots.Same(loadout, inventory.Reserve(ticket)));
        Assert.Contains($"Added 1 x {skin}.", output.ToString(), StringComparison.Ordinal);
        Assert.Contains($"Granted {TestCatalog.Real.CosmeticNames.Count - inventory.Catalog.CosmeticRules.Seed.Owned.Count - 1} cosmetics", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Inventory add rejected: The inventory is reserved for a raid", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(3, output.ToString().Split("Use inventory <account> cosmetics starter|all").Length - 1);
    }

    [Fact]
    public void Quantity_grants_add_one_ammo_stack_and_reject_invalid_commands_without_writes()
    {
        using TestDatabase database = new();
        InventoryStore inventory = new(database.Store, TestDatabase.UserId, TestCatalog.Real);
        inventory.InitializeLayout(DateTimeOffset.UnixEpoch);
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        using PlayerRegistry players = Attach(console, database);
        console.ExecuteCommand("inventory tester add " + ItemTechnicalNames.HeavyAmmo + " 60", () => { });
        Assert.Equal(60, inventory.Inventory.Stash.Items.Single(item => item.Type == ItemTechnicalNames.HeavyAmmo).Quantity);
        string saved = database.InventoryJson;
        foreach (string arguments in new[] { "0", "61", "-1", "abc", "9223372036854775808", "60 extra" })
        {
            console.ExecuteCommand("inventory tester add " + ItemTechnicalNames.HeavyAmmo + " " + arguments, () => { });
            Assert.Equal(saved, database.InventoryJson);
        }

        console.ExecuteCommand("inventory tester add " + ItemTechnicalNames.FerroI, () => { });
        Assert.Single(inventory.Inventory.Stash.Items, item => item.Type == ItemTechnicalNames.FerroI);
        Assert.Contains("Inventory add rejected:", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Inventory_import_reads_the_operator_file_and_survives_a_restart()
    {
        using TestDatabase database = new();
        string directory = database.Directory;
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "Empty Inventory.json");
            File.WriteAllText(path, JsonSerializer.Serialize(PlayerInventory.Empty, InventoryStore.SerializationOptions));
            using StringWriter output = new();
            using HostConsole console = new("plain", output);
            using PlayerRegistry players = AttachSynthetic(console, database);
            console.ExecuteCommand($"inventory tester import \"{path}\"", () => { });
            console.ExecuteCommand("inventory tester", () => { });

            Assert.Equal(2, new InventoryStore(database.Store, TestDatabase.UserId, players.Catalog).Snapshot.Revision);
            Assert.Contains("Imported 0 items at revision 2", output.ToString(), StringComparison.Ordinal);
            Assert.Contains("Reserved ticket: none", output.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Readable_logs_keep_event_fields_and_escape_terminal_controls()
    {
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        console.Log.Write(new JsonObject { ["player_phase"] = "Ready", ["detail"] = "bad\e[2J\nline" });

        string text = output.ToString();
        Assert.Contains("INFO", text, StringComparison.Ordinal);
        Assert.Contains("player phase: Ready", text, StringComparison.Ordinal);
        Assert.Contains(@"detail: bad\u001b[2J\u000aline", text, StringComparison.Ordinal);
        Assert.DoesNotContain('\e', text);
    }

    [Fact]
    public void Json_mode_preserves_machine_readable_events()
    {
        using StringWriter output = new();
        using HostConsole console = new("json", output);
        console.Log.Write(new JsonObject { ["player_phase"] = "Ready", ["count"] = 2 });

        JsonObject value = JsonNode.Parse(output.ToString())!.AsObject();
        Assert.Equal("Ready", value["player_phase"]!.GetValue<string>());
        Assert.Equal(2, value["count"]!.GetValue<int>());
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("json")]
    public void File_logs_append_and_flush_json_independently_of_console_output(string mode)
    {
        string directory = Path.Combine(Path.GetTempPath(), $"ares-console-{Guid.NewGuid():N}");
        string path = Path.Combine(directory, "nested", "server.log");
        try
        {
            using (HostConsole first = new(mode, TextWriter.Null, path))
            {
                first.Log.Write("run", 1);
            }

            using StringWriter output = new();
            using HostConsole console = new(mode, output, path);
            console.Log.Write("run", 2);
            console.CreateLogger("Test").LogWarning("persisted warning");
            console.ExecuteCommand("help", () => { });

            using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using StreamReader reader = new(file);
            string[] lines = reader.ReadToEnd().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(3, lines.Length);
            Assert.Equal(1, JsonNode.Parse(lines[0])!["run"]!.GetValue<int>());
            Assert.Equal(2, JsonNode.Parse(lines[1])!["run"]!.GetValue<int>());
            Assert.Equal("persisted warning", JsonNode.Parse(lines[2])!["message"]!.GetValue<string>());
            Assert.DoesNotContain('\e', string.Join("", lines));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Events_are_errors_only_when_an_error_field_has_a_value()
    {
        using StringWriter succeeded = new();
        using (HostConsole console = new("plain", succeeded))
        {
            console.Log.Write(new JsonObject { ["admin_command"] = "x despawn-arcs", ["status"] = 200, ["error"] = null });
        }

        using StringWriter failed = new();
        using (HostConsole console = new("plain", failed))
        {
            console.Log.Write(new JsonObject { ["admin_command"] = "x despawn-arcs", ["status"] = 400, ["error"] = "invalid_admin_command" });
        }

        Assert.Contains("INFO", succeeded.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", succeeded.ToString(), StringComparison.Ordinal);
        Assert.Contains("ERROR", failed.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Framework_warnings_use_the_same_log_and_low_levels_are_ignored()
    {
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        ILogger logger = console.CreateLogger("Test");
        logger.LogInformation("not displayed");
        logger.LogWarning("visible warning");

        Assert.Contains("WARNING", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("visible warning", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("not displayed", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Logs_do_not_overwrite_a_partially_edited_command()
    {
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        Type(console, "sttus");
        Key(console, ConsoleKey.Home, control: true);
        Key(console, ConsoleKey.RightArrow);
        Key(console, ConsoleKey.RightArrow);
        Type(console, "a");
        for (int index = 0; index < 1100; index++)
        {
            console.Log.Write("tick", index);
        }

        string frame = console.Render(80, 24);
        Assert.Contains("> status", frame, StringComparison.Ordinal);
        Assert.Contains("tick: 1099", frame, StringComparison.Ordinal);
        Assert.Contains("\e[24;6H", frame, StringComparison.Ordinal);
    }

    [Fact]
    public void History_preserves_the_unsubmitted_draft_and_escape_clears_it()
    {
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        Type(console, "help");
        Key(console, ConsoleKey.Enter);
        Type(console, "draft");
        Key(console, ConsoleKey.UpArrow);
        Assert.Contains("> help", console.Render(80, 24), StringComparison.Ordinal);
        Key(console, ConsoleKey.DownArrow);
        Assert.Contains("> draft", console.Render(80, 24), StringComparison.Ordinal);
        Key(console, ConsoleKey.Escape);
        Assert.DoesNotContain("draft", console.Render(80, 24), StringComparison.Ordinal);
    }

    [Fact]
    public void Home_and_end_page_logs_while_preserving_command_input()
    {
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        for (int index = 0; index < 50; index++)
        {
            console.Log.Write("tick", index);
        }

        Type(console, "draft");
        Key(console, ConsoleKey.Home);
        string paused = console.Render(80, 24);
        Assert.Contains("PAUSED", paused, StringComparison.Ordinal);
        Assert.DoesNotContain("tick: 49", paused, StringComparison.Ordinal);
        Key(console, ConsoleKey.Home);
        console.Render(80, 24);
        console.Log.Write("tick", 50);
        Assert.DoesNotContain("tick: 50", console.Render(80, 24), StringComparison.Ordinal);
        Key(console, ConsoleKey.End);
        Assert.Contains("PAUSED", console.Render(80, 24), StringComparison.Ordinal);
        Key(console, ConsoleKey.End);
        Assert.Contains("tick: 50", console.Render(80, 24), StringComparison.Ordinal);
        Type(console, "x");
        Assert.Contains("> draftx", console.Render(80, 24), StringComparison.Ordinal);
        Key(console, ConsoleKey.Home, control: true);
        Type(console, "y");
        Key(console, ConsoleKey.End, control: true);
        Type(console, "z");
        Assert.Contains("> ydraftxz", console.Render(80, 24), StringComparison.Ordinal);
    }

    [Fact]
    public void Commands_report_status_reject_unknown_input_and_stop_only_on_request()
    {
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        bool stopped = false;
        console.Log.Write("listening", "127.0.0.1:1234");
        console.ExecuteCommand("status", () => stopped = true);
        console.ExecuteCommand("unsupported", () => stopped = true);
        Assert.False(stopped);
        Assert.Contains("listening: 127.0.0.1:1234", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Unknown command", output.ToString(), StringComparison.Ordinal);
        console.ExecuteCommand(" stop ", () => stopped = true);
        Assert.True(stopped);
        console.ExecuteCommand("clear", () => { });
        Assert.DoesNotContain("unsupported", console.Render(80, 24), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(10, 3)]
    [InlineData(40, 12)]
    [InlineData(120, 40)]
    public void Long_commands_and_logs_fit_after_a_resize(int width, int height)
    {
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        Type(console, new string('x', 600));
        console.Log.Write("detail", new string('y', 500));
        string frame = console.Render(width, height);
        Assert.Contains($"\e[{height};", frame, StringComparison.Ordinal);
        Assert.Equal(height - 1, frame.Split("\r\n").Length - 1);
    }

    [Fact]
    public async Task Concurrent_events_remain_complete_and_input_remains_editable()
    {
        await using StringWriter output = new();
        using HostConsole console = new("plain", output);
        Task[] workers = new Task[4];
        for (int worker = 0; worker < workers.Length; worker++)
        {
            workers[worker] = WriteEvents(console, worker);
        }

        await Task.WhenAll(workers);
        Type(console, "help");
        Assert.Equal(400, output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Contains("> help", console.Render(80, 24), StringComparison.Ordinal);
    }

    private static Task WriteEvents(HostConsole console, int worker)
    {
        return Task.Run(() =>
        {
            for (int index = 0; index < 100; index++)
            {
                console.Log.Write(new JsonObject { ["worker"] = worker, ["index"] = index });
            }
        });
    }

    [Fact]
    public void Account_commands_manage_accounts_and_keep_passwords_out_of_the_log_and_history()
    {
        using TestDatabase database = new();
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        using PlayerRegistry players = AttachSynthetic(console, database);
        Type(console, "account create Alice secret-password");
        Key(console, ConsoleKey.Enter);
        console.ExecuteCommand("account create alice other-password", () => { });
        console.ExecuteCommand("account create x secret-password", () => { });
        console.ExecuteCommand("account create Bob short", () => { });
        console.ExecuteCommand("account ban alice", () => { });
        console.ExecuteCommand("account list", () => { });
        string log = output.ToString();
        Assert.Contains("Account Alice created.", log, StringComparison.Ordinal);
        Assert.Contains("An account named alice already exists.", log, StringComparison.Ordinal);
        Assert.Contains("Account names are", log, StringComparison.Ordinal);
        Assert.Contains("Passwords are", log, StringComparison.Ordinal);
        Assert.Contains("Alice  id ", log, StringComparison.Ordinal);
        Assert.Contains("  banned", log, StringComparison.Ordinal);
        Assert.Contains("2 account(s).", log, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-password", log, StringComparison.Ordinal);
        Assert.DoesNotContain("other-password", log, StringComparison.Ordinal);
        Assert.Contains("> account create Alice ********", log, StringComparison.Ordinal);
        Key(console, ConsoleKey.UpArrow);
        Assert.DoesNotContain("secret-password", console.Render(120, 24), StringComparison.Ordinal);

        console.ExecuteCommand("account delete ALICE", () => { });
        Assert.Contains("Account Alice and its player data deleted.", output.ToString(), StringComparison.Ordinal);
        Assert.Single(new AccountDirectory(database.Store, TimeProvider.System).List());
    }

    [Fact]
    public void Plugins_are_listed_in_load_order_with_the_ones_that_are_off()
    {
        using TestDatabase database = new();
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        using PlayerRegistry players = AttachSynthetic(console, database);
        console.ExecuteCommand("plugins", () => { });
        Assert.Contains("No plugins are installed.", output.ToString(), StringComparison.Ordinal);

        InstalledPlugin[] on = [new(new PluginManifest("zebra", "First", "1.2"), ""), new(new PluginManifest("apple", "Second", "3"), "")];
        console.Attach(new HostServices(new AccountDirectory(database.Store, TimeProvider.System), players, null, Plugins: new InstalledPlugins(on, ["pear"]),
            RaidPatches: new Dictionary<string, string> { ["zebra"] = "Some.Method" }));
        console.ExecuteCommand("plugins", () => { });

        Assert.Matches(@"(?s)2 plugin\(s\) loaded, 1 off:.*zebra: First 1\.2.*changes in raids: Some\.Method.*apple: Second 3.*pear: off", output.ToString());
    }

    // Attaches Host services that serve the real catalogue (a real-data test).
    private static PlayerRegistry Attach(HostConsole console, TestDatabase database) => Attach(console, database, TestCatalog.Real);

    // Attaches Host services that serve the synthetic catalogue, for tests that need no real items.
    private static PlayerRegistry AttachSynthetic(HostConsole console, TestDatabase database) =>
        Attach(console, database, SyntheticHost.Catalog(Path.Combine(database.Directory, "content")));

    private static PlayerRegistry Attach(HostConsole console, TestDatabase database, InventoryCatalog catalog)
    {
        AccountDirectory accounts = new(database.Store, TimeProvider.System);
        PlayerRegistry players = new(database.Store, accounts, catalog, new RaidScenarios([]), null, new JsonEventLog(TextWriter.Null), TimeProvider.System);
        console.Attach(new HostServices(accounts, players, null));
        return players;
    }

    private static void Type(HostConsole console, string text)
    {
        foreach (char character in text)
        {
            console.HandleKey(new ConsoleKeyInfo(character, ConsoleKey.NoName, false, false, false), () => { }, 24);
        }
    }

    private static void Key(HostConsole console, ConsoleKey key, bool control = false, bool shift = false)
    {
        console.HandleKey(new ConsoleKeyInfo('\0', key, shift, false, control), () => { }, 24);
    }
}
