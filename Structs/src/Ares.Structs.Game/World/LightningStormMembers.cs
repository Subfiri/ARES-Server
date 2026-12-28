namespace Ares.Structs.Game.World;

/// <summary>The actor that brings lightning to a round, its settings asset and the storm points of the maps, by script member name.</summary>
public static class LightningStormMembers
{
    /// <summary>Script path of the actor (<c>AElectromagneticLightningStorm</c>), which a Blueprint of the map condition derives from.</summary>
    public const string ActorClass = "/Script/Angelscript.ElectromagneticLightningStorm";

    /// <summary><c>AElectromagneticLightningStorm.Config</c>: the settings asset.</summary>
    public const string Config = "Config";

    /// <summary>Package of the storm points' Blueprint.</summary>
    public const string PointPackage = "/Game/Pioneer/MapConditions/ElectromagneticStorm/BP_ElectromagneticStormPlacement";

    /// <summary>Class path of the storm points.</summary>
    public const string PointClass = PointPackage + ".BP_ElectromagneticStormPlacement_C";

    /// <summary>Name of a storm point's root component.</summary>
    public const string PointRoot = "DefaultSceneRoot";

    /// <summary><c>AElectromagneticLightningStormPlacementBase.Radius</c>.</summary>
    public const string PointRadius = "Radius";

    /// <summary><c>PlayerLightningGameplayEffect</c>.</summary>
    public const string ShockEffect = "PlayerLightningGameplayEffect";

    /// <summary><c>GroundImpactGameplayEffect</c>.</summary>
    public const string ImpactEffect = "GroundImpactGameplayEffect";

    /// <summary><c>LightningStrikeGroundImpactTargetType</c>.</summary>
    public const string ImpactArea = "LightningStrikeGroundImpactTargetType";

    /// <summary><c>FossilizedItemDataAsset</c>.</summary>
    public const string Fossil = "FossilizedItemDataAsset";

    /// <summary><c>FossilizedLightningComponentClass</c>.</summary>
    public const string FossilGlow = "FossilizedLightningComponentClass";

    /// <summary><c>LightningStrikeAnticipationDelay</c>.</summary>
    public const string Warning = "LightningStrikeAnticipationDelay";

    /// <summary><c>MaxIndividualLightningStrikeDelay</c>.</summary>
    public const string StrikeSpread = "MaxIndividualLightningStrikeDelay";

    /// <summary><c>StormGridSize</c>.</summary>
    public const string SquareSize = "StormGridSize";

    /// <summary><c>MaxDynamicLocalizedStorms</c>.</summary>
    public const string MostStorms = "MaxDynamicLocalizedStorms";

    /// <summary><c>StormSpawnDelay</c>.</summary>
    public const string StormEvery = "StormSpawnDelay";

    /// <summary><c>StormDurationMin</c>.</summary>
    public const string StormLeast = "StormDurationMin";

    /// <summary><c>StormDurationMax</c>.</summary>
    public const string StormMost = "StormDurationMax";

    /// <summary><c>StormLightningStrikeCooldownMin</c>.</summary>
    public const string BoltEveryLeast = "StormLightningStrikeCooldownMin";

    /// <summary><c>StormLightningStrikeCooldownMax</c>.</summary>
    public const string BoltEveryMost = "StormLightningStrikeCooldownMax";

    /// <summary><c>StormOffsetRadius</c>.</summary>
    public const string StormOffset = "StormOffsetRadius";

    /// <summary><c>MinAmountOfStrikes</c>.</summary>
    public const string FewestStrikes = "MinAmountOfStrikes";

    /// <summary><c>MaxAmountOfStrikes</c>.</summary>
    public const string MostStrikes = "MaxAmountOfStrikes";

    /// <summary><c>LightningStrikeRadius</c>.</summary>
    public const string BoltRadius = "LightningStrikeRadius";

    /// <summary><c>LightingHitChancePlayer</c>.</summary>
    public const string PlayerChance = "LightingHitChancePlayer";

