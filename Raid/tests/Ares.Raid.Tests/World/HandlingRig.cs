using Ares.Common.Game.Inventory;
using Ares.Common.Testing;
using Ares.Raid.World.Inventory.Handling;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>Made-up guns and ticks for the spread and the recoil, with round numbers so that their values can be worked out by hand.</summary>
internal static class HandlingRig
{
    /// <summary>When the first tick starts, in time units: 100 seconds, after which nothing from time 0 matters any more.</summary>
    private const int Start = 60_000;

    /// <summary>A gun that fires once a second, by its spread, its recoil, and any installed mods.</summary>
    internal static FirearmStats Gun(SpreadProfile? spread = null, RecoilProfile? recoil = null, IReadOnlyCollection<WeaponModDefinition>? mods = null) => FirearmStats.Of(
        SyntheticFirearms.Ferro with { FireRate = 60, Spread = spread ?? SpreadProfile.Default, Recoil = recoil ?? RecoilProfile.Default }, 0, mods ?? []);

    /// <summary>The tick of that number, from 0: standing still, neither aiming nor firing.</summary>
    internal static HandlingTick Tick(int number, FirearmStats? gun = null, Guid? weapon = null) => new(Start + (number * PawnBlackboard.TimePerTick), gun, weapon,
        ModVersion: 0, Fired: false, Firing: false, ZoomedShot: false, Zoomed: false, SpreadState.Standing, Speed: 0, AimPitch: 0, AimYaw: 0);

    /// <summary>A key of a straight line.</summary>
    internal static FloatCurveKey Key(float time, float value) => new(time, value, CurveInterpolation.Linear, 0, 0);

    /// <summary>What a field holds, read back from its 16 bits.</summary>
    internal static double Read(IEnumerable<PendulumIntegerValue> values, int field, double least, double most) =>
        least + (Stored(values, field) / (double)ushort.MaxValue * (most - least));

    /// <summary>What a field holds.</summary>
    internal static ulong Stored(IEnumerable<PendulumIntegerValue> values, int field) => values.Single(value => value.Field == field).Value;

    /// <summary>The number the client's own inventory state starts with in a field.</summary>
    internal static ulong Default(int field) =>
        Assert.IsType<PendulumScalarField>(PendulumRegistry.Descriptors[WeaponProtocol.InventoryDescriptor].Fields[field]).Default;

    /// <summary>The flags of the spread and the recoil the client's own inventory state starts with.</summary>
    internal static ulong DefaultFlags => WeaponHandlingFields.Flags
        & Assert.IsType<PendulumBitfieldField>(PendulumRegistry.Descriptors[WeaponProtocol.InventoryDescriptor].Fields[InventoryStateFields.FlagsField]).Default;
}
