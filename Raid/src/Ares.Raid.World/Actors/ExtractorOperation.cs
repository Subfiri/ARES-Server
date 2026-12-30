using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The work of one landed extractor. Once down, it opens the hatches of its rockets in turn, one each time, and launches
/// the rockets one by one. Its work stands still while a raider breaches a hatch. A breached hatch disables its rocket and
/// stays open for anyone to search; with a rocket disabled, the others launch later. Once every rocket is disabled or
/// gone, the extractor shuts down.
/// </summary>
internal sealed class ExtractorOperation
{
    private readonly int _index;
    private readonly Vector3D _location;
    private readonly double _yaw;
    private readonly double _descendsAt;
    private readonly ExtractorDesign _design;
    private readonly double _shutdownSeconds;
    private readonly Func<ExtractorHatch, Vector3D, IReadOnlyList<ContainerItem?>> _fill;
    private readonly Rocket[] _rockets;

    // The rocket whose hatch is open to a breach, the count of the opening it belongs to, and where the next turn starts.
    private int? _exposed;
    private int _opening = -1;
    private int _next;

    private LandedExtractorState _state = LandedExtractorState.Landing;
    private double? _workingSince;
    private double _interruptedAt;
    private double _shutDownAt;

    /// <summary>Starts to bring an extractor down.</summary>
    /// <param name="index">Its index.</param>
    /// <param name="location">Where it lands.</param>
    /// <param name="yaw">Its heading there, in degrees.</param>
    /// <param name="descendsAt">Server world time it starts to come down.</param>
    /// <param name="design">How it works.</param>
    /// <param name="shutdownSeconds">Seconds it takes to shut down.</param>
    /// <param name="fill">Draws what is behind a hatch of an extractor at a place.</param>
    public ExtractorOperation(int index, Vector3D location, double yaw, double descendsAt, ExtractorDesign design, double shutdownSeconds,
        Func<ExtractorHatch, Vector3D, IReadOnlyList<ContainerItem?>> fill)
    {
        (_index, _location, _yaw, _descendsAt, _design, _shutdownSeconds, _fill) = (index, location, yaw, descendsAt, design, shutdownSeconds, fill);
        _rockets = [.. design.Hatches.Select(_ => new Rocket())];
        Shown = Snapshot();
    }

    /// <summary>The extractor as it is now.</summary>
    public LandedExtractor Shown { get; private set; }

    /// <summary>Moves the extractor on.</summary>
    /// <param name="world">Server world time.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        bool changed = false;
        double landsAt = _descendsAt + _design.LandingSeconds;
        if (_state == LandedExtractorState.Landing && world >= landsAt - ExtractorClasses.NearLandingSeconds)
        {
            _state = LandedExtractorState.NearLanding;
            changed = true;
        }

        if (_state == LandedExtractorState.NearLanding && world >= landsAt)
        {
            _workingSince = landsAt;
            _state = LandedExtractorState.Closed;
            changed = true;
        }

        switch (_state)
        {
            case LandedExtractorState.Closed or LandedExtractorState.Exposed:
                changed |= Work(world);
                break;
            case LandedExtractorState.Disabling when world >= _shutDownAt:
                _state = LandedExtractorState.Disabled;
                changed = true;
                break;
        }

