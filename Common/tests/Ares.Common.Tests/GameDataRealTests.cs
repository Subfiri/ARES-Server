using System.Reflection;
using System.Text;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;

namespace Ares.Common.Tests;

/// <summary>
/// Real-data tier: the lookups of the loaded <see cref="GameDataSet"/> over the extracted game data, and the protocol
/// constants of Structs that name game data agree with it. Skipped without <see cref="RealGameData.DirectoryVariable"/>.
/// </summary>
public sealed class GameDataRealTests
{
    private static GameDataSet Data => RealGameData.Data;

    private static ResolvedGameNames Names => Data.Names;

    [RealDataFact]
    public void The_extractor_writes_every_table() =>
        Assert.Null(GameDataStartup.MissingTables(GameDataDirectory.Open(RealGameData.Directory!).Manifest));

    [RealDataFact]
    public void Item_lookups_cover_every_quality_level_and_the_world_item_list()
    {
        ItemCatalog items = Data.Items;

        Assert.Equal(items.All.Sum(item => Math.Max(item.QualityAssetIds.Count, 1)), items.ByAssetId.Count);
        Assert.All(items.All, item => Assert.Same(item, items.ByTechnicalName[item.TechnicalName]));
        Assert.Equal([.. items.All.Select(item => item.UsableIndex).Order()], items.All.Select(item => item.UsableIndex));
        Assert.Equal(Data.WorldItems.Classes.Length - 1, Data.WorldItems.IndexOf(Data.WorldItems.Classes[^1]));
        Assert.Null(Data.WorldItems.IndexOf("/Game/Not/A.Class_C"));
    }

    [RealDataFact]
    public void Every_weapon_quality_level_has_display_tags_shared_with_its_base_weapon()
    {
        ItemDefinition ferro = Data.Items.ByTechnicalName[ItemTechnicalNames.FerroI];

        Assert.NotEmpty(Data.Items.DisplayTags[ferro.AssetId]);
        Assert.All(ferro.QualityAssetIds, quality => Assert.Equal(Data.Items.DisplayTags[ferro.AssetId], Data.Items.DisplayTags[quality]));
        Assert.All(Data.Items.DisplayTags.Values, tags => Assert.Equal(tags.Distinct(StringComparer.Ordinal).Count(), tags.Count));
    }

    [RealDataFact]
    public void Item_names_resolve_to_their_classes()
    {
        Assert.Equal(Data.Items.FirearmsByClass[Names.FerroI.ItemClass], Names.FerroIFirearm);
        Assert.Equal(Data.Items.ShieldsByClass[Names.LightShield.ItemClass], Names.LightShieldClass);
        Assert.Equal(Data.Items.AugmentsByTechnicalName[Names.CombatMk1.TechnicalName].FrameAssetId, Data.Menu.Augments.FrameAssetIds[Names.CombatMk1.AssetId]);
        Assert.NotEmpty(Names.StandardLoadoutFrame.Containers.Select(container => container.ContainerSlotAssetId).Intersect(Data.Menu.Augments.BranchAssetIds.Values));
        Assert.All(ItemTechnicalNames.All, name => Assert.Contains(name, Data.Items.ByTechnicalName.Keys));
        Assert.All(ItemTechnicalNames.DataAssets, pair => Assert.Equal(pair.Value, Data.Items.ByTechnicalName[pair.Key].DataAsset));
        Assert.Equal(InventoryBlackboard.RubberDuckIndex, Data.Items.ByTechnicalName[ItemTechnicalNames.RubberDuck].UsableIndex);
    }

    [RealDataFact]
    public void Augments_bring_the_skills_of_their_tier()
    {
        Assert.SkipWhen(Data.Items.Augments.All(augment => augment.AttachedSkillAssetIds.Count == 0), "The game data was extracted before it held the skills of augments.");

        Assert.Equal(["Health Regen++"], Skills("DA_Item_Augment_Combat_T3_Aggressive"));
        Assert.Equal(["Emergency Tourniquet"], Skills("DA_Item_Augment_Looting_T3_DBNO"));
        Assert.Empty(Skills(Names.CombatMk1.TechnicalName));
        return;

        static string?[] Skills(string augment) =>
            [.. Data.Items.AugmentsByTechnicalName[augment].AttachedSkillAssetIds.Select(id => Data.Skills.Find(id)?.DisplayName)];
    }

    [RealDataFact]
    public void Every_firearm_holds_the_spread_and_the_recoil_of_its_profiles()
    {
        SpreadSettings shared = Data.Items.SpreadSettings;
        FirearmDefinition[] firearms = [.. Data.Items.FirearmsByClass.Values];

        Assert.All(firearms, firearm =>
        {
            Assert.Equal(Enum.GetValues<SpreadState>().Length, firearm.Spread.Modes.Count);
            Assert.True(firearm.Spread.Maximum >= firearm.Spread.Minimum, firearm.ItemClass);
            Assert.True(firearm.Recoil.Pitch.Zip(firearm.Recoil.Pitch.Skip(1)).All(pair => pair.First.Time < pair.Second.Time), firearm.ItemClass);
        });
        Assert.True(firearms.Select(firearm => firearm.Spread.Modes[(int)SpreadState.Standing].Amount).Distinct().Count() > 1, "every firearm spreads alike");
        Assert.True(firearms.Count(firearm => firearm.Recoil.Pitch.Count > 1) > firearms.Length / 2, "few firearms have a recoil curve");
        Assert.True(shared.Shared.Modes[(int)SpreadState.Crouching].Amount < shared.Shared.Modes[(int)SpreadState.Sprinting].Amount);
        Assert.All([shared.Curves.Crouching, shared.Curves.Standing, shared.Curves.Moving, shared.Curves.Sprinting, shared.Curves.Falling, shared.Curves.Uncontrollable],
            curve => Assert.Equal((0f, 1f), (curve[0].Value, curve[^1].Value)));
        Assert.Equal(0, shared.Curves.Zoom[0].Value, 1e-6f);
        Assert.Equal(1, shared.Curves.Zoom[^1].Value, 1e-6f);
    }

    [RealDataFact]
    public void Healing_items_hold_the_use_values_of_their_classes()
    {
        ItemCatalog items = Data.Items;
        IReadOnlyDictionary<string, HealingItemDefinition> healing = items.HealingItemsByTechnicalName;

        Assert.All(items.HealingItems, item => Assert.Equal(items.ByTechnicalName[item.TechnicalName].ItemClass, item.ItemClass));
        Assert.Equal((HealingEffectKind.Health, 20.0, true, 10.0, 1.5), Use(healing["DA_Item_HealingHoT_Small"]));
        Assert.Equal((HealingEffectKind.Health, 50.0, true, 10.0, 1.5), Use(healing["DA_Item_HealingHoT_Medium"]));
        Assert.Equal((HealingEffectKind.Health, 35.0, true, 10.0, 1.5), Use(healing["DA_Item_HealingHoT_Improvised"]));
        Assert.Equal((HealingEffectKind.Health, 50.0, false, 4.0, 4.0), Use(healing["DA_Item_HealthPack_01"]));
        Assert.Equal((HealingEffectKind.Shield, 40.0, true, 0.0, 2.0), Use(healing["DA_Item_Consumable_ShieldOverTimePack"]));
        Assert.Equal(new ArmorOverTimeConfig(4, 1, 0), healing["DA_Item_Consumable_ShieldOverTimePack"].RepairOverTime);
        Assert.Equal((HealingEffectKind.Shield, 50.0, false, 0.0, 5.0), Use(healing["DA_Item_Armorpack"]));
        Assert.Equal((HealingEffectKind.Revive, 50.0, false, 0.0, 1.5), Use(healing["DA_Item_Defibrillator"]));
        Assert.Equal((true, 120.0), (healing["DA_Item_IntegratedShieldRepair"].InfiniteUses, healing["DA_Item_IntegratedShieldRepair"].Cooldown));
        Assert.All(items.HealingItems.Where(item => !item.InfiniteUses), item => Assert.True(item.ConsumedOnUse, item.TechnicalName));
        Assert.Equal("/Game/Pioneer/Effects/DataAssets/Items/DA_ArmourPatcher_OverTime_Complete.DA_ArmourPatcher_OverTime_Complete",
            healing["DA_Item_Consumable_ShieldOverTimePack"].FinishUseEffect);
        Assert.Equal("/Game/Pioneer/Effects/DataAssets/Items/DA_StopUseBandages.DA_StopUseBandages", healing["DA_Item_HealingHoT_Improvised"].FinishUseEffect);
        Assert.Null(healing["DA_Item_HealingHoT_Small"].FinishUseEffect);
        Assert.All(items.HealingItems, item => Assert.Equal(ItemUseEffectPositionSource.Character, item.FinishUseEffectSource));
    }

    [RealDataFact]
    public void The_adrenaline_shot_gives_stamina_at_once_and_over_time()
    {
        if (!Data.Items.HealingItemsByTechnicalName.TryGetValue("DA_Item_AdrenalinShot", out HealingItemDefinition? shot))
        {
            Assert.Skip("The game data was extracted before it held the items that restore stamina.");
        }

        Assert.Equal((HealingEffectKind.Stamina, 150.0, true, 10.0, 1.0), Use(shot));
        Assert.Equal((true, false, true), (shot.ConsumedOnUse, shot.StopWhenAtMax, shot.BlockUseWhileStaminaRechargeBlocked));
        Assert.Equal([150, 0.5], shot.StaminaEffects!.Select(effect => effect.Modifiers.Single().Coefficient));
    }

    [RealDataTheory]
    [InlineData("DA_Item_Consumable_Apricot", 20, 1)]
    [InlineData("DA_Item_Consumable_Lemon", 20, 1)]
    [InlineData("DA_Item_Consumable_Olives", 20, 1)]
    [InlineData("DA_Item_Consumable_PricklyPear", 20, 1)]
    [InlineData("DA_Item_Salvage_Mat_Junk_3", 25, 1.5)]
    public void Food_gives_stamina_at_once(string name, double stamina, double holdDuration)
    {
        if (!Data.Items.HealingItemsByTechnicalName.TryGetValue(name, out HealingItemDefinition? food))
        {
            Assert.Skip("The game data was extracted before it held the food that restores stamina.");
        }

        Assert.Equal((HealingEffectKind.Stamina, stamina, false, 0.0, holdDuration), Use(food));
        Assert.Equal((true, true, true), (food.ConsumedOnUse, food.StopWhenAtMax, food.BlockUseWhileStaminaRechargeBlocked));
    }

    [RealDataFact]
    public void Expired_pasta_gives_health_at_once()
    {
        if (!Data.Items.HealingItemsByTechnicalName.TryGetValue("DA_Item_Salvage_Mat_Junk_2", out HealingItemDefinition? pasta))
        {
            Assert.Skip("The game data was extracted before it held Expired Pasta.");
        }

        Assert.Equal((HealingEffectKind.Health, 15.0, false, 0.0, 1.5), Use(pasta));
        Assert.Equal((true, true), (pasta.ConsumedOnUse, pasta.StopWhenAtMax));
    }

