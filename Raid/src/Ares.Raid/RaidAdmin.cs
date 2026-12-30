using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;
using Ares.Common.Control;
using Ares.Common.Control.Server;
using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Common.Logging;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Loot;

namespace Ares.Raid;

/// <summary>An admin command with its arguments read.</summary>
/// <param name="Name">Command name (see <see cref="AdminApi"/>).</param>
/// <param name="Player">The player it acts on: a user id or an in-game name; null for the commands acting on the whole raid.</param>
/// <param name="Position">Teleport destination.</param>
/// <param name="YawDegrees">Teleport heading, if given.</param>
/// <param name="Container">Container index of a teleport to loot.</param>
/// <param name="FreeStanding">Free-standing container number of a teleport to loot.</param>
/// <param name="Class">Container class to spawn.</param>
/// <param name="Arc">ARC to spawn.</param>
/// <param name="DistanceMetres">How far in front of the player to spawn the ARC, in metres; null for as near as its size allows.</param>
/// <param name="Spawner">Id of the spawner to spawn the ARC at.</param>
/// <param name="ArcIndex">Number of the ARC to damage, hold at an alertness or make fire.</param>
/// <param name="Part">The part to break: a bone name or a part id.</param>
/// <param name="Alertness">The alertness to hold the ARC at, or its release.</param>
/// <param name="Vanished">Whether <c>vanish</c> hides the player (true) or shows them (false); null toggles.</param>
/// <param name="GodMode">Whether <c>god</c> turns god mode on for the player or off.</param>
/// <param name="Amount">The damage of <c>damage</c>, or the health <c>heal</c> gives (null heals to full).</param>
/// <param name="DamageType">The damage type of <c>damage</c>.</param>
/// <param name="Item">Technical name of the item <c>spawn-item</c> spawns.</param>
/// <param name="Quantity">The amount of the stack <c>spawn-item</c> spawns.</param>
/// <param name="Seconds">The time left <c>time-left</c> sets.</param>
/// <param name="Lift">How far and how fast <c>arc-lift</c> carries the ARC.</param>
/// <param name="HoldsControls">Whether <c>frigate-controls</c> holds the controls no raider is at, or stops doing so.</param>
public sealed record AdminRequest(string Name, string? Player = null, Vector3D? Position = null, double? YawDegrees = null,
    int? Container = null, int? FreeStanding = null, LootContainerClass? Class = null, ArcClass? Arc = null, double? DistanceMetres = null, string? Spawner = null,
    int? ArcIndex = null, string? Part = null, ArcAlertWord? Alertness = null, bool? Vanished = null, bool? GodMode = null, double? Amount = null,
    ArcDamageType? DamageType = null, string? Item = null, int? Quantity = null, double? Seconds = null, ArcLiftOrder? Lift = null, bool? HoldsControls = null);

/// <summary>What <c>arc-alert</c> holds an ARC at: an alertness, or released to its own.</summary>
public enum ArcAlertWord
{
    /// <summary>Released: the ARC shows its own alertness again.</summary>
    Release,

    /// <summary>Held idle.</summary>
    Idle,

    /// <summary>Held alert.</summary>
    Alert,

    /// <summary>Held in combat.</summary>
    Combat,
}

/// <summary>
/// The raid's admin commands. A command is read on the caller's thread, then runs on the game loop between packets
/// (<see cref="RunPending"/>), where the players' state lives. Each command and its outcome is logged.
/// </summary>
public sealed class RaidAdmin : IAdminService
{
    private const string FreeStandingWord = "free-standing";
    private const int ListedClasses = 10;

    private readonly ConcurrentQueue<Action> _pending = new();
    private readonly LootData _loot;
    private readonly Func<IEnumerable<PlayerChannels>> _players;
    private readonly Func<RaidWorld?> _raid;
    private readonly JsonEventLog? _log;
    private readonly TimeSpan _timeout;

    /// <summary>Creates the service.</summary>
    /// <param name="loot">The loot definitions: the container classes a command may spawn.</param>
    /// <param name="players">The connected players; called on the game loop only.</param>
    /// <param name="raid">The raid they are in, or null for none; called on the game loop only.</param>
    /// <param name="log">Where commands and their outcomes are logged, or null.</param>
    /// <param name="timeout">How long a command waits for the game loop; 2 seconds by default.</param>
    public RaidAdmin(LootData loot, Func<IEnumerable<PlayerChannels>> players, Func<RaidWorld?> raid, JsonEventLog? log = null, TimeSpan? timeout = null)
    {
        _loot = loot ?? throw new ArgumentNullException(nameof(loot));
        _players = players ?? throw new ArgumentNullException(nameof(players));
        _raid = raid ?? throw new ArgumentNullException(nameof(raid));
        _log = log;
        _timeout = timeout ?? TimeSpan.FromSeconds(2);
    }

