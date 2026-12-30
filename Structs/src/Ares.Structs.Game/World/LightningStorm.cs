using System.Text.Json.Serialization;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Structs.Game.World;

/// <summary>
/// How the lightning of a round works, as its settings asset (<c>UElectromagneticLightningStormDataAsset</c>) has it: storms
/// form where the players are and last a while, and each lets bolts of several strikes go, some of them at players and ARCs.
/// A strike's place shows for a moment before it hits. Distances are in centimetres; the defaults are the script's.
/// </summary>
/// <param name="Impact">What a strike does where it hits.</param>
public sealed record LightningStorm(LightningImpact Impact)
{
    /// <summary>Seconds a strike's place shows before it hits (<c>LightningStrikeAnticipationDelay</c>).</summary>
    public double WarningSeconds { get; init; } = 3;

    /// <summary>Most seconds one strike of a bolt comes after another (<c>MaxIndividualLightningStrikeDelay</c>).</summary>
    public double StrikeSpreadSeconds { get; init; } = 0.4;

    /// <summary>Side of the squares of the map a storm forms over (<c>StormGridSize</c>).</summary>
    public int SquareSize { get; init; } = 40000;

    /// <summary>Most storms over the map at once, besides those of its storm points (<c>MaxDynamicLocalizedStorms</c>).</summary>
    public int MostStorms { get; init; } = 7;

    /// <summary>Seconds between two storms forming (<c>StormSpawnDelay</c>).</summary>
    public double StormEverySeconds { get; init; } = 4;

    /// <summary>Seconds a storm lasts (<c>StormDurationMin</c>, <c>StormDurationMax</c>).</summary>
    public NumberRange StormSeconds { get; init; } = new(40, 80);

    /// <summary>Seconds between two bolts of a storm (<c>StormLightningStrikeCooldownMin</c>, <c>StormLightningStrikeCooldownMax</c>).</summary>
    public NumberRange BoltEverySeconds { get; init; } = new(15, 30);

    /// <summary>How far from the middle of its square a storm forms at most (<c>StormOffsetRadius</c>).</summary>
    public double StormOffset { get; init; } = 100;

    /// <summary>Fewest strikes of a bolt (<c>MinAmountOfStrikes</c>).</summary>
    public int FewestStrikes { get; init; } = 3;

    /// <summary>Most strikes of a bolt (<c>MaxAmountOfStrikes</c>).</summary>
    public int MostStrikes { get; init; } = 6;

    /// <summary>How far from the middle of a bolt its strikes fall at most (<c>LightningStrikeRadius</c>).</summary>
    public double BoltRadius { get; init; } = 10000;

    /// <summary>Chance in percent that a bolt goes for players (<c>LightingHitChancePlayer</c>).</summary>
    public double PlayerChance { get; init; } = 35;

    /// <summary>Chance in percent that a bolt goes for ARCs (<c>LightningHitChanceAI</c>).</summary>
    public double ArcChance { get; init; } = 30;

    /// <summary>Most players one bolt goes for (<c>MaxPlayersToHitPerLightningStrike</c>).</summary>
    public int MostPlayers { get; init; } = 4;

    /// <summary>Most ARCs one bolt goes for (<c>MaxAIToHitPerLightningStrike</c>).</summary>
    public int MostArcs { get; init; } = 2;

    /// <summary>How far from the middle of a bolt the ARCs it goes for are at most (<c>LightningRadiusForNeabyAI</c>).</summary>
    public double ArcReach { get; init; } = 5000;

    /// <summary>Seconds after a strike went for an ARC before another one does (<c>LightningCooldownWhenTargetAI</c>).</summary>
    public double ArcCooldownSeconds { get; init; } = 90;

    /// <summary>Seconds after a player spawned before strikes go for them (<c>MinTimeAliveForPlayerUntilTheyBecomeTargetable</c>).</summary>
    public double SafeSeconds { get; init; } = 90;

    /// <summary>Seconds after a strike went for a player during which others miss them by more (<c>LightningInaccuracyTimerWhenTargetPlayer</c>).</summary>
    public double WideSeconds { get; init; } = 35;

