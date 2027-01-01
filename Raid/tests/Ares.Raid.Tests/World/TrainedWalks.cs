using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>The ways of walking ARCs learned, from the game data the real-data tests read.</summary>
internal static class TrainedWalks
{
    private static readonly Lazy<RaidGameData> s_game =
        new(() => new RaidGameData(RealGameData.Data, RealGameData.Dam, ShippedContent.Value, weights: RealGameData.Weights), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The Dam's raid rules, with every ARC walking as it learned to; skips the calling test when the game data does not hold how.</summary>
    public static RaidGameData Game
    {
        get
        {
            _ = Of(Arcs.Leaper);
            return s_game.Value;
        }
    }

    /// <summary>The ways of walking of an ARC; skips the calling test when the game data does not hold them.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>Its ways of walking.</returns>
    public static ArcTrainedGaits Of(ArcClass arc)
    {
        _ = RealGameData.Require();
        ArcTrainedGaits? gaits = s_game.Value.ArcBuilds[arc].Gaits;
        Assert.SkipWhen(gaits is null, $"The game data was extracted without an older copy of the game, which holds how the {arc.Name} learned to walk");
        return gaits;
    }
}