    /// <inheritdoc />
    public async Task<AdminResult> RunAsync(AdminCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        (AdminRequest? request, IReadOnlyList<string> problem) = Parse(_loot, command);
        AdminResult result;
        if (request is null)
        {
            result = AdminResult.Failure(StatusCodes.Status400BadRequest, AdminApi.InvalidCommand, problem);
        }
        else
        {
            TaskCompletionSource<AdminResult> done = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending.Enqueue(() =>
            {
                if (!done.Task.IsCompleted)
                {
                    done.TrySetResult(Run(request));
                }
            });
            try
            {
                result = await done.Task.WaitAsync(_timeout, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                done.TrySetCanceled(CancellationToken.None);
                result = AdminResult.Failure(StatusCodes.Status503ServiceUnavailable, AdminApi.Busy, ["The raid did not take the command in time."]);
            }
        }

        _log?.Write(new JsonObject
        {
            ["raid_admin"] = command.Name,
            ["arguments"] = new JsonArray([.. command.Arguments.Select(argument => (JsonNode?)argument)]),
            ["status"] = result.StatusCode,
            ["error"] = result.Reply.Error,
            ["result"] = string.Join(" | ", result.Reply.Lines),
        });
        return result;
    }

    /// <summary>Runs the commands waiting for the game loop. The game loop calls it between packets.</summary>
    public void RunPending()
    {
        while (_pending.TryDequeue(out Action? work))
        {
            work();
        }
    }

    /// <summary>Reads a command's arguments.</summary>
    /// <param name="loot">The loot definitions: the container classes a command may spawn.</param>
    /// <param name="command">The command.</param>
    /// <returns>The request, or null and the lines explaining why it is not one.</returns>
    public static (AdminRequest? Request, IReadOnlyList<string> Problem) Parse(LootData loot, AdminCommand command)
    {
        ArgumentNullException.ThrowIfNull(loot);
        ArgumentNullException.ThrowIfNull(command);
        string[] words = [.. command.Arguments];
        if (HasNull(words))
        {
            return (null, Usage());
        }

        switch (command.Name.ToLowerInvariant(), words.Length)
        {
            case (AdminApi.Players, 0):
                return (new AdminRequest(AdminApi.Players), []);
            case (AdminApi.Teleport, 4 or 5):
                double[] values = [.. words.Skip(1).Select(Number).OfType<double>()];
                return values.Length == words.Length - 1
                    ? (new AdminRequest(AdminApi.Teleport, words[0], new Vector3D(values[0], values[1], values[2]), values.Length == 4 ? values[3] : null), [])
                    : (null, Usage());
            case (AdminApi.TeleportToLoot, 2) when Count(words[1]) is { } index:
                return (new AdminRequest(AdminApi.TeleportToLoot, words[0], Container: index), []);
            case (AdminApi.TeleportToLoot, 3) when words[1].Equals(FreeStandingWord, StringComparison.OrdinalIgnoreCase) && Count(words[2]) is { } number:
                return (new AdminRequest(AdminApi.TeleportToLoot, words[0], FreeStanding: number), []);
            case (AdminApi.SpawnLoot, 2):
                IReadOnlyList<LootContainerClass> classes = Classes(loot, words[1]);
                return classes.Count == 1
                    ? (new AdminRequest(AdminApi.SpawnLoot, words[0], Class: classes[0]), [])
                    : (null, classes.Count == 0
                        ? [$"No supported container class matches {words[1]}."]
                        : [$"{classes.Count} container classes match {words[1]}:", .. classes.Take(ListedClasses).Select(ShortName)]);
            case (AdminApi.SpawnItem, 2 or 3):
                return words.Length == 2 || Count(words[2]) is > 0
                    ? (new AdminRequest(AdminApi.SpawnItem, words[0], Item: words[1], Quantity: words.Length == 3 ? Count(words[2]) : 1), [])
                    : (null, [$"The quantity {words[2]} is not a whole number of at least 1."]);
            case (AdminApi.SpawnArc, 2 or 3):
                if (Arcs.Find(words[0]) is not { } arc)
                {
                    return (null, [$"No supported ARC is named {words[0]}; supported: {string.Join(", ", Arcs.All.Select(item => item.Name))}."]);
                }

                if (words.Length == 2)
                {
                    return (new AdminRequest(AdminApi.SpawnArc, words[1], Arc: arc), []);
                }

                return Number(words[2]) is >= 1 and <= 200 and var distanceMetres
                    ? (new AdminRequest(AdminApi.SpawnArc, words[1], Arc: arc, DistanceMetres: distanceMetres), [])
                    : (null, [$"The distance {words[2]} is not a number of metres from 1 to 200."]);
            case (AdminApi.SpawnArcAt, 2):
                return Arcs.Find(words[0]) is { } spawned
                    ? (new AdminRequest(AdminApi.SpawnArcAt, Arc: spawned, Spawner: words[1]), [])
                    : (null, [$"No supported ARC is named {words[0]}; supported: {string.Join(", ", Arcs.All.Select(item => item.Name))}."]);
            case (AdminApi.DespawnArcs, 0):
                return (new AdminRequest(AdminApi.DespawnArcs), []);
            case (AdminApi.FrigateControls, 0):
                return (new AdminRequest(AdminApi.FrigateControls, HoldsControls: true), []);
            case (AdminApi.FrigateControls, 1) when OnOff(words[0]) is { } holds:
                return (new AdminRequest(AdminApi.FrigateControls, HoldsControls: holds), []);
            case (AdminApi.ArcBreak, 2) when Count(words[0]) is { } broken:
                return (new AdminRequest(AdminApi.ArcBreak, ArcIndex: broken, Part: words[1]), []);
            case (AdminApi.ArcKill, 1) when Count(words[0]) is { } killed:
                return (new AdminRequest(AdminApi.ArcKill, ArcIndex: killed), []);
            case (AdminApi.ArcAlert, 2 or 3) when Count(words[0]) is { } alerted && AlertWord(words[1]) is { } word:
                return (new AdminRequest(AdminApi.ArcAlert, words.Length == 3 ? words[2] : null, ArcIndex: alerted, Alertness: word), []);
            case (AdminApi.ArcShoot, 1 or 2) when Count(words[0]) is { } shooting:
                return (new AdminRequest(AdminApi.ArcShoot, words.Length == 2 ? words[1] : null, ArcIndex: shooting), []);
            case (AdminApi.ArcLift, >= 2 and <= 4) when Count(words[0]) is { } lifted:
                double?[] numbers = [.. words.Skip(1).Select(Number)];
                return numbers.All(static number => number is not null) && ArcLiftOrder.Of(numbers[0]!.Value, numbers.ElementAtOrDefault(1), numbers.ElementAtOrDefault(2)) is { } lift
                    ? (new AdminRequest(AdminApi.ArcLift, ArcIndex: lifted, Lift: lift), [])
                    : (null, [ArcLiftOrder.Limits]);
            case (AdminApi.Extract, 1):
                return (new AdminRequest(AdminApi.Extract, words[0]), []);
            case (AdminApi.Vanish, 1):
                return (new AdminRequest(AdminApi.Vanish, words[0]), []);
            case (AdminApi.Vanish, 2) when OnOff(words[1]) is { } on:
                return (new AdminRequest(AdminApi.Vanish, words[0], Vanished: on), []);
            case (AdminApi.God, 1):
                return (new AdminRequest(AdminApi.God, words[0], GodMode: true), []);
            case (AdminApi.God, 2) when OnOff(words[1]) is { } godMode:
                return (new AdminRequest(AdminApi.God, words[0], GodMode: godMode), []);
            case (AdminApi.Damage, 2 or 3) when Positive(words[1]) is { } damage:
                return words.Length == 2 || DamageType(words[2]) is not null
                    ? (new AdminRequest(AdminApi.Damage, words[0], Amount: damage, DamageType: words.Length == 3 ? DamageType(words[2]) : ArcDamageType.Blunt), [])
                    : (null, [$"No damage type is named {words[2]}; types: {string.Join(", ", AdminApi.DamageTypes)}."]);
            case (AdminApi.Heal, 1):
                return (new AdminRequest(AdminApi.Heal, words[0]), []);
            case (AdminApi.Heal, 2) when Positive(words[1]) is { } healing:
                return (new AdminRequest(AdminApi.Heal, words[0], Amount: healing), []);
            case (AdminApi.Down or AdminApi.Kill or AdminApi.Revive, 1):
                return (new AdminRequest(command.Name.ToLowerInvariant(), words[0]), []);
            case (AdminApi.TimeLeft, 1) when Number(words[0]) is >= 0 and var seconds:
                return (new AdminRequest(AdminApi.TimeLeft, Seconds: seconds), []);
            default:
                return (null, Usage());
        }

        static double? Number(string word) =>
            double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value) ? value : null;

        static double? Positive(string word) => Number(word) is > 0 and var value ? value : null;

        static ArcDamageType? DamageType(string word) =>
            AdminApi.DamageTypes.FirstOrDefault(type => type.Equals(word, StringComparison.OrdinalIgnoreCase)) is { } name ? Enum.Parse<ArcDamageType>(name) : null;

        static int? Count(string word) =>
            int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : null;

        static bool? OnOff(string word) => word.ToLowerInvariant() switch
        {
            "on" => true,
            "off" => false,
            _ => null,
        };

        static ArcAlertWord? AlertWord(string word) => word.ToLowerInvariant() switch
        {
            "release" => ArcAlertWord.Release,
            "idle" => ArcAlertWord.Idle,
            "alert" => ArcAlertWord.Alert,
            "combat" => ArcAlertWord.Combat,
            _ => null,
        };
    }

