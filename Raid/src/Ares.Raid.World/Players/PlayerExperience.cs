using Ares.Common.Game.Experience;
using Ares.Common.Game.Inventory;

namespace Ares.Raid.World.Players;

/// <summary>Experience of one category.</summary>
/// <param name="CategoryId">Asset id of the category (<see cref="ExperienceData.CategoryId"/>).</param>
/// <param name="Amount">The experience, positive.</param>
public readonly record struct ExperienceEntry(long CategoryId, int Amount);

/// <summary>The experience a player earned in a raid.</summary>
/// <param name="Entries">The experience of each category earned, in the order each was first earned.</param>
/// <param name="ExtractionBonus">Share of the entries' sum earned on top for extracting; null for a player who did not.</param>
/// <param name="Total">The entries' sum with the bonuses.</param>
public sealed record ExperienceReport(IReadOnlyList<ExperienceEntry> Entries, double? ExtractionBonus, long Total)
{
    /// <summary>Share of the entries' sum earned on top for the player's Expeditions, whether they extracted or not; null without that buff.</summary>
    public double? ExpeditionBonus { get; init; }
}

/// <summary>
/// The experience one player earns in the raid, by category, until their raid ends (<see cref="Finish"/>), and the popups
/// their client shows for it. The client's channels keep a cursor into the popups and send those that came after it. The
/// raid's game loop earns it; the end of the player's raid may come from another thread.
/// </summary>
/// <param name="data">The experience rules and categories.</param>
public sealed class PlayerExperience(ExperienceData data)
{
    private readonly ExperienceData _data = data ?? throw new ArgumentNullException(nameof(data));
    private readonly Lock _lock = new();
    private readonly List<ExperienceEntry> _earned = [];
    private readonly List<ExperienceEntry> _popups = [];
    private ExperienceReport? _final;

    /// <summary>Whether the player earns anything: not in the onboarding raid, which counts as none of their raids.</summary>
    public bool Earns { get; init; } = true;

    /// <summary>Share of everything earned that the player's Expeditions add (<see cref="RaidBonuses.Experience"/>); zero for none.</summary>
    public double ExpeditionBonus { get; init; }

    /// <summary>What the player earned: so far, or in all once their raid ended.</summary>
    public ExperienceReport Report
    {
        get
        {
            lock (_lock)
            {
                return _final ?? new ExperienceReport([.. _earned], null, Sum());
            }
        }
    }

    /// <summary>Position after the newest popup.</summary>
    public int PopupsEnd
    {
        get
        {
            lock (_lock)
            {
                return _popups.Count;
            }
        }
    }

    /// <summary>Earns experience; nothing for an amount of zero or less, or once the player's raid ended.</summary>
    /// <param name="category">What it is earned for.</param>
    /// <param name="amount">The experience.</param>
    /// <param name="popup">Whether the player's client shows it at once.</param>
    public void Earn(ExperienceCategory category, int amount, bool popup)
    {
        long id = _data.CategoryId(category);
        lock (_lock)
        {
            if (amount <= 0 || !Earns || _final is not null)
            {
                return;
            }

            int at = _earned.FindIndex(entry => entry.CategoryId == id);
            if (at < 0)
            {
                _earned.Add(new ExperienceEntry(id, amount));
            }
            else
            {
                _earned[at] = new ExperienceEntry(id, (int)Math.Min(int.MaxValue, (long)_earned[at].Amount + amount));
            }

            if (popup)
            {
                _popups.Add(new ExperienceEntry(id, amount));
            }
        }
    }

    /// <summary>
    /// The player's raid ended: they earn the time they survived, and the extraction bonus when they extracted. Nothing is
    /// earned after that; a later call changes nothing.
    /// </summary>
    /// <param name="survivedSeconds">Seconds from the character's spawn to the end.</param>
    /// <param name="extracted">Whether the player extracted.</param>
    /// <returns>What the player earned in all.</returns>
    public ExperienceReport Finish(double survivedSeconds, bool extracted)
    {
        lock (_lock)
        {
            if (_final is not null)
            {
                return _final;
            }

            Earn(ExperienceCategory.TimeOnSurface, (int)Rounded(_data.Rules.SurvivalPerSecond * survivedSeconds), popup: true);
            long sum = Sum();
            double? bonus = extracted && Earns ? _data.Rules.ExtractionBonus : null;
            double? expeditions = ExpeditionBonus > 0 && Earns ? ExpeditionBonus : null;
            return _final = new ExperienceReport([.. _earned], bonus, sum + Rounded(sum * ((bonus ?? 0) + (expeditions ?? 0)))) { ExpeditionBonus = expeditions };
        }
    }

    /// <summary>The popups from a cursor on.</summary>
    /// <param name="cursor">Position the client has been sent up to.</param>
    /// <returns>The popups, oldest first.</returns>
    public IReadOnlyList<ExperienceEntry> PopupsSince(int cursor)
    {
        lock (_lock)
        {
            return cursor >= _popups.Count ? [] : [.. _popups.Skip(cursor)];
        }
    }

    private long Sum() => _earned.Sum(entry => (long)entry.Amount);

    // The game rounds halves up.
    private static long Rounded(double value) => (long)Math.Floor(value + 0.5);
}