        if (changed)
        {
            Shown = Snapshot();
        }
    }

    /// <summary>What is behind a hatch.</summary>
    /// <param name="hatch">Index of the hatch.</param>
    /// <returns>Its slots.</returns>
    public IReadOnlyList<ContainerItem?> Items(int hatch) => _rockets[hatch].Items ??= _fill(_design.Hatches[hatch], _location);

    /// <summary>Whether a raider can breach or search a hatch now.</summary>
    /// <param name="hatch">Index of the hatch.</param>
    /// <returns>False while it is closed, its rocket is gone or someone else is at it.</returns>
    public bool Free(int hatch) => _rockets[hatch] is { Hold: null } rocket && (rocket.OpenedAt is not null || (_state == LandedExtractorState.Exposed && _exposed == hatch && !rocket.Done));

    /// <summary>A raider starts to breach a closed hatch, or to search a breached one.</summary>
    /// <param name="hatch">Index of the hatch.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="holdStartsAt">Server world time their hold starts.</param>
    /// <param name="volume">How loud they search.</param>
    /// <param name="world">Server world time.</param>
    /// <returns>Whether they breach it: false when they search it. Null when they can do neither.</returns>
    public bool? TryHold(int hatch, long player, double holdStartsAt, double volume, double world)
    {
        if (!double.IsFinite(holdStartsAt) || !double.IsFinite(volume) || !double.IsFinite(world) || !Free(hatch))
        {
            return null;
        }

        Rocket rocket = _rockets[hatch];
        rocket.Hold = (player, holdStartsAt, volume);
        bool breaches = rocket.OpenedAt is null;
        if (breaches)
        {
            _state = LandedExtractorState.Breaching;
            _interruptedAt = world;
        }

        Shown = Snapshot();
        return breaches;
    }

    /// <summary>A raider's breach is done: the hatch is open and its rocket disabled. They still hold it, to search it.</summary>
    /// <param name="hatch">Index of the hatch.</param>
    /// <param name="world">Server world time.</param>
    public void Open(int hatch, double world)
    {
        if (!double.IsFinite(world) || _rockets[hatch] is not { OpenedAt: null } rocket)
        {
            return;
        }

        (rocket.OpenedAt, rocket.Kept, rocket.Launch) = (world, 0, 0);
        Resume(world);
        Shown = Snapshot();
    }

    /// <summary>Keeps what a raider left behind a hatch.</summary>
    /// <param name="hatch">Index of the hatch.</param>
    /// <param name="items">Its slots.</param>
    public void Store(int hatch, IReadOnlyList<ContainerItem?> items) => _rockets[hatch].Items = items;

    /// <summary>Sets the sound the container behind a hatch makes while someone holds it.</summary>
    /// <param name="hatch">Index of the hatch.</param>
    /// <param name="sound">The sound.</param>
    public void SetSound(int hatch, ItemContainerSoundState sound)
    {
        Rocket rocket = _rockets[hatch];
        if (rocket.Hold is null || rocket.Sound == sound)
        {
            return;
        }

        rocket.Sound = sound;
        Shown = Snapshot();
    }

    /// <summary>A raider lets go of a hatch. A breach that was not done goes on from there next time.</summary>
    /// <param name="hatch">Index of the hatch.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="world">Server world time.</param>
    public void Release(int hatch, long player, double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        Rocket rocket = _rockets[hatch];
        if (rocket.Hold is not { } hold || hold.Player != player)
        {
            return;
        }

        (rocket.Hold, rocket.Sound) = (null, ItemContainerSoundState.None);
        if (rocket.OpenedAt is null)
        {
            if (_design.Hatches[hatch].KeepsProgress)
            {
                rocket.Kept += Math.Max(0, world - hold.StartsAt);
            }

            Resume(world);
        }

        Shown = Snapshot();
    }

    /// <summary>A raider lets go of every hatch they hold.</summary>
    /// <param name="player">User id of the raider.</param>
    /// <param name="world">Server world time.</param>
    public void ReleaseAll(long player, double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        for (int hatch = 0; hatch < _rockets.Length; hatch++)
        {
            Release(hatch, player, world);
        }
    }

    // Goes on where the work stood still.
    private void Resume(double world)
    {
        _workingSince += world - _interruptedAt;
        _state = LandedExtractorState.Exposed;
    }

    // Launches the rockets that are due and opens or closes the hatches; whether anything changed.
    private bool Work(double world)
    {
        double worked = world - _workingSince!.Value;
        bool changed = Launch(worked);
        if (Array.TrueForAll(_rockets, rocket => rocket.Done))
        {
            (_state, _exposed, _shutDownAt) = (LandedExtractorState.Disabling, null, world + _shutdownSeconds);
            return true;
        }

        double cycle = _design.OpenSeconds + _design.ClosedSeconds;
        int opening = (int)(worked / cycle);
        double within = worked - (opening * cycle);
        bool open = opening < _design.Openings && (_design.StartsOpen ? within < _design.OpenSeconds : within >= _design.ClosedSeconds);
        LandedExtractorState state = open ? LandedExtractorState.Exposed : LandedExtractorState.Closed;
        int? exposed = open ? opening == _opening ? _exposed : Turn() : null;
        if (state == _state && exposed == _exposed)
        {
            return changed;
        }

        (_state, _exposed) = (state, exposed);
        if (open)
        {
            _opening = opening;
        }

        return true;
    }

    // Each rocket launches at its own part of the working time, later for every rocket raiders disabled.
    private bool Launch(double worked)
    {
        bool changed = false;
        int disabled = _rockets.Count(rocket => rocket.Disabled);
        for (int index = 0; index < _rockets.Length; index++)
        {
            Rocket rocket = _rockets[index];
            if (rocket.Done)
            {
                continue;
            }

            double due = _design.WorkingSeconds * _design.LaunchFractions[Math.Min(index + disabled, _design.LaunchFractions.Length - 1)];
            double launch = worked >= due ? _workingSince!.Value + due : worked >= due - ExtractorClasses.PrepareSeconds ? LandedExtractor.Preparing : 0;
            changed |= !launch.Equals(rocket.Launch);
            rocket.Launch = launch;
        }

        return changed;
    }

    // The next rocket that is still there, after the one whose turn was last.
    private int? Turn()
    {
        for (int step = 0; step < _rockets.Length; step++)
        {
            int index = (_next + step) % _rockets.Length;
            if (_rockets[index].Done)
            {
                continue;
            }

            _next = index + 1;
            return index;
        }

        return null;
    }

    private LandedExtractor Snapshot() => new(_index, _location, _yaw, _descendsAt, _state, _workingSince, _design.WorkingSeconds,
        [.. _rockets.Select(rocket => rocket.Launch)],
        [.. _rockets.Select(rocket => rocket.Disabled)],
        [.. _rockets.Select((rocket, index) => rocket.Disabled || (_exposed == index && !rocket.Done))],
        [.. _rockets.Select((rocket, index) => new ExtractorHatchView(InteractionState(rocket, index), rocket.Hold?.StartsAt, rocket.Kept, rocket.OpenedAt, rocket.Sound, rocket.Hold?.Volume ?? 1))]);

    private CurrentInteractionState InteractionState(Rocket rocket, int index) =>
        rocket.Hold is not null ? CurrentInteractionState.Ongoing
        : rocket.OpenedAt is not null ? CurrentInteractionState.SuccessIdle
        : Free(index) ? CurrentInteractionState.Idle
        : CurrentInteractionState.Disabled;

    // A rocket and its hatch. Launch is as in LandedExtractor.Launches.
    private sealed class Rocket
    {
        public double Launch { get; set; }

        public double Kept { get; set; }

        public double? OpenedAt { get; set; }

        public (long Player, double StartsAt, double Volume)? Hold { get; set; }

        public ItemContainerSoundState Sound { get; set; }

        public IReadOnlyList<ContainerItem?>? Items { get; set; }

        public bool Disabled => OpenedAt is not null;

        public bool Done => Disabled || Launch > 0;
    }
}
