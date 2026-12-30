using Ares.Raid.World.Loot;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;
using static Ares.Raid.World.Inventory.SimulationUnits;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// The metal detector in hand. It is on while its control is held: switching it on takes gadget power, and it takes more for as
/// long as it is on, which ends once there is none. It wears both ways, and a worn out one stays off. What it finds comes from
/// the raid (<see cref="ShowDetection"/>).
/// </summary>
public sealed partial class RaidWeapons
{
    // The wear of a gadget that is on goes to the inventory in steps of this many seconds, as each step sends the inventory again.
    private const double WearStepSeconds = 1;

    // How often what a detector shows may change, in seconds: with each change the client takes over the server's character state.
    // That it found something, or nothing any more, shows at once.
    private const double DetectionSeconds = 0.5;

    // The input frame up to which the detector or the descender that is on has worn.
    private uint _wornUntil;
    private (ulong Amount, ulong Angle) _detection;
    private uint _detectionShown;

    /// <summary>The metal detector that is on after the latest applied input, or null.</summary>
    public MetalDetector? DetectorOn => _using is { } node && node.Uses[^1] is { End: null } use ? use.Item.Detector : null;

    /// <summary>Shows what the detector that is on finds.</summary>
    /// <param name="detection">The nearest find.</param>
    public void ShowDetection(Detection detection)
    {
        // Rounded down: the last step says that it can be dug up.
        (ulong Amount, ulong Angle) found = DetectorOn is null ? default : (Steps(detection.Amount), Steps(detection.Direction));
        bool turned = found.Amount != _detection.Amount && (Ends(found.Amount) || Ends(_detection.Amount));
        if (found == _detection || (!turned && _frame < _detectionShown + Frames(DetectionSeconds)))
        {
            return;
        }

        _detection = found;
        _detectionShown = _frame;
        Version++;
        return;

        static ulong Steps(double value) => double.IsFinite(value) ? (ulong)(Math.Clamp(value, 0, 1) * MetalDetectorNodeFields.DetectionMaximum) : 0;

        static bool Ends(ulong amount) => amount is 0 or MetalDetectorNodeFields.DetectionMaximum;
    }

    private bool MayDetect(MetalDetector detector, Guid item) => _hookPower.Power >= detector.ActivationCost && Belt(item) is { Durability: > 0 };

    private void StartDetecting(MetalDetector detector, Guid item, uint frame)
    {
        _wornUntil = frame;
        _hookPower.Spend(detector.ActivationCost, frame);
        _hookPower.Drain = detector.PowerPerSecond;
        inventory.WearCarriedItem(item, detector.WearPerUse);
    }

    // One frame of a detector that is on; false once it has no power or no durability left.
    private bool KeepDetecting(MetalDetector detector, Guid item, uint frame)
    {
        if (frame < _wornUntil + Frames(WearStepSeconds))
        {
            return Works();
        }

        WearInUse(item, detector.WearPerSecond, frame);
        Version++;
        return Works();

        bool Works() => _hookPower.Power > 0 && Belt(item) is { Durability: > 0 };
    }

    private void StopDetecting(Guid item, uint frame)
    {
        _hookPower.Drain = 0;
        if (_items.Traits.Of(Belt(item)?.AssetIndex ?? 0).Detector is { } detector)
        {
            WearInUse(item, detector.WearPerSecond, frame);
        }

        _detection = default;
    }

    // Wears a gadget for the time it has been on since it last did.
    private void WearInUse(Guid item, double perSecond, uint frame)
    {
        if (double.IsFinite(perSecond) && perSecond > 0)
        {
            inventory.WearCarriedItem(item, (frame - _wornUntil) * PawnBlackboard.TickSeconds * perSecond);
        }

        _wornUntil = frame;
    }

    private PendulumIntegerValue[] DetectionValues(ItemNode node, uint frame) =>
        node.Layout == QuickItemNodes.MetalDetectorNode && node.Uses.LastOrDefault(earlier => earlier.Start <= frame) is { } use && use.Running(frame)
            ?
            [
                new PendulumIntegerValue(MetalDetectorNodeFields.DetectionAmountField, _detection.Amount),
                new PendulumIntegerValue(MetalDetectorNodeFields.DetectionAngleField, _detection.Angle),
            ]
            : [];
}
