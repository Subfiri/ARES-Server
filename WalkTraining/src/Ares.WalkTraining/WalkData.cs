using Ares.Common.Game.Content;
using Ares.Common.GameData;

namespace Ares.WalkTraining;

/// <summary>What the places and the ARCs come from: a person's own game data and ARES's content.</summary>
/// <param name="Directory">The game data's folder.</param>
/// <param name="Game">The game data.</param>
/// <param name="Content">ARES's content.</param>
public sealed record WalkData(string Directory, GameDataSet Game, AresContent Content)
{
    /// <summary>Loads both.</summary>
    /// <param name="directory">The game data's folder.</param>
    /// <param name="content">The content folder; the one next to the program by default.</param>
    /// <returns>Them, with every map.</returns>
    public static WalkData Load(string directory, string? content = null) =>
        new(directory, GameDataSet.Load(directory), AresContent.Load(content ?? Path.Combine(AppContext.BaseDirectory, "content")));
}
