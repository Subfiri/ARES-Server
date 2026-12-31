using System.Globalization;
using Ares.Common.Maps;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A player who breaches a shield.</summary>
/// <param name="Player">User id of the player.</param>
/// <param name="EndsAt">Server world time they are through.</param>
public readonly record struct FrigateBreachHold(long Player, double EndsAt);

/// <summary>A shield of a power core in one raid.</summary>
/// <param name="Health">Damage it still takes until it is destroyed.</param>
/// <param name="Breached">Whether a raider pried its shell aside.</param>
/// <param name="Hold">The player who does so now, or null.</param>
public readonly record struct FrigateShieldState(double Health, bool Breached = false, FrigateBreachHold? Hold = null)
{
    /// <summary>Whether it is destroyed.</summary>
    public bool Destroyed => Health <= 0;
}

/// <summary>What clients get of a power core or of the relay over its own channel.</summary>
/// <param name="Out">Whether the core is out; false for the relay.</param>
/// <param name="Activations">How many cores gave the relay their power; 0 for a core.</param>
public readonly record struct FrigatePowerView(bool Out, int Activations);

/// <summary>
/// What aboard the Frigate has a state in one raid, shared by its connections, and the power that goes through it. Raiders pry
/// the shells of some shields aside and destroy the cylinders behind them. A core goes out with the last of its shields: the
/// hatches it is wired to open, and each core wired to the relay opens one more pair of its hatches, until it has all it needs
/// and gives power itself. An exhaust that loses its power stops for good. One more core hangs under the floor with its shields
/// until raiders raise it (<see cref="FrigateRisingCoreState"/>); its shields take damage down there too, which is a guess.
/// Nothing reacts before the ship has come down.
/// </summary>
public sealed class FrigateDeviceStates : IArrivalParts
{
    // Seconds from one noise of a core whose shields take damage to its next. A guess: the game makes one with the damage.
    private const double NoiseInterval = 1;

    private readonly FrigateShieldState[] _shields;
    private readonly bool[] _coresOut;
    private readonly IReadOnlyList<string> _winds;
    private readonly HashSet<string> _powered = new(StringComparer.Ordinal);
    private readonly HashSet<string> _cut = new(StringComparer.Ordinal);

    // Server world time a hatch opens at, once it has power.
    private readonly double?[] _hatchOpensAt;
    private readonly bool[] _hatchOpen;

    // Whether damage a core has yet to be heard for landed on one of its shields, and when it can be heard again.
    private readonly (bool Hurt, double QuietUntil)[] _noise;

    // Index of each part's owner by the name its bodies have: the shields, then the hatches, then the relay's pairs of hatches,
    // then the shields of the core that rises where they are once it is up, then that core.
    private readonly Dictionary<string, int> _parts = new(StringComparer.Ordinal);

    // The shields of the core that rises, by index, where their raised parts start, and how far they go up in the world.
    private readonly int[] _rising;
    private readonly int _raisedParts;
    private readonly Double3 _rise;
    private readonly Vector3D[] _cylinders;
    private readonly List<(int Index, DoorPartKind Kind)> _gone = [];
    private byte[] _states;
    private ushort[] _doorStates;
    private bool _landed;