    // Arguments come from JSON, whose arrays can hold nulls the declared element type does not show.
    private static bool HasNull(IEnumerable<string?> words) => words.Any(word => word is null);

    /// <summary>The supported container classes a name picks: an exact class path or name (with or without its <c>_C</c>), else every name containing it.</summary>
    /// <param name="loot">The loot definitions.</param>
    /// <param name="name">Class path, class name or part of a name.</param>
    /// <returns>The classes.</returns>
    public static IReadOnlyList<LootContainerClass> Classes(LootData loot, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        LootContainerClass[] supported = [.. LootSocketClasses.ServedClasses(loot)];
        LootContainerClass[] exact = [.. supported.Where(type => type.Container.Class.Equals(name, StringComparison.OrdinalIgnoreCase)
            || ShortName(type).Equals(name, StringComparison.OrdinalIgnoreCase) || (ShortName(type) + "_C").Equals(name, StringComparison.OrdinalIgnoreCase))];
        return exact.Length > 0 ? exact : [.. supported.Where(type => ShortName(type).Contains(name, StringComparison.OrdinalIgnoreCase))];
    }

    private static string ShortName(LootContainerClass type)
    {
        string name = type.Container.Class[(type.Container.Class.LastIndexOf('.') + 1)..];
        return name.EndsWith("_C", StringComparison.Ordinal) ? name[..^2] : name;
    }

