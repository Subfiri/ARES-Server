using System.Text.Json.Nodes;
using Ares.Common.Game.Projects;
using Ares.Host.Services.Persistence;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>Where a player is with the Expeditions, for the operator console.</summary>
/// <param name="Status">What the client hears.</param>
/// <param name="Caravan">The one the player builds; null for none.</param>
/// <param name="StepsDone">How many of its steps are finished.</param>
/// <param name="SkillPoints">The skill points of the departures so far.</param>
/// <param name="IsUnlocked">Whether the player has the level for them, or departed before.</param>
public sealed record PlayerExpeditionLine(ExpeditionStatus Status, ProjectDefinition? Caravan, int StepsDone, int SkillPoints, bool IsUnlocked);

/// <content>The player's Expeditions.</content>
public sealed partial class InventoryStore
{
    // The game asks for the players of a raid.
    private const int MostCounts = 128;

    private const string NoCaravan = "there is no Expedition for the player: their live event is off, or the player departed with every one";
    private const string NoWindow = "no_departure_window";

    /// <summary>Where the player is with the Expedition (<c>GET /v1/pioneer/expeditions</c>).</summary>
    public ExpeditionsResponse Expeditions(DateTimeOffset now) => new(Catalog.ExpeditionBook.Status(Inventory, now.ToUnixTimeSeconds()));

    /// <summary>The buff the player has (<c>GET /v1/pioneer/bonuses</c>).</summary>
    public BonusesResponse Bonuses(DateTimeOffset now) => Catalog.ExpeditionBook.Bonuses(Inventory.Expeditions, now.ToUnixTimeSeconds());

    /// <summary>How many Expeditions some players departed with (<c>POST /v1/pioneer/expeditions/departed-counts</c>), at most <see cref="MostCounts"/> of them.</summary>
    public DepartedCountsResponse DepartedCounts(DepartedCountsRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        long[] asked = [.. (request.TenancyUserIds ?? []).Distinct().Take(MostCounts)];
        IReadOnlyDictionary<long, int> counts = asked.Length == 0 ? new Dictionary<long, int>() : _database.DepartedCounts(asked);
        return new DepartedCountsResponse([.. asked.Select(user => new DepartedCount(user, counts.GetValueOrDefault(user)))]);
    }

    /// <summary>
    /// Leaves with the Expedition the player signed up for, once its window is over: the account starts again with a new Raider
    /// (<see cref="InventoryRules.NextRaider"/>) who has what the departure gives, and the database keeps the account as it was. All of it is one
    /// save. Whoever left already leaves no second time, and hears that they left.
    /// </summary>
    /// <param name="resetQuests">Whether the quests start over too.</param>
    /// <param name="now">The time.</param>
    public ServiceReply Depart(bool resetQuests, DateTimeOffset now)
    {
        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId is not null)
            {
                return ServiceReply.Error(409, "inventory_reserved_for_raid");
            }

            if (Catalog.ExpeditionBook.Leaving(_state, now.ToUnixTimeSeconds()) is not var (caravan, windowId, departedAt))
            {
                // Whoever stands before a built caravan did not just leave: they never signed up, or an operator put the account back.
                return _state.Expeditions is { Departed: > 0, SignedUp: null } && Expeditions(now).Status.State != ExpeditionStates.Ready
                    ? ServiceReply.Ok(EmptyResponse.Instance) : ServiceReply.Error(409, "expedition_not_departing");
            }