    /// <summary>Creates the states of a ship on which nothing has happened yet.</summary>
    /// <param name="design">What is aboard.</param>
    /// <param name="winds">The actors its wind comes from, by index of the wind (<see cref="FrigateArrival.Winds"/>).</param>
    /// <param name="inWorld">Where a place aboard is in the world (<see cref="RoundFrigate.InWorld(Vector3D)"/>).</param>
    public FrigateDeviceStates(FrigateDevices design, IReadOnlyList<string> winds, Func<Vector3D, Vector3D> inWorld)
    {
        Design = design ?? throw new ArgumentNullException(nameof(design));
        _winds = winds ?? throw new ArgumentNullException(nameof(winds));
        ArgumentNullException.ThrowIfNull(inWorld);
        _shields = [.. design.Shields.Select(shield => new FrigateShieldState(shield.Health))];
        _coresOut = new bool[design.Cores.Count];
        _noise = new (bool, double)[design.Cores.Count];
        _hatchOpensAt = new double?[design.Hatches.Count];
        _hatchOpen = new bool[design.Hatches.Count];
        _states = new byte[design.States.Count];
        _doorStates = [.. design.Doors.Select(door => door.State)];
        _cylinders = [.. design.Shields.Select(shield => inWorld(shield.Cylinder))];
        Breaches = [.. design.Shields.Select(shield => shield.Breach is { } breach ? inWorld(breach.Location) : (Vector3D?)null)];
        Cores = [.. design.Cores.Select(core => inWorld(core.Location))];
        IEnumerable<string> pairs = design.Relay is { } relay
            ? Enumerable.Range(0, FrigateDeviceMembers.RelayPairs).Select(pair => FrigateDeviceMembers.RelayPart(relay.Actor, pair))
            : [];
        foreach ((int index, string part) in design.Shields.Select(shield => shield.Actor).Concat(design.Hatches.Select(hatch => hatch.Actor)).Concat(pairs).Index())
        {
            _parts.Add(part, index);
        }

        _raisedParts = _parts.Count;
        _rising = [];
        Controls = [];
        if (design.RisingCore is not { } rising)
        {
            return;
        }

        RisingCore = new FrigateRisingCoreState(rising);
        Controls = [.. rising.Controls.Select(control => inWorld(control.Location))];
        _rising = [.. rising.Shields.Select(shield => _parts[shield])];
        _rise = Double3.From(inWorld(rising.Rise)) - Double3.From(inWorld(default));
        foreach (string part in rising.Shields.Select(FrigateDeviceMembers.RaisedShield).Append(rising.Actor))
        {
            _parts.Add(part, _parts.Count);
        }
    }

    /// <summary>What is aboard.</summary>
    public FrigateDevices Design { get; }

    /// <summary>Where the cylinder of each shield is now, in world centimetres.</summary>
    public IReadOnlyList<Vector3D> Cylinders => _cylinders;

    /// <summary>The core that raiders raise; null for a ship without one.</summary>
    public FrigateRisingCoreState? RisingCore { get; }

    /// <summary>Where the controls of that core are, in world centimetres; none for a ship without it.</summary>
    public IReadOnlyList<Vector3D> Controls { get; }

    /// <summary>Where raiders pry the shell of each shield aside, in world centimetres; null for a shield they cannot breach.</summary>
    public IReadOnlyList<Vector3D?> Breaches { get; }

    /// <summary>Where each power core is, in world centimetres.</summary>
    public IReadOnlyList<Vector3D> Cores { get; }

    /// <summary>
    /// The states of what is aboard, by index in <see cref="FrigateDevices.States"/>: one that does not change any more, but is
    /// replaced with each change (<see cref="Version"/>).
    /// </summary>
    public IReadOnlyList<byte> States => _states;

    /// <summary>Goes up with each change of <see cref="States"/>.</summary>
    public int Version { get; private set; }

    /// <summary>The states of the doors aboard (<see cref="DoorState.Pack"/>), by index in <see cref="FrigateDevices.Doors"/>; replaced with each change as well.</summary>
    public IReadOnlyList<ushort> DoorStates => _doorStates;

    /// <summary>Goes up with each change of <see cref="DoorStates"/>.</summary>
    public int DoorVersion { get; private set; }

    /// <summary>The winds that stopped for good, a bit for each by its index.</summary>
    public uint StoppedWinds { get; private set; }

    /// <summary>How many cores gave the relay their power.</summary>
    public int Activations { get; private set; }

    /// <summary>A shield's state.</summary>
    /// <param name="shield">Shield index.</param>
    /// <returns>The state.</returns>
    public FrigateShieldState Shield(int shield) => _shields[shield];

    /// <summary>Whether a core is out.</summary>
    /// <param name="core">Core index.</param>
    /// <returns>True once its last shield is destroyed.</returns>
    public bool Out(int core) => _coresOut[core];

    /// <summary>Whether something aboard has power from a core or from the relay.</summary>
    /// <param name="actor">Its actor's name.</param>
    /// <returns>True once it does; it keeps that.</returns>
    public bool HasPower(string actor) => _powered.Contains(actor);

    /// <summary>The part of the ship a shield's bodies are of now: those of a core that has started to rise are where that ends.</summary>
    /// <param name="shield">Shield index.</param>
    /// <returns>The index of the part.</returns>
    public int PartOf(int shield) => RisingCore?.RaisedAt is not null && Array.IndexOf(_rising, shield) is >= 0 and var raised ? _raisedParts + raised : shield;

