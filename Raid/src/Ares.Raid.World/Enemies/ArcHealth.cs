using Ares.Common.Game.Enemies;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Enemies;

/// <summary>Where an ARC is in its life.</summary>
public enum ArcLife
{
    /// <summary>Every thruster works.</summary>
    Alive,

    /// <summary>At least one thruster is broken off; it flies on what is left, never calm again.</summary>
    Broken,

    /// <summary>Its frame is broken: it is a wreck that stays until the raid ends.</summary>
    Dead,
}

/// <summary>One damage event: what every health change it causes shares on the wire.</summary>
/// <param name="EventId">The event's id (<see cref="ArcDamageEntry.EventIdFlag"/> with the raid's event counter).</param>
/// <param name="ServerTime">The raid's world time of the event, in seconds.</param>
/// <param name="ImpactLocation">Where it struck, in world centimetres.</param>
/// <param name="Instigator">Network id of the pawn credited with it, 0 for none.</param>
/// <param name="DamageType">The kind of damage.</param>
public readonly record struct ArcDamageEvent(uint EventId, double ServerTime, Vector3D ImpactLocation, uint Instigator, ArcDamageType DamageType);

/// <summary>
/// An ARC's health: each part's health (by part id) and the damage table its clients receive, which holds each damaged
/// part's latest health change in first-damage order, a newer change replacing the part's entry in place. A part broken
/// because its health group broke gets no entry: the client breaks a broken group's parts itself. Each part counts its
/// health changes, over and over from 1 to 255. The ARC is broken once a thruster breaks and dead once its frame breaks;
/// the pawn last credited with damage is kept for the deaths nobody shot (collisions, self-destruct). A dead ARC's wreck is
/// its only debris piece.
/// </summary>
public sealed class ArcHealth
{
    private readonly int _capacity;
    private readonly double[] _health;
    private readonly byte[] _changes;
    private readonly int[] _entryOf;
    private readonly List<ArcDamageEntry> _entries = [];
    private ArcDamageTable? _tableBeforeDeath;

