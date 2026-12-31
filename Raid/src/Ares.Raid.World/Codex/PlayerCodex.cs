using System.Collections.Immutable;
using Ares.Common.Game.Codex;
using Ares.Structs.Backend.Progression;

namespace Ares.Raid.World.Codex;

/// <summary>
/// The texts of the Codex a player can still unlock during a raid, until their raid ends (<see cref="Finish"/>). What they unlocked
/// stays theirs however the raid ends. The raid's game loop unlocks; the end may come from another thread.
/// </summary>
public sealed class PlayerCodex
{
    private readonly Lock _lock = new();
    private ImmutableArray<bool> _found;
    private IReadOnlyList<int>? _final;

    /// <summary>Starts a player's Codex in a raid.</summary>
    /// <param name="codex">The Codex.</param>
    /// <param name="locked">The ids of the texts the player has yet to unlock; those without a goal, or that the Codex does not have, are left out.</param>
    public PlayerCodex(CodexDefinition codex, IReadOnlyList<int> locked)
    {
        ArgumentNullException.ThrowIfNull(codex);
        ArgumentNullException.ThrowIfNull(locked);
        Texts = [.. locked.Select(id => codex.ById.GetValueOrDefault(id)).OfType<CodexTextDefinition>().Where(text => text.Goal is not null)];
        _found = [.. Texts.Select(_ => false)];
    }

    /// <summary>The texts, in an order that stays.</summary>
    public ImmutableArray<CodexTextDefinition> Texts { get; }

    /// <summary>Whether the player unlocked each of <see cref="Texts"/> in this raid, and how often that changed.</summary>
    public (ImmutableArray<bool> Found, int Revision) State
    {
        get
        {
            lock (_lock)
            {
                return (_found, _found.Count(static found => found));
            }
        }
    }

    /// <summary>The version of the player's inventory that was last looked through for them; null for none. Used on the game loop only.</summary>
    internal uint? SeenInventory { get; set; }

    /// <summary>Whether the player still has a text to unlock with something of a type.</summary>
    /// <param name="type">See <see cref="CodexObjectiveTypes"/>.</param>
    /// <returns>True when they do, and their raid has not ended.</returns>
    internal bool Waits(string type)
    {
        lock (_lock)
        {
            return _final is null && Texts.Zip(_found).Any(entry => !entry.Second && entry.First.Goal!.Type == type);
        }
    }

    /// <summary>The player did something: unlocks every text that asks for it. Nothing once their raid ended.</summary>
    /// <param name="type">What they did, see <see cref="CodexObjectiveTypes"/>.</param>
    /// <param name="matches">Whether a goal of that type is about it.</param>
    internal void Did(string type, Func<CodexGoal, bool> matches)
    {
        lock (_lock)
        {
            if (_final is null)
            {
                _found = [.. Texts.Zip(_found, (text, found) => found || (text.Goal!.Type == type && matches(text.Goal)))];
            }
        }
    }

    /// <summary>The player's raid ended: nothing unlocks after that. A later call changes nothing.</summary>
    /// <param name="extracted">Whether the player got out of the raid, which is a goal too.</param>
    /// <returns>The ids of the texts they unlocked.</returns>
    public IReadOnlyList<int> Finish(bool extracted)
    {
        lock (_lock)
        {
            if (extracted)
            {
                Did(CodexObjectiveTypes.Extract, static _ => true);
            }

            return _final ??= [.. Texts.Zip(_found).Where(static entry => entry.Second).Select(static entry => entry.First.Id)];
        }
    }
}
