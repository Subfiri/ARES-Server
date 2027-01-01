using System.Collections.Immutable;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.Registry;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.Scripts;

namespace Ares.GameDataExtract.Tests;

public sealed class ItemReaderTests
{
    [Fact]
    public void Tag_queries_match_tags_and_tags_under_them()
    {
        // ANY( Inventory.ItemType.Armor.Medium, Inventory.ItemType.Armor.Light )
        GameplayTagQuery any = Query(["Inventory.ItemType.Armor.Medium", "Inventory.ItemType.Armor.Light"], [0, 1, 1, 2, 0, 1]);

        Assert.True(any.Matches(["Inventory.ItemType.Armor.Light"]));
        Assert.True(any.Matches(["Inventory.ItemType.Armor.Medium.Heavy"]));
        Assert.False(any.Matches(["Inventory.ItemType.Armor"]));
        Assert.False(any.Matches(["Inventory.ItemType.Armor.LightBody"]));
        Assert.Equal(1, any.FirstTagHeld(["Other", "Inventory.ItemType.Armor.Light"]));
        Assert.Equal(int.MaxValue, any.FirstTagHeld(["Other"]));
    }

    [Fact]
    public void Tag_query_expressions_combine_and_an_empty_query_matches_nothing()
    {
        // ALL( ANY_EXACT( A ), NONE( B ) )
        GameplayTagQuery query = Query(["A", "B"], [0, 1, 5, 2, 7, 1, 0, 3, 1, 1]);

        Assert.True(query.Matches(["A", "C"]));
        Assert.False(query.Matches(["A.Sub"]));
        Assert.False(query.Matches(["A", "B.Sub"]));
        Assert.False(Query([], [.. "\0\0"u8]).Matches(["A"]));
        Assert.False(Query([], []).Matches(["A"]));
        Assert.Throws<InvalidDataException>(() => Query(["A"], [0, 1, 1, 1, 4]).Matches(["A"]));
        Assert.Throws<InvalidDataException>(() => Query(["A"], [0, 1, 1, 2, 0]).Matches(["A"]));
        Assert.Throws<InvalidDataException>(() => Query(["A"], [0, 1, 9, 0]).Matches(["A"]));
    }

    [Fact]
    public void A_member_the_block_does_not_hold_takes_the_class_default()
    {
        ItemSources sources = Sources();
        PropertyBag stored = UntypedBag.Of(new Dictionary<string, object> { ["EquipTime"] = 1.25, ["BaseClipSize"] = 30f });
        PropertyBag empty = UntypedBag.Of([]);

        Assert.Equal(1.25, sources.Number(stored, "UItemDataAsset", "EquipTime", ItemDataRules.DefaultEquipSeconds));
        Assert.Equal(ItemDataRules.DefaultEquipSeconds, sources.Number(empty, "UItemDataAsset", "EquipTime", ItemDataRules.DefaultEquipSeconds));
        Assert.Equal(30.0, sources.Number(stored, "UFirearmItem", "BaseClipSize", WeaponItemDefaults.ClipSize));
        Assert.Equal(WeaponItemDefaults.ClipSize, sources.Number(empty, "UFirearmItem", "BaseClipSize", WeaponItemDefaults.ClipSize));
    }

