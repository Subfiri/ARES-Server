using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Control;
using Ares.Common.Game.Enemies;
using Ares.Common.Game.Plugins;
using Ares.Common.Logging;
using Ares.Common.Terminal;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Persistence;
using Ares.Host.Services.Players;
using Ares.Host.Services.Plugins;
using Ares.Host.Services.Social;
using Ares.Host.Services.Voice;
using Ares.Structs.Game.Enemies;

namespace Ares.Host;

/// <summary>The services the Host console commands act on, available once Host is built.</summary>
/// <param name="Accounts">Account directory.</param>
/// <param name="Players">Player registry.</param>
/// <param name="Raids">Running raids; null when matchmaking starts none.</param>
/// <param name="MenuInventorySync">Whether clients at the main menu fetch their inventory again every 15 seconds.</param>
/// <param name="ArcSpawners">The ARC spawners of each scenario's map, by scenario name, which the console completes.</param>
/// <param name="ArcParts">The bone names of the ARCs' parts, which the console completes.</param>
/// <param name="Social">Friends; null where the friend command is unavailable.</param>
/// <param name="Voice">Host's voice server; null when voice chat is off.</param>
/// <param name="Invites">One-time registration invites; null where the invite command is unavailable.</param>
/// <param name="Plugins">The operator's plugins, which the console lists.</param>
/// <param name="PluginCommands">The commands of the plugins, which come after ARES's own.</param>
/// <param name="RaidPatches">The methods each plugin patches in raids, by its id, which the console lists.</param>
internal sealed record HostServices(AccountDirectory Accounts, PlayerRegistry Players, RaidFleet? Raids, bool MenuInventorySync = false,
    IReadOnlyDictionary<string, IReadOnlyList<ArcSpawner>>? ArcSpawners = null, IReadOnlyList<string>? ArcParts = null, SocialService? Social = null, VoiceServer? Voice = null,
    InviteDirectory? Invites = null, InstalledPlugins? Plugins = null, IReadOnlyList<PluginCommand>? PluginCommands = null, IReadOnlyDictionary<string, string>? RaidPatches = null);

/// <summary>A raid's reply to an admin command Host forwarded to it.</summary>
/// <param name="StatusCode">HTTP status code of the raid's answer.</param>
/// <param name="Reply">The raid's reply.</param>
internal sealed record RaidAnswer(int StatusCode, AdminReply Reply);

/// <summary>The Host console's commands: account, inventory and raid administration.</summary>
/// <param name="log">Event log, for raid replies that arrive later.</param>
internal sealed partial class HostCommands(JsonEventLog log)
{
    private const string ListRaids = "list";
    private const int MaxListedMatches = 20;
    private const string ModsFlag = "--mods";
    private static readonly string[] s_accountCommands = ["list", "create", "password", "rename", "ban", "unban", "delete", OnboardingCommand];
    private static readonly string[] s_inventoryCommands = ["add", "cosmetics", SkinsCommand, StencilsCommand, EmotesCommand, "import"];
    private static readonly string[] s_cosmeticSets = ["starter", "all"];

    // The raid replies the current caller waits for (see CollectForwards); unset for console input.
    private readonly AsyncLocal<List<Task<RaidAnswer?>>?> _forwards = new();

    /// <summary>The services, once attached; commands that need them say so until then.</summary>
    internal HostServices? Services { get; set; }

