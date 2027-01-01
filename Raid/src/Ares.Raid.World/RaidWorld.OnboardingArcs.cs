using Ares.Raid.World.Actors;
using Ares.Raid.World.Onboarding;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>The ARCs that come for a new player in their first raid.</content>
public sealed partial class RaidWorld
{
    /// <summary>What brings the ARCs of a new player's first raid, or null in every other raid. Advanced on the game loop only.</summary>
    public OnboardingArcs? OnboardingArcs { get; }

    // Works out the ways the ARCs of a new player's first raid patrol.
    private void PrepareOnboardingArcs()
    {
        foreach (OnboardingSpawner spawner in OnboardingArcs?.Spawners ?? [])
        {
            if (PathOf(spawner) is { } path && GameData.Data.EnemyTables.GetValueOrDefault(spawner.EnemyTable) is { } table)
            {
                Arcs.Prepare(table, path, GameData.Onboarding.Waves.RoamRadius);
            }
        }
    }

    private void AdvanceOnboardingArcs(double now)
    {
        if (OnboardingArcs is null)
        {
            return;
        }

        foreach (RaidPlayer player in Players)
        {
            if (StandsAt(player) is { } feet)
            {
                OnboardingArcs.Pass(player.Id, feet, now);
            }
        }

        double world = WorldSeconds(now);
        foreach (ExtractionPoint point in Extraction.Points)
        {
            if (ExtractionStates.Get(point.Index).Call is { } call)
            {
                OnboardingArcs.Called(point.Name, call.Player, now + call.EndsAt(point.Model) - world);
            }
        }

        foreach ((OnboardingSpawner spawner, int index, long player) in OnboardingArcs.Take(now))
        {
            SendArcs(spawner.Actor, GameData.Onboarding.Waves, spawner.EnemyTable, 1, 0, spawner.Location, player, now, unchecked((Seed * 397) ^ index), PathOf(spawner));
        }
    }

    private SplinePathPlacement? PathOf(OnboardingSpawner spawner) => GameData.Map.SplinePaths.FirstOrDefault(path => path.Name == spawner.Path);

    // Where a player stands who is up and whom the raid's enemies can see; null for every other one.
    private static Vector3D? StandsAt(RaidPlayer player) =>
        player is { Left: false, Departed: false, Vanished: false, Vitals.Status: PlayerStateStatus.Alive, Motion.Motion.Position: var feet } ? feet : null;
}
