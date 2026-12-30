using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>What a placed barricade does now.</summary>
public enum BarricadePhase
{
    /// <summary>It stands where it was put up.</summary>
    Standing,

    /// <summary>It has no health left and is about to fall apart.</summary>
    Breaking,

    /// <summary>It fell apart.</summary>
    Broken,

    /// <summary>It was taken away to make room for a newer one.</summary>
    Removed,

    /// <summary>A raider dismantled it, and it folded up.</summary>
    Dismantled,
}

/// <summary>A raider at the interaction that dismantles a barricade.</summary>
/// <param name="Player">User id of the raider.</param>
/// <param name="PressedAt">Raid world time of their press.</param>
public readonly record struct BarricadeHold(long Player, double PressedAt);

/// <summary>A barricade that folds up, because a raider held its interaction to the end.</summary>
/// <param name="By">User id of the raider.</param>
/// <param name="Since">Raid world time the hold ended.</param>
public readonly record struct BarricadeFolding(long By, double Since);

/// <summary>A barricade placed in the raid.</summary>
/// <param name="Index">Its index among the raid's barricades.</param>
/// <param name="Barricade">What it is.</param>
/// <param name="Owner">Who put it up, as they were then.</param>
/// <param name="Location">Where it stands, in world centimetres.</param>
/// <param name="Rotation">How it stands.</param>
/// <param name="PlacedAt">Raid world time it was put up.</param>
/// <param name="Health">Damage it still takes before it breaks.</param>
public sealed record RaidBarricade(
    int Index,
    BarricadeDefinition Barricade,
    RoundShooter Owner,
    Vector3D Location,
    Rotator Rotation,
    double PlacedAt,
    double Health)
{
    /// <summary>What it does now.</summary>
    public BarricadePhase Phase { get; init; }

    /// <summary>Raid world time its phase began.</summary>
    public double Since { get; init; } = PlacedAt;

    /// <summary>Its placed bodies in the raid's collision; empty once it is gone.</summary>
    public IReadOnlyList<int> Bodies { get; init; } = [];

    /// <summary>Whether it has unfolded since it was put up, so that raiders can dismantle it.</summary>
    public bool Unfolded { get; init; }

    /// <summary>The raider who is dismantling it now, or null.</summary>
    public BarricadeHold? Hold { get; init; }

    /// <summary>Set once a raider dismantled it. It still stands, and can break, until it has folded up.</summary>
    public BarricadeFolding? Folding { get; init; }

    /// <summary>State of the interaction that dismantles it.</summary>
    public CurrentInteractionState Interaction => Folding is not null ? CurrentInteractionState.SuccessDisabled
        : !Stands || !Unfolded ? CurrentInteractionState.Disabled
        : Hold is not null ? CurrentInteractionState.Ongoing
        : CurrentInteractionState.Idle;

    /// <summary>Whether it can be hurt.</summary>
    public bool Stands => Phase == BarricadePhase.Standing;

    /// <summary>Whether it is gone.</summary>
    public bool Gone => Phase is BarricadePhase.Broken or BarricadePhase.Removed or BarricadePhase.Dismantled;
}

/// <summary>The barricades raiders put up in a raid. Each is in the way of everything while it stands. Used on the game loop only.</summary>
/// <param name="collision">The raid's collision, or null for a raid without any.</param>
/// <param name="most">Most of them that stand at once; one more takes the oldest away.</param>
/// <param name="friends">Whether a raider is on the side of a barricade's owner: the owner or their squad.</param>
public sealed class WorldBarricades(CollisionWorld? collision, int most, Func<long, long, bool> friends)
{
    private readonly List<RaidBarricade> _barricades = [];
    private readonly List<int> _live = [];

    /// <summary>Every barricade of the raid by index, including those that are gone.</summary>
    public IReadOnlyList<RaidBarricade> All => _barricades;

    /// <summary>Those that are not gone, oldest first.</summary>
    public IEnumerable<RaidBarricade> Live => _live.Select(index => _barricades[index]);

    /// <summary>A raider put a barricade up.</summary>
    /// <param name="owner">The raider.</param>
    /// <param name="definition">What kind of barricade it is.</param>
    /// <param name="place">Where it stands and how it faces.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>The placed barricade.</returns>
    public RaidBarricade Place(RoundShooter owner, BarricadeDefinition definition, DeployPlacement place, double world)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(definition);
        if (_live.Count >= most && _live.Count > 0)
        {
            End(_live[0], BarricadePhase.Removed, world);
        }

