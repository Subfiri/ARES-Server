using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using static Ares.Raid.World.Inventory.SimulationUnits;

namespace Ares.Raid.World.Inventory;

/// <summary>One application of a spray that heals.</summary>
/// <param name="Spray">The spray.</param>
/// <param name="OnSelf">Whether it heals the raider who holds it (its primary use).</param>
/// <param name="Ahead">Whether it heals those in front of them (its secondary use).</param>
public readonly record struct SprayApplication(HealthSprayDefinition Spray, bool OnSelf, bool Ahead);

/// <summary>
/// A spray in hand (<c>UBaseSprayItem</c>): one that heals, or one that burns, which has a primary use only. Its uses run for as long as
/// their controls are held, also both at once, and share one timer: an application comes with the first frame of a use and then once per
/// period, and starting anew does not bring it earlier. Each use wears the spray. An empty one ends its uses and stays in the inventory,
/// where it does not start again.
/// </summary>
public sealed partial class RaidWeapons
{
    // Durability below this is none: the wear of many frames does not add up to exactly what the item had.
    private const double NoDurability = 1e-9;

    private readonly List<SprayApplication> _sprays = [];
    private readonly List<FlameSprayDefinition> _flames = [];
    private uint _sprayedUntil;
    private uint _nextSpray;
    private uint _sprayWornAt;
    private double _sprayWear;

    /// <summary>Whether a spray that burns is in use.</summary>
    public bool SpraysFlames => _using is { } node && UseOf(node) is { Flame: not null };

    /// <summary>The applications of a spray that heals since the last call, oldest first.</summary>
    /// <returns>The applications.</returns>
    public IReadOnlyList<SprayApplication> TakeSprays() => Taken(_sprays);

    /// <summary>The applications of a spray that burns since the last call, oldest first.</summary>
    /// <returns>The spray of each application.</returns>
    public IReadOnlyList<FlameSprayDefinition> TakeFlames() => Taken(_flames);

    private static T[] Taken<T>(List<T> applications)
    {
        if (applications.Count == 0)
        {
            return [];
        }

        T[] taken = [.. applications];
        applications.Clear();
        return taken;
    }

    /// <summary>The frames of the spray in use up to an input frame, those the client skipped included.</summary>
    private void Spray(uint frame)
    {
        if ((_using ?? _usingSecondary) is not { } node || UseOf(node) is not { SprayPace: { } pace } item)
        {
            return;
        }

        (bool primary, bool secondary) = (_using is not null, _usingSecondary is not null);
        uint started = Math.Min(_using?.Uses[^1].Start ?? frame, _usingSecondary?.SecondaryUses[^1].Start ?? frame);
        if (started > _sprayedUntil)
        {
            _sprayedUntil = started - 1;
            _sprayWornAt = started;
        }

        double wear = ((primary ? pace.Wear : 0) + (secondary ? pace.SecondaryWear : 0)) * PawnBlackboard.TickSeconds;
        double left = Belt(node.Item)?.Durability ?? 0;
        for (uint at = Math.Max(_sprayedUntil + 1, frame - Math.Min(frame, MostSkippedFrames)); at <= frame; at++)
        {
            _sprayedUntil = at;
            if (at >= _nextSpray)
            {
                Release(item, primary, secondary);
                _nextSpray = at + Math.Max(1, Frames(pace.Period));
            }

            _sprayWear += wear;
            if (left - inventory.DurabilityLost(_sprayWear) > NoDurability)
            {
                continue;
            }

            Empty(node, frame);
            return;
        }

        if (frame < _sprayWornAt + Frames(WearStepSeconds))
        {
            return;
        }

        WearSpray(node.Item, frame);
        Version++;
    }

    // One application of the spray, by its uses that run.
    private void Release(HandItemUse item, bool primary, bool secondary)
    {
        if (item.Spray is { } heals)
        {
            _sprays.Add(new SprayApplication(heals, primary, secondary));
        }
        else if (item.Flame is { } burns)
        {
            _flames.Add(burns);
        }
    }

    // Nothing is left: what was too little to count goes as well, and both uses end.
    private void Empty(ItemNode node, uint frame)
    {
        _sprayWear += NoDurability;
        WearSpray(node.Item, frame);
        if (_using is { } primary)
        {
            End(primary, primary.Uses[^1], frame, ItemEndUseReason.Cancelled, timed: false);
        }

        if (_usingSecondary is { } secondary)
        {
            EndSecondary(secondary, frame);
        }
    }

    // One of the uses of an item ended on a frame: a spray takes the wear it still owes.
    private void StopSpraying(ItemNode node, uint frame)
    {
        if (UseOf(node) is { SprayPace: not null })
        {
            WearSpray(node.Item, frame);
        }
    }

    private void WearSpray(Guid item, uint frame)
    {
        inventory.WearCarriedItem(item, _sprayWear);
        _sprayWear = 0;
        _sprayWornAt = frame;
    }
}
