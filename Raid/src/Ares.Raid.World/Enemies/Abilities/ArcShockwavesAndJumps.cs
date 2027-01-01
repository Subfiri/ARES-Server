using System.Globalization;
using Ares.Common.GameData;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// The shockwaves one ARC lets out around itself (<see cref="ArcShockwave"/>) and its jumps (<see cref="ArcJumping"/>). They
/// are one ability because they depend on each other: only one runs at a time, a jump at its target waits a while after a
/// shockwave, and an ARC whose jumps do not get it free orders the shockwave that destroys it. Both reach players and other
/// ARCs as an explosion does.
/// </summary>
/// <param name="waves">Its shockwaves.</param>
/// <param name="jumping">Its jumps, or null.</param>
internal sealed class ArcShockwavesAndJumps(ArcShockwave[] waves, ArcJumping? jumping) : IArcAttack
{
    /// <summary>Name of the log line of each shockwave of an ARC.</summary>
    public const string ShockwaveEventName = "raid_arc_shockwave";

    /// <summary>Name of the log line of each jump of an ARC, once it landed.</summary>
    public const string JumpEventName = "raid_arc_jump";

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.ShockwavesAndJumps;

    /// <inheritdoc/>
    public bool Idle => jumping is null or { Idle: true } && Array.TrueForAll(waves, static wave => wave.Idle);

    /// <inheritdoc/>
    public bool HoldsStill => Jumps || LetsOut;

    /// <inheritdoc/>
    public bool HoldsOthers => false;

    /// <inheritdoc/>
    public ArcStatuses Statuses => jumping is { Flies: true } ? ArcStatuses.Jumping | ArcStatuses.FeetSilent : ArcStatuses.None;

    /// <inheritdoc/>
    public ArcAttackState? StateOf(int capabilityId, IReadOnlyList<double> health)
    {
        foreach (ArcShockwave wave in waves)
        {
            if (wave.StateOf(capabilityId, health) is { } state)
            {
                return state;
            }
        }

        return null;
    }

    private bool Jumps => jumping is { Busy: true };

    // Whether one of the shockwaves runs.
    private bool LetsOut => Array.Exists(waves, static wave => wave.Busy);

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        double shockwaveAt = double.NegativeInfinity;
        foreach (ArcShockwave wave in waves)
        {
            // One that runs itself is not held by that: it only matters for one that could start.
            if (wave.Update(now, situation with { Held = situation.Held || Jumps || LetsOut }))
            {
                LetOut(now, arc, wave, world);
            }

            shockwaveAt = Math.Max(shockwaveAt, wave.WentOffAt);
        }

        // Its own shockwave may just have destroyed it.
        if (jumping?.Update(now, situation with { Dead = world.IsWreck(arc), Held = situation.Held || LetsOut }, shockwaveAt) is not { } outcome)
        {
            return;
        }

        if (outcome.GivesUp)
        {
            Array.Find(waves, static wave => wave.Destroys)?.Order();
        }

        if (outcome.Landed is { } landed)
        {
            Land(now, arc, landed, world);
        }
    }

    // A shockwave goes off: it reaches everyone around, and one that is the ARC's last breaks it.
    private static void LetOut(double now, WorldArc arc, ArcShockwave wave, IArcSurroundings world)
    {
        if (wave.Destroys)
        {
            world.Explode(arc, wave.Wave, now);
            return;
        }

        Vector3D origin = world.Pose(arc).Location;
        ArcBlastHits? hits = world.Reach(arc, wave.Wave, origin);
        world.Log(ShockwaveEventName, arc,
            string.Create(CultureInfo.InvariantCulture, $"let out a shockwave, reaching {hits?.Players.Count ?? 0} players and {hits?.Arcs.Count ?? 0} ARCs"), now);
        world.Hurt(arc, wave.Wave, origin, hits, now, wave.Wave.Damage[0].Type);
    }

    private static void Land(double now, WorldArc arc, ArcJump jump, IArcSurroundings world)
    {
        Vector3D place = world.Pose(arc).Location;
        ArcExplosion blast = Impact(jump);
        ArcBlastHits? hits = world.Reach(arc, blast, place);
        world.Log(JumpEventName, arc,
            string.Create(CultureInfo.InvariantCulture, $"{(jump.Frees ? "jumped to get free" : "jumped at its target")}, reaching {hits?.Players.Count ?? 0} players"), now);
        world.Hurt(arc, blast, place, hits, now, blast.Damage[0].Type);
    }

    // What a jump does where it lands, as an explosion.
    private static ArcExplosion Impact(ArcJump jump) => new(jump.CapabilityId, jump.Name, jump.PartIds, jump.RequiredIntactness, false, jump.StateMachineClass, 0, 0, jump.AbilityClass, 0,
        jump.HitEffects[0], jump.Damage, jump.Area, [])
    {
        Push = jump.Push,
    };
}
