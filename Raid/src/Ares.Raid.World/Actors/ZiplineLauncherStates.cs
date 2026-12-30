using System.Collections.Immutable;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A player activating a zipline launcher.</summary>
/// <param name="Player">User id of the player.</param>
/// <param name="PressedAt">Server world time of their press.</param>
public readonly record struct ZiplineLauncherHold(long Player, double PressedAt);

/// <summary>A zipline launcher in one raid as clients see it.</summary>
/// <param name="Deployed">Whether it has shot its line out, which is there from then on.</param>
/// <param name="Activated">Whether a player activated it.</param>
/// <param name="Hold">The player activating it now, or null.</param>
public readonly record struct ZiplineLauncherState(bool Deployed, bool Activated = false, ZiplineLauncherHold? Hold = null)
{
    /// <summary>State of its interaction: it works once, and never on a launcher that has its line from the start.</summary>
    public CurrentInteractionState Interaction =>
        Activated ? CurrentInteractionState.SuccessDisabled
        : Deployed ? CurrentInteractionState.Disabled
        : Hold is not null ? CurrentInteractionState.Ongoing
        : CurrentInteractionState.Idle;
}

/// <summary>
/// The zipline launchers of one raid, shared by its connections. Some have their line from the start; the others shoot it out a
/// moment after a player activated them. The line stays for the rest of the raid.
/// </summary>
public sealed class ZiplineLauncherStates
{
    private readonly ImmutableArray<ActivatableZiplinePlacement> _launchers;
    private readonly bool[] _present;
    private readonly ZiplineLauncherState[] _states;

    // Server world time at which an activated launcher shoots its line out.
    private readonly double[] _firesAt;

    private ZiplineLauncherStates(ImmutableArray<ActivatableZiplinePlacement> launchers, bool[] present)
    {
        _launchers = launchers;
        _present = present;
        _states = [.. launchers.Select(launcher => new ZiplineLauncherState(launcher.StartDeployed))];
        _firesAt = new double[launchers.Length];
    }

    /// <summary>The launchers of a raid.</summary>
    /// <param name="launchers">The map's launchers.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <returns>The launchers, or null when the raid has none.</returns>
    public static ZiplineLauncherStates? Of(ImmutableArray<ActivatableZiplinePlacement> launchers, IReadOnlyCollection<string> activeDataLayers)
    {
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        bool[] present = [.. launchers.Select(launcher => launcher.DataLayer is not { } layer || activeDataLayers.Contains(layer))];
        return present.Contains(true) ? new ZiplineLauncherStates(launchers, present) : null;
    }

    /// <summary>Number of launchers the map has.</summary>
    public int Count => _states.Length;

    /// <summary>Number of lines there are in this raid now.</summary>
    public int Lines => _states.Where((state, launcher) => state.Deployed && Present(launcher)).Count();

    /// <summary>A launcher's state.</summary>
    /// <param name="launcher">Launcher index.</param>
    /// <returns>The state.</returns>
    public ZiplineLauncherState Get(int launcher) => _states[launcher];

    /// <summary>What the map says about a launcher.</summary>
    /// <param name="launcher">Launcher index.</param>
    /// <returns>The launcher.</returns>
    public ActivatableZiplinePlacement Design(int launcher) => _launchers[launcher];

    /// <summary>Whether a launcher is in this raid: the map always has it, or its data layer is active.</summary>
    /// <param name="launcher">Launcher index.</param>
    /// <returns>True when it is.</returns>
    public bool Present(int launcher) => _present[launcher];

    /// <summary>A player starts to activate a launcher; ignored while it can't be.</summary>
    /// <param name="launcher">Launcher index.</param>
    /// <param name="player">User id of the player.</param>
    /// <param name="at">Server world time of the press.</param>
    /// <returns>Whether the player activates it now.</returns>
    public bool Hold(int launcher, long player, double at)
    {
        if (!double.IsFinite(at) || !Present(launcher) || _states[launcher].Interaction != CurrentInteractionState.Idle)
        {
            return false;
        }

        _states[launcher] = _states[launcher] with { Hold = new ZiplineLauncherHold(player, at) };
        return true;
    }

    /// <summary>A player lets go of the launcher they were activating: it is usable again.</summary>
    /// <param name="player">User id of the player.</param>
    /// <returns>Whether the player was activating one.</returns>
    public bool Release(long player)
    {
        int launcher = Array.FindIndex(_states, state => state.Hold?.Player == player);
        if (launcher < 0)
        {
            return false;
        }

        _states[launcher] = _states[launcher] with { Hold = null };
        return true;
    }

    /// <summary>Activates the launchers that were held long enough, and shoots out the lines of those activated a moment ago.</summary>
    /// <param name="world">Server world time, in seconds.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        for (int launcher = 0; launcher < _states.Length; launcher++)
        {
            ZiplineLauncherState state = _states[launcher];
            if (state.Hold is { } hold && world >= _launchers[launcher].Activation.EndsAt(hold.PressedAt))
            {
                _states[launcher] = state with { Activated = true, Hold = null };
                _firesAt[launcher] = world + ZiplineClasses.LaunchSeconds;
            }
            else if (state is { Activated: true, Deployed: false } && world >= _firesAt[launcher])
            {
                _states[launcher] = state with { Deployed = true };
            }
        }
    }
}