            PlayerInventory last = _state;
            PlayerInventory next = _rules.GiveForDeparture(WithLayout(_rules.NextRaider(last, resetQuests), now), last, caravan, windowId, departedAt, NextETag(), now.ToUnixTimeMilliseconds());
            SaveWithCopy(next, new ExpeditionCopy(now.ToUnixTimeMilliseconds(), ExpeditionCopy.Departure, last));
            _log?.Write(new JsonObject
            {
                ["expedition"] = "departed",
                ["player"] = _userId,
                ["expeditions_departed"] = next.Expeditions!.Departed,
                ["expedition_worth"] = _rules.Worth(last),
                ["quests_reset"] = resetQuests,
            });
            return ServiceReply.Ok(EmptyResponse.Instance);
        }
    }

    /// <summary>Where the player is with the Expeditions.</summary>
    public PlayerExpeditionLine ExpeditionLine(DateTimeOffset now)
    {
        PlayerInventory inventory = Inventory;
        long seconds = now.ToUnixTimeSeconds();
        ProjectDefinition? caravan = Catalog.ExpeditionBook.Current(inventory.Projects, seconds);
        return new PlayerExpeditionLine(Catalog.ExpeditionBook.Status(inventory, seconds), caravan,
            caravan is null ? 0 : Catalog.ExpeditionBook.Shown(inventory.Projects, seconds)?.Of(caravan.Id)?.Steps.Count ?? 0,
            inventory.Expeditions?.SkillPoints ?? 0, Catalog.OpensExpeditions(inventory));
    }

    /// <summary>Finishes the caravan up to the departure from the local operator console: it takes no items.</summary>
    /// <returns>Why it was refused, or null.</returns>
    public string? BuildCaravan(DateTimeOffset now) => ChangeExpedition(now, (player, caravan, seconds) =>
    {
        PlayerInventory current = WithShownExpeditions(player, seconds);
        return ExpeditionBook.IsBuilt(caravan, current.Projects?.Of(caravan.Id)) ? (null, "the caravan is built already")
            : (_rules.FinishProject(current, caravan, NextETag(), now.ToUnixTimeMilliseconds()), "the wallet has no room for what it gives");
    });

    /// <summary>Signs the player up for the Expedition from the local operator console, as the last step of the caravan does.</summary>
    /// <returns>Why it was refused, or null.</returns>
    public string? SignUpForExpedition(DateTimeOffset now) => ChangeExpedition(now, (player, caravan, seconds) =>
        (SignUp(player, caravan, seconds, out string rejection), rejection == NoWindow ? "no window to sign up is open now" : "the caravan is not built yet"));

    /// <summary>Takes the player's sign-up back from the local operator console, also while there are no Expeditions: the caravan stays.</summary>
    /// <returns>Why it was refused, or null.</returns>
    public string? CancelExpedition()
    {
        lock (_lock)
        {
            Refresh();
            if (_state.Expeditions?.SignedUp is null)
            {
                return "the player is not signed up";
            }

            _ = SaveItems(WithoutSignUp(_state), overflow: true);
            return null;
        }
    }

    /// <summary>The copies kept of the account from before a departure, the oldest first, without what is in them.</summary>
    public IReadOnlyList<ExpeditionCopyLine> ExpeditionCopies() => _database.ExpeditionCopies(_userId);

    /// <summary>
    /// Puts the account back to one of its copies from the local operator console, and keeps a copy of how it was until now. The player is no
    /// longer signed up, so that the game does not leave again at once.
    /// </summary>
    /// <param name="copy">The copy.</param>
    /// <param name="now">The time.</param>
    /// <returns>Why it was refused, or null.</returns>
    public string? RestoreExpeditionCopy(ExpeditionCopyLine copy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(copy);
        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId is not null)
            {
                return "the player is in a raid, try again once it is over";
            }

            if (_database.ReadExpeditionCopy(_userId, copy.Id) is not { } kept)
            {
                return "the copy is gone";
            }

            PlayerInventory restored = Fitting(kept) with { Revision = checked(_state.Revision + 1), RaidTicketId = null, OperationReceipts = _state.OperationReceipts };
            SaveWithCopy(WithoutSignUp(restored) with { Skills = Catalog.Skills.Tree.Fit(restored.Skills) }, new ExpeditionCopy(now.ToUnixTimeMilliseconds(), ExpeditionCopy.Restore, _state));
            _log?.Write(new JsonObject { ["expedition"] = "restored", ["player"] = _userId });
            return null;
        }
    }

    // The inventory of a player who is signed up; null with the reason when the caravan is not built or no window is open. Signing up again changes nothing.
    private PlayerInventory? SignUp(PlayerInventory inventory, ProjectDefinition caravan, long now, out string rejection)
    {
        rejection = "project_goals_not_met";
        if (!ExpeditionBook.IsBuilt(caravan, inventory.Projects?.Of(caravan.Id)))
        {
            return null;
        }

        rejection = NoWindow;
        return Catalog.ExpeditionBook.SignedUp(inventory, now) is not null ? inventory
            : Catalog.ExpeditionBook.OpenWindow(inventory.Expeditions, caravan, now) is not { } window ? null
            : inventory with { Expeditions = (inventory.Expeditions ?? PlayerExpeditions.None) with { SignedUp = new ExpeditionSignUp(caravan.Id, window) } };
    }

    private static PlayerInventory WithoutSignUp(PlayerInventory inventory) =>
        inventory.Expeditions is { SignedUp: not null } expeditions ? inventory with { Expeditions = expeditions with { SignedUp = null } } : inventory;

    // The inventory for a raid. Whoever goes on playing after the Expedition they signed up for was called off does not leave with what they get now
    // once an operator brings it back.
    private PlayerInventory WithValidSignUp(PlayerInventory inventory, DateTimeOffset? now) =>
        now is { } time && Catalog.ExpeditionBook.SignedUp(inventory, time.ToUnixTimeSeconds()) is null ? WithoutSignUp(inventory) : inventory;

    // The inventory with the marks of a finished round gone, so that the first Expedition can begin again.
    private PlayerInventory WithShownExpeditions(PlayerInventory inventory, long now) => inventory.Projects is { } projects && Catalog.ExpeditionBook.StartsOver(projects, now)
        ? inventory with { Projects = Catalog.ExpeditionBook.Shown(projects, now) } : inventory;

    // Changes what the player has of their caravan from the console; without a change the reason is the answer.
    private string? ChangeExpedition(DateTimeOffset now, Func<PlayerInventory, ProjectDefinition, long, (PlayerInventory? Changed, string Refusal)> change)
    {
        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId is not null)
            {
                return "the player is in a raid, try again once it is over";
            }

            long seconds = now.ToUnixTimeSeconds();
            if (Catalog.ExpeditionBook.Current(_state.Projects, seconds) is not { } caravan)
            {
                return NoCaravan;
            }

            (PlayerInventory? changed, string refusal) = change(_state, caravan, seconds);
            if (changed is null)
            {
                return refusal;
            }

            if (!ReferenceEquals(changed, _state))
            {
                _ = SaveItems(changed, overflow: true);
            }

            return null;
        }
    }

    // Saves the inventory and a copy of an account together, or neither.
    private void SaveWithCopy(PlayerInventory candidate, ExpeditionCopy copy)
    {
        candidate = candidate with { Revision = checked(_state.Revision + 1) };
        InventoryProjection projection = InventoryProjection.Create(Catalog, _userId, candidate, candidate.Stash.Items.Count);
        if (_held is null)
        {
            Write(candidate, projection, copy: copy);
            return;
        }

        Save(candidate, projection);
        _held.Copy = copy;
    }
}