    /// <summary>The commands, in help order.</summary>
    internal IReadOnlyList<ConsoleCommand> All =>
    [
        new("account",
        [
            "account list  List accounts",
            "account create <name> <password>  Create an account",
            "account password <name> <password>  Set a new password",
            "account rename <name> <new-name>  Rename an account (also its in-game name)",
            "account ban <name> / account unban <name>  Block or allow sign-in",
            "account delete <name>  Delete an account and all its player data",
            "account onboarding <name>  Send a player through the first start of a new account again: settings, videos, onboarding raid and character creator; the inventory stays",
            "account onboarding <name> off  Count the whole first start as done, as for every other account",
        ], (words, _, reply) => RunGuarded("Account command", reply, services => Account(services, words, reply)),
            Complete: preceding => preceding switch
            {
                [_] => s_accountCommands,
                [_, { } subcommand, _] when subcommand.Equals(OnboardingCommand, StringComparison.OrdinalIgnoreCase) => [OnboardingOff],
                _ => [],
            }),
        new("inventory",
        [
            "inventory <account>  Show stored items and the loadout reservation",
            "inventory <account> import <path>  Replace an idle inventory from a JSON file",
            "inventory <account> add <technical-name> [quantity] [--mods <mod1,mod2,...>]  Add one supported stack to the stash (currencies: to the wallet; cosmetics: owned once; workshop stations: to the workshop; Scrappy's levels: become his; optional --mods installs mods on a weapon)",
            "inventory <account> add <in-game name> [quantity] [--mods <mod1,mod2,...>]  The same for the one item, cosmetic part or skin the game shows with that name (ignoring case)",
            "inventory <account> cosmetics starter|all  Own every cosmetic a new account starts with, or every cosmetic part and skin (the look stays)",
            $"inventory <account> {SkinsCommand} <name>|{EverySkin}  Learn one weapon skin or every one, without its stencil (putting it on still costs Stencil Parts)",
            $"inventory <account> {StencilsCommand} <name>|{EverySkin}  Put the stencil of one weapon skin, or of every one, in the stash",
            $"inventory <account> {EmotesCommand} <name>|{EveryEmote}  Own one emote or every one (the player picks those for the raid in the menu)",
        ], (words, line, reply) => RunGuarded("Inventory command", reply, services => Inventory(services, words, line, reply)), MinimumWords: 2,
            Complete: preceding => preceding switch
            {
                [_, _] => s_inventoryCommands,
                [_, _, var subcommand] when subcommand.Equals("add", StringComparison.OrdinalIgnoreCase) => Services is { } services ? [.. services.Players.Catalog.ItemNames, .. services.Players.Catalog.StationNames, .. services.Players.Catalog.ScrappyNames, .. services.Players.Catalog.CosmeticNames] : [],
                [_, _, var subcommand] when subcommand.Equals("cosmetics", StringComparison.OrdinalIgnoreCase) => s_cosmeticSets,
                [_, _, var subcommand] when subcommand.ToLowerInvariant() is SkinsCommand or StencilsCommand => SkinNames,
                [_, _, var subcommand] when subcommand.Equals(EmotesCommand, StringComparison.OrdinalIgnoreCase) => EmoteNames,
                _ => [],
            },
            Describe: (preceding, name) => preceding is [_, _, var subcommand] && subcommand.Equals("add", StringComparison.OrdinalIgnoreCase)
                && Services?.Players.Catalog is { } catalog
                ? catalog.ItemDisplayName(name) ?? catalog.CosmeticDisplayName(name)
                : null),
        new("raid",
        [
            $"raid {ListRaids}  List the running raids: id and players",
            .. AdminApi.Usage.Select(usage => $"raid <raid-id> {usage}"),
        ], Raid, MinimumWords: 2, Complete: RaidCompletions,
            Describe: (preceding, name) => preceding is [_, _, var command, _] && command.Equals(AdminApi.SpawnItem, StringComparison.OrdinalIgnoreCase)
                ? Services?.Players.Catalog.ItemDisplayName(name)
                : null),
        Offers,
        Experience,
        Level,
        Skills,
        Quests,
        Feats,
        Projects,
        Expeditions,
        Events,
        Trials,
        Codex,
        Mail,
        Stations,
        Research,
        Friends,
        Invites,
        Voice,
        Plugins,
        SharedLogs,
        .. (Services?.PluginCommands ?? []).Select(command => command.Command),
    ];

    /// <summary>Help lines shown after the commands.</summary>
    internal static IReadOnlyList<string> Notes { get; } =
    [
        "A raid id is the id the game shows in its bottom-right corner; its first characters are enough",
        "Tab completes commands, subcommands, raid ids, players and item names; Shift+Tab cycles backward",
        "Item and cosmetic names also complete from their in-game name, which shows below the log while cycling",
        $"inventory add and raid {AdminApi.SpawnItem} also take an item's in-game name in place of its technical name",
    ];