    private static string[] Usage() => ["Usage:", .. AdminApi.Usage];

    private AdminResult Run(AdminRequest request)
    {
        try
        {
            PlayerChannels[] players = [.. _players()];
            if (request.Name == AdminApi.Players)
            {
                return AdminResult.Success(players.Length == 0 ? ["No players connected."] : [.. players.Select(Describe)]);
            }

            if (players.Length == 0 || _raid() is not { } current)
            {
                return ForRaid(request) ? AdminResult.Success(["No players connected."]) : NoSuchPlayer(request);
            }

            RaidOperator raid = new(current);
            if (ForRaid(request))
            {
                return RunOnRaid(request, raid, players[0]);
            }

            PlayerChannels[] matches = [.. players.Where(player => long.TryParse(request.Player, NumberStyles.None, CultureInfo.InvariantCulture, out long id)
                ? player.UserId == id
                : string.Equals(player.DisplayName, request.Player, StringComparison.OrdinalIgnoreCase))];
            if (matches is not [{ } target])
            {
                return matches.Length == 0
                    ? NoSuchPlayer(request)
                    : AdminResult.Failure(StatusCodes.Status409Conflict, "player_ambiguous", [$"Several players are named {request.Player}; use the user id."]);
            }

            return request.Name switch
            {
                AdminApi.Teleport => Teleport(target, request.Position!.Value, request.YawDegrees),
                AdminApi.TeleportToLoot => TeleportToLoot(target, request),
                AdminApi.SpawnItem => SpawnItem(target, request.Item!, request.Quantity!.Value),
                AdminApi.SpawnArc => SpawnArc(target, request.Arc!, request.DistanceMetres),
                AdminApi.ArcAlert => AlertArc(raid, request, target),
                AdminApi.ArcShoot => ShootArc(target, request.ArcIndex!.Value),
                AdminApi.Extract => Extract(target),
                AdminApi.Vanish => Vanish(target, request.Vanished),
                AdminApi.God => God(target, request.GodMode!.Value),
                AdminApi.Damage => Damage(target, request.Amount!.Value, request.DamageType!.Value),
                AdminApi.Heal => Heal(target, request.Amount),
                AdminApi.Down => Down(target),
                AdminApi.Kill => Kill(target),
                AdminApi.Revive => Revive(target),
                _ => SpawnLoot(target, request.Class!),
            };
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return AdminResult.Failure(StatusCodes.Status500InternalServerError, "admin_command_failed", [error.Message]);
        }
    }

