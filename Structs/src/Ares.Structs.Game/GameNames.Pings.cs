using Ares.Structs.Game.World;

namespace Ares.Structs.Game;

/// <summary>The game names pings use.</summary>
public static partial class GameNames
{
    /// <summary>Gameplay tags that add to a ping's spoken line, or name what it is on.</summary>
    public static class PingTags
    {
        /// <summary>A raider of another squad.</summary>
        public const string EnemyRaider = "DialogueBucketParameter.Enemy.Raider";

        /// <summary>A squadmate.</summary>
        public const string Squadmate = "DialogueBucketParameter.Squadmate";

        /// <summary>A downed raider.</summary>
        public const string Downed = "DialogueBucketParameter.DBNO";

        /// <summary>A dead raider.</summary>
        public const string Dead = "DialogueBucketParameter.Dead";

        /// <summary>A broken ARC that can be searched.</summary>
        public const string Scavengeable = "DialogueBucketParameter.Scavengeable";

        /// <summary>The object tag of a broken ARC that can be searched.</summary>
        public const string Scavenge = "Item.Scavenge";

        /// <summary>A line that whoever is near hears too.</summary>
        public const string Global = "DialogueParameter.BroadcastType.Global";
    }

    /// <summary>Texts pings show that belong to no object.</summary>
    public static class PingTexts
    {
        /// <summary>The marker a player sets on the map.</summary>
        public static GameText Waypoint { get; } = new("/Game/Pioneer/UI/Localization/ST_Map.ST_Map", "ID_MARKER_WAYPOINT");

        /// <summary>A broken ARC that can be searched; the ARC's name is filled in.</summary>
        public static GameText ScavengeableArc { get; } = new("/Game/Pioneer/UI/Localization/ST_Ping.ST_Ping", "ID_PING_SCAVENGABLE_ENEMY_PART");
    }

    /// <summary>Class of a door, whose ping information is that of every door.</summary>
    public const string DoorClass = "/Game/Pioneer/Interactables/Doors/BP_InteractiveSecurityDoor.BP_InteractiveSecurityDoor_C";

    /// <summary>Class whose ping information carries the dead-raider icon and title.</summary>
    public const string DeadRaiderClass = "/Game/Pioneer/Maps/Onboarding/Gameplay/BP_DownedRaider_Onboarding.BP_DownedRaider_Onboarding_C";
}