    [RealDataFact]
    public void Agave_juice_and_fruit_mix_change_the_health_too()
    {
        if (!Data.Items.HealingItemsByTechnicalName.TryGetValue("DA_Item_Consumable_AgaveJuice", out HealingItemDefinition? juice)
            || !Data.Items.HealingItemsByTechnicalName.TryGetValue("DA_Item_Consumable_FruitMix", out HealingItemDefinition? mix))
        {
            Assert.Skip("The game data was extracted before it held Agave Juice and Fruit Mix.");
            return;
        }

        Assert.Equal((HealingEffectKind.Stamina, 0.0, true, 12.5, 2.0), Use(juice));
        Assert.Equal((5.0, 0.0, false), (juice.Damage, juice.Health, juice.StopWhenAtMax));
        GameplayEffectDefinition lasting = Assert.Single(juice.StaminaEffects!, effect => effect.Duration is not null);
        Assert.Equal((0.2, 0.8), (Math.Round(lasting.Period, 6), Math.Round(Assert.Single(lasting.Modifiers).Coefficient, 6)));
        Assert.Equal((HealingEffectKind.Stamina, 50.0, false, 0.0, 2.0), Use(mix));
        Assert.Equal((0.0, 25.0, false), (mix.Damage, mix.Health, mix.StopWhenAtMax));
    }

    private static (HealingEffectKind, double, bool, double, double) Use(HealingItemDefinition item) =>
        (item.Kind, item.Amount, item.OverTime, item.Duration, item.HoldDuration);

    [RealDataFact]
    public void Mines_hold_the_values_of_their_items_and_actors()
    {
        ItemCatalog items = Data.Items;
        Assert.SkipWhen(items.JumpMines.IsEmpty, "The game data was extracted before it held the mines.");
        JumpMineDefinition explosive = items.JumpMinesByTechnicalName["DA_Item_Deployable_JumpMine_Explosive"];
        JumpMineDefinition impulse = items.JumpMinesByTechnicalName["DA_Item_JumpMine_Impulse"];
        JumpMineDefinition gas = items.JumpMinesByTechnicalName["DA_Item_JumpMine_StaminaDoT"];
        JumpMineDefinition jolt = items.JumpMinesByTechnicalName["DA_Item_JoltMine"];

        Assert.Equal(4, items.JumpMines.Length);
        Assert.All(items.JumpMines, mine => Assert.Equal((items.ByTechnicalName[mine.TechnicalName].ItemClass, 1.0, true), (mine.ItemClass, mine.HoldDuration, mine.ConsumedOnUse)));
        Assert.All(items.JumpMines, mine => Assert.Equal(new JumpMineTrigger(3, 500, 160, 0.15, 800, 0.8, 5, true),
            mine.Trigger with { JumpDelay = Math.Round(mine.Trigger.JumpDelay, 3), Fuse = Math.Round(mine.Trigger.Fuse, 3) }));
        Assert.Equal((400, 500, 400, 400), (explosive.Placement.Range, impulse.Placement.Range, gas.Placement.Range, jolt.Placement.Range));
        Assert.Equal((true, false, false, true), (explosive.WalkOnPrimaryUse, impulse.WalkOnPrimaryUse, gas.WalkOnPrimaryUse, jolt.WalkOnPrimaryUse));
        Assert.True(explosive.Burst is { Blast: { Area.Radius: 750, Damage.Amount: > 0, HurtsOwner: true }, Push: null, Leaves: null });
        Assert.Equal(new JumpMineBurst(null, new JumpMinePush(ForceMagnitude.Heavy, ForceMagnitude.Medium, false)), impulse.Burst);
        Assert.True(gas.Burst is { Blast: null, Push: null, Leaves: not null });
        Assert.True(jolt.Burst is { Blast: { Area.Radius: 500, Damage: null, Effects.Count: 2 }, Push: null, Leaves: null });
    }

    [RealDataFact]
    public void The_barricade_holds_the_values_of_its_item_and_actor()
    {
        ItemCatalog items = Data.Items;
        Assert.SkipWhen(items.Barricades.IsEmpty, "The game data was extracted before it held the barricades.");
        BarricadeDefinition kit = Assert.Single(items.Barricades);

        Assert.Equal(("DA_Item_DeployableBarricade", items.ByTechnicalName["DA_Item_DeployableBarricade"].ItemClass), (kit.TechnicalName, kit.ItemClass));
        Assert.Equal((1.0, true, true), (kit.HoldDuration, kit.ConsumedOnUse, kit.WalkOnPrimaryUse));
        Assert.Equal((500.0, true, 350.0, 45.6), (kit.Placement.Range, kit.Placement.AlignWithAim, kit.Placement.GroundTrace, Math.Round(kit.Placement.MostSlope, 1)));
        Assert.Equal((500.0, true, 0.1), (kit.Health, kit.FriendlyFire, kit.BreakDelay));
        Assert.InRange(kit.Fit.Height, 360, 380);
        Assert.Equal((100.0, new LocalBox(new Vector3D(0, 0, 200), new Vector3D(80, 160, 200)), new LocalBox(new Vector3D(0, 0, -10), new Vector3D(40, 300, 200))),
            (kit.Fit.LedgeDistance, kit.Fit.Room, kit.Fit.Reach));
        Assert.Equal([-157, 156], kit.Fit.Sockets.Select(socket => Math.Round(socket.Y)));
    }

    [RealDataFact]
    public void A_dismantled_barricade_gives_its_kit_back()
    {
        BarricadeFold? fold = Data.Items.Barricades.FirstOrDefault()?.Fold;
        Assert.SkipWhen(fold is null, "The game data was extracted before it held how barricades are dismantled.");

        Assert.Equal(new BarricadeFold(new BunkerInteraction(StandardInteractionType.Hold, 5, 0.5, null), new Vector3D(0, 0, 200), 1, 1, "DA_Item_DeployableBarricade", 1), fold);
    }

    [RealDataFact]
    public void The_zipline_holds_the_values_of_its_item_and_anchors()
    {
        ItemCatalog items = Data.Items;
        Assert.SkipWhen(items.DeployableZiplines.IsEmpty, "The game data was extracted before it held the ziplines.");
        DeployableZiplineDefinition rope = Assert.Single(items.DeployableZiplines);

        Assert.Equal(("DA_Item_Zipline", items.ByTechnicalName["DA_Item_Zipline"].ItemClass), (rope.TechnicalName, rope.ItemClass));
        Assert.Equal((true, 6000.0, 500.0, 6000.0, 0.5, 200.0), (rope.ConsumedOnUse, rope.Reach, rope.Shortest, rope.Longest, rope.DeploymentTime, rope.ThresholdHome));
        Assert.Equal((350.0, 310.0), (rope.Start.Height, rope.End.Height));
        Assert.Equal(new Vector3D(0, 0, 296.5), rope.End.LinePoint);
        Assert.All([rope.Start.ActorClass, rope.End.ActorClass, rope.LineClass], path => Assert.EndsWith("_C", path, StringComparison.Ordinal));
        Assert.NotEmpty(rope.BlockedOn);
    }

    [RealDataFact]
    public void Cameras_hold_what_their_controls_do()
    {
        ItemCatalog items = Data.Items;
        Assert.SkipWhen(items.Cameras.IsEmpty, "The game data was extracted before it held the cameras.");
        CameraItemDefinition basic = items.Cameras.Single(camera => camera.TechnicalName == "DA_Item_BasicCamera");
        CameraItemDefinition advanced = items.Cameras.Single(camera => camera.TechnicalName == "DA_Item_Camera");

        Assert.Equal(2, items.Cameras.Length);
        Assert.All(items.Cameras, camera => Assert.Equal(items.ByTechnicalName[camera.TechnicalName].ItemClass, camera.ItemClass));
        Assert.All(items.Cameras, camera => Assert.Equal((24.0, 200.0, 40.0, 36.0), (camera.FocalLength.Minimum, camera.FocalLength.Maximum, camera.DefaultFocalLength, camera.SensorWidth)));
        Assert.All(items.Cameras, camera => Assert.Contains(camera.DefaultAperture, camera.Apertures));
        Assert.Equal((false, false, 2), (basic.ManualFocus, basic.ApertureControl, basic.Filters));
        Assert.Equal((true, true, 4), (advanced.ManualFocus, advanced.ApertureControl, advanced.Filters));
    }

    [RealDataFact]
    public void Gadgets_hold_the_power_costs_of_their_classes()
    {
        Assert.Equal(
            [
                ("DA_Item_ARCFriendifierGadgetV2", 10.0, 5.0, false, 0.35, true),
                ("DA_Item_BasicCamera", 0.0, 0.0, false, 0.35, true),
                ("DA_Item_Camera", 0.0, 0.0, false, 0.35, true),
                ("DA_Item_CommonBinoculars", 0.0, 10.0, false, 0.35, true),
                ("DA_Item_GrapplingHook", 0.0, 0.0, false, 0.35, true),
                ("DA_Item_IntegratedBinoculars", 0.0, 10.0, false, 0.35, true),
                ("DA_Item_MetalDetector_01", 20.0, 1.25, false, 0.35, true),
                ("DA_Item_MetalDetector_02", 20.0, 1.25, false, 0.35, true),
                ("DA_Item_PoweredDescender", 20.0, 15.0, true, 0.2, true),
                ("DA_Item_SnapHook", 60.0, 0.0, false, 0.35, true),
                ("DA_Item_TetherGun", 55.0, 0.0, false, 0.35, false),
            ],
            Data.Items.GadgetItems.Select(gadget => (gadget.TechnicalName, gadget.ActivationCost, gadget.ContinuousCost,
                gadget.UseActivationDelay, gadget.ActivationDelay, gadget.ShouldAutomaticallyConsumeActivationCost)));
    }

    [RealDataFact]
    public void The_vita_spray_heals_ten_times_a_second_as_far_as_its_shape_reaches()
    {
        Assert.SkipWhen(Data.Items.HealthSprays.IsEmpty, "The game data was extracted before it held the sprays that heal.");
        HealthSprayDefinition spray = Assert.Single(Data.Items.HealthSprays);
        Assert.Equal(("DA_Item_HealthSpray", Data.Items.ByTechnicalName["DA_Item_HealthSpray"].ItemClass), (spray.TechnicalName, spray.ItemClass));
        Assert.Equal((1.0, 0.1, 0.066, 0.066), (spray.HealthPerApplication, spray.ApplicationPeriod, spray.WearPerSecond, spray.SecondaryWearPerSecond));
        Assert.Equal((110.0, 60.0, 2.5), (spray.Reach.ForwardsOffset, spray.Reach.UpwardsOffset, spray.Reach.Scale));

        // Upright, with its narrow end on top.
        Assert.Equal([new SprayBall(new Vector3D(0, 0, -25), 35.86), new SprayBall(new Vector3D(0, 0, 25), 13.76)], spray.Reach.Balls);
    }

