using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>What clients are told of an ice wall.</summary>
/// <param name="Health">Its health.</param>
/// <param name="State">What it does.</param>
/// <param name="Collision">What of it is in the way.</param>
/// <param name="Cracks">How little it is cracked: 1 while whole.</param>
/// <param name="Melting">How little it has melted: 1 while whole.</param>
/// <param name="Change">What changed its health last.</param>
public readonly record struct IceBlockerView(
    double Health,
    IceBlockerState State,
    IceBlockerCollision Collision,
    double Cracks,
    double Melting,
    IceBlockerHealthChange Change);

/// <summary>
/// The map's walls of ice in one raid. Bullets and blows crack a wall and fire melts it, each through the wall's resistance to
/// it. With half its health left it only blocks its upper part, and without any it is gone. A while after the last damage it
/// freezes again, a little at a time. Changed on the game loop only.
/// </summary>
/// <remarks>
/// The numbers are the game's. When it uses some of them is not known, so the walls go by what their names say: that each
/// damage starts the wait for the refreezing anew, that a wall that is only damaged refreezes too, that a flash freeze over a
/// wall shortens the wait, and that a wall blocks fully again as soon as it has more than half its health. That fire leaves the
/// cracks as they are, that the first step of the refreezing follows one interval after the wait, and that cracks and melting
/// go back with the health are guesses as well. One that freezes again does not look who stands in the doorway: getting out of the ice is up to the movement of their client.
/// </remarks>
public sealed class IceBlockerStates
{
    // What a rounded sum of steps may miss a moment by, in seconds.
    private const double Tolerance = 1e-6;

    private readonly Wall[] _walls;
    private readonly Func<Vector3D, bool> _inFlashFreeze;
    private readonly List<(int Wall, DoorPartKind Part)> _gone = [];

    /// <summary>The walls of a raid, all of them whole.</summary>
    /// <param name="walls">The map's walls.</param>
    /// <param name="inFlashFreeze">Whether there is a flash freeze over a place now; null in a raid without any.</param>
    public IceBlockerStates(ImmutableArray<IceBlocker> walls, Func<Vector3D, bool>? inFlashFreeze = null)
    {
        _walls = [.. walls.Select(static design => new Wall(design))];
        _inFlashFreeze = inFlashFreeze ?? (static _ => false);
    }

    /// <summary>Number of walls.</summary>
    public int Count => _walls.Length;

    /// <summary>What the map says about a wall.</summary>
    /// <param name="wall">Its index.</param>
    /// <returns>The wall.</returns>
    public IceBlocker Design(int wall) => _walls[wall].Design;

    /// <summary>What clients are told of a wall now.</summary>
    /// <param name="wall">Its index.</param>
    /// <returns>Its state.</returns>
    public IceBlockerView View(int wall) => _walls[wall].View;

    /// <summary>Damages a wall.</summary>
    /// <param name="wall">Its index.</param>
    /// <param name="type">The type of the damage. The walls resist only some; of any other they take all.</param>
    /// <param name="damage">The damage.</param>
    /// <param name="world">Server world time.</param>
    /// <returns>Whether it took any; false for one that is gone.</returns>
    public bool Hurt(int wall, ArcDamageType type, double damage, double world)
    {
        if (!double.IsFinite(world) || !double.IsFinite(damage))
        {
            return false;
        }

        Wall hurt = _walls[wall];
        IceBlockerView before = hurt.View;
        double taken = damage * (1 - Math.Min(1, Resistance(hurt.Design, type)));
        if (!(taken > 0) || before.Health <= 0)
        {
            return false;
        }

        double health = Math.Max(0, before.Health - taken);
        double share = health / hurt.Design.Health;
        bool melts = type == ArcDamageType.Thermal;
        IceBlockerView after = new(health, IceBlockerState.Damaged, Blocks(share), melts ? before.Cracks : share, melts ? share : before.Melting,
            melts ? IceBlockerHealthChange.Fire : IceBlockerHealthChange.Physical);
        if (health == 0)
        {
            // Clients show a broken wall as melted away, whatever it broke of; one that joins later has to as well.
            after = after with { State = IceBlockerState.Destroyed, Melting = 0 };
            hurt.Burn = null;
        }

        hurt.Frozen = _inFlashFreeze(hurt.Design.Location);
        hurt.HealsAt = world + (hurt.Frozen ? hurt.Design.FlashFreezeRefreezeDelay : hurt.Design.RefreezeDelay);
        Show(wall, after);
        return true;
    }

