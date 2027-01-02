using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Two-player defibrillator immobilization effect and disconnect release tests.</summary>
public sealed class DefibImmobilizeTests
{
    private const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const ulong Hold = Allowed | (1UL << WeaponProtocol.FireDownBit);
    private const ulong Press = Hold | (1UL << WeaponProtocol.FirePressedBit);

    [Fact]
    public void Defib_holds_the_downed_player_with_immobilized_effect_and_frees_them_on_cancel()
    {
        (ScriptedPlayer victim, ScriptedPlayer medic, ulong itemObject, double at, uint frame) = ReadyForDefib();
        (ActiveEffectKeys keys, int[] ids) = StartDefib(victim, medic, ref frame, ref at);

        RpcCodec calls = medic.Raid.State.Replication.Calls(medic.Raid.State.Objects([]));
        medic.SubobjectCall(ChannelLayout.Controller, itemObject,
            calls.Call(ClassPaths.ItemBase, FunctionNames.ServerCancelUse, new Dictionary<string, object?>(), RpcDirection.Server));
        for (int step = 0; step < 3; step++)
        {
            medic.AcknowledgeSent();
            medic.Input(frame, frame + 1, position: medic.Member.Motion!.Motion.Position, weaponFlags: Hold);
            frame++;
            medic.Service(at += 0.05);
            victim.Service(at += 0.05);
        }

        Assert.False(victim.Member.Vitals.DefibInProgress);
        Assert.False(medic.Member.Vitals.DefibUsing);
        Assert.False(medic.Member.Vitals.HeldInPlace);
        Assert.True(victim.Member.Vitals.IsDbno);
        (StableSubobjectContent removed, _) = victim.Raid.State.EffectsRemoved(victim.Player, ids, keys);
        Assert.Contains(victim.Sent, bunch => Same(bunch, removed));
    }

    [Fact]
    public void Disconnecting_during_defib_releases_the_downed_player_and_removes_immobilized_effect()
    {
        (ScriptedPlayer victim, ScriptedPlayer medic, _, double at, uint frame) = ReadyForDefib();
        (ActiveEffectKeys keys, int[] ids) = StartDefib(victim, medic, ref frame, ref at);

        medic.Channels.Closed();
        victim.Service(at + 0.05);

        Assert.False(victim.Member.Vitals.DefibInProgress);
        Assert.False(medic.Member.Vitals.DefibUsing);
        Assert.False(medic.Member.Vitals.HeldInPlace);
        Assert.True(victim.Member.Vitals.IsDbno);
        (StableSubobjectContent removed, _) = victim.Raid.State.EffectsRemoved(victim.Player, ids, keys);
        Assert.Contains(victim.Sent, bunch => Same(bunch, removed));
    }

    private static (ScriptedPlayer Victim, ScriptedPlayer Medic, ulong ItemObject, double At, uint Frame) ReadyForDefib()
    {
        HealingItemDefinition defib = TestGameData.Data.Items.HealingItemsByTechnicalName["DA_Item_Defibrillator"];
        long assetId = TestGameData.Data.Items.ByTechnicalName[defib.TechnicalName].AssetId;
        ScriptedPlayer victim = new(loadout: InventoryTests.StandardLoadout());
        ScriptedPlayer medic = new(victim, 43,
            loadout: HealingItemUseTests.AddBeltItem(WeaponTests.WithWeapons(), 0, assetId, 2) with { UserId = 43 });
        victim.Possess();
        medic.Possess();
        (_, double at) = victim.Settle(30, 101);
        (_, at) = medic.Settle(30, at);
        at = Run(victim, medic, at + SpawnInEffect.Seconds);
        Assert.True(victim.Member.Vitals.Down());
        at = Run(victim, medic, at);

        RaidInventory inventory = medic.Member.Inventory;
        Guid id = inventory.Containers[inventory.Belt].Items[0]!.Id;
        ulong itemObject = medic.Player.HeldItems[id];
        uint frame = medic.Channels.InputFrame!.Value;

        medic.Equip(frame + 1, itemObject, 1);
        for (int step = 0; step < 12; step++)
        {
            medic.AcknowledgeSent();
            medic.Input(frame, frame + 3, position: victim.Member.Motion!.Motion.Position, weaponFlags: Allowed);
            frame += 3;
            medic.Service(at += 0.1);
            victim.Service(at += 0.1);
        }

        Assert.Equal(1, medic.Member.Weapons.QuickItemRequests);
        return (victim, medic, itemObject, at, frame);
    }

    // Starts the use and checks that the downed client is shown the effect, once. Returns the keys after it and its ids.
    private static (ActiveEffectKeys Keys, int[] Ids) StartDefib(ScriptedPlayer victim, ScriptedPlayer medic, ref uint frame, ref double at)
    {
        ulong effect = PlayerBurningTests.EffectDefault(victim, ImmobilizedEffect.Definition);
        victim.Sent.Clear();
        double? heldAt = null;
        for (int step = 0; step < 3; step++)
        {
            medic.AcknowledgeSent();
            medic.Input(frame, frame + 1, position: victim.Member.Motion!.Motion.Position, weaponFlags: step == 0 ? Press : Hold);
            frame++;
            medic.Service(at += 0.05);
            victim.Service(at += 0.05);
            heldAt ??= victim.Member.Vitals.DefibInProgress ? at : null;
        }

        Assert.True(victim.Member.Vitals.DefibInProgress);
        Assert.True(medic.Member.Vitals.DefibUsing);
        Assert.True(medic.Member.Vitals.HeldInPlace);
        // Before it, the spawn-in effect was added and removed, and going down added two effects.
        ActiveEffectKeys before = (ActiveEffectKeys.Initial.Next with { LastId = 1 }).Next.Next with { LastId = 3 };
        (StableSubobjectContent added, ActiveEffectKeys keys, int[] ids) = victim.Raid.State.SelfEffectsAdded(
            victim.Player, [new SelfEffect(effect, ActiveGameplayEffects.InfiniteDuration, 0)], victim.Raid.WorldSeconds(heldAt!.Value), before);
        Assert.Single(victim.Sent, bunch => Same(bunch, added));
        victim.Sent.Clear();
        return (keys, ids);
    }

    private static double Run(ScriptedPlayer first, ScriptedPlayer second, double at)
    {
        for (int step = 0; step < 10; step++)
        {
            first.Service(at += 0.1);
            second.Service(at += 0.1);
        }

        return at;
    }

    // Whether a bunch has this content for the player's own character, and nothing else.
    internal static bool Same(ChannelBunch bunch, StableSubobjectContent expected)
    {
        ChannelBunch encoded = Bunches.Actor(ChannelLayout.Pawn, expected.Write);
        return !bunch.PackageExports && bunch.Channel == encoded.Channel && bunch.PayloadBits == encoded.PayloadBits
            && bunch.Payload.AsSpan(0, bunch.Payload.Length).SequenceEqual(encoded.Payload);
    }
}
