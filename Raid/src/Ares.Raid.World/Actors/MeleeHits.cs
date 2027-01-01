using System.Globalization;
using Ares.Common.Game.Players;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>How a character stands while its attack hits.</summary>
/// <param name="Feet">Where its feet are, in world centimetres.</param>
/// <param name="Low">Whether it crouches or slides.</param>
/// <param name="Yaw">The heading of its aim, in radians.</param>
/// <param name="Pitch">The pitch of its aim, in radians, positive up.</param>
public readonly record struct MeleePose(Vector3D Feet, bool Low, double Yaw, double Pitch)
{
    /// <summary>The character's centre.</summary>
    public Vector3D Middle => Feet with { Z = Feet.Z + Centre(Low) };

    /// <summary>Height of a character's centre above its feet, in centimetres.</summary>
    /// <param name="low">Whether it crouches or slides.</param>
    /// <returns>The height.</returns>
    public static double Centre(bool low) => low ? GroundContactParameters.CrouchedHalfHeight : PlayerStartCapsule.Group.HalfHeight;
}

/// <summary>
/// The hits of the players' melee attacks. Clients report none, so the raid moves the sphere that hits along the attack
/// itself: each ARC, each other player, each wall of ice and each shield and weak point aboard the Frigate it touches takes the
/// attack's damage once per attack, unless the world stands between them and the attacker. The bash of a gun hits only the first
/// of them, and so does a ram, which does no damage and passes over the ice, the shields and the weak points.
/// </summary>
/// <param name="raid">The raid.</param>
public sealed class MeleeHits(RaidWorld raid)
{
    // What each player's latest attack has hit so far.
    private readonly Dictionary<long, (long StartedAt, HashSet<(int? Arc, ulong Player, int? Wall, int? Shield, int? WeakPoint)> Struck)> _attacks = [];

    /// <summary>One tick of a player's attack hits what it touches.</summary>
    /// <param name="player">The attacker.</param>
    /// <param name="stroke">The tick of the attack.</param>
    /// <param name="pose">How they stand.</param>
    public void Land(RaidPlayer player, MeleeStroke stroke, MeleePose pose)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (!_attacks.TryGetValue(player.Id, out (long StartedAt, HashSet<(int? Arc, ulong Player, int? Wall, int? Shield, int? WeakPoint)> Struck) attack)
            || attack.StartedAt != stroke.StartedAt)
        {
            _attacks[player.Id] = attack = (stroke.StartedAt, []);
        }

        // The attack follows the aim as far up and down as it allows.
        MeleeAttackDefinition definition = stroke.Attack;
        Rotator aim = new(Math.Clamp(double.RadiansToDegrees(pose.Pitch), definition.MinimumPitch, definition.MaximumPitch), double.RadiansToDegrees(pose.Yaw), 0);
        Double3 pivot = new(0, 0, MeleeAttackDefaults.PivotHeight);
        Double3 centre = Double3.From(pose.Feet) + pivot;
        Vector3D from = (centre + Double3.From(aim.Rotate((Double3.From(stroke.From) - pivot).ToVector3D()))).ToVector3D();
        Vector3D to = (centre + Double3.From(aim.Rotate((Double3.From(stroke.To) - pivot).ToVector3D()))).ToVector3D();

