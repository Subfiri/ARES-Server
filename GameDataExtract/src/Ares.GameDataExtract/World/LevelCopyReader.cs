using System.Collections.Immutable;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads the copies of levels that a map gives its first player (<see cref="LevelCopies"/>): the levels its game mode's
/// class default names, at the place that player gets.
/// </summary>
internal static class LevelCopyReader
{
    /// <summary>The copies of the map whose persistent level is <paramref name="persistent"/>, the level with what never changes first.</summary>
    /// <exception cref="InvalidDataException">The map's game mode copies no levels, or names none.</exception>
    public static ImmutableArray<LevelCopy> Read(MapRuleSources sources, CookedPackage persistent)
    {
        string gameMode = MapGameModeReader.GameModeClass(sources, persistent, MapWorldReader.Read(persistent));
        if (MapGameModeReader.ScriptClass(sources, gameMode) != ScriptWiring.OnboardingGameMode)
        {
            throw new InvalidDataException($"{persistent.Name} has no streaming cells and its game mode {gameMode} copies no levels");
        }

        PropertyBag worlds = sources.Members(MapGameModeReader.ClassDefault(sources, gameMode), LevelCopies.StaticWorldMember, LevelCopies.DynamicWorldMember);
        Vector3D location = LevelCopies.Location(LevelCopies.FirstOnboardingPlace, LevelCopies.OnboardingPlaces);
        return
        [
            Copy(LevelCopies.StaticWorldMember, LevelCopies.StaticName(LevelCopies.FirstOnboardingPlace)),
            Copy(LevelCopies.DynamicWorldMember, LevelCopies.DynamicName(LevelCopies.FirstOnboardingPlace)),
        ];

        LevelCopy Copy(string member, string name) => worlds.Get(member, SoftObjectPath.Null) is { IsNull: false } world
            ? new LevelCopy(world.PackageName, world.AssetName, name, location)
            : throw new InvalidDataException($"The game mode {gameMode} names no {member}");
    }
}
