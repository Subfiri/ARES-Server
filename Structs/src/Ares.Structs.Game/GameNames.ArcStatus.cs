namespace Ares.Structs.Game;

/// <summary>The game names of what an ARC is doing.</summary>
public static partial class GameNames
{
    /// <summary>Gameplay tags of an ARC's ability system that say what its body does, by tag name; clients choose its poses by them.</summary>
    public static class ArcStatusTags
    {
        /// <summary>It is about to jump or to let itself drop, or does.</summary>
        public const string JumpBehavior = "AI.Behavior.Jump";

        /// <summary>It is in the air of a jump or a drop.</summary>
        public const string Jumping = "Status.Jumping";

        /// <summary>It climbs, or hangs on a wall or a ceiling.</summary>
        public const string WallGrabbing = "Status.WallGrabbing";

        /// <summary>It holds on to a player.</summary>
        public const string Grabbing = "Status.Grabbing";

        /// <summary>A rolling one holds its place, from the moment it brakes until it sets off.</summary>
        public const string Stabilized = "Status.Stability.Active";

        /// <summary>A Leaper's feet make neither dust nor noise.</summary>
        public const string FeetSilent = "Bullcrab.CollisionEffects.Blocked";
    }

    /// <summary>Gameplay cues of the jump of an ARC that walks, by tag name.</summary>
    public static class ArcJumpCues
    {
        /// <summary>It takes off.</summary>
        public const string Takeoff = "GameplayCue.Ability.Jump.Takeoff";

        /// <summary>It lands.</summary>
        public const string Impact = "GameplayCue.Ability.Jump.Impact";
    }
}
