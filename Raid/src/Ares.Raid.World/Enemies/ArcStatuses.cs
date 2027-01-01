using Ares.Structs.Game;

namespace Ares.Raid.World.Enemies;

/// <summary>What an ARC is known to be or do by tags of its ability system, which its clients act on.</summary>
[Flags]
public enum ArcStatuses : byte
{
    /// <summary>Nothing of it.</summary>
    None = 0,

    /// <summary>Tracker Rounds marked it.</summary>
    Tagged = 1,

    /// <summary>It climbs, or hangs on a ceiling (<see cref="GameNames.ArcStatusTags.WallGrabbing"/>).</summary>
    WallGrabbing = 2,

    /// <summary>It jumps or lets itself drop, from its warning until it is down (<see cref="GameNames.ArcStatusTags.JumpBehavior"/>).</summary>
    JumpBehavior = 4,

    /// <summary>It took off and is not down yet (<see cref="GameNames.ArcStatusTags.Jumping"/>).</summary>
    Jumping = 8,

    /// <summary>It holds on to a player (<see cref="GameNames.ArcStatusTags.Grabbing"/>).</summary>
    Grabbing = 16,

    /// <summary>Its feet are off the ground in a jump, and make no dust or noise (<see cref="GameNames.ArcStatusTags.FeetSilent"/>).</summary>
    FeetSilent = 32,

    /// <summary>It is a ball that holds its place or brakes for it, and keeps its insides upright (<see cref="GameNames.ArcStatusTags.Stabilized"/>).</summary>
    Stabilized = 64,
}

/// <summary>The tags of <see cref="ArcStatuses"/>.</summary>
internal static class ArcStatusTags
{
    private static readonly (ArcStatuses Status, string Tag)[] s_tags =
    [
        (ArcStatuses.Tagged, GameNames.TaggedTags.Tagged),
        (ArcStatuses.WallGrabbing, GameNames.ArcStatusTags.WallGrabbing),
        (ArcStatuses.JumpBehavior, GameNames.ArcStatusTags.JumpBehavior),
        (ArcStatuses.Jumping, GameNames.ArcStatusTags.Jumping),
        (ArcStatuses.Grabbing, GameNames.ArcStatusTags.Grabbing),
        (ArcStatuses.FeetSilent, GameNames.ArcStatusTags.FeetSilent),
        (ArcStatuses.Stabilized, GameNames.ArcStatusTags.Stabilized),
    ];

    /// <summary>The names of the tags of some statuses.</summary>
    /// <param name="statuses">The statuses.</param>
    /// <returns>The tags' names, one per status.</returns>
    public static IEnumerable<string> Of(ArcStatuses statuses) => s_tags.Where(each => (statuses & each.Status) != ArcStatuses.None).Select(static each => each.Tag);
}
