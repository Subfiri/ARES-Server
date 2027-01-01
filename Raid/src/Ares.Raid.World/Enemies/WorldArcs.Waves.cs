using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Enemies;

/// <summary>Waves of ARCs that something other than an ARC sends to a place, alert to a player.</summary>
/// <param name="Sender">What sends them, for the log.</param>
/// <param name="Table">The enemy group table each wave draws a group from; kinds the server cannot spawn are left out.</param>
/// <param name="Count">Number of waves; the first comes at once.</param>
/// <param name="DelaySeconds">Seconds between two waves.</param>
/// <param name="Arrival">How their ARCs arrive; its own groups are not used.</param>
/// <param name="RoamRadius">How far around the place they roam once they calm down, in centimetres.</param>
/// <param name="Place">The place, in world centimetres.</param>
/// <param name="Target">The component ARCs target on the player, or 0.</param>
/// <param name="TargetPlace">Where the player is now.</param>
public sealed record ArcWaves(
    string Sender,
    EnemyTable Table,
    int Count,
    double DelaySeconds,
    ArcArrivalProfile Arrival,
    double RoamRadius,
    Vector3D Place,
    ulong Target,
    Vector3D TargetPlace)
{
    /// <summary>The path they patrol once they calm down, instead of roaming around the place; null for none.</summary>
    public SplinePathPlacement? Path { get; init; }
}

/// <content>Waves of ARCs sent to a place.</content>
public sealed partial class WorldArcs
{
    private readonly List<(ArcWaves Waves, double At, int Seed)> _waves = [];

    /// <summary>Waves that have yet to come.</summary>
    public int WavesPending => _waves.Count;

    /// <summary>Sends waves of ARCs to a place.</summary>
    /// <param name="waves">The waves.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="seed">Seed of what they draw.</param>
    public void Send(ArcWaves waves, double now, int seed)
    {
        ArgumentNullException.ThrowIfNull(waves);
        for (int wave = 0; wave < waves.Count; wave++)
        {
            _waves.Add((waves, now + (wave * waves.DelaySeconds), unchecked((seed * 397) ^ wave)));
        }
    }

    // Starts the trails of the waves that are due.
    private void StartWaves(double now)
    {
        for (int index = 0; index < _waves.Count; index++)
        {
            (ArcWaves waves, double at, int seed) = _waves[index];
            if (at > now)
            {
                continue;
            }

            _waves.RemoveAt(index--);
            Random random = new(seed);
            ArcClass[] arcs = Drawn(waves.Table, random);
            if (arcs.Length == 0)
            {
                continue;
            }

            Vector3D ground = waves.Place with { Z = Below(waves.Place) ?? waves.Place.Z };
            ArcSpawner spawner = Around(arcs[0], ground with { Z = ground.Z + waves.Arrival.Height }, 0, waves.RoamRadius);
            Bring(waves.Sender, arcs, waves.Arrival, spawner, waves.Target, waves.TargetPlace, ground, random, now, path: waves.Path);
        }
    }

    /// <summary>
    /// Works out what waves need of the map on their path, which takes far longer than the rest of their arrival. Called while the
    /// raid is prepared.
    /// </summary>
    /// <param name="table">The enemy group table they draw from.</param>
    /// <param name="path">The path they patrol.</param>
    /// <param name="roamRadius">How far around it they roam, in centimetres.</param>
    internal void Prepare(EnemyTable table, SplinePathPlacement path, double roamRadius)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(path);
        foreach (string type in table.Groups.SelectMany(group => group.Kinds).Select(kind => kind.EnemyType).Distinct(StringComparer.Ordinal))
        {
            if (Arcs.OfType(type) is { } arc && MovementOf(arc) is { } movement)
            {
                Prepare(Around(arc, path.Points[0], 0, roamRadius), path, movement, Collision);
            }
        }
    }

    // The ARCs of a group of a table, drawn by weight, each kind in a number it allows.
    private static ArcClass[] Drawn(EnemyTable table, Random random)
    {
        double pick = random.NextDouble() * table.Groups.Sum(group => group.Weight);
        EnemyGroup? drawn = table.Groups.FirstOrDefault(group => (pick -= group.Weight) < 0) ?? (table.Groups.Count > 0 ? table.Groups[^1] : null);
        return
        [
            .. from kind in drawn?.Kinds ?? []
               let arc = Arcs.OfType(kind.EnemyType)
               where arc is not null
               from one in Enumerable.Repeat(arc, random.Next(kind.Min, kind.Max + 1))
               select one,
        ];
    }

    private void LogCall(string sender, double now, string what) =>
        DamageEvents.Add(new ArcDamageLogEntry(CallEventName, string.Create(CultureInfo.InvariantCulture, $"{sender} {what} (clock {now:0.00})")));
}
