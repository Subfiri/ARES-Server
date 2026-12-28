namespace Ares.Raid.World.Actors;

/// <summary>Server trigger definition extracted from a throwable world-item blueprint (<c>ServerTriggers</c>).</summary>
/// <param name="Name">Optional trigger name (<c>OptionalName</c>).</param>
/// <param name="TriggerType">Raw <c>TriggerType</c> enum value from the blueprint export (e.g. 0 = Start, 1 = Impact, 2 = Manual, 3 = Health).</param>
/// <param name="DelaySeconds">Trigger delay in seconds (<c>WithDelay</c>).</param>
/// <param name="DestroyItem">Whether the trigger destroys the actor (<c>bDestroyItem</c>).</param>
/// <param name="RequiredTags">Gameplay tags required for the trigger to fire (<c>RequiredTags</c>).</param>
/// <param name="BlockedTags">Gameplay tags that prevent the trigger from firing (<c>BlockedTags</c>).</param>
/// <param name="TagsToAdd">Gameplay tags applied when the trigger fires (<c>TagsToAdd</c>).</param>
/// <param name="NextTriggers">Manual triggers chained after this one (<c>OtherManualTriggersToRun</c>).</param>
public sealed record ThrowableTriggerStep(
    string Name,
    int TriggerType,
    double DelaySeconds,
    bool DestroyItem,
    IReadOnlyList<string> RequiredTags,
    IReadOnlyList<string> BlockedTags,
    IReadOnlyList<string> TagsToAdd,
    IReadOnlyList<string> NextTriggers);

/// <summary>Verified <c>HealthWorldItemComponent</c> properties extracted from a throwable blueprint.</summary>
/// <param name="MaxHealth">Maximum health (<c>MaxHealth</c>).</param>
/// <param name="FriendlyFire">Whether friendly fire damages the item (<c>bFriendlyFire</c>).</param>
public sealed record ThrowableHealthSpec(
    double MaxHealth,
    bool FriendlyFire);

/// <summary>Verified <c>NoiseWorldItemComponent</c> properties extracted from a throwable blueprint.</summary>
/// <param name="SoundTag">AI audio identifier gameplay tag (<c>Sound.TagName</c>).</param>
/// <param name="ServerActivationTriggerName">Optional server trigger name (<c>Server_ActivationTriggerName</c>).</param>
public sealed record ThrowableNoiseSpec(
    string SoundTag,
    string? ServerActivationTriggerName = null);

/// <summary>Verified <c>AINoiseEventComponent</c> properties extracted from a throwable blueprint.</summary>
/// <param name="SoundTag">AI audio identifier gameplay tag (<c>NoiseEvent.AI_AudioIdentifierTag.TagName</c>).</param>
/// <param name="Looping">Whether the noise event loops (<c>NoiseEvent.bLooping</c>).</param>
/// <param name="NoiseTimeoutSeconds">Noise timeout duration in seconds (<c>NoiseEvent.NoiseTimeoutTime</c>).</param>
public sealed record ThrowableAiNoiseEventSpec(
    string SoundTag,
    bool Looping,
    double NoiseTimeoutSeconds);

/// <summary>Verified <c>TetherWorldItemComponent.Config</c> properties extracted from <c>BP_WItem_Throwable_TetherGrenade</c>.</summary>
/// <param name="RestLength">Tether rest length in centimetres (<c>RestLength</c>).</param>
/// <param name="BreakLength">Tether break length in centimetres (<c>BreakLength</c>).</param>
/// <param name="TimeToLiveSeconds">Tether time to live (<c>TimeToLive</c>).</param>
/// <param name="LuckPercentage">Tether luck percentage (<c>LuckPercentage</c>).</param>
/// <param name="Springiness">Tether springiness factor (<c>Springiness</c>).</param>
/// <param name="VisualSystemPath">Resolved Niagara visual system asset path (<c>VisualSystem</c>).</param>
/// <param name="SoundsPath">Resolved sounds asset path (<c>Sounds</c>).</param>
public sealed record TetherConfigSpec(
    double RestLength,
    double BreakLength,
    double TimeToLiveSeconds,
    double LuckPercentage,
    double Springiness,
    string? VisualSystemPath = null,
    string? SoundsPath = null);