    /// <summary>How far a shield still goes up from where it is now, to where the bodies of its part are.</summary>
    /// <param name="shield">Shield index.</param>
    /// <returns>The way in world centimetres; none for a shield that does not move.</returns>
    public Vector3D StillToRise(int shield) =>
        RisingCore is { RaisedAt: not null, Up: false } && _rising.Contains(shield) ? (_rise * (1 - RisingCore.Risen)).ToVector3D() : default;

    /// <summary>Shows clients the state of a door aboard.</summary>
    /// <param name="actor">Its actor's name; one that is no door aboard is ignored.</param>
    /// <param name="state">Its state now.</param>
    public void ShowDoor(string actor, DoorState state)
    {
        ushort packed = state.Pack();
        for (int door = 0; door < _doorStates.Length; door++)
        {
            if (Design.Doors[door].Actor != actor || _doorStates[door] == packed)
            {
                continue;
            }

            _doorStates = [.. _doorStates];
            _doorStates[door] = packed;
            DoorVersion++;
        }
    }

    /// <summary>Shows clients the state of a panel aboard.</summary>
    /// <param name="actor">Its actor's name; one without a state aboard is ignored.</param>
    /// <param name="state">Where it is or goes.</param>
    public void ShowPanel(string actor, MovablePlatformState state) => Show(actor, FrigateDeviceState.Panel(state));

    /// <summary>Whether a raider can breach a shield now.</summary>
    /// <param name="shield">Shield index.</param>
    /// <returns>True when its shell can be pried aside and nobody has done so or does it now.</returns>
    public bool Breachable(int shield) => _landed && Design.Shields[shield].Breach is not null && _shields[shield] is { Destroyed: false, Breached: false, Hold: null };

    /// <summary>A player starts to breach a shield. One at a time.</summary>
    /// <param name="shield">Shield index.</param>
    /// <param name="player">User id of the player.</param>
    /// <param name="endsAt">Server world time they are through.</param>
    /// <returns>False when they can't.</returns>
    public bool TryBreach(int shield, long player, double endsAt)
    {
        if (!double.IsFinite(endsAt) || !Breachable(shield))
        {
            return false;
        }

        _shields[shield] = _shields[shield] with { Hold = new FrigateBreachHold(player, endsAt) };
        return true;
    }

    /// <summary>Whether a player is breaching a shield.</summary>
    /// <param name="shield">Shield index.</param>
    /// <param name="player">User id of the player.</param>
    /// <returns>True until they are through, let go, or the shield is destroyed.</returns>
    public bool Holds(int shield, long player) => _shields[shield].Hold?.Player == player;

    /// <summary>Whether a raider can take a control of the core that rises now.</summary>
    /// <param name="control">Control index.</param>
    /// <returns>True until the core rises, while nobody is at the control.</returns>
    public bool ControlFree(int control) => _landed && RisingCore?.Free(control) == true;

    /// <summary>A player takes a control of the core that rises. One at a time each.</summary>
    /// <param name="control">Control index.</param>
    /// <param name="player">User id of the player.</param>
    /// <param name="from">Server world time they have it in hand.</param>
    /// <returns>False when they can't.</returns>
    public bool TryRaise(int control, long player, double from) => double.IsFinite(from) && _landed && RisingCore?.TryHold(control, player, from) == true;

    /// <summary>A player stops breaching, and lets go of a control. The next one breaches anew.</summary>
    /// <param name="player">User id of the player.</param>
    public void Release(long player)
    {
        RisingCore?.Release(player);
        for (int shield = 0; shield < _shields.Length; shield++)
        {
            if (Holds(shield, player))
            {
                _shields[shield] = _shields[shield] with { Hold = null };
            }
        }
    }

