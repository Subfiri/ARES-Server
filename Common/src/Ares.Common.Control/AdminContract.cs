using Ares.Structs.Game.Enemies;

namespace Ares.Common.Control;

/// <summary>Operator → Raid: an admin command for one raid, as typed on a console after the raid id.</summary>
/// <param name="Name">Command name, one of <see cref="AdminApi.Commands"/>.</param>
/// <param name="Arguments">Its arguments.</param>
public sealed record AdminCommand(string Name, IReadOnlyList<string> Arguments);

/// <summary>Raid → operator: what an admin command did, or why it was refused.</summary>
/// <param name="Lines">Readable result lines.</param>
/// <param name="Error">Machine-readable reason of a refusal, or null when the command ran.</param>
public sealed record AdminReply(IReadOnlyList<string> Lines, string? Error = null);

/// <summary>The admin API of a Raid server: its path, commands and refusal reasons.</summary>
public static class AdminApi
{
    /// <summary>Command endpoint path.</summary>
    public const string CommandPath = "/admin/command";

    /// <summary>Largest request body, in bytes.</summary>
    public const int MaximumRequestBytes = 4096;

    /// <summary>Most arguments of one command.</summary>
    public const int MaximumArguments = 8;

    /// <summary>Lists the raid's players with their phase, position and heading.</summary>
    public const string Players = "players";

    /// <summary>Moves a player's character.</summary>
    public const string Teleport = "teleport";

    /// <summary>Moves a player's character in front of a loot container.</summary>
    public const string TeleportToLoot = "teleport-to-loot";

    /// <summary>Spawns a loot container in front of a player's character.</summary>
    public const string SpawnLoot = "spawn-loot";

    /// <summary>Spawns an item stack lying in the world (a pickup) in front of a player's character.</summary>
    public const string SpawnItem = "spawn-item";

    /// <summary>Spawns an ARC in front of a player's character.</summary>
    public const string SpawnArc = "spawn-arc";

    /// <summary>Spawns an ARC at one of the map's spawners; it flies the spawner's route.</summary>
    public const string SpawnArcAt = "spawn-arc-at";

    /// <summary>Despawns every ARC of the raid.</summary>
    public const string DespawnArcs = "despawn-arcs";

    /// <summary>Breaks one part of an ARC, as damage that takes exactly its health.</summary>
    public const string ArcBreak = "arc-break";

    /// <summary>Kills an ARC: its frame breaks and it becomes a wreck.</summary>
    public const string ArcKill = "arc-kill";

    /// <summary>Holds an ARC at an alertness (idle, alert or combat), toward a player, or releases it.</summary>
    public const string ArcAlert = "arc-alert";

    /// <summary>Makes an ARC fire one full pattern at a player now, whatever its alertness.</summary>
    public const string ArcShoot = "arc-shoot";

    /// <summary>Carries an ARC up, ahead and back, as a platform to stand on.</summary>
    public const string ArcLift = "arc-lift";

    /// <summary>Extracts a player on the spot, as if an elevator had left with them inside.</summary>
    public const string Extract = "extract";

    /// <summary>Hides a player from ARCs and from the other players, or shows them again.</summary>
    public const string Vanish = "vanish";

    /// <summary>Keeps a player from losing health or shield to anything but an operator's commands, or ends it.</summary>
    public const string God = "god";

    /// <summary>Deals damage of a damage type to a player's body, through their shield as any hit.</summary>
    public const string Damage = "damage";

    /// <summary>Heals a player by an amount, or to full health.</summary>
    public const string Heal = "heal";

    /// <summary>Downs a player with full downed health, whether or not damage is lethal: they bleed out unless revived.</summary>
    public const string Down = "down";

    /// <summary>Kills a player on the spot, whether or not damage is lethal.</summary>
    public const string Kill = "kill";

    /// <summary>Revives a downed player.</summary>
    public const string Revive = "revive";

    /// <summary>Sets the time left in the raid, as players see it.</summary>
    public const string TimeLeft = "time-left";

    /// <summary>Holds the controls of the Frigate's central core that no raider is at, while a raider is at one, or ends it.</summary>
    public const string FrigateControls = "frigate-controls";

    /// <summary>The call carried no valid operator token.</summary>
    public const string AuthenticationRequired = "operator_authentication_required";

    /// <summary>The body is not a valid command.</summary>
    public const string InvalidRequest = "invalid_admin_request";

    /// <summary>The command or its arguments are not understood; the lines show the usage.</summary>
    public const string InvalidCommand = "invalid_admin_command";