/// <summary>
/// Verified definition of a lure/decoy, tagging, firecracker, or tether throwable derived solely from
/// extracted named properties in <c>lure-tagging-grenades.json</c>.
/// Properties absent from a blueprint export remain null rather than receiving guessed defaults.
/// </summary>
/// <param name="TechnicalName">Item data-asset technical name.</param>
/// <param name="ActorPath">World-item blueprint package path.</param>
/// <param name="ItemDataAssetPath">Item data-asset package path.</param>
/// <param name="ServerTriggers">Verified <c>ServerTriggers</c> sequence from the blueprint export.</param>
/// <param name="LightIntensity">Verified <c>LightIntensity</c> property, or null when absent.</param>
/// <param name="DisableCollisionOnAttach">Verified <c>AttachToComponentWorldItemComponent.bDisableCollisionOnAttach</c>, or null when absent.</param>
/// <param name="Health">Verified <c>HealthWorldItemComponent</c> properties, or null when absent.</param>
/// <param name="Noise">Verified <c>NoiseWorldItemComponent</c> properties, or null when absent.</param>
/// <param name="AiNoiseEvent">Verified <c>AINoiseEventComponent</c> properties, or null when absent.</param>
/// <param name="TagRange">Verified <c>TagRange</c> in centimetres, or null when absent.</param>
/// <param name="TagDurationSeconds">Verified <c>TagDuration</c> in seconds, or null when absent.</param>
/// <param name="ManualRadius">Verified <c>BP_DefaultGrenadeCountDownVisualizerComponent.ManualRadius</c>, or null when absent.</param>
/// <param name="TimeUntilDetonationSeconds">Verified <c>TimeUntilDetonation</c> in seconds, or null when absent.</param>
/// <param name="ActiveDurationSeconds">Verified <c>ActiveDuration</c> in seconds, or null when absent.</param>
/// <param name="AllowAttachingGoOffables">Verified <c>bAllowAttachingGoOffables</c>, or null when absent.</param>
/// <param name="NearbyRadius">Verified <c>NearbyRadius</c> in centimetres, or null when absent.</param>
/// <param name="TetherConfig">Verified <c>TetherComponent.Config</c> properties, or null when absent.</param>
public sealed record LureTaggingGrenadeDefinition(
    string TechnicalName,
    string ActorPath,
    string ItemDataAssetPath,
    IReadOnlyList<ThrowableTriggerStep> ServerTriggers,
    double? LightIntensity = null,
    bool? DisableCollisionOnAttach = null,
    ThrowableHealthSpec? Health = null,
    ThrowableNoiseSpec? Noise = null,
    ThrowableAiNoiseEventSpec? AiNoiseEvent = null,
    double? TagRange = null,
    double? TagDurationSeconds = null,
    double? ManualRadius = null,
    double? TimeUntilDetonationSeconds = null,
    double? ActiveDurationSeconds = null,
    bool? AllowAttachingGoOffables = null,
    double? NearbyRadius = null,
    TetherConfigSpec? TetherConfig = null);

/// <summary>
/// Registry of the four extracted lure/decoy, tagging, firecracker, and tether throwables.
/// Only verified properties from <c>lure-tagging-grenades.json</c> are populated; absent properties remain null.
/// </summary>
public static class LureTaggingGrenadeCatalog
{
    private const string ThrowableDecoyTechnicalName = "DA_Item_ThrowableDecoy";
    private const string TaggingGrenadeTechnicalName = "DA_Item_Throwable_TaggingGrenade";
    private const string FirecrackersTechnicalName = "DA_Item_Firecrackers";
    private const string TetherGrenadeTechnicalName = "DA_Item_Throwable_TetherGrenade";

    /// <summary>Extracted definition for <c>BP_WItem_ThrowableDecoy</c> (<c>DA_Item_ThrowableDecoy</c>).</summary>
    public static LureTaggingGrenadeDefinition ThrowableDecoy { get; } = new(
        TechnicalName: ThrowableDecoyTechnicalName,
        ActorPath: "/Game/Pioneer/Items/Throwable/ThrowableDecoy/BP_WItem_ThrowableDecoy",
        ItemDataAssetPath: "/Game/Pioneer/Items/Throwable/ThrowableDecoy/DA_Item_ThrowableDecoy",
        ServerTriggers:
        [
            new ThrowableTriggerStep("OnStart", TriggerType: 0, DelaySeconds: 0, DestroyItem: false, [], [], [], ["OnDestroy"]),
            new ThrowableTriggerStep("OnDestroy", TriggerType: 2, DelaySeconds: 15, DestroyItem: true, [], [], [], []),
            new ThrowableTriggerStep("OnHealthDead", TriggerType: 3, DelaySeconds: 0, DestroyItem: true, ["WorldItem.Status.Dead"], [], [], []),
            new ThrowableTriggerStep("OnImpact", TriggerType: 1, DelaySeconds: 0, DestroyItem: false, [], [], [], []),
        ],
        LightIntensity: 500,
        DisableCollisionOnAttach: false,
        Health: new ThrowableHealthSpec(
            MaxHealth: 30,
            FriendlyFire: true),
        Noise: new ThrowableNoiseSpec(
            SoundTag: "AI.Audio.Detonation.Air",
            ServerActivationTriggerName: "OnDetonate"));

    /// <summary>Extracted definition for <c>BP_WItem_Throwable_TaggingGrenade</c> (<c>DA_Item_Throwable_TaggingGrenade</c>).</summary>
    public static LureTaggingGrenadeDefinition TaggingGrenade { get; } = new(
        TechnicalName: TaggingGrenadeTechnicalName,
        ActorPath: "/Game/Pioneer/Items/Throwable/TaggingGrenade/BP_WItem_Throwable_TaggingGrenade",
        ItemDataAssetPath: "/Game/Pioneer/Items/Throwable/TaggingGrenade/DA_Item_Throwable_TaggingGrenade",
        ServerTriggers:
        [
            new ThrowableTriggerStep("OnDetonationEnd", TriggerType: 2, DelaySeconds: 0, DestroyItem: true, [], [], [], []),
            new ThrowableTriggerStep("OnDetonationStart", TriggerType: 0, DelaySeconds: 3, DestroyItem: false, [], [], [], ["OnDetonationEnd"]),
        ],
        Noise: new ThrowableNoiseSpec(
            SoundTag: "AI.Audio.Explosion.Small"),
        TagRange: 1500,
        TagDurationSeconds: 10,
        ManualRadius: 100);

