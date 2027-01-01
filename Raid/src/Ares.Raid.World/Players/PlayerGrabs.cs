using Ares.Structs.Game.Characters;

namespace Ares.Raid.World.Players;

/// <summary>Whether ARCs hold on to a character.</summary>
public enum GrabbedPhase : byte
{
    /// <summary>None does.</summary>
    None = 0,

    /// <summary>At least one holds on: the character is slowed and cannot fire, reload or use an item.</summary>
    Held = 1,

    /// <summary>The character just got rid of them: none can hold on.</summary>
    Released = 2,
}

/// <summary>Where ARCs hold on to a character.</summary>
[Flags]
public enum GrabSides : byte
{
    /// <summary>Nowhere.</summary>
    None = 0,

    /// <summary>Its face.</summary>
    Front = 1,

    /// <summary>Its left shoulder.</summary>
    Left = 2,

    /// <summary>Its right shoulder.</summary>
    Right = 4,
}

/// <summary>What a character does that shakes ARCs off as it starts.</summary>
[Flags]
public enum GrabEscapes : byte
{
    /// <summary>Nothing of it.</summary>
    None = 0,

    /// <summary>A dodge roll.</summary>
    DodgeRoll = 1,

    /// <summary>A ride on a zipline.</summary>
    Zipline = 2,

    /// <summary>A climb on a ladder.</summary>
    Ladder = 4,

    /// <summary>A Snap Hook that holds on to something.</summary>
    SnapHook = 8,

    /// <summary>Running out of stamina.</summary>
    Exhaustion = 16,
}

/// <summary>A player pulling the ARCs off a character.</summary>
/// <param name="By">The player: the character's own or another.</param>
/// <param name="CompletesAt">World time they are off.</param>
/// <param name="Seconds">Seconds the pull takes, as its start found the ARCs; one that grabs on meanwhile adds none.</param>
public readonly record struct GrabRemoval(long By, double CompletesAt, double Seconds);

/// <summary>
/// The ARCs that hold on to a character (<see cref="GrabbedEffects"/>). An escape the character starts while held
/// (<see cref="GrabEscapes"/>), a player who pulls them off, the end of one hold, going down, dying, becoming invulnerable and
/// leaving the raid free it of all of them; after an escape, a pull or the end of a hold, none can hold on for a while. Times
/// are the raid's world time, in seconds.
/// </summary>
public sealed class PlayerGrabs
{
    private static readonly double s_releaseSeconds = GrabbedEffects.Release.Duration ?? throw new InvalidOperationException("The release has no duration");

    // Where an ARC holds on, with the heading the place faces relative to the character's, in radians.
    private static readonly (GrabSides Side, double Yaw)[] s_places = [(GrabSides.Front, 0), (GrabSides.Left, -2 * Math.PI / 3), (GrabSides.Right, 2 * Math.PI / 3)];

    private readonly Lock _lock = new();
    private readonly PlayerVitals _vitals;
    private readonly double? _autoDetachSeconds;
    private readonly Dictionary<int, GrabSides> _holders = [];
    private double _heldAt = double.NegativeInfinity;
    private double _releasedAt = double.NegativeInfinity;
    private GrabRemoval? _removal;
    private GrabEscapes _escapes;
    private bool _closed;

    /// <summary>Creates the state of a character no ARC holds on to.</summary>
    /// <param name="vitals">The character's vitals: only one that <see cref="PlayerVitals.CanBeAffected"/> is held.</param>
    /// <param name="autoDetachSeconds">When set, automatically detaches all holders after this many seconds (Anti-Tick Field).</param>
    public PlayerGrabs(PlayerVitals vitals, double? autoDetachSeconds = null)
    {
        _vitals = vitals ?? throw new ArgumentNullException(nameof(vitals));
        _autoDetachSeconds = autoDetachSeconds;
        _vitals.StatusChanged += _ => End();
        _vitals.MadeInvulnerable += End;
    }

    /// <summary>Whether an ARC ever held on to the character.</summary>
    public bool EverHeld
    {
        get
        {
            lock (_lock)
            {
                return double.IsFinite(_heldAt);
            }
        }
    }

    /// <summary>Where ARCs hold on to the character.</summary>
    public GrabSides Sides
    {
        get
        {
            lock (_lock)
            {
                return Taken();
            }
        }
    }

    /// <summary>The player who pulls the ARCs off, if one does.</summary>
    public GrabRemoval? Removal
    {
        get
        {
            lock (_lock)
            {
                return _removal;
            }
        }
    }

    /// <summary>Seconds the running pull takes, or one started now would; null while no ARC holds on.</summary>
    public double? RemovalSeconds
    {
        get
        {
            lock (_lock)
            {
                return _removal?.Seconds ?? (_holders.Count > 0 ? GrabRemovalInteraction.HoldSecondsFor(_holders.Count) : null);
            }
        }
    }

    /// <summary>Releases any holders automatically once Anti-Tick Field's delay has elapsed.</summary>
    /// <param name="now">World time in seconds.</param>
    public void Advance(double now)
    {
        if (_autoDetachSeconds is not { } delay || !double.IsFinite(now))
        {
            return;
        }

        lock (_lock)
        {
            if (_holders.Count > 0 && now - _heldAt >= delay)
            {
                Free(now);
            }
        }
    }

    /// <summary>World time the running hold or the last release started.</summary>
    /// <param name="phase">The phase that runs.</param>
    /// <returns>The time; for any other phase, of the last hold or release, if there was one.</returns>
    public double StartOf(GrabbedPhase phase)
    {
        lock (_lock)
        {
            return phase == GrabbedPhase.Held ? _heldAt : _releasedAt;
        }
    }