    /// <summary>Something damages a shield.</summary>
    /// <param name="shield">Shield index.</param>
    /// <param name="amount">The damage.</param>
    /// <param name="world">Server world time.</param>
    /// <returns>Whether it took any.</returns>
    public bool Hurt(int shield, double amount, double world)
    {
        FrigateShieldState before = _shields[shield];
        if (!double.IsFinite(amount) || !double.IsFinite(world) || !_landed || before.Destroyed || !(amount > 0))
        {
            return false;
        }

        FrigateShieldState after = before with { Health = Math.Max(0, before.Health - amount) };
        _shields[shield] = after.Destroyed ? after with { Hold = null } : after;
        ShowShield(shield);
        int core = CoreOf(shield);
        if (core >= 0)
        {
            _noise[core].Hurt = true;
        }

        if (!after.Destroyed)
        {
            return true;
        }

        int part = PartOf(shield);
        _gone.Add((part, DoorPartKind.Breakable));
        _gone.Add((part, before.Breached ? DoorPartKind.OpenLeaf : DoorPartKind.ClosedLeaf));
        if (RisingCore is { Out: false } && _rising.Contains(shield) && _rising.All(index => _shields[index].Destroyed))
        {
            RisingCore.PutOut();
            Show(RisingCore.Design.Actor, RisingCore.State);
            Power(RisingCore.Design.GivesPower, world);
        }

        // What hangs on the shield alone loses its power when the shield is destroyed, not when it is breached. A guess.
        Cut(Design.Shields[shield].CutsPower);
        if (core < 0 || !Design.Cores[core].Shields.All(name => _parts.TryGetValue(name, out int index) && _shields[index].Destroyed))
        {
            return true;
        }

        _coresOut[core] = true;
        Power(Design.Cores[core].GivesPower, world);
        Cut(Design.Cores[core].CutsPower);
        return true;
    }

    /// <summary>Moves the breaches, the hatches and the core that rises on. Call it every tick once the ship has come down.</summary>
    /// <param name="world">Server world time.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        _landed = true;
        AdvanceRisingCore(world);
        for (int shield = 0; shield < _shields.Length; shield++)
        {
            if (_shields[shield].Hold is not { } hold || world < hold.EndsAt)
            {
                continue;
            }

            _shields[shield] = _shields[shield] with { Breached = true, Hold = null };
            _gone.Add((shield, DoorPartKind.ClosedLeaf));
            ShowShield(shield);
        }