    /// <summary>The command line with its password or invite code masked, or null when it carries none.</summary>
    /// <param name="line">The trimmed command line.</param>
    /// <returns>The masked line, or null.</returns>
    internal static string? Redact(string line)
    {
        string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool accountSecret = words.Length >= 3 && words[0].Equals("account", StringComparison.OrdinalIgnoreCase)
            && (words[1].Equals("create", StringComparison.OrdinalIgnoreCase) || words[1].Equals("password", StringComparison.OrdinalIgnoreCase));
        if (accountSecret)
        {
            return string.Join(' ', words.Take(3)) + (words.Length > 3 ? " ********" : "");
        }

        bool inviteSecret = words.Length >= 3 && words[0].Equals("invite", StringComparison.OrdinalIgnoreCase)
            && words[1].Equals("revoke", StringComparison.OrdinalIgnoreCase) && !IsInviteId(words[2]);
        return inviteSecret ? string.Join(' ', words.Take(2)) + " ********" : null;
    }

    /// <summary>Masks working invite codes in logged admin command replies.</summary>
    /// <param name="line">The trimmed command line.</param>
    /// <param name="reply">The reply lines joined for logging.</param>
    /// <returns>The reply safe to write to the event log.</returns>
    internal static string RedactReply(string line, string reply)
    {
        string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2 || !words[0].Equals("invite", StringComparison.OrdinalIgnoreCase))
        {
            return reply;
        }

