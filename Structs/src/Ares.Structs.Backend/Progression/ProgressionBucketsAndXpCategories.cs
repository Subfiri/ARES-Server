namespace Ares.Structs.Backend.Progression;

/// <summary>
/// Persistence asset ids for progression XP and session-score buckets decoded from the game Paks
/// (<c>DA_Persistence_*</c> assets under <c>/Game/Pioneer/Online/Buckets/</c>).
/// </summary>
public static class ProgressionBucketTrackingItems
{
    /// <summary><c>DA_Persistence_ArmorXP</c> (<c>Online.Bucket.XP.Armor</c>).</summary>
    public const long ArmorXp = -1083540236;

    /// <summary><c>DA_Persistence_CareerXP</c> (<c>Online.Bucket.XP.Career</c>).</summary>
    public const long CareerXp = -431251557;

    /// <summary><c>DA_Persistence_FirearmXP</c> (<c>Online.Bucket.XP.Firearm</c>).</summary>
    public const long FirearmXp = 1956168178;

    /// <summary><c>DA_Persistence_LauncherXP</c> (<c>Online.Bucket.XP.Launcher</c>).</summary>
    public const long LauncherXp = 240513302;

    /// <summary><c>DA_Persistence_SchematicXP</c> (<c>Online.Bucket.XP.Schematic</c>).</summary>
    public const long SchematicXp = 1585430599;

    /// <summary><c>DA_Persistence_SessionScore</c> (<c>Online.Bucket.SessionScore</c>).</summary>
    public const long SessionScore = 732183126;
}

/// <summary>
/// Persistence asset ids for XP event categories and XP points decoded from the game Paks
/// (<c>DA_XPEventCategory_*</c> and <c>DA_Persistence_XP_Points</c> under <c>/Game/Pioneer/Online/XP/</c>).
/// </summary>
public static class XpEventCategoryTrackingItems
{
    /// <summary><c>DA_XPEventCategory_DamageARC</c> (<c>Online.XP.Category.DamageARC</c>).</summary>
    public const long DamageArc = 855087851;

    /// <summary><c>DA_XPEventCategory_DamageRaider</c> (<c>Online.XP.Category.DamageRaider</c>).</summary>
    public const long DamageRaider = 1140118489;

    /// <summary><c>DA_XPEventCategory_Explore</c> (<c>Online.XP.Category.Explore</c>).</summary>
    public const long Explore = 697961490;

    /// <summary><c>DA_XPEventCategory_Extract</c> (<c>Online.XP.Category.Extract</c>).</summary>
    public const long Extract = 547312144;

    /// <summary><c>DA_XPEventCategory_KillARC</c> (<c>Online.XP.Category.KillARC</c>).</summary>
    public const long KillArc = 1416318030;

    /// <summary><c>DA_XPEventCategory_KillAssistARC</c> (<c>Online.XP.Category.KillAssistARC</c>).</summary>
    public const long KillAssistArc = 1561021028;

    /// <summary><c>DA_XPEventCategory_KillAssistRaider</c> (<c>Online.XP.Category.KillAssistRaider</c>).</summary>
    public const long KillAssistRaider = -223802250;

    /// <summary><c>DA_XPEventCategory_KillRaider</c> (<c>Online.XP.Category.KillRaider</c>).</summary>
    public const long KillRaider = -318222809;

    /// <summary><c>DA_XPEventCategory_QuestObjective</c> (<c>Online.XP.Category.QuestObjective</c>).</summary>
    public const long QuestObjective = 1401999579;

    /// <summary><c>DA_XPEventCategory_Scavenge</c> (<c>Online.XP.Category.Scavenge</c>).</summary>
    public const long Scavenge = -242733869;

    /// <summary><c>DA_XPEventCategory_TimeOnSurface</c> (<c>Online.XP.Category.TimeOnSurface</c>).</summary>
    public const long TimeOnSurface = -1572594887;

    /// <summary><c>DA_Persistence_XP_Points</c> (<c>Online.Item.CraftingPart.Currency.XP</c>).</summary>
    public const long XpPoints = 1672558715;
}