        for (int hatch = 0; hatch < _hatchOpen.Length; hatch++)
        {
            if (_hatchOpen[hatch] || _hatchOpensAt[hatch] is not { } opensAt || world < opensAt)
            {
                continue;
            }

            _hatchOpen[hatch] = true;
            _gone.Add((_shields.Length + hatch, DoorPartKind.ClosedLeaf));
        }
    }

    /// <summary>Whether damage to its shields makes a core heard now.</summary>
    /// <param name="core">Core index.</param>
    /// <param name="world">Server world time.</param>
    /// <returns>True when it does, which this call uses up.</returns>
    public bool TakeNoise(int core, double world)
    {
        if (!double.IsFinite(world) || !_noise[core].Hurt || world < _noise[core].QuietUntil)
        {
            return false;
        }

        _noise[core] = (false, world + NoiseInterval);
        return true;
    }

    /// <summary>What happened aboard so far, for the log: each shield that is not as it was, with its index in the states clients get.</summary>
    /// <returns>The text.</returns>
    public string Describe() => string.Create(CultureInfo.InvariantCulture, $"relay={Activations} out={_coresOut.Count(static core => core)} shields=")
        + string.Join(',', _shields.Index().Where(shield => shield.Item.Breached || shield.Item.Health < Design.Shields[shield.Index].Health).Select(shield =>
        {
            string actor = Design.Shields[shield.Index].Actor;
            int state = Design.States.Index().Where(entry => entry.Item == actor).Select(entry => entry.Index).FirstOrDefault(-1);
            return string.Create(CultureInfo.InvariantCulture, $"{actor}#{state}:{shield.Item.Health:0}{(shield.Item.Breached ? "b" : "")}");
        })) + (RisingCore is null ? "" : $" rising=({RisingCore.Describe()})");

    /// <inheritdoc />
    int? IArrivalParts.Find(string actor) => _parts.TryGetValue(actor, out int index) ? index : null;

    /// <inheritdoc />
    bool IArrivalParts.Stands(int index, DoorPartKind kind)
    {
        // Nothing of the core that rises is in the way while it is on its way, as with a lift.
        if (index >= _raisedParts + _rising.Length)
        {
            return kind == DoorPartKind.LoweredLift ? RisingCore!.RaisedAt is null : RisingCore!.Up;
        }

        if (index >= _raisedParts)
        {
            return RisingCore!.Up && ShieldStands(_rising[index - _raisedParts], kind);
        }

        if (index < _shields.Length)
        {
            return PartOf(index) == index && ShieldStands(index, kind);
        }

        int hatch = index - _shields.Length;
        bool open = hatch < _hatchOpen.Length ? _hatchOpen[hatch] : hatch - _hatchOpen.Length < Activations;
        return kind == (open ? DoorPartKind.OpenLeaf : DoorPartKind.ClosedLeaf);
    }

    /// <inheritdoc />
    IReadOnlyList<(int Index, DoorPartKind Kind)> IArrivalParts.TakeGone()
    {
        if (_gone.Count == 0)
        {
            return [];
        }

        (int Index, DoorPartKind Kind)[] gone = [.. _gone];
        _gone.Clear();
        return gone;
    }

    private bool ShieldStands(int shield, DoorPartKind kind) => !_shields[shield].Destroyed && kind switch
    {
        DoorPartKind.ClosedLeaf => !_shields[shield].Breached,
        DoorPartKind.OpenLeaf => _shields[shield].Breached,
        _ => true,
    };

    private void AdvanceRisingCore(double world)
    {
        if (RisingCore is not { Up: false })
        {
            return;
        }

        double before = RisingCore.Risen;
        if (RisingCore.Advance(world))
        {
            _gone.Add((_raisedParts + _rising.Length, DoorPartKind.LoweredLift));
            foreach (int shield in _rising.Where(shield => !_shields[shield].Destroyed))
            {
                _gone.Add((shield, DoorPartKind.Breakable));
                _gone.Add((shield, DoorPartKind.ClosedLeaf));
            }
        }

        foreach (int shield in _rising)
        {
            _cylinders[shield] = (Double3.From(_cylinders[shield]) + (_rise * (RisingCore.Risen - before))).ToVector3D();
        }

        Show(RisingCore.Design.Actor, RisingCore.State);
    }

    // The core a shield is of, or -1; that of the core that rises are not of one of the others.
    private int CoreOf(int shield)
    {
        string actor = Design.Shields[shield].Actor;
        for (int core = 0; core < Design.Cores.Count; core++)
        {
            if (Design.Cores[core].Shields.Contains(actor))
            {
                return core;
            }
        }

        return -1;
    }

    private void Power(IReadOnlyList<string> targets, double world)
    {
        foreach (string target in targets)
        {
            if (target == Design.Relay?.Actor)
            {
                Activate(Design.Relay, world);
                continue;
            }

            int hatch = _parts.GetValueOrDefault(target, -1) - _shields.Length;
            if (!_powered.Add(target) || hatch < 0 || hatch >= _hatchOpen.Length)
            {
                continue;
            }

            // Clients are told at once, and wait for the hatch to open by themselves.
            _hatchOpensAt[hatch] = world + Design.Hatches[hatch].DelaySeconds;
            Show(target, FrigateDeviceState.Switched);
        }
    }

    private void Activate(FrigateRelay relay, double world)
    {
        if (Activations >= relay.ActivationsRequired)
        {
            return;
        }

        if (Activations < FrigateDeviceMembers.RelayPairs)
        {
            _gone.Add((_shields.Length + _hatchOpen.Length + Activations, DoorPartKind.ClosedLeaf));
        }

        Activations++;
        if (Activations == relay.ActivationsRequired)
        {
            Power(relay.GivesPower, world);
        }
    }

    private void Cut(IReadOnlyList<string> targets)
    {
        foreach (string target in targets.Where(_cut.Add))
        {
            for (int wind = 0; wind < _winds.Count; wind++)
            {
                if (_winds[wind] != target)
                {
                    continue;
                }

                StoppedWinds |= 1u << wind;
                Show(target, FrigateDeviceState.Switched);
            }
        }
    }

    private void ShowShield(int shield)
    {
        FrigateShieldState state = _shields[shield];
        FrigateShield design = Design.Shields[shield];
        Show(design.Actor, FrigateDeviceState.Shield(state.Breached, state.Destroyed, 1 - (state.Health / design.Health)));
    }

    private void Show(string actor, byte state)
    {
        for (int index = 0; index < _states.Length; index++)
        {
            if (Design.States[index] != actor || _states[index] == state)
            {
                continue;
            }

            _states = [.. _states];
            _states[index] = state;
            Version++;
        }
    }
}