    /// <summary>Extracted definition for <c>BP_WItem_Firecrackers</c> (<c>DA_Item_Firecrackers</c>).</summary>
    public static LureTaggingGrenadeDefinition Firecrackers { get; } = new(
        TechnicalName: FirecrackersTechnicalName,
        ActorPath: "/Game/Pioneer/Items/Throwable/Firecrackers/BP_WItem_Firecrackers",
        ItemDataAssetPath: "/Game/Pioneer/Items/Throwable/Firecrackers/DA_Item_Firecrackers",
        ServerTriggers:
        [
            new ThrowableTriggerStep("OnEndExplosion_Server", TriggerType: 2, DelaySeconds: 0, DestroyItem: true, [], [], [], []),
        ],
        AiNoiseEvent: new ThrowableAiNoiseEventSpec(
            SoundTag: "AI.Audio.SoundTrap.Loud",
            Looping: true,
            NoiseTimeoutSeconds: 7),
        TimeUntilDetonationSeconds: 2,
        ActiveDurationSeconds: 7.5,
        AllowAttachingGoOffables: false);

    /// <summary>Extracted definition for <c>BP_WItem_Throwable_TetherGrenade</c> (<c>DA_Item_Throwable_TetherGrenade</c>).</summary>
    public static LureTaggingGrenadeDefinition TetherGrenade { get; } = new(
        TechnicalName: TetherGrenadeTechnicalName,
        ActorPath: "/Game/Pioneer/Items/Throwable/TetherGrenade/BP_WItem_Throwable_TetherGrenade",
        ItemDataAssetPath: "/Game/Pioneer/Items/Throwable/TetherGrenade/DA_Item_Throwable_TetherGrenade",
        ServerTriggers: [],
        NearbyRadius: 850,
        TetherConfig: new TetherConfigSpec(
            RestLength: 50,
            BreakLength: 1010,
            TimeToLiveSeconds: 1,
            LuckPercentage: 1,
            Springiness: 0.75,
            VisualSystemPath: "/Game/Pioneer/Effects/Prototype/NS_RopeFromPoints.NS_RopeFromPoints",
            SoundsPath: "/Game/Pioneer/Audio/Gadgets/Tether/TetherSounds.TetherSounds"));

    /// <summary>All extracted lure/decoy, tagging, firecracker, and tether throwable definitions keyed by technical name.</summary>
    public static IReadOnlyDictionary<string, LureTaggingGrenadeDefinition> All { get; } =
        new Dictionary<string, LureTaggingGrenadeDefinition>(StringComparer.Ordinal)
        {
            [ThrowableDecoyTechnicalName] = ThrowableDecoy,
            [TaggingGrenadeTechnicalName] = TaggingGrenade,
            [FirecrackersTechnicalName] = Firecrackers,
            [TetherGrenadeTechnicalName] = TetherGrenade,
        };

    /// <summary>Looks up a lure/decoy, tagging, firecracker, or tether throwable definition by its technical name.</summary>
    /// <param name="technicalName">Data-asset technical name.</param>
    /// <param name="definition">The matched definition, or null when not present.</param>
    /// <returns>True when found in <see cref="All"/>.</returns>
    public static bool TryGet(string technicalName, out LureTaggingGrenadeDefinition? definition) =>
        All.TryGetValue(technicalName, out definition);

    /// <summary>
    /// Walks the blueprint's chained <see cref="ThrowableTriggerStep"/> entries starting at <paramref name="startTriggerName"/>
    /// and returns the cumulative delay in seconds until a step destroys the item (or null if no destroying step is reached).
    /// </summary>
    /// <param name="definition">Throwable definition to inspect.</param>
    /// <param name="startTriggerName">Starting trigger name.</param>
    /// <returns>Total delay in seconds to destruction, or null if the chain does not terminate in a destroy step.</returns>
    public static double? TriggerChainDestroyDelaySeconds(LureTaggingGrenadeDefinition definition, string startTriggerName)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentException.ThrowIfNullOrWhiteSpace(startTriggerName);

        Dictionary<string, ThrowableTriggerStep> byName = definition.ServerTriggers
            .ToDictionary(step => step.Name, StringComparer.Ordinal);
        HashSet<string> visited = new(StringComparer.Ordinal);

        string currentName = startTriggerName;
        double total = 0;
        while (visited.Add(currentName) && byName.TryGetValue(currentName, out ThrowableTriggerStep? step))
        {
            total += step.DelaySeconds;
            if (step.DestroyItem)
            {
                return total;
            }

            if (step.NextTriggers.Count == 0)
            {
                return null;
            }

            currentName = step.NextTriggers[0];
        }

        return null;
    }
}
