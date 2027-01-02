using Ares.Common.Game.Enemies;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Abilities.Hazards;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Floating;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies;

/// <summary>The ARCs that carry raiders to a ship (<see cref="ArcFerrying"/>): the ship they dock at, how they come, and the raiders they feel.</summary>
public sealed partial class WorldArcs
{
    // The ferries that are not gone or dead, by number in the raid.
    private readonly List<int> _ferries = [];

    // How many places are looked at for the next ferry, what draws them, and when it is due on the raid clock; null until the ship is there.
    private const int FerryDraws = 8;
    private Random? _ferryPlaces;
    private double? _ferryAt;

    /// <summary>The ship ferries dock at; null while the raid has none.</summary>
    public ArcDocks? Docks { get; set; }

    /// <summary>How many ferries live.</summary>
    public int LivingFerries => _ferries.Count;

    /// <summary>What an ARC that docks is up to with its ship; null for any other.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>Its state.</returns>
    public ArcDockingState? DockingOf(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return (_motions[arc.Index].Ground as ArcFerrying)?.Status;
    }

    /// <summary>Has ferries come to the ship, one after another, as long as not too many live. Each comes down from the sky some way off and flies to the ship by itself.</summary>
    /// <param name="arc">The ferry.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="seed">Seed of where they come.</param>
    public void BringFerries(ArcClass arc, double now, int seed)
    {
        ArgumentNullException.ThrowIfNull(arc);
        if (Docks is not { } docks || !_builds.TryGetValue(arc, out ArcBuild? build) || build.Profile.Movement is not ArcFloatingProfile { Ferry.Arrivals: { } arrivals } floating
            || now < (_ferryAt ??= now + arrivals.EverySeconds))
        {
            return;
        }

        _ferryAt = now + arrivals.EverySeconds;
        if (_ferries.Count >= arrivals.Most)
        {
            return;
        }

        _ferryPlaces ??= new Random(seed);
        IReadOnlyList<ArcSensedPlayer> players = Players?.Invoke() ?? [];
        for (int draw = 0; draw < FerryDraws; draw++)
        {
            double way = _ferryPlaces.NextDouble() * Math.Tau;
            Double3 place = docks.Ship + new Double3(Math.Cos(way) * arrivals.Distance, Math.Sin(way) * arrivals.Distance, 0);
            if (Below(place.ToVector3D()) is not { } ground || !Roomy(place = place with { Z = ground + floating.StartHeight }, arrivals, players))
            {
                continue;
            }

            // It faces the ship.
            _ = Spawn(arc, place.ToVector3D(), new Rotator(0, Math.Round((way * 180 / Math.PI) + 180, 1) % 360, 0));
            return;
        }
    }

    // Whether no other ferry is near a place, and nobody is so near that it would come out of nowhere before their eyes.
    private bool Roomy(Double3 place, ArcFerryArrivals arrivals, IReadOnlyList<ArcSensedPlayer> players) =>
        _ferries.TrueForAll(other => (Double3.From(Pose(_arcs[other]).Location) - place).Length() >= arrivals.Apart)
        && players.All(player => (Double3.From(player.Location) - place).Length() >= arrivals.FromPlayers);

    // What the abilities of a new ARC that docks are; none without their game data.
    private IArcAbility[] FerryAbilitiesOf(ArcClass arc, ArcFerrying ferry, ArcCapabilitySequence sequence, ArcFireLog log)
    {
        if (arc.Docking is not { } docking || _builds[arc] is not { Hazards: { } hazards, Profile.Hazards: { } profile })
        {
            return [];
        }

        IArcAbility?[] abilities =
        [
            hazards.Land is { } land ? new ArcFerryRun(land, docking.Land, ferry, ArcFloatWish.Land, sequence, log) : null,
            hazards.Dock is { } dock ? new ArcFerryRun(dock, docking.Dock, ferry, ArcFloatWish.Dock, sequence, log) : null,
            .. hazards.Takeoffs.Select(takeoff => new ArcTakingOff(takeoff, takeoff.Emergency ? docking.EmergencyTakeoff : docking.Takeoff, ferry, null, sequence, log)),
            hazards.Alert is { } alert ? new ArcAlertCalling(alert, docking.Alert, profile.Alert, sequence, log, blind: true) : null,
        ];
        return [.. abilities.OfType<IArcAbility>()];
    }

    // Every ferry learns of the ship, and feels the raiders on it and right beside it: it has no eyes or ears.
    private void AdvanceFerries(double now)
    {
        if (_ferries.Count == 0)
        {
            return;
        }

        AdvanceBreaches(now);
        IReadOnlyList<ArcSensedPlayer> players = Players?.Invoke() ?? [];
        for (int index = _ferries.Count - 1; index >= 0; index--)
        {
            WorldArc arc = _arcs[_ferries[index]];
            ArcMotion motion = _motions[arc.Index];
            if (motion.Ground is not ArcFerrying ferry || arc.Destroyed || IsWreck(arc))
            {
                (motion.Ground as ArcFerrying)?.Release();
                _ferries.RemoveAt(index);
                continue;
            }

            ferry.LearnOf(Docks);
            ArcPose pose = ferry.Pose;
            foreach (ArcSensedPlayer player in players)
            {
                if (player.Status is PlayerStateStatus.Alive or PlayerStateStatus.Dbno && Feels(ferry.Ferry.Touch, pose.Location, player))
                {
                    motion.Senses?.Provoke(player.Target, player.Location, pose, now);
                }
            }
        }
    }

    // Whether a player is right beside an ARC, or stands on it: on something that can move, near enough and not below it.
    private static bool Feels(ArcTouchProfile touch, Vector3D at, ArcSensedPlayer player)
    {
        Double3 way = Double3.From(player.Location) - (Double3.From(at) + (ArcHoverMath.Up * touch.Height));
        double distance = way.Length();
        return distance <= touch.Distance || (player.OnMovingObject && distance <= touch.StandDistance && way.Z >= -touch.Height);
    }
}
