using Ares.Common.Game.Enemies;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World;

/// <content>The sound traps raiders put down.</content>
public sealed partial class RaidWorld
{
    private readonly List<RaidSoundTrap> _soundTrapAlarms = [];

    /// <summary>The sound traps raiders put down. Used on the game loop only.</summary>
    public WorldSoundTraps SoundTraps { get; }

    /// <summary>Alarm pulses emitted by sound traps in this raid, in order.</summary>
    public IReadOnlyList<RaidSoundTrap> SoundTrapAlarms => _soundTrapAlarms;

    /// <summary>Returns and clears all pending sound trap alarm pulses.</summary>
    /// <returns>The drained alarm pulses, in order.</returns>
    public IReadOnlyList<RaidSoundTrap> TakeSoundTrapAlarms()
    {
        if (_soundTrapAlarms.Count == 0)
        {
            return [];
        }

        RaidSoundTrap[] taken = [.. _soundTrapAlarms];
        _soundTrapAlarms.Clear();
        return taken;
    }

    /// <summary>Places a sound trap in the raid on behalf of a raider.</summary>
    /// <param name="player">The raider placing it.</param>
    /// <param name="definition">The extracted trap definition.</param>
    /// <param name="location">World location in centimetres.</param>
    /// <param name="rotation">World rotation.</param>
    /// <param name="now">Current raid clock time.</param>
    /// <returns>The placed trap.</returns>
    public RaidSoundTrap PutDownSoundTrap(RaidPlayer player, DeployableTrapDefinition definition, Vector3D location, Rotator rotation, double now)
    {
        ArgumentNullException.ThrowIfNull(player);
        return SoundTraps.Place(definition, PlacedBy(player.Id, location), location, rotation, WorldSeconds(now));
    }

    // Records each sound trap alarm pulse and alerts nearby ARCs to investigate its origin.
    private void SoundTrapAlarmed(RaidSoundTrap trap)
    {
        _soundTrapAlarms.Add(trap);
        Arcs.HearWorldNoise(ArcWorldNoise.DoorBreach, trap.Location, Clock());
    }
}
