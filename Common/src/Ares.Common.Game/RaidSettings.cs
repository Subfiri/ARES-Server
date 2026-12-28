namespace Ares.Common.Game;

/// <summary>
/// Plain raid values the game files do not hold: <c>ares-host.conf</c> sets them (each defaults to the constant below)
/// and Host passes them to every Raid it starts.
/// </summary>
/// <param name="LootCullDistance">
/// Distance within which a loot container is relevant to a player, in centimetres. A container is dormant from its
/// spawn: a player gets it once it is relevant, then each change of its state.
/// </param>
/// <param name="ExtractionSeconds">Seconds an elevator stays ready (doors open) before it leaves on its own.</param>
/// <param name="ExtractionReadySeconds">Seconds from the end of an elevator's call to its doors opening.</param>
/// <param name="ExploitTrapResetSeconds">
/// Seconds a locked room's exploit prevention area keeps firing after the last player left it (its jets fire while a
/// player is inside the still-locked room); 0 turns the trap off.
/// </param>
/// <param name="HatchOpenSeconds">
/// Seconds an unlocked raider hatch stays open before it closes and needs a key again; a player already leaving through
/// it still gets out.
/// </param>
public sealed record RaidSettings(int LootCullDistance, int ExtractionSeconds, int ExtractionReadySeconds, int ExploitTrapResetSeconds, int HatchOpenSeconds)
{
    /// <summary>Default of <see cref="LootCullDistance"/>.</summary>
    public const int DefaultLootCullDistance = 20000;

    /// <summary>Default of <see cref="ExtractionSeconds"/>.</summary>
    public const int DefaultExtractionSeconds = 120;

    /// <summary>Default of <see cref="ExtractionReadySeconds"/>.</summary>
    public const int DefaultExtractionReadySeconds = 45;

    /// <summary>Default of <see cref="ExploitTrapResetSeconds"/>: the area's own reset time (<c>TimeToReset</c>).</summary>
    public const int DefaultExploitTrapResetSeconds = 10;

    /// <summary>Default of <see cref="HatchOpenSeconds"/>: the hatch settings' own extraction time (<c>DefaultExtractionTime</c>).</summary>
    public const int DefaultHatchOpenSeconds = 15;

    /// <summary>Default of <see cref="OverweightSlowdownPercent"/>: the slowdown of the official servers.</summary>
    public const int DefaultOverweightSlowdownPercent = 25;

    /// <summary>
    /// Speed a raider loses from their carrying limit on, in percent, however far above it they are. From 30 above it they
    /// can also only walk and not jump. Stamina recharges more slowly above the limit too, by the same amount for every
    /// value from 1 to 90. 0 turns all effects of carrying too much off, the slower recharge included.
    /// </summary>
    public int OverweightSlowdownPercent { get; init; } = DefaultOverweightSlowdownPercent;

    /// <summary>Default of <see cref="ShieldSkillSlowdownPercent"/>: a guess, since only the official servers hold the value.</summary>
    public const int DefaultShieldSkillSlowdownPercent = 50;

    /// <summary>
    /// Share of a shield's slowdown a raider with the skill Used To The Weight still feels, in percent: 100 makes the skill
    /// do nothing, 0 takes the whole slowdown away.
    /// </summary>
    public int ShieldSkillSlowdownPercent { get; init; } = DefaultShieldSkillSlowdownPercent;

    /// <summary>Default of <see cref="GearWearRate"/>: as on the official servers.</summary>
    public const double DefaultGearWearRate = 1;

    /// <summary>Greatest <see cref="GearWearRate"/>.</summary>
    public const double MaxGearWearRate = 100;

    /// <summary>
    /// How fast everything that loses durability in a raid wears (weapons, shields, tools): 1 as on the official servers,
    /// 0 never, 2 twice as fast.
    /// </summary>
    public double GearWearRate { get; init; } = DefaultGearWearRate;

    /// <summary>Greatest <see cref="StartElapsedSeconds"/>.</summary>
    public const int MaxStartElapsedSeconds = 1800;

    /// <summary>
    /// Seconds a raid has already run when it starts: its clock, world time, weather and elevators are where they would be
    /// by then. Meant for trying out the end of a raid without waiting for it; 0 starts raids at their full time.
    /// </summary>
    public int StartElapsedSeconds { get; init; }

    /// <summary>The settings with every default.</summary>
    public static RaidSettings Default { get; } = new(DefaultLootCullDistance, DefaultExtractionSeconds, DefaultExtractionReadySeconds,
        DefaultExploitTrapResetSeconds, DefaultHatchOpenSeconds);
}
