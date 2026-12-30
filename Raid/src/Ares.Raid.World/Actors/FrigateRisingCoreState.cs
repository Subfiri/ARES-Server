using System.Globalization;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The core of the Frigate that raiders raise, in one raid. Each of its controls has one raider at most, who stays at it until
/// they move. All of them held for long enough and a little longer, the core rises for good and lets the raiders go.
/// How the server counts while only some are held is not known. Here that brings it as far as those are of all: two of three
/// get to two thirds, and with fewer it falls back.
/// </summary>
/// <param name="design">The core.</param>
public sealed class FrigateRisingCoreState(FrigateRisingCore design)
{
    // Who is at each control, and the server world time from which they have it in hand.
    private readonly (long Player, double From)?[] _holders = new (long Player, double From)?[design.Controls.Count];
    private double? _advanced;
    private double? _fullSince;

    /// <summary>The core.</summary>
    public FrigateRisingCore Design { get; } = design;

    /// <summary>
    /// Whether an operator holds the controls no raider is at, as long as a raider is at one: lets one person raise the core.
    /// Only an operator's command turns it on.
    /// </summary>
    public bool OperatorHelps { get; set; }

    /// <summary>How far the controls are, from 0 to 1.</summary>
    public double Progress { get; private set; }

    /// <summary>Server world time the core started to rise, or null.</summary>
    public double? RaisedAt { get; private set; }

    /// <summary>Whether it has arrived at the top.</summary>
    public bool Up { get; private set; }

    /// <summary>How far it has risen, from 0 to 1.</summary>
    public double Risen { get; private set; }

    /// <summary>Whether it is out.</summary>
    public bool Out { get; private set; }

    /// <summary>A bit for each control that is held, by its index, as of the last <see cref="Advance"/>.</summary>
    public int Held { get; private set; }

    /// <summary>What clients get of it (<see cref="FrigateDevices.States"/>).</summary>
    public byte State => FrigateDeviceState.RisingCore(RaisedAt is not null, Out, Held, Progress);

    /// <summary>Whether a raider can take a control.</summary>
    /// <param name="control">Its index.</param>
    /// <returns>True until the core rises, while nobody is at the control.</returns>
    public bool Free(int control) => RaisedAt is null && _holders[control] is null;

    /// <summary>A player takes a control.</summary>
    /// <param name="control">Its index.</param>
    /// <param name="player">User id of the player.</param>
    /// <param name="from">Server world time they have it in hand.</param>
    /// <returns>False when they can't.</returns>
    public bool TryHold(int control, long player, double from)
    {
        if (!double.IsFinite(from) || !Free(control))
        {
            return false;
        }

        _holders[control] = (player, from);
        return true;
    }

    /// <summary>Whether a player is at a control.</summary>
    /// <param name="control">Its index.</param>
    /// <param name="player">User id of the player.</param>
    /// <returns>True until they let go or the core rises.</returns>
    public bool Holds(int control, long player) => _holders[control]?.Player == player;

    /// <summary>A player lets go of what they hold.</summary>
    /// <param name="player">User id of the player.</param>
    public void Release(long player)
    {
        for (int control = 0; control < _holders.Length; control++)
        {
            if (Holds(control, player))
            {
                _holders[control] = null;
            }
        }
    }

    /// <summary>Moves the controls and the core on.</summary>
    /// <param name="world">Server world time.</param>
    /// <returns>Whether the core starts to rise now.</returns>
    public bool Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return false;
        }

        double passed = Math.Max(0, world - (_advanced ?? world));
        _advanced = world;
        if (RaisedAt is { } raised)
        {
            Risen = Design.RiseSeconds > 0 ? Math.Clamp((world - raised) / Design.RiseSeconds, 0, 1) : 1;
            Up = Risen >= 1;
            return false;
        }

        Held = HeldAt(world);
        double wanted = int.PopCount(Held) / (double)_holders.Length;
        Progress = Progress <= wanted
            ? Math.Min(wanted, Progress + Share(passed, Design.CompletionSeconds))
            : Math.Max(wanted, Progress - Share(passed, Design.CancellationSeconds));
        _fullSince = Progress >= 1 ? _fullSince ?? world : null;
        if (_fullSince is not { } full || world < full + Design.BufferSeconds)
        {
            return false;
        }

        RaisedAt = world;
        Held = 0;
        Array.Clear(_holders);
        return true;
    }

    /// <summary>The last of its shields is destroyed.</summary>
    public void PutOut() => Out = true;

    /// <summary>What happened to it so far, for the log.</summary>
    /// <returns>The text.</returns>
    public string Describe() => string.Create(CultureInfo.InvariantCulture, $"held={Held} progress={Progress:0.00} risen={Risen:0.00} out={Out}{(OperatorHelps ? " operator" : "")}");

    private int HeldAt(double world)
    {
        int held = 0;
        for (int control = 0; control < _holders.Length; control++)
        {
            held |= _holders[control] is { } holder && world >= holder.From ? 1 << control : 0;
        }

        return held != 0 && OperatorHelps ? (1 << _holders.Length) - 1 : held;
    }

    private static double Share(double passed, double seconds) => seconds > 0 ? passed / seconds : 1;
}
