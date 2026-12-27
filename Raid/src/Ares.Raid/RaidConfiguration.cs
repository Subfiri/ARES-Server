using System.Globalization;
using System.Net;
using Ares.Common.CommandLine;
using Ares.Common.Endpoints;
using Ares.Common.Game;
using Ares.Common.Security;

namespace Ares.Raid;

/// <summary>Everything the Raid needs to start, read from the command line.</summary>
public sealed record RaidConfiguration
{
    /// <summary>UDP game port when <c>--port</c> is not given.</summary>
    private const int DefaultPort = 7777;

    /// <summary>Command-line help.</summary>
    public static readonly string Usage = $"""
        Usage: ARES-Raid [options]

        ARES raid server: hosts one raid for the party the Host reserves it for, then exits.
        ARES-Host starts it during matchmaking.

          --map <world>               World name of the raid's map, a folder of the game data's maps folder (required)
          --scenario <name>           Matchmaking scenario the raid takes parties of (required)
          --port <n>                  UDP game port (default {DefaultPort})
          --bind <ip>                 Game listen address (default 127.0.0.1)
          --advertise-host <host>     Host name or IPv4 address players connect to (required)
          --control-port <n>          Allocation API port, on loopback (required)
          --control-token-file <f>    Operator token shared with the Host (required)
          --max-players <n>           Most players in one raid, across every party (default 16)
          --fill-seconds <n>          Seconds after the first party during which other parties may join (0 to {RaidSettings.MaxStartElapsedSeconds},
                                      default and most: as long as the game lets parties join)
          --stop-on-input-close       Stop when standard input closes (ARES-Host keeps it open while it runs)
          --map-condition <name>      Map condition of the raid, for example NightRaid (default: none, a regular raid)
          --lighting <tag>            Lighting of the raid (default: picked by weight; a map condition that has its own
                                      lightings ignores one that is not among them)
          --loot-cull-distance <cm>   Distance within which a loot container is relevant to a player (default {RaidSettings.DefaultLootCullDistance})
          --extraction-seconds <n>    Seconds an elevator, metro or airshaft stays ready before it leaves on its own (default {RaidSettings.DefaultExtractionSeconds})
          --extraction-ready-seconds <n>
                                      Seconds from the end of the call of an elevator, metro or airshaft to its doors opening,
                                      at least its arrival time (default {RaidSettings.DefaultExtractionReadySeconds})
          --exploit-trap-reset-seconds <n>
                                      Seconds a locked room's anti-exploit jets keep firing after the last player left,
                                      0 turns the trap off (default {RaidSettings.DefaultExploitTrapResetSeconds})
          --hatch-open-seconds <n>    Seconds an unlocked raider hatch stays open (default {RaidSettings.DefaultHatchOpenSeconds})
          --overweight-slowdown-percent <n>
                                      Speed lost from the carrying limit on, in percent; the slower stamina
                                      recharge there is the same from 1 to 90, 0 turns all effects of carrying too
                                      much off (default {RaidSettings.DefaultOverweightSlowdownPercent})
          --shield-skill-slowdown-percent <n>
                                      Share of a shield's slowdown left with the skill Used To The Weight, in percent
                                      (default {RaidSettings.DefaultShieldSkillSlowdownPercent})
          --gear-wear-rate <n>        How fast weapons, shields and tools wear: 0 never, 2 twice as fast (default {RaidSettings.DefaultGearWearRate})
          --start-elapsed-seconds <n>
                                      Seconds the raid has already run when it starts (default 0)
          --movement-validation <mode>
                                      Movement anomaly mode: off, log-only or enforce (default log-only)
          --shot-validation <mode>    Shot validation mode: off, log-only or enforce (default log-only)
          --movement-tolerance <x>    Multiplier on movement speed/step limits, at least 1 (default {RaidSettings.DefaultMovementToleranceMultiplier})
          --shot-range-tolerance <x>  Multiplier on allowed shot distance/origin offset, at least 1 (default {RaidSettings.DefaultShotRangeToleranceMultiplier})
          --shot-aim-cone <deg>       Max degrees between trace/expected direction and impact, 1 to 180 (default {RaidSettings.DefaultShotAimConeToleranceDegrees})
          --shot-cadence-tolerance <x>
                                      Fraction subtracted from minimum shot interval, 0 to 0.9 (default {RaidSettings.DefaultShotCadenceToleranceRatio})
          --game-data-dir <dir>       Folder with the game data written by ARES-GameDataExtract (required to start)
          --content-dir <dir>         Folder with the ARES content files (required to start; ARES-Host passes its
                                      content-dir)
          --log-file <path>           Also append JSON events to a file
          --console <mode>            Log output: plain (readable lines, default) or json. Raid takes no commands:
                                      operators control raids through ARES-Host's raid commands
          --help                      Show this help
          --version                   Show the ARES version and supported game build
        """;

