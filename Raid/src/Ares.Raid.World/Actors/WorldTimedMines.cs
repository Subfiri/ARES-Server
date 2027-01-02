using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Actors;

/// <summary>What a placed timed mine does now.</summary>
public enum TimedMinePhase
{
    /// <summary>Placed in the world and waiting for its fuse or explicit detonation.</summary>
    Placed,

    /// <summary>Detonated and applied its blast and push.</summary>
    Detonated,

    /// <summary>Removed without detonating.</summary>
    Removed,
}

/// <summary>A timed explosive mine (<c>DA_Item_TimedMine_Explosive</c>) placed in a raid.</summary>
/// <param name="Index">Its index among the raid's timed mines.</param>
/// <param name="Trap">Its extracted deployable trap definition.</param>
/// <param name="Owner">Who placed it, as they were then.</param>
/// <param name="Location">Where it stands, in world centimetres.</param>
/// <param name="Rotation">How it is oriented.</param>
/// <param name="PlacedAt">Raid world time it was placed.</param>
/// <param name="FuseSeconds">
/// Optional fuse duration in seconds. Defaults to <see cref="WorldTimedMines.DefaultFuseSeconds"/> (<c>7.7s</c>),
/// proven from <c>ExecuteUbergraph_BP_WItem_TimedMine_Explosive</c> bytecode; pass <see langword="null"/> for manual
/// detonation only.
/// </param>
public sealed record RaidTimedMine(
    int Index,
    DeployableTrapDefinition Trap,
    RoundShooter Owner,
    Vector3D Location,
    Rotator Rotation,
    double PlacedAt,
    double? FuseSeconds = null)
{
    /// <summary>What it does now.</summary>
    public TimedMinePhase Phase { get; init; }

    /// <summary>Unique identifier of this placed mine so its damage and kills count together.</summary>
    public long ItemUseId { get; init; } = ItemUseIds.Next();

    /// <summary>Raid world time its current phase began.</summary>
    public double Since { get; init; } = PlacedAt;

    /// <summary>Whether it is still standing in the world.</summary>
    public bool Stands => Phase == TimedMinePhase.Placed;

    /// <summary>Whether it has ended (detonated or removed).</summary>
    public bool Gone => Phase is TimedMinePhase.Detonated or TimedMinePhase.Removed;

    /// <summary>Raid world time it will detonate automatically, or <see langword="null"/> when no fuse duration is set.</summary>
    public double? DetonatesAt => FuseSeconds is { } fuse ? PlacedAt + fuse : null;

    /// <summary>What the mine does when it detonates.</summary>
    public JumpMineBurst BurstEffect => new(Trap.Blast, Trap.Push, Trap.Leaves);
}

/// <summary>
/// Server-side lifecycle for the timed explosive mine (<c>DA_Item_TimedMine_Explosive</c>), driven by the extracted
/// <see cref="DeployableTrapDefinition"/> metadata and the Blueprint fuse constant <see cref="DefaultFuseSeconds"/>
/// verified in <c>ExecuteUbergraph_BP_WItem_TimedMine_Explosive</c> (<c>HasAuthority</c> at <c>file+0x0BEC</c> calls
/// <c>KismetSystemLibrary::Delay(7.7f)</c> at <c>file+0x0C08</c> with <c>Linkage=0x000F</c> resuming into
/// <c>Detonate_Server</c> at <c>file+0x05FD</c>). Used on the game loop only.
/// </summary>
/// <param name="burst">Called when a timed mine detonates.</param>
public sealed class WorldTimedMines(Action<RaidTimedMine> burst)
{
    /// <summary>Technical name of the timed explosive mine item.</summary>
    public const string TechnicalName = "DA_Item_TimedMine_Explosive";

    /// <summary>
    /// Server fuse duration in seconds (<c>7.7f</c>) from <c>ExecuteUbergraph_BP_WItem_TimedMine_Explosive</c>
    /// (<c>bc+0x061A / file+0x0C08: Delay(7.7f, Linkage=0x000F)</c> → <c>bc+0x000F / file+0x05FD: Detonate_Server</c>).
    /// The looping <c>0.35s</c> <c>IncrementBomb</c> timer (<c>file+0x0CA0</c>) drives audio pitch (<c>1.0→1.2</c>)
    /// and material/FX scalars (<c>BombProgress += 0.06</c>).
    /// </summary>
    public const double DefaultFuseSeconds = 7.7;

    private readonly List<RaidTimedMine> _mines = [];
    private readonly List<int> _live = [];

    /// <summary>Every timed mine in the raid by index, including detonated and removed ones.</summary>
    public IReadOnlyList<RaidTimedMine> All => _mines;

