using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A button of a lift.</summary>
/// <param name="Lift">Index of the lift.</param>
/// <param name="AtBase">Whether it is the one at the foot, and not the one on the platform.</param>
public readonly record struct LiftButtonId(int Lift, bool AtBase);

/// <summary>A button of a lift in one raid.</summary>
/// <param name="Rest">State of its interaction while nobody presses it: idle, or off because the lift says so or since its last press.</param>
/// <param name="Hold">The player pressing it now, or null.</param>
public readonly record struct LiftButtonState(CurrentInteractionState Rest, BunkerHold? Hold = null)
{
    /// <summary>State of its interaction.</summary>
    public CurrentInteractionState Interaction => Hold is null ? Rest : CurrentInteractionState.Ongoing;

    /// <summary>The button switched on or off. One that a press switched off stays as that press left it, and nobody presses one that is off.</summary>
    /// <param name="on">Whether it can be pressed from now on.</param>
    /// <returns>The state then.</returns>
    internal LiftButtonState Switched(bool on) => (on, Rest) switch
    {
        (true, not CurrentInteractionState.Idle) => new LiftButtonState(CurrentInteractionState.Idle),
        (false, CurrentInteractionState.Idle) => new LiftButtonState(CurrentInteractionState.Disabled),
        _ => this,
    };
}

/// <summary>A lift as clients see it: they do not get who presses a button.</summary>
/// <param name="Platform">Where it is, or goes.</param>
/// <param name="OnPlatform">State of the interaction of the button on the platform.</param>
/// <param name="AtBase">State of the interaction of the button at its foot.</param>
public readonly record struct LiftView(PlatformState Platform, CurrentInteractionState OnPlatform, CurrentInteractionState AtBase);

/// <summary>A lift in one raid.</summary>
/// <param name="Platform">Where it is, or goes.</param>
/// <param name="OnPlatform">The button on the platform.</param>
/// <param name="AtBase">The button at its foot.</param>
public readonly record struct LiftState(PlatformState Platform, LiftButtonState OnPlatform, LiftButtonState AtBase)
{
    /// <summary>What clients see of it.</summary>
    public LiftView View => new(Platform, OnPlatform.Interaction, AtBase.Interaction);

    /// <summary>One of its buttons.</summary>
    /// <param name="atBase">Whether that at its foot.</param>
    /// <returns>The button's state.</returns>
    public LiftButtonState Button(bool atBase) => atBase ? AtBase : OnPlatform;

    internal LiftState With(bool atBase, LiftButtonState button) => atBase ? this with { AtBase = button } : this with { OnPlatform = button };
}

/// <summary>
/// The lifts of one raid, shared by its connections. A raider presses one of a lift's two buttons, and the lift goes to its
/// other place, or turns back when it is on its way. That on the platform can be pressed again a second later, that at the
/// foot only while the lift is up or on its way there. While a lift moves, nothing in the raid stands on it but raiders, who
/// are where their own clients take them: it is at neither of its places until it arrives.
/// </summary>
public sealed class LiftStates
{
    private readonly bool[] _present;
    private readonly LiftState[] _states;
    private readonly List<(int Lift, DoorPartKind Place)> _gone = [];

    // Server world time at which the button on a platform comes on again, while that is still to come.
    private readonly double?[] _onAt;

    // Whose latest press of a button went to its end. Another raider's press does not change that: the first one's client may
    // only hear of it later.
    private readonly HashSet<(LiftButtonId Button, long Player)> _pressed = [];

    private LiftStates(ImmutableArray<MovableLift> lifts, bool[] present)
    {
        Lifts = lifts;
        _present = present;
        _states = [.. lifts.Select(lift => new LiftState(new PlatformState(lift.StartState), Start(lift.PlatformButton), Start(lift.BaseButton)))];
        _onAt = new double?[lifts.Length];
        return;

        static LiftButtonState Start(LiftButton button) => new(button.StartsEnabled ? CurrentInteractionState.Idle : CurrentInteractionState.Disabled);
    }

    /// <summary>The lifts of a raid.</summary>
    /// <param name="lifts">The map's lifts.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <returns>The lifts, or null when the raid has none.</returns>
    public static LiftStates? Of(ImmutableArray<MovableLift> lifts, IReadOnlyCollection<string> activeDataLayers)
    {
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        bool[] present = [.. lifts.Select(lift => lift.DataLayer is not { } layer || activeDataLayers.Contains(layer))];
        return present.Contains(true) ? new LiftStates(lifts, present) : null;
    }

    /// <summary>The map's lifts, by index.</summary>
    public ImmutableArray<MovableLift> Lifts { get; }

    /// <summary>Number of times a button moved a lift.</summary>
    public int Moves { get; private set; }

    /// <summary>A lift's state.</summary>
    /// <param name="lift">Lift index.</param>
    /// <returns>The state.</returns>
    public LiftState Get(int lift) => _states[lift];

    /// <summary>The placement of a button.</summary>
    /// <param name="button">The button.</param>
    /// <returns>The button as the map has it.</returns>
    public LiftButton Placed(LiftButtonId button) => button.AtBase ? Lifts[button.Lift].BaseButton : Lifts[button.Lift].PlatformButton;

