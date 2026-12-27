using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies;

/// <summary>A player in ground an ARC set on fire.</summary>
/// <param name="Fire">The fire.</param>
/// <param name="Target">The player's <see cref="ArcAiState.TargetComponentName"/> component.</param>
/// <param name="Flame">The flame that touches the player, in world centimetres.</param>
/// <param name="Impact">Where it does, in world centimetres.</param>
/// <param name="Normal">The way out of the player there (unit).</param>
public sealed record ArcGroundFireHit(WorldArcFire Fire, ulong Target, Vector3D Flame, Vector3D Impact, Vector3D Normal);

/// <summary>
/// The ground ARCs set on fire: when they die (<see cref="WorldFirePatch"/>), for those whose flame profile has it, and where
/// their lasers go (<see cref="WorldScorch"/>). It burns on after its ARC, wreck and all, and burns players only.
/// </summary>
public sealed partial class WorldArcs
{
    // Name of the log line of each patch of fire.
    private const string GroundFireEventName = "raid_arc_ground_fire";

    // Sets the throw of a fire apart from its ARC's movement and weapons, which are drawn with the same seed.
    private const int GroundFireSalt = 0x46495245;

    private readonly List<WorldArcFire> _fires = [];
    private int _firesLit;

    /// <summary>The ground that burns now.</summary>
    public IReadOnlyList<WorldArcFire> Fires => _fires;

    /// <summary>Where players in such a fire are reported, each at every moment it burns; without, nowhere.</summary>
    public Action<ArcGroundFireHit>? GroundFireLanded { get; init; }

    // An ARC that just died leaves its fire where it is. Without collision there is no ground to burn.
    private void LeaveFire(WorldArc arc, ArcMotion motion, double now)
    {
        if (Collision is null || _builds[arc.Class].Profile.Flame is not { GroundFire: { } fire } profile)
        {
            return;
        }

        ArcPose pose = Pose(arc);
        const double Degrees = 180 / Math.PI;
        _fires.Add(new WorldFirePatch(_firesLit++, arc, pose.Location, new Rotator(pose.Pitch * Degrees, pose.Yaw * Degrees, pose.Roll * Degrees), now, profile, fire,
            Collision, new Random(motion.Seed ^ GroundFireSalt)));
        DamageEvents.Add(new ArcDamageLogEntry(GroundFireEventName, string.Create(CultureInfo.InvariantCulture,
            $"{Describe(arc)} leaves fire at ({pose.Location.X:0}, {pose.Location.Y:0}, {pose.Location.Z:0})")));
    }

    /// <inheritdoc/>
    WorldScorch? IArcSurroundings.Scorch(WorldArc arc, ArcLaserScorch scorch, ArcTargetBody body, Vector3D location, Double3 normal, double now)
    {
        if (BurningEffects.All.FirstOrDefault(burn => burn.Definition.EffectClass == scorch.Effect) is not { } effect)
        {
            return null;
        }

        WorldScorch ground = new(_firesLit++, arc, scorch, effect, location, normal, now, body);
        _fires.Add(ground);
        return ground;
    }

    // Every fire spreads on and burns whoever stands in it, until it is out.
    private void SpreadFire(double now)
    {
        if (_fires.Count == 0)
        {
            return;
        }

        IReadOnlyList<ArcSensedPlayer> players = Players?.Invoke() ?? [];
        List<ArcGroundFireHit> landed = [];
        foreach (WorldArcFire fire in _fires)
        {
            landed.AddRange(fire.Advance(now, players));
        }

        _fires.RemoveAll(fire => fire.EndsAt <= now);
        foreach (ArcGroundFireHit hit in landed)
        {
            GroundFireLanded?.Invoke(hit);
        }
    }
}