    /// <summary>The raid has no such player.</summary>
    public const string PlayerNotFound = "player_not_found";

    /// <summary>No running raid has that id (or id prefix).</summary>
    public const string RaidNotFound = "raid_not_found";

    /// <summary>Several running raids start with that id prefix.</summary>
    public const string RaidAmbiguous = "raid_ambiguous";

    /// <summary>The raid's game loop did not take the command in time.</summary>
    public const string Busy = "raid_busy";

    /// <summary>Command names.</summary>
    public static IReadOnlyList<string> Commands { get; } = [Players, Teleport, TeleportToLoot, SpawnLoot, SpawnItem, SpawnArc, SpawnArcAt, DespawnArcs, ArcBreak, ArcKill, ArcAlert, ArcShoot, ArcLift, Extract, Vanish, God, Damage, Heal, Down,
        Kill, Revive, TimeLeft, FrigateControls];

    /// <summary>Commands that act on one player, and where the player is among their arguments.</summary>
    public static IReadOnlyDictionary<string, int> PlayerArgument { get; } = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        [Teleport] = 0,
        [TeleportToLoot] = 0,
        [SpawnLoot] = 0,
        [SpawnItem] = 0,
        [SpawnArc] = 1,
        [ArcAlert] = 2,
        [ArcShoot] = 1,
        [Extract] = 0,
        [Vanish] = 0,
        [God] = 0,
        [Damage] = 0,
        [Heal] = 0,
        [Down] = 0,
        [Kill] = 0,
        [Revive] = 0,
    };

    /// <summary>The damage type names <see cref="Damage"/> takes.</summary>
    public static IReadOnlyList<string> DamageTypes { get; } = Enum.GetNames<ArcDamageType>();

    /// <summary>One line per command: its arguments and what it does. A player is a user id or an in-game name.</summary>
    public static IReadOnlyList<string> Usage { get; } =
    [
        "players  List the raid's players: id, name, phase, position and heading",
        "teleport <player> <x> <y> <z> [yaw]  Move a player (feet position, yaw in degrees)",
        "teleport-to-loot <player> <index> | free-standing <n>  Move a player in front of a loot container",
        "spawn-loot <player> <class>  Spawn a loot container (class name or path) in front of a player",
        "spawn-item <player> <technical-name> [quantity]  Spawn an item stack on the ground in front of a player, for anyone to pick up (quantity up to its stack size)",
        $"spawn-arc <arc> <player> [distance-metres]  Spawn an ARC ({string.Join(", ", Arcs.All.Select(arc => arc.Name))}) in front of a player, at head height (1 to 200 metres away, or as near as its size allows)",
        "spawn-arc-at <arc> <spawner>  Spawn an ARC at one of the map's spawners (its id); it flies the spawner's route",
        "despawn-arcs  Despawn every ARC of the raid",
        "arc-break <arc> <part>  Break one part of an ARC (its number from spawn-arc; a bone name such as Thruster_L_01, or a part id)",
        "arc-kill <arc>  Kill an ARC (its number from spawn-arc): it becomes a wreck",
        "arc-alert <arc> <idle|alert|combat|release> [player]  Hold an ARC at an alertness, targeting a player, or release it",
        "arc-shoot <arc> [player]  Make an ARC fire one full pattern at a player now (the raid's first player by default)",
        "arc-lift <arc> <metres> [m/s] [metres-ahead]  Carry an ARC straight up (at 3 m/s by default), then ahead, and back down to where it was, as a platform to stand on",
        "extract <player>  Extract a player on the spot: they keep their whole loadout, as after an elevator",
        "vanish <player> [on|off]  Hide a player from ARCs and other players, or show them again (toggles without on/off)",
        "god <player> [on|off]  Let nothing hurt, push or stun a player until the raid ends, or turn that off (on without on/off); ARCs and raiders still attack them, and damage, down and kill still work",
        $"damage <player> <amount> [type]  Deal damage to a player's body, through their shield (type {string.Join(", ", DamageTypes)}; Blunt by default)",
        "heal <player> [amount]  Heal a player who is up by an amount, or to full health",
        "down <player>  Down a player with full downed health, even when damage is not lethal: they bleed out unless revived",
        "kill <player>  Kill a player on the spot, even when damage is not lethal",
        "revive <player>  Revive a downed player",
        "time-left <seconds>  Set the time left in the raid, as players see it on their map (0 starts the grace period)",
        "frigate-controls [on|off]  Let one raider raise the central core of the Frigate alone: while they are at one of its controls, the others count as held (on without on/off)",
    ];
}