    /// <summary>A button's state.</summary>
    /// <param name="button">The button.</param>
    /// <returns>The state.</returns>
    public LiftButtonState Button(LiftButtonId button) => _states[button.Lift].Button(button.AtBase);

    /// <summary>Whether a lift is in this raid: the map always has it, or its data layer is active.</summary>
    /// <param name="lift">Lift index.</param>
    /// <returns>True when it is.</returns>
    public bool Present(int lift) => _present[lift];

    /// <summary>Whether a lift is down.</summary>
    /// <param name="lift">Lift index.</param>
    /// <returns>False while it is up or moves.</returns>
    public bool IsLowered(int lift) => _states[lift].Platform.State == MovablePlatformState.Start;

    /// <summary>Whether a lift is up.</summary>
    /// <param name="lift">Lift index.</param>
    /// <returns>False while it is down or moves.</returns>
    public bool IsRaised(int lift) => _states[lift].Platform.State == MovablePlatformState.End;

    /// <summary>The lift an actor of the map is.</summary>
    /// <param name="cell">Level that places the actor.</param>
    /// <param name="actor">The actor's name.</param>
    /// <returns>Index of the lift, or null when it is none.</returns>
    public int? Find(string cell, string actor)
    {
        for (int lift = 0; lift < Lifts.Length; lift++)
        {
            if (Lifts[lift].Actor == actor && Lifts[lift].Cell == cell)
            {
                return lift;
            }
        }

        return null;
    }

    /// <summary>The places lifts left since the last call. What rested on them has to fall.</summary>
    /// <returns>The lifts, each with the place it left; empty when none set out.</returns>
    public IReadOnlyList<(int Lift, DoorPartKind Place)> TakeGone()
    {
        if (_gone.Count == 0)
        {
            return [];
        }

        (int Lift, DoorPartKind Place)[] gone = [.. _gone];
        _gone.Clear();
        return gone;
    }

    /// <summary>A player starts to press a button; ignored while it can't be.</summary>
    /// <param name="button">The button.</param>
    /// <param name="player">User id of the player.</param>
    /// <param name="at">Server world time of the press.</param>
    /// <returns>Whether the player presses it now.</returns>
    public bool Hold(LiftButtonId button, long player, double at)
    {
        LiftButtonState state = Button(button);
        if (!double.IsFinite(at) || !Present(button.Lift) || state.Interaction != CurrentInteractionState.Idle)
        {
            return false;
        }

        _pressed.Remove((button, player));
        Set(button, state with { Hold = new BunkerHold(player, at) });
        return true;
    }

    /// <summary>Whether a player's latest press of a button went to its end.</summary>
    /// <param name="button">The button.</param>
    /// <param name="player">User id of the player.</param>
    /// <returns>True when it did.</returns>
    public bool HasPressed(LiftButtonId button, long player) => _pressed.Contains((button, player));

    /// <summary>A player lets go of a button before the press is over: others can press it.</summary>
    /// <param name="player">User id of the player.</param>
    /// <returns>Whether the player was pressing one.</returns>
    public bool Release(long player)
    {
        for (int lift = 0; lift < _states.Length; lift++)
        {
            foreach (bool atBase in (ReadOnlySpan<bool>)[false, true])
            {
                LiftButtonId button = new(lift, atBase);
                if (Button(button).Hold?.Player != player)
                {
                    continue;
                }

                Set(button, Button(button) with { Hold = null });
                return true;
            }
        }

        return false;
    }

    /// <summary>Lets lifts arrive, moves those with a button that was pressed to the end, and brings the buttons on the platforms on again.</summary>
    /// <param name="world">Server world time, in seconds.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        for (int lift = 0; lift < _states.Length; lift++)
        {
            LiftState state = _states[lift];
            _states[lift] = state with { Platform = state.Platform.At(Lifts[lift].MoveSeconds, world) };
            if (world >= _onAt[lift])
            {
                _onAt[lift] = null;
                Set(new LiftButtonId(lift, false), _states[lift].OnPlatform.Switched(on: true));
            }

            Finish(new LiftButtonId(lift, false), world);
            Finish(new LiftButtonId(lift, true), world);
        }
    }

    private void Set(LiftButtonId button, LiftButtonState state) => _states[button.Lift] = _states[button.Lift].With(button.AtBase, state);

    // Ends a press that has lasted long enough: it switches its button off and moves the lift.
    private void Finish(LiftButtonId button, double world)
    {
        if (Button(button).Hold is not { } hold || world < Placed(button).Interaction.EndsAt(hold.PressedAt))
        {
            return;
        }

        _pressed.Add((button, hold.Player));
        Set(button, new LiftButtonState(CurrentInteractionState.SuccessDisabled));
        if (IsLowered(button.Lift) || IsRaised(button.Lift))
        {
            _gone.Add((button.Lift, IsLowered(button.Lift) ? DoorPartKind.LoweredLift : DoorPartKind.RaisedLift));
        }

        LiftState state = _states[button.Lift];
        PlatformState platform = state.Platform.Turned(Lifts[button.Lift].MoveSeconds, world);
        _states[button.Lift] = state with { Platform = platform, AtBase = state.AtBase.Switched(on: platform.State == MovablePlatformState.MovingToEnd) };
        _onAt[button.Lift] ??= world + MovableLiftClasses.PlatformButtonSeconds;
        Moves++;
    }
}
