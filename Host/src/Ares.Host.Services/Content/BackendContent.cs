using Ares.Common.Game.Content;
using Ares.Structs.Backend.Accounts;
using Ares.Structs.Backend.Platform;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Content;

/// <summary>
/// Backend content Host serves besides its item content (<see cref="AresContent"/>): the synthetic minimum the client
/// needs to reach the main menu.
/// </summary>
public static class BackendContent
{
    /// <summary>
    /// The definition tables: the quests, the trader offers, the synthetic items and the tracking item of each
    /// level group followed by the served item definitions, the level groups, the skill tree, the Codex and the projects. Startup needs at least one
    /// quest definition (else ARSQ0003), so a synthetic one stands in when there are none, and one offer definition (else ARSO0003).
    /// </summary>
    /// <param name="quests">The quests.</param>
    /// <param name="offers">The trader offers.</param>
    /// <param name="items">The served item definitions, without the tracking items.</param>
    /// <param name="levels">The level groups.</param>
    /// <param name="skillTree">The skill tree.</param>
    /// <param name="codex">The Codex.</param>
    /// <param name="battlePasses">The Reward Passes.</param>
    /// <param name="projects">The projects.</param>
    public static GameDataResponse GameData(IReadOnlyList<QuestDescription> quests, IReadOnlyList<OfferDescription> offers, IEnumerable<ItemDescription> items, LevelTracks levels,
        SkillTreeTable skillTree, CodexTable codex, BattlePassTable battlePasses, ProjectTable projects) => new(
        new QuestDescriptionTable(quests.Count > 0 ? quests :
            [
                new QuestDescription(1000001, 0, 0, [], [], new QuestRewardPackage([]), new QuestRewardPackage([])) { Title = "Local bootstrap" },
            ]),
        new OfferDescriptionTable(offers),
        new ItemDescriptionTable(
        [
            new ItemDescription(1000003, "local", 1, Stackable: false, Unique: false, [], []),
            .. levels.Groups.Select(group => new ItemDescription(group.TrackingItemId, "local_xp", LevelTracks.MaximumAmount, Stackable: true, Unique: false, [], [group.GroupId])),
            .. items,
        ]),
        new LevelGroupTable(levels.Groups),
        skillTree,
        codex,
        battlePasses,
        projects);

    /// <summary>Empty anti-cheat configuration: no data and no signature.</summary>
    public static AnticheatConfigResponse AnticheatConfig { get; } = new("", "");

    /// <summary>
    /// Persistent player keys preset to "true" for every account. They include the message about the Embark ID that was created for a new
    /// player: accounts here come from whoever runs the server.
    /// </summary>
    public static IReadOnlyList<string> PresetKeys { get; } =
    [
        PersistentPlayerKeyNames.AccountCreatedSeen,
        PersistentPlayerKeyNames.HasSeenUpdateEmailModal,
        PersistentPlayerKeyNames.Graduated,
    ];

    /// <summary>
    /// Persistent player keys of the steps of the first start, preset to "true" so the client skips them, except for an account that has its
    /// first start before it (<see cref="Accounts.AccountStore.HasFirstStart"/>).
    /// </summary>
    public static IReadOnlyList<string> FirstStartKeys { get; } =
    [
        PersistentPlayerKeyNames.FirstStartupDone,
        PersistentPlayerKeyNames.CharacterCreatorSeen,
        PersistentPlayerKeyNames.SettingsSeen,
        PersistentPlayerKeyNames.Video1ASeen,
        PersistentPlayerKeyNames.Video1BSeen,
        PersistentPlayerKeyNames.OnboardingLevelFinished,
        PersistentPlayerKeyNames.FirstStartupExtracted,
    ];

    /// <summary>Synthetic fallback manifest id.</summary>
    public static class Manifest
    {
        public const long DefaultId = 1;
    }

    /// <summary>Synthetic EOS organisation and product identifiers.</summary>
    public static class Eos
    {
        public const string ProductUserId = "00000000000040008000000000000001";
        public const string OrganizationId = "o-00000000000040008000000000000001";
        public const string ProductId = "00000000000040008000000000000003";
        public const string SandboxId = "00000000000040008000000000000004";
        public const string DefaultClientId = "ares-host-client";
        public const string DefaultDeploymentId = "ares-host";
        public const string TokenKeyId = "ares-host-eos";
        public static IReadOnlyList<string> Features { get; } = ["Connect", "EpicConnect", "RTC", "Lobby", "Sessions", "Presence"];
    }
}
