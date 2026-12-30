using Ares.Common.GameData;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>Lifecycle phase of a Bully (<c>C_Tarragon_01</c>) after its head breaks.</summary>
public enum BullyEnragePhase
{
    /// <summary>Head intact; normal combat behavior.</summary>
    Calm,

    /// <summary>Head broken; <c>EAIEmotionalState::Enraged</c> is active and fire patches can emit.</summary>
    Enraged,

    /// <summary>Self-destruct wind-up warning is running (timed from the shared <c>arc-explosions.json</c> entry).</summary>
    SelfDestructWindingUp,

    /// <summary>Self-destruct detonated; terminal phase.</summary>
    Exploded,

    /// <summary>Stopped due to death before self-destruct finished.</summary>
    Stopped,
}

/// <summary>A fire patch spawn emitted by an enraged Bully.</summary>
/// <param name="MaxFlames">Maximum flame particles in this patch (<c>MaxParticles</c> = <see cref="BullyEnrage.FirePatchMaxFlames"/>).</param>
/// <param name="SpawnedAt">Raid clock time when the patch was spawned, in seconds.</param>
/// <param name="EndsAt">Raid clock time when the patch expires, in seconds.</param>
public sealed record BullyFirePatchEvent(int MaxFlames, double SpawnedAt, double EndsAt);

/// <summary>
/// Tracks the Bully's extracted enrage state (<c>Part.Decorator.ID.Head</c> break to <c>EAIEmotionalState::Enraged</c>),
/// its fire patch emission cadence, and its self-destruct wind-up timer. Undecoded values such as ground-fire ball radius,
/// bounciness, or self-destruct trigger distance are intentionally not modeled here.
/// </summary>
public sealed class BullyEnrageState
{
    private const double TimeTolerance = 0.005;

    private double _lastUpdate = double.NegativeInfinity;
    private double _lastPatchAt = double.NegativeInfinity;
    private double _windUpStartedAt;
    private double _selfDestructDelaySeconds;

    /// <summary>Current phase.</summary>
    public BullyEnragePhase Phase { get; private set; }

    /// <summary>Raid clock time when the Bully became enraged, or null while calm.</summary>
    public double? EnragedAt { get; private set; }

    /// <summary>Whether the enraged fire patch has been emitted (<see cref="BullyEnrage.FirePatchMaxFlames"/> is <c>MaxParticles</c> in one patch).</summary>
    private bool _emittedPatch;

    /// <summary>Whether the Bully is currently enraged (including during self-destruct wind-up).</summary>
    public bool IsEnraged => Phase is BullyEnragePhase.Enraged or BullyEnragePhase.SelfDestructWindingUp;

    /// <summary>
    /// Handles a destroyed part event. Only <see cref="BullyEnrage.EnragePartId"/> (<c>Head</c>) transitions from
    /// <see cref="BullyEnragePhase.Calm"/> to <see cref="BullyEnragePhase.Enraged"/>.
    /// </summary>
    /// <param name="partId">The destroyed part id.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>True when this call transitioned the Bully into <see cref="BullyEnragePhase.Enraged"/>.</returns>
    public bool OnPartBroken(int partId, double now)
    {
        if (Phase != BullyEnragePhase.Calm || partId != BullyEnrage.EnragePartId)
        {
            return false;
        }

        Phase = BullyEnragePhase.Enraged;
        EnragedAt = now;
        _lastPatchAt = now - BullyEnrage.FirePatchBurnInterval;
        return true;
    }

    /// <summary>
    /// Starts the self-destruct warning while enraged using timings from the shared <c>arc-explosions.json</c> entry.
    /// </summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="explosion">The extracted self-destruct <see cref="ArcExplosion"/> entry for the Bully.</param>
    /// <returns>True if the wind-up started.</returns>
    public bool StartSelfDestruct(double now, ArcExplosion explosion)
    {
        ArgumentNullException.ThrowIfNull(explosion);
        if (Phase != BullyEnragePhase.Enraged)
        {
            return false;
        }

        Phase = BullyEnragePhase.SelfDestructWindingUp;
        _windUpStartedAt = now;
        _selfDestructDelaySeconds = explosion.WindUpSeconds + explosion.ReadySeconds + explosion.TimerSeconds;
        return true;
    }

    /// <summary>
    /// Advances enrage fire-patch emission and self-destruct wind-up to <paramref name="now"/>.
    /// </summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="dead">Whether the Bully is dead (cancels any pending self-destruct).</param>
    /// <param name="patches">Any fire patch events emitted during this step.</param>
    /// <returns>True at the single update when self-destruct detonates.</returns>
    public bool Advance(double now, bool dead, out IReadOnlyList<BullyFirePatchEvent> patches)
    {
        patches = [];
        if (!(now > _lastUpdate) || Phase is BullyEnragePhase.Calm or BullyEnragePhase.Exploded or BullyEnragePhase.Stopped)
        {
            return false;
        }

        _lastUpdate = now;
        if (dead)
        {
            Phase = BullyEnragePhase.Stopped;
            return false;
        }

        if (!_emittedPatch && now - _lastPatchAt + TimeTolerance >= BullyEnrage.FirePatchBurnInterval)
        {
            _emittedPatch = true;
            _lastPatchAt = now;
            patches = [new BullyFirePatchEvent(BullyEnrage.FirePatchMaxFlames, now, now + BullyEnrage.FirePatchSeconds)];
        }

        if (Phase != BullyEnragePhase.SelfDestructWindingUp
            || now - _windUpStartedAt + TimeTolerance < _selfDestructDelaySeconds)
        {
            return false;
        }

        Phase = BullyEnragePhase.Exploded;
        return true;
    }
}