    /// <summary>Whether ARCs hold on to the character.</summary>
    /// <param name="now">World time.</param>
    public GrabbedPhase PhaseAt(double now)
    {
        lock (_lock)
        {
            return _holders.Count > 0 ? GrabbedPhase.Held : now - _releasedAt < s_releaseSeconds ? GrabbedPhase.Released : GrabbedPhase.None;
        }
    }

    /// <summary>Whether an ARC holds on to the character.</summary>
    /// <param name="arc">The ARC's index in the raid.</param>
    public bool HeldBy(int arc)
    {
        lock (_lock)
        {
            return _holders.ContainsKey(arc);
        }
    }

    /// <summary>Where an ARC holds on to the character, by the character's own numbers for these places.</summary>
    /// <param name="arc">The ARC's index in the raid.</param>
    /// <returns>0 for the face, 1 for the left shoulder, 2 for the right one; null for an ARC that does not hold on, or found every place taken.</returns>
    public int? PlaceOf(int arc)
    {
        lock (_lock)
        {
            int place = Array.FindIndex(s_places, each => each.Side == _holders.GetValueOrDefault(arc));
            return place >= 0 ? place : null;
        }
    }

    /// <summary>An ARC reached the character.</summary>
    /// <param name="arc">The ARC's index in the raid.</param>
    /// <param name="now">World time.</param>
    /// <param name="yaw">The heading it is in, seen from the character and relative to where that faces, in radians: it holds on to the free place nearest to it.</param>
    /// <returns>Whether it holds on; false for a character that is not up, is invulnerable, left the raid or just got rid of one.</returns>
    public bool Grab(int arc, double now, double yaw = 0)
    {
        lock (_lock)
        {
            if (_closed || !double.IsFinite(now) || !_vitals.CanBeAffected || now - _releasedAt < s_releaseSeconds || _holders.ContainsKey(arc))
            {
                return false;
            }

            if (_holders.Count == 0)
            {
                _heldAt = now;
            }

            _holders.Add(arc, NearestPlace(yaw));
            return true;
        }
    }

    /// <summary>An ARC lets go: every other one does too.</summary>
    /// <param name="arc">The ARC's index in the raid.</param>
    /// <param name="now">World time.</param>
    public void Release(int arc, double now)
    {
        lock (_lock)
        {
            if (_holders.ContainsKey(arc))
            {
                Free(now);
            }
        }
    }

    /// <summary>What the character does: an escape it starts frees it.</summary>
    /// <param name="escapes">The escapes that run.</param>
    /// <param name="now">World time.</param>
    public void Moves(GrabEscapes escapes, double now)
    {
        lock (_lock)
        {
            if ((escapes & ~_escapes) != GrabEscapes.None && _holders.Count > 0)
            {
                Free(now);
            }

            _escapes = escapes;
        }
    }

    /// <summary>A player starts to pull the ARCs off.</summary>
    /// <param name="by">The player.</param>
    /// <param name="now">World time.</param>
    /// <returns>False when none holds on, or a player is at it already.</returns>
    public bool StartRemoval(long by, double now)
    {
        lock (_lock)
        {
            if (!double.IsFinite(now) || _holders.Count == 0 || _removal is not null)
            {
                return false;
            }

            double seconds = GrabRemovalInteraction.HoldSecondsFor(_holders.Count);
            _removal = new GrabRemoval(by, now + seconds, seconds);
            return true;
        }
    }

    /// <summary>A player stops pulling the ARCs off before they are.</summary>
    /// <param name="by">The player.</param>
    public void StopRemoval(long by)
    {
        lock (_lock)
        {
            if (_removal?.By == by)
            {
                _removal = null;
            }
        }
    }

    /// <summary>A player who pulled for long enough has them off: all of them let go.</summary>
    /// <param name="by">The player.</param>
    /// <param name="now">World time.</param>
    /// <returns>False when the player does not pull, or not for long enough yet.</returns>
    public bool CompleteRemoval(long by, double now)
    {
        lock (_lock)
        {
            if (!double.IsFinite(now) || _removal is not { } removal || removal.By != by || now < removal.CompletesAt)
            {
                return false;
            }

            Free(now);
            return true;
        }
    }

    /// <summary>The character left the raid: nothing holds on to it, or can.</summary>
    internal void Close()
    {
        lock (_lock)
        {
            _closed = true;
        }

        End();
    }

    // The free place that faces a heading the most; none once all are taken.
    private GrabSides NearestPlace(double yaw)
    {
        GrabSides taken = Taken();
        (GrabSides nearest, double most) = (GrabSides.None, double.NegativeInfinity);
        foreach ((GrabSides side, double faces) in s_places)
        {
            double facing = Math.Cos(yaw - faces);
            if ((taken & side) == GrabSides.None && facing > most)
            {
                (nearest, most) = (side, facing);
            }
        }

        return nearest;
    }

    private GrabSides Taken() => _holders.Values.Aggregate(GrabSides.None, (taken, side) => taken | side);

    private void Free(double now)
    {
        _holders.Clear();
        _removal = null;
        _releasedAt = double.IsFinite(now) ? now : double.NegativeInfinity;
    }

    private void End()
    {
        lock (_lock)
        {
            _holders.Clear();
            _removal = null;
            _releasedAt = double.NegativeInfinity;
        }
    }
}
