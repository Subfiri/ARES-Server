using System.Collections.Immutable;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Quests;

/// <summary>A player whose quests a raid counts.</summary>
/// <param name="Id">User id.</param>
/// <param name="Squad">The user ids of the player's squad, their own among them.</param>
/// <param name="Quests">Their quests.</param>
public sealed record QuestMember(long Id, IReadOnlyList<long> Squad, PlayerQuests Quests);

/// <summary>An ARC a player hit, as goals see it.</summary>
/// <param name="Id">Its network id.</param>
/// <param name="Is">Whether a goal's number stands for it.</param>
/// <param name="At">Where it is.</param>
/// <param name="HitWith">Whether a goal's number stands for the item that hit it.</param>
public readonly record struct QuestArc(ulong Id, Func<long, bool> Is, Vector3D At, Func<long, bool> HitWith);

/// <summary>A raider a player hit, as goals see them.</summary>
/// <param name="Id">User id.</param>
/// <param name="At">Where they are.</param>
/// <param name="HitWith">Whether a goal's number stands for the item that hit them.</param>
public readonly record struct QuestRaider(long Id, Vector3D At, Func<long, bool> HitWith);

/// <summary>
/// Counts what happens in a raid for the quests of its players. An event only goes through the open goals of its kind, so
/// one that nobody has an open goal for costs nothing. Called on the raid's game loop only.
/// </summary>
/// <param name="places">The areas of the map that goals name.</param>
public sealed class RaidQuests(QuestPlaces places)
{
    private readonly QuestPlaces _places = places ?? throw new ArgumentNullException(nameof(places));
    private readonly Dictionary<long, QuestMember> _members = [];

    // The open goals of each kind. An event goes through the list it finds, so a goal it opens waits for the next event.
    private readonly ImmutableArray<OpenGoal>[] _open = [.. Enum.GetValues<RaidGoalKind>().Select(static _ => ImmutableArray<OpenGoal>.Empty)];

    /// <summary>Goes up whenever the objects players may use can be others (<see cref="Uses"/>): a goal opened or closed, or a use counted.</summary>
    public int Revision { get; private set; }

    /// <summary>Whether the raid counts a player's quests.</summary>
    /// <param name="player">User id.</param>
    /// <returns>True from <see cref="Join"/> to <see cref="Leave"/>.</returns>
    public bool Counts(long player) => _members.ContainsKey(player);

    /// <summary>Whether some player has an open goal of a kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>True when one has.</returns>
    public bool Listens(RaidGoalKind kind) => !_open[(int)kind].IsEmpty;

    /// <summary>Counts a player's quests from now on.</summary>
    /// <param name="member">The player.</param>
    public void Join(QuestMember member)
    {
        ArgumentNullException.ThrowIfNull(member);
        _members[member.Id] = member;
        ListOpen(member);
    }

    /// <summary>Counts a player's quests no more: their raid ended.</summary>
    /// <param name="player">User id.</param>
    public void Leave(long player)
    {
        if (_members.Remove(player, out QuestMember? member))
        {
            ListOpen(member);
        }
    }

    /// <summary>The open goals for which a player may use objects: their own, and those of squadmates it counts for.</summary>
    /// <param name="player">User id.</param>
    /// <returns>The goals.</returns>
    public IEnumerable<GoalProgress> Uses(long player) => For(RaidGoalKind.Use, player).Select(open => open.Progress);

    /// <summary>A player is somewhere.</summary>
    /// <param name="player">User id.</param>
    /// <param name="at">Where.</param>
    public void Visited(long player, Vector3D at)
    {
        foreach (OpenGoal open in For(RaidGoalKind.Visit, player))
        {
            // Whoever was there once was there.
            if (!open.Progress.Counted(0) && _places.Visits(open.Goal.Target, at))
            {
                Change(open, progress => progress.Count(0) && progress.Advance(1, secured: !progress.Goal.NeedsExtraction));
            }
        }
    }

    /// <summary>A player used an object.</summary>
    /// <param name="player">User id.</param>
    /// <param name="interaction">The interaction, which stands for the object.</param>
    /// <param name="uses">The ids of what the use counts as.</param>
    /// <param name="at">Where the object is.</param>
    /// <param name="first">Whether nobody had used it before.</param>
    public void Used(long player, ulong interaction, IReadOnlySet<long> uses, Vector3D at, bool first)
    {
        ArgumentNullException.ThrowIfNull(uses);
        foreach (OpenGoal open in For(RaidGoalKind.Use, player))
        {
            if (uses.Contains(open.Goal.Target) && TakesUse(open.Progress, interaction, at, first))
            {
                Change(open, progress => (progress.Goal.RepeatsCount || progress.Count(interaction)) && progress.Advance(1));
            }
        }
    }

