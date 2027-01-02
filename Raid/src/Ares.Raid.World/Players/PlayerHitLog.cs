using Ares.Common.Game.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Net.GameplayTags;

namespace Ares.Raid.World.Players;

/// <summary>Where a hit on a player came from and where it landed, as clients are shown it.</summary>
/// <param name="Instigator">The actor that dealt it (an ARC or another player's character), 0 for none; clients are only told of an ARC.</param>
/// <param name="Arc">The index of the ARC that dealt it, null for none; clients name it only while they have that ARC.</param>
/// <param name="ProjectileClass">The class path of the projectile that dealt it, null for none; its default object is what dealt it.</param>
/// <param name="AttackOrigin">Where the attack came from, in world centimetres.</param>
/// <param name="ImpactLocation">Where it hit the player, in world centimetres.</param>
/// <param name="ImpactNormal">The surface normal there (unit; zero for none).</param>
/// <param name="DamageTag">The hit's damage tag (its hit reaction's damage type and its gameplay cue).</param>
public sealed record PlayerHitSource(
    ulong Instigator,
    int? Arc,
    string? ProjectileClass,
    Vector3D AttackOrigin,
    Vector3D ImpactLocation,
    Vector3D ImpactNormal,
    NetGameplayTag DamageTag)
{
    /// <summary>Technical name of the item that dealt it; null for none, or one that is not known.</summary>
    public string? Item { get; init; }

    /// <summary>Identifier of the single thrown or placed item that dealt it, or 0 for none.</summary>
    public long ItemUseId { get; init; }
}

/// <summary>A hit with damage a player took, as the raid notes it for the end-of-round screen.</summary>
/// <param name="Player">The player.</param>
/// <param name="Outcome">What it did.</param>
/// <param name="Shown">Where it came from and where it landed.</param>
/// <param name="Cause">What a downing or killing hit counts as.</param>
/// <param name="Attacker">User id of the player who dealt it, or null.</param>
/// <param name="Before">The player's life state before it.</param>
public sealed record PlayerDamageTaken(RaidPlayer Player, PlayerDamageOutcome Outcome, PlayerHitSource Shown, PlayerDeathCause Cause, long? Attacker,
    PlayerStateStatus Before);

/// <summary>A hit with damage a player took: what it did and where it came from.</summary>
/// <param name="Outcome">What it did.</param>
/// <param name="Source">Where it came from.</param>
/// <param name="Headshot">Whether it landed on the head.</param>
public sealed record PlayerHitReport(PlayerDamageOutcome Outcome, PlayerHitSource Source, bool Headshot);

/// <summary>
/// The hits with damage a player took, in order. The player's own client and the clients showing the player each keep a
/// cursor (<see cref="End"/> when they start) and take what came after it; old hits are dropped, so a client that falls
/// far behind skips them. Called on the raid's game loop only.
/// </summary>
public sealed class PlayerHitLog
{
    private const int Capacity = 64;
    private readonly Queue<PlayerHitReport> _hits = new();
    private long _start;

    /// <summary>Position after the newest hit.</summary>
    public long End => _start + _hits.Count;

    /// <summary>Appends a hit.</summary>
    /// <param name="hit">The hit.</param>
    public void Add(PlayerHitReport hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        _hits.Enqueue(hit);
        if (_hits.Count <= Capacity)
        {
            return;
        }

        _hits.Dequeue();
        _start++;
    }

    /// <summary>The hits from a cursor on (those still kept).</summary>
    /// <param name="cursor">Position the client has taken up to.</param>
    /// <returns>The hits, oldest first.</returns>
    public IReadOnlyList<PlayerHitReport> Since(long cursor) => [.. _hits.Skip((int)Math.Clamp(cursor - _start, 0, _hits.Count))];
}