    /// <summary>Sets a wall on fire, or keeps it burning: another burn leaves the rhythm of its damage as it is.</summary>
    /// <param name="wall">Its index.</param>
    /// <param name="effect">The burn.</param>
    /// <param name="world">Server world time.</param>
    public void Ignite(int wall, BurningEffect effect, double world)
    {
        ArgumentNullException.ThrowIfNull(effect);
        if (!double.IsFinite(world))
        {
            return;
        }

        Wall lit = _walls[wall];
        if (lit.View.Health > 0)
        {
            lit.Burn = new WallBurn(effect, lit.Burn?.NextAt ?? world + effect.Definition.Period, world + (effect.Definition.Duration ?? double.PositiveInfinity));
        }
    }

    /// <summary>The walls burn and freeze on. Call it every tick.</summary>
    /// <param name="world">Server world time.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        for (int wall = 0; wall < _walls.Length; wall++)
        {
            BurnOn(wall, world);
            Refreeze(wall, world);
        }
    }

    /// <summary>The parts of walls that went out of the way since the last call. What rested on them has to fall.</summary>
    /// <returns>The walls, each with the part it no longer blocks with; empty when nothing changed.</returns>
    public IReadOnlyList<(int Wall, DoorPartKind Part)> TakeGone()
    {
        if (_gone.Count == 0)
        {
            return [];
        }

        (int Wall, DoorPartKind Part)[] gone = [.. _gone];
        _gone.Clear();
        return gone;
    }

    private static double Resistance(IceBlocker wall, ArcDamageType type) => type switch
    {
        ArcDamageType.Blunt => wall.BluntResistance,
        ArcDamageType.Melee => wall.MeleeResistance,
        ArcDamageType.Thermal => wall.FireResistance,
        ArcDamageType.ArmorOnly => 1,
        _ => 0,
    };

    private static IceBlockerCollision Blocks(double share) => share > IceBlockerClasses.HalfCollisionHealthThreshold ? IceBlockerCollision.Full
        : share > 0 ? IceBlockerCollision.Half
        : IceBlockerCollision.None;

    private void BurnOn(int wall, double world)
    {
        while (_walls[wall].Burn is { } burn && burn.NextAt <= world + Tolerance)
        {
            if (burn.NextAt > burn.EndsAt + Tolerance)
            {
                _walls[wall].Burn = null;
                return;
            }

            _walls[wall].Burn = burn with { NextAt = burn.NextAt + burn.Effect.Definition.Period };
            _ = Hurt(wall, ArcDamageType.Thermal, burn.Effect.Damage, burn.NextAt);
        }
    }

    private void Refreeze(int wall, double world)
    {
        Wall frozen = _walls[wall];
        if (frozen.View.State == IceBlockerState.Complete)
        {
            return;
        }

        // A flash freeze that comes over a wall that waits already leaves it no more than the shorter wait.
        bool cold = _inFlashFreeze(frozen.Design.Location);
        if (cold && !frozen.Frozen && frozen.View.State != IceBlockerState.Resetting)
        {
            frozen.HealsAt = Math.Min(frozen.HealsAt, world + frozen.Design.FlashFreezeRefreezeDelay);
        }

        frozen.Frozen = cold;
        while (frozen.View.State != IceBlockerState.Complete && frozen.HealsAt <= world + Tolerance)
        {
            // The wait is over: the first step follows after the time between two.
            frozen.HealsAt += frozen.Design.RefreezeInterval;
            Show(wall, frozen.View.State == IceBlockerState.Resetting ? Healed(frozen) : frozen.View with { State = IceBlockerState.Resetting });
        }
    }

    // The ice looks no worse than the health it has back.
    private static IceBlockerView Healed(Wall wall)
    {
        double health = Math.Min(wall.Design.Health, wall.View.Health + wall.Design.RefreezeAmount);
        double share = health / wall.Design.Health;
        return new IceBlockerView(health, share < 1 ? IceBlockerState.Resetting : IceBlockerState.Complete, Blocks(share), Math.Max(wall.View.Cracks, share),
            Math.Max(wall.View.Melting, share), IceBlockerHealthChange.Heal);
    }

    private void Show(int wall, IceBlockerView view)
    {
        IceBlockerCollision before = _walls[wall].View.Collision;
        _walls[wall].View = view;
        if (before != view.Collision && before != IceBlockerCollision.None)
        {
            _gone.Add((wall, before == IceBlockerCollision.Full ? DoorPartKind.WholeIceWall : DoorPartKind.HalfIceWall));
        }
    }

    // A wall in the raid: what it shows, when it heals next, whether there was a flash freeze over it when it was last looked
    // at, and its fire.
    private sealed class Wall(IceBlocker design)
    {
        public IceBlocker Design { get; } = design;

        public IceBlockerView View { get; set; } = new(design.Health, IceBlockerState.Complete, IceBlockerCollision.Full, 1, 1, IceBlockerHealthChange.Heal);

        public double HealsAt { get; set; }

        public bool Frozen { get; set; }

        public WallBurn? Burn { get; set; }
    }

    // A burn: when it next deals its damage and when it ends.
    private sealed record WallBurn(BurningEffect Effect, double NextAt, double EndsAt);
}
