using System.Globalization;
using Ares.Common.Archives;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using SupportedGame = Ares.Structs.Core.GameBuild;

namespace Ares.Host.Services;

/// <summary>Validated Host configuration.</summary>
public sealed record HostSettings
{
    /// <summary>Default <see cref="ServerName"/>.</summary>
    public const string DefaultServerName = "ARES-Host";

    /// <summary>Default <see cref="RaidCapacity"/>.</summary>
    public const int DefaultRaidCapacity = 1;

    /// <summary>Default <see cref="OnboardingRaids"/>.</summary>
    public const int DefaultOnboardingRaids = 1;

    /// <summary>Default <see cref="RaidStartAttempts"/>.</summary>
    public const int DefaultRaidStartAttempts = 3;

    /// <summary>Default <see cref="PartyConfirmSeconds"/>.</summary>
    public const int DefaultPartyConfirmSeconds = 30;

    /// <summary>Default <see cref="OfflineAfterSeconds"/>: three of the game's heartbeats.</summary>
    public const int DefaultOfflineAfterSeconds = 30;

    /// <summary>Default <see cref="MaxBlockedPlayers"/>.</summary>
    public const int DefaultMaxBlockedPlayers = 100;

    /// <summary>Default <see cref="SkillResetCoins"/>: the price the client assumes when no other is sent.</summary>
    public const long DefaultSkillResetCoins = 2000;

    /// <summary>Name shown in launcher server lists.</summary>
    public string ServerName { get; init; } = DefaultServerName;

    /// <summary>Message of the day shown in launcher server lists.</summary>
    public string Motd { get; init; } = "";

    /// <summary>Steam build id of the supported game version.</summary>
    public string GameBuild { get; init; } = SupportedGame.SteamBuildId.ToString(CultureInfo.InvariantCulture);

    /// <summary>Concurrent raids this deployment hosts (advertised in the public status), without the onboarding raids.</summary>
    public int RaidCapacity { get; init; } = DefaultRaidCapacity;

    /// <summary>Whether accounts created from now on start with the onboarding raid, where Host can run it.</summary>
    public bool Onboarding { get; init; } = true;

    /// <summary>Concurrent onboarding raids, on top of <see cref="RaidCapacity"/>.</summary>
    public int OnboardingRaids { get; init; } = DefaultOnboardingRaids;

    /// <summary>Failed starts in a row of a ticket's raid after which matchmaking gives up and fails the ticket.</summary>
    public int RaidStartAttempts { get; init; } = DefaultRaidStartAttempts;

    /// <summary>The origin players configure, e.g. <c>http://127.0.0.1:18080</c>.</summary>
    public required string PublicOrigin { get; init; }

    /// <summary>Identity token issuer: <see cref="PublicOrigin"/> plus "/". The client compares it to its configured endpoint.</summary>
    public string Issuer => PublicOrigin.TrimEnd('/') + "/";

    /// <summary>Operator key that signs and checks identity tokens; null to use a random key for this run only.</summary>
    public byte[]? IdentityKey { get; init; }

    /// <summary>Game archive keys served to ARES-Launcher, supplied by the operator.</summary>
    public required ArchiveKeys ArchiveKeys { get; init; }

    /// <summary>MongoDB URI; operators can supply credentials through a private URI file.</summary>
    public required string MongoDbUri { get; init; }

    /// <summary>One database per independent Host/private server.</summary>
    public string MongoDbDatabase { get; init; } = "ares_host";

    /// <summary>Coin price of each stash upgrade and scrap value of each Bonus stash upgrade, for the tiers of the stash content Host serves.</summary>
    public required StashUpgradePrices StashUpgrades { get; init; }

    /// <summary>When the Nomadic Envoys' weekly offers change.</summary>
    public EnvoyRotation EnvoyRotation { get; init; } = EnvoyRotation.Default;

    /// <summary>Coins a skill tree reset costs per point spent.</summary>
    public long SkillResetCoins { get; init; } = DefaultSkillResetCoins;

    /// <summary>Client feature flags the operator overrides: flag name to enabled. The manifest adds the ones Host's skill tree needs.</summary>
    public IReadOnlyDictionary<string, bool> ClientFeatureFlags { get; init; } = new Dictionary<string, bool>();

    /// <summary>Default <see cref="VoicePort"/>.</summary>
    public const int DefaultVoicePort = 18081;

    /// <summary>UDP media port of Host's voice server; 0 turns voice chat off.</summary>
    public int VoicePort { get; init; }

    /// <summary>IPv4 address players send voice media to; null when voice chat is off.</summary>
    public System.Net.IPAddress? VoiceAddress { get; init; }

    /// <summary>Signalling URL handed to players' voice chat; null for Host's own voice server.</summary>
    public string? VoiceUrl { get; init; }

    /// <summary>Scenario names of the maps players can choose; empty offers every raid map the game data has.</summary>
    public IReadOnlyList<string> RaidMaps { get; init; } = [];

    /// <summary>Names of the only map conditions to offer; empty offers none, and null follows the content's schedule.</summary>
    public IReadOnlyList<string>? MapConditions { get; init; }

    /// <summary>Most players in one party; null for as many as a raid takes as one squad, which it never exceeds.</summary>
    public int? PartyMaxSize { get; init; }

    /// <summary>Seconds party members have to confirm the ticket their leader started before it is cancelled.</summary>
    public int PartyConfirmSeconds { get; init; } = DefaultPartyConfirmSeconds;

    /// <summary>Seconds without any sign of a player's game after which they are offline and leave a party shared with others.</summary>
    public int OfflineAfterSeconds { get; init; } = DefaultOfflineAfterSeconds;

    /// <summary>Most players one player can block.</summary>
    public int MaxBlockedPlayers { get; init; } = DefaultMaxBlockedPlayers;

    /// <summary>Self-registration mode advertised in <c>/ares/v1/status</c> and enforced by <c>POST /ares/v1/register</c>.</summary>
    public RegistrationMode Registration { get; init; } = RegistrationMode.Off;

    /// <summary>Scale factor applied to the bootstrap reply delays some routes need (tests use 0).</summary>
    public double RouteDelayScale { get; init; } = 1.0;
}
