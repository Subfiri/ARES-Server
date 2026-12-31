namespace Ares.Common.Game.Codex;

/// <summary>Checks of the lists of Codex texts that Host and Raid tell each other.</summary>
public static class CodexTextLists
{
    /// <summary>Most texts in a list, far above what the Codex has.</summary>
    public const int Maximum = 4096;

    /// <summary>Whether a list is well formed: every id above zero, and none twice.</summary>
    /// <param name="texts">The ids of the texts.</param>
    public static bool Valid(IReadOnlyList<int>? texts) =>
        texts is { Count: <= Maximum } && texts.All(text => text > 0) && texts.Distinct().Count() == texts.Count;
}
