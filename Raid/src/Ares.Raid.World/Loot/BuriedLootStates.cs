using System.Diagnostics.CodeAnalysis;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Loot;

/// <summary>The digging of a buried container as clients see it.</summary>
/// <param name="State">State of the interaction that digs it up.</param>
/// <param name="HoldStartsAt">Server time the hold starts, while somebody digs.</param>
/// <param name="KeptSeconds">Seconds of the hold done before.</param>
/// <param name="Dug">Whether it is dug up.</param>
public readonly record struct DigView(CurrentInteractionState State, double? HoldStartsAt, double KeptSeconds, bool Dug)
{
    /// <summary>One nobody has found yet, as a client has it before it hears of it.</summary>
    public static DigView Unknown { get; } = new(CurrentInteractionState.Disabled, null, 0, false);
}

/// <summary>
/// The raid's containers that lie buried until a raider digs them up. A raider can dig up what their metal detector found, one at
/// a time, and goes on where the last one stopped. Used on the game loop only.
/// </summary>
/// <param name="catalog">The raid's containers.</param>
/// <param name="states">What the containers hold, which tells every client's copy of a change.</param>
public sealed class BuriedLootStates(LootCatalog catalog, LootStates states)
{
    private readonly Dictionary<int, Dig> _digs = [];
    private readonly Queue<(LootContainer Container, long Digger)> _dug = new();

    /// <summary>Containers dug up so far.</summary>
    public int DugUp { get; private set; }

    /// <summary>Whether a container still lies buried.</summary>
    /// <param name="container">The container.</param>
    /// <returns>False for one that never was.</returns>
    public bool IsBuried(LootContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        return container.Buried is not null && !(_digs.TryGetValue(container.Index, out Dig? dig) && dig.Dug);
    }

    /// <summary>What a metal detector finds from a place: the nearest container that is still buried.</summary>
    /// <param name="detector">The detector.</param>
    /// <param name="feet">Where the raider stands.</param>
    /// <param name="yaw">Where they look, in radians.</param>
    /// <returns>The find.</returns>
    /// <remarks>The game does not say how the signal grows between the two ranges: evenly is a guess.</remarks>
    public Detection Detect(MetalDetector detector, Vector3D feet, double yaw)
    {
        ArgumentNullException.ThrowIfNull(detector);
        (LootContainer? nearest, double away) = (null, detector.FarRange);
        foreach (LootContainer container in catalog.Buried)
        {
            double distance = Math.Sqrt(Square(container.Location.X - feet.X) + Square(container.Location.Y - feet.Y) + Square(container.Location.Z - feet.Z));
            if (distance < away && IsBuried(container))
            {
                (nearest, away) = (container, distance);
            }
        }

        if (nearest is null)
        {
            return default;
        }

        double turn = Math.IEEERemainder(Math.Atan2(nearest.Location.Y - feet.Y, nearest.Location.X - feet.X) - yaw, 2 * Math.PI);
        double amount = away <= detector.NearRange ? 1 : (detector.FarRange - away) / (detector.FarRange - detector.NearRange);
        return new Detection(amount, 1 - (Math.Abs(turn) / Math.PI), nearest.Index);

        static double Square(double value) => value * value;
    }

    /// <summary>A raider found a container, and can dig it up from now on.</summary>
    /// <param name="index">Container index.</param>
    /// <param name="player">Their user id.</param>
    public void Find(int index, long player)
    {
        if (!IsBuried(catalog.Containers[index]))
        {
            return;
        }

        Dig dig = Of(index);
        if (dig.Finders.Add(player) && dig.Finders.Count == 1)
        {
            states.Changed(index);
        }
    }

    /// <summary>The buried containers a raider found.</summary>
    /// <param name="player">Their user id.</param>
    /// <returns>Their indexes.</returns>
    public IEnumerable<int> FoundBy(long player) => _digs.Where(entry => !entry.Value.Dug && entry.Value.Finders.Contains(player)).Select(entry => entry.Key);

    /// <summary>Whether a raider found a container that is still buried.</summary>
    /// <param name="index">Container index.</param>
    /// <param name="player">Their user id.</param>
    /// <returns>Whether they can dig it up.</returns>
    public bool MayDig(int index, long player) => _digs.TryGetValue(index, out Dig? dig) && !dig.Dug && dig.Finders.Contains(player);

    /// <summary>A raider starts to dig.</summary>
    /// <param name="index">Container index.</param>
    /// <param name="player">Their user id.</param>
    /// <param name="holdStartsAt">Server time the hold starts.</param>
    /// <returns>False when they have not found it, or somebody else digs.</returns>
    public bool TryDig(int index, long player, double holdStartsAt)
    {
        if (!MayDig(index, player) || _digs[index].Hold is not null)
        {
            return false;
        }

        _digs[index].Hold = (player, holdStartsAt);
        states.Changed(index);
        return true;
    }