        RoundShooter attacker = Attacker(player, pose);
        foreach (Touch touch in Touches(attacker.Target, pose.Middle, from, to, definition.DamageRadius)
            .Where(touch => attack.Struck.Add((touch.Arc, touch.Player, touch.Wall, touch.Shield, touch.WeakPoint))).ToArray())
        {
            Strike(player, attacker, definition, touch);
        }
    }

    /// <summary>One tick of the bash of a player's gun hits the first thing in its way.</summary>
    /// <param name="player">The attacker.</param>
    /// <param name="bash">The tick of the bash.</param>
    /// <param name="pose">How they stand.</param>
    /// <returns>Whether it hit something.</returns>
    public bool Bash(RaidPlayer player, BashStroke bash, MeleePose pose)
    {
        ArgumentNullException.ThrowIfNull(player);
        Double3 from = Double3.From(pose.Middle) + new Double3(0, 0, WeaponBashProtocol.OriginHeight);
        Vector3D to = (from + (Double3.From(bash.Direction) * WeaponBashProtocol.Reach)).ToVector3D();
        RoundShooter attacker = Attacker(player, pose);
        if (Touches(attacker.Target, pose.Middle, from.ToVector3D(), to, bash.Attack.DamageRadius).MinBy(touch => touch.Distance) is not { } first)
        {
            return false;
        }

        Strike(player, attacker, bash.Attack, first);
        return true;
    }

    /// <summary>One tick of a player's ram finds the first thing in its way.</summary>
    /// <param name="player">The player who rams.</param>
    /// <param name="sweep">Where the tick looks.</param>
    /// <returns>What the ram reaches on this tick, or null.</returns>
    public RamImpact? Rammed(RaidPlayer player, RamSweep sweep)
    {
        ArgumentNullException.ThrowIfNull(player);
        ulong self = raid.State.FindPlayer(player.Id)?.AiTarget ?? 0;
        return Touches(self, null, sweep.From, sweep.To, RamParameters.SweepRadius).MinBy(touch => touch.Distance) is { } first && sweep.Reaches(first.Impact)
            ? new RamImpact(first.Arc, first.Player, first.Impact, sweep.Push(first.Normal))
            : null;
    }

    private RoundShooter Attacker(RaidPlayer player, MeleePose pose)
    {
        WorldPlayer? world = raid.State.FindPlayer(player.Id);
        return new RoundShooter(player.Id, checked((uint)(world?.Pawn ?? 0)), world?.AiTarget ?? 0, pose.Feet, player.Vanished);
    }

    // Every ARC and other player a sphere touches on its way; given a point to look from, only those the attacker can see, and
    // the walls of ice, and the shields and weak points aboard the Frigate.
    private IEnumerable<Touch> Touches(ulong attacker, Vector3D? eye, Vector3D from, Vector3D to, double radius)
    {
        foreach (ArcBlastBody body in raid.Arcs.Bodies.ToArray())
        {
            if ((body.Hull is { } hull ? MeetPart(hull) : Meet(body.Centre, body.Radius, body.Radius)) is { } touch)
            {
                yield return touch with { Arc = body.Index };
            }
        }

        PlayerStartCapsule standing = PlayerStartCapsule.Group;
        foreach (ArcSensedPlayer target in raid.SensedPlayers())
        {
            double halfHeight = ArcBlast.HalfHeight(standing, target);
            if (target.Target != attacker && target.Status is PlayerStateStatus.Alive or PlayerStateStatus.Dbno
                && Meet(target.Location with { Z = target.Location.Z + halfHeight }, standing.Radius, halfHeight) is { } touch)
            {
                yield return touch with { Player = target.Target, HeightFraction = (touch.Impact.Z - target.Location.Z) / (2 * halfHeight) };
            }
        }

        foreach ((int wall, IReadOnlyList<int> bodies) in eye is null ? [] : raid.StandingWalls())
        {
            if (raid.Collision!.SweepSphere(bodies, from, to, radius) is { } met && Sees(eye!.Value, Double3.From(met.Point), bodies))
            {
                yield return new Touch(met.Point, Double3.From(met.Normal).ToVector3D(), met.Distance) { Wall = wall };
            }
        }

        foreach ((int shield, IReadOnlyList<int> bodies) in eye is null ? [] : raid.StandingShields(from, (Double3.From(to) - Double3.From(from)).Length() + radius))
        {
            if (raid.Collision!.SweepSphere(bodies, from, to, radius) is { } met && Sees(eye!.Value, Double3.From(met.Point), bodies))
            {
                yield return new Touch(met.Point, Double3.From(met.Normal).ToVector3D(), met.Distance) { Shield = shield };
            }
        }

        foreach ((int point, IReadOnlyList<int> bodies) in eye is null ? [] : raid.WeakPointsTouched(from, to, radius))
        {
            if (raid.Collision!.SweepSphere(bodies, from, to, radius) is { } met && Sees(eye!.Value, Double3.From(met.Point), bodies))
            {
                yield return new Touch(met.Point, Double3.From(met.Normal).ToVector3D(), met.Distance) { WeakPoint = point };
            }
        }

        yield break;

        // Where the sphere meets a part of an ARC; null when it does not, or when the attacker cannot see it.
        Touch? MeetPart(ArcHull hull)
        {
            if (hull.Meet(from, to, radius) is not { } part)
            {
                return null;
            }

            Double3 impact = part.Point - (part.Normal * radius);
            return eye is null || Sees(eye.Value, impact, [])
                ? new Touch(impact.ToVector3D(), part.Normal.ToVector3D(), (part.Point - Double3.From(from)).Length()) { ArcPart = part.PartId }
                : null;
        }

        // Where the sphere meets an upright capsule; null when it does not, or when the attacker cannot see it.
        Touch? Meet(Vector3D middle, double ownRadius, double halfHeight)
        {
            if (ArcGunnery.CapsuleEntry(from, to, middle, ownRadius + radius, halfHeight + radius) is not { } entry)
            {
                return null;
            }

            double axis = Math.Max(halfHeight - ownRadius, 0);
            Double3 inside = Double3.From(middle) with { Z = Math.Clamp(entry.Point.Z, middle.Z - axis, middle.Z + axis) };
            Double3 impact = inside + (Double3.From(entry.Normal) * Math.Min(ownRadius, (Double3.From(entry.Point) - inside).Length()));
            return eye is null || Sees(eye.Value, impact, [])
                ? new Touch(impact.ToVector3D(), entry.Normal, (Double3.From(entry.Point) - Double3.From(from)).Length())
                : null;
        }

        // Nothing is in between but the placed bodies of what is hit itself.
        bool Sees(Vector3D eyes, Double3 impact, IReadOnlyList<int> own)
        {
            Double3 sight = impact - Double3.From(eyes);
            double length = sight.Length();
            return !(length > 0)
                || raid.Collision?.Raycast(eyes, sight.Normalized().ToVector3(), length, MeleeAttackDefaults.SightTraceChannel, CollisionComplexity.Simple) is not { } seen
                || (seen.Kind == CollisionHitKind.Placement && own.Contains(seen.Index));
        }
    }

    // Deals an attack's damage to what it touches.
    private void Strike(RaidPlayer player, RoundShooter attacker, MeleeAttackDefinition attack, Touch touch)
    {
        // Several items share the class of a gun, so a bash does not tell which one it is.
        ItemDefinition tool = raid.GameData.Data.Names.RaiderTool;
        string? item = attack.ItemClass == tool.ItemClass ? tool.TechnicalName : null;
        if (touch.Arc is { } arc)
        {
            raid.Arcs.Strike(arc, attack.Damage, player.Skills, touch.Impact, attacker, raid.Clock(), item, touch.ArcPart);
            return;
        }

        if (touch.Wall is { } wall)
        {
            _ = raid.IceBlockers!.Hurt(wall, ArcDamageType.Melee, attack.Damage, raid.WorldSeconds(raid.Clock()));
            return;
        }

        if (touch.Shield is { } shield)
        {
            raid.StrikeShield(shield, attack.Damage, touch.Impact);
            return;
        }

        if (touch.WeakPoint is { } point)
        {
            raid.HurtShipWeakPoint(point, attack.Damage, raid.WorldSeconds(raid.Clock()));
            return;
        }

        RaidPlayer? victim = raid.Players.FirstOrDefault(candidate => raid.State.FindPlayer(candidate.Id)?.AiTarget == touch.Player);
        if (victim is null)
        {
            return;
        }

        PlayerHit hit = raid.GameData.PlayerHitZones.CapsuleHit(ArcDamageType.Melee, attack.Damage, Math.Clamp(touch.HeightFraction, 0, 1));
        PlayerHitSource shown = new(attacker.Pawn, null, null, attacker.Location, touch.Impact, touch.Normal, raid.GameData.Data.Names.MeleeDamageTag) { Item = item };
        string name = attack.Tag.Length > 0 ? attack.Tag : "bash";
        raid.PlayerDamage.Apply(victim, hit, string.Create(CultureInfo.InvariantCulture, $"player {attacker.Id} ({name})"), shown, attacker: attacker.Id);
    }

    // Something an attack touches: an ARC, a wall of ice, a shield or a weak point by its index or a player by its target id, where,
    // how far along the attack, and how high on the player.
    private sealed record Touch(Vector3D Impact, Vector3D Normal, double Distance)
    {
        public int? Arc { get; init; }

        public int? ArcPart { get; init; }

        public ulong Player { get; init; }

        public int? Wall { get; init; }

        public int? Shield { get; init; }

        public int? WeakPoint { get; init; }

        public double HeightFraction { get; init; }
    }
}