    /// <summary>Indices of timed mines that are not gone, oldest first.</summary>
    public IReadOnlyList<int> Live => _live;

    /// <summary>
    /// Whether an extracted <see cref="DeployableTrapDefinition"/> is the timed explosive mine with a decoded blast
    /// definition and no Angelscript <c>ServerTriggers</c>.
    /// </summary>
    /// <param name="definition">The trap definition.</param>
    public static bool IsTimedMine(DeployableTrapDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition is
        {
            TechnicalName: TechnicalName,
            Blast: not null,
            ServerTriggers.Count: 0,
        };
    }

    /// <summary>Places a timed mine in the raid.</summary>
    /// <param name="trap">The extracted <c>DA_Item_TimedMine_Explosive</c> definition.</param>
    /// <param name="owner">Who placed it.</param>
    /// <param name="location">Where it stands, in world centimetres.</param>
    /// <param name="rotation">How it is oriented.</param>
    /// <param name="now">Current raid world time.</param>
    /// <param name="fuseSeconds">
    /// Optional fuse duration in seconds; defaults to <see cref="DefaultFuseSeconds"/> (<c>7.7s</c>), or pass
    /// <see langword="null"/> for manual detonation only.
    /// </param>
    /// <returns>The placed mine.</returns>
    public RaidTimedMine Place(
        DeployableTrapDefinition trap,
        RoundShooter owner,
        Vector3D location,
        Rotator rotation,
        double now,
        double? fuseSeconds = DefaultFuseSeconds)
    {
        if (!IsTimedMine(trap))
        {
            throw new ArgumentException($"'{trap.TechnicalName}' is not a valid timed mine definition.", nameof(trap));
        }

        if (!double.IsFinite(now))
        {
            throw new ArgumentOutOfRangeException(nameof(now), now, "Raid world time must be finite.");
        }

        if (fuseSeconds is { } fuse && (!double.IsFinite(fuse) || fuse < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(fuseSeconds), fuseSeconds, "Fuse duration must be null, finite, and non-negative.");
        }

        int index = _mines.Count;
        RaidTimedMine mine = new(index, trap, owner, location, rotation, now, fuseSeconds);
        _mines.Add(mine);
        _live.Add(index);
        return mine;
    }

    /// <summary>Detonates a placed timed mine if it is still standing.</summary>
    /// <param name="index">Mine index.</param>
    /// <param name="now">Current raid world time.</param>
    /// <returns><see langword="true"/> if the mine detonated; otherwise <see langword="false"/>.</returns>
    public bool Detonate(int index, double now)
    {
        if (index < 0 || index >= _mines.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "Timed mine index is out of range.");
        }

        if (!double.IsFinite(now))
        {
            throw new ArgumentOutOfRangeException(nameof(now), now, "Raid world time must be finite.");
        }

        RaidTimedMine current = _mines[index];
        if (!current.Stands)
        {
            return false;
        }

        RaidTimedMine detonated = current with { Phase = TimedMinePhase.Detonated, Since = now };
        _mines[index] = detonated;
        _ = _live.Remove(index);
        burst(detonated);
        return true;
    }

    /// <summary>Removes a placed timed mine without detonating it.</summary>
    /// <param name="index">Mine index.</param>
    /// <param name="now">Current raid world time.</param>
    /// <returns><see langword="true"/> if the mine was removed; otherwise <see langword="false"/>.</returns>
    public bool Remove(int index, double now)
    {
        if (index < 0 || index >= _mines.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "Timed mine index is out of range.");
        }

        if (!double.IsFinite(now))
        {
            throw new ArgumentOutOfRangeException(nameof(now), now, "Raid world time must be finite.");
        }

        RaidTimedMine current = _mines[index];
        if (!current.Stands)
        {
            return false;
        }

        _mines[index] = current with { Phase = TimedMinePhase.Removed, Since = now };
        _ = _live.Remove(index);
        return true;
    }

    /// <summary>Advances live timed mines, detonating any whose explicit <see cref="RaidTimedMine.FuseSeconds"/> has elapsed.</summary>
    /// <param name="now">Current raid world time.</param>
    public void Step(double now)
    {
        if (!double.IsFinite(now))
        {
            throw new ArgumentOutOfRangeException(nameof(now), now, "Raid world time must be finite.");
        }

        if (_live.Count == 0)
        {
            return;
        }

        int[] due =
        [
            .. _live.Where(index => _mines[index].DetonatesAt is { } at && now >= at),
        ];

        foreach (int index in due)
        {
            _ = Detonate(index, now);
        }
    }
}
