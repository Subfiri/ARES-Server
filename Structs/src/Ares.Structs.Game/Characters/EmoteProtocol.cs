using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.Characters;

/// <summary>
/// How a character's emotes reach the server and the other clients: the character's emote component, the emote ability
/// that plays the chosen emote. While it runs, the ability gives its character the tag
/// <see cref="GameNames.NetworkTags.AbilityEmote"/> (its activation-owned tag), which other clients see in the character's
/// tag counts (<see cref="GameplayTagCountDelta"/>); their animation graphs play the emote's animation only then.
/// </summary>
public static class EmoteProtocol
{
    /// <summary>Object name of the character's emote component.</summary>
    public const string ComponentName = "EmoteComponent";

    /// <summary>Class of the character's emote component.</summary>
    public const string ComponentClass = ClassPaths.EmoteComponent;

    /// <summary>Package of the emote ability class (one of <see cref="DefaultAbilities.Raider"/>).</summary>
    public const string AbilityPackage = "/Script/Angelscript";

    /// <summary>Name of the emote ability class.</summary>
    public const string AbilityClassName = "EmoteAbility";

    /// <summary>The emote type of sprays, which a client leaves out of its fallback emote list while sprays are disabled.</summary>
    public const string SprayType = "EmoteType.Spray";

    /// <summary>The emote type of the emotes for a camera that is turned to the raider; a client keeps only these in its list of selfie emotes.</summary>
    public const string SelfieType = "EmoteType.Selfie";

    /// <summary>Item type of an emote's menu description.</summary>
    public const string ItemType = "Emote";

    /// <summary>Item type of the menu descriptions of the items that hold a character's emote wheels.</summary>
    public const string StructureItemType = "CharacterExpressionStructure";
}

/// <summary>Who a quick reply's voice line is for (<c>EEmoteQuickReplyDialogueState</c>), as an emote's dialogue data carries it.</summary>
public enum EmoteQuickReplyState : byte
{
    /// <summary>No quick reply: the emote's ordinary voice line.</summary>
    None,

    /// <summary>A reply heard by the squad.</summary>
    Squad,

    /// <summary>A reply heard by everyone around.</summary>
    Global,
}

/// <summary>Who a ping or a quick reply goes to (<c>EPioneerPingBroadcastType</c>).</summary>
public enum PingBroadcastType : byte
{
    /// <summary>The squad.</summary>
    Squad,

    /// <summary>Everyone.</summary>
    Global,
}