    /// <summary>Whether a raider digs at a container.</summary>
    /// <param name="index">Container index.</param>
    /// <param name="player">Their user id.</param>
    /// <returns>False once it is dug up.</returns>
    public bool Digs(int index, long player) => _digs.TryGetValue(index, out Dig? dig) && dig.Hold?.Player == player;

    /// <summary>What is left of the hold that digs a container up.</summary>
    /// <param name="index">Container index.</param>
    /// <returns>The interaction, always with a bit of a hold.</returns>
    public BunkerInteraction Digging(int index)
    {
        const double LeastSeconds = 0.05;
        BuriedContainer buried = catalog.Containers[index].Buried ?? throw new ArgumentException("The container is not a buried one", nameof(index));
        return buried.Dig with { HoldSeconds = Math.Max(LeastSeconds, buried.Dig.HoldSeconds - (_digs.TryGetValue(index, out Dig? dig) ? dig.KeptSeconds : 0)) };
    }

    /// <summary>A raider stops digging before they are through, wherever they do. What they did is kept.</summary>
    /// <param name="player">Their user id.</param>
    /// <param name="world">Server time.</param>
    public void ReleaseAll(long player, double world)
    {
        foreach (int index in _digs.Where(entry => entry.Value.Hold?.Player == player).Select(entry => entry.Key).ToArray())
        {
            LetGo(index, player, world);
        }
    }

    /// <summary>Ends the holds that are over: their containers come up.</summary>
    /// <param name="world">Server time.</param>
    public void Advance(double world)
    {
        foreach ((int index, Dig dig) in _digs)
        {
            if (dig.Hold is not { } hold || world < hold.StartsAt + Digging(index).HoldSeconds)
            {
                continue;
            }

            dig.Dug = true;
            dig.Hold = null;
            dig.KeptSeconds = 0;
            DugUp++;
            _dug.Enqueue((catalog.Containers[index], hold.Player));
            states.Changed(index);
        }
    }

    /// <summary>Takes a container that was dug up since the last call, the oldest first.</summary>
    /// <param name="container">The container.</param>
    /// <param name="digger">User id of the raider who dug it up.</param>
    /// <returns>Whether there was one.</returns>
    public bool TryTakeDug([NotNullWhen(true)] out LootContainer? container, out long digger)
    {
        bool any = _dug.TryDequeue(out (LootContainer Container, long Digger) dug);
        (container, digger) = dug;
        return any;
    }

    /// <summary>
    /// What a client shows of a container that is or was buried: nobody can search it before it is dug up, nor afterwards when it
    /// only gave one item.
    /// </summary>
    /// <param name="container">The container.</param>
    /// <param name="view">What the client would show of it otherwise.</param>
    /// <returns>What it shows.</returns>
    public LootView Show(LootContainer container, LootView view)
    {
        ArgumentNullException.ThrowIfNull(container);
        if (container.Buried is null)
        {
            return view;
        }

        Dig? dig = _digs.GetValueOrDefault(container.Index);
        DigView shown = dig is null ? DigView.Unknown : new DigView(dig switch
        {
            { Dug: true } => CurrentInteractionState.SuccessDisabled,
            { Hold: not null } => CurrentInteractionState.Ongoing,
            _ => CurrentInteractionState.Idle,
        }, dig.Hold?.StartsAt, dig.KeptSeconds, dig.Dug);
        return shown.Dug && !container.GivesOneItem ? view with { Dig = shown } : view with { State = CurrentInteractionState.Disabled, Dig = shown };
    }

    private void LetGo(int index, long player, double world)
    {
        if (!_digs.TryGetValue(index, out Dig? dig) || dig.Hold is not { } hold || hold.Player != player)
        {
            return;
        }

        dig.Hold = null;
        if (catalog.Containers[index].Buried is { KeepsProgress: true })
        {
            dig.KeptSeconds += Math.Max(0, world - hold.StartsAt);
        }

        states.Changed(index);
    }

    private Dig Of(int index)
    {
        if (!_digs.TryGetValue(index, out Dig? dig))
        {
            _digs[index] = dig = new Dig();
        }

        return dig;
    }

    // What raiders did to a buried container; there is none before somebody found it.
    private sealed class Dig
    {
        public HashSet<long> Finders { get; } = [];

        public (long Player, double StartsAt)? Hold { get; set; }

        public double KeptSeconds { get; set; }

        public bool Dug { get; set; }
    }
}