    [Fact]
    public void A_member_the_class_chain_lacks_or_without_a_known_default_does_not_read()
    {
        ItemSources sources = Sources();
        PropertyBag empty = UntypedBag.Of([]);

        Assert.Contains("has no member NoSuchMember",
            Assert.Throws<InvalidDataException>(() => sources.Number(empty, "UItemDataAsset", "NoSuchMember", 1.0)).Message, StringComparison.Ordinal);
        Assert.Contains("is not set",
            Assert.Throws<InvalidDataException>(() => sources.Number(empty, "UItemDataAsset", "EquipTime")).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Healing_items_without_stored_members_take_their_script_class_defaults()
    {
        ItemSources sources = Sources();
        PropertyBag empty = UntypedBag.Of([]);
        ArmorOverTimeConfig repair = new(HealingItemDefaults.ArmorPerSecond, HealingItemDefaults.ReceivePeriod, HealingItemDefaults.InitialExtraDelay);

        Assert.Equal(new HealingItemDefinition("DA_Heal", "BP_Heal_C", HealingEffectKind.Health, 10, false, 4, null, 0, 300, 0,
                false, false, true, false, false, false, true, "Effect_C", null, HealingItemDefaults.FinishUseEffectSource),
            HealingItemReader.Definition(sources, "DA_Heal", "BP_Heal_C", "UHealingDualUseItem", empty, empty, "Effect_C", null));
        Assert.Equal(new HealingItemDefinition("DA_Repair", "BP_Repair_C", HealingEffectKind.Shield, 50, false, 0, repair, 5, 300, 0,
                false, false, true, false, false, true, true, null, null, HealingItemDefaults.FinishUseEffectSource),
            HealingItemReader.Definition(sources, "DA_Repair", "BP_Repair_C", "UShieldRepairItem", empty, empty, null, null));
        Assert.Equal(new HealingItemDefinition("DA_Integrated", "BP_Integrated_C", HealingEffectKind.Shield, 50, false, 0, repair, 5, 300, 120,
                true, false, true, false, false, true, true, null, null, HealingItemDefaults.FinishUseEffectSource),
            HealingItemReader.Definition(sources, "DA_Integrated", "BP_Integrated_C", "UIntegratedShieldRepairItem", empty, empty, null, null));
        Assert.Equal(new HealingItemDefinition("DA_Defib", "BP_Defib_C", HealingEffectKind.Revive, 50, false, 0, null, 1, 300, 0,
                false, false, false, false, false, false, true, null, null, HealingItemDefaults.FinishUseEffectSource),
            HealingItemReader.Definition(sources, "DA_Defib", "BP_Defib_C", "UDefibItem", empty, empty, null, null));
        Assert.Equal(240, HealingItemReader.Definition(sources, "DA_Integrated", "BP_Integrated_C", "UIntegratedDefibItem", empty, empty, null, null).Cooldown);
    }

    [Fact]
    public void A_melee_attack_takes_the_script_defaults_for_the_members_it_does_not_store()
    {
        ItemSources sources = Sources();
        PropertyBag tag = Bag(("TagName", "Ability.MeleeWeapon.Test.1"));
        PropertyBag ahead = Bag(("Translation", new Vector3D(1.23456, -2, 3)));
        PropertyBag left = Bag(("Translation", new Vector3D(1, -2, 3)), ("Rotation", new Quaternion(0, 0, -Math.Sqrt(0.5), Math.Sqrt(0.5))));

        MeleeAttackDefinition plain = MeleeAttackReader.Definition(sources, "BP_Tool_C", Bag(("MeleeTag", tag)));
        Assert.Equal((MeleeAttackDefaults.Damage, MeleeAttackDefaults.StaminaCost, MeleeAttackDefaults.SpeedScale, false),
            (plain.Damage, plain.StaminaCost, plain.SpeedScale, plain.CanCombo));
        Assert.Equal((MeleeAttackDefaults.MinimumPitch, MeleeAttackDefaults.MaximumPitch), (plain.MinimumPitch, plain.MaximumPitch));
        Assert.Empty(plain.SwingPositions);

        MeleeAttackDefinition stored = MeleeAttackReader.Definition(sources, "BP_Tool_C",
            Bag(("MeleeTag", tag), ("Damage", 25f), ("TransitionToDamageTime", 0.25f), ("bCanCombo", true), ("MeleeSwingTransforms", new object[] { ahead, left })));
        Assert.Equal(("BP_Tool_C", "Ability.MeleeWeapon.Test.1", 25.0, 0.25, true), (stored.ItemClass, stored.Tag, stored.Damage, stored.WindUpSeconds, stored.CanCombo));
        Assert.Equal([new Vector3D(76.235, -2, 3), new Vector3D(1, -77, 3)], stored.SwingPositions);
        Assert.Throws<InvalidDataException>(() => MeleeAttackReader.Definition(sources, "BP_Tool_C", Bag()));
        return;

        static PropertyBag Bag(params (string Name, object Value)[] members) =>
            UntypedBag.Of(members.ToDictionary(member => member.Name, member => member.Value));
    }

    [Fact]
    public void Healing_item_members_and_data_asset_flags_replace_the_defaults()
    {
        ItemSources sources = Sources();
        PropertyBag config = UntypedBag.Of(new Dictionary<string, object> { ["ArmorPerSecond"] = 4f });
        PropertyBag heal = UntypedBag.Of(new Dictionary<string, object>
        {
            ["Healing"] = 20f,
            ["bOverTime"] = true,
            ["Duration"] = 10f,
            ["HoldDuration"] = 1.5f,
            ["bBlockUseWhenBeingHealedOverTime"] = true,
        });
        PropertyBag repair = UntypedBag.Of(new Dictionary<string, object>
        {
            ["ArmorToRepair"] = 40f,
            ["bRepairOverTime"] = true,
            ["RepairOverTimeConfig"] = config,
            ["bWalkOnPrimaryUse"] = false,
            ["FinishUseEffectSource"] = (byte)ItemUseEffectPositionSource.Item,
        });
        PropertyBag asset = UntypedBag.Of(new Dictionary<string, object> { ["bConsumedOnUse"] = true, ["bEnablesPrediction"] = true });

        HealingItemDefinition bandage = HealingItemReader.Definition(sources, "DA_Heal", "BP_Heal_C", "UHealingDualUseItem", heal, asset, null, "/Game/DA_Done.DA_Done");
        HealingItemDefinition recharger = HealingItemReader.Definition(sources, "DA_Repair", "BP_Repair_C", "UShieldRepairItem", repair, asset, null, null);

        Assert.Equal((20.0, true, 10.0, 1.5, true, true, true), (bandage.Amount, bandage.OverTime, bandage.Duration, bandage.HoldDuration,
            bandage.BlockUseWhenBeingHealedOverTime, bandage.ConsumedOnUse, bandage.EnablesPrediction));
        Assert.Equal(("/Game/DA_Done.DA_Done", HealingItemDefaults.FinishUseEffectSource), (bandage.FinishUseEffect, bandage.FinishUseEffectSource));
        Assert.Equal((40.0, true, false, ItemUseEffectPositionSource.Item), (recharger.Amount, recharger.OverTime, recharger.WalkOnPrimaryUse,
            recharger.FinishUseEffectSource));
        Assert.Equal(new ArmorOverTimeConfig(4, HealingItemDefaults.ReceivePeriod, HealingItemDefaults.InitialExtraDelay), recharger.RepairOverTime);
    }

    [Fact]
    public void Food_that_heals_takes_the_health_from_its_effect()
    {
        HealingItemDefinition pasta = HealingItemReader.Definition(Sources(), "DA_Pasta", "BP_Pasta_C", "UDualUseItem", Affecting(PropertyNames.Health),
            UntypedBag.Of(new Dictionary<string, object> { ["bConsumedOnUse"] = true }), "Effect_C", null, null, 12);

        Assert.Equal((HealingEffectKind.Health, 12.0, false, 0.0), (pasta.Kind, pasta.Amount, pasta.OverTime, pasta.Duration));
        Assert.Equal((true, true, "Effect_C"), (pasta.ConsumedOnUse, pasta.StopWhenAtMax, pasta.EffectClass));
    }

    [Fact]
    public void Only_healing_shield_repair_and_defib_classes_and_items_that_affect_health_or_stamina_are_healing_items()
    {
        ItemSources sources = Sources();

        Assert.Equal(HealingEffectKind.Health, Kind("UHealingDualUseItem", PropertyNames.Stamina));
        Assert.Equal(HealingEffectKind.Shield, Kind("UIntegratedShieldRepairItem"));
        Assert.Equal(HealingEffectKind.Revive, Kind("UIntegratedDefibItem"));
        Assert.Equal(HealingEffectKind.Stamina, Kind("UDualUseItem", PropertyNames.Stamina));
        Assert.Equal(HealingEffectKind.Health, Kind("UDualUseItem", PropertyNames.Health));
        Assert.Null(Kind("UDualUseItem"));
        Assert.Null(Kind("UFirearmItem", PropertyNames.Stamina));
        Assert.Throws<InvalidDataException>(() => HealingItemReader.Definition(sources, "DA_Gun", "BP_Gun_C", "UFirearmItem",
            UntypedBag.Of([]), UntypedBag.Of([]), null, null));
        return;

        HealingEffectKind? Kind(string scriptClass, string? attribute = null) =>
            HealingItemReader.KindOf(sources, scriptClass, () => attribute is null ? UntypedBag.Of([]) : Affecting(attribute));
    }

    [Fact]
    public void An_item_that_restores_stamina_takes_what_it_gives_from_its_effects()
    {
        ItemSources sources = Sources();
        PropertyBag asset = UntypedBag.Of(new Dictionary<string, object> { ["bConsumedOnUse"] = true });
        GameplayEffectDefinition atOnce = Effect(GameplayEffectDurationPolicy.Instant, null, 0, 150);
        GameplayEffectDefinition overTime = Effect(GameplayEffectDurationPolicy.HasDuration, 10, 0.1, 0.5);

        HealingItemDefinition both = Definition(atOnce, overTime);
        Assert.Equal((HealingEffectKind.Stamina, 150.0, true, 10.0, 0.0), (both.Kind, both.Amount, both.OverTime, both.Duration, both.HoldDuration));
        Assert.Equal((true, true, false), (both.ConsumedOnUse, both.StopWhenAtMax, both.BlockUseWhileStaminaRechargeBlocked));
        Assert.Equal([atOnce, overTime], both.StaminaEffects);
        Assert.Equal((150.0, false, 0.0), (Definition(atOnce).Amount, Definition(atOnce).OverTime, Definition(atOnce).Duration));
        Assert.Equal((0.0, true, 10.0), (Definition(overTime).Amount, Definition(overTime).OverTime, Definition(overTime).Duration));

        // An item that names no attribute is known by its effects.
        Assert.Equal(HealingEffectKind.Stamina,
            HealingItemReader.Definition(sources, "DA_Juice", "BP_Juice_C", "UDualUseItem", UntypedBag.Of([]), asset, "Effect_C", null, [overTime]).Kind);

        Assert.Throws<InvalidDataException>(() => Definition());
        Assert.Throws<InvalidDataException>(() => Definition(Effect(GameplayEffectDurationPolicy.Instant, null, 0, -5)));
        Assert.Throws<InvalidDataException>(() => Definition(Effect(GameplayEffectDurationPolicy.Infinite, null, 0.1, 5)));
        Assert.Throws<InvalidDataException>(() => Definition(Effect(GameplayEffectDurationPolicy.HasDuration, 10, 0, 5)));
        return;

        HealingItemDefinition Definition(params GameplayEffectDefinition[] effects) =>
            HealingItemReader.Definition(sources, "DA_Shot", "BP_Shot_C", "UDualUseItem", Affecting(PropertyNames.Stamina), asset, "Effect_C", null, effects);

        static GameplayEffectDefinition Effect(GameplayEffectDurationPolicy policy, double? duration, double period, double stamina) =>
            new("GE_Test_C", policy, duration, period, true, GameplayPeriodInhibitionPolicy.NeverReset,
                [
                    new GameplayEffectModifier(PropertyNames.Stamina, GameplayModifierOperation.AddBase, GameplayMagnitudeKind.ScalableFloat, stamina, 0, 0, null,
                        GameplayAttributeSource.Source, false),
                ],
                [], [], [], [], []);
    }

    /// <summary>The values of an item class that affects one attribute.</summary>
    private static PropertyBag Affecting(string attribute) => UntypedBag.Of(new Dictionary<string, object>
    {
        ["PrimaryAffectedAttribute"] = UntypedBag.Of(new Dictionary<string, object> { ["AttributeName"] = attribute }),
    });

    /// <summary>Item sources over the current script layouts, without packages or registry assets.</summary>
    [Fact]
    public void A_camera_takes_what_its_script_class_sets_for_the_members_it_does_not_store()
    {
        ItemSources sources = Sources();

        CameraItemDefinition plain = CameraItemReader.Definition(sources, "DA_Camera", "BP_Camera_C", "UCameraItem", UntypedBag.Of([]));
        Assert.Equal((new CameraLensRange(24, 200, 1.22, 24), 40.0, 36.0, new CameraLensRange(30, 10000, 3.35, 32)), (plain.FocalLength, plain.DefaultFocalLength, plain.SensorWidth, plain.FocusDistance));
        Assert.Equal((9, 1.4, 0.4, true, true, 0), (plain.Apertures.Length, plain.DefaultAperture, plain.ApertureStepSeconds, plain.ManualFocus, plain.ApertureControl, plain.Filters));
        Assert.Equal((true, false, 1.0), (plain.BlockSprintDuringUse, plain.WalkOnSecondaryUse, plain.SecondaryUseSeconds));

        CameraItemDefinition stored = CameraItemReader.Definition(sources, "DA_Camera", "BP_Camera_C", "UCameraItem", UntypedBag.Of(new Dictionary<string, object>
        {
            ["MaxFocalLengthMM"] = 85.0,
            ["FocalLengthMouseScrollStepsPerLabelInterval"] = 2,
            ["AperturePresets"] = new object[] { 2.0, 4.0 },
            ["DefaultApertureFStop"] = 4.0,
            ["bAllowManualFocus"] = false,
            ["CameraFilters"] = new object[] { UntypedBag.Of([]), UntypedBag.Of([]) },
            ["bBlockSprintDuringPrimaryUse"] = false,
        }));
        Assert.Equal((new CameraLensRange(24, 85, 1.22, 12), 4.0, false, true, 2, false),
            (stored.FocalLength, stored.DefaultAperture, stored.ManualFocus, stored.ApertureControl, stored.Filters, stored.BlockSprintDuringUse));
        Assert.Equal([2, 4], stored.Apertures);
    }

    [Theory]
    [InlineData("UGadgetItem", 50, 10, false, true)]
    [InlineData("UBinocularItem", 50, 10, false, true)]
    [InlineData("UCameraItem", 0, 0, false, true)]
    [InlineData("UGrapplingHookItem", 50, 0, false, true)]
    [InlineData("UMetalDetectorItem", 20, 1.25, false, true)]
    [InlineData("UPoweredDescenderGadgetItem", 50, 12.5, true, true)]
    [InlineData("USnaphookItem", 50, 0, false, true)]
    [InlineData("UTetherLauncherGadget", 60, 0, false, false)]
    public void A_gadget_takes_what_its_script_class_sets_for_the_members_it_does_not_store(
        string scriptClass, double activationCost, double continuousCost, bool useActivationDelay, bool consumesCost)
    {
        Assert.Equal(new GadgetItemDefinition("DA_Gadget", "BP_Gadget_C", activationCost, continuousCost, null, false, useActivationDelay, 0.35, consumesCost),
            GadgetItemReader.Definition(Sources(), "DA_Gadget", "BP_Gadget_C", scriptClass, UntypedBag.Of([]), null));
    }

    [Fact]
    public void Gadget_members_replace_the_defaults_of_the_script_class()
    {
        PropertyBag values = UntypedBag.Of(new Dictionary<string, object>
        {
            ["ActivationCost"] = 55.0,
            ["ContinuousCost"] = 15.0,
            ["bUseDynamicActivationCost"] = true,
            ["bUseActivationDelay"] = true,
            ["ActivationDelay"] = 0.2,
            ["bShouldAutomaticallyConsumeActivationCost"] = true,
            ["bCancelAbilityOnStopUse"] = true,
            ["bStopUsingItemWhenAbilityEnds"] = false,
        });

        Assert.Equal(new GadgetItemDefinition("DA_Gadget", "BP_Gadget_C", 55, 15, "GA_Gadget_C", true, true, 0.2, true, true, false),
            GadgetItemReader.Definition(Sources(), "DA_Gadget", "BP_Gadget_C", "UTetherLauncherGadget", values, "GA_Gadget_C"));
    }

    [Fact]
    public void A_Powered_Descender_takes_its_thrust_from_its_class_and_its_wear_from_its_asset()
    {
        Assert.Equal(PoweredDescender.Default, GadgetItemReader.Descender(Sources(), UntypedBag.Of([]), UntypedBag.Of([])));
        PropertyBag values = UntypedBag.Of(new Dictionary<string, object>
        {
            ["BaseUpwardsVelocity"] = 1400.0,
            ["MaxUpwardsVelocity"] = 1900.0,
            ["UpwardsVelocityIncrement"] = 200.0,
            ["SlowRampVelocityThreshold"] = -60.0,
            ["SlowRampMultiplier"] = 0.2,
            ["SidewaysVelocityIncrement"] = 100.0,
            ["BulletHitMinPowerDrain"] = 5.0,
            ["BulletHitMaxPowerDrain"] = 25.0,
        });
        Assert.Equal(new PoweredDescender(1400, 1900, 200, -60, 0.2, 100, 0.005, 5, 25),
            GadgetItemReader.Descender(Sources(), values, UntypedBag.Of(new Dictionary<string, object> { ["DurabilityConsumedPerSecondWhileUsed"] = 0.005 })));
    }

    [Fact]
    public void A_spray_takes_its_healing_from_its_class_and_its_wear_from_its_asset()
    {
        ImmutableArray<SprayBall> balls = [new(new Vector3D(25, 0, 0), 36)];
        Assert.Equal(new HealthSprayDefinition("DA_Spray", "BP_Spray_C", 1, 0.1, 0, 0, false, false, true, new SprayReach(110, 60, 2.5, balls)),
            HealthSprayReader.Definition(Sources(), "DA_Spray", "BP_Spray_C", UntypedBag.Of([]), UntypedBag.Of([]), balls));

        PropertyBag values = UntypedBag.Of(new Dictionary<string, object>
        {
            ["DamagePerApplication"] = -2.0,
            ["HealingEffectPeriod"] = 0.5,
            ["bWalkOnPrimaryUse"] = true,
            ["bBlockSprintDuringPrimaryUse"] = false,
            ["SprayCollisionForwardsOffset"] = 90.0,
            ["SprayCollisionScale"] = 3.0,
        });
        PropertyBag asset = UntypedBag.Of(new Dictionary<string, object>
        {
            ["DurabilityConsumedPerSecondWhileUsed"] = 0.066,
            ["DurabilityConsumedPerSecondWhileSecondaryUsed"] = 0.05,
        });
        Assert.Equal(new HealthSprayDefinition("DA_Spray", "BP_Spray_C", 2, 0.5, 0.066, 0.05, true, false, false, new SprayReach(90, 60, 3, balls)),
            HealthSprayReader.Definition(Sources(), "DA_Spray", "BP_Spray_C", values, asset, balls));

        PropertyBag walled = UntypedBag.Of(new Dictionary<string, object> { ["bLimitFromCollision"] = true });
        Assert.Throws<InvalidDataException>(() => HealthSprayReader.Definition(Sources(), "DA_Spray", "BP_Spray_C", walled, asset, balls));
    }

    [Fact]
    public void The_defaults_of_every_gadget_script_class_are_known() =>
        Assert.Equal(ScriptTypes.ByName.Keys.Where(name => ScriptLayouts.Current.Derives(name, "UGadgetItem")).Order(StringComparer.Ordinal),
            GadgetItemDefaults.ByScriptClass.Keys.Order(StringComparer.Ordinal));

    [Fact]
    public void A_spray_that_burns_needs_an_effect_that_lasts_walls_that_stop_it_and_parts_to_hit()
    {
        ImmutableArray<SprayBall> balls = [new(new Vector3D(25, 0, 0), 36)];
        BurningEffect burn = BurningEffects.ExploitArea;
        PropertyBag asset = UntypedBag.Of(new Dictionary<string, object> { ["DurabilityConsumedPerSecondWhileUsed"] = 0.05 });
        Assert.Equal(new FlameSprayDefinition("DA_Fire", "BP_Fire_C", burn, 0.05, false, true, new SprayReach(110, 60, 4.5, balls), balls),
            Read(new Dictionary<string, object> { ["SprayCollisionScale"] = 4.5 }, burn));

        Assert.Throws<InvalidDataException>(() => Read(new Dictionary<string, object> { ["bLimitFromCollision"] = false }, burn));
        Assert.Throws<InvalidDataException>(() => Read(new Dictionary<string, object> { ["bTargetParts"] = false }, burn));
        Assert.Throws<InvalidDataException>(() => Read([], BurningEffects.Fire));
        return;

        FlameSprayDefinition Read(Dictionary<string, object> values, BurningEffect effect) =>
            FlameSprayReader.Definition(Sources(), "DA_Fire", "BP_Fire_C", UntypedBag.Of(values), asset, effect, balls, balls);
    }

    [Fact]
    public void A_gadget_of_an_unknown_script_class_does_not_take_the_defaults_of_its_parent()
    {
        ScriptLayouts layouts = new(
            new Dictionary<string, ScriptTypeDefinition>(ScriptTypes.ByName) { ["UNewCameraItem"] = new("UNewCameraItem", "UCameraItem", []) },
            ScriptTypes.Enums);

        Assert.Contains("UNewCameraItem",
            Assert.Throws<InvalidDataException>(() => GadgetItemReader.Definition(Sources(layouts), "DA_New", "BP_New_C", "UNewCameraItem", UntypedBag.Of([]), null)).Message,
            StringComparison.Ordinal);
    }

    private static ItemSources Sources(ScriptLayouts? layouts = null) =>
        new(new PackageCache(_ => null, _ => null), AssetRegistry.Parse(SyntheticLootScripts.EmptyRegistry()), layouts ?? ScriptLayouts.Current);

    private static GameplayTagQuery Query(string[] tags, byte[] tokens)
    {
        object[] dictionary = [.. tags.Select(tag => new PropertyBag(EngineStructs.GameplayTag, new Dictionary<string, object> { ["TagName"] = tag }))];
        return GameplayTagQuery.Of(new PropertyBag(EngineStructs.GameplayTagQuery, new Dictionary<string, object>
        {
            ["TagDictionary"] = dictionary,
            ["QueryTokenStream"] = tokens.Cast<object>().ToArray(),
        }));
    }
}
