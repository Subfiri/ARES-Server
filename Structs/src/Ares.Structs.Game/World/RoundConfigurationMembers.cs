using Ares.Structs.Core.Assets;

namespace Ares.Structs.Game.World;

/// <summary>The round configuration assets the map tables read for each map.</summary>
public static class RoundConfigurationAssets
{
    /// <summary>
    /// Gameplay tag family of the round configurations: activities list the rounds they are for as content tags of this
    /// family, and a round's content query (<see cref="RoundConfiguration.ContentQuery"/>) says which of them it takes.
    /// </summary>
    public const string ContentTagFamily = "RoundConfiguration.";

    /// <summary>The content tag that marks a Ceasefire round, where players cannot hurt or knock out each other.</summary>
    public const string CeasefireContentTag = ContentTagFamily + "Ceasefire";

    /// <summary>
    /// The default round configuration: what a map runs when no other configuration of the default type names it, which none
    /// does for a raid map. The remaining configurations are map conditions.
    /// </summary>
    public const string Default = Folder + "DA_RoundConfiguration_Default";

    private const string Folder = "/Game/Pioneer/GameMode/RoundConfiguration/";

    /// <summary>The round configurations of regular raids, in table order: the same on every map.</summary>
    public static IReadOnlyList<string> Regular { get; } = [Default];

    /// <summary>The round configurations of the onboarding raid, in table order.</summary>
    public static IReadOnlyList<string> Onboarding { get; } = [Folder + "DA_RoundConfiguration_OnboardingArray_Default"];

    /// <summary>
    /// The round configurations of the map conditions, in table order. One of them replaces the regular configuration in the
    /// raids of its condition. They do not say which maps they are for: that is up to matchmaking.
    /// </summary>
    public static IReadOnlyList<string> MapConditions { get; } =
    [
        Folder + "DA_RoundConfigiration_NightRaid",
        Folder + "DA_RoundConfiguration_HarvestSeason",
        Folder + "DA_RoundConfiguration_CacheThemAll",
        Folder + "DA_RoundConfiguration_ProbeHeist",
        Folder + "DA_RoundConfiguration_HuskusPocus",
        Folder + "DA_RoundConfiguration_BirdCity",
        Folder + "DA_RoundConfiguration_BuriedTreasure",
        Folder + "DA_RoundConfiguration_TowerDefence",
        Folder + "DA_RoundConfiguration_Harvester",
        Folder + "DA_RoundConfiguration_Spearmint",
        Folder + "DA_RoundConfiguration_ElectromagneticStorm",
        Folder + "DA_RoundConfiguration_ColdSnap",
        Folder + "DA_RoundConfiguration_Turbulence",
        Folder + "DA_RoundConfiguration_HiddenBunker",
        Folder + "DA_RoundConfiguration_LockedGate",
        Folder + "DA_RoundConfigiration_Extractor",
        Folder + "DA_RoundConfiguration_Ceasefire",
        Folder + "DA_RoundConfiguration_Frigate",
        Folder + "DA_RoundConfiguration_Blizzard",
        Folder + "DA_RoundConfiguration_Redirection",
    ];
}

/// <summary>
/// Members of a round configuration asset (<c>URoundConfigurationDataAsset</c>, script, over the native
/// <c>UOptionalPersistenceDataAsset</c>), by script member name, and the native structs and classes they need.
/// </summary>
public static class RoundConfigurationMembers
{
    /// <summary><c>ConfigurationName</c>: short name, e.g. <c>Default</c>.</summary>
    public const string ConfigurationName = "ConfigurationName";

    /// <summary><c>ContentFilterQuery</c>: tag query for regular rounds.</summary>
    public const string ContentFilterQuery = "ContentFilterQuery";

    /// <summary><c>ContentFilterQueryPvE</c>: tag query for PvE rounds.</summary>
    public const string ContentFilterQueryPvE = "ContentFilterQueryPvE";

    /// <summary><c>bFilterPlayerStarts</c>: whether player starts are filtered by the content query.</summary>
    public const string FilterPlayerStarts = "bFilterPlayerStarts";

    /// <summary><c>DataLayers</c>: data layer assets the round enables.</summary>
    public const string DataLayers = "DataLayers";

    /// <summary><c>Tags</c>: additional round tags.</summary>
    public const string Tags = "Tags";

    /// <summary><c>SessionTimeConfig</c>: the raid's length and grace period (<c>FRoundConfigurationSessionTimeConfig</c>).</summary>
    public const string SessionTimeConfig = "SessionTimeConfig";

    /// <summary><c>FRoundConfigurationSessionTimeConfig.MaxSessionLength</c>: seconds the raid lasts, grace period included.</summary>
    public const string MaxSessionLength = "MaxSessionLength";

    /// <summary><c>FRoundConfigurationSessionTimeConfig.GracePeriod</c>: seconds the raid goes on after the time players see reached zero.</summary>
    public const string GracePeriod = "GracePeriod";

    /// <summary><c>ExtractionPointShutdownSettings</c>: when extraction points shut down and how that is announced (<c>FExtractionPointShutdownSettings</c>).</summary>
    public const string ExtractionPointShutdownSettings = "ExtractionPointShutdownSettings";

    /// <summary><c>FExtractionPointShutdownSettings.FirstExtractionPointShutdownTime</c>: seconds into the raid the first extraction point shuts down.</summary>
    public const string FirstExtractionPointShutdownTime = "FirstExtractionPointShutdownTime";