    /// <summary>World name of the raid's map; checked once the game data is loaded.</summary>
    public required string Map { get; init; }

    /// <summary>Matchmaking scenario the raid takes parties of.</summary>
    public required string Scenario { get; init; }

    /// <summary>Game listen address.</summary>
    public required IPAddress Bind { get; init; }

    /// <summary>UDP game port.</summary>
    public required int Port { get; init; }

    /// <summary>Host players connect to.</summary>
    public required string AdvertiseHost { get; init; }

    /// <summary>Allocation API port (loopback).</summary>
    public required int ControlPort { get; init; }

    /// <summary>Operator token of the allocation API.</summary>
    public required string OperatorToken { get; init; }

    /// <summary>Most players in one raid, across every party.</summary>
    public int MaxPlayers { get; private init; } = 16;

    /// <summary>Seconds after the first party during which other parties may join, or null for as long as the game lets them.</summary>
    public int? FillSeconds { get; private init; }

    /// <summary>Stop when standard input closes, so a Raid never outlives the Host that started it.</summary>
    public bool StopOnInputClose { get; private init; }

    /// <summary>Key of the raid's map condition, or null for a regular raid; checked once the game data is loaded.</summary>
    public string? MapCondition { get; private init; }

    /// <summary>Lighting of the raid, or null for a weighted pick; checked against the map's lightings once the game data is loaded.</summary>
    public string? Lighting { get; private init; }

    /// <summary>The plain raid values Host passes on from its configuration.</summary>
    public RaidSettings Settings { get; private init; } = RaidSettings.Default;

    /// <summary>Folder with the game data, or null when none is configured.</summary>
    public string? GameDataDirectory { get; private init; }

    /// <summary>Folder with the operator's ARES content files, or null when none is configured; a raid needs one.</summary>
    public string? ContentDirectory { get; private init; }

    /// <summary>Optional structured log file, independent of terminal output.</summary>
    public string? LogFile { get; private init; }

    /// <summary>Log output mode: plain (readable lines) or json. Raid's console only shows events; it takes no commands.</summary>
    public string ConsoleMode { get; private init; } = "plain";

