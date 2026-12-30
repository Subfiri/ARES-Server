using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The lightning a map condition brings to a raid (<see cref="RoundConfiguration.Lightning"/>): it tells its storms
/// (<see cref="LightningStorms"/>) whom they can go for, and lets their strikes hurt whom they hit.
/// </summary>
public sealed class RoundLightning
{
    private const string SourceName = "lightning";

    // How far above what it hits a strike's blast starts, so that the ground itself does not shield from it, in centimetres.
    private const double BlastHeight = 20;

    // Stamina and share of health up to which a character is worn out.
    private const double LowStamina = 20;
    private const double LowHealth = 0.4;

    private readonly RaidWorld _raid;
    private readonly LightningStorm _rules;
    private readonly IndoorSpaces _indoors;
    private readonly ArcExplosion _impact;
    private readonly ushort? _fossil;

    /// <summary>The lightning of a raid.</summary>
    /// <param name="raid">The raid; its ARCs and pickups are there.</param>
    /// <param name="rules">How the round's lightning works.</param>
    public RoundLightning(RaidWorld raid, LightningStorm rules)
    {
        _raid = raid ?? throw new ArgumentNullException(nameof(raid));
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        MapData map = raid.GameData.Map;

        // Unlike the cold and the wind, lightning does not reach into the rooms that are only cold.
        _indoors = new IndoorSpaces([.. map.IndoorVolumes.Where(volume => volume.Kind != IndoorVolumeKind.ColdOverride)], raid.ActiveDataLayers);
        _impact = new ArcExplosion(0, SourceName, [], 0, false, "", 0, 0, "", 0, rules.Impact.Effect, rules.Impact.Damage, rules.Impact.Area, []);
        foreach ((ushort index, ItemDefinition item) in raid.GameData.Items.Carried)
        {
            if (item.DataAsset == rules.Fossil)
            {
                _fossil = index;
            }
        }

        Storms = new LightningStorms(rules, map.StormPoints.Where(point => point.DataLayer is not { } layer || raid.ActiveDataLayers.Contains(layer)),
            raid.Collision, Targets, () => raid.Arcs.Bodies, raid.Seed);
    }

    /// <summary>The storms and the bolts on their way.</summary>
    public LightningStorms Storms { get; }

    /// <summary>Advances the storms and lands their strikes. Call it every tick once the raid has started, until it is over.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="world">World time, in seconds.</param>
    public void Advance(double now, double world)
    {
        foreach (LightningStrike strike in Storms.Advance(world))
        {
            Land(strike, now, world);
        }
    }

    private void Land(LightningStrike strike, double now, double world)
    {
        Vector3D origin = strike.Place with { Z = strike.Place.Z + BlastHeight };
        foreach ((ulong target, _, PlayerHit hit, Vector3D toward) in _raid.Arcs.Strike(_impact, origin, now)?.Players ?? [])
        {
            if (Hit(target) is not { } player)
            {
                continue;
            }

            _ = _raid.PlayerDamage.Apply(player, hit, SourceName, new PlayerHitSource(0, null, null, strike.Place, strike.Place,
                new Vector3D(-toward.X, -toward.Y, -toward.Z), _raid.GameData.Data.Names.ElectricDamageTag));
        }

        foreach (ulong target in _raid.Arcs.Shocked(origin, _rules.ShockRadius))
        {
            if (Hit(target) is { Sheltered: false } player)
            {
                player.StruckAt = world;
            }
        }

        // Nearby live ARCs are stunned by the strike's shock wave using the same stun rules as electrical mines.
        StunArcs(_raid.Arcs, _raid.GameData.Mines.ArcStun, origin, _rules.ShockRadius, !_rules.Impact.Area.Occluded, now);

        if (strike.LeavesFossil && _fossil is { } item)
        {
            _raid.Pickups.Place(new ContainerItem(item, Guid.NewGuid(), 1, 1) { Source = ItemSource.PickupEnvironment }, strike.Place, default,
                world + _rules.FossilSeconds, _rules.FossilGlow);
        }
    }

    /// <summary>Stuns every live ARC within the shock radius of a lightning strike.</summary>
    /// <param name="arcs">The raid's ARCs.</param>
    /// <param name="stun">How long and how strongly electrical shocks stun ARCs.</param>
    /// <param name="origin">Where the strike's shock starts, in world centimetres.</param>
    /// <param name="shockRadius">How far the shock reaches, in centimetres.</param>
    /// <param name="throughWalls">Whether the shock reaches through walls.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    internal static void StunArcs(WorldArcs arcs, ArcStunRules stun, Vector3D origin, double shockRadius, bool throughWalls, double now)
    {
        if (stun.Seconds <= 0 || arcs.Around(origin, shockRadius, throughWalls) is not { Arcs.Count: > 0 } reach)
        {
            return;
        }

        foreach (ReachedArc reached in reach.Arcs)
        {
            _ = arcs.Stun(arcs.All[reached.Index], now + stun.Seconds, stun.Thrust);
        }
    }

    private RaidPlayer? Hit(ulong target) => _raid.Players.FirstOrDefault(player =>
        player is { Left: false, Departed: false, Vanished: false } && _raid.State.FindPlayer(player.Id) is { } world && world.AiTarget == target);

    // The players who are up and whose movement is known; one who vanished is spared.
    private List<LightningTarget> Targets()
    {
        double world = _raid.WorldSeconds(_raid.Clock());
        List<LightningTarget> targets = [];
        foreach (RaidPlayer player in _raid.Players)
        {
            if (player is not { Left: false, Departed: false, Vanished: false, SpawnedAt: { } spawnedAt, Vitals.Status: PlayerStateStatus.Alive, Motion: { } moved })
            {
                continue;
            }

            PawnMotion motion = moved.Motion;
            bool indoors = _indoors.IsIndoors(IndoorSpaces.BodyOf(motion.Position, motion.Character?.OnCrouchedCapsule ?? false));
            targets.Add(new LightningTarget(player.Id, player.Party.Count > 0 ? player.Party[0] : player.Id, motion.Position, motion.Velocity, motion.Yaw ?? 0,
                world - _raid.WorldSeconds(spawnedAt), indoors, Respite(player, moved)));
        }

        return targets;
    }

    // What the player is doing gives them a moment more to get away.
    private double Respite(RaidPlayer player, PlayerMotion moved)
    {
        CharacterStance? stance = moved.Motion.Character?.Stance;
        return moved.Interaction?.Event switch
        {
            LastInteractionEvent.Restaged => _rules.LongRespiteSeconds,
            LastInteractionEvent.Started => _rules.RespiteSeconds,
            _ when moved.Motion.Character?.Vaulting == true || stance == CharacterStance.Ladder => _rules.LongRespiteSeconds,
            _ when player.StaminaLeft?.Stamina <= LowStamina || player.Vitals.Health < LowHealth * player.Vitals.MaxHealth || stance == CharacterStance.Uncontrolled
                => _rules.ShortRespiteSeconds,
            _ => 0,
        };
    }
}
