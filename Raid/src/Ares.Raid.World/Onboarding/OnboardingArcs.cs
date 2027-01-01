using Ares.Common.Game.Enemies;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Onboarding;

/// <summary>ARCs of a new player's first raid that are due.</summary>
/// <param name="Spawner">What brings them.</param>
/// <param name="Index">Its index in <see cref="OnboardingRaid.Spawners"/>.</param>
/// <param name="Player">User id of the player who set it off.</param>
public readonly record struct OnboardingArcsDue(OnboardingSpawner Spawner, int Index, long Player);

/// <summary>
/// What brings the ARCs of a new player's first raid, each once: the spawner in the mire when a player walks into one of its boxes,
/// and the elevator a while after it was called. Nothing else brings any there.
/// </summary>
public sealed class OnboardingArcs
{
    private readonly (long Player, double DueAt)?[] _setOff;
    private readonly bool[] _sent;

    /// <summary>Creates them, with nothing set off.</summary>
    /// <param name="raid">The raid's design.</param>
    public OnboardingArcs(OnboardingRaid raid)
    {
        ArgumentNullException.ThrowIfNull(raid);
        Spawners = raid.Spawners;
        _setOff = new (long, double)?[Spawners.Count];
        _sent = new bool[Spawners.Count];
    }

    /// <summary>What brings them.</summary>
    public IReadOnlyList<OnboardingSpawner> Spawners { get; }

    /// <summary>A player stands somewhere: sets off what has a box there.</summary>
    /// <param name="player">User id of the player.</param>
    /// <param name="feet">Where they stand.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    internal void Pass(long player, Vector3D feet, double now)
    {
        for (int index = 0; index < Spawners.Count; index++)
        {
            if (_setOff[index] is null && Spawners[index].Triggers.Any(box => box.Touches(feet, PlayerStartCapsule.Group)))
            {
                SetOff(index, player, now);
            }
        }
    }

    /// <summary>An extraction point was called: sets off what it brings.</summary>
    /// <param name="actor">Actor name of the extraction point.</param>
    /// <param name="player">User id of the player who called it.</param>
    /// <param name="at">Raid clock at which the call is done, in seconds.</param>
    internal void Called(string actor, long player, double at)
    {
        for (int index = 0; index < Spawners.Count; index++)
        {
            if (_setOff[index] is null && Spawners[index].Actor == actor)
            {
                SetOff(index, player, at);
            }
        }
    }

    /// <summary>Takes the ARCs that are due.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>Them, each once.</returns>
    internal IReadOnlyList<OnboardingArcsDue> Take(double now)
    {
        List<OnboardingArcsDue> due = [];
        for (int index = 0; index < Spawners.Count; index++)
        {
            if (_sent[index] || _setOff[index] is not { } set || set.DueAt > now)
            {
                continue;
            }

            _sent[index] = true;
            due.Add(new OnboardingArcsDue(Spawners[index], index, set.Player));
        }

        return due;
    }

    private void SetOff(int index, long player, double at) => _setOff[index] = (player, at + Spawners[index].DelaySeconds);

    /// <summary>
    /// How ARCs are in a new player's first raid: those its spawners bring call in others from the spawner's own table, not the ones they
    /// call everywhere else.
    /// </summary>
    /// <param name="raid">The raid's design; null on every other map, whose ARCs stay as they are.</param>
    /// <param name="tables">The enemy group tables of the game data, by name.</param>
    /// <param name="arcs">The ARCs' profiles, which this changes.</param>
    internal static void Adapt(OnboardingRaid? raid, IReadOnlyDictionary<string, EnemyTable> tables, Dictionary<ArcClass, ArcProfile> arcs)
    {
        foreach (OnboardingSpawner spawner in raid?.Spawners ?? [])
        {
            if (spawner.ReinforcementTable is not { } name || !tables.TryGetValue(name, out EnemyTable? called) || !tables.TryGetValue(spawner.EnemyTable, out EnemyTable? brought))
            {
                continue;
            }

            ArcCalledGroup[] groups = [.. called.Groups.Select(group => new ArcCalledGroup(group.Weight, [.. group.Kinds.SelectMany(OfKind)]))];
            foreach (ArcClass caller in brought.Groups.SelectMany(group => group.Kinds).SelectMany(OfKind).Distinct())
            {
                if (arcs.GetValueOrDefault(caller) is { Reinforcement: { Arrival: { } arrival } reinforcement } profile)
                {
                    arcs[caller] = profile with { Reinforcement = reinforcement with { Arrival = arrival with { Groups = groups } } };
                }
            }
        }

        return;

        static IEnumerable<ArcClass> OfKind(EnemyGroupKind kind) => Arcs.OfType(kind.EnemyType) is { } arc ? Enumerable.Repeat(arc, kind.Max) : [];
    }
}
