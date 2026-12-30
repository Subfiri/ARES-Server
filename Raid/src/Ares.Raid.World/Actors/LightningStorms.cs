using System.Numerics;
using System.Runtime.InteropServices;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A player lightning can go for: one who is up and whose movement is known.</summary>
/// <param name="Id">User id.</param>
/// <param name="Party">Names their party: the same for all its players.</param>
/// <param name="Feet">Where they stand, in world centimetres.</param>
/// <param name="Velocity">Their velocity, in centimetres per second.</param>
/// <param name="Yaw">Their facing, in radians.</param>
/// <param name="Alive">Seconds since their character spawned.</param>
/// <param name="Indoors">Whether they are indoors.</param>
/// <param name="Respite">Seconds a strike waits for them because of what they are doing (<see cref="LightningStorm.LongRespiteSeconds"/> and the like).</param>
public readonly record struct LightningTarget(long Id, long Party, Vector3D Feet, Vector3D Velocity, double Yaw, double Alive, bool Indoors, double Respite);

/// <summary>A strike of a bolt.</summary>
/// <param name="Place">Where it hits, in world centimetres.</param>
/// <param name="Frames">How long after its bolt, in frames of <see cref="LightningStorms.FrameSeconds"/>.</param>
/// <param name="LeavesFossil">Whether it leaves Fossilized Lightning.</param>
public readonly record struct LightningStrike(Vector3D Place, byte Frames, bool LeavesFossil = false);

/// <summary>A bolt on its way, whose strikes the clients already show the places of.</summary>
/// <param name="Id">Its number, from 1: a client plays each once, in order.</param>
/// <param name="Center">The middle of its strikes.</param>
/// <param name="StrikesAt">World time of its first possible strike.</param>
/// <param name="Strikes">Its strikes.</param>
public sealed record LightningBolt(ushort Id, Vector3D Center, double StrikesAt, IReadOnlyList<LightningStrike> Strikes)
{
    /// <summary>World time of its last strike.</summary>
    public double EndsAt { get; } = StrikesAt + (Strikes.Max(strike => strike.Frames) * LightningStorms.FrameSeconds);
}

/// <summary>
/// The lightning storms of one raid: they form over the squares of the map the players are in, last a while and let bolts
/// go, some at players and ARCs; those of the map's storm points stand for the whole raid. Every so often one more strike
/// falls near a player outdoors and leaves Fossilized Lightning. It decides where and when lightning strikes, and changes
/// nothing itself: <see cref="Advance"/> gives the strikes that hit. Used on the game loop only.
/// </summary>
/// <remarks>
/// The settings are the game's (<see cref="LightningStorm"/>). How its server uses them is not known where a remark says
/// "guess".
/// </remarks>
public sealed class LightningStorms
{
    /// <summary>Seconds of one frame of a strike's delay within its bolt.</summary>
    public const double FrameSeconds = 1.0 / 30;

    // Keeps the storms apart from the raid's other draws from its seed.
    private const int RollSalt = 0x71C6;

    // How much a player counts for the squares next to theirs.
    private const double NeighbourWeight = 0.25;

    // Height strikes come down from, and how far, in centimetres.
    private const double Altitude = 70000;
    private const double Fall = 2 * Altitude;

    // Strikes that would hit this far below a player do not go for them.
    private const double MostBelow = 2000;

    // Speed from which a player counts as moving (guess), in centimetres per second.
    private const double MovingSpeed = 50;

    // How far from a player the strike that leaves Fossilized Lightning falls, and how far off their view.
    private static readonly NumberRange s_fossilDistance = new(1000, 2500);
    private static readonly NumberRange s_fossilDegrees = new(-60, 60);

    private readonly LightningStorm _rules;
    private readonly CollisionWorld? _collision;
    private readonly Func<IReadOnlyList<LightningTarget>> _players;
    private readonly Func<IEnumerable<ArcBlastBody>> _arcs;
    private readonly Random _random;
    private readonly List<Storm> _storms;
    private readonly List<LightningBolt> _bolts = [];
    private readonly List<LightningStrike> _hits = [];
    private readonly Dictionary<long, double> _playerStruckAt = [];
    private readonly Dictionary<int, double> _arcStruckAt = [];
    private double _formsAt = double.NaN;
    private double _fossilAt;
    private double _advancedTo;
    private ushort _lastId;

