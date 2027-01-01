using System.Diagnostics.CodeAnalysis;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A mine that came up with buried loot.</summary>
/// <param name="Index">Its index among the raid's.</param>
/// <param name="Location">Where it lies.</param>
/// <param name="Rotation">How it lies.</param>
/// <param name="State">What it does.</param>
/// <param name="Since">Raid world time that began.</param>
/// <param name="Health">Damage it still takes.</param>
public sealed record BuriedMine(int Index, Vector3D Location, Rotator Rotation, StepOnMineState State, double Since, double Health)
{
    /// <summary>The raider who is disarming it now, or null.</summary>
    public TakeBackHold? Hold { get; init; }

    /// <summary>Whether somebody can still disarm it or shoot it.</summary>
    public bool Live => State is StepOnMineState.Armed or StepOnMineState.Triggered;
}

/// <summary>
/// The mines that come up with buried loot. One waits until a raider stands on it, which starts its countdown. It goes off when
/// the countdown ends or as soon as nobody stands on it any more, and does nothing once a raider disarmed or shot it. Used on
/// the game loop only.
/// </summary>
/// <param name="mine">What the mines are, or null without the table: there are none then.</param>
public sealed class BuriedMines(StepOnMine? mine)
{
    /// <summary>How long clients keep a mine that went off or was shot, so that they show its end, in seconds.</summary>
    public const double GoneAfter = 3;

    private readonly List<BuriedMine> _mines = [];
    private readonly Queue<BuriedMine> _blasts = new();

    /// <summary>Every mine of the raid, by index.</summary>
    public IReadOnlyList<BuriedMine> All => _mines;

    /// <summary>What they are, or null when there are none.</summary>
    public StepOnMine? Mine => mine;

    /// <summary>Lays a mine, armed.</summary>
    /// <param name="location">Where.</param>
    /// <param name="rotation">Its rotation.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>The mine, or null when the raid knows of none.</returns>
    public BuriedMine? Lay(Vector3D location, Rotator rotation, double world)
    {
        if (mine is null || !double.IsFinite(world))
        {
            return null;
        }

        BuriedMine laid = new(_mines.Count, location, rotation, StepOnMineState.Armed, world, mine.Health);
        _mines.Add(laid);
        return laid;
    }

    /// <summary>Runs the mines: who stands on one, and which countdowns are over.</summary>
    /// <param name="world">Raid world time.</param>
    /// <param name="visitors">Who is in the raid; asked only while a mine is live.</param>
    public void Advance(double world, Func<IReadOnlyList<MineVisitor>> visitors)
    {
        ArgumentNullException.ThrowIfNull(visitors);
        if (!double.IsFinite(world) || mine is null || !_mines.Exists(laid => laid.Live))
        {
            return;
        }

        MineVisitor[] raiders = [.. visitors().Where(visitor => visitor.Player is not null)];
        foreach (BuriedMine laid in _mines.Where(laid => laid.Live).ToArray())
        {
            bool stoodOn = Array.Exists(raiders, raider => Touches(mine.Touch, laid, raider));
            switch (laid.State)
            {
                case StepOnMineState.Armed when stoodOn:
                    Set(laid, StepOnMineState.Triggered, world);
                    break;
                case StepOnMineState.Triggered when !stoodOn || world >= laid.Since + mine.CountdownSeconds:
                    _blasts.Enqueue(Set(laid, StepOnMineState.Detonated, world));
                    break;
            }
        }
    }

    /// <summary>A raider starts to disarm a mine. One at a time can.</summary>
    /// <param name="index">Its index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="world">Raid world time of the press.</param>
    /// <returns>Whether they are at it now.</returns>
    public bool Hold(int index, long player, double world)
    {
        if (_mines[index] is not { Live: true, Hold: null } laid)
        {
            return false;
        }

        _mines[index] = laid with { Hold = new TakeBackHold(player, world) };
        return true;
    }

    /// <summary>A raider lets go of the mine they were disarming: anybody can start again.</summary>
    /// <param name="player">User id of the raider.</param>
    public void Release(long player)
    {
        foreach (BuriedMine laid in _mines.Where(laid => laid.Hold?.Player == player).ToArray())
        {
            _mines[laid.Index] = laid with { Hold = null };
        }
    }

    /// <summary>A raider disarmed a mine.</summary>
    /// <param name="index">Its index.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>False when it was not live any more.</returns>
    public bool Disarm(int index, double world)
    {
        if (!double.IsFinite(world) || !_mines[index].Live)
        {
            return false;
        }

        Set(_mines[index], StepOnMineState.Disarmed, world);
        return true;
    }

    /// <summary>A bullet hit a mine: enough of them destroy it, without a blast.</summary>
    /// <param name="index">Its index.</param>
    /// <param name="damage">What the bullet does.</param>
    /// <param name="world">Raid world time.</param>
    public void Hit(int index, double damage, double world)
    {
        BuriedMine hit = _mines[index];
        if (!double.IsFinite(world) || !double.IsFinite(damage) || damage <= 0 || !(hit.Live || hit.State == StepOnMineState.Disarmed))
        {
            return;
        }

        BuriedMine hurt = _mines[index] = hit with { Health = Math.Max(0, hit.Health - damage) };
        if (hurt.Health <= 0)
        {
            Set(hurt, StepOnMineState.Destroyed, world);
        }
    }

    /// <summary>Clears all buried mines and pending blasts during world teardown.</summary>
    public void Clear()
    {
        _mines.Clear();
        _blasts.Clear();
    }

    /// <summary>Takes a mine that went off since the last call, the oldest first.</summary>
    /// <param name="blast">The mine.</param>
    /// <returns>Whether there was one.</returns>
    public bool TryTakeBlast([NotNullWhen(true)] out BuriedMine? blast) => _blasts.TryDequeue(out blast);

    /// <summary>Whether clients have a mine: until a moment after it went off or was shot.</summary>
    /// <param name="index">Its index.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>True while they do.</returns>
    public bool Present(int index, double world) =>
        double.IsFinite(world)
        && (_mines[index].State is not (StepOnMineState.Detonated or StepOnMineState.Destroyed) || world < _mines[index].Since + GoneAfter);

    // Two upright capsules, taken as cylinders.
    private static bool Touches(MineTouch touch, BuriedMine laid, MineVisitor raider)
    {
        Vector3D offset = laid.Rotation.Rotate(touch.Center);
        return double.Hypot(raider.Centre.X - laid.Location.X - offset.X, raider.Centre.Y - laid.Location.Y - offset.Y) <= touch.Radius + raider.Radius
            && Math.Abs(raider.Centre.Z - laid.Location.Z - offset.Z) <= touch.HalfHeight + raider.HalfHeight;
    }

    // A countdown that starts does not stop who is disarming the mine; its end does.
    private BuriedMine Set(BuriedMine laid, StepOnMineState state, double world)
    {
        BuriedMine set = laid with { State = state, Since = world };
        return _mines[laid.Index] = set.Live ? set : set with { Hold = null };
    }
}