    private static AdminResult NoSuchPlayer(AdminRequest request) =>
        AdminResult.Failure(StatusCodes.Status404NotFound, AdminApi.PlayerNotFound, [$"No connected player {request.Player}."]);

    // Whether a command acts on the raid instead of a named player.
    private static bool ForRaid(AdminRequest request) => request.Name is AdminApi.DespawnArcs or AdminApi.TimeLeft or AdminApi.SpawnArcAt or AdminApi.ArcBreak or AdminApi.ArcKill or AdminApi.ArcLift
            or AdminApi.FrigateControls
        || (request.Name is AdminApi.ArcAlert or AdminApi.ArcShoot && request.Player is null);

    // An ARC told to shoot without a target shoots the first player.
    private static AdminResult RunOnRaid(AdminRequest request, RaidOperator raid, PlayerChannels first) => request.Name switch
    {
        AdminApi.DespawnArcs => AdminResult.Success([$"Despawned {raid.DespawnArcs()} ARCs."]),
        AdminApi.TimeLeft => SetTimeLeft(raid, request.Seconds!.Value),
        AdminApi.FrigateControls => HoldFrigateControls(raid, request.HoldsControls!.Value),
        AdminApi.SpawnArcAt => SpawnArcAt(raid, request.Arc!, request.Spawner!),
        AdminApi.ArcAlert => AlertArc(raid, request, null),
        AdminApi.ArcShoot => ShootArc(first, request.ArcIndex!.Value),
        AdminApi.ArcLift => LiftArc(raid, first, request.ArcIndex!.Value, request.Lift!),
        _ => DamageArc(raid, request),
    };

    private static AdminResult SetTimeLeft(RaidOperator raid, double seconds) => raid.SetTimeLeft(seconds)
        ? AdminResult.Success([string.Create(CultureInfo.InvariantCulture, $"The raid has {seconds:0.#} s left.")])
        : AdminResult.Failure(StatusCodes.Status400BadRequest, "invalid_time_left",
            [string.Create(CultureInfo.InvariantCulture, $"The time left must be 0 to {raid.LongestTimeLeft:0.#} seconds.")]);

    private static AdminResult HoldFrigateControls(RaidOperator raid, bool holds) => raid.HoldFrigateControls(holds)
        ? AdminResult.Success([holds ? "One raider can raise the central core of the Frigate alone now." : "The central core of the Frigate takes a raider at each of its controls again."])
        : AdminResult.Failure(StatusCodes.Status409Conflict, "no_frigate_core", ["This raid has no Frigate whose central core raiders raise."]);

    private static AdminResult Teleport(PlayerChannels player, Vector3D position, double? yawDegrees)
    {
        AdminRefusal refusal = player.Teleport(position, yawDegrees * Math.PI / 180);
        return refusal == AdminRefusal.None
            ? AdminResult.Success([$"Teleporting {player.UserId} to {Text(position)}{(yawDegrees is { } yaw ? $" yaw {yaw.ToString("0.#", CultureInfo.InvariantCulture)}" : "")}."])
            : Refused(refusal);
    }

    private static AdminResult TeleportToLoot(PlayerChannels player, AdminRequest request)
    {
        IReadOnlyList<LootContainer> containers = player.LootContainers;
        int? index = request.Container ?? containers
            .Where(container => container.Source is not (LootContainerSource.Socket or LootContainerSource.Operator))
            .Skip(request.FreeStanding!.Value).Select(container => (int?)container.Index).FirstOrDefault();
        if (index is not { } found || found >= containers.Count)
        {
            return Refused(AdminRefusal.NoSuchContainer);
        }

        AdminRefusal refusal = player.TeleportToLoot(found);
        LootContainer chosen = containers[found];
        return refusal == AdminRefusal.None
            ? AdminResult.Success([$"Teleporting {player.UserId} to container {found} ({ShortName(chosen.Class)}, {chosen.Source}) at {Text(chosen.Location)}; now at {Text(player.CharacterPosition!.Value)}.",
                $"Holds {player.DescribeLoot(found)}"])
            : Refused(refusal);
    }

