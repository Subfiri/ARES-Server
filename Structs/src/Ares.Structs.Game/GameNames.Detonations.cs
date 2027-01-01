namespace Ares.Structs.Game;

/// <summary>The game names of how loud throwables are.</summary>
public static partial class GameNames
{
    /// <summary>Gameplay tags of how loud a throwable is to ARCs, by tag name.</summary>
    public static class DetonationTags
    {
        /// <summary>A throwable that opens without a bang, such as one full of gas.</summary>
        public const string Air = "AI.Audio.Detonation.Air";

        /// <summary>An electric shock.</summary>
        public const string Emp = "AI.Audio.Detonation.EMP";

        /// <summary>A small explosion.</summary>
        public const string Small = "AI.Audio.Explosion.Small";

        /// <summary>An ordinary explosion.</summary>
        public const string Medium = "AI.Audio.Explosion.Medium";

        /// <summary>A large explosion.</summary>
        public const string Large = "AI.Audio.Explosion.Large";

        /// <summary>A toy that squeaks.</summary>
        public const string Toy = "AI.Audio.SoundTrap.Loud";

        /// <summary>A Lure Grenade that calls.</summary>
        public const string Lure = "AI.Audio.SoundTrap.Quiet";
    }
}