    /// <summary>The storms of a raid.</summary>
    /// <param name="rules">How the round's lightning works.</param>
    /// <param name="points">The places a storm stands over for the whole raid.</param>
    /// <param name="collision">What strikes hit; without it they hit at the height of whom they go for.</param>
    /// <param name="players">The players lightning can go for, asked when something needs them.</param>
    /// <param name="arcs">The ARCs it can go for, asked the same way.</param>
    /// <param name="seed">The raid's seed.</param>
    public LightningStorms(LightningStorm rules, IEnumerable<StormPoint> points, CollisionWorld? collision, Func<IReadOnlyList<LightningTarget>> players,
        Func<IEnumerable<ArcBlastBody>> arcs, int seed)
    {
        ArgumentNullException.ThrowIfNull(points);
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _collision = collision;
        _players = players ?? throw new ArgumentNullException(nameof(players));
        _arcs = arcs ?? throw new ArgumentNullException(nameof(arcs));
        _random = new Random(seed ^ RollSalt);
        _storms = [.. points.Select(point => new Storm(null, point.Center, point.Radius, double.PositiveInfinity))];
    }

    /// <summary>The bolts whose strikes have not all hit, oldest first.</summary>
    public IReadOnlyList<LightningBolt> Bolts => _bolts;

    /// <summary>How many storms there are now, those of the storm points included.</summary>
    public int Count => _storms.Count;

    /// <summary>Lets storms form and pass and their bolts go. Call it every tick once the raid has started, until it is over.</summary>
    /// <param name="now">World time, in seconds.</param>
    /// <returns>The strikes that hit since the last call; the list is used again by the next one.</returns>
    public IReadOnlyList<LightningStrike> Advance(double now)
    {
        _hits.Clear();
        if (!double.IsFinite(now))
        {
            return _hits;
        }

        if (double.IsNaN(_formsAt))
        {
            Begin(now);
        }
        else if (now < _advancedTo)
        {
            return _hits;
        }

        if (now >= _formsAt)
        {
            _formsAt = now + _rules.StormEverySeconds;
            _storms.RemoveAll(storm => now >= storm.EndsAt);
            Form(now);
        }

        // A span, since this runs every tick: a query would allocate each time.
        foreach (Storm storm in CollectionsMarshal.AsSpan(_storms))
        {
            if (now < storm.BoltAt || now >= storm.EndsAt)
            {
                continue;
            }

            storm.BoltAt = now + Pick(_rules.BoltEverySeconds);
            Bolt(storm, now);
        }

        if (now >= _fossilAt)
        {
            _fossilAt = now + _rules.FossilEverySeconds;
            Fossilize(now);
        }

        Land(now);
        _advancedTo = now;
        return _hits;
    }

    private void Begin(double now)
    {
        _formsAt = now + _rules.StormEverySeconds;
        _fossilAt = _rules.Fossil is null ? double.PositiveInfinity : now + _rules.FossilEverySeconds;
        _advancedTo = now;
        foreach (Storm storm in _storms)
        {
            storm.BoltAt = now + Pick(_rules.BoltEverySeconds);
        }
    }

    // The strikes whose time came since the last call hit, and a bolt without any left is over.
    private void Land(double now)
    {
        if (_bolts.Count == 0)
        {
            return;
        }

        foreach (LightningBolt bolt in _bolts)
        {
            _hits.AddRange(bolt.Strikes.Where(strike => LandsAt(bolt, strike) > _advancedTo && LandsAt(bolt, strike) <= now));
        }

        _bolts.RemoveAll(bolt => now >= bolt.EndsAt);
    }

    private static double LandsAt(LightningBolt bolt, LightningStrike strike) => bolt.StrikesAt + (strike.Frames * FrameSeconds);