    /// <summary>How far a strike misses a player who stands still (<c>MinLightningStrikePlayerInaccuracyWhenStanding</c>, <c>Max…</c>).</summary>
    public NumberRange StandingMiss { get; init; } = new(350, 500);

    /// <summary>How far one misses a player another strike went for a short while ago (<c>MinLightningStrikePlayerInaccuracyIfOnTimer</c>, <c>Max…</c>).</summary>
    public NumberRange WideMiss { get; init; } = new(1500, 2500);

    /// <summary>How far ahead of a moving player a strike falls at most (<c>PlayerPredictionMaxDistance</c>).</summary>
    public double MostLead { get; init; } = 900;

    /// <summary>Degrees such a strike falls to the side of the player's way (<c>MinAnglePlayerPrediction</c>, <c>MaxAnglePlayerPrediction</c>).</summary>
    public NumberRange LeadDegrees { get; init; } = new(5, 45);

    /// <summary>Seconds a strike waits for a player who is looting, vaulting or stunned (<c>LightningPlayerDelayHigh</c>).</summary>
    public double LongRespiteSeconds { get; init; } = 0.9;

    /// <summary>Seconds it waits for a player using something else (<c>LightningPlayerDelayMedium</c>).</summary>
    public double RespiteSeconds { get; init; } = 0.6;

    /// <summary>Seconds it waits for a player low on stamina or health (<c>LightningPlayerDelayLow</c>).</summary>
    public double ShortRespiteSeconds { get; init; } = 0.3;

    /// <summary>
    /// How far from a strike players get its effect (<c>LightningStrikeStunRadius</c>), which for them is only shown; by the
    /// member's name ARCs are stunned there.
    /// </summary>
    public double ShockRadius { get; init; } = 400;

    /// <summary>Class path of the effect those players get (<c>PlayerLightningGameplayEffect</c>), or null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ShockEffect { get; init; }

    /// <summary>Data asset path of the item a strike leaves now and then, Fossilized Lightning (<c>FossilizedItemDataAsset</c>), or null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Fossil { get; init; }

    /// <summary>
    /// Class path of the component attached to a Fossilized Lightning pickup so it glows
    /// (<c>FossilizedLightningComponentClass</c>), or null for none.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FossilGlow { get; init; }

    /// <summary>Seconds between two strikes that leave one (<c>FossilizedLightningSpawnInterval</c>).</summary>
    public double FossilEverySeconds { get; init; } = 120;

    /// <summary>Seconds one lies in the raid before it vanishes (<c>FossilizedLightningLifetime</c>).</summary>
    public double FossilSeconds { get; init; } = 600;
}

/// <summary>What a lightning strike does where it hits.</summary>
/// <param name="Effect">Class path of its gameplay effect (<c>GroundImpactGameplayEffect</c>).</param>
/// <param name="Damage">The damage of each type at the full share, before the target's modifiers.</param>
/// <param name="Area">Where it reaches and how it weakens (<c>LightningStrikeGroundImpactTargetType</c>).</param>
public sealed record LightningImpact(string Effect, IReadOnlyList<ArcAttackDamage> Damage, BlastArea Area);

/// <summary>A range a number is picked from.</summary>
/// <param name="Least">The least it can be.</param>
/// <param name="Most">The most it can be.</param>
public readonly record struct NumberRange(double Least, double Most)
{
    /// <summary>The number at a share of the range.</summary>
    /// <param name="share">The share, 0 to 1.</param>
    /// <returns>The number.</returns>
    public double At(double share) => Least + ((Most - Least) * share);
}

/// <summary>A place of a map a lightning storm stands over for the whole raid (<c>AElectromagneticLightningStormPlacement</c>).</summary>
/// <param name="Cell">Package of the level it is placed in.</param>
/// <param name="Actor">Name of the actor in that level.</param>
/// <param name="Center">Its middle, in world centimetres.</param>
/// <param name="Radius">How far the storm reaches around it, in centimetres.</param>
public sealed record StormPoint(string Cell, string Actor, Vector3D Center, double Radius)
{
    /// <summary><c>Radius</c> of the script's defaults.</summary>
    public const double DefaultRadius = 10000;

    /// <summary>Data layer that streams it, or <see langword="null"/> (left out of the table) when it is always present.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DataLayer { get; init; }
}