    [RealDataFact]
    public void The_flame_spray_burns_ten_times_a_second_until_it_is_removed()
    {
        Assert.SkipWhen(Data.Items.FlameSprays.IsEmpty, "The game data was extracted before it held the sprays that burn.");
        FlameSprayDefinition spray = Assert.Single(Data.Items.FlameSprays);
        Assert.Equal(("DA_Item_SprayCan_Fire", Data.Items.ByTechnicalName["DA_Item_SprayCan_Fire"].ItemClass), (spray.TechnicalName, spray.ItemClass));
        GameplayEffectDefinition burn = spray.Burn.Definition;
        Assert.Equal((1.3, GameplayEffectDurationPolicy.Infinite, true), (spray.Burn.Damage, burn.DurationPolicy, burn.ExecutePeriodicOnApplication));
        Assert.Equal(0.1, burn.Period, 1e-6);
        Assert.Equal([GameNames.BurningTags.Burning], burn.GrantedTags);
        Assert.Equal((0.05, 110.0, 60.0, 4.5), (spray.WearPerSecond, spray.Reach.ForwardsOffset, spray.Reach.UpwardsOffset, spray.Reach.Scale));
        Assert.Equal([new SprayBall(new Vector3D(0, 0, 22), 26), new SprayBall(new Vector3D(0, 0, -33), 50)], spray.PartBalls);
    }

    [RealDataFact]
    public void Every_gun_has_one_bash()
    {
        string[] guns = [.. Data.Items.All.Where(item => Data.Items.FirearmsByClass.ContainsKey(item.ItemClass)).Select(item => item.ItemClass).Distinct()];
        MeleeAttackDefinition[] bashes = [.. guns.Select(gun => Assert.Single(Data.Items.MeleeAttacksByClass[gun]))];

        Assert.NotEmpty(bashes);
        Assert.Equal((15.0, 20.0, 20.0, false), Assert.Single(bashes.Select(bash => (bash.Damage, bash.DamageRadius, bash.StaminaCost, bash.CanCombo)).Distinct()));
        Assert.Equal([(0.37, 0.1, 0.4), (0.37, 0.1, 0.65)],
            bashes.Select(bash => (bash.WindUpSeconds, bash.DamageSeconds, bash.RecoverySeconds)).Distinct().Order());
    }

    [RealDataFact]
    public void The_raider_tool_has_every_melee_attack()
    {
        Dictionary<string, MeleeAttackDefinition> attacks = Data.Items.MeleeAttacksByClass[Names.RaiderTool.ItemClass].ToDictionary(attack => attack.Tag);

        Assert.Equal(GameNames.MeleeAttackTags.All.Order(), attacks.Keys.Order());
        Assert.Equal((25.0, 75.0, 20.0, true, 1.7),
            Assert.Single(attacks.Values.Select(attack => (attack.Damage, attack.DamageRadius, attack.StaminaCost, attack.CanCombo, attack.MaximumDelaySeconds)).Distinct()));
        Assert.Equal((-45.0, 45.0), Assert.Single(attacks.Values.Select(attack => (attack.MinimumPitch, attack.MaximumPitch)).Distinct()));
        // The weapon's path covers the whole attack.
        Assert.DoesNotContain(attacks.Values, attack => attack.SwingPositions.Count
            < (attack.WindUpSeconds + attack.DamageSeconds + attack.RecoverySeconds) * MeleeAttackDefaults.SwingPositionsPerSecond);
        Assert.Equal((0.5, 0.1, 1.0, 0.9, 1.0), Times(attacks[GameNames.MeleeAttackTags.Forward]));
        Assert.Equal((0.5, 0.1, 1.0, 0.9, 1.0), Times(attacks[GameNames.MeleeAttackTags.Vertical]));
        Assert.Equal((0.28, 0.1, 1.0, 0.7, 1.0), Times(attacks[GameNames.MeleeAttackTags.ForwardChained]));
        Assert.Equal((0.4, 0.1, 1.0, 0.7, 1.0), Times(attacks[GameNames.MeleeAttackTags.VerticalChained]));
        Assert.Equal((0.5, 0.1, 1.0, 1.4, 0.85), Times(attacks[GameNames.MeleeAttackTags.ExhaustedForward]));
        Assert.Equal((0.4, 0.1, 1.0, 1.2, 0.85), Times(attacks[GameNames.MeleeAttackTags.ExhaustedVerticalChained]));
        return;

        static (double, double, double, double, double) Times(MeleeAttackDefinition attack) =>
            (attack.WindUpSeconds, attack.DamageSeconds, attack.RecoverySeconds, attack.MinimumDelaySeconds, attack.SpeedScale);
    }

    [RealDataFact]
    public void The_network_tag_list_is_in_network_order_and_holds_the_tags_the_game_data_uses()
    {
        GameplayTagTable tags = Data.GameplayTags;

        Assert.Equal(tags.Tags, GameplayTagNetwork.Order(tags.Tags, []));
        Assert.Equal(GameplayTagNetIndex.BitsFor(tags.Tags.Length), tags.NetIndexBits);
        Assert.All(Data.Movement.GraphStateTags, tag => Assert.NotNull(tags.Find(tag)));
        Assert.Equal(
            [GameNames.NetworkTags.AbilityEmote, GameNames.NetworkTags.GameplayCueDamageBullet, GameNames.NetworkTags.GameplayCueDamageFall, GameNames.NetworkTags.GameplayCueDamagePoison],
            [.. new[] { Names.AbilityEmoteTag, Names.BulletDamageTag, Names.FallDamageTag, Names.PoisonDamageTag }.Select(tag => tags.Tags[tag.Index])]);
    }

    /// <summary>
    /// One missing, extra or misplaced tag shifts the indices after it, so the whole list is compared: by its length and by
    /// the checksum the engine keeps of its own list, which clients and servers must agree on.
    /// </summary>
    [RealDataFact]
    public void The_network_tag_list_is_the_games_own()
    {
        GameplayTagTable tags = Data.GameplayTags;

        Assert.All(NativeGameplayTags.Declared, tag => Assert.NotNull(tags.Find(tag)));
        Assert.Equal((19476, 0xb986cbddu), (tags.Tags.Length, EngineChecksum(tags.Tags)));
        Assert.Equal((ushort)5339, tags.Find(GameNames.DownedTags.DbnoStatus)!.Value.Index);
        Assert.Equal((ushort)5340, tags.Find(GameNames.DownedTags.DeadStatus)!.Value.Index);
    }