    private static AdminResult SpawnLoot(PlayerChannels player, LootContainerClass type)
    {
        AdminRefusal refusal = player.SpawnLoot(type, out LootContainer? container);
        return refusal == AdminRefusal.None && container is not null
            ? AdminResult.Success([$"Spawned container {container.Index} ({ShortName(type)}) id 0x{container.Guid:x} at {Text(container.Location)} yaw {container.Rotation.Yaw.ToString("0.#", CultureInfo.InvariantCulture)}.",
                $"Holds {player.DescribeLoot(container.Index)}"])
            : Refused(refusal);
    }

    private static AdminResult SpawnItem(PlayerChannels player, string name, int quantity)
    {
        AdminRefusal refusal = player.SpawnItem(name, quantity, out WorldPickup? pickup, out long stackSize);
        if (refusal != AdminRefusal.None || pickup is null)
        {
            return refusal switch
            {
                AdminRefusal.NoSuchItem => AdminResult.Failure(StatusCodes.Status404NotFound, "no_such_item", [$"No item has the technical name {name}."]),
                AdminRefusal.ItemNotCarried => AdminResult.Failure(StatusCodes.Status409Conflict, "item_not_carried", [$"{name} cannot be carried in a raid."]),
                AdminRefusal.InvalidQuantity => AdminResult.Failure(StatusCodes.Status400BadRequest, "invalid_quantity",
                    [stackSize == 1 ? $"{name} does not stack: the quantity must be 1." : $"{name} stacks up to {stackSize}: the quantity must be 1 to {stackSize}."]),
                AdminRefusal.NoPickupChannels => AdminResult.Failure(StatusCodes.Status409Conflict, "no_pickup_channels",
                    ["Every pickup channel of the player's client is busy delivering items; try again in a moment."]),
                _ => Refused(refusal),
            };
        }

        return AdminResult.Success([$"Spawned pickup #{pickup.Index} ({name} x{quantity}) id 0x{pickup.Guid:x} at {Text(pickup.Location)}, falling to the ground in front of {player.UserId}."]);
    }