        switch (words[1..])
        {
            case [var create] when create.Equals("create", StringComparison.OrdinalIgnoreCase):
                int start = reply.IndexOf("created: ", StringComparison.Ordinal);
                int end = start >= 0 ? reply.IndexOf(" (one-time use)", start, StringComparison.Ordinal) : -1;
                return end > start ? reply[..(start + "created: ".Length)] + "********" + reply[end..] : reply;
            case [var revoke, var code, ..] when revoke.Equals("revoke", StringComparison.OrdinalIgnoreCase) && !IsInviteId(code):
                return reply.Replace(code, "********", StringComparison.Ordinal);
            default:
                return reply;
        }
    }

    private static bool IsInviteId(string value) => value.Length == 8 && value.All(Uri.IsHexDigit);

    // Lists the running raids, or sends an admin command to one raid; its reply arrives as an event (and in the log file)
    // when it answers.
    private void Raid(string[] words, string line, Action<string> reply)
    {
        if (Services?.Raids is not { } raids)
        {
            reply("No raids: matchmaking is not configured.");
            return;
        }

        if (words is [_, var list] && list.Equals(ListRaids, StringComparison.OrdinalIgnoreCase))
        {
            IReadOnlyList<RunningRaid> running = raids.Running();
            if (running.Count == 0)
            {
                reply("No raid is running.");
            }

            foreach (RunningRaid raid in running)
            {
                string players = string.Join(", ", raid.Players.Select(PlayerName));
                reply($"{raid.MatchId ?? "(starting)"}  slot {raid.Slot}  {raid.Queue.Scenario}{(raid.Queue.MapCondition is { } condition ? $" ({condition})" : "")}  players: {(players.Length == 0 ? "-" : OperatorConsole.SafeText(players))}");
            }

            return;
        }

        if (words.Length < 3 || !IsRaidId(words[1]))
        {
            reply($"Usage: raid {ListRaids} | raid <raid-id> <command> [arguments]. Type help for the commands.");
            return;
        }

        string id = words[1];
        string[] arguments = words[3..];
        if (words[2].Equals(AdminApi.SpawnItem, StringComparison.OrdinalIgnoreCase) && arguments is [var player, _, ..] && Services.Players.Catalog is { } catalog)
        {
            (string? item, string? quantity, string? refusal) = NamedItem(arguments[1..], catalog.ItemNamesFor);
            if (item is null)
            {
                reply(refusal!);
                return;
            }

            arguments = quantity is null ? [player, item] : [player, item, quantity];
        }

        AdminCommand command = new(words[2].ToLowerInvariant(), arguments);
        string text = string.Join(' ', words[1..]);
        Task<RaidAnswer?> forward = Task.Run(async () =>
        {
            (string? MatchId, int StatusCode, AdminReply Reply) answer;
            try
            {
                answer = await raids.AdminAsync(id, command, CancellationToken.None).ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
                return null;
            }

            log.Write(new JsonObject
            {
                ["admin_command"] = text,
                ["raid"] = answer.MatchId,
                ["status"] = answer.StatusCode,
                ["error"] = answer.Reply.Error,
                ["result"] = string.Join(" | ", answer.Reply.Lines),
            });
            return new RaidAnswer(answer.StatusCode, answer.Reply);
        });
        _forwards.Value?.Add(forward);
    }

    /// <summary>
    /// Runs <paramref name="run"/> and returns the raid replies the commands it ran are still waiting for. Each call (and
    /// its caller's flow) collects only its own forwards, so console input running meanwhile is not included.
    /// </summary>
    /// <param name="run">Runs one or more commands.</param>
    /// <returns>The pending raid replies; null for a raid that went away with Host.</returns>
    internal IReadOnlyList<Task<RaidAnswer?>> CollectForwards(Action run)
    {
        List<Task<RaidAnswer?>> forwards = [];
        List<Task<RaidAnswer?>>? outer = _forwards.Value;
        _forwards.Value = forwards;
        try
        {
            run();
        }
        finally
        {
            _forwards.Value = outer;
        }

        return forwards;
    }

    // A raid id or the start of one: the hexadecimal digits and dashes of a match id.
    private static bool IsRaidId(string word) => word.All(character => char.IsAsciiHexDigit(character) || character == '-');

    // A player as the operator names them: the account name, else the user id.
    private string PlayerName(long userId) => Services?.Accounts.Find(userId)?.Name ?? userId.ToString(CultureInfo.InvariantCulture);

    // Completions after "raid": list or a raid id, then a command, then the command's own arguments (ARC names, the
    // technical names of the items a raid can carry, then the names of the chosen raid's players where the command
    // takes a player).
    private IEnumerable<string> RaidCompletions(string[] preceding)
    {
        IReadOnlyList<RunningRaid> running = Services?.Raids?.Running() ?? [];
        if (preceding.Length == 1)
        {
            return [ListRaids, .. running.Select(raid => raid.MatchId).OfType<string>()];
        }

        if (!IsRaidId(preceding[1]))
        {
            return [];
        }

        if (preceding.Length == 2)
        {
            return AdminApi.Commands;
        }

        string command = preceding[2].ToLowerInvariant();
        int argument = preceding.Length - 3;
        RunningRaid? chosen = running.Where(raid => raid.MatchId?.StartsWith(preceding[1], StringComparison.OrdinalIgnoreCase) == true).ToArray() is [{ } only]
            ? only
            : null;
        return command switch
        {
            AdminApi.SpawnArc or AdminApi.SpawnArcAt when argument == 0 => Arcs.All.Select(arc => arc.Name),

            // The spawners of the raid's map whose enemy table holds the chosen ARC.
            AdminApi.SpawnArcAt when argument == 1 => Arcs.Find(preceding[3]) is { } spawned && chosen is not null
                ? (Services?.ArcSpawners?.GetValueOrDefault(chosen.Queue.Scenario) ?? []).Where(spawner => spawner.EnemyTypes.Contains(spawned.EnemyType, StringComparer.Ordinal)).Select(spawner => spawner.Id)
                : [],
            AdminApi.SpawnItem when argument == 1 => Services?.Players.Catalog.Items is { } items
                ? items.AssetIds.Where(item => items.SupportsCarriedItem(item.Value)).Select(item => item.Key)
                : [],
            AdminApi.ArcBreak when argument == 1 => Services?.ArcParts ?? [],
            AdminApi.ArcAlert when argument == 1 => ["idle", "alert", "combat", "release"],
            AdminApi.Vanish or AdminApi.God when argument == 1 => ["on", "off"],
            AdminApi.Damage when argument == 2 => AdminApi.DamageTypes,
            _ => AdminApi.PlayerArgument.TryGetValue(command, out int player) && player == argument && chosen is not null
                ? chosen.Players.Select(PlayerName)
                : [],
        };
    }

    private void RunGuarded(string what, Action<string> reply, Action<HostServices> command)
    {
        if (Services is not { } services)
        {
            reply("Accounts are unavailable.");
            return;
        }

        try
        {
            command(services);
        }
        catch (Exception error) when (error is PersistenceException or InvalidDataException)
        {
            reply($"{what} failed: {OperatorConsole.SafeText(error.Message)}");
        }
    }

    private static void Account(HostServices services, string[] words, Action<string> reply)
    {
        AccountDirectory accounts = services.Accounts;
        switch (words.Length > 1 ? words[1].ToLowerInvariant() : "")
        {
            case "list" when words.Length == 2:
                IReadOnlyList<Account> all = accounts.List();
                foreach (Account account in all)
                {
                    reply($"{account.Name}  id {account.UserId}{(account.Record.Banned ? "  banned" : "")}");
                }

                reply($"{all.Count} account(s).");
                break;
            case "create" when words.Length == 4:
                reply(accounts.Create(words[2], words[3]) switch
                {
                    AccountCreateResult.Created => $"Account {words[2]} created.",
                    AccountCreateResult.InvalidName => "Account names are 3-32 letters, digits, '_', '-' or '.'.",
                    AccountCreateResult.InvalidPassword => $"Passwords are {AccountDirectory.MinimumPasswordLength}-{AccountDirectory.MaximumPasswordLength} characters without spaces.",
                    AccountCreateResult.NameTaken => $"An account named {words[2]} already exists.",
                    _ => "Account not created.",
                });
                break;
            case "password" when words.Length == 4:
                reply(accounts.SetPassword(words[2], words[3])
                    ? $"Password of {words[2]} changed; its launch key was revoked."
                    : $"No account {words[2]}, or the password is not {AccountDirectory.MinimumPasswordLength}-{AccountDirectory.MaximumPasswordLength} characters.");
                break;
            case "rename" when words.Length == 4:
                (AccountRenameResult result, Account? renamed) = accounts.Rename(words[2], words[3]);
                if (renamed is not null)
                {
                    services.Players.Update(renamed);
                }

                reply(result switch
                {
                    AccountRenameResult.Renamed => $"Account {words[2]} renamed to {renamed!.Name}. Players see the new name after restarting the game.",
                    AccountRenameResult.NotFound => $"No account {words[2]}.",
                    AccountRenameResult.InvalidName => "Account names are 3-32 letters, digits, '_', '-' or '.'.",
                    _ => $"An account named {words[3]} already exists.",
                });
                break;
            case "ban" or "unban" when words.Length == 3:
                bool banned = words[1].Equals("ban", StringComparison.OrdinalIgnoreCase);
                if (accounts.SetBanned(words[2], banned) is { } changed)
                {
                    services.Players.Update(changed);
                    reply(banned ? $"Account {changed.Name} banned." : $"Account {changed.Name} unbanned.");
                }
                else
                {
                    reply($"No account {words[2]}.");
                }

                break;
            case "delete" when words.Length == 3:
                if (accounts.Delete(words[2]) is { } deleted)
                {
                    services.Players.Forget(deleted.UserId);
                    reply($"Account {deleted.Name} and its player data deleted.");
                }
                else
                {
                    reply($"No account {words[2]}.");
                }

                break;
            case OnboardingCommand when words.Length == 3:
                Onboarding(services, words[2], begin: true, reply);
                break;
            case OnboardingCommand when words.Length == 4 && words[3].Equals(OnboardingOff, StringComparison.OrdinalIgnoreCase):
                Onboarding(services, words[2], begin: false, reply);
                break;
            default:
                reply($"Use account {string.Join('|', s_accountCommands)}. Type help for details.");
                break;
        }
    }

    private static void Inventory(HostServices services, string[] words, string line, Action<string> reply)
    {
        if (services.Accounts.Find(words[1]) is not { } account || services.Players.Find(account.UserId) is not { } player)
        {
            reply($"No account {words[1]}.");
            return;
        }

        InventoryStore inventory = player.Inventory;
        switch (words.Length > 2 ? words[2].ToLowerInvariant() : "")
        {
            case "":
                PlayerInventory state = inventory.Inventory;
                InventoryCapacities capacities = inventory.Catalog.Capacities(state);
                reply($"Inventory revision {state.Revision}: {state.ItemCount} items, stash capacity {capacities.Stash}, backpack capacity {capacities.Backpack}");
                reply($"QuickUse capacity {capacities.QuickUse}, Safe Pocket capacity {capacities.SafePockets}");
                reply($"Augment: {state.Loadout.Augment?.Type ?? "none"}");
                reply($"Reserved ticket: {inventory.ReservedTicketId ?? "none"}");
                break;
            case "import" when words.Length >= 4:
                ImportInventory(inventory, Remainder(line, 3).Trim('"'), reply);
                break;
            case "add":
                AddInventoryItem(inventory, words[3..], services.MenuInventorySync, reply);
                break;
            case "cosmetics":
                GrantCosmetics(inventory, words[3..], services.MenuInventorySync, reply);
                break;
            case SkinsCommand or StencilsCommand:
                GrantSkins(inventory, words[2].ToLowerInvariant(), words[3..], services.MenuInventorySync, reply);
                break;
            case EmotesCommand:
                GrantEmotes(inventory, words[3..], services.MenuInventorySync, reply);
                break;
            default:
                reply($"Use inventory <account> [{string.Join('|', s_inventoryCommands)}]. Type help for details.");
                break;
        }
    }

    private static void ImportInventory(InventoryStore inventory, string path, Action<string> reply)
    {
        try
        {
            inventory.ImportFile(path, inventory.Inventory.Revision);
            PlayerInventory state = inventory.Inventory;
            reply($"Imported {state.ItemCount} items at revision {state.Revision}. Start a fresh client to refresh capacity changes.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or OverflowException)
        {
            reply($"Inventory import rejected: {OperatorConsole.SafeText(error.Message)}");
        }
    }

    // Adds a stack of the item, cosmetic part or skin the arguments name (see NamedItem).
    internal static void AddInventoryItem(InventoryStore inventory, string[] parts, bool menuInventorySync, Action<string> reply)
    {
        InventoryCatalog catalog = inventory.Catalog;
        (string[] itemParts, string[]? rawMods, string? modsRefusal) = SplitAddItemMods(parts);
        if (modsRefusal is not null)
        {
            reply(modsRefusal);
            return;
        }

        (string? name, string? count, string? refusal) = itemParts.Length == 0 ? (null, null, "Use inventory <account> add <technical-name|in-game name> [quantity] [--mods <mod1,mod2,...>]")
            : NamedItem(itemParts, text => [.. catalog.ItemNamesFor(text), .. catalog.CosmeticNamesFor(text)]);
        if (name is null)
        {
            reply(refusal!);
            return;
        }

        List<string> mods = [];
        foreach (string rawMod in rawMods ?? [])
        {
            (string? modName, string? modRefusal) = OneNamed(rawMod, catalog.ItemNamesFor(rawMod), "mod");
            if (modName is null)
            {
                reply(modRefusal!);
                return;
            }

            mods.Add(modName);
        }

        try
        {
            long quantity = count is null ? 1 : long.Parse(count, NumberStyles.None, CultureInfo.InvariantCulture);
            inventory.AddItem(name, DateTimeOffset.UtcNow, quantity, mods);
            string modSuffix = mods.Count > 0 ? $" with {mods.Count} mod{(mods.Count == 1 ? "" : "s")}" : "";
            reply(menuInventorySync
                ? $"Added {quantity} x {name}{modSuffix}. Clients at the main menu show it within 15 seconds."
                : $"Added {quantity} x {name}{modSuffix}. Start a fresh client to refresh inventory.");
        }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or OverflowException)
        {
            reply($"Inventory add rejected: {OperatorConsole.SafeText(error.Message)}");
        }
    }

    // Separates the mods at the end (--mods <mod1,mod2,...> or --mods=<mod1,mod2,...>) from the item and its quantity. In-game
    // names have spaces, so everything after the flag is the list.
    internal static (string[] ItemParts, string[]? Mods, string? Refusal) SplitAddItemMods(string[] parts)
    {
        int flag = Array.FindIndex(parts, IsModsFlag);
        if (flag < 0)
        {
            return (parts, null, null);
        }

        string[] list = [parts[flag][ModsFlag.Length..].TrimStart('='), .. parts[(flag + 1)..]];
        string[] mods = string.Join(' ', list).Split(',', StringSplitOptions.TrimEntries);
        return list.Skip(1).Any(IsModsFlag) ? ([], null, "Specify --mods only once.")
            : mods.Contains("") ? ([], null, "Invalid --mods list. Use --mods <mod1,mod2,...> at the end")
            : (parts[..flag], mods, null);
    }

    private static bool IsModsFlag(string word) => word.Equals(ModsFlag, StringComparison.OrdinalIgnoreCase) || word.StartsWith(ModsFlag + "=", StringComparison.OrdinalIgnoreCase);

    private static void GrantCosmetics(InventoryStore inventory, string[] parts, bool menuInventorySync, Action<string> reply)
    {
        CosmeticSet? set = parts switch
        {
            [var name] when name.Equals("starter", StringComparison.OrdinalIgnoreCase) => CosmeticSet.Starter,
            [var name] when name.Equals("all", StringComparison.OrdinalIgnoreCase) => CosmeticSet.All,
            _ => null,
        };
        if (set is null)
        {
            reply($"Use inventory <account> cosmetics {string.Join('|', s_cosmeticSets)}");
            return;
        }

        try
        {
            (int granted, int alreadyOwned) = inventory.GrantCosmetics(set.Value);
            string refresh = granted == 0 ? "" : menuInventorySync ? " Clients at the main menu show them within 15 seconds." : " Start a fresh client to refresh inventory.";
            reply($"Granted {granted} cosmetics ({alreadyOwned} already owned).{refresh}");
        }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException)
        {
            reply($"Cosmetics grant rejected: {OperatorConsole.SafeText(error.Message)}");
        }
    }

    // The item that words name: a technical name, or a display name (ignoring case) that namesFor resolves to exactly one
    // technical name, either one optionally followed by a quantity. Returns the technical name and the quantity word, or
    // why the words name no single item.
    private static (string? Name, string? Quantity, string? Refusal) NamedItem(string[] words, Func<string, IReadOnlyList<string>> namesFor)
    {
        string text = string.Join(' ', words);
        string? quantity = null;
        IReadOnlyList<string> named = namesFor(text);
        if (named.Count == 0 && words.Length > 1 && long.TryParse(words[^1], NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            text = string.Join(' ', words[..^1]);
            quantity = words[^1];
            named = namesFor(text);
        }

        (string? name, string? refusal) = OneNamed(text, named, "item");
        return (name, name is null ? null : quantity, refusal);
    }

    // The one name a text stands for: the only one shown as the text, or the text itself when it can be a technical name.
    private static (string? Name, string? Refusal) OneNamed(string text, IReadOnlyList<string> named, string kind)
    {
        string more = named.Count > MaxListedMatches ? $", and {named.Count - MaxListedMatches} more" : "";
        return named switch
        {
            [var one] => (one, null),
            [] when !text.Contains(' ', StringComparison.Ordinal) => (text, null),
            [] => (null, $"No {kind} is named {OperatorConsole.SafeText(text)}."),
            _ => (null, $"{OperatorConsole.SafeText(text)} names {named.Count} items: {string.Join(", ", named.Take(MaxListedMatches))}{more}. Use its technical name."),
        };
    }

    // The text after the first <paramref name="words"/> words.
    private static string Remainder(string line, int words)
    {
        string rest = line.Trim();
        for (int word = 0; word < words; word++)
        {
            int space = rest.IndexOf(' ');
            rest = space < 0 ? "" : rest[(space + 1)..].TrimStart();
        }

        return rest;
    }
}