    /// <summary>The engine's checksum of a tag list: a CRC-32 over the lowercase names, four bytes per character.</summary>
    private static uint EngineChecksum(IEnumerable<string> tags)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in tags.SelectMany(tag => Encoding.UTF32.GetBytes(tag.ToLowerInvariant())))
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xedb88320 : crc >> 1;
            }
        }

        return ~crc;
    }

    [RealDataFact]
    public void Every_graph_tag_name_resolves_to_a_distinct_bit()
    {
        GraphTagBit[] bits = [.. typeof(GraphTagBits).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(property => (GraphTagBit)property.GetValue(Names.GraphTags)!)];

        Assert.NotEmpty(bits);
        Assert.Equal(bits.Length, bits.Select(bit => bit.Index).Distinct().Count());
        Assert.All(bits, bit => Assert.Equal(Data.Movement.GraphStateTags[bit.Index], bit.Tag));
    }

    [RealDataFact]
    public void The_dam_agrees_with_its_protocol_constants()
    {
        MapData dam = Data.Map(GameNames.Maps.Dam);

        Assert.Same(dam, Data.FindMap(GameNames.Maps.Dam));
        Assert.All(dam.DynamicLootGroups.SelectMany(group => group.Spawners), spawner => Assert.Contains(spawner, dam.DynamicLootSpawners));
        Assert.Equal(dam.Rounds.Select(round => round.Package), RoundConfigurationAssets.Regular);
        Assert.All(dam.ExtractionModels.Values, model => Assert.Equal(
            ExtractionClasses.Of(model.Kind).Buttons.Select(button => (button.Component, button.Role)), model.Buttons.Select(button => (button.Component, button.Role))));
        Assert.All(dam.LightingScenarios, scenario => Assert.Single(dam.DataLayers, layer => layer.Asset.Split('.')[0] == scenario.DataLayerPackage));
        Assert.All(dam.RoundLightingGroups.Values.SelectMany(group => group), choice => Assert.Contains(dam.LightingScenarios, scenario => scenario.Tag == choice.Tag));
        Assert.All(dam.Doors, door => Assert.Contains(door.Cell, dam.StreamingCells));
        Assert.Contains(dam.PlayerStarts, start => start.Tags.Contains(RaidProtocol.GameModeTag));
    }

    [RealDataFact]
    public void The_dam_has_four_raider_hatches_unlocked_with_a_catalogue_key()
    {
        MapData dam = Data.Map(GameNames.Maps.Dam);

        Assert.Equal(["OldBaron", "PumpHouse", "Spillway", "Sunroof"], dam.Hatches.Select(hatch => hatch.DataAsset.Split('_')[^1]).Order());
        Assert.All(dam.Hatches, hatch => Assert.InRange(hatch.Location.Z, -50000, -35000));
        DoorUnlockItem key = Assert.Single(dam.ExtractionHatch.UnlockItems);
        Assert.Equal((1, true), (key.Amount, key.Consume));
        Assert.Contains(Data.Items.All, item => item.ItemClass == key.ItemClass);
        string animation = dam.ExtractionHatch.Extract.AnimationContainer!;
        Assert.Contains(Data.Movement.InteractionAnimationContainers, container => container.Path == $"{animation}.{animation.Split('/')[^1]}");
    }

    [RealDataFact]
    public void Every_multi_probe_point_has_its_own_landing_spots_and_known_animations()
    {
        Assert.All(Data.Maps, map =>
        {
            Assert.Equal(map.MultiProbes.IsEmpty, map.MultiProbeModel is null);
            MultiProbeLandingSpot[] spots = [.. map.MultiProbes.SelectMany(point => point.LandingSpots)];
            Assert.Equal(spots.Length, spots.Select(spot => spot.Actor).Distinct().Count());
            if (map.MultiProbeModel is not { } model)
            {
                return;
            }

            Assert.True(model.EarlyDepartureSeconds < model.OpenSeconds && model.ExtractionDelaySeconds < model.DepartureSeconds);

            // Three pods around the capsule, whose characters face its middle. It leans over by more than half a right angle until they are out.
            Assert.Equal([-90, 140, 40], model.SeatYaws);
            Assert.Equal(0, model.DepartureTilt.At(0).Roll);
            Assert.InRange(model.DepartureTilt.At(model.ExtractionDelaySeconds).Roll, 45, 60);
            string?[] animations = [model.Enter.AnimationContainer, model.Enter.DownedAnimationContainer, model.Abort.AnimationContainer, model.Reenter.AnimationContainer];
            Assert.All(animations, animation => Assert.Contains(Data.Movement.InteractionAnimationContainers,
                container => container.Path == $"{animation}.{animation!.Split('/')[^1]}"));
        });
    }

    /// <summary>From a swing door to the one gate of the size of a tunnel.</summary>
    [RealDataFact]
    public void Every_door_says_how_long_it_takes_to_open()
    {
        double[] seconds = [.. Data.Maps.SelectMany(map => map.Doors).Select(door => Assert.NotNull(door.OpeningSeconds))];

        Assert.All(seconds, opening => Assert.InRange(opening, 0.8, 80));
        Assert.Single(seconds, 80.0);
        Assert.All(Data.Maps.SelectMany(map => map.Doors).Where(door => door.MetroTag is not null), barrier => Assert.Equal(4, barrier.OpeningSeconds));
        Assert.All(Data.Maps.SelectMany(map => map.Doors).Where(door => door.Bunker is not null), entrance => Assert.Equal(10, entrance.OpeningSeconds));
    }

    /// <summary>The boxes stand in the doorways, so close to the buttons; ARCs do not stop the doors of the bunker.</summary>
    [RealDataFact]
    public void Some_doors_do_not_close_on_anyone()
    {
        DoorPlacement[] stopping = [.. Data.Maps.SelectMany(map => map.Doors).Where(door => door.StopsClosing is not null)];

        Assert.Contains(stopping, door => door.StopsClosing!.Arcs);
        Assert.Contains(stopping, door => door.Bunker is not null);
        Assert.All(stopping, door =>
        {
            (TriggerBox box, bool arcs) = door.StopsClosing!;
            Assert.False(arcs && door.Bunker is not null);
            Assert.All([box.HalfExtent.X, box.HalfExtent.Y, box.HalfExtent.Z], half => Assert.InRange(half, 5, 400));
            Vector3D button = Assert.NotNull(door.ButtonPlaces?.Exterior);
            Assert.InRange(Math.Max(Math.Abs(button.X - box.Center.X), Math.Abs(button.Y - box.Center.Y)), 0, 450);
        });
        Assert.All(Data.Maps.SelectMany(map => map.Doors).Where(door => door.MetroTag is not null), barrier => Assert.Null(barrier.StopsClosing));
    }

    [RealDataFact]
    public void The_hidden_bunker_has_one_entrance_for_its_condition_and_one_that_takes_a_key()
    {
        MapData map = Assert.Single(Data.Maps, map => map.Doors.Any(door => door.Bunker is not null));
        DoorPlacement[] mains = [.. map.Doors.Where(door => door.Bunker is not null).OrderBy(door => door.StartAsPowered)];

        // The condition's gets power from its antennas, that of the other raids has it from the start.
        Assert.Equal([false, true], mains.Select(door => door.StartAsPowered));
        Assert.Equal(2, mains.Select(door => door.DataLayer).OfType<string>().Distinct().Count());
        Assert.All(mains, main =>
        {
            Assert.True(main.StartAsLocked);
            Assert.True(Assert.Single(main.UnlockItems).Consume);
            DoorPlacement[] others = [.. map.Doors.Where(door => door.Cell == main.Cell && main.Bunker!.SecondaryDoors.Contains(door.Actor))];
            Assert.Equal(2, others.Length);
            Assert.All(others, door => Assert.Equal((true, false, main.DataLayer), (door.StartAsLocked, door.StartAsPowered, door.DataLayer)));
        });
    }

    [RealDataFact]
    public void The_antennas_of_the_hidden_bunker_power_its_main_entrance()
    {
        MapData map = Assert.Single(Data.Maps, map => map.HiddenBunker is not null);
        HiddenBunker bunker = map.HiddenBunker!;

        Assert.Equal([5, 8, 11, 11], bunker.Spots.CountBy(spot => spot.Direction).Select(count => count.Value).Order());
        Assert.Equal(Enum.GetValues<BunkerDirection>().Length, bunker.Relay.ActivationsRequired);
        Assert.Equal((StandardInteractionType.Hold, 6.0, 40.0, StandardInteractionType.Press, 2.0),
            (bunker.Request.Type, bunker.Request.HoldSeconds, bunker.RequestSeconds, bunker.Activation.Type, bunker.Activation.HoldSeconds));
        Assert.Contains(bunker.Waves.EnemyTable, Data.EnemyTables.Keys);
        Assert.Equal(2, bunker.Waves.Count);
        Assert.All(bunker.Spots, spot => Assert.InRange(Distance(spot.Interaction, default), 1, 250));

        DoorPlacement door = Assert.Single(map.Doors, door => door.Cell == bunker.Relay.DoorCell && door.Actor == bunker.Relay.Door);
        Assert.Equal((true, false, 60.0), (door.StartAsLocked, door.StartAsPowered, door.Bunker!.OpenDelaySeconds));
    }

    [RealDataFact]
    public void The_locked_gate_opens_with_the_codes_of_four_consoles()
    {
        MapData map = Assert.Single(Data.Maps, map => !map.PowerCircuits.IsEmpty);
        PowerCircuit gate = Assert.Single(map.PowerCircuits);

        Assert.Equal((4, 4), (gate.Relay.ActivationsRequired, gate.Switches.Length));
        Assert.All(gate.Switches, console => Assert.True(Assert.Single(console.RequiredItems) is { Amount: 1, Consume: true }));
        string[] codes = [.. gate.Switches.Select(console => console.RequiredItems[0].ItemClass).Distinct(StringComparer.Ordinal)];
        Assert.Equal(4, codes.Length);
        Assert.All(codes, code => Assert.Contains(Data.Items.All, item => item.ItemClass == code));

        DoorPlacement[] doors = [.. gate.Doors.Select(door => Assert.Single(map.Doors, placed => placed.Cell == door.Cell && placed.Actor == door.Actor))];
        Assert.Equal(7, doors.Length);
        Assert.All(doors, door => Assert.Equal((false, gate.DataLayer), (door.StartAsPowered, door.DataLayer)));
        Assert.Single(doors, door => door.StartAsLocked);
    }

    [RealDataFact]
    public void Two_generators_take_a_fuel_cell_and_power_the_doors_of_the_launch_towers()
    {
        MapData map = Assert.Single(Data.Maps, map => !map.PowerGenerators.IsEmpty);
        Assert.Equal(2, map.PowerGenerators.Length);
        Assert.All(map.PowerGenerators, generator =>
        {
            string tag = Assert.Single(generator.Box.Accepts);
            Assert.Contains(Data.Carryables, carryable => carryable.Has(tag));
            Assert.EndsWith(".SM_FuseBattery_01_A", generator.Box.Mesh, StringComparison.Ordinal);
            Assert.Equal((StandardInteractionType.Press, StandardInteractionType.Press), (generator.Box.Interaction.Type, generator.Switch.Type));
            Assert.InRange(Distance(generator.Box.Location, generator.SwitchLocation), 100, 250);

            Assert.Equal(2, generator.Doors.Length);
            Assert.All(generator.Doors, door =>
            {
                DoorPlacement placed = Assert.Single(map.Doors, placed => placed.Cell == door.Cell && placed.Actor == door.Actor);
                Assert.Equal((true, false, true, generator.DataLayer), (placed.StartAsSealed, placed.StartAsPowered, placed.BreachOpensDoor, placed.DataLayer));
            });
        });

        // No other door of the game starts barricaded without power.
        Assert.Equal(4, Data.Maps.SelectMany(other => other.Doors).Count(door => door is { StartAsSealed: true, StartAsPowered: false }));
    }

    [RealDataFact]
    public void A_Harvester_has_three_doors_held_open_and_fifteen_lockers()
    {
        MapData[] maps = [.. Data.Maps.Where(map => !map.Harvesters.IsEmpty)];
        Assert.NotEmpty(maps);
        Assert.All(maps, map =>
        {
            Harvester harvester = Assert.Single(map.Harvesters);
            Assert.Equal(15, harvester.Lockers.Length);
            Assert.All(harvester.Lockers, locker =>
            {
                Assert.Equal((StandardInteractionType.Hold, 5.0, true), (locker.Breach.Type, locker.Breach.HoldSeconds, locker.KeepsProgress));
                Assert.Equal("Loot.Activity.Harvester.SimpleLootContainer_01", locker.LootType);
                Assert.InRange(locker.SlotCount, 1, 64);
                Assert.InRange(Distance(locker.BreachLocation, locker.SearchLocation), 0, 200);
                Assert.InRange(Distance(locker.BreachLocation, locker.AlignmentLocation), 0, 200);
            });

            DoorPlacement[] doors = [.. map.Doors.Where(door => door.Held is not null)];
            Assert.Equal(3, doors.Length);
            Assert.All(doors, door => Assert.Equal((harvester.Cell, harvester.DataLayer), (door.Cell, door.DataLayer)));
            Assert.All(doors, door => Assert.Equal(new HeldDoor(Exterior: new DoorHold(0.2, 3), Interior: new DoorHold(0.8, 3), OpenSeconds: 5), door.Held));
        });
    }

    [RealDataFact]
    public void The_core_of_a_Harvester_has_three_boxes_twelve_weak_points_and_three_containers()
    {
        Harvester[] harvesters = [.. Data.Maps.SelectMany(map => map.Harvesters)];
        Assert.NotEmpty(harvesters);
        Assert.All(harvesters, harvester =>
        {
            HarvesterCore core = harvester.Core;
            Assert.Equal((HarvesterCoreClasses.DefaultVenting, 3.0), (core.Venting, core.OpeningSeconds));
            Assert.Equal((3, 3), (core.Heat.Boxes.Length, core.Heat.Capsules.Length));
            Assert.All(core.Heat.Boxes, box => Assert.InRange(Distance(box.Center, core.Heat.Source), 1, 1000));
            Assert.All(core.Heat.Capsules, capsule => Assert.InRange(Distance(capsule.Center, core.Heat.Source), 1, 1000));
            Assert.Equal(3, core.Sectors.Length);
            Assert.All(core.Sectors, sector =>
            {
                Assert.Equal((StandardInteractionType.Hold, 1.5, 5.0), (sector.Box.Button.Type, sector.Box.Button.HoldSeconds, sector.Box.OpenSeconds));
                Assert.Contains(Data.Carryables, carryable => sector.Box.Drop.Accepts.Any(carryable.Has));
                Assert.Equal(4, sector.WeakPoints.Length);
                Assert.All(sector.WeakPoints, point => Assert.Equal(100, point.Health));
            });
            Assert.Equal(["Loot.Activity.Harvester.Core.01", "Loot.Activity.Harvester.Core.02", "Loot.Activity.Harvester.Core.02"], core.Containers.Select(container => container.LootType));
            Assert.All(core.Containers, container => Assert.InRange(container.SlotCount, 1, 64));

            // All of it is in one room.
            Assert.All(core.Sectors, sector => Assert.InRange(Distance(sector.Box.ButtonLocation, core.Containers[0].Location), 1, 5000));
        });
    }

    [RealDataFact]
    public void Extractors_land_on_four_maps()
    {
        MapData[] maps = [.. Data.Maps.Where(map => !map.LandedExtractors.IsEmpty)];
        Assert.Equal(4, maps.Length);

        // The same places twice: for the condition, and for a round that brings the first one later.
        Assert.All(maps, map => Assert.Equal([90, 550], map.LandedExtractors.Select(landings => landings.FirstSeconds).Order()));
        Assert.All(maps.SelectMany(map => map.LandedExtractors), landing =>
        {
            Assert.Equal((10.0, 240.0), (landing.ApproachSeconds, landing.IntervalSeconds));
            Assert.InRange(landing.Spots.Length, 7, 8);
            ExtractorDesign extractor = landing.Extractor;
            Assert.InRange(extractor.LandingSeconds, 38, 38.5);
            Assert.Equal((false, 18.0, 10.0, 15, 420.0), (extractor.StartsOpen, extractor.OpenSeconds, extractor.ClosedSeconds, extractor.Openings, extractor.WorkingSeconds));
            Assert.Equal([0.75, 0.85, 0.97, 0.98, 0.99, 1], extractor.LaunchFractions.Select(fraction => Math.Round(fraction, 4)));
            Assert.Equal(3, extractor.EnemyTables.Length);
            Assert.All(extractor.EnemyTables, table => Assert.Contains(table, Data.EnemyTables.Keys));
            Assert.Equal(ExtractorClasses.Hatches.Select(parts => (parts.Interaction, parts.Container)), extractor.Hatches.Select(hatch => (hatch.Interaction, hatch.Container)));
            Assert.All(extractor.Hatches, hatch => Assert.Equal((8.0, true, true, "Loot.Activity.Extractor"), (hatch.HoldSeconds, hatch.KeepsProgress, hatch.EquipsRaiderTool, hatch.LootType)));
            Assert.All(extractor.Hatches, hatch => Assert.InRange(hatch.Location.Z, 450, 550));
            Assert.Equal(3, extractor.Hatches.Select(hatch => hatch.Location).Distinct().Count());
        });
    }

    [RealDataFact]
    public void Probes_land_on_five_maps()
    {
        Assert.SkipWhen(Data.LandedProbes.Count == 0, "The game data was extracted before it held the ARC Probes that land.");

        Assert.Equal(LandedProbeClasses.Blueprints, Data.LandedProbes.Keys.Select(type => type[..type.LastIndexOf('.')]).Order(StringComparer.Ordinal));
        Assert.All(Data.LandedProbes.Values, probe =>
        {
            Assert.InRange(probe.LandingSeconds, 36, 38);
            Assert.InRange(probe.LiftoffSeconds, 19, 21);
            Assert.Equal((15.0, true), (probe.Probe.Husk.Breach!.Interaction.HoldSeconds, probe.Probe.Husk.Breach.KeepsProgress));
            Assert.Equal([8, 10, 10], probe.Probe.Husk.Containers.Select(container => container.Container.SlotCount));
            Assert.Contains(probe.Probe.Husk.Containers[0].Container.LootType, LandedProbeClasses.LootTypes);
            Assert.Contains(probe.Probe.Alarm!.EnemyTable, Data.EnemyTables.Keys);
        });

        MapData[] maps = [.. Data.Maps.Where(map => !map.ProbeLandings.IsEmpty)];
        Assert.Equal(5, maps.Length);

        // The condition has both kinds everywhere.
        Assert.All(maps, map => Assert.Equal(2, map.ProbeLandings.Where(landings => landings.Rounds.Contains("ProbeHeist")).Select(landings => landings.Class).Distinct().Count()));
        Assert.All(maps.SelectMany(map => map.ProbeLandings), landings =>
        {
            Assert.Contains(landings.Class, Data.LandedProbes.Keys);
            Assert.True(landings.ActivationEvent is null or LandedProbeClasses.MidpointEvent);
            Assert.InRange(landings.MinSeconds, 30, landings.MaxSeconds);
            Assert.InRange(landings.ApproachSeconds, 0, 30);
            Assert.InRange(landings.Spots.Length, 18, 32);
            Assert.Equal(landings.Spots.Length, landings.Spots.Select(spot => spot.Location).Distinct().Count());
        });
    }

    [RealDataFact]
    public void Ten_panels_in_two_groups_hold_an_Emperor_Beacon()
    {
        MapData[] maps = [.. Data.Maps.Where(map => map.BeaconPanels is not null)];
        Assert.SkipWhen(maps.Length == 0, "The game data was extracted before it held the panels with Emperor Beacons, or without their map.");

        MapData map = Assert.Single(maps);
        BeaconPanels panels = map.BeaconPanels!;
        Assert.EndsWith("/RoundConfiguration_Redirection.RoundConfiguration_Redirection", map.DataLayers.Single(layer => layer.Name == panels.DataLayer).Asset, StringComparison.Ordinal);
        Assert.Equal((80.0, 100.0, 230.0), (panels.ShortestWaitSeconds, panels.LongestWaitSeconds, panels.OpenSeconds));
        Assert.InRange(panels.OpeningSeconds, 0.5, 10);
        Assert.Equal(("Loot.Activity.CalibratedTransmitter", 1), (panels.Container.LootType, panels.Container.SlotCount));
        Assert.Equal([5, 5], panels.Panels.GroupBy(panel => panel.Group, StringComparer.Ordinal).Select(group => group.Count()));
        Assert.Equal(10, panels.Panels.Select(panel => panel.Actor).Distinct(StringComparer.Ordinal).Count());
        Assert.All(panels.Panels, panel =>
        {
            Assert.InRange(panel.Scale, 0.9, 1.6);
            Assert.InRange(Distance(panel.SearchLocation, panel.Location), 100, 300);
            Assert.InRange(Distance(panel.Lid.Center, panel.Location), 0, 500);
        });
    }

    [RealDataFact]
    public void A_box_that_brings_ARCs_stands_on_each_launch_tower()
    {
        MapData[] maps = [.. Data.Maps.Where(map => map.LaunchTowerBoxes is not null)];
        Assert.SkipWhen(maps.Length == 0, "The game data was extracted before it held the boxes on the launch towers, or without their map.");

        MapData map = Assert.Single(maps);
        LaunchTowerBoxes boxes = map.LaunchTowerBoxes!;
        Assert.Equal((StandardInteractionType.Hold, 5.0, 60.0), (boxes.Unlock.Type, boxes.Unlock.HoldSeconds, boxes.WaitSeconds));
        Assert.Equal((3, 20.0), (boxes.Waves.Count, boxes.Waves.DelaySeconds));
        Assert.Contains(boxes.Waves.EnemyTable, Data.EnemyTables.Keys);
        Assert.Equal(LaunchTowerBoxClasses.LootType, boxes.Container.LootType);
        Assert.InRange(boxes.Container.SlotCount, 1, 64);
        Assert.InRange(Distance(boxes.UnlockLocation, default), 50, 300);
        Assert.InRange(Distance(boxes.Container.Location, default), 0, 300);

        // One box to a tower, above the generator that opens it.
        Assert.Equal(map.PowerGenerators.Length, boxes.Spots.Length);
        Assert.All(map.PowerGenerators, generator => Assert.Single(boxes.Spots, spot =>
            spot.Location.Z > generator.SwitchLocation.Z && Distance(spot.Location with { Z = generator.SwitchLocation.Z }, generator.SwitchLocation) < 2200));
    }

    [RealDataFact]
    public void The_objects_placed_for_quests_are_in_the_maps_levels_and_name_what_they_count_for()
    {
        MapData[] maps = [.. Data.Maps.Where(map => !map.QuestObjects.IsEmpty)];
        Assert.SkipWhen(maps.Length == 0, "The game data was extracted before it held the quest objects, or without their maps.");

        Assert.All(maps, map =>
        {
            Assert.Equal(map.QuestObjects.Length, map.QuestObjects.Select(item => (item.Cell, item.Actor)).Distinct().Count());
            Assert.All(map.QuestObjects, item =>
            {
                Assert.True(item.Cell == map.MapPackage || map.StreamingCells.Contains(item.Cell), item.Cell);
                Assert.NotEmpty(item.Interactions);
                Assert.All(item.Interactions, interaction => Assert.NotEmpty(interaction.Quests));

                // Everyone may search the containers the map places, whatever a search counts for.
                Assert.DoesNotContain(map.PlacedLoot, loot => loot.Cell == item.Cell && loot.Actor == item.Actor);
            });
        });
    }

    [RealDataFact]
    public void What_a_map_holds_for_quests_has_a_number_a_goal_can_name()
    {
        Assert.SkipWhen(Data.QuestTargets.ById.Count == 0, "The game data was extracted before it held what the goals of quests stand for.");
        Dictionary<string, QuestTargetKind> kinds = Data.QuestTargets.ById.Values.ToDictionary(target => target.Name, target => target.Kind, StringComparer.Ordinal);

        Assert.All(Data.Maps, map =>
        {
            Assert.All(map.QuestUses.SelectMany(item => item.Interactions), interaction =>
            {
                Assert.All(interaction.Quests, quest => Assert.Equal(QuestTargetKind.Interaction, kinds[quest]));
                Assert.True(!interaction.Limited || interaction is { Location: not null, Interaction: not null });
                Assert.True(interaction.Item is not { } item || Data.Items.ByTechnicalName.ContainsKey(item.Item), interaction.Item?.Item);
            });
            Assert.All(map.QuestAreas.All, area => Assert.All(area.Quests, quest => Assert.Equal(QuestTargetKind.Area, kinds[quest])));
            Assert.All(map.QuestPhotoTargets, target => Assert.All(target.Quests, quest => Assert.Equal(QuestTargetKind.Photo, kinds[quest])));
        });
        Assert.All(Data.QuestTargets.Classes.Values.SelectMany(interactions => interactions).SelectMany(interaction => interaction.Quests),
            quest => Assert.Equal(QuestTargetKind.Interaction, kinds[quest]));
    }

    [RealDataFact]
    public void The_wrecks_a_map_places_are_searched_with_a_hold_and_a_Baron_after_its_breach()
    {
        MapData[] maps = [.. Data.Maps.Where(map => map.Husks is not null)];
        Assert.SkipWhen(maps.Length == 0, "The game data was extracted before it held the wrecks, or without their maps.");

        Assert.All(maps, map =>
        {
            Husks husks = map.Husks!;
            Assert.Equal(husks.Models.Length, husks.Placed.Select(husk => husk.Model).Distinct().Count());
            Assert.All(husks.Placed, husk =>
            {
                HuskModel model = husks.Models[husk.Model];
                Assert.Equal((model.Breach is null, model.Containers.Length), (husk.Breach is null, husk.Searches.Length));

                // Its own container replaces the one its mesh has a socket for.
                Assert.DoesNotContain(map.LootSockets, socket => socket.Cell == husk.Cell && socket.Actor == husk.Actor);
            });
        });

        Dictionary<string, HuskModel> models = maps.SelectMany(map => map.Husks!.Models).DistinctBy(model => model.Class).ToDictionary(model => HuskClasses.Blueprints.Single(blueprint =>
            model.Class.StartsWith($"{blueprint}.", StringComparison.Ordinal)).Split('/')[^1], StringComparer.Ordinal);
        Assert.All(models, entry => Assert.All(entry.Value.Containers, container => Assert.Contains(container.Container.LootType, HuskClasses.LootTypes)));
        if (Data.OtherMaps.IsEmpty)
        {
            Assert.Equal(HuskClasses.Blueprints.Count, models.Count);
        }

        AssertHold("BP_ARCHusk_Medium_WA", 1, 4.5);
        AssertHold("BP_ARCHusk_Small_WA", 1, 2.5);
        AssertHold("BP_HuskPile", 6, 5);
        AssertHold("BP_Husk_BaronHead_WA", 1, 0);
        if (!models.TryGetValue("BP_Husk_BaronHead_WA", out HuskModel? baron))
        {
            return;
        }

        Assert.Equal((8.0, true), (baron.Breach!.Interaction.HoldSeconds, baron.Breach.KeepsProgress));
        Assert.NotNull(Data.Loot.FindBreachItemList(baron.Breach.BreachItems!));
        return;

        void AssertHold(string name, int containers, double seconds)
        {
            if (!models.TryGetValue(name, out HuskModel? model))
            {
                return;
            }

            Assert.Equal((containers, name == "BP_Husk_BaronHead_WA"), (model.Containers.Length, model.Breach is not null));
            Assert.All(model.Containers, container => Assert.Equal((seconds, seconds > 0), (container.Container.HoldSeconds, container.Container.EquipsRaiderTool)));
            Assert.Equal(containers, model.Containers.Select(container => container.Container.Container).Distinct(StringComparer.Ordinal).Count());
        }
    }

    [RealDataFact]
    public void An_Emperor_Beacon_calls_a_drop_with_debris()
    {
        Assert.SkipWhen(Data.Items.EmperorBeacons.IsEmpty, "The game data was extracted before it held the Emperor Beacons.");

        Assert.All(Data.Items.EmperorBeacons, beacon =>
        {
            Assert.Equal(("DA_Item_Transmitter", Data.Items.ByTechnicalName["DA_Item_Transmitter"].ItemClass), (beacon.TechnicalName, beacon.ItemClass));
            Assert.Equal((2.5, true, 7.0, 4.0), (beacon.HoldDuration, beacon.ConsumedOnUse, beacon.DropSeconds, beacon.DebrisLeadSeconds));
            Assert.Equal((true, 30.0, 300.0, true), (beacon.Placement.LevelOnly, beacon.Placement.MostSlope, beacon.Placement.GroundTrace, beacon.Placement.AlignWithAim));
            Assert.Equal(new BeaconClearance(4000, 30200, 500, 250), beacon.Clearance);
        });

        BeaconDrop drop = Assert.Single(Data.Items.EmperorBeacons).Drop;
        Assert.Equal((15.0, 10.0, 5.0, 12, "Loot.Activity.Redirection.TransmitterDrop"), (drop.LandingSeconds, drop.LockedSeconds, drop.Container.HoldSeconds, drop.Container.SlotCount, drop.Container.LootType));
        Assert.Equal([(6, 2.0), (5, 3.0), (4, 4.0)], drop.Stacks.Select(stacks => (stacks.Target, stacks.Weight)));
        Assert.Equal((100.0, 500.0), (drop.Landing.Damage.Amount, drop.Landing.Area.Radius));
        Assert.NotNull(drop.Landing.Push);

        BeaconDebrisFall debris = drop.Debris;
        Assert.Equal((27, 2.0, 15.0, 200.0, 2800.0), (debris.Count, debris.LatestSeconds, debris.EarliestSeconds, debris.NearestDistance, debris.FarthestDistance));
        Assert.Equal((4.0, 1.0), (debris.MediumWeight, debris.LargeWeight));
        Assert.Equal((2, 2), (debris.Medium.Length, debris.Large.Length));
        Assert.All(debris.Medium.Concat(debris.Large), piece => Assert.Equal((30.0, 500.0), (piece.Impact.Damage.Amount, piece.Impact.Area.Radius)));
        Assert.All(debris.Medium, piece => Assert.Null(piece.Container));
        Assert.All(debris.Large, piece => Assert.Equal("Loot.Activity.Harvester.SimpleLootContainer_01", piece.Container?.LootType));
    }

    [RealDataFact]
    public void The_hidden_bunker_has_consoles_to_download_data_from()
    {
        BunkerDownloads downloads = Assert.Single(Data.Maps, map => map.HiddenBunker is not null).HiddenBunker!.Downloads;

        Assert.Equal(8, downloads.Points.Length);
        Assert.Equal((60.0, 30.0, 240.0, 60.0),
            (downloads.DownloadSeconds, downloads.RetrieveSeconds, downloads.RebootAfterRetrievalSeconds, downloads.RebootAfterFailureSeconds));
        Assert.All([downloads.Start, downloads.Retrieve], interaction => Assert.Equal((StandardInteractionType.Hold, 3.0), (interaction.Type, interaction.HoldSeconds)));
        Assert.Contains(downloads.EnemyTable, Data.EnemyTables.Keys);
        Assert.Equal(120, downloads.EnemyCooldownSeconds);
        Assert.All(downloads.Points, point => Assert.InRange(Distance(point.InteractionLocation, point.Location), 1, 250));
        Assert.DoesNotContain(downloads.Points, point => point.Radius is < 800 or > 900);
        Assert.DoesNotContain(downloads.Points, point => Math.Abs(point.Centre.X - point.Location.X) + Math.Abs(point.Centre.Y - point.Location.Y) > point.Radius);
    }

    [RealDataFact]
    public void The_dam_exploit_prevention_areas_hold_the_locked_rooms_triggers()
    {
        MapData dam = Data.Map(GameNames.Maps.Dam);
        HashSet<(string, string)> areas = [.. dam.ExploitPreventionAreas.Select(area => (area.Cell, area.Actor))];

        Assert.Equal(10, dam.ExploitPreventionAreas.Length);
        Assert.All(dam.ExploitPreventionAreas, area => Assert.NotEmpty(area.Triggers));
        Assert.All(dam.ExploitPreventionAreas, area => Assert.Contains(area.Cell, dam.StreamingCells));
        Assert.All(dam.ExploitPreventionAreas.SelectMany(area => area.Triggers), box => Assert.True(box.HalfExtent is { X: > 0, Y: > 0, Z: > 0 }));
        Assert.All(dam.Doors.Where(door => door.ExploitPreventionArea is not null), door => Assert.Contains((door.Cell, door.ExploitPreventionArea!), areas));
    }

    [RealDataFact]
    public void Matchmaking_knows_every_raid_map_by_its_location()
    {
        Assert.Equal(
            [
                (GameNames.Maps.Dam, "TheDam", -636184135), (GameNames.Maps.BuriedCity, "BuriedCity", -1973721684),
                (GameNames.Maps.Spaceport, "Spaceport", 594749606), (GameNames.Maps.BlueGate, "TheBlueGate", 1519485851),
                (GameNames.Maps.StellaMontis, "MountainCompound", -2024805679), (GameNames.Maps.RivenTides, "RivenTides", -21263888),
                (GameNames.Maps.PendolaPass, "FrozenTrail", 1538747736),
            ],
            Data.RaidMaps.Select(map => (map.World, map.Scenario, map.LocationAssetId)));
        Assert.All(Data.Maps, map =>
        {
            RaidMap raidMap = Data.RaidMaps.Single(candidate => candidate.World == map.WorldName);
            Assert.Equal((map.MapPackage, map.GameMode.LocationTag), (raidMap.MapPackage, raidMap.LocationTag));
        });
    }

    [RealDataFact]
    public void Every_map_condition_has_its_rules()
    {
        Assert.Equal(RoundConfigurationAssets.MapConditions, Data.MapConditions.Values.Select(condition => condition.Package));
        Assert.All(Data.MapConditions.Values, condition =>
        {
            Assert.NotEqual(0, condition.AssetId);
            Assert.True(condition.MaxSessionLength > condition.FirstExtractionShutdown + condition.GracePeriod, condition.Key);
            Assert.False(condition.ContentQuery.Matches(["RoundConfiguration.Unknown"]), condition.Key);
            Assert.All(Data.Maps, map => Assert.NotEmpty(map.LightingsOf(condition)));
        });

        RoundConfiguration night = Data.MapConditions["NightRaid"];
        Assert.Equal((114037365, 1200, 2), (night.AssetId, night.FirstExtractionShutdown, night.ActiveExtractionPoints));
        Assert.Equal(-1860648044, Data.MapConditions["HarvestSeason"].AssetId);
        Assert.Equal((360, 2195), (Data.MapConditions["Frigate"].LateJoinSeconds, Data.MapConditions["Frigate"].MaxSessionLength));
        Assert.Equal(1.2, Data.MapConditions["Ceasefire"].ArcBudgetFactor);
        Assert.Equal(["Ceasefire"], Data.MapConditions.Values.Where(condition => condition.PvE).Select(condition => condition.Key));
        Assert.All(Data.Maps, map => Assert.DoesNotContain(map.Rounds, round => round.PvE));
        Assert.Equal(["Lighting.Night"], Data.Map(GameNames.Maps.Dam).LightingsOf(night).Select(choice => choice.Tag));
        Assert.Equal(Data.Map(GameNames.Maps.Dam).RaidLightings.Select(row => row.Tag),
            Data.Map(GameNames.Maps.Dam).LightingsOf(Data.Map(GameNames.Maps.Dam).Rounds[0]).Select(choice => choice.Tag));
    }

    [RealDataFact]
    public void The_map_conditions_bring_the_actors_and_the_cold_of_their_rounds()
    {
        Assert.Equal(["Blizzard", "Electromagnetic Storm", "Frigate", "Cold Snap", "Wind Storm"],
            Data.MapConditions.Values.Where(condition => condition.Actors is not null).OrderBy(condition => condition.Key, StringComparer.Ordinal).Select(condition => condition.Name));

        // A raider freezes after 96 seconds outdoors under Cold Snap; Snowblind is colder but slower.
        RoundConfiguration coldSnap = Data.MapConditions["Frostbite"];
        Assert.Equal(new ColdExposure(120, 30, 45, 30), coldSnap.Cold);
        Assert.Equal([ColdExposureMembers.ActorClass], coldSnap.Actors!.Select(actor => actor.ScriptClass));
        Assert.Equal(["/Script/Angelscript.ColdSnapCharacterComponent"], coldSnap.PlayerComponents);
        Assert.Equal(new ColdExposure(180, 8, 60, 8, 0.5, 60, 0.3), Data.MapConditions["Blizzard"].Cold);
        Assert.Equal(2, Data.MapConditions.Values.Count(condition => condition.Cold is not null));

        // Hurricane's wind comes and goes over a quarter of an hour and wears shields down. How Snowblind's pushes is not read.
        WindExposure wind = Data.MapConditions["WindStorm"].Wind!;
        Assert.Equal((14, 900, 0.1, 1), (wind.Intensity.Count, wind.Length, wind.ShieldDrain, wind.ShieldDrainSeconds));
        Assert.Single(Data.MapConditions.Values, condition => condition.Wind is not null);

        // Every map has indoor boxes; the maps the cold comes to say where it reaches indoors.
        Assert.All(Data.Maps, map => Assert.Contains(map.IndoorVolumes, volume => volume.Kind == IndoorVolumeKind.Indoor));
        Assert.All(Data.Maps.SelectMany(map => map.IndoorVolumes), volume => Assert.True(volume.HalfExtent is { X: > 0, Y: > 0, Z: > 0 }, volume.Actor));
        Assert.Equal((340, 16, 2), Count(Data.Map(GameNames.Maps.Dam)));
        return;

        static (int Indoor, int Cold, int Warm) Count(MapData map) => (
            map.IndoorVolumes.Count(volume => volume.Kind == IndoorVolumeKind.Indoor),
            map.IndoorVolumes.Count(volume => volume.Kind == IndoorVolumeKind.ColdOverride),
            map.IndoorVolumes.Count(volume => volume.Kind == IndoorVolumeKind.WarmOverride));
    }

    [RealDataFact]
    public void Pendola_Pass_has_its_flash_freezes_and_three_conditions_leave_them_out()
    {
        MapData pendola = Data.Map(GameNames.Maps.PendolaPass);
        Assert.SkipWhen(pendola.FlashFreezes is null, "The game data was extracted before it held the flash freezes.");
        FlashFreezes freezes = pendola.FlashFreezes!;
        Assert.All(Data.Maps.Where(map => map != pendola), map => Assert.Null(map.FlashFreezes));
        Assert.Equal((new NumberRange(110, 130), new NumberRange(170, 190), new NumberRange(50, 70), 4, 4),
            (freezes.StartSeconds, freezes.StormSeconds, freezes.WaitSeconds, freezes.FewestStorms, freezes.MostStorms));
        Assert.Equal(new ColdExposure(30, 45, 20, 45, 0.5, 60, 0.1), freezes.Cold);

        // Nine areas of 200 metres around, each with the door of a shelter, which opens with the power, and a lamp.
        Assert.Equal(9, freezes.Areas.Length);
        Assert.All(freezes.Areas, area => Assert.Equal((20000, 20000, 1, 1), (area.Radius, area.HalfHeight, area.Shelters.Length, area.Lamps.Length)));
        Assert.All(freezes.Areas.SelectMany(area => area.Shelters), shelter =>
        {
            Assert.True(shelter.OpensWithPower);
            Assert.False(Assert.Single(pendola.Doors, door => door.Cell == shelter.Cell && door.Actor == shelter.Actor).StartAsPowered);
        });

        DataLayer layer = pendola.DataLayers.Single(candidate => candidate.Name == freezes.DataLayer);
        Assert.Equal(DataLayerRuntimeState.Activated, layer.InitialRuntimeState);
        Assert.Equal(["Blizzard", "Frigate", "Redirection"], Data.MapConditions.Values
            .Where(condition => condition.ExcludedDataLayers?.Any(excluded => layer.Asset.StartsWith($"{excluded.Package}.", StringComparison.Ordinal)) == true)
            .Select(condition => condition.Key).Order(StringComparer.Ordinal));
    }

    [RealDataFact]
    public void The_electromagnetic_storm_has_its_lightning_and_its_storm_points()
    {
        LightningStorm storm = Data.MapConditions["ElectromagneticStorm"].Lightning!;
        Assert.Single(Data.MapConditions.Values, condition => condition.Lightning is not null);
        Assert.Equal((2.1, 80, 30, 6, 8, 45, 45), (storm.WarningSeconds, storm.PlayerChance, storm.ArcChance, storm.MostStorms, storm.MostStrikes, storm.ArcCooldownSeconds,
            storm.FossilEverySeconds));
        Assert.Equal((new NumberRange(15, 30), new NumberRange(40, 80), new NumberRange(5, 30)), (storm.BoltEverySeconds, storm.StormSeconds, storm.LeadDegrees));
        Assert.Equal((new ArcAttackDamage(ArcDamageType.Shock, 60), 500), (Assert.Single(storm.Impact.Damage), storm.Impact.Area.Radius));
        Assert.Equal((LightningEffect.Definition.EffectClass, 400), (storm.ShockEffect, storm.ShockRadius));
        Assert.Contains(Data.Items.All, item => item.DataAsset == storm.Fossil);

        // Three maps have places a storm stands over for the whole raid, which only come with the condition.
        Assert.Equal([2, 3, 4], Data.Maps.Select(map => map.StormPoints.Length).Where(count => count > 0).Order());
        Assert.All(Data.Maps.SelectMany(map => map.StormPoints), point => Assert.True(point is { Radius: > 0, DataLayer: not null }, point.Actor));
    }

    [RealDataFact]
    public void The_Frigate_comes_down_over_one_of_a_maps_places()
    {
        FrigateArrival frigate = Data.MapConditions["Frigate"].Frigate!;
        Assert.Single(Data.MapConditions.Values, condition => condition.Frigate is not null);
        Assert.Equal(("/Game/Pioneer/Interactables/Frigate/LI_FrigateBlockout_Packed", "BP_FrigateBlockout_C_0"), (frigate.Level, frigate.Ship));
        Assert.Equal((30, 60, 90), (frigate.DescentSeconds, frigate.ArrivesAfterSeconds, frigate.LandedAtSeconds));

        Assert.Equal([1, 1, 2, 3, 3, 3], Data.Maps.Select(map => map.FrigatePoses.Length).Where(count => count > 0).Order());
        Assert.Equal([0, 0, 157.5], Data.Maps.Single(map => map.WorldName == GameNames.Maps.Dam).FrigatePoses.Select(pose => pose.Yaw).Order());
    }

    [RealDataFact]
    public void The_Frigates_cannon_covers_the_ground_below_the_ship()
    {
        string cannon = Arcs.FrigateCannon.Class.Class;
        if (Data.MapConditions["Frigate"].Frigate!.CannonMount is not { } mount || !Data.ArcWeapons.ByClass.TryGetValue(cannon, out ArcWeaponSet? set))
        {
            Assert.Skip("The game data was extracted before it had the Frigate's cannon");
            return;
        }

        // It hangs upside down below the ship.
        Assert.Equal((-244.0, 2.4, -5124.6), (Math.Round(mount.Translation.X, 1), Math.Round(mount.Translation.Y, 1), Math.Round(mount.Translation.Z, 1)));
        Assert.InRange(Math.Abs(mount.Rotation.Y), 0.9999, 1.0001);

        ArcWeapon weapon = Assert.Single(set.Weapons);
        Assert.Equal((0, 0.0, 6.0, false), (weapon.CapabilityId, weapon.WindUpSeconds, weapon.WindDownSeconds, weapon.RequireTargetToStart));
        Assert.Equal((8000.0, 3.0, 400.0), (weapon.Ability.MuzzleSpeed, weapon.Ability.GravityScale, weapon.Ability.SpawnLocationOutOffset));
        Assert.Equal(new ArcAttackDamage(ArcDamageType.Explosive, 75), weapon.Damage);
        Assert.Equal([5, 6], weapon.Muzzles.Select(muzzle => muzzle.PartId));
        ArcBarrage barrage = weapon.Barrage!;
        Assert.Equal((800.0, true, true), (barrage.Area.Radius, barrage.Area.Occluded, barrage.HurtsOwner));
        Assert.Equal(new BlastSource(100, 1, 1, 1) { Lines = new BlastLines(0.5, 0.4, 0.1) }, barrage.Area.Source);
        Assert.Equal((4, 4, 1600.0, 0.12, 1500.0, 500.0), (barrage.Columns, barrage.Rows, barrage.CellSize, barrage.Jitter, barrage.ClusterRadius, barrage.CentreOffset));
        Assert.Equal((0.25, 1.75, 0.35, 0.5), (barrage.WarningInterval, barrage.WarningSeconds, barrage.ShotInterval, barrage.RowInterval));
        Assert.Equal(new ArcBarragePlayers(20000, 15, 60, 100, 2000, 0.5, 2), barrage.Players);

        ArcDamageModel model = Data.ArcDamage.ByClass[cannon];
        Assert.Equal(["Barrel_L", "Barrel_R"], model.Parts.Where(part => part.PartId is 5 or 6).Select(part => part.Bone));
    }

    [RealDataFact]
    public void Wind_blows_behind_the_eight_exhausts_of_the_Frigate()
    {
        if (Data.MapConditions["Frigate"].Frigate!.Winds is not { } winds)
        {
            Assert.Skip("The game data was extracted before it had the wind on the Frigate");
            return;
        }

        Assert.Equal(8, winds.Count);
        Assert.Equal(4, winds.Count(wind => wind.Speed is 400));
        Assert.Equal(4, winds.Count(wind => wind.Speed is 700));
        Assert.All(winds, wind =>
        {
            Assert.Equal(180, Math.Abs(wind.Yaw), 1e-3);
            Assert.True(wind.Extent is { X: >= 1000, Y: >= 375, Z: >= 125 and <= 200 }, $"{wind.Actor}: {wind.Extent}");
            Assert.Equal((0, 0), (wind.Cycle[0].Value, wind.Cycle[^1].Value));
            Assert.Equal((0, 1), (wind.Falloff[0].Time, wind.Falloff[0].Value));
            Assert.InRange(wind.Falloff[^1].Value, 0.05, 0.5);
        });
    }

    [RealDataFact]
    public void Raiders_search_65_containers_aboard_the_Frigate()
    {
        if (Data.MapConditions["Frigate"].Frigate!.Containers is not { } containers)
        {
            Assert.Skip("The game data was extracted before it had the containers aboard the Frigate");
            return;
        }

        Assert.Equal(65, containers.Placed.Length);
        Assert.Equal(65, containers.Placed.Select(container => container.Actor).Distinct().Count());
        Assert.Equal(8, containers.Placed.Count(container => containers.Models[container.Model].Class.EndsWith("_Small_C", StringComparison.Ordinal)));
        Assert.Equal([33, 32], FrigateContainerClasses.LootTypes.Select(type => containers.Placed.Count(container => containers.Models[container.Model].Containers[0].Container.LootType == type)));
        Assert.All(containers.Models, model =>
        {
            Assert.Null(model.Breach);
            BeaconContainer container = Assert.Single(model.Containers).Container;
            Assert.InRange(container.HoldSeconds, 0.1, 15);
            Assert.InRange(container.SlotCount, 1, 32);
        });

        // Their places are from the ship, not from where a map keeps it.
        Assert.All(containers.Placed, container =>
        {
            Vector3D place = Assert.Single(container.Searches).Location;
            Assert.InRange(Math.Sqrt((place.X * place.X) + (place.Y * place.Y) + (place.Z * place.Z)), 0, 20000);
        });
    }

    [RealDataFact]
    public void Doors_aboard_the_Frigate_react_to_who_comes_from_one_side()
    {
        if (Data.MapConditions["Frigate"].Frigate!.Doors is not { } all)
        {
            Assert.Skip("The game data was extracted before it had the doors aboard the Frigate");
            return;
        }

        FrigateDoor[] doors = [.. all.Where(door => !door.OpensWithPower)];
        Assert.Equal(11, doors.Length);
        Assert.Equal((3, 4), (doors.Count(door => door.Door.StartAsPowered), doors.Count(door => door.StaysOpen)));
        Assert.Equal([0, 0, 0, 0, 0, 0, 0, 4, 4, 4, 4], doors.Select(door => door.WeakPoints.Count).Order());

        // Nothing aboard gives any of them power, and all that stay open for good have none.
        FrigateDevices devices = Data.MapConditions["Frigate"].Frigate!.Devices!;
        HashSet<string> wired = [.. devices.Cores.SelectMany(core => core.GivesPower), .. devices.Relay!.GivesPower];
        Assert.All(doors, door => Assert.DoesNotContain(door.Door.Actor, wired));
        Assert.All(doors.Where(door => door.StaysOpen), door => Assert.False(door.Door.StartAsPowered));
        Assert.All(doors.Select(door => (door.Sensors.Count, door.Door.StartAsOpened, door.Door.StartAsLocked, door.Door.StartAsSealed)), start => Assert.Equal((1, false, false, false), start));
        Assert.All(doors.Select(door => door.Door.OpeningSeconds!.Value), seconds => Assert.InRange(seconds, 0.2, 10));
        Assert.All(doors.Select(door => door.Door.StopsClosing), Assert.NotNull);
    }

    [RealDataFact]
    public void The_Frigate_leaves_a_hole_in_the_clouds_of_the_lighting_it_brings()
    {
        FrigateArrival frigate = Data.MapConditions["Frigate"].Frigate!;
        if (frigate.CloudHole is not { } hole)
        {
            Assert.Skip("The game data was extracted before it had the hole the Frigate leaves in the clouds");
            return;
        }

        Assert.EndsWith(".BP_FrigateCloudDispersion_C", hole.Actor, StringComparison.Ordinal);
        Assert.Equal((1, 61.3), (hole.LeadSeconds, Math.Round(hole.Seconds, 1)));
        Assert.Equal((0f, (float)frigate.DescentSeconds, 0f), (hole.Up[0].Time, hole.Up[^1].Time, hole.Up[^1].Value));
        Assert.Equal((0f, 0f), (hole.Forward[^1].Value, hole.Right[^1].Value));

        // From 11 km behind its place and almost 5 km above it.
        Assert.Equal((-1125, 486), (Math.Round(hole.Forward[0].Value / 1000), Math.Round(hole.Up[0].Value / 1000)));

        (string Map, double Kilometres)[] clouds =
        [
            (GameNames.Maps.Dam, 0.84), (GameNames.Maps.BuriedCity, 1.8), (GameNames.Maps.Spaceport, 1.68), (GameNames.Maps.BlueGate, 0.6),
            (GameNames.Maps.PendolaPass, 1.2), (GameNames.Maps.RivenTides, 3),
        ];
        Assert.All(clouds, expected => Assert.Equal(expected.Kilometres * 100000,
            Data.Map(expected.Map).LightingScenarios.Single(lighting => lighting.Tag.StartsWith("Lighting.frigate.", StringComparison.Ordinal)).CloudBottom!.Value, 1));

        // Only lightings that no raid draws are without.
        Assert.All(Data.Maps.SelectMany(map => map.LightingScenarios).Where(lighting => lighting.CloudBottom is null), lighting => Assert.Equal(0, lighting.Weight));
    }

    [RealDataFact]
    public void Every_map_the_Frigate_comes_to_places_it_but_Riven_Tides()
    {
        FrigateArrival frigate = Data.MapConditions["Frigate"].Frigate!;
        if (Data.Maps.All(map => map.CellLevels.IsEmpty))
        {
            Assert.Skip("The game data was extracted before it had the levels the cells of a map place");
        }

        Assert.All(Data.Maps, map => Assert.Equal(
            !map.FrigatePoses.IsEmpty && map.WorldName != GameNames.Maps.RivenTides ? [new PlacedLevel(frigate.Level, frigate.Level[(frigate.Level.LastIndexOf('/') + 1)..])] : [],
            map.CellLevels));
    }

    [RealDataFact]
    public void Every_map_locks_doors_with_known_keys_and_areas()
    {
        HashSet<string> items = [.. Data.Items.All.Select(item => item.ItemClass)];
        Assert.All(Data.Maps, map =>
        {
            HashSet<(string, string)> areas = [.. map.ExploitPreventionAreas.Select(area => (area.Cell, area.Actor))];
            Assert.Contains(map.Doors, door => door is { StartAsLocked: true, UnlockItems.Length: > 0, ExploitPreventionArea: not null });
            Assert.All(map.Doors.SelectMany(door => door.UnlockItems), item => Assert.Contains(item.ItemClass, items));
            Assert.All(map.Doors.Where(door => door.ExploitPreventionArea is not null),
                door => Assert.Contains((door.ExploitPreventionAreaCell ?? door.Cell, door.ExploitPreventionArea!), areas));
        });
    }

    [RealDataFact]
    public void Everything_of_a_door_is_in_a_level_its_clients_load()
    {
        Assert.All(Data.Maps, map => Assert.All(map.Doors.Select(door => door.Cell).Concat(map.ExploitPreventionAreas.Select(area => area.Cell)).Distinct(),
            cell => Assert.True(cell == map.MapPackage || map.StreamingCells.Contains(cell) || map.PlacedLevels.ContainsKey(cell), cell)));
    }

    [RealDataFact]
    public void The_dam_spline_paths_have_unique_names_and_world_points()
    {
        MapData dam = Data.Map(GameNames.Maps.Dam);

        Assert.Equal(157, dam.SplinePaths.Length);
        Assert.Equal(118, dam.SplinePaths.Count(path => path.Closed));
        Assert.Equal(dam.SplinePaths.Length, dam.SplinePaths.Select(path => path.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.All(dam.SplinePaths, path => Assert.True(path.Points.Length >= 2, path.Name));
        Assert.All(dam.SplinePaths.SelectMany(path => path.Points), point => Assert.True(point is { X: > 100_000, Y: > 100_000 }, point.ToString()));
    }

    [RealDataFact]
    public void Every_map_has_distant_landings_in_a_level_its_clients_load()
    {
        Assert.SkipWhen(Data.Map(GameNames.Maps.Dam).DistantLandings.IsEmpty, "The game data was extracted without the distant landings");

        Assert.All(Data.Maps, map =>
        {
            DistantLandingsPlacement placement = Assert.Single(map.DistantLandings);
            Assert.True(placement.Cell == map.MapPackage || map.StreamingCells.Contains(placement.Cell), placement.Cell);
            Assert.NotEmpty(placement.Landings);
        });
    }

    [RealDataFact]
    public void The_dam_has_three_distant_landings_in_a_cell_clients_stream()
    {
        MapData dam = Data.Map(GameNames.Maps.Dam);
        Assert.SkipWhen(dam.DistantLandings.IsEmpty, "The game data was extracted without the distant landings");

        DistantLandingsPlacement placement = Assert.Single(dam.DistantLandings);

        // Clients only report the cells they stream, and Raid names the actor once its cell is reported.
        Assert.Contains(placement.Cell, dam.StreamingCells);
        Assert.Equal([300, 120, 1.25], placement.Landings.Select(landing => landing.SecondsBeforeEnd));
        Assert.Equal([50000, 50000, 20000], placement.Landings.Select(landing => landing.Radius));
        Assert.Equal([false, false, true], placement.Landings.Select(landing => landing.InFrontOfPlayer));
        Assert.All(placement.Landings, landing => Assert.Equal(16.5, landing.FallSeconds));
        Assert.Empty(placement.SmokeExclusions);
    }

    [RealDataFact]
    public void The_dam_playable_area_surrounds_its_player_starts()
    {
        MapData dam = Data.Map(GameNames.Maps.Dam);

        PlayableAreaPlacement area = Assert.Single(dam.PlayableAreas);

        // Raid names the area to every client from the start, so the persistent level has to place it.
        Assert.Equal(dam.MapPackage, area.Level);
        Assert.Equal([RaidProtocol.GameModeTag], area.Tags);
        Assert.Equal(18, area.Points.Length);
        PlayerStart[] starts = [.. dam.PlayerStarts.Where(start => start.Tags.Contains(RaidProtocol.GameModeTag))];
        Assert.NotEmpty(starts);
        Assert.All(starts, start => Assert.True(Surrounds(start.RootLocation.X, start.RootLocation.Y), start.Actor));

        return;

        // Whether a ray from the place along X crosses the outline an odd number of times.
        bool Surrounds(double x, double y)
        {
            bool inside = false;
            for (int index = 0; index < area.Points.Length; index++)
            {
                (Vector3D from, Vector3D to) = (area.Points[index], area.Points[(index + 1) % area.Points.Length]);
                inside ^= from.Y > y != to.Y > y && x < from.X + ((y - from.Y) / (to.Y - from.Y) * (to.X - from.X));
            }

            return inside;
        }
    }

    [RealDataFact]
    public void The_dam_loose_item_sockets_are_apart_from_its_container_sockets()
    {
        MapData dam = Data.Map(GameNames.Maps.Dam);
        HashSet<(string, string, string, string)> containers = [.. dam.LootSockets.Select(socket => (socket.Cell, socket.Actor, socket.Component, socket.Socket))];

        Assert.NotEmpty(dam.LooseItemSockets);
        Assert.All(dam.LooseItemSockets, socket => Assert.True(LooseItemTags.IsLooseItemTag(socket.Tag), socket.Tag));
        Assert.DoesNotContain(dam.LooseItemSockets, socket => containers.Contains((socket.Cell, socket.Actor, socket.Component, socket.Socket)));
        Assert.Equal(dam.LooseItemSockets.Length, dam.LooseItemSockets.Select(socket => (socket.Cell, socket.Actor, socket.Component, socket.Socket)).Distinct().Count());
        Assert.Contains(dam.LooseItemSockets, socket => socket.Options.HasFlag(LooseItemOptions.EnablePhysics));
        Assert.Contains(dam.LooseItemSockets, socket => socket.Options == LooseItemOptions.None);
        Assert.All(dam.LooseItemSockets, socket => Assert.Contains(socket.Cell, dam.StreamingCells.Select(cell => cell[(cell.LastIndexOf('/') + 1)..]).Append(string.Empty)));
    }

    [RealDataFact]
    public void Loot_lookups_ignore_case_and_find_every_table()
    {
        LootData loot = Data.Loot;

        Assert.All(loot.ContainerTypes, type => Assert.Equal(type.Tag, loot.FindContainerType(type.Tag.ToUpperInvariant())?.Tag));
        Assert.All(loot.ContainerClasses, type => Assert.Same(type, loot.FindContainerClass(type.Container.Class)));
        Assert.All(loot.StaticValueTables.GroupBy(table => table.Name, StringComparer.OrdinalIgnoreCase),
            tables => Assert.Equal(tables.Count() == 1 ? tables.Single().Path : null, loot.FindStaticValueTable(tables.Key)?.Path));
    }

    [RealDataFact]
    public void A_lid_shorter_than_twice_the_minimum_opens_after_the_minimum_delay()
    {
        const string ServerRackDoor = "/Game/Pioneer/Environment/Props/Government/Server_01/BP_SocketContainer_Gvt_Server_01_x400z250_Door.BP_SocketContainer_Gvt_Server_01_x400z250_Door_C";

        Assert.Equal(0.4, Data.Loot.FindContainerClass(ServerRackDoor)?.OpenDelaySeconds);
        Assert.All(Data.Loot.ContainerClasses, type => Assert.InRange(type.OpenDelaySeconds, 0, 10));
    }

    private static double Distance(Vector3D a, Vector3D b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2));
}