        RaidBarricade barricade = new(_barricades.Count, definition, owner, place.Location, place.Rotation, world, definition.Health)
        {
            Bodies = collision?.Raise(definition.ActorPackage, place.Location, place.Rotation) ?? [],
        };
        _barricades.Add(barricade);
        _live.Add(barricade.Index);
        return barricade;
    }

    /// <summary>Hurts a barricade.</summary>
    /// <param name="index">Its index.</param>
    /// <param name="damage">The damage.</param>
    /// <param name="shooter">The raider who did it; null for another cause.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether it took the damage.</returns>
    public bool Hurt(int index, double damage, RoundShooter? shooter, double world)
    {
        if (index < 0 || index >= _barricades.Count || !double.IsFinite(damage) || damage <= 0 || _barricades[index] is not { Stands: true } barricade
            || (!barricade.Barricade.FriendlyFire && shooter is not null && friends(barricade.Owner.Id, shooter.Id)))
        {
            return false;
        }

        double left = Math.Max(0, barricade.Health - damage);
        _barricades[index] = left > 0 ? barricade with { Health = left } : barricade with { Health = 0, Phase = BarricadePhase.Breaking, Since = world, Hold = null };
        return true;
    }

    /// <summary>A raider starts to dismantle a barricade. One at a time can.</summary>
    /// <param name="index">Its index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="world">Raid world time of the press.</param>
    /// <returns>Whether they are at it now.</returns>
    public bool Hold(int index, long player, double world)
    {
        if (index < 0 || index >= _barricades.Count || _barricades[index] is not { Interaction: CurrentInteractionState.Idle } barricade)
        {
            return false;
        }

        _barricades[index] = barricade with { Hold = new BarricadeHold(player, world) };
        return true;
    }

    /// <summary>A raider lets go of the barricade they were dismantling: it stands as before, and anybody can start again.</summary>
    /// <param name="player">User id of the raider.</param>
    public void Release(long player)
    {
        foreach (int index in _live.Where(index => _barricades[index].Hold?.Player == player))
        {
            _barricades[index] = _barricades[index] with { Hold = null };
        }
    }

    /// <summary>
    /// Lets those unfold that were put up long enough ago, folds up those a raider held long enough, and lets those fall apart
    /// that broke long enough ago. One that breaks before it has folded up is broken.
    /// </summary>
    /// <param name="world">Raid world time.</param>
    /// <returns>Those that have folded up now, whose items are to lie in their place.</returns>
    public IReadOnlyList<RaidBarricade> Advance(double world)
    {
        List<RaidBarricade> dismantled = [];
        foreach (int index in (int[])[.. _live])
        {
            RaidBarricade barricade = _barricades[index];
            if (barricade.Phase == BarricadePhase.Breaking && world - barricade.Since >= barricade.Barricade.BreakDelay)
            {
                End(index, BarricadePhase.Broken, world);
            }
            else if (barricade.Barricade.Fold is { } fold && Fold(barricade, fold, world))
            {
                dismantled.Add(_barricades[index]);
            }
        }

        return dismantled;
    }

    /// <summary>Takes away those that stand in an area.</summary>
    /// <param name="within">Whether a place is in it.</param>
    /// <param name="world">Raid world time.</param>
    public void Clear(Func<Vector3D, bool> within, double world)
    {
        foreach (int index in (int[])[.. _live.Where(index => within(_barricades[index].Location))])
        {
            End(index, BarricadePhase.Removed, world);
        }
    }

    // Moves the dismantling of a barricade on. True once it has folded up.
    private bool Fold(RaidBarricade barricade, BarricadeFold fold, double world)
    {
        if (barricade.Folding is { } folding)
        {
            if (world - folding.Since < fold.Duration)
            {
                return false;
            }

            End(barricade.Index, BarricadePhase.Dismantled, world);
            return true;
        }

        if (barricade.Hold is { } hold && world >= fold.Interaction.EndsAt(hold.PressedAt))
        {
            _barricades[barricade.Index] = barricade with { Hold = null, Folding = new BarricadeFolding(hold.Player, world) };
        }
        else if (!barricade.Unfolded && world - barricade.PlacedAt >= fold.UsableAfter)
        {
            _barricades[barricade.Index] = barricade with { Unfolded = true };
        }

        return false;
    }

    private void End(int index, BarricadePhase phase, double world)
    {
        RaidBarricade barricade = _barricades[index];
        collision?.Remove(barricade.Bodies);
        _barricades[index] = barricade with { Phase = phase, Since = world, Bodies = [], Hold = null };
        _ = _live.Remove(index);
    }
}
