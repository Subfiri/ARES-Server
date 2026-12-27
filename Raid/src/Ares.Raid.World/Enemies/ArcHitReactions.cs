using Ares.Common.Game.Enemies;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies;

/// <summary>What the raid knows of a shooter when its bullet hits something.</summary>
/// <param name="Pawn">Network id of its character, 0 when unknown.</param>
/// <param name="Location">Where its character is, in world centimetres; null before its movement is known.</param>
/// <param name="Target">Its character's component ARCs target (<see cref="ArcAiState.TargetComponentName"/>), 0 when unknown.</param>
/// <param name="Vanished">The shooter vanished (an operator hid them): their hits still push ARCs and damage what they hit, but no ARC is provoked by or hears them.</param>
public sealed record ArcShooter(ulong Pawn, Vector3D? Location, ulong Target = 0, bool Vanished = false)
{
    /// <summary>Its weapons, which learn of the hits their projectiles land; null when unknown.</summary>
    public RaidWeapons? Weapons { get; init; }
}

/// <summary>
/// Turns the raid's accepted bullet hits on ARCs into their physical reactions (<see cref="WorldArcs.ApplyBulletHit"/>)
/// and their damage (<see cref="WorldArcs.Shoot"/>), and the fire of incendiary rounds (<see cref="WorldArcs.Ignite"/>). A hit's force class is that of the bullets of the gun that
/// fired it (<see cref="BulletImpacts"/>) and its direction the bullet's trace. Its impact point is moved by the way the ARC
/// moved since the shooter's client saw it there, so the hit lands where it struck the ARC. Its damage is that of
/// its shot on the hit bone's part over the distance from the shooter's character (the bullet's trace start while
/// the character's position is unknown), credited to the shooter's character. The hit ARC identifies the shooter and goes
/// into combat on them (<see cref="WorldArcs.Provoke"/>), and every hit, on an ARC or not, is a bullet the ARCs it flew past
/// hear (<see cref="WorldArcs.HearBullet"/>). A hit on another player's character is handed on to the raid, which applies its
/// damage. It runs on the raid's network thread, like the ARCs' advance.
/// </summary>
/// <param name="arcs">The raid's ARCs.</param>
/// <param name="impacts">The force class of each firearm's bullets.</param>
/// <param name="shooter">What the raid knows of the player who fired a bullet; null when the player is unknown.</param>
/// <param name="playerHit">Applies the damage of a hit on another player's character.</param>
public sealed class ArcHitReactions(WorldArcs arcs, BulletImpacts impacts, Func<BulletHit, ArcShooter?> shooter, Action<BulletHit> playerHit) : IBulletHitSink
{
    private readonly WorldArcs _arcs = arcs ?? throw new ArgumentNullException(nameof(arcs));
    private readonly BulletImpacts _impacts = impacts ?? throw new ArgumentNullException(nameof(impacts));
    private readonly Func<BulletHit, ArcShooter?> _shooter = shooter ?? throw new ArgumentNullException(nameof(shooter));
    private readonly Action<BulletHit> _playerHit = playerHit ?? throw new ArgumentNullException(nameof(playerHit));

    /// <summary>Takes a hit on neither an ARC nor a player, which may have landed on a mine.</summary>
    public Action<BulletHit>? OtherHit { get; init; }

    /// <summary>Optional server-side shot validator; when in <c>Enforce</c> mode, rejected hits are skipped.</summary>
    public ShotValidator? Validator { get; init; }

    /// <summary>Hits that pushed an ARC.</summary>
    public int Applied { get; private set; }

    /// <inheritdoc />
    public void Hit(BulletHit hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        if (!Finite(hit))
        {
            return;
        }

        ArcShooter? who = _shooter(hit);
        if (Validator is not null && !Validator.Validate(hit, who?.Location).Accepted)
        {
            return;
        }

        ulong target = who?.Target ?? 0;
        Vector3D from = who?.Location ?? hit.TraceStart;
        bool stopped = hit.Target is BulletHitTarget.Arc or BulletHitTarget.Player && _arcs.Deflects(from, Place(hit), hit.Arc, hit.At);
        if (hit is { Target: BulletHitTarget.Arc, Arc: { } arc })
        {
            if (!stopped)
            {
                React(hit, arc, who);
            }

            if (who is not { Vanished: true })
            {
                _arcs.Provoke(arc, target, from, hit.At);
            }
        }

        if (hit.Target == BulletHitTarget.Player && !stopped)
        {
            _playerHit(hit);
        }

        if (!stopped && hit is { Target: BulletHitTarget.Arc or BulletHitTarget.Player, Shot: { } shot })
        {
            who?.Weapons?.Landed(shot);
        }

        if (hit.Target == BulletHitTarget.World)
        {
            OtherHit?.Invoke(hit);
        }

        if (who is not { Vanished: true })
        {
            _arcs.HearBullet(target, from, hit.Shot?.Reach ?? GunshotLoudness.Ordinary, hit.TraceStart, hit.ImpactPoint, hit.At);
        }
    }

    // Whether the hit can be calculated with. One that is not a number would stay with the ARC it pushes for good, and an ARC
    // that is nowhere stops the raid for everybody.
    private static bool Finite(BulletHit hit)
    {
        Double3 start = Double3.From(hit.TraceStart);
        Double3 point = Double3.From(hit.ImpactPoint);
        return double.IsFinite((Double3.From(hit.TraceEnd) - start).LengthSquared()) && double.IsFinite((point - start).LengthSquared())
            && double.IsFinite((point - Double3.From(hit.ActorLocation ?? default)).LengthSquared());
    }

    // Where the hit is now: on an ARC, moved along with it since the shooter saw it.
    private Vector3D Place(BulletHit hit) => hit is { Arc: { } arc, ActorLocation: { } seen }
        ? (Double3.From(hit.ImpactPoint) + Double3.From(_arcs.Pose(arc).Location) - Double3.From(seen)).ToVector3D()
        : hit.ImpactPoint;

    private void React(BulletHit hit, WorldArc arc, ArcShooter? who)
    {
        Double3 start = Double3.From(hit.TraceStart);
        Double3 direction = Double3.From(hit.TraceEnd) - start;
        if (direction.LengthSquared() < 1e-6)
        {
            direction = Double3.From(hit.ImpactPoint) - start;
        }

        Double3 point = Double3.From(Place(hit));
        if (_arcs.ApplyBulletHit(arc, point.ToVector3D(), direction.ToVector3D(), _impacts.Of(hit.Shot?.Firearm)))
        {
            Applied++;
        }

        double distance = (Double3.From(hit.ImpactPoint) - Double3.From(who?.Location ?? hit.TraceStart)).Length();
        uint pawn = checked((uint)(who?.Pawn ?? 0));
        string bone = hit.Hit.BoneName.FullName;
        _arcs.Shoot(arc, bone, hit.Shot, distance, point.ToVector3D(), pawn);
        if (hit.Shot?.Burn is { } burn)
        {
            _ = _arcs.Ignite(arc, bone, burn, pawn, hit.At, hit.Shot.Firearm);
        }
    }
}