    /// <summary>Whether a goal would count the use of an object that is what the goal asks for.</summary>
    /// <param name="progress">The goal.</param>
    /// <param name="interaction">The interaction, which stands for the object.</param>
    /// <param name="at">Where the object is.</param>
    /// <param name="first">Whether nobody has used it before.</param>
    /// <returns>False when it counted before, or somebody else was first, or the object is elsewhere.</returns>
    public bool TakesUse(GoalProgress progress, ulong interaction, Vector3D at, bool first)
    {
        ArgumentNullException.ThrowIfNull(progress);
        RaidGoal goal = progress.Goal;
        return (first || !goal.FirstUseOnly) && (goal.RepeatsCount || !progress.Counted(interaction)) && InPlace(goal, at);
    }

    /// <summary>A player destroyed an ARC, which counts for the whole squad.</summary>
    /// <param name="player">User id.</param>
    /// <param name="arc">The ARC.</param>
    public void Destroyed(long player, QuestArc arc)
    {
        foreach (OpenGoal open in For(RaidGoalKind.Kill, player))
        {
            if (Meant(open.Goal, arc))
            {
                Change(open, progress => progress.Count(arc.Id) && progress.Advance(1));
            }
        }
    }

    /// <summary>A player damaged an ARC.</summary>
    /// <param name="player">User id.</param>
    /// <param name="arc">The ARC.</param>
    /// <param name="damage">The damage.</param>
    public void Damaged(long player, QuestArc arc, double damage)
    {
        foreach (OpenGoal open in For(RaidGoalKind.Damage, player))
        {
            if (open.Goal.ArcDamageCounts && Meant(open.Goal, arc))
            {
                Change(open, progress => progress.AddDamage(damage));
            }
        }
    }

    /// <summary>A player damaged a raider, which counts for nobody of the raider's own squad.</summary>
    /// <param name="player">User id.</param>
    /// <param name="raider">The raider.</param>
    /// <param name="damage">The damage.</param>
    public void DamagedRaider(long player, QuestRaider raider, double damage)
    {
        foreach (OpenGoal open in For(RaidGoalKind.Damage, player))
        {
            if (Meant(open, raider))
            {
                Change(open, progress => progress.AddDamage(damage));
            }
        }
    }

    /// <summary>A player damaged an ARC while standing on one.</summary>
    /// <param name="player">User id.</param>
    /// <param name="arc">The ARC that took it.</param>
    /// <param name="damage">The damage.</param>
    /// <param name="mount">The ARC the player stands on, by its network id, and whether a goal's number stands for it.</param>
    public void DamagedRiding(long player, QuestArc arc, double damage, (ulong Id, Func<long, bool> Is) mount)
    {
        foreach (OpenGoal open in For(RaidGoalKind.DamageRiding, player))
        {
            RaidGoal goal = open.Goal;
            if (goal.ArcDamageCounts && mount.Is(goal.Mount) && !(goal.SparesMount && mount.Id == arc.Id) && Meant(goal, arc))
            {
                Change(open, progress => progress.AddDamage(damage));
            }
        }
    }

    /// <summary>An item of a player damaged an ARC, for the goals that ask for the most a single one does.</summary>
    /// <param name="player">User id.</param>
    /// <param name="arc">The ARC.</param>
    /// <param name="damage">The damage.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    public void DamagedAtOnce(long player, QuestArc arc, double damage, double now)
    {
        foreach (OpenGoal open in For(RaidGoalKind.DamageAtOnce, player))
        {
            if (open.Goal.ArcDamageCounts && damage > 0 && Meant(open.Goal, arc))
            {
                Change(open, progress => progress.AddAtOnce(player, damage, now));
            }
        }
    }