    /// <summary>A fresh ARC: every part at full health, no damage table.</summary>
    /// <param name="model">The ARC's damage model.</param>
    /// <param name="capacity">Most entries its damage table holds (<see cref="ArcDamageTable.CapacityOf"/>).</param>
    public ArcHealth(ArcDamageModel model, int capacity = ArcDamageTable.Capacity)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        _capacity = capacity;
        _health = ArcDamageCalculator.FullHealth(model);
        _changes = new byte[_health.Length];
        _entryOf = [.. Enumerable.Repeat(-1, _health.Length)];
    }

    /// <summary>The ARC's damage model.</summary>
    public ArcDamageModel Model { get; }

    /// <summary>Each part's health, by part id.</summary>
    public IReadOnlyList<double> Health => _health;

    /// <summary>The frame's health: the ARC's life.</summary>
    public double FrameHealth => _health[Model.FramePartId];

    /// <summary>Where the ARC is in its life.</summary>
    public ArcLife Life { get; private set; }

    /// <summary>Network id of the pawn last credited with damage, 0 before any.</summary>
    public uint LastInstigator { get; private set; }

    /// <summary>The damage table its clients receive.</summary>
    public ArcDamageTable Table => _entries.Count == 0 ? ArcDamageTable.Empty : new ArcDamageTable([.. _entries], []);

    /// <summary>
    /// The damage table as it was just before the event that killed the ARC (what a client that meets the wreck first sees
    /// before its death), else the current one.
    /// </summary>
    public ArcDamageTable TableBeforeDeath => _tableBeforeDeath ?? Table;

    /// <summary>
    /// The damage table up to its first broken thruster, with the pieces of the parts broken in it: what a client that first
    /// meets an ARC which lost a thruster sees before the loss. Null while every thruster works.
    /// </summary>
    public (ArcDamageTable Table, ArcDebrisList Debris)? BeforeThrusterLoss
    {
        get
        {
            int lost = _entries.FindIndex(entry => Model.Parts[entry.AffectedPartId].Thruster && IsBroken(entry.AffectedPartId));
            if (lost < 0)
            {
                return null;
            }

            ArcDamageEntry[] before = [.. _entries.Take(lost)];
            ArcDebrisEntry[] pieces = [.. BrokenOff.Where(piece => before.Any(entry => entry.AffectedPartId == piece.PartId))];
            return (before.Length == 0 ? ArcDamageTable.Empty : new ArcDamageTable(before, []), pieces.Length == 0 ? ArcDebrisList.Empty : new ArcDebrisList(pieces));
        }
    }

    /// <summary>The wreck's piece once the ARC is dead (see <see cref="PlaceWreck"/>), else null.</summary>
    public ArcDebrisEntry? Wreck { get; private set; }

    /// <summary>The pieces of the parts broken off the ARC before it died, in the order they broke.</summary>
    public IReadOnlyList<ArcDebrisEntry> BrokenOff { get; set; } = [];

    /// <summary>The pieces of the parts that came off its wreck.</summary>
    public IReadOnlyList<ArcDebrisEntry> FromWreck { get; set; } = [];

    /// <summary>The debris list its clients receive: the parts broken off it, then once dead the wreck and the parts that came off that.</summary>
    public ArcDebrisList Debris => Wreck is { } wreck ? new ArcDebrisList([.. BrokenOff, wreck, .. FromWreck]) : DebrisBeforeDeath;

    /// <summary>The debris list without the wreck: what a client that meets the wreck first sees before the ARC's death.</summary>
    public ArcDebrisList DebrisBeforeDeath => BrokenOff.Count == 0 ? ArcDebrisList.Empty : new ArcDebrisList(BrokenOff);

    /// <summary>Whether a part is broken.</summary>
    /// <param name="partId">The part.</param>
    public bool IsBroken(int partId) => _health[partId] <= 0;

    /// <summary>
    /// Applies what one event did: each changed part's new health, and a table entry for each change but those of parts
    /// broken with their health group. The ARC becomes broken when a thruster broke and dead when the frame broke.
    /// </summary>
    /// <param name="outcome">What the event did.</param>
    /// <param name="damageEvent">The event.</param>
    /// <returns>The entries written, in the order of the changes.</returns>
    public IReadOnlyList<ArcDamageEntry> Apply(ArcDamageOutcome outcome, ArcDamageEvent damageEvent)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        if (outcome.Changes.Count == 0)
        {
            return [];
        }

        if (outcome.FrameDestroyed && Life != ArcLife.Dead)
        {
            _tableBeforeDeath = Table;
        }

        outcome.ApplyTo(_health);
        // Parts that go along with another are the ARC's own doing, not a pawn's.
        if (damageEvent.Instigator != 0 && outcome.Changes.Any(change => change.Reason != ArcDamageReason.ChainDestroyed))
        {
            LastInstigator = damageEvent.Instigator;
        }

        List<ArcDamageEntry> written = [];
        foreach (ArcPartChange change in outcome.Changes)
        {
            if (change.Reason == ArcDamageReason.GroupDestroyed)
            {
                continue;
            }

            _changes[change.PartId] = NextCount(_changes[change.PartId]);
            double max = Model.Parts[change.PartId].MaxHealth;
            ArcDamageEntry entry = new(damageEvent.ImpactLocation, max > 0 ? change.Health / max : 0, ChangeShare(change, max), change.Change,
                damageEvent.ServerTime, damageEvent.EventId, !change.Propagated, checked((byte)change.PartId), change.Severity, change.Reason,
                damageEvent.DamageType, _changes[change.PartId], damageEvent.Instigator);
            int at = _entryOf[change.PartId];
            if (at >= 0)
            {
                _entries[at] = entry;
            }
            else if (_entries.Count < _capacity)
            {
                _entryOf[change.PartId] = _entries.Count;
                _entries.Add(entry);
            }

            written.Add(entry);
        }

        if (FrameHealth <= 0)
        {
            Life = ArcLife.Dead;
        }
        else if (Model.Parts.Any(part => part.Thruster && _health[part.PartId] <= 0))
        {
            Life = ArcLife.Broken;
        }

        return written;
    }

    // A client only notices a change whose number differs from the last it saw of the part, so the count never stands still: it
    // starts over after 255. It skips 0, which stands for a part that never changed.
    private static byte NextCount(byte count) => count == byte.MaxValue ? (byte)1 : (byte)(count + 1);

    // A part destroyed along with another took no damage, yet counts as having lost all it had.
    private static double ChangeShare(ArcPartChange change, double max) =>
        change.Reason == ArcDamageReason.ChainDestroyed ? 1 : max > 0 ? change.Change / max : 0;

    /// <summary>Places a dead ARC's wreck: the frame's piece in its debris list.</summary>
    /// <param name="rotation">The wreck's world rotation.</param>
    /// <param name="location">The wreck's world location.</param>
    /// <param name="part">The part its piece names, or null for the frame.</param>
    /// <exception cref="InvalidOperationException">The ARC is not dead.</exception>
    public void PlaceWreck(PendulumQuaternion rotation, Vector3D location, int? part = null)
    {
        if (Life != ArcLife.Dead)
        {
            throw new InvalidOperationException("Only a dead ARC has a wreck");
        }

        Wreck = new ArcDebrisEntry(rotation, location, ArcDebrisEntry.OfPart(part ?? Model.FramePartId), ArcDebrisEntry.WreckState);
    }
}
