using System.Numerics;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Floating;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities.Hazards;

/// <summary>
/// The mines an ARC throws around the place it is about to land on: one after the other in a spiral, the first steeply down,
/// the last ones flat and far. It keeps its place meanwhile. Once they have all landed, or after a while, it lands itself.
/// </summary>
/// <param name="layer">The mines (game data).</param>
/// <param name="ability">Its capability.</param>
/// <param name="ground">How the ARC is moved.</param>
/// <param name="sequence">The ARC's sequence.</param>
/// <param name="log">The ARC's log.</param>
/// <param name="seed">Seed of where they go.</param>
internal sealed class ArcMineLaying(ArcMineLayer layer, ArcAbility ability, ArcFloating ground, ArcCapabilitySequence sequence, ArcFireLog log, int seed) : IArcAbility
{
    // Name of the log line of each time an ARC lays its mines.
    private const string EventName = "raid_arc_mines";

    // How often it looks whether they have all landed once the last one is thrown, and how long it waits for them, in seconds.
    private const double LookSeconds = 0.5;
    private const double LongestWait = 8;

    private const double ToRadians = Math.PI / 180;

    private readonly ArcAbilityRun _run = new(ability, layer.Capability.WindUpSeconds, layer.Capability.WindDownSeconds, sequence, log, layer.Capability.ReadySeconds);
    private readonly Random _random = new(seed);
    private int _thrown;
    private double _nextAt;
    private double _landedAt;
    private double _over;

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.Hazard;

    /// <inheritdoc/>
    public bool Idle => _run.Idle;

    /// <inheritdoc/>
    public bool HoldsStill => _run.Busy;

    /// <inheritdoc/>
    public bool HoldsOthers => false;

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        if (situation.Dead || situation.Stunned || situation.Lifted || !layer.Capability.Works(situation.Health))
        {
            _run.Halt(now);
            if (situation is { Dead: false, Stunned: false, Lifted: false })
            {
                // Without what throws them, it lands without mines.
                ground.Laid();
            }

            return;
        }

        if (_run.Idle)
        {
            if (ground.Wish == ArcFloatWish.LayMines)
            {
                _run.Start(now, 0, situation.Location);
            }

            return;
        }

        if (_run.Update(now, _thrown == layer.Count && now >= _over))
        {
            (_run.Works, _thrown, _nextAt, _landedAt) = (true, 0, now + layer.DelaySeconds, now);
            world.Log(EventName, arc, $"lays {layer.Count} mines", now);
        }

        if (_run is { Acts: false, WindsDown: true })
        {
            ground.Laid();
            return;
        }

        if (!_run.Works)
        {
            return;
        }

        for (; _thrown < layer.Count && now >= _nextAt; _nextAt += layer.ShotSeconds)
        {
            Throw(now, arc, world);
        }
    }

    private void Throw(double now, WorldArc arc, IArcSurroundings world)
    {
        ArcPose pose = world.Pose(arc);
        double turn = (pose.Yaw / ToRadians) + (_thrown * layer.TurnDegrees / layer.Count) + Stray();
        double pitch = ArcHoverMath.Lerp(layer.MinPitch, layer.MaxPitch, layer.Count > 1 ? _thrown / (layer.Count - 1.0) : 0) + Stray();
        double speed = ArcHoverMath.Lerp(layer.MinSpeed, layer.MaxSpeed, _random.NextDouble());
        Vector3 velocity = (new Double3(Math.Cos(turn * ToRadians) * Math.Cos(pitch * ToRadians), Math.Sin(turn * ToRadians) * Math.Cos(pitch * ToRadians), Math.Sin(pitch * ToRadians)) * speed)
            .ToVector3();
        _thrown++;
        log.Add(new ArcShotMessage(now, pose.Location, velocity, ArcMineFlight.Range, ArcMineFlight.GravityScale, layer.ProjectileClass));
        if (world.LayMine(arc, layer, pose.Location, velocity, now) is { } landing)
        {
            _landedAt = Math.Max(_landedAt, landing);
        }

        // It looks now and then, and gives up after a while.
        double waits = Math.Min(Math.Ceiling(Math.Max(_landedAt - now, 0) / LookSeconds) * LookSeconds, LongestWait);
        _over = now + Math.Max(waits, LookSeconds);
    }

    private double Stray() => ((2 * _random.NextDouble()) - 1) * layer.SpreadDegrees;
}