    /// <summary><c>FExtractionPointShutdownSettings.ShutdownAnnouncementAudio</c>: the sound of the shutdown warnings.</summary>
    public const string ShutdownAnnouncementAudio = "ShutdownAnnouncementAudio";

    /// <summary><c>ExtractionPointBehaviorSettings</c>: how extraction points go in and out of service (<c>FRoundConfigurationExtractionPointBehaviorSettings</c>).</summary>
    public const string ExtractionPointBehaviorSettings = "ExtractionPointBehaviorSettings";

    /// <summary>
    /// <c>FRoundConfigurationExtractionPointBehaviorSettings.SchemaType</c>: 0 for points that shut down one after the other,
    /// the default; the others start up during the raid (1) or shut down together (2).
    /// </summary>
    public const string SchemaType = "SchemaType";

    /// <summary><c>FRoundConfigurationExtractionPointBehaviorSettings.GradualShutdownSettings</c>: the points in service when they shut down one after the other.</summary>
    public const string GradualShutdownSettings = "GradualShutdownSettings";

    /// <summary>
    /// <c>FRoundConfigurationExtractionPointGradualShutdownSettings.NumActiveExtractionPointsSelectionMethod</c>: 0 for every
    /// point in service, the default; 1 for the number of <see cref="NumActiveExtractionPoints"/>; 2 for a share of them.
    /// </summary>
    public const string ActivePointsSelectionMethod = "NumActiveExtractionPointsSelectionMethod";

    /// <summary><c>FRoundConfigurationExtractionPointGradualShutdownSettings.NumActiveExtractionPoints</c>: how many points are in service.</summary>
    public const string NumActiveExtractionPoints = "NumActiveExtractionPoints";

    /// <summary><c>CustomLightingScenarioGroup</c>: the round lighting group the raid's lighting comes from (<see cref="RoundLightingGroup"/>).</summary>
    public const string CustomLightingScenarioGroup = "CustomLightingScenarioGroup";

    /// <summary><c>DataLayersToDeactivate</c>: data layer assets the round keeps out of the raid.</summary>
    public const string DataLayersToDeactivate = "DataLayersToDeactivate";

    /// <summary><c>ActorsToSpawn</c>: classes of the actors the round adds to the raid.</summary>
    public const string ActorsToSpawn = "ActorsToSpawn";

    /// <summary><c>GrantComponentsToPlayers</c>: classes of the components the round adds to every player's character.</summary>
    public const string GrantComponentsToPlayers = "GrantComponentsToPlayers";

    /// <summary><c>MaxAISpawnBudgetMultiplier</c>: factor on the raid's ARC spawn budget.</summary>
    public const string MaxAiSpawnBudgetMultiplier = "MaxAISpawnBudgetMultiplier";

    /// <summary><c>DisallowLatejoinsAfter</c>: seconds into the raid after which no other party joins it.</summary>
    public const string DisallowLateJoinsAfter = "DisallowLatejoinsAfter";

    /// <summary><c>SessionModifiers</c>: what the round changes about the raid, each naming the asset of a modifier (<c>FSessionModifierEntry</c>).</summary>
    public const string SessionModifiers = "SessionModifiers";

    /// <summary><c>FSessionModifierEntry.Asset</c>: the modifier (<c>USessionModifierDataAsset</c>).</summary>
    public const string ModifierAsset = "Asset";

    /// <summary><c>USessionModifierDataAsset.ModifierType</c>: the object whose class says what the modifier changes.</summary>
    public const string ModifierType = "ModifierType";

    /// <summary>Script class of a modifier that sets who fights whom in the raid.</summary>
    public const string VsModeModifierClass = "/Script/Angelscript.ModifierType_VSMode";

    /// <summary><c>UModifierType_VSMode.VSMode</c>: 0 for players against players and ARCs, 1 for players against ARCs only (<c>EVSMode</c>).</summary>
    public const string VsMode = "VSMode";

    /// <summary>Script name of the round configuration's native super class.</summary>
    public const string NativeBase = "UOptionalPersistenceDataAsset";

    /// <summary>The native persistence identifier: a gameplay tag (the online identifier).</summary>
    public const string Identifier = "Identifier";

    /// <summary>The native persistence asset id: int64.</summary>
    public const string AssetId = "AssetId";

    /// <summary>
    /// The native chain of <see cref="NativeBase"/> as far as round configurations store it: <see cref="Identifier"/>
    /// then <see cref="AssetId"/>, fitted to the assets (the identifier names its online tag, the id ends the
    /// block before the export's closing word).
    /// </summary>
    public static StructSchema PersistenceDataAsset { get; } = new(NativeBase,
    [
        new PropertyField(Identifier, PropertyType.StructOf(EngineStructs.GameplayTag)),
        new PropertyField(AssetId, PropertyType.Int64),
    ]);

    /// <summary><c>FGameplayTagQuery.TagDictionary</c> (see <see cref="EngineStructs.GameplayTagQuery"/>): the tags the token stream indexes.</summary>
    public const string TagDictionary = "TagDictionary";

    /// <summary><c>FGameplayTagQuery.QueryTokenStream</c>: the query tokens.</summary>
    public const string QueryTokenStream = "QueryTokenStream";

    /// <summary><c>FGameplayTag.TagName</c>: the tag's name.</summary>
    public const string TagName = "TagName";
}