    /// <summary>Parses and validates the command line.</summary>
    /// <param name="args">Arguments.</param>
    /// <returns>The configuration.</returns>
    /// <exception cref="CommandLineException">Invalid usage.</exception>
    public static RaidConfiguration Parse(IReadOnlyList<string> args)
    {
        CommandLineArguments arguments = CommandLineArguments.Parse(args, new HashSet<string> { "help", "version", "stop-on-input-close" });
        if (arguments.HelpRequested)
        {
            throw new HelpRequestedException();
        }

        if (arguments.VersionRequested)
        {
            throw new VersionRequestedException();
        }

        string? map = arguments.GetString("map");
        string? scenario = arguments.GetString("scenario");
        int port = arguments.GetInt32("port", DefaultPort);
        string bindText = arguments.GetString("bind", "127.0.0.1")!;
        string? advertiseHost = arguments.GetString("advertise-host");
        int controlPort = arguments.GetInt32("control-port", 0);
        string? tokenFile = arguments.GetString("control-token-file");
        string? mapCondition = arguments.GetString("map-condition");
        string? lighting = arguments.GetString("lighting");
        string? gameDataDirectory = arguments.GetString("game-data-dir");
        string? contentDirectory = arguments.GetString("content-dir");
        int maxPlayers = arguments.GetInt32("max-players", 16);
        int? fillSeconds = arguments.GetString("fill-seconds") is null ? null : arguments.GetInt32("fill-seconds", 0);
        int lootCullDistance = arguments.GetInt32("loot-cull-distance", RaidSettings.DefaultLootCullDistance);
        int extractionSeconds = arguments.GetInt32("extraction-seconds", RaidSettings.DefaultExtractionSeconds);
        int extractionReadySeconds = arguments.GetInt32("extraction-ready-seconds", RaidSettings.DefaultExtractionReadySeconds);
        int exploitTrapResetSeconds = arguments.GetInt32("exploit-trap-reset-seconds", RaidSettings.DefaultExploitTrapResetSeconds);
        int hatchOpenSeconds = arguments.GetInt32("hatch-open-seconds", RaidSettings.DefaultHatchOpenSeconds);
        int overweightSlowdownPercent = arguments.GetInt32("overweight-slowdown-percent", RaidSettings.DefaultOverweightSlowdownPercent);
        int shieldSkillSlowdownPercent = arguments.GetInt32("shield-skill-slowdown-percent", RaidSettings.DefaultShieldSkillSlowdownPercent);
        double gearWearRate = arguments.GetDouble("gear-wear-rate", RaidSettings.DefaultGearWearRate);
        int startElapsedSeconds = arguments.GetInt32("start-elapsed-seconds", 0);
        ValidationMode movementValidation = ParseValidationMode(arguments.GetString("movement-validation", "log-only")!, "--movement-validation");
        ValidationMode shotValidation = ParseValidationMode(arguments.GetString("shot-validation", "log-only")!, "--shot-validation");
        double movementTolerance = ParseDouble(arguments.GetString("movement-tolerance"), RaidSettings.DefaultMovementToleranceMultiplier, "--movement-tolerance", 1.0, 20.0);
        double shotRangeTolerance = ParseDouble(arguments.GetString("shot-range-tolerance"), RaidSettings.DefaultShotRangeToleranceMultiplier, "--shot-range-tolerance", 1.0, 20.0);
        double shotAimCone = ParseDouble(arguments.GetString("shot-aim-cone"), RaidSettings.DefaultShotAimConeToleranceDegrees, "--shot-aim-cone", 1.0, 180.0);
        double shotCadenceTolerance = ParseDouble(arguments.GetString("shot-cadence-tolerance"), RaidSettings.DefaultShotCadenceToleranceRatio, "--shot-cadence-tolerance", 0.0, 0.9);
        bool stopOnInputClose = arguments.Has("stop-on-input-close");
        string consoleMode = arguments.GetString("console", "plain")!;
        string? logFile = arguments.GetString("log-file");
        arguments.RejectUnknown();
        if (consoleMode is not ("plain" or "json"))
        {
            throw new CommandLineException("--console must be plain or json");
        }

        if (maxPlayers < 1)
        {
            throw new CommandLineException("--max-players must be at least 1");
        }

        if (fillSeconds is < 0 or > RaidSettings.MaxStartElapsedSeconds)
        {
            throw new CommandLineException($"--fill-seconds must be from 0 to {RaidSettings.MaxStartElapsedSeconds}");
        }

        if (lootCullDistance < 1)
        {
            throw new CommandLineException("--loot-cull-distance must be at least 1");
        }

        if (extractionSeconds < 0 || extractionReadySeconds < 0)
        {
            throw new CommandLineException("--extraction-seconds and --extraction-ready-seconds must be 0 or more");
        }

        if (exploitTrapResetSeconds < 0)
        {
            throw new CommandLineException("--exploit-trap-reset-seconds must be 0 or more");
        }

        if (hatchOpenSeconds < 1)
        {
            throw new CommandLineException("--hatch-open-seconds must be at least 1");
        }

        if (overweightSlowdownPercent is < 0 or > 90)
        {
            throw new CommandLineException("--overweight-slowdown-percent must be from 0 to 90");
        }

        if (shieldSkillSlowdownPercent is < 0 or > 100)
        {
            throw new CommandLineException("--shield-skill-slowdown-percent must be from 0 to 100");
        }

        if (gearWearRate is < 0 or > RaidSettings.MaxGearWearRate)
        {
            throw new CommandLineException($"--gear-wear-rate must be from 0 to {RaidSettings.MaxGearWearRate}");
        }

        if (startElapsedSeconds is < 0 or > RaidSettings.MaxStartElapsedSeconds)
        {
            throw new CommandLineException($"--start-elapsed-seconds must be from 0 to {RaidSettings.MaxStartElapsedSeconds}");
        }

        if (port is < 1 or > 65535 || controlPort is < 1 or > 65535 || port == controlPort)
        {
            throw new CommandLineException("--port and --control-port must be different ports from 1 to 65535");
        }

        if (!IPAddress.TryParse(bindText, out IPAddress? bind))
        {
            throw new CommandLineException("--bind must be an IP address");
        }

        if (advertiseHost is null || tokenFile is null)
        {
            throw new CommandLineException("--advertise-host and --control-token-file are required");
        }

        if (string.IsNullOrWhiteSpace(map) || string.IsNullOrWhiteSpace(scenario))
        {
            throw new CommandLineException("--map and --scenario are required");
        }

        try
        {
            return new RaidConfiguration
            {
                ConsoleMode = consoleMode,
                LogFile = logFile,
                Map = map,
                Scenario = scenario,
                Bind = bind,
                Port = port,
                AdvertiseHost = ConnectionHost.Validate(advertiseHost),
                ControlPort = controlPort,
                OperatorToken = SecretFiles.ReadOperatorToken(tokenFile),
                MapCondition = mapCondition,
                Lighting = lighting,
                Settings = new RaidSettings(lootCullDistance, extractionSeconds, extractionReadySeconds, exploitTrapResetSeconds, hatchOpenSeconds)
                {
                    OverweightSlowdownPercent = overweightSlowdownPercent,
                    ShieldSkillSlowdownPercent = shieldSkillSlowdownPercent,
                    GearWearRate = gearWearRate,
                    StartElapsedSeconds = startElapsedSeconds,
                    MovementValidation = movementValidation,
                    ShotValidation = shotValidation,
                    MovementToleranceMultiplier = movementTolerance,
                    ShotRangeToleranceMultiplier = shotRangeTolerance,
                    ShotAimConeToleranceDegrees = shotAimCone,
                    ShotCadenceToleranceRatio = shotCadenceTolerance,
                },
                GameDataDirectory = gameDataDirectory is null ? null : Path.GetFullPath(gameDataDirectory),
                ContentDirectory = contentDirectory is null ? null : Path.GetFullPath(contentDirectory),
                MaxPlayers = maxPlayers,
                FillSeconds = fillSeconds,
                StopOnInputClose = stopOnInputClose,
            };
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            throw new CommandLineException(error.Message);
        }
    }

    private static ValidationMode ParseValidationMode(string value, string option) => value.ToLowerInvariant() switch
    {
        "off" => ValidationMode.Off,
        "log-only" or "logonly" => ValidationMode.LogOnly,
        "enforce" => ValidationMode.Enforce,
        _ => throw new CommandLineException($"{option} must be off, log-only or enforce"),
    };

    private static double ParseDouble(string? text, double fallback, string option, double min, double max)
    {
        if (text is null)
        {
            return fallback;
        }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || !double.IsFinite(value) || value < min || value > max)
        {
            throw new CommandLineException($"{option} must be a number from {min} to {max}");
        }

        return value;
    }
}
