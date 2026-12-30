namespace Ares.Structs.Game.Pings;

/// <summary>What a ping says (the game's <c>EPioneerPingIntent</c>).</summary>
public enum PingIntent
{
    /// <summary>Whatever the player pointed at: an enemy, an object, or a place.</summary>
    Default,

    /// <summary>A reply: agreed.</summary>
    Accept,

    /// <summary>A reply: refused.</summary>
    Reject,

    /// <summary>The player takes their own ping off.</summary>
    Removed,

    /// <summary>Attack this.</summary>
    Attack,

    /// <summary>The player needs ammunition.</summary>
    NeedAmmo,

    /// <summary>An item lying in the world.</summary>
    Item,

    /// <summary>A place.</summary>
    Location,

    /// <summary>A direction.</summary>
    Direction,

    /// <summary>Danger here.</summary>
    Warning,

    /// <summary>Something was heard here.</summary>
    AudioHeard,

    /// <summary>Someone has been here.</summary>
    SomeonesBeenHere,

    /// <summary>Gather here.</summary>
    Regroup,

    /// <summary>The player watches this.</summary>
    Watching,

    /// <summary>The player loots here.</summary>
    Looting,

    /// <summary>Stay away from this.</summary>
    Avoid,

    /// <summary>The player needs healing.</summary>
    NeedHeal,

    /// <summary>The player will heal.</summary>
    WillHeal,

    /// <summary>The marker a player sets on the map.</summary>
    Pin,

    /// <summary>The player needs a weapon.</summary>
    NeedWeapon,

    /// <summary>An item the player looks for.</summary>
    TrackedItem,

    /// <summary>A quest's goal.</summary>
    Quest,

    /// <summary>An item in the player's inventory.</summary>
    InventoryItem,

    /// <summary>A reply to an item: mine.</summary>
    Dibs,

    /// <summary>A reply to an item: not mine after all.</summary>
    Decline,

    /// <summary>The player needs a shield.</summary>
    NeedShield,

    /// <summary>The player needs a shield recharger.</summary>
    NeedShieldRecharger,
}

/// <summary>Who hears a ping's spoken line (the game's <c>EPioneerPingBroadcastType</c>); only the squad ever sees the ping.</summary>
public enum PingBroadcast
{
    /// <summary>The squad.</summary>
    Squad,

    /// <summary>The squad and whoever is near.</summary>
    Global,
}

/// <summary>What the location of a <see cref="NewPingRequest"/> is relative to (the engine's <c>ERelativeTransformSpace</c>).</summary>
public enum PingSpace
{
    /// <summary>The world.</summary>
    World,

    /// <summary>The object's actor, without its scale.</summary>
    Actor,

    /// <summary>The component the player pointed at.</summary>
    Component,

    /// <summary>The bone of the ARC's part the player pointed at.</summary>
    Part,
}

/// <summary>What a ping's description is about (the game's <c>EHoverDescriptionCategory</c>); the values servers send.</summary>
public enum PingCategory
{
    /// <summary>Nothing in particular.</summary>
    None = 0,

    /// <summary>An enemy.</summary>
    Enemy = 1,

    /// <summary>A player.</summary>
    Player = 3,

    /// <summary>A place.</summary>
    Location = 7,
}

/// <summary>The game's rules about ping kinds (its <c>PioneerPingIntent</c> functions).</summary>
public static class PingIntents
{
    private const double LongTimeout = 1800;

    /// <summary>How long a ping stays before it goes away by itself, in seconds.</summary>
    /// <param name="intent">Its kind.</param>
    /// <returns>The time.</returns>
    public static double Timeout(PingIntent intent) => intent switch
    {
        PingIntent.Default or PingIntent.Attack or PingIntent.Location or PingIntent.Warning or PingIntent.AudioHeard or PingIntent.SomeonesBeenHere
            or PingIntent.Watching or PingIntent.Looting or PingIntent.WillHeal => 15,
        PingIntent.NeedAmmo or PingIntent.NeedHeal => 10,
        PingIntent.Item or PingIntent.Avoid => 30,
        PingIntent.Regroup => 20,
        _ => LongTimeout,
    };

