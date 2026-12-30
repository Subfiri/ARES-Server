using System.Text.Json.Serialization;

namespace Ares.Structs.Game.Inventory;

/// <summary>Known technical names for homing cluster rocket throwables.</summary>
public static class HomingCluster
{
    /// <summary>Seeker Grenade item technical name.</summary>
    public const string SeekerGrenadeTechnicalName = "DA_Item_HomingMissileGrenade";

    /// <summary>Wolfpack item technical name.</summary>
    public const string WolfpackTechnicalName = "DA_Item_ScatterMissileGrenade";
}

/// <summary>
/// Extracted homing cluster rocket parameters for a scatter-missile throwable
/// (<c>UWolfpackScatterWorldItemComponent</c> / <c>UScatterWorldItemComponent</c> / <c>UWolfpackHomingWorldItemComponent</c>).
/// </summary>
/// <param name="Count">Number of sub-munition rockets spawned on detonation (<c>ScatterAmount</c>).</param>
/// <param name="SearchRadius">Maximum distance from detonation to acquire valid ARC targets, in centimetres (<c>SearchRadius</c>).</param>
/// <param name="TargetingRadiusBeyondFirstTarget">
/// Optional maximum distance from the first (closest) acquired target for additional targets, in centimetres
/// (<c>TargetingRadiusBeyondFirstTarget</c>); 0 disables this secondary filter.
/// </param>
/// <param name="MissilesToBigEnemy">Preferred rockets assigned to high-threat ARCs (<c>MissilesToBigEnemy</c>); 0 uses round-robin distribution.</param>
/// <param name="TargetDelaySeconds">Delay before homing guidance engages, in seconds (<c>TargetDelay</c>).</param>
/// <param name="SubMunitionBlast">Blast definition for each spawned sub-munition rocket, if extracted.</param>
public sealed record HomingClusterSpec(
    int Count,
    double SearchRadius,
    double TargetingRadiusBeyondFirstTarget = 0,
    int MissilesToBigEnemy = 0,
    double TargetDelaySeconds = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JumpMineBlast? SubMunitionBlast = null);