    /// <summary><c>LightningHitChanceAI</c>.</summary>
    public const string ArcChance = "LightningHitChanceAI";

    /// <summary><c>MaxPlayersToHitPerLightningStrike</c>.</summary>
    public const string MostPlayers = "MaxPlayersToHitPerLightningStrike";

    /// <summary><c>MaxAIToHitPerLightningStrike</c>.</summary>
    public const string MostArcs = "MaxAIToHitPerLightningStrike";

    /// <summary><c>LightningRadiusForNeabyAI</c>.</summary>
    public const string ArcReach = "LightningRadiusForNeabyAI";

    /// <summary><c>LightningCooldownWhenTargetAI</c>.</summary>
    public const string ArcCooldown = "LightningCooldownWhenTargetAI";

    /// <summary><c>MinTimeAliveForPlayerUntilTheyBecomeTargetable</c>.</summary>
    public const string Safe = "MinTimeAliveForPlayerUntilTheyBecomeTargetable";

    /// <summary><c>LightningInaccuracyTimerWhenTargetPlayer</c>.</summary>
    public const string Wide = "LightningInaccuracyTimerWhenTargetPlayer";

    /// <summary><c>MinLightningStrikePlayerInaccuracyWhenStanding</c>.</summary>
    public const string StandingMissLeast = "MinLightningStrikePlayerInaccuracyWhenStanding";

    /// <summary><c>MaxLightningStrikePlayerInaccuracyWhenStanding</c>.</summary>
    public const string StandingMissMost = "MaxLightningStrikePlayerInaccuracyWhenStanding";

    /// <summary><c>MinLightningStrikePlayerInaccuracyIfOnTimer</c>.</summary>
    public const string WideMissLeast = "MinLightningStrikePlayerInaccuracyIfOnTimer";

    /// <summary><c>MaxLightningStrikePlayerInaccuracyIfOnTimer</c>.</summary>
    public const string WideMissMost = "MaxLightningStrikePlayerInaccuracyIfOnTimer";

    /// <summary><c>PlayerPredictionMaxDistance</c>.</summary>
    public const string MostLead = "PlayerPredictionMaxDistance";

    /// <summary><c>MinAnglePlayerPrediction</c>.</summary>
    public const string LeadLeast = "MinAnglePlayerPrediction";

    /// <summary><c>MaxAnglePlayerPrediction</c>.</summary>
    public const string LeadMost = "MaxAnglePlayerPrediction";

    /// <summary><c>LightningPlayerDelayHigh</c>.</summary>
    public const string LongRespite = "LightningPlayerDelayHigh";

    /// <summary><c>LightningPlayerDelayMedium</c>.</summary>
    public const string Respite = "LightningPlayerDelayMedium";

    /// <summary><c>LightningPlayerDelayLow</c>.</summary>
    public const string ShortRespite = "LightningPlayerDelayLow";

    /// <summary><c>LightningStrikeStunRadius</c>.</summary>
    public const string ShockRadius = "LightningStrikeStunRadius";

    /// <summary><c>FossilizedLightningSpawnInterval</c>.</summary>
    public const string FossilEvery = "FossilizedLightningSpawnInterval";

    /// <summary><c>FossilizedLightningLifetime</c>.</summary>
    public const string FossilLifetime = "FossilizedLightningLifetime";

    /// <summary>Every number of the settings asset the server reads.</summary>
    public static IReadOnlyList<string> Numbers { get; } =
    [
        Warning, StrikeSpread, SquareSize, MostStorms, StormEvery, StormLeast, StormMost, BoltEveryLeast, BoltEveryMost, StormOffset,
        FewestStrikes, MostStrikes, BoltRadius, PlayerChance, ArcChance, MostPlayers, MostArcs, ArcReach, ArcCooldown, Safe, Wide,
        StandingMissLeast, StandingMissMost, WideMissLeast, WideMissMost, MostLead, LeadLeast, LeadMost, LongRespite, Respite, ShortRespite,
        ShockRadius, FossilEvery, FossilLifetime,
    ];
}