    /// <summary>Whether it answers another ping instead of being one.</summary>
    /// <param name="intent">The kind.</param>
    /// <returns>True for the four replies.</returns>
    public static bool IsReply(PingIntent intent) => intent is PingIntent.Accept or PingIntent.Reject or PingIntent.Dibs or PingIntent.Decline;

    /// <summary>Whether squadmates may answer a ping with a reply: agree or refuse most, claim an item.</summary>
    /// <param name="intent">The ping's kind.</param>
    /// <param name="reply">The reply.</param>
    /// <returns>True when the client offers that reply.</returns>
    public static bool Allows(PingIntent intent, PingIntent reply) => reply switch
    {
        PingIntent.Accept or PingIntent.Reject => intent is PingIntent.Default or PingIntent.Attack or PingIntent.NeedAmmo or PingIntent.Location or PingIntent.Regroup
            or PingIntent.Avoid or PingIntent.NeedHeal or PingIntent.WillHeal or PingIntent.Pin,
        PingIntent.Dibs or PingIntent.Decline => intent == PingIntent.Item,
        _ => false,
    };

    /// <summary>The dialogue intent tag for a ping's spoken line.</summary>
    /// <param name="intent">The ping's kind.</param>
    /// <returns>The name of the tag.</returns>
    public static string DialogueIntentTag(PingIntent intent) => intent switch
    {
        PingIntent.Accept => "DialogueIntent.Ping.Accept",
        PingIntent.Reject => "DialogueIntent.Ping.Reject",
        PingIntent.Removed => "DialogueIntent.Ping.Remove",
        PingIntent.Attack => "DialogueIntent.Ping.Attack",
        PingIntent.NeedAmmo or PingIntent.NeedWeapon or PingIntent.TrackedItem or PingIntent.NeedShield or PingIntent.NeedShieldRecharger => "DialogueIntent.Ping.Need",
        PingIntent.Item => "DialogueIntent.Ping.Item",
        PingIntent.Location => "DialogueIntent.Ping.Location",
        PingIntent.Direction => "DialogueIntent.Ping.Location.Cardinal",
        PingIntent.Warning => "DialogueIntent.Ping.Danger",
        PingIntent.AudioHeard => "DialogueIntent.Ping.HeardSomething",
        PingIntent.SomeonesBeenHere => "DialogueIntent.Ping.SomeonesBeenHere",
        PingIntent.Regroup => "DialogueIntent.Ping.Regroup",
        PingIntent.Watching => "DialogueIntent.Ping.Watching",
        PingIntent.Looting => "DialogueIntent.Ping.Looting",
        PingIntent.Avoid => "DialogueIntent.Ping.Avoid",
        PingIntent.NeedHeal => "DialogueIntent.Ping.Request.Heal",
        PingIntent.WillHeal => "DialogueIntent.Ping.Action.Heal",
        PingIntent.Pin => "DialogueIntent.Ping.Location.Moving",
        PingIntent.Quest => "DialogueIntent.Ping.Quest",
        PingIntent.InventoryItem => "DialogueIntent.Ping.Have",
        PingIntent.Dibs => "DialogueIntent.Ping.Dibs",
        PingIntent.Decline => "DialogueIntent.Ping.Decline",
        _ => "DialogueIntent.Ping",
    };

    /// <summary>The tag of what a ping's spoken line asks for, when its kind says that.</summary>
    /// <param name="intent">The ping's kind.</param>
    /// <returns>The name of the tag, or null for a kind that asks for nothing.</returns>
    public static string? DialogueItemTag(PingIntent intent) => intent switch
    {
        PingIntent.NeedWeapon => "DialogueBucketParameter.Item.Weapon",
        PingIntent.TrackedItem => "DialogueBucketParameter.Item",
        PingIntent.NeedShield => "DialogueBucketParameter.Item.Armor",
        PingIntent.NeedShieldRecharger => "DialogueBucketParameter.Item.ShieldOverTimePack",
        _ => null,
    };
}