    // A storm forms over a square without one, the likelier the more players are in it or next to it.
    private void Form(double now)
    {
        if (_storms.Count(storm => storm.Square is not null) >= _rules.MostStorms)
        {
            return;
        }

        Dictionary<(int X, int Y), double> weights = [];
        foreach (LightningTarget player in _players())
        {
            (int x, int y) = (Square(player.Feet.X), Square(player.Feet.Y));
            Weigh(x, y, 1);
            Weigh(x - 1, y, NeighbourWeight);
            Weigh(x + 1, y, NeighbourWeight);
            Weigh(x, y - 1, NeighbourWeight);
            Weigh(x, y + 1, NeighbourWeight);
        }

        foreach (Storm storm in _storms)
        {
            if (storm.Square is { } taken)
            {
                weights.Remove(taken);
            }
        }

        if (weights.Count == 0)
        {
            return;
        }

        double left = _random.NextDouble() * weights.Values.Sum();
        (int X, int Y) square = weights.Keys.Last();
        foreach (((int X, int Y) candidate, double weight) in weights)
        {
            left -= weight;
            if (left >= 0)
            {
                continue;
            }

            square = candidate;
            break;
        }

        double half = _rules.SquareSize / 2.0;
        Vector3D middle = Around(new Vector3D((square.X * (double)_rules.SquareSize) + half, (square.Y * (double)_rules.SquareSize) + half, 0), _rules.StormOffset);
        _storms.Add(new Storm(square, middle, half, now + Pick(_rules.StormSeconds)) { BoltAt = now + Pick(_rules.BoltEverySeconds) });
        return;

        void Weigh(int x, int y, double weight) => weights[(x, y)] = weights.GetValueOrDefault((x, y)) + weight;
    }

    // A bolt of a storm: strikes at players and at ARCs, each by its chance, and others around them.
    private void Bolt(Storm storm, double now)
    {
        List<LightningStrike> strikes = [];
        Vector3D? middle = null;
        if (Chance(_rules.PlayerChance))
        {
            middle = StrikePlayers(storm, strikes, now);
        }

        if (Chance(_rules.ArcChance))
        {
            middle = StrikeArcs(storm, middle, strikes, now) ?? middle;
        }

        // A guess: the strikes that go for nobody fall anywhere the bolt reaches.
        Vector3D around = middle ?? Around(storm.Center, storm.Radius);
        double height = middle?.Z ?? 0;
        for (int left = _random.Next(_rules.FewestStrikes, Math.Max(_rules.FewestStrikes, _rules.MostStrikes) + 1) - strikes.Count; left > 0; left--)
        {
            if (Ground(Around(around, _rules.BoltRadius) with { Z = height }) is { } place)
            {
                strikes.Add(new LightningStrike(place, Frames(0)));
            }
        }

        Announce(strikes, now);
    }

    // Goes for players of different parties (guess) near the first one it picks; gives where that one is.
    private Vector3D? StrikePlayers(Storm storm, List<LightningStrike> strikes, double now)
    {
        LightningTarget[] targets = [.. _players().Where(player => player.Alive >= _rules.SafeSeconds && storm.Covers(player.Feet))];
        _random.Shuffle(targets);
        HashSet<long> parties = [];
        Vector3D? middle = null;
        foreach (LightningTarget target in targets)
        {
            if (parties.Count >= _rules.MostPlayers)
            {
                break;
            }

            if ((middle is { } first && Flat(first, target.Feet) > _rules.BoltRadius) || parties.Contains(target.Party)
                || Ground(Aim(target, now)) is not { } place || target.Feet.Z - place.Z > MostBelow)
            {
                continue;
            }

            parties.Add(target.Party);
            middle ??= target.Feet;
            _playerStruckAt[target.Id] = now;
            strikes.Add(new LightningStrike(place, Frames(target.Respite)));
        }

        return middle;
    }

    // Where a strike aims that goes for a player: never right at them.
    private Vector3D Aim(LightningTarget target, double now)
    {
        if (_playerStruckAt.TryGetValue(target.Id, out double struckAt) && now - struckAt < _rules.WideSeconds)
        {
            return Off(target.Feet, _random.NextDouble() * Math.Tau, Pick(_rules.WideMiss));
        }

        double speed = Math.Sqrt((target.Velocity.X * target.Velocity.X) + (target.Velocity.Y * target.Velocity.Y));
        if (speed < MovingSpeed)
        {
            return Off(target.Feet, _random.NextDouble() * Math.Tau, Pick(_rules.StandingMiss));
        }

        double side = Pick(_rules.LeadDegrees) * (_random.Next(2) == 0 ? 1 : -1) * Math.PI / 180;
        return Off(target.Feet, Math.Atan2(target.Velocity.Y, target.Velocity.X) + side, Math.Min(speed * _rules.WarningSeconds, _rules.MostLead));
    }

