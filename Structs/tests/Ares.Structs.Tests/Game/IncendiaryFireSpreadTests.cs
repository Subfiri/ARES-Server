using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Structs.Tests.Game;

public sealed class IncendiaryFireSpreadTests
{
    [Fact]
    public void BaseMatchesExtractedCdo()
    {
        IncendiaryFireSpreadDefinition def = IncendiaryFireSpread.Base;

        Assert.Equal(ArcFirePatches.ActorClass, IncendiaryFireSpread.ActorClass);
        Assert.Equal(0.5, def.ApplyGameplayEffectTickRate);
        Assert.Equal(GameNames.BurningEffects.Fire, def.GameplayEffect);
        Assert.Equal("/Game/Pioneer/Effects/DataAssets/Explosions/Grenades/DA_FireGrenade.DA_FireGrenade", def.EffectAsset);
        Assert.Equal("/Game/Pioneer/Items/Throwable/DoTGrenade/BP_IncendaryPhysSpread.BP_IncendaryPhysSpread_C", def.SpreadComponentClass);
        Assert.Equal("/Game/Pioneer/Effects/Systems/Items/Fire/NS_FireGrenade_New.NS_FireGrenade_New", def.FireEffect);
        Assert.Equal("/Game/Pioneer/Audio/Explosions/Explosion_Incendiary_Grenade.Explosion_Incendiary_Grenade", def.FireStartSound);
        Assert.Equal("/Game/Pioneer/Audio/GamePlayEffects/Fires/Fire_Ground.Fire_Ground", def.FireSound);
        Assert.Equal(7, def.ObjectTypes.Count);
        Assert.Equal([-352140120L, 1143392102L, -504231823L, 299263764L], def.IgnoreOverlapWithConstructableId);
        Assert.Null(def.Lifetime);
        Assert.Null(def.MaxParticles);
        Assert.Null(def.InstanceRadius);
        Assert.Null(def.SpreadSpawnSpeedMin);
        Assert.Null(def.IgnoreParentDamageEffects);
        Assert.Null(def.ItemDataAsset);
    }

    [Fact]
    public void ChildrenExposeAllSixWithExtractedOverrides()
    {
        Assert.Equal(6, IncendiaryFireSpread.Children.Count);

        IncendiaryFireSpreadDefinition ascended = IncendiaryFireSpread.IncendiarySpreadAscended;
        Assert.Equal(4, ascended.Lifetime);
        Assert.Equal(6, ascended.MaxParticles);
        Assert.Null(ascended.InstanceRadius);

        IncendiaryFireSpreadDefinition spread = IncendiaryFireSpread.IncendiarySpread;
        Assert.Equal(IncendiaryFireSpread.Base.EffectAsset, spread.EffectAsset);
        Assert.Null(spread.Lifetime);
        Assert.Null(spread.MaxParticles);

        IncendiaryFireSpreadDefinition peppermint = IncendiaryFireSpread.PeppermintIncendiaryPhysicsSpread;
        Assert.True(peppermint.IgnoreParentDamageEffects);
        Assert.Equal(150, peppermint.InstanceRadius);
        Assert.Equal(16, peppermint.MaxParticles);
        Assert.Equal(["ObjectTypeQuery9"], peppermint.ObjectTypes);

        IncendiaryFireSpreadDefinition fireball = IncendiaryFireSpread.SharedFireballIncendiarySpread;
        Assert.Equal(ArcFirePatches.Archetype, fireball.ArchetypePath);
        Assert.Equal(5, fireball.Lifetime);
        Assert.Null(fireball.MaxParticles);

        IncendiaryFireSpreadDefinition tarragon = IncendiaryFireSpread.TarragonIncendiarySpread;
        Assert.Equal(6, tarragon.Lifetime);
        Assert.Equal(8, tarragon.MaxParticles);
        Assert.Equal(400, tarragon.SpreadSpawnSpeedMin);
        Assert.Null(tarragon.FireStartSound);

        IncendiaryFireSpreadDefinition salvage = IncendiaryFireSpread.SalvageFireballPartIncendiarySpread;
        Assert.Equal(75, salvage.InstanceRadius);
        Assert.Equal(3, salvage.MaxParticles);
        Assert.Equal("/Game/Pioneer/Items/Salvage/FireballPart_01/DA_Explosion_FireballPart.DA_Explosion_FireballPart", salvage.EffectAsset);
        Assert.Equal(
            "/Game/Pioneer/Items/Salvage/FireballPart_01/BP_Salvage_FireballPart_IncendaryPhysSpread.BP_Salvage_FireballPart_IncendaryPhysSpread_C",
            salvage.SpreadComponentClass);
        Assert.Equal("/Game/Pioneer/Items/Salvage/FireballPart_01/DA_Item_Salvage_FireballPart.DA_Item_Salvage_FireballPart", salvage.ItemDataAsset);
    }

    [Fact]
    public void LookupResolvesBaseAndChildrenAndReturnsNullForUnknown()
    {
        Assert.Same(IncendiaryFireSpread.Base, IncendiaryFireSpread.Of(IncendiaryFireSpread.Base.ArchetypePath));
        Assert.Same(IncendiaryFireSpread.Base, IncendiaryFireSpread.Of(IncendiaryFireSpread.Base.ClassPath));
        foreach (IncendiaryFireSpreadDefinition child in IncendiaryFireSpread.Children)
        {
            Assert.Same(child, IncendiaryFireSpread.Of(child.ArchetypePath));
            Assert.Same(child, IncendiaryFireSpread.Of(child.ClassPath));
        }

        Assert.Null(IncendiaryFireSpread.Of(null));
        Assert.Null(IncendiaryFireSpread.Of("/Game/Pioneer/DoesNotExist.Default__DoesNotExist_C"));
    }
}
