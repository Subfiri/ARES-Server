using System.Globalization;
using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// One ARC's barrage (<see cref="ArcBarrage"/>). It lays its grid over the players it finds (<see cref="ArcBarrageTargets"/>),
/// warns of its places one after the other, waits, then fires a shell at each in the same order, its muzzles in turn, and winds
/// down. The gun turns to the next place each time, but a shell flies where it should even when the gun is not there yet.
/// </summary>
/// <param name="weapon">The weapon (game data).</param>
/// <param name="barrage">How it covers the ground (game data).</param>
/// <param name="ability">Its capability.</param>
/// <param name="profile">What the game data does not hold.</param>
/// <param name="ground">The ARC's body, which turns the gun.</param>
/// <param name="sequence">The ARC's sequence.</param>
/// <param name="log">The ARC's log.</param>
/// <param name="seed">Seed of its places.</param>
internal sealed class ArcBarraging(ArcWeapon weapon, ArcBarrage barrage, ArcAbility ability, ArcBarrageProfile profile, ArcStanding ground, ArcCapabilitySequence sequence,
    ArcFireLog log, int seed) : IArcWeaponAbility
{
    // Name of the log line of each barrage of an ARC, when it starts to warn.
    private const string EventName = "raid_arc_barrage";

    // An update this little before something is due counts.
    private const double TimeTolerance = 0.005;

    // How far below the players the ground under the grid may be, in centimetres.
    private const double GroundReach = 30000;

    private readonly ArcAbilityRun _run = new(ability, weapon.WindUpSeconds, weapon.WindDownSeconds, sequence, log);
    private readonly ArcBarrageTargets _targets = new(barrage, profile.Target);
    private readonly Random _random = new(seed);

    // The places of the barrage that runs, in the order they are fired at, and how many it warned of and fired at.
    private Vector3D[] _places = [];
    private int _warned;
    private int _fired;
    private double _nextAt;

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.Gun;

    /// <inheritdoc/>
    public int CapabilityId => ability.CapabilityId;

    /// <inheritdoc/>
    public ArcWeaponStage Stage => _run.Stage;

    /// <inheritdoc/>
    public bool Idle => _run.Idle;

    /// <summary>It never leaves its place, and its gun has to turn meanwhile.</summary>
    public bool HoldsStill => false;

    /// <inheritdoc/>
    public bool HoldsOthers => false;

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        if (situation.Dead || ArcGun.IntactPart(weapon, situation.Health) is null)
        {
            _places = [];
            _run.Halt(now);
            return;
        }

        _targets.Update(now, arc.Location, world.Players, world.Collision);
        if (_run.Idle)
        {
            if (_targets.Middle is { } found && !situation.Held && !world.HeldIdle(arc))
            {
                _run.Start(now, 0, found);
            }

            return;
        }

        if (_run.Update(now, _fired == _places.Length && now >= _nextAt - TimeTolerance))
        {
            Begin(now, arc, world);
        }

        Warn(now);
        Fire(now, arc, situation.Health, world);
    }

    // Lays the grid; it fails when the players are gone by now.
    private void Begin(double now, WorldArc arc, IArcSurroundings world)
    {
        (_places, _warned, _fired, _nextAt) = ([], 0, 0, now);
        if (_targets.Middle is not { } middle)
        {
            return;
        }

        _places = Lay(Double3.From(middle), world.Collision);
        _run.Works = true;
        ground.Shells = _places[0];
        Double3 centre = _places.Aggregate(default(Double3), static (sum, place) => sum + Double3.From(place)) * (1.0 / _places.Length);
        log.Add(new ArcEffectCentreMessage(now, ability.CapabilityId, centre.ToVector3D()));
        world.Log(EventName, arc, string.Create(CultureInfo.InvariantCulture, $"shells {_places.Length} places around ({centre.X:0}, {centre.Y:0}, {centre.Z:0})"), now);
    }

    // The places that are due are warned of; after the last it waits.
    private void Warn(double now)
    {
        while (_warned < _places.Length && now >= _nextAt - TimeTolerance)
        {
            log.Add(new ArcTargetEventMessage(now, ability.CapabilityId, CapabilityTargetEventType.Warning, 0, _places[_warned]));
            if (++_warned == _places.Length)
            {
                log.Add(new ArcWarningsOverMessage(now, ability.CapabilityId));
                _nextAt += barrage.WarningSeconds;
            }
            else
            {
                _nextAt += barrage.WarningInterval;
            }
        }
    }

    // The shells that are due are fired once it warned of all places.
    private void Fire(double now, WorldArc arc, IReadOnlyList<double> health, IArcSurroundings world)
    {
        while (_warned == _places.Length && _fired < _places.Length && now >= _nextAt - TimeTolerance)
        {
            Vector3D place = _places[_fired];
            log.Add(new ArcTargetLocationMessage(now, ability.CapabilityId, place));
            if (MuzzleFor(_fired, health) is { } muzzle)
            {
                Shoot(now, arc, muzzle, place, world);
                log.Add(new ArcTargetEventMessage(now, ability.CapabilityId, CapabilityTargetEventType.Shot, 0, place));
            }

            _fired++;
            ground.Shells = _places[Math.Min(_fired, _places.Length - 1)];
            _nextAt += _fired < _places.Length && _fired % barrage.Columns == 0 ? barrage.RowInterval : barrage.ShotInterval;
        }
    }

    private void Shoot(double now, WorldArc arc, int number, Vector3D place, IArcSurroundings world)
    {
        ArcProjectileAbility shell = weapon.Ability;
        Vector3D muzzle = ArcGunnery.Muzzle(ground.GunPose, weapon.Muzzles[number].Transform);

        // It leaves a little out from the muzzle, the way it flies; from there that way is a little different.
        Vector3D start = muzzle;
        Vector3D way = default;
        for (int pass = 0; pass < 2; pass++)
        {
            way = ArcGunnery.Direction(start, place, ground.GunPose, shell.MuzzleSpeed, shell.GravityScale);
            start = (Double3.From(muzzle) + (Double3.From(way) * shell.SpawnLocationOutOffset)).ToVector3D();
        }

        Vector3 velocity = (Double3.From(way) * shell.MuzzleSpeed).ToVector3();
        float range = (float)shell.Range;
        float gravity = (float)shell.GravityScale;
        ArcBulletImpact? impact = world.Collision is { } collision ? ArcBulletTrace.Trace(collision, start, velocity, range, gravity) : null;
        world.LaunchMissile(arc, weapon, start, velocity, now, new ArcBulletFlight(start, velocity, range, gravity, impact, profile.Target), place);
        world.Kick(arc, number);
    }

    // The muzzle of a shot: they take turns from one end of a row to the other, and the other way in every second row. One
    // that broke off is left out; null when all are.
    private int? MuzzleFor(int shot, IReadOnlyList<double> health)
    {
        int[] left = [.. Enumerable.Range(0, weapon.Muzzles.Count).Where(number => health[weapon.Muzzles[number].PartId] > 0)];
        if (left.Length == 0)
        {
            return null;
        }

        int turn = shot % barrage.Columns % left.Length;
        return left[shot / barrage.Columns % 2 == 0 ? turn : left.Length - 1 - turn];
    }

    // The places: rows across the way from the gun, from the near to the far, there and back again, on the ground.
    private Vector3D[] Lay(Double3 players, CollisionWorld? collision)
    {
        double turn = _random.NextDouble() * 2 * Math.PI;
        Double3 off = new Double3(Math.Cos(turn), Math.Sin(turn), 0) * (_random.NextDouble() * barrage.CentreOffset);
        Double3 centre = Ground(players + off, 0, collision);
        Double3 ahead = ArcHoverMath.SafeNormal2D(centre - Double3.From(ground.Eye));
        Double3 across = Double3.Cross(ahead, ArcHoverMath.Up);
        double half = barrage.CellSize / 2;
        Vector3D[] places = new Vector3D[barrage.Columns * barrage.Rows];
        for (int index = 0; index < places.Length; index++)
        {
            int row = index / barrage.Columns;
            int step = index % barrage.Columns;
            int column = row % 2 == 0 ? step : barrage.Columns - 1 - step;
            places[index] = Ground(centre + (ahead * Along(row, barrage.Rows)) + (across * Along(column, barrage.Columns)), half, collision).ToVector3D();
        }

        return places;

        double Along(int cell, int cells) => ((cell - ((cells - 1) / 2.0)) * barrage.CellSize) + (((2 * _random.NextDouble()) - 1) * half * barrage.Jitter);
    }

    // The ground under a place, looked for from so far above it; the place itself without any.
    private static Double3 Ground(Double3 place, double rise, CollisionWorld? collision) =>
        collision?.Raycast((place + (ArcHoverMath.Up * rise)).ToVector3D(), -Vector3.UnitZ, rise + GroundReach, GameCollisionChannels.Minion, CollisionComplexity.Simple) is { } hit
            ? Double3.From(hit.Point)
            : place;
}
