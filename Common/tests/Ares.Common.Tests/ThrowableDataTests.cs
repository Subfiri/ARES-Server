using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

/// <summary>Real-data tier: what throwables do and the fires they leave. Skipped without <see cref="RealGameData.DirectoryVariable"/>.</summary>
public sealed class ThrowableDataTests
{
    private static ItemCatalog Items => RealGameData.Data.Items;

    [RealDataFact]
    public void Every_fire_that_an_item_leaves_is_a_known_kind()
    {
        SkipOldData();

        GroundFireDefinition shared = Fire("/Game/Pioneer/Items/Shared/Damage/BP_WItem_IncendiarySpread");
        GroundFireDefinition ascended = Fire("/Game/Pioneer/Items/Shared/Damage/BP_WItem_IncendiarySpread_Ascended");

        Assert.Equal((12, 10.0, 100.0, 0.5), (shared.MaxFlames, shared.Seconds, shared.FlameRadius, Math.Round(shared.BurnInterval, 3)));
        Assert.Equal((100.0, 600.0, 300.0), (shared.MinThrowSpeed, shared.MaxThrowSpeed, shared.MinRollSpeed));
        Assert.EndsWith("GE_Burning_C", shared.Effect, StringComparison.Ordinal);
        Assert.Equal((6, 4.0), (ascended.MaxFlames, ascended.Seconds));
        Assert.Equal(shared.FireClass, Throwable("DA_Item_DoTGrenade").Leaves);
    }

    [RealDataFact]
    public void The_shrapnel_grenade_hurts_raiders_more()
    {
        SkipOldData();

        ThrowableDefinition shrapnel = Throwable("DA_Item_Throwable_ShrapnelGrenade");

        Assert.Equal(("Start", 2.0, 1.5), (shrapnel.TriggerType, shrapnel.FuseSeconds, shrapnel.PlayerDamageFactor));
        Assert.True(shrapnel.Blast is { Area.Radius: 600, HurtsOwner: true, Damage.Amount: 40 });
        Assert.NotNull(shrapnel.Push);
    }

    [RealDataFact]
    public void Three_throwables_send_missiles()
    {
        SkipOldData();

        ThrowableMissiles? seeker = Throwable("DA_Item_HomingMissileGrenade").Missiles;
        ThrowableMissiles? wolfpack = Throwable("DA_Item_ScatterMissileGrenade").Missiles;

        Assert.True(seeker is { Count: 1, Sharing: null, Blast.Area.Radius: 250 });
        Assert.True(wolfpack is { Count: 12, LaunchSpeed: 1000, Sharing: { Radius: 10000, AtBig: 4, BigThreat: 40 }, Blast.Area.Radius: 250 });
        Assert.Equal(["DA_Item_HomingMissileGrenade", "DA_Item_Salvage_CometPart", "DA_Item_ScatterMissileGrenade"],
            Items.Throwables.Where(throwable => throwable.Missiles is not null).Select(throwable => throwable.TechnicalName));
    }

    [RealDataFact]
    public void Missiles_tell_how_they_fly_and_when_they_leave()
    {
        ThrowableDefinition[] sending = [.. Items.Throwables.Where(throwable => throwable.Missiles is not null)];
        Assert.SkipWhen(sending.All(throwable => throwable.Missiles!.Flight is null), "The game data was extracted before it held how they fly.");

        Assert.All(sending, throwable => Assert.Equal(new MissileFlight(2000, 5000, 150, 1), throwable.Missiles!.Flight));
        Assert.Equal(["DA_Item_ScatterMissileGrenade"], sending.Where(throwable => throwable.Missiles!.ImpactForce == ForceMagnitude.Heavy).Select(throwable => throwable.TechnicalName));
        Assert.Equal(new MissileSeeking(5000, 0.6, 0.2, 3, 0.5), Throwable("DA_Item_HomingMissileGrenade").Missiles!.Seeking);
        Assert.Equal((null, null), (Throwable("DA_Item_HomingMissileGrenade").FuseSeconds, Throwable("DA_Item_HomingMissileGrenade").Noise));
        Assert.Equal((1.0, 0.8), (Throwable("DA_Item_ScatterMissileGrenade").FuseSeconds, Throwable("DA_Item_Salvage_CometPart").FuseSeconds));
    }

    private static void SkipOldData() => Assert.SkipWhen(Items.GroundFiresByClass.Count == 0, "The game data was extracted before it held the fires on the ground.");

    private static GroundFireDefinition Fire(string package) => Items.GroundFiresByClass[$"{package}.{package[(package.LastIndexOf('/') + 1)..]}_C"];

    private static ThrowableDefinition Throwable(string technicalName) => Items.Throwables.Single(throwable => throwable.TechnicalName == technicalName);
}
