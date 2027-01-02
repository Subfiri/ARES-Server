using System.Numerics;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Abilities.Hazards;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>A Turbine over a wide flat floor, with scripted players on it.</summary>
internal sealed class TurbineFight
{
    /// <summary>Seconds between two advances.</summary>
    public const double Step = 1.0 / 30;

    /// <summary>The players' target components.</summary>
    public const ulong Target = 0x5151;
    public const ulong Other = 0x5252;

    /// <summary>The height of the floor.</summary>
    public const double Floor = 500;

    private readonly List<ArcSensedPlayer> _players = [];
    private int _frame;

    public TurbineFight(Func<ArcBuild, ArcBuild>? change = null, double height = 2500)
    {
        Assert.SkipUnless(TestGameData.Raid.ArcBuilds.ContainsKey(Structs.Game.Enemies.Arcs.Turbine), "The game data was extracted before it had the Turbine");
        Arcs = new ArcYard
        {
            Collision = new CollisionWorld(Ground(Start with { Z = Floor })),
            Players = () => _players,
            BlastLanded = Blasts.Add,
            ThrowLanded = Throws.Add,
            BurnLanded = Burns.Add,
            Change = change,
        }.Build();
        Turbine = Arcs.Spawn(Structs.Game.Enemies.Arcs.Turbine, Start with { Z = Floor + height }, default)!;
    }

    public static Vector3D Start { get; } = new(100000, 100000, Floor + 2500);

    public WorldArcs Arcs { get; }

    public WorldArc Turbine { get; }

    public List<ArcBlastLanding> Blasts { get; } = [];

    public List<ArcThrowLanding> Throws { get; } = [];

    public List<ArcBurnLanding> Burns { get; } = [];

    public double Now => _frame * Step;

    public ArcPose Pose => Arcs.Pose(Turbine);

    public IEnumerable<ArcMineItem> Mines => Arcs.Hazards.OfType<ArcMineItem>().Where(mine => mine.EndedAt is null);

    /// <summary>Its landing state, as clients are told.</summary>
    public ArcLandingState Landing => ArcLandingGear.Read(Arcs.State(Turbine)[TurbineArc.LandingGearSlot].Value).Landing;

    public void Player(ulong target, Vector3D feet, bool fights = false)
    {
        _players.Add(new ArcSensedPlayer(target, feet, default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive });
        if (fights)
        {
            Assert.True(Arcs.ForceAlertness(Turbine, new ArcForcedAlertness(ArcAiState.Combat, target)));
        }
    }

    public void Put(ulong target, Vector3D feet, Vector3D velocity = default, bool onMovingObject = false)
    {
        int index = _players.FindIndex(player => player.Target == target);
        _players[index] = _players[index] with { Location = feet, Velocity = velocity, OnMovingObject = onMovingObject };
    }

    /// <summary>Shoots a part of it once.</summary>
    public void Shoot(int part) =>
        Arcs.Shoot(Turbine, Arcs.Health(Turbine)!.Model.Parts[part].Bone, ArcDamageSamples.FerroI, 1000, Pose.Location, 7);

    /// <summary>Shoots a part until it lost this much health, and a shot's worth more at most.</summary>
    public void Hurt(int part, double damage)
    {
        IReadOnlyList<double> health = Arcs.Health(Turbine)!.Health;
        for (double left = Math.Max(0, health[part] - damage); health[part] > left;)
        {
            Shoot(part);
        }
    }

    /// <summary>How often it started something.</summary>
    public int Starts(byte capability) => Arcs.FireLog(Turbine).Since(0).OfType<ArcCapabilityEventMessage>()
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

        Assert.False(required, $"not reached within {seconds} s");
    }

    /// <summary>A wide flat floor that ARCs stand on and mines land on.</summary>
    /// <param name="middle">The middle of its top.</param>
    public static MapCollision Ground(Vector3D middle)
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        PlacementFlags mask = CollisionChannelMask.Of(GameCollisionChannels.Minion) | CollisionChannelMask.Of(GameCollisionChannels.AiTraceProjectile)
            | CollisionChannelMask.Of(ArcWeaponDefaults.BulletTraceChannel);
        CollisionBody box = SyntheticMaps.Body("/Game/Test/SM_Floor.SM_Floor", boxes: [SyntheticMaps.Box(new Vector3(60000, 60000, 10))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex };
        builder.AddPlacement(builder.AddBody(box), cell, SyntheticMaps.At(middle.X, middle.Y, middle.Z - 10), mask);
        return builder.Build();
    }
}
