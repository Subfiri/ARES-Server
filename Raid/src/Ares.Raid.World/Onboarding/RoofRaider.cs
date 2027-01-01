using System.Globalization;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Onboarding;

/// <summary>A hit the raider on the roof took.</summary>
/// <param name="Shooter">Network id of the shooter's character.</param>
/// <param name="Damage">The damage of the shot.</param>
/// <param name="From">Where the shot came from, in world centimetres.</param>
/// <param name="Impact">Where it hit, in world centimetres.</param>
/// <param name="Normal">The surface normal there.</param>
public sealed record RoofRaiderHit(ulong Shooter, double Damage, Vector3D From, Vector3D Impact, Vector3D Normal)
{
    /// <summary>The raider's health before it.</summary>
    public double Before { get; init; }

    /// <summary>The raider's health after it; 0 when it killed them.</summary>
    public double After { get; init; }
}

/// <summary>
/// The raider on the roof in a new player's first raid. Walking by or a shot at them wakes them for good, and a moment later they
/// shoot whoever woke them. If they still live after a while, each client plays a scene by itself in which an ARC kills them. They
/// stop shooting as it starts, which is a guess, and any hit during it is their end.
/// </summary>
/// <param name="design">The raider as the map places them.</param>
/// <param name="shotSeconds">Seconds from one shot to the next.</param>
/// <param name="seed">The raid's seed.</param>
public sealed class RoofRaider(RooftopRaider design, double shotSeconds, int seed)
{
    private const int Salt = 0x526F6F66;

    private readonly Random _random = new(seed ^ Salt);
    private readonly List<RoofRaiderHit> _taken = [];
    private double _nextShot;

    /// <summary>The raider as the map places them.</summary>
    public RooftopRaider Design { get; } = design;

    /// <summary>Where their shots come from, in world centimetres.</summary>
    public Vector3D Muzzle => Design.Location with { Z = Design.Location.Z + Design.MuzzleHeight };

    /// <summary>When they woke, by the raid's clock; null while they have noticed nobody.</summary>
    public double? WokenAt { get; private set; }

    /// <summary>User id of the player who woke them, whom they shoot at; 0 while they sleep.</summary>
    public long Target { get; private set; }

    /// <summary>The health they have left.</summary>
    public double Health { get; private set; } = design.Health;

    /// <summary>Whether they are dead, from a shot or from the scene.</summary>
    public bool Dead { get; private set; }

    /// <summary>The shots they fired, as clients count them.</summary>
    public byte Shots { get; private set; }

    /// <summary>How many of them hit the player.</summary>
    public int Landed { get; private set; }

    /// <summary>The hits they took, oldest first.</summary>
    public IReadOnlyList<RoofRaiderHit> Taken => _taken;

    /// <summary>A player walks by or shoots at them. Only the first time counts.</summary>
    /// <param name="player">The player's user id.</param>
    /// <param name="now">Current time in seconds.</param>
    public void Wake(long player, double now)
    {
        if (Dead || WokenAt is not null)
        {
            return;
        }

        (WokenAt, Target, _nextShot) = (now, player, now + Design.FirstShotSeconds);
    }

    /// <summary>Lets the scene kill them once it is over.</summary>
    /// <param name="now">Current time in seconds.</param>
    public void Advance(double now) => Dead |= now >= WokenAt + Design.HelpSeconds + Design.DeathSeconds;

    /// <summary>Whether they would shoot now if they saw their target.</summary>
    /// <param name="now">Current time in seconds.</param>
    /// <returns>True when they would.</returns>
    public bool Ready(double now) => !Dead && WokenAt is not null && now >= _nextShot && !InScene(now);

    /// <summary>They shoot at their target.</summary>
    /// <param name="now">Current time in seconds.</param>
    /// <returns>Whether the shot hits. After a few hits none does any more.</returns>
    public bool Shoot(double now)
    {
        _nextShot = now + shotSeconds;
        Shots++;
        if (Landed >= Design.MostHits || _random.NextDouble() >= Design.Accuracy)
        {
            return false;
        }

        Landed++;
        return true;
    }

    /// <summary>A shot hits them, which also wakes them.</summary>
    /// <param name="player">The shooter's user id.</param>
    /// <param name="hit">The hit.</param>
    /// <param name="now">Current time in seconds.</param>
    public void Hurt(long player, RoofRaiderHit hit, double now)
    {
        ArgumentNullException.ThrowIfNull(hit);
        if (Dead || !(hit.Damage > 0))
        {
            return;
        }

        double left = InScene(now) ? 0 : Math.Max(0, Health - hit.Damage);
        _taken.Add(hit with { Before = Health, After = left });
        Wake(player, now);
        Health = left;
        Dead = left <= 0;
    }

    /// <summary>What they did so far, for the log.</summary>
    /// <returns>The text.</returns>
    public string Describe() => string.Create(CultureInfo.InvariantCulture,
        $"woken={WokenAt?.ToString("0.0", CultureInfo.InvariantCulture) ?? "no"} shots={Shots} landed={Landed} taken={_taken.Count} health={Health:0} dead={Dead}");

    private bool InScene(double now) => now >= WokenAt + Design.HelpSeconds;
}
