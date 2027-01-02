using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using Ares.Common.GameData;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.WalkTraining.Places;

namespace Ares.WalkTraining.Learning;

/// <summary>
/// Many ARCs that learn to walk at the same time. Who teaches them shares a file in memory with it: it writes what each one
/// decided, lets them all go on to their next decision, and reads what they see, feel and did.
/// </summary>
public sealed unsafe class WalkField : IDisposable
{
    // Each ARC's seed is so far from the next one's.
    private const int SeedStep = 7919;

    // How many grounds there are of each kind and level.
    private const int GroundVariants = 6;

    private readonly WalkPupil[] _pupils;
    private readonly MemoryMappedFile _file;
    private readonly MemoryMappedViewAccessor _view;
    private readonly byte* _memory;
    private readonly ParallelOptions _parallel;

    /// <summary>Makes the ARCs.</summary>
    /// <param name="subject">What they are.</param>
    /// <param name="lesson">What is fixed while they learn.</param>
    /// <param name="exercise">What they are told to do.</param>
    /// <param name="count">How many.</param>
    /// <param name="threads">How many threads move them.</param>
    /// <param name="seed">Seed of everything random.</param>
    /// <param name="file">The file to share, which is made anew.</param>
    /// <param name="maps">Finds the ground of the maps for each level, if they may learn there.</param>
    public WalkField(WalkSubject subject, WalkLesson lesson, WalkExercise exercise, int count, int threads, int seed, string file, Func<IReadOnlyList<IReadOnlyList<WalkPlace>>>? maps = null)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(lesson);
        ArcTrainedWalk walk = lesson.Walk(subject, ArcTrainedGait.Walk);
        ArcTrainedGaits gaits = lesson.Unlearned(subject);
        WalkGroundPool pool = new(GroundVariants, seed, maps);
        _pupils = [.. Enumerable.Range(0, count).Select(index => new WalkPupil(subject, gaits, pool, exercise, unchecked(seed + (index * SeedStep))))];
        _parallel = new ParallelOptions { MaxDegreeOfParallelism = threads };
        Layout = new WalkFieldLayout(count, walk.Actions, walk.Features, walk.Sight.Points, ArcTrainedWalk.PointValues, Enum.GetValues<WalkPupilNumber>().ToDictionary(static number => number.ToString(), static number => (int)number),
            WalkPupilReport.Count, lesson.DecisionsPerSecond, walk.WeightCount(), WalkGroundPool.Kinds);
        using (FileStream made = File.Create(file))
        {
            made.SetLength(Layout.Bytes);
        }

        _file = MemoryMappedFile.CreateFromFile(file, FileMode.Open, null, Layout.Bytes);
        _view = _file.CreateViewAccessor(0, Layout.Bytes);
        _view.SafeMemoryMappedViewHandle.AcquirePointer(ref _memory);
    }

    /// <summary>What is where in the file.</summary>
    public WalkFieldLayout Layout { get; }

    /// <summary>Lets every ARC go on to its next decision. The first time they all start; what was decided then counts for nothing.</summary>
    public void Step() => Parallel.For(0, _pupils.Length, _parallel, Step);

    /// <summary>Tells every ARC what to do from its next try on.</summary>
    /// <param name="exercise">What they are told.</param>
    public void Change(WalkExercise exercise)
    {
        foreach (WalkPupil pupil in _pupils)
        {
            pupil.Exercise = exercise;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _view.SafeMemoryMappedViewHandle.ReleasePointer();
        _view.Dispose();
        _file.Dispose();
    }

    private void Step(int index)
    {
        WalkPupil pupil = _pupils[index];
        WalkPupilReport report = default;
        WalkPupilState state = pupil.Step(Row<float>(WalkFieldLayout.ActionsAt, index, Layout.Actions), ref report);
        pupil.Felt.CopyTo(Row<float>(Layout.FeaturesAt, index, Layout.Features));
        pupil.Seen.CopyTo(Row<float>(Layout.PointsAt, index, Layout.Points * Layout.PointValues));
        ((ReadOnlySpan<float>)report).CopyTo(Row<float>(Layout.ReportsAt, index, Layout.Reports));
        Span<int> states = Row<int>(Layout.StatesAt, index, WalkFieldLayout.States);
        (states[0], states[1], states[2], states[3]) = ((int)state, pupil.Kind, pupil.Ground, pupil.Level);
    }

    private Span<T> Row<T>(long at, int index, int count)
        where T : unmanaged => MemoryMarshal.Cast<byte, T>(new Span<byte>(_memory + at + ((long)index * count * sizeof(T)), count * sizeof(T)));
}

/// <summary>What is where in the file <see cref="WalkField"/> shares. Every table has a row for each ARC; all values have four bytes.</summary>
/// <param name="Count">How many ARCs there are.</param>
/// <param name="Actions">How many actions each has.</param>
/// <param name="Features">How many values it feels.</param>
/// <param name="Points">How many points it sees.</param>
/// <param name="PointValues">How many values a point has.</param>
/// <param name="ReportNames">Where the reports say what, by name; the names that start with First are the first of four feet.</param>
/// <param name="Reports">How many values a report has.</param>
/// <param name="DecisionsPerSecond">How often each decides.</param>
/// <param name="Weights">How many weights the network has.</param>
/// <param name="GroundNames">The kinds of ground by name, in the order of their numbers.</param>
public sealed record WalkFieldLayout(
    int Count, int Actions, int Features, int Points, int PointValues, IReadOnlyDictionary<string, int> ReportNames, int Reports, double DecisionsPerSecond, int Weights, IReadOnlyList<string> GroundNames)
{
    /// <summary>How many whole numbers say how an ARC goes on: its state, the kind of ground it is on (-1 for level ground), the kind it learns on (-1 for none) and its level there.</summary>
    public const int States = 4;

    private const int ValueBytes = 4;

    /// <summary>Where the actions start, in bytes: at the start of the file.</summary>
    public const long ActionsAt = 0;

    /// <summary>Where the features start.</summary>
    public long FeaturesAt => ActionsAt + Table(Actions);

    /// <summary>Where the points start.</summary>
    public long PointsAt => FeaturesAt + Table(Features);

    /// <summary>Where the reports start.</summary>
    public long ReportsAt => PointsAt + Table(Points * PointValues);

    /// <summary>Where the states start.</summary>
    public long StatesAt => ReportsAt + Table(Reports);

    /// <summary>How long the file is.</summary>
    public long Bytes => StatesAt + Table(States);

    private long Table(int values) => (long)Count * values * ValueBytes;
}