    /// <summary>An item of a player damaged a raider, like <see cref="DamagedAtOnce(long, QuestArc, double, double)"/>.</summary>
    /// <param name="player">User id.</param>
    /// <param name="raider">The raider.</param>
    /// <param name="damage">The damage.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    public void DamagedAtOnce(long player, QuestRaider raider, double damage, double now)
    {
        foreach (OpenGoal open in For(RaidGoalKind.DamageAtOnce, player))
        {
            if (damage > 0 && Meant(open, raider))
            {
                Change(open, progress => progress.AddAtOnce(player, damage, now));
            }
        }
    }

    /// <summary>An item of a player destroyed an ARC, for the goals that ask for the most a single one does.</summary>
    /// <param name="player">User id.</param>
    /// <param name="arc">The ARC.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="thrown">Which throwable it was; null for another item, whose blows belong together when they come shortly after one another.</param>
    public void DestroyedAtOnce(long player, QuestArc arc, double now, int? thrown = null)
    {
        foreach (OpenGoal open in For(RaidGoalKind.KillAtOnce, player))
        {
            if (Meant(open.Goal, arc))
            {
                Change(open, progress => progress.Count(arc.Id) && (thrown is { } item ? progress.AddOf(item, 1) : progress.AddAtOnce(player, 1, now)));
            }
        }
    }

    /// <summary>Something a player threw hit an ARC.</summary>
    /// <param name="player">User id.</param>
    /// <param name="arc">The ARC.</param>
    public void Hit(long player, QuestArc arc)
    {
        foreach (OpenGoal open in For(RaidGoalKind.Hit, player))
        {
            if (open.Goal.ArcDamageCounts && Meant(open.Goal, arc))
            {
                Change(open, static progress => progress.Advance(1));
            }
        }
    }

    /// <summary>Something a player threw hit a raider, which counts for nobody of the raider's own squad.</summary>
    /// <param name="player">User id.</param>
    /// <param name="raider">The raider.</param>
    public void Hit(long player, QuestRaider raider)
    {
        foreach (OpenGoal open in For(RaidGoalKind.Hit, player))
        {
            if (Meant(open, raider))
            {
                Change(open, static progress => progress.Advance(1));
            }
        }
    }

    /// <summary>A player took damage.</summary>
    /// <param name="player">User id.</param>
    /// <param name="at">Where they are.</param>
    /// <param name="damage">The damage.</param>
    /// <param name="arc">Whether a goal's number stands for the ARC that dealt it; null for lightning.</param>
    public void TookDamage(long player, Vector3D at, double damage, Func<long, bool>? arc)
    {
        foreach (OpenGoal open in For(RaidGoalKind.TakeDamage, player))
        {
            RaidGoal goal = open.Goal;
            if ((arc is null ? goal.Lightning : !goal.Lightning && arc(goal.Target)) && InPlace(goal, at))
            {
                Change(open, progress => progress.AddDamage(damage));
            }
        }
    }

    /// <summary>A player broke a part off an ARC.</summary>
    /// <param name="player">User id.</param>
    /// <param name="arc">The ARC.</param>
    /// <param name="part">Whether a goal's number stands for the part.</param>
    public void BrokeOff(long player, QuestArc arc, Func<long, bool> part)
    {
        ArgumentNullException.ThrowIfNull(part);
        foreach (OpenGoal open in For(RaidGoalKind.BreakPart, player))
        {
            if (Meant(open.Goal, arc) && part(open.Goal.Part))
            {
                Change(open, static progress => progress.Advance(1));
            }
        }
    }

    /// <summary>A player pinged something, or answered somebody's ping on it.</summary>
    /// <param name="player">User id.</param>
    /// <param name="at">Where the ping is.</param>
    /// <param name="arc">The ARC it is on, by its network id, and whether a goal's number stands for it; null when it is on none.</param>
    public void Pinged(long player, Vector3D at, (ulong Id, Func<long, bool> Is)? arc)
    {
        foreach (OpenGoal open in For(RaidGoalKind.Ping, player))
        {
            // The goal is about a place, or about something to ping.
            RaidGoal goal = open.Goal;
            if (_places.Contains(goal.Target, at))
            {
                Change(open, static progress => progress.Advance(1));
            }
            else if (arc is { } pinged && pinged.Is(goal.Target) && InPlace(goal, at))
            {
                Change(open, progress => progress.Count(pinged.Id) && progress.Advance(1));
            }
        }
    }

