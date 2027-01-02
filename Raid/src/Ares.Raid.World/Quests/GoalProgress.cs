namespace Ares.Raid.World.Quests;

/// <summary>Where a player stands with one goal of a quest during a raid.</summary>
/// <param name="goal">The goal.</param>
/// <param name="amount">What the player brought into the raid.</param>
public sealed class GoalProgress(RaidGoal goal, int amount)
{
    // What already counted: objects used, ARCs destroyed, raiders healed.
    private HashSet<ulong>? _counted;

    // Damage short of a whole point.
    private double _rest;

    // What each single thrown or placed item did so far, by its unique item-use id.
    private Dictionary<long, double>? _atOnce;

    /// <summary>The goal.</summary>
    public RaidGoal Goal { get; } = goal ?? throw new ArgumentNullException(nameof(goal));

    /// <summary>What the player has, as long as they get out of the raid.</summary>
    public int Total { get; private set; } = Math.Clamp(amount, 0, goal.Amount);

    /// <summary>What the player keeps whatever happens.</summary>
    public int Secured { get; private set; } = Math.Clamp(amount, 0, goal.Amount);

    /// <summary>Whether the raid counts it now: its turn has come and it is not done for good.</summary>
    public bool Open { get; internal set; }

    /// <summary>Whether something already counted.</summary>
    /// <param name="what">Its id.</param>
    /// <returns>True when it did.</returns>
    public bool Counted(ulong what) => _counted?.Contains(what) == true;

    /// <summary>Remembers that something counts, so that it does not count again.</summary>
    /// <param name="what">Its id.</param>
    /// <returns>False when it already did.</returns>
    internal bool Count(ulong what) => (_counted ??= []).Add(what);

    /// <summary>Adds to what the player has.</summary>
    /// <param name="amount">How much.</param>
    /// <param name="secured">Whether they keep it whatever happens.</param>
    /// <returns>Whether that changed anything.</returns>
    internal bool Advance(int amount, bool secured = true) => Set((long)Total + amount, secured ? (long)Secured + amount : Secured);

    /// <summary>Adds damage, of which whole points count.</summary>
    /// <param name="damage">The damage.</param>
    /// <returns>Whether that changed anything.</returns>
    internal bool AddDamage(double damage)
    {
        if (damage <= 0)
        {
            return false;
        }

        _rest += damage;
        double whole = Math.Floor(_rest);
        _rest -= whole;
        return Advance((int)Math.Min(whole, Goal.Amount));
    }

    /// <summary>Adds to what a single item did, of which the best one counts.</summary>
    /// <param name="itemUseId">Identifier of the thrown or placed item, or 0 for a single isolated hit.</param>
    /// <param name="amount">What it did.</param>
    /// <returns>Whether that changed anything.</returns>
    internal bool AddAtOnce(long itemUseId, double amount)
    {
        if (amount <= 0)
        {
            return false;
        }

        double total;
        if (itemUseId == 0)
        {
            total = amount;
        }
        else
        {
            _atOnce ??= [];
            total = _atOnce.GetValueOrDefault(itemUseId) + amount;
            _atOnce[itemUseId] = total;
        }

        long best = Math.Max(Total, (long)Math.Floor(Math.Min(total, Goal.Amount) + 1e-6)); // Shares of a whole can add up to a little less.
        return Set(best, best);
    }

    /// <summary>Sets what the player has, up to what the goal asks for.</summary>
    /// <param name="total">All of it.</param>
    /// <param name="secured">What they keep whatever happens.</param>
    /// <returns>Whether that changed anything.</returns>
    internal bool Set(long total, long secured)
    {
        (int Total, int Secured) before = (Total, Secured);
        Total = (int)Math.Clamp(total, 0, Goal.Amount);
        Secured = (int)Math.Clamp(secured, 0, Goal.Amount);
        return before != (Total, Secured);
    }
}
