namespace Ares.Structs.Backend.Progression;

/// <summary>
/// Persistence asset ids for match, combat, exploration, and teamwork XP/score events decoded from the game Paks
/// (<c>DA_Persistence_XP_*</c> assets under <c>/Game/Pioneer/Online/Score/</c>).
/// </summary>
public static class XpScoreTrackingItems
{
    /// <summary><c>DA_Persistence_XP_Combat_Baron_Slayer</c> (<c>Online.XP.Combat.Kill.Wasabi</c>).</summary>
    public const long CombatBaronSlayer = -2009357967;

    /// <summary><c>DA_Persistence_XP_Combat_DoubleKill</c> (<c>Online.XP.Combat.DoubleKill</c>).</summary>
    public const long CombatDoubleKill = 1143260219;

    /// <summary><c>DA_Persistence_XP_Combat_Kill</c> (<c>Online.XP.Combat.Kill</c>).</summary>
    public const long CombatKill = 1599065380;

    /// <summary><c>DA_Persistence_XP_Combat_MeleeKill</c> (<c>Online.XP.Combat.MeleeKill</c>).</summary>
    public const long CombatMeleeKill = -1847396174;

    /// <summary><c>DA_Persistence_XP_Combat_QuadrupleKill</c> (<c>Online.XP.Combat.QuadrupleKill</c>).</summary>
    public const long CombatQuadrupleKill = -1013580400;

    /// <summary><c>DA_Persistence_XP_Combat_Queen_Slayer</c> (<c>Online.XP.Combat.Kill.Catnip</c>).</summary>
    public const long CombatQueenSlayer = 1209006446;

    /// <summary><c>DA_Persistence_XP_Combat_Scrap_Assist</c> (<c>Online.XP.Combat.Assist.ScrapAssist</c>).</summary>
    public const long CombatScrapAssist = 1629287690;

    /// <summary><c>DA_Persistence_XP_Combat_Stun_Boss</c> (<c>Online.XP.Combat.Stun.Boss</c>).</summary>
    public const long CombatStunBoss = -283218067;

    /// <summary><c>DA_Persistence_XP_Combat_Stun_Minion</c> (<c>Online.XP.Combat.Stun.Minion</c>).</summary>
    public const long CombatStunMinion = -1590370416;

    /// <summary><c>DA_Persistence_XP_Combat_TripleKill</c> (<c>Online.XP.Combat.TrippleKill</c>).</summary>
    public const long CombatTripleKill = -684009575;

    /// <summary><c>DA_Persistence_XP_Exploration_Activate_Outpost</c> (<c>Online.XP.Exploration.Activate.Outpost</c>).</summary>
    public const long ExplorationActivateOutpost = 879439524;

    /// <summary><c>DA_Persistence_XP_Exploration_Activate_Radar</c> (<c>Online.XP.Exploration.Activate.Radar</c>).</summary>
    public const long ExplorationActivateRadar = -1891476527;

    /// <summary><c>DA_Persistence_XP_Exploration_Craft_FirstSchematic</c> (<c>Online.XP.Exploration.Craft.FirstSchematic</c>).</summary>
    public const long ExplorationCraftFirstSchematic = 1317228262;

    /// <summary><c>DA_Persistence_XP_Exploration_Craft_LegendarySchematic</c> (<c>Online.XP.Exploration.Craft.LegendarySchematic</c>).</summary>
    public const long ExplorationCraftLegendarySchematic = 787294154;

    /// <summary><c>DA_Persistence_XP_Match_Defeat</c> (<c>Online.XP.Match.Defeat</c>).</summary>
    public const long MatchDefeat = 2105460563;

    /// <summary><c>DA_Persistence_XP_Match_Victory</c> (<c>Online.XP.Match.Victory</c>).</summary>
    public const long MatchVictory = -772212335;

    /// <summary><c>DA_Persistence_XP_Teamwork_Heal_OtherPlayer</c> (<c>Online.XP.Teamwork.Heal.OtherPlayer</c>).</summary>
    public const long TeamworkHealOtherPlayer = 1043624992;

    /// <summary><c>DA_Persistence_XP_Teamwork_Heal_SquadMate</c> (<c>Online.XP.Teamwork.Heal.SquadMate</c>).</summary>
    public const long TeamworkHealSquadMate = 448707327;

    /// <summary><c>DA_Persistence_XP_Teamwork_Revive_OtherPlayer</c> (<c>Online.XP.Teamwork.Revive.OtherPlayer</c>).</summary>
    public const long TeamworkReviveOtherPlayer = 1834958127;

    /// <summary><c>DA_Persistence_XP_Teamwork_Revive_SquadMate</c> (<c>Online.XP.Teamwork.Revive.SquadMate</c>).</summary>
    public const long TeamworkReviveSquadMate = -85697512;

    /// <summary><c>DA_Persistence_XP_Teamwork_SquadSavior</c> (<c>Online.XP.Teamwork.SquadSurvivor</c>).</summary>
    public const long TeamworkSquadSavior = 1341503804;
}