    /// <summary>A player healed a raider.</summary>
    /// <param name="player">User id.</param>
    /// <param name="healed">User id of the raider.</param>
    /// <param name="item">Whether a goal's number stands for the item that did it.</param>
    public void Healed(long player, long healed, Func<long, bool> item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (player == healed)
        {
            return;
        }

        foreach (OpenGoal open in For(RaidGoalKind.Heal, player))
        {
            if ((open.Goal.SquadHealed || !open.Owner.Squad.Contains(healed)) && item(open.Goal.Item))
            {
                Change(open, progress => progress.Count((ulong)healed) && progress.Advance(1));
            }
        }
    }

    /// <summary>A player took a photo.</summary>
    /// <param name="player">User id.</param>
    /// <param name="selfie">Whether the camera looked at the player.</param>
    /// <param name="shown">Where the photo shows a target, by the target's id: one place for each time it is on it.</param>
    public void Photographed(long player, bool selfie, Func<long, IEnumerable<Vector3D>> shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        PhotoDirection taken = selfie ? PhotoDirection.Selfie : PhotoDirection.Ahead;
        foreach (OpenGoal open in For(RaidGoalKind.Photo, player))
        {
            RaidGoal goal = open.Goal;
            if (goal.PhotoDirection != PhotoDirection.Any && goal.PhotoDirection != taken)
            {
                continue;
            }

            int times = shown(goal.Target).Count(at => InPlace(goal, at));
            Change(open, progress => progress.Advance(times));
        }
    }

    /// <summary>What a player owns of the items their goals ask for changed.</summary>
    /// <param name="player">User id.</param>
    /// <param name="owned">How many of an item they own, by its id, and how many of those they keep whatever happens.</param>
    public void Owns(long player, Func<long, (long Total, long Secured)> owned)
    {
        ArgumentNullException.ThrowIfNull(owned);
        if (!_members.TryGetValue(player, out QuestMember? member))
        {
            return;
        }

        int before = member.Quests.OpenRevision;
        foreach (long item in member.Quests.Items)
        {
            (long total, long secured) = owned(item);
            member.Quests.Own(item, total, secured);
        }

        if (member.Quests.OpenRevision != before)
        {
            ListOpen(member);
        }
    }

    // Whether an ARC, what hit it and where it is are what a goal is about.
    private bool Meant(RaidGoal goal, QuestArc arc) => arc.Is(goal.Target) && arc.HitWith(goal.Item) && InPlace(goal, arc.At);

    // Whether a raider of another squad, what hit them and where they are are what a goal is about.
    private bool Meant(OpenGoal open, QuestRaider raider) =>
        open.Goal.RaiderDamageCounts && !open.Owner.Squad.Contains(raider.Id) && raider.HitWith(open.Goal.Item) && InPlace(open.Goal, raider.At);

    private bool InPlace(RaidGoal goal, Vector3D at) => goal.Place == 0 || _places.Contains(goal.Place, at);

    // The open goals of a kind that count what a player does: their own, and those of squadmates it counts for.
    private IEnumerable<OpenGoal> For(RaidGoalKind kind, long player) =>
        _open[(int)kind].Where(open => open.Owner.Id == player || (open.Goal.SquadCounts && open.Owner.Squad.Contains(player)));

    private void Change(OpenGoal open, Func<GoalProgress, bool> change)
    {
        PlayerQuests quests = open.Owner.Quests;
        int before = quests.OpenRevision;
        if (!open.Progress.Open || !quests.Change(open.Progress, change))
        {
            return;
        }

        // Most changes, such as every shot at an ARC, only bring a goal further.
        if (quests.OpenRevision != before)
        {
            ListOpen(open.Owner);
        }
        else if (open.Goal.Kind == RaidGoalKind.Use)
        {
            Revision++;
        }
    }

    // Lists a player's open goals anew.
    private void ListOpen(QuestMember member)
    {
        Revision++;
        ILookup<RaidGoalKind, GoalProgress> open = (Counts(member.Id) ? member.Quests.Open : []).ToLookup(progress => progress.Goal.Kind);
        for (int kind = 0; kind < _open.Length; kind++)
        {
            _open[kind] = [.. _open[kind].Where(other => other.Owner.Id != member.Id), .. open[(RaidGoalKind)kind].Select(progress => new OpenGoal(member, progress))];
        }
    }

    private readonly record struct OpenGoal(QuestMember Owner, GoalProgress Progress)
    {
        public RaidGoal Goal => Progress.Goal;
    }
}
