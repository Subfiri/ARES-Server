using Ares.Raid.World.Actors;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Onboarding;

/// <summary>
/// Where a new player comes back when they go down in their first raid, which does not end it: at the last checkpoint they walked into,
/// before the first one at their start. They lie there for a moment, then they are up again with full health and go back. Giving up and
/// surrendering kill, and a death ends the raid as in every other one.
/// </summary>
public sealed class PlayerCheckpoints
{
    private readonly OnboardingRaid _raid;
    private readonly PlayerVitals _vitals;
    private readonly HashSet<string> _visited = new(StringComparer.Ordinal);

    internal PlayerCheckpoints(OnboardingRaid raid, SpawnPlacement start, PlayerVitals vitals)
    {
        _raid = raid;
        _vitals = vitals;
        Location = start.Location;
        Yaw = start.Yaw;
    }

    /// <summary>Where the player comes back: the middle of their character.</summary>
    public Vector3D Location { get; private set; }

    /// <summary>Where the character then faces, in degrees.</summary>
    public double Yaw { get; private set; }

    /// <summary>Whether the player is up again and their client has yet to be where they come back (<see cref="Returned"/>).</summary>
    public bool Returning { get; private set; }

    /// <summary>Notes the checkpoints the player walks into, and gets them up once they have been down long enough.</summary>
    /// <param name="feet">Where the player's character stands; null while that is not known.</param>
    /// <param name="now">The raid's world time, in seconds.</param>
    internal void Advance(Vector3D? feet, double now)
    {
        switch (_vitals.Status)
        {
            case PlayerStateStatus.Alive when !Returning && feet is { } place:
                Visit(place);
                break;
            case PlayerStateStatus.Dbno when now >= _vitals.DownedAt + _raid.RespawnSeconds:
                Returning = _vitals.ReviveFully();
                break;
        }
    }

    /// <summary>The player's client is where they come back.</summary>
    internal void Returned() => Returning = false;

    private void Visit(Vector3D feet)
    {
        foreach (OnboardingCheckpoint checkpoint in _raid.Checkpoints.Where(candidate => candidate.Box.Touches(feet, PlayerStartCapsule.Group)))
        {
            if (!_visited.Add(checkpoint.Actor) && checkpoint.FirstTimeOnly)
            {
                continue;
            }

            Location = checkpoint.RespawnLocation;
            Yaw = checkpoint.RespawnRotation.Yaw;
        }
    }
}
