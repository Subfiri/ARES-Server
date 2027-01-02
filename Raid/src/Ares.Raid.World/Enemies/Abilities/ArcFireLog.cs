using System.Numerics;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>One thing clients are told about an ARC's weapon fire, at raid time <see cref="Time"/>.</summary>
/// <param name="Time">Raid clock, in seconds.</param>
public abstract record ArcFireMessage(double Time);

/// <summary>A capability event (start, reset, stop) on the ARC's capability service.</summary>
/// <param name="Time">Raid clock, in seconds.</param>
/// <param name="Event">The event, its sequence number already assigned.</param>
public sealed record ArcCapabilityEventMessage(double Time, CapabilityEvent Event) : ArcFireMessage(Time);

/// <summary>Capability state-machine state changes on the ARC's capability service, sent as one call.</summary>
/// <param name="Time">Raid clock, in seconds.</param>
/// <param name="States">The changes, their sequence numbers already assigned.</param>
public sealed record ArcCapabilityStatesMessage(double Time, IReadOnlyList<CapabilityStateChange> States) : ArcFireMessage(Time);

/// <summary>A procedural activation pattern the ARC starts (the client derives the pattern from it).</summary>
/// <param name="Time">Raid clock, in seconds.</param>
/// <param name="Activation">The call.</param>
public sealed record ArcActivationMessage(double Time, ProceduralActivationCall Activation) : ArcFireMessage(Time);

/// <summary>One activation of a capability that has a pattern of its own, such as a wave of shrapnel.</summary>
/// <param name="Time">Raid clock, in seconds.</param>
/// <param name="CapabilityId">The capability.</param>
public sealed record ArcCustomActivationMessage(double Time, byte CapabilityId) : ArcFireMessage(Time);

/// <summary>Where a capability shoots that does not shoot right at its target, such as one of several laser beams.</summary>
/// <param name="Time">Raid clock, in seconds.</param>
/// <param name="CapabilityId">The capability.</param>
/// <param name="Location">The place, in world centimetres.</param>
public sealed record ArcTargetLocationMessage(double Time, byte CapabilityId, Vector3D Location) : ArcFireMessage(Time);

/// <summary>The middle of the places a capability is about to shoot at.</summary>
/// <param name="Time">Raid clock, in seconds.</param>
/// <param name="CapabilityId">The capability.</param>
/// <param name="Location">The place, in world centimetres.</param>
public sealed record ArcEffectCentreMessage(double Time, byte CapabilityId, Vector3D Location) : ArcFireMessage(Time);

/// <summary>What a capability that shoots at several places or targets does at one of them.</summary>
/// <param name="Time">Raid clock, in seconds.</param>
/// <param name="CapabilityId">The capability.</param>
/// <param name="Type">What it does.</param>
/// <param name="Target">The target's <see cref="ArcAiState.TargetComponentName"/> component; 0 for a place that is no target's.</param>
/// <param name="Location">The place, in world centimetres; null for a target that is enough by itself.</param>
public sealed record ArcTargetEventMessage(double Time, byte CapabilityId, CapabilityTargetEventType Type, ulong Target, Vector3D? Location) : ArcFireMessage(Time);

/// <summary>A capability that shoots at several places warned of the last of them.</summary>
/// <param name="Time">Raid clock, in seconds.</param>
/// <param name="CapabilityId">The capability.</param>
public sealed record ArcWarningsOverMessage(double Time, byte CapabilityId) : ArcFireMessage(Time);

/// <summary>The ARC's dome stopped a shot (<see cref="ArcDome.Deflected"/>).</summary>
/// <param name="Time">Raid clock, in seconds.</param>
/// <param name="Place">Where, in world centimetres.</param>
public sealed record ArcDeflectionMessage(double Time, Vector3D Place) : ArcFireMessage(Time);

/// <summary>A stun started to show on parts of the ARC, or is over (<see cref="ArcHealthService.PartStunChanged"/>).</summary>
/// <param name="Time">Raid clock, in seconds.</param>
/// <param name="Parts">The parts' ids.</param>
/// <param name="Stunned">Whether they are stunned.</param>
public sealed record ArcPartStunMessage(double Time, IReadOnlyList<int> Parts, bool Stunned) : ArcFireMessage(Time);

/// <summary>The ARC takes off for a jump, or lands from one (<see cref="ArcJumpEffects"/>).</summary>
/// <param name="Time">Raid clock, in seconds.</param>
/// <param name="Lands">Whether it lands.</param>
/// <param name="Radius">How far around it the jump reaches where it lands, in centimetres.</param>
/// <param name="Place">Where its body is, in world centimetres.</param>
public sealed record ArcJumpEffectMessage(double Time, bool Lands, double Radius, Vector3D Place) : ArcFireMessage(Time);

/// <summary>One bullet the ARC fires.</summary>
/// <param name="Time">Raid clock, in seconds.</param>
/// <param name="Start">Muzzle position, world centimetres.</param>
/// <param name="Velocity">Initial velocity, centimetres per second.</param>
/// <param name="Range">Bullet range, centimetres.</param>
/// <param name="GravityScale">Gravity scale of the projectile.</param>
/// <param name="ProjectileClass">Class path of the projectile.</param>
public sealed record ArcShotMessage(double Time, Vector3D Start, Vector3 Velocity, float Range, float GravityScale, string ProjectileClass)
    : ArcFireMessage(Time);

