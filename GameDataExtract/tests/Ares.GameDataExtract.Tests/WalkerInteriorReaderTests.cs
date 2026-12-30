using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.World;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Tests;

/// <summary>Recognition and verified CDO defaults for the Blueprint classes placed inside <c>LI_Walker_01_Int_04</c>.</summary>
public sealed class WalkerInteriorReaderTests
{
    private const string Interior = "/Game/Pioneer/Environment/POI/FrozenTrail/Walker_01/LI_Walker_01_Int_04";
    private const string Unrelated = "/Game/Pioneer/Environment/Props/SM_Unrelated";

    [Fact]
    public void Recognizes_all_verified_fallen_emperor_interior_classes_in_order()
    {
        List<(string Actor, string Package)> placed =
        [
            .. Enumerable.Range(0, 12).Select(i => ($"Laser2_{i:D2}", "/Game/Pioneer/Interactables/MovingPlatforms/Collector/BP_Collector_Laser_02")),
            ("Laser1_00", "/Game/Pioneer/Interactables/MovingPlatforms/Collector/BP_Collector_Laser_01"),
            ("Compactor1_00", "/Game/Pioneer/Interactables/MovingPlatforms/Collector/BP_Collector_Compactor_01"),
            ("Compactor2_00", "/Game/Pioneer/Interactables/MovingPlatforms/Collector/BP_Collector_Compactor_02"),
            ("Electro_00", "/Game/Pioneer/Interactables/MovingPlatforms/Collector/BP_Collector_Electrofield_01"),
            ("Piston_00", "/Game/Pioneer/Interactables/MovingPlatforms/Collector/BP_Collector_Piston_01"),
            .. Enumerable.Range(0, 5).Select(i => ($"Magazine_{i:D2}", "/Game/Pioneer/Interactables/MovingPlatforms/Collector/BP_Collector_PayloadMagazine_01")),
            .. Enumerable.Range(0, 3).Select(i => ($"MotionDoor_{i:D2}", "/Game/Pioneer/Environment/POI/FrozenTrail/Walker_01/CarrierCoupler/BP_MontionSensorDoor_PowerEnabled")),
            ("WalkerDoor1_00", "/Game/Pioneer/Interactables/Doors/BP_InteractiveDoor_Walker_01"),
            ("WalkerDoor1_01", "/Game/Pioneer/Interactables/Doors/BP_InteractiveDoor_Walker_01"),
            ("WalkerDoor2_00", "/Game/Pioneer/Interactables/Doors/BP_InteractiveDoor_Walker_02"),
            ("Ignored_00", Unrelated),
        ];

        string[] imports = [.. placed.Select(entry => entry.Package).Distinct(StringComparer.Ordinal)];
        List<(string, PackageObjectIndex, PackageObjectIndex, ulong, byte[])> exports =
        [
            .. SyntheticLevels.WorldAndLevel,
            .. placed.Select(entry => (entry.Actor, SyntheticLevels.PersistentLevel, SyntheticLevels.Import(Array.IndexOf(imports, entry.Package)), 0UL, Array.Empty<byte>())),
        ];
        CookedPackage level = CookedPackage.Parse(SyntheticArchives.Package(Interior, exports, importedPackages: imports));

        WalkerInteriorReader reader = new();
        reader.ReadLevel(new MapCell(Interior, []), level);
        ImmutableArray<WalkerInteriorActor> actual = reader.Build();

        Assert.Equal(28, actual.Length);
        Assert.Equal(13, actual.Count(actor => actor.Kind == WalkerInteriorKind.Laser));
        Assert.Equal(2, actual.Count(actor => actor.Kind == WalkerInteriorKind.Compactor));
        Assert.Equal(1, actual.Count(actor => actor.Kind == WalkerInteriorKind.Electrofield));
        Assert.Equal(1, actual.Count(actor => actor.Kind == WalkerInteriorKind.Lift));
        Assert.Equal(5, actual.Count(actor => actor.Kind == WalkerInteriorKind.Platform));
        Assert.Equal(6, actual.Count(actor => actor.Kind == WalkerInteriorKind.Door));
        Assert.Equal(actual.Select(actor => actor.Actor).Order(StringComparer.Ordinal), actual.Select(actor => actor.Actor));
        Assert.DoesNotContain(actual, actor => actor.Blueprint == Unrelated);
    }

    [Fact]
    public void Exposes_verified_cdo_defaults_and_keeps_undecoded_fields_null()
    {
        WalkerLaserDefaults laser = WalkerInteriorClasses.LaserDefaults;
        Assert.Equal(5.0, laser.DamagePerBeam);
        Assert.Equal(1.5, laser.BurnEffect.DurationSeconds);
        Assert.Equal(0.1, laser.BurnEffect.PeriodSeconds);
        Assert.Equal(1.125, laser.BurnEffect.ModifierMagnitude);
        Assert.Equal((160.0, 60.0, 60.0), laser.BlockerExtentCm);
        Assert.Equal(2, laser.Curves.Count);
        Assert.Equal(8.0, laser.Curves[0].Keys[^1].Time);
        Assert.Equal(580.0, laser.Curves[0].Keys[1].Value);
        Assert.Equal(25.0, laser.Curves[1].Keys[^1].Time);

        WalkerCompactorDefaults compactor = WalkerInteriorClasses.CompactorDefaults;
        Assert.Equal(3.0, compactor.KillboxCompactorActivationOffset);
        Assert.Equal(5.5, compactor.KillboxMachineryActivationOffset);
        Assert.Null(compactor.PauseTime);
        WalkerCurveDefinition compactorCurve = Assert.Single(compactor.Curves);
        Assert.Equal(30.0, compactorCurve.Keys[^1].Time);
        Assert.Equal(945.0, compactorCurve.Keys[^1].Value);

        WalkerElectrofieldDefaults electro = WalkerInteriorClasses.ElectrofieldDefaults;
        Assert.Equal(2.0, electro.StunEffect.DurationSeconds);
        Assert.Equal(0.1, electro.StunEffect.PeriodSeconds);
        Assert.Null(electro.StunEffect.ModifierMagnitude);
        Assert.Equal(1.0, electro.BurnEffect.DurationSeconds);
        Assert.Equal(0.5, electro.BurnEffect.ModifierMagnitude);
        Assert.Null(electro.SpinStart);
        Assert.Null(electro.SpinWindDownStart);
        Assert.Null(electro.SpinSymmetryFoldCount);
        Assert.Equal(2, electro.Curves.Count);

        Assert.Equal(8.0, WalkerInteriorClasses.PistonLiftCurve.Keys[^1].Time);
        Assert.Equal(-1800.0, WalkerInteriorClasses.PistonLiftCurve.Keys[^1].Value);
        Assert.Equal(60.0, WalkerInteriorClasses.PayloadExplosiveDamageMagnitude);
    }
}
