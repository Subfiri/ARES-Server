using System.Numerics;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Floating;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;
using Quaternion = Ares.Structs.Core.Geometry.Quaternion;

namespace Ares.Raid.Tests.World;

/// <summary>Reclaimers over flat ground among scripted players, below a ship that has five places to dock at.</summary>
internal sealed class ReclaimerFight
{
    public const double Step = 1.0 / 30;
    public const ulong Target = 0x5151;

    /// <summary>The height of the floor.</summary>
    public const double Floor = 500;

    private readonly List<ArcSensedPlayer> _players = [];
    private int _frame;

    /// <param name="height">How high above the floor the first one floats.</param>
    /// <param name="away">How far behind the middle of the ship it floats.</param>
    /// <param name="ship">Whether there is a ship.</param>
    /// <param name="change">What is different about them, instead of the shipped data.</param>
    /// <param name="wall">Whether a wall higher than the ship stands behind it.</param>
    public ReclaimerFight(double height = 1200, double away = 17500, bool ship = true, Func<ArcBuild, ArcBuild>? change = null, bool wall = false)
    {
        Assert.SkipUnless(TestGameData.Raid.ArcBuilds.ContainsKey(Structs.Game.Enemies.Arcs.Reclaimer), "The game data was extracted before it had the Reclaimer");
        Arcs = new ArcYard
        {
            Collision = new CollisionWorld(wall ? Walled() : TurbineFight.Ground(Ship with { Z = Floor })),
            Players = () => _players,
            Change = change,
        }.Build();
        Arcs.Docks = ship ? Docks : null;
        Reclaimer = Spawn(Ship with { X = Ship.X - away, Z = Floor + height });
    }

    /// <summary>The middle of the ship, whose bow points along X.</summary>
    public static Vector3D Ship { get; } = new(100000, 100000, Floor + 7000);

    public WorldArcs Arcs { get; }

    /// <summary>The places of the ship, as far from its middle as aboard the real one.</summary>
    public ArcDocks Docks { get; } = new(Ship, new Vector3D(1, 0, 0), At(-9255, 0, -3844),
    [
        (At(-4612, 0, -2850), Yaw(0)), (At(-4335, 1266, -2850), Yaw(-24.3)), (At(-4335, -1266, -2850), Yaw(24.3)),
        (At(-4540, 651, -2850), Yaw(-13.3)), (At(-4540, -651, -2850), Yaw(13.3)),
    ]);

    public WorldArc Reclaimer { get; }

    public double Now => _frame * Step;

    public ArcPose Pose => Arcs.Pose(Reclaimer);

    public ArcDockingState Docking => Arcs.DockingOf(Reclaimer)!.Value;

    /// <summary>How far it is from its place at the ship.</summary>
    public double FromPlace => Docks.PlaceOf(Reclaimer.Index) is { } place ? (Double3.From(Pose.Location) - Docks.Point(place).At).Length() : double.PositiveInfinity;

    public WorldArc Spawn(Vector3D at) => Arcs.Spawn(Structs.Game.Enemies.Arcs.Reclaimer, at, default)!;

    public void Player(ulong target, Vector3D feet, bool fights = false)
    {
        _players.Add(new ArcSensedPlayer(target, feet, default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive });
        if (fights)
        {
            Assert.True(Arcs.ForceAlertness(Reclaimer, new ArcForcedAlertness(ArcAiState.Combat, target)));
        }
    }

    public void Put(ulong target, Vector3D feet, bool onMovingObject = false)
    {
        int index = _players.FindIndex(player => player.Target == target);
        _players[index] = _players[index] with { Location = feet, OnMovingObject = onMovingObject };
    }

    /// <summary>Shoots a part of it once.</summary>
    public void Shoot(int part) => Arcs.Shoot(Reclaimer, Arcs.Health(Reclaimer)!.Model.Parts[part].Bone, ArcDamageSamples.FerroI, 1000, Pose.Location, 7);

    /// <summary>Shoots its frame until it is dead.</summary>
    public void Destroy()
    {
        for (int shot = 0; shot < 200 && !Arcs.IsWreck(Reclaimer); shot++)
        {
            Shoot(0);
        }

        Assert.True(Arcs.IsWreck(Reclaimer));
    }

    /// <summary>How often it started something.</summary>
    public int Starts(byte capability) => Arcs.FireLog(Reclaimer).Since(0).OfType<ArcCapabilityEventMessage>()
        .Count(message => message.Event.Type == CapabilityEventType.Start && message.Event.CapabilityId == capability);

    public void Run(double seconds) => Until(() => false, seconds, required: false);

    public void Until(Func<bool> done, double seconds, bool required = true)
    {
        for (int end = _frame + (int)Math.Round(seconds / Step); _frame < end;)
        {
            _frame++;
            Arcs.Advance(Now);
            if (done())
            {
                return;
            }
        }

        Assert.False(required, $"not reached within {seconds} s: {Docking}, {Pose}");
    }

    private static MapCollision Walled()
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        PlacementFlags mask = CollisionChannelMask.Of(GameCollisionChannels.Minion);
        CollisionBody floor = SyntheticMaps.Body("/Game/Test/SM_Floor.SM_Floor", boxes: [SyntheticMaps.Box(new Vector3(60000, 60000, 10))]);
        CollisionBody wall = SyntheticMaps.Body("/Game/Test/SM_Wall.SM_Wall", boxes: [SyntheticMaps.Box(new Vector3(50, 30000, 30000))]);
        builder.AddPlacement(builder.AddBody(floor), cell, SyntheticMaps.At(Ship.X, Ship.Y, Floor - 10), mask);
        builder.AddPlacement(builder.AddBody(wall), cell, SyntheticMaps.At(Ship.X - 15000, Ship.Y, Floor), mask);
        return builder.Build();
    }

    private static Vector3D At(double x, double y, double z) => new(Ship.X + x, Ship.Y + y, Ship.Z + z);

    private static Quaternion Yaw(double degrees) => ArcHoverMath.FromRotator(new Rotator(0, degrees, 0));
}
