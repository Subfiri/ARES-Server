using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Pendulum;

namespace Ares.Structs.Game.Inventory;

/// <summary>Weapon controls in one client input frame.</summary>
public readonly record struct WeaponInput(uint Frame, ulong Flags, ulong EquipTarget, byte EquipChange)
{
    /// <summary>How much the player turned the aim upward against the recoil on the frame, in degrees.</summary>
    public double TurnPitch { get; init; }

    /// <summary>How much the player turned the aim to the right against the recoil, in degrees.</summary>
    public double TurnYaw { get; init; }

    /// <summary>What the input says about a camera in hand.</summary>
    public CameraInput Camera { get; init; }

    /// <summary>Network id of the character in front of the player that a healing item in hand would be used on; 0 for none.</summary>
    public ulong ItemUseTarget { get; init; }

    public bool FireDown => (Flags & (1UL << WeaponProtocol.FireDownBit)) != 0;
    public bool FirePressed => (Flags & (1UL << WeaponProtocol.FirePressedBit)) != 0;
    public bool FireBlocked => (Flags & (1UL << WeaponProtocol.FireBlockedBit)) != 0;
    public bool AllowPrimary => (Flags & (1UL << WeaponProtocol.AllowPrimaryBit)) != 0;
    public bool ReloadDown => (Flags & (1UL << WeaponProtocol.ReloadDownBit)) != 0;
    public bool ReloadDownBefore => (Flags & (1UL << WeaponProtocol.ReloadOldBit)) != 0;
    public bool SecondaryDown => (Flags & (1UL << WeaponProtocol.SecondaryDownBit)) != 0;
    public bool SecondaryDownBefore => (Flags & (1UL << WeaponProtocol.SecondaryOldBit)) != 0;

    public bool AllowSecondary => (Flags & (1UL << FirearmProtocol.AllowSecondaryBit)) != 0;
    public bool ToggleAimDown => (Flags & (1UL << FirearmProtocol.ToggleAimDownBit)) != 0;
    public bool ToggleAimDownBefore => (Flags & (1UL << FirearmProtocol.ToggleAimOldBit)) != 0;

    /// <summary>Whether the control of the skill of the item in hand (a gun's bash) went down with this frame.</summary>
    public bool SkillPressed => (Flags & (1UL << WeaponBashProtocol.SkillDownBit)) != 0 && (Flags & (1UL << WeaponBashProtocol.SkillOldBit)) == 0;

    /// <summary>Whether secondary use is held, by its own control or the one that toggles the aim.</summary>
    public bool AnySecondaryDown => SecondaryDown || ToggleAimDown;

    /// <summary>Whether secondary use was held on the input before, by either control.</summary>
    public bool AnySecondaryDownBefore => SecondaryDownBefore || ToggleAimDownBefore;

    /// <summary>Whether secondary use went down with this frame, by either control.</summary>
    public bool AnySecondaryPressed => AnySecondaryDown && !AnySecondaryDownBefore;

    /// <summary>Whether secondary use went down with this frame.</summary>
    public bool SecondaryPressed => SecondaryDown && !SecondaryDownBefore;

    /// <summary>Reads the supported weapon input descriptor without trusting its claimed ammo state.</summary>
    public static WeaponInput Read(uint frame, PendulumSlot slot)
    {
        if (slot.DescriptorId != WeaponProtocol.InputDescriptor || slot.Value.Length != PendulumRegistry.Descriptors[WeaponProtocol.InputDescriptor].Size)
        {
            throw new InvalidPacketException("Invalid weapon input descriptor");
        }

        IReadOnlyList<PendulumField> fields = PendulumRegistry.Descriptors[WeaponProtocol.InputDescriptor].Fields;
        ulong flags = PendulumCodec.Integer(fields[WeaponProtocol.InputFlagsField], slot.Value);
        return new WeaponInput(frame, flags,
            PendulumCodec.Integer(fields[WeaponProtocol.InputEquipTargetField], slot.Value),
            checked((byte)PendulumCodec.Integer(fields[WeaponProtocol.InputEquipChangeField], slot.Value)))
        {
            TurnPitch = Turn(AimProtocol.TurnPitchField),
            TurnYaw = Turn(AimProtocol.TurnYawField),
            Camera = CameraInput.Read(flags, fields, slot.Value),
            ItemUseTarget = PendulumCodec.Integer(fields[ItemUseProtocol.InputTargetField], slot.Value),
        };

        double Turn(int field)
        {
            long steps = (long)PendulumCodec.Integer(fields[field], slot.Value) - ((PendulumScalarField)fields[field]).Default;
            return Math.Clamp(AimProtocol.MostTurnDegrees * steps / sbyte.MaxValue, -AimProtocol.MostTurnDegrees, AimProtocol.MostTurnDegrees);
        }
    }
}