    // Goes for ARCs near a place, or near the first one it picks; gives where that one is.
    private Vector3D? StrikeArcs(Storm storm, Vector3D? near, List<LightningStrike> strikes, double now)
    {
        ArcBlastBody[] targets =
        [
            .. _arcs().Where(arc => storm.Covers(arc.Centre) && (!_arcStruckAt.TryGetValue(arc.Index, out double at) || now - at >= _rules.ArcCooldownSeconds)),
        ];
        _random.Shuffle(targets);
        int struck = 0;
        Vector3D? middle = near;
        foreach (ArcBlastBody target in targets)
        {
            if (struck >= _rules.MostArcs)
            {
                break;
            }

            if (middle is { } place && Flat(place, target.Centre) > _rules.ArcReach)
            {
                continue;
            }

            struck++;
            middle ??= target.Centre;
            _arcStruckAt[target.Index] = now;

            // A roof above it takes the strike.
            Vector3D ground = Ground(target.Centre) ?? target.Centre;
            strikes.Add(new LightningStrike(ground.Z > target.Centre.Z ? ground : target.Centre, Frames(0)));
        }

        return middle;
    }

    // One strike near a player outdoors, where they look, leaves Fossilized Lightning.
    private void Fossilize(double now)
    {
        LightningTarget[] targets = [.. _players().Where(player => !player.Indoors)];
        if (targets.Length == 0)
        {
            return;
        }

        LightningTarget target = targets[_random.Next(targets.Length)];
        if (Ground(Off(target.Feet, target.Yaw + (Pick(s_fossilDegrees) * Math.PI / 180), Pick(s_fossilDistance))) is { } place)
        {
            Announce([new LightningStrike(place, 0, LeavesFossil: true)], now);
        }
    }

    private void Announce(List<LightningStrike> strikes, double now)
    {
        if (strikes.Count == 0)
        {
            return;
        }

        Vector3D center = new(strikes.Average(strike => strike.Place.X), strikes.Average(strike => strike.Place.Y), strikes.Average(strike => strike.Place.Z));
        _bolts.Add(new LightningBolt(++_lastId, center, now + _rules.WarningSeconds, strikes));
    }

    // Where lightning that comes down over a place hits, or null where there is nothing.
    private Vector3D? Ground(Vector3D over) => _collision is null
        ? over
        : _collision.Raycast(over with { Z = Altitude }, -Vector3.UnitZ, Fall, CollisionChannel.Visibility, CollisionComplexity.Complex)?.Point;

    private byte Frames(double respite)
    {
        double safeRespite = double.IsFinite(respite) && respite > 0 ? respite : 0;
        return (byte)Math.Clamp(((_random.NextDouble() * _rules.StrikeSpreadSeconds) + safeRespite) / FrameSeconds, 0, byte.MaxValue);
    }

    private bool Chance(double percent) => _random.NextDouble() * 100 < percent;

    private double Pick(NumberRange range) => range.At(_random.NextDouble());

    // A place in a circle, as likely anywhere in it.
    private Vector3D Around(Vector3D middle, double radius) => Off(middle, _random.NextDouble() * Math.Tau, radius * Math.Sqrt(_random.NextDouble()));

    private int Square(double coordinate) => (int)Math.Floor(coordinate / _rules.SquareSize);

    private static Vector3D Off(Vector3D from, double heading, double distance)
    {
        (double sine, double cosine) = Math.SinCos(heading);
        return new Vector3D(from.X + (distance * cosine), from.Y + (distance * sine), from.Z);
    }

    private static double Flat(Vector3D left, Vector3D right) => Math.Sqrt(((left.X - right.X) * (left.X - right.X)) + ((left.Y - right.Y) * (left.Y - right.Y)));

    // A storm: over a square of the map, or around a storm point.
    private sealed class Storm((int X, int Y)? square, Vector3D center, double radius, double endsAt)
    {
        public (int X, int Y)? Square { get; } = square;

        public Vector3D Center { get; } = center;

        // Half the side of its square, or its reach around its point.
        public double Radius { get; } = radius;

        public double EndsAt { get; } = endsAt;

        public double BoltAt { get; set; }

        public bool Covers(Vector3D place) => Square is null
            ? Flat(Center, place) <= Radius
            : Math.Abs(place.X - Center.X) <= Radius && Math.Abs(place.Y - Center.Y) <= Radius;
    }
}
