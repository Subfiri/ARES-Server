using Ares.Common.Game.Inventory;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

/// <summary>Tests game-file barricade defaults, hand-item use, lifecycle, collision bounds, and replication bunches.</summary>
public sealed class WorldBarricadesTests
{
    private static readonly RoundShooter s_owner = new(1, 100, 0, default, false);
    private static readonly RoundShooter s_ally = new(2, 101, 0, default, false);
    private static readonly RoundShooter s_enemy = new(3, 102, 0, default, false);

    [Fact]
    public void Defaults_match_extracted_game_assets_and_leave_undecoded_bounds_null()
    {
        BarricadeDefinition def = BarricadeDefaults.Create();

        Assert.Equal(BarricadeDefaults.TechnicalName, def.TechnicalName);
        Assert.Equal(BarricadeDefaults.ItemClass, def.ItemClass);
        Assert.Equal(BarricadeDefaults.ActorClass, def.ActorClass);
        Assert.Equal(500, def.Placement.Range);
        Assert.Equal(350, def.Placement.GroundTrace);
        Assert.Equal(1, def.HoldDuration);
        Assert.Equal(0, def.Cooldown);
        Assert.True(def.ConsumedOnUse);
        Assert.True(def.WalkOnPrimaryUse);
        Assert.Equal(500, def.Health);
        Assert.True(def.FriendlyFire);
        Assert.Equal(240, def.Width);
        Assert.Equal(100, def.MinimumLedgeDistance);
        Assert.Equal(5, def.FoldHoldDuration);
        Assert.Equal(0.5, def.DamagedHealthThreshold);
        Assert.Null(def.Thickness);
        Assert.Null(def.Height);
    }

    [Fact]
    public void Hand_item_use_recognizes_barricade_as_put_down_deployable()
    {
        BarricadeDefinition def = BarricadeDefaults.Create();
        ItemTraits traits = new(999) { Barricade = def };

        HandItemUse? use = HandItemUse.Of(traits);

        Assert.NotNull(use);
        Assert.True(use.PutsDown);
        Assert.Same(def, use.Barricade);
        Assert.Equal(1, use.HoldDuration);
        Assert.True(use.Consumes);
        Assert.True(use.WalkOnPrimaryUse);
        Assert.True(use.BlockSprintDuringPrimaryUse);
        Assert.Equal(0, use.Cooldown);
    }

    [Fact]
    public void Place_enforces_cap_by_removing_oldest_standing_barricade()
    {
        WorldBarricades barricades = new(2, static (a, b) => a == b);
        BarricadeDefinition def = BarricadeDefaults.Create();
        DeployPlacement place = new(default, default);

        RaidBarricade first = barricades.Place(s_owner, def, place, 1.0);
        RaidBarricade second = barricades.Place(s_owner, def, place, 2.0);
        RaidBarricade third = barricades.Place(s_owner, def, place, 3.0);

        Assert.Equal(BarricadePhase.Removed, barricades.All[first.Index].Phase);
        Assert.Equal(BarricadePhase.Standing, barricades.All[second.Index].Phase);
        Assert.Equal(BarricadePhase.Standing, barricades.All[third.Index].Phase);
        Assert.Equal([second.Index, third.Index], barricades.Live);
    }

    [Fact]
    public void Hit_respects_friendly_fire_tracks_damage_threshold_and_breaks_at_zero()
    {
        WorldBarricades barricades = new(4, static (a, b) => (a <= 2 && b <= 2) || a == b);
        DeployPlacement place = new(default, default);

        BarricadeDefinition friendlyFireDef = BarricadeDefaults.Create();
        RaidBarricade ff = barricades.Place(s_owner, friendlyFireDef, place, 0);
        Assert.True(barricades.Hit(ff.Index, 250, s_ally, 1));
        Assert.True(barricades.All[ff.Index].Damaged);
        Assert.True(barricades.Hit(ff.Index, 300, s_enemy, 2));
        Assert.Equal(BarricadePhase.Broken, barricades.All[ff.Index].Phase);
        Assert.Equal(0, barricades.All[ff.Index].Health);
        Assert.False(barricades.Hit(ff.Index, 10, s_enemy, 3));

        BarricadeDefinition noFfDef = friendlyFireDef with { FriendlyFire = false };
        RaidBarricade noFf = barricades.Place(s_owner, noFfDef, place, 4);
        Assert.False(barricades.Hit(noFf.Index, 100, s_ally, 5));
        Assert.Equal(500, barricades.All[noFf.Index].Health);
    }

    [Fact]
    public void Blocks_line_returns_null_without_bounds_and_detects_oriented_box_when_provided()
    {
        WorldBarricades barricades = new(4, static (a, b) => a == b);
        DeployPlacement place = new(new Vector3D(100, 0, 0), default);

        RaidBarricade undecoded = barricades.Place(s_owner, BarricadeDefaults.Create(), place, 0);
        Assert.Null(barricades.BlocksLine(new Vector3D(0, 0, 50), new Vector3D(200, 0, 50)));
        Assert.True(barricades.Hit(undecoded.Index, 500, s_enemy, 1));

        BarricadeDefinition bounded = BarricadeDefaults.Create() with { Thickness = 40, Height = 120 };
        RaidBarricade solid = barricades.Place(s_owner, bounded, place, 2);
        Assert.Equal(solid.Index, barricades.BlocksLine(new Vector3D(0, 0, 50), new Vector3D(200, 0, 50)));
        Assert.Null(barricades.BlocksLine(new Vector3D(0, 200, 50), new Vector3D(200, 200, 50)));
        Assert.Null(barricades.BlocksLine(new Vector3D(0, 0, 200), new Vector3D(200, 0, 200)));
    }

    [Fact]
    public void Bunch_ids_map_round_trip_and_reject_other_guids()
    {
        Assert.Equal(0, BarricadeBunches.IndexOf(BarricadeBunches.Guid(0)));
        Assert.Equal(5, BarricadeBunches.IndexOf(BarricadeBunches.Guid(5)));
        Assert.Null(BarricadeBunches.IndexOf(0));
        Assert.Null(BarricadeBunches.IndexOf(BarricadeBunches.Guid(0) + 2));
        Assert.Null(BarricadeBunches.IndexOf(MineBunches.Guid(0)));
    }
}