/// <summary>One projectile a player's weapon fires.</summary>
/// <param name="Time">Raid clock, in seconds.</param>
/// <param name="Shooter">The player.</param>
/// <param name="Pawn">Network id of their character.</param>
/// <param name="Shot">The projectile.</param>
public sealed record PlayerShotMessage(double Time, long Shooter, ulong Pawn, ArcShotMessage Shot) : ArcFireMessage(Time);

/// <summary>A bullet of the ARC arriving where it hits the world, having met no player on its way.</summary>
/// <param name="Time">Raid clock when it arrives, in seconds.</param>
/// <param name="Impact">The impact.</param>
/// <param name="ProjectileClass">Class path of the projectile.</param>
public sealed record ArcImpactMessage(double Time, ArcBulletImpact Impact, string ProjectileClass) : ArcFireMessage(Time);

/// <summary>A bullet of the ARC flying into a player.</summary>
/// <param name="Time">Raid clock when it does, in seconds.</param>
/// <param name="Target">The player's target component (<see cref="ArcBulletHit.Target"/>).</param>
/// <param name="Muzzle">Where it was fired from, world centimetres.</param>
/// <param name="Impact">Where it hits them.</param>
/// <param name="ProjectileClass">Class path of the projectile.</param>
public sealed record ArcPlayerHitMessage(double Time, ulong Target, Vector3D Muzzle, ArcBulletImpact Impact, string ProjectileClass) : ArcFireMessage(Time);

/// <summary>Where a bullet hits something.</summary>
/// <param name="Point">Impact point, world centimetres.</param>
/// <param name="Normal">Surface normal at the impact.</param>
/// <param name="Direction">Bullet direction at the impact (unit).</param>
/// <param name="Seconds">Flight time from the muzzle to the impact.</param>
public readonly record struct ArcBulletImpact(Vector3D Point, Vector3 Normal, Vector3 Direction, double Seconds);

/// <summary>
/// An ARC's fire messages in order. Each client keeps a cursor (<see cref="End"/> when its channel opens) and takes what
/// came after it, once it was told of the attacks and the stun that ran by then (<see cref="Running"/>); old messages are dropped, so a
/// client that falls far behind skips them.
/// </summary>
public sealed class ArcFireLog
{
    private const int Capacity = 256;
    private readonly Queue<ArcFireMessage> _messages = new();

    // The start of each attack that runs, in the order they started, and the latest state it entered.
    private readonly List<(ArcCapabilityEventMessage Start, ArcCapabilityStatesMessage? State)> _attacks = [];

    /// <summary>Position of the oldest message still kept.</summary>
    public long Start { get; private set; }

    /// <summary>Position after the newest message.</summary>
    public long End => Start + _messages.Count;

    /// <summary>Appends a message.</summary>
    /// <param name="message">The message.</param>
    public void Add(ArcFireMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        Track(message);
        _messages.Enqueue(message);
        if (_messages.Count <= Capacity)
        {
            return;
        }

        _messages.Dequeue();
        Start++;
    }

    /// <summary>The messages from a cursor on (those still kept).</summary>
    /// <param name="cursor">Position the client has taken up to.</param>
    /// <returns>The messages, oldest first.</returns>
    public IEnumerable<ArcFireMessage> Since(long cursor) => _messages.Skip((int)Math.Clamp(cursor - Start, 0, _messages.Count));

    /// <summary>The stun that shows on parts of the ARC, as it started; null while none does.</summary>
    public ArcPartStunMessage? Stun { get; private set; }

    /// <summary>
    /// What tells a client that comes now of the attacks that run, how each started against its target and the state it is in,
    /// and of the <see cref="Stun"/>.
    /// </summary>
    /// <returns>The messages, with the numbers they had; none while neither runs.</returns>
    public IReadOnlyList<ArcFireMessage> Running() =>
        [.. _attacks.SelectMany(attack => (ArcFireMessage?[])[attack.Start, attack.State]).Append(Stun).OfType<ArcFireMessage>()];

    private void Track(ArcFireMessage message)
    {
        switch (message)
        {
            case ArcCapabilityEventMessage { Event: { Type: CapabilityEventType.Start, Target: not 0 } } start:
                Forget(start.Event.CapabilityId);
                _attacks.Add((start, null));
                break;
            case ArcCapabilityEventMessage { Event.Type: CapabilityEventType.Stop } stop:
                Forget(stop.Event.CapabilityId);
                break;
            case ArcCapabilityStatesMessage entered:
                foreach (CapabilityStateChange change in entered.States)
                {
                    int index = _attacks.FindIndex(attack => attack.Start.Event.CapabilityId == change.CapabilityId);
                    if (index >= 0)
                    {
                        _attacks[index] = (_attacks[index].Start, new ArcCapabilityStatesMessage(entered.Time, [change]));
                    }
                }

                break;
            case ArcPartStunMessage stun:
                Stun = stun.Stunned ? stun : null;
                break;
        }
    }

    private void Forget(byte capability) => _attacks.RemoveAll(attack => attack.Start.Event.CapabilityId == capability);
}
