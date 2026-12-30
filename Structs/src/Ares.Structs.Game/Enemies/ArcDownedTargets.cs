namespace Ares.Structs.Game.Enemies;

/// <summary>
/// The game's rules for downed raiders as targets of ARCs. In a raid of players against players and ARCs a raider who goes
/// down is out of the fight at once. In one against the ARCs only (PvE) they stay in it for as long as they keep moving: the
/// ARC goes by the speed it saw them move at on average since they went down.
/// </summary>
public static class ArcDownedTargets
{
    /// <summary>Average speed below which a downed raider the ARC has identified is out of the fight, in centimetres per second.</summary>
    public const double IdentifiedSpeed = 10;

    /// <summary>Average speed below which a downed raider the ARC has not identified is out of the fight, in centimetres per second.</summary>
    public const double UnidentifiedSpeed = 60;

    /// <summary><c>UAITargetingBase.DBNOAlertnessFactor</c>: what an ARC's awareness of a downed raider counts when it picks a target.</summary>
    public const double AwarenessFactor = 0.1;
}