    private static AdminResult SpawnArc(PlayerChannels player, ArcClass type, double? distanceMetres)
    {
        AdminRefusal refusal = player.SpawnArc(type, out WorldArc? arc, distanceMetres);
        return refusal == AdminRefusal.None && arc is not null
            ? AdminResult.Success([$"Spawned ARC {arc.Index} ({type.Name}) id 0x{arc.Guid:x} at {Text(arc.Location)} yaw {arc.Rotation.Yaw.ToString("0.#", CultureInfo.InvariantCulture)}."])
            : Refused(refusal);
    }

    private static AdminResult SpawnArcAt(RaidOperator raid, ArcClass type, string spawner)
    {
        AdminRefusal refusal = raid.SpawnArcAt(type, spawner, out WorldArc? arc);
        if (refusal != AdminRefusal.None || arc?.Spawner is not { } at)
        {
            return Refused(refusal);
        }

        string route = at.Routes.Count == 0 ? "no route (it stays around the spawner)" : $"route {string.Join(", ", at.Routes)}";
        return AdminResult.Success([$"Spawned ARC {arc.Index} ({type.Name}) id 0x{arc.Guid:x} at spawner {at.Id} ({at.Label}), {route}.",
            $"It starts at {Text(arc.Location)}; the spawner stands at {Text(at.Location)}."]);
    }

    private static AdminResult DamageArc(RaidOperator raid, AdminRequest request)
    {
        int index = request.ArcIndex!.Value;
        if (request.Name == AdminApi.ArcKill)
        {
            AdminRefusal killed = raid.KillArc(index);
            return killed == AdminRefusal.None ? AdminResult.Success([$"ARC {index} is dead: a wreck now."]) : Refused(killed);
        }

        AdminRefusal refusal = raid.BreakArcPart(index, request.Part!, out int partId);
        return refusal == AdminRefusal.None ? AdminResult.Success([$"Broke part {partId} ({request.Part}) of ARC {index}."]) : Refused(refusal);
    }

    private static AdminResult LiftArc(RaidOperator raid, PlayerChannels first, int index, ArcLiftOrder order)
    {
        AdminRefusal refusal = raid.LiftArc(index, order, out ArcLiftFlight flight);
        if (refusal != AdminRefusal.None)
        {
            return Refused(refusal);
        }

        string ahead = order.Ahead > 0 ? string.Create(CultureInfo.InvariantCulture, $", then {order.Ahead / 100:0.#} m ahead") : "";
        Vector3D above = flight.Above;
        return AdminResult.Success(
        [
            string.Create(CultureInfo.InvariantCulture,
                $"ARC {index} stands still now. In {ArcLiftOrder.WaitSeconds:0} s it goes {order.Up / 100:0.#} m up at {order.Speed / 100:0.#} m/s{ahead}, stays {ArcLiftOrder.StaySeconds:0} s and comes back: {flight.Seconds:0} s in all."),
            string.Create(CultureInfo.InvariantCulture, $"To get on: teleport {first.UserId} {above.X:0} {above.Y:0} {above.Z:0}"),
        ]);
    }

    private static AdminResult AlertArc(RaidOperator raid, AdminRequest request, PlayerChannels? target)
    {
        int index = request.ArcIndex!.Value;
        ArcAlertWord word = request.Alertness!.Value;
        int? alertness = word switch
        {
            ArcAlertWord.Idle => ArcAiState.Idle,
            ArcAlertWord.Alert => ArcAiState.Alert,
            ArcAlertWord.Combat => ArcAiState.Combat,
            _ => null,
        };
        AdminRefusal refusal = raid.ForceArcAlertness(index, alertness, target);
        if (refusal != AdminRefusal.None)
        {
            return Refused(refusal);
        }

        string whom = target is null ? "" : $", targeting {target.UserId}";
        return AdminResult.Success([word == ArcAlertWord.Release ? $"ARC {index} shows its own alertness again." : $"ARC {index} is held {word.ToString().ToLowerInvariant()}{whom}."]);
    }

    private static AdminResult ShootArc(PlayerChannels target, int index)
    {
        AdminRefusal refusal = target.ForceArcFire(index);
        return refusal == AdminRefusal.None ? AdminResult.Success([$"ARC {index} fires a full pattern at {target.UserId}."]) : Refused(refusal);
    }

    private static AdminResult Vanish(PlayerChannels player, bool? vanish)
    {
        AdminRefusal refusal = player.Vanish(vanish, out bool vanished);
        return refusal == AdminRefusal.None
            ? AdminResult.Success([vanished
                ? $"{player.UserId} has vanished: ARCs and other players no longer see them."
                : $"{player.UserId} is visible again."])
            : Refused(refusal);
    }

    private static AdminResult God(PlayerChannels player, bool on)
    {
        AdminRefusal refusal = player.God(on, out bool downed);
        if (refusal != AdminRefusal.None)
        {
            return Refused(refusal);
        }

        string state = on
            ? $"{player.UserId} is in god mode: nothing hurts, pushes or stuns them, except the damage, down and kill commands."
            : $"{player.UserId} is no longer in god mode.";
        return AdminResult.Success(on && downed ? [state, "They are still down: revive gets them up."] : [state]);
    }

    private static AdminResult Damage(PlayerChannels player, double amount, ArcDamageType type)
    {
        AdminRefusal refusal = player.Damage(amount, type, out PlayerDamageOutcome? outcome);
        return refusal == AdminRefusal.None && outcome is not null
            ? AdminResult.Success([string.Create(CultureInfo.InvariantCulture,
                $"{player.UserId} took {amount:0.###} {type} damage on the body: health {outcome.PreviousHealth:0.###} -> {outcome.CurrentHealth:0.###}, shield {outcome.PreviousShieldHealth:0.###} -> {outcome.CurrentShieldHealth:0.###}.")])
            : Refused(refusal);
    }

    private static AdminResult Heal(PlayerChannels player, double? amount)
    {
        AdminRefusal refusal = player.Heal(amount, out double healed, out double health);
        return refusal == AdminRefusal.None
            ? AdminResult.Success([string.Create(CultureInfo.InvariantCulture, $"{player.UserId} healed by {healed:0.###}: health {health:0.###}.")])
            : Refused(refusal);
    }

    private static AdminResult Down(PlayerChannels player)
    {
        AdminRefusal refusal = player.Down(out double dbnoHealth, out bool invulnerable);
        string fate = invulnerable ? "in god mode they stay down until revived" : "they bleed out unless revived";
        return refusal == AdminRefusal.None
            ? AdminResult.Success([string.Create(CultureInfo.InvariantCulture, $"{player.UserId} is down with {dbnoHealth:0.###} downed health: {fate}.")])
            : Refused(refusal);
    }

    private static AdminResult Kill(PlayerChannels player)
    {
        AdminRefusal refusal = player.Kill();
        return refusal == AdminRefusal.None ? AdminResult.Success([$"{player.UserId} is dead."]) : Refused(refusal);
    }

    private static AdminResult Revive(PlayerChannels player)
    {
        AdminRefusal refusal = player.Revive(out double health);
        return refusal == AdminRefusal.None
            ? AdminResult.Success([string.Create(CultureInfo.InvariantCulture, $"{player.UserId} is revived with {health:0.###} health.")])
            : Refused(refusal);
    }

    private static AdminResult Extract(PlayerChannels player)
    {
        AdminRefusal refusal = player.Extract();
        return refusal == AdminRefusal.None
            ? AdminResult.Success([$"Extracting {player.UserId}: the end-of-round screen follows, then the main menu."])
            : Refused(refusal);
    }

    private static AdminResult Refused(AdminRefusal refusal) => refusal switch
    {
        AdminRefusal.NoSuchContainer => AdminResult.Failure(StatusCodes.Status404NotFound, "no_such_container", ["No container has that index."]),
        AdminRefusal.NotPossessed => AdminResult.Failure(StatusCodes.Status409Conflict, "player_not_possessed", ["The player's character is not possessed yet."]),
        AdminRefusal.Departed => AdminResult.Failure(StatusCodes.Status409Conflict, "player_departed", ["The player has already extracted."]),
        AdminRefusal.TeleportPending => AdminResult.Failure(StatusCodes.Status409Conflict, "teleport_pending", ["An earlier teleport has not reached the client yet."]),
        AdminRefusal.Busy => AdminResult.Failure(StatusCodes.Status409Conflict, "player_busy", ["The player is breaching, searching, looting or holding an elevator switch."]),
        AdminRefusal.OutOfRange => AdminResult.Failure(StatusCodes.Status400BadRequest, "position_out_of_range", ["The position is outside the map's range."]),
        AdminRefusal.NoArcIds => AdminResult.Failure(StatusCodes.Status409Conflict, "no_arc_ids", ["The raid has spawned as many ARCs as it can."]),
        AdminRefusal.NoArcData => AdminResult.Failure(StatusCodes.Status409Conflict, "no_arc_data", ["The game data does not hold that ARC; extract the game data again."]),
        AdminRefusal.NoSuchSpawner => AdminResult.Failure(StatusCodes.Status404NotFound, "no_such_spawner", ["The map has no ARC spawner with that id."]),
        AdminRefusal.SpawnerLacksArc => AdminResult.Failure(StatusCodes.Status409Conflict, "spawner_lacks_arc", ["That spawner's enemy table has no such ARC."]),
        AdminRefusal.NoSuchArc => AdminResult.Failure(StatusCodes.Status404NotFound, "no_such_arc", ["The raid has no ARC with that number, or it was despawned."]),
        AdminRefusal.ArcWrecked => AdminResult.Failure(StatusCodes.Status409Conflict, "arc_wrecked", ["The ARC is a wreck."]),
        AdminRefusal.ArcLifted => AdminResult.Failure(StatusCodes.Status409Conflict, "arc_lifted", ["The ARC is on a lift already; wait until it is back."]),
        AdminRefusal.ArcUndamaged => AdminResult.Failure(StatusCodes.Status409Conflict, "arc_part_unbreakable",
            ["The ARC is dead, takes no damage, has no such part, or the part is broken already."]),
        AdminRefusal.ArcCannotFire => AdminResult.Failure(StatusCodes.Status409Conflict, "arc_cannot_fire",
            ["The ARC cannot fire: it is dead or a wreck, has no weapon, or is firing already."]),
        AdminRefusal.NotAlive => AdminResult.Failure(StatusCodes.Status409Conflict, "player_not_alive", ["The player is downed or dead already."]),
        AdminRefusal.Dead => AdminResult.Failure(StatusCodes.Status409Conflict, "player_dead", ["The player is dead already."]),
        AdminRefusal.NotDowned => AdminResult.Failure(StatusCodes.Status409Conflict, "player_not_downed", ["The player is not downed."]),
        AdminRefusal.Downed => AdminResult.Failure(StatusCodes.Status409Conflict, "player_downed", ["The player is downed: revive them first."]),
        _ => AdminResult.Failure(StatusCodes.Status409Conflict, "no_container_ids", ["The raid has no ids left for another container."]),
    };

    private static string Describe(PlayerChannels player)
    {
        string position = player.CharacterPosition is { } at ? Text(at) : "(no position yet)";
        string yaw = player.CharacterYaw is { } radians ? (radians * 180 / Math.PI).ToString("0.#", CultureInfo.InvariantCulture) : "-";
        return $"{player.UserId} {player.DisplayName ?? "-"} {player.Phase} at {position} yaw {yaw}{(player.TeleportPending ? " (teleport pending)" : "")}";
    }

    private static string Text(Vector3D position) =>
        string.Create(CultureInfo.InvariantCulture, $"({position.X:0}, {position.Y:0}, {position.Z:0})");
}
