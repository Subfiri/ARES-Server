using Ares.Common.Game.Inventory;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Inventory.Handling;
using Ares.Raid.World.Movement;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using static Ares.Raid.Tests.World.FirearmRig;

namespace Ares.Raid.Tests.World;

/// <summary>
/// The spread and the recoil of the gun in hand in the frames a client gets. It goes on from what they say, so a frame sent
/// for a shot or a reload step must hold how far both had got.
/// </summary>
public sealed class WeaponHandlingTests
{
    private const string Rifle = "DA_Item_AssaultRifle_LowTier_01";
    private const uint Press = Drawn + 60;

    /// <summary>A frame by which the aim has settled.</summary>
    private const uint Settled = Press + 60;

    [Theory]
    [MemberData(nameof(EveryFirearmTests.Firearms), MemberType = typeof(EveryFirearmTests))]
    public void A_shot_and_a_reload_leave_the_settled_aim_as_it_is(string gun)
    {
        (_, RaidWeapons weapons, _) = Armed(gun, 10);
        FirearmHolder holder = new(weapons);
        holder.Run(Press, Settled, Aim);
        Assert.Equal(1, Zoomed(weapons, Settled), 4);

        holder.Step(Settled + 1, Aim | Fire | Pressed);
        Assert.Equal(1, Zoomed(weapons, Settled + 1), 4);

        holder.Run(Settled + 2, Settled + 150, Aim);
        uint aimed = Stamp(weapons, WeaponHandlingFields.ZoomTimestampField, Settled + 150);
        Assert.Equal(Stamp(weapons, WeaponHandlingFields.ZoomTimestampField, Settled), aimed);
        holder.Step(Settled + 151, Aim | Reload);
        Assert.True(Zoomed(weapons, Settled + 151) > 0.9, "the reload's frame starts the aim over");
    }

    [Fact]
    public void Aiming_narrows_the_spread_over_time()
    {
        (_, RaidWeapons weapons, _) = Armed(Rifle, 60);
        FirearmHolder holder = new(weapons);
        holder.Run(Press, Press + 30, 0);
        double hip = Spread(weapons, Press + 30);
        holder.Run(Press + 31, Press + 33, Aim);
        double raising = Spread(weapons, Press + 33);
        holder.Run(Press + 34, Press + 90, Aim);
        double aimed = Spread(weapons, Press + 90);

        Assert.True(hip > raising && raising > aimed, $"{hip}, {raising}, {aimed}");
        holder.Run(Press + 91, Press + 150, 0);
        Assert.Equal(hip, Spread(weapons, Press + 150), 2);
    }

    [Fact]
    public void Shots_widen_the_spread_until_the_gun_has_rested()
    {
        (_, RaidWeapons weapons, _) = Armed(Rifle, 60);
        FirearmHolder holder = new(weapons);
        holder.Run(Press, Press + 30, 0);
        double rest = Spread(weapons, Press + 30);
        holder.Step(Press + 31, Fire | Pressed);
        double shot = Spread(weapons, Press + 31);
        holder.Run(Press + 32, Press + 61, Fire);
        double burst = Value(weapons, WeaponHandlingFields.FireSpreadField, Press + 61, 0, WeaponHandlingFields.MostSpread);
        holder.Run(Press + 62, Press + 210, 0);

        Assert.True(shot > rest, $"{shot} after a shot, {rest} before");
        Assert.True(burst > 0, "a burst left nothing");
        Assert.Equal(rest, Spread(weapons, Press + 210), 2);
    }

    [Fact]
    public void Moving_widens_the_spread_and_crouching_narrows_it()
    {
        double standing = Rest(SpreadState.Standing, 0);

        Assert.True(Rest(SpreadState.StandMoving, 300) > standing);
        Assert.True(Rest(SpreadState.Crouching, 0) < standing);
        return;

        static double Rest(SpreadState carriage, double speed)
        {
            (_, RaidWeapons weapons, _) = Armed(Rifle, 60);
            FirearmHolder holder = new(weapons) { Carriage = carriage, Speed = speed };
            holder.Run(Press, Press + 90, 0);
            Assert.Equal((ulong)carriage, Stored(weapons, WeaponHandlingFields.StateField, Press + 90));
            return Spread(weapons, Press + 90);
        }
    }

    [Fact]
    public void A_shot_kicks_upward_and_the_kick_goes_away()
    {
        (_, RaidWeapons weapons, _) = Armed(Rifle, 60);
        FirearmHolder holder = new(weapons);
        holder.Run(Press, Press + 30, 0);
        Assert.Equal(0, Pitch(weapons, Press + 30), 2);
        holder.Step(Press + 31, Fire | Pressed);
        holder.Run(Press + 32, Press + 45, Fire);
        double kicked = Pitch(weapons, Press + 45);
        Assert.True(kicked > 0.1, $"{kicked} degrees");
        holder.Run(Press + 46, Press + 200, 0);
        Assert.Equal(0, Pitch(weapons, Press + 200), 2);
    }

    [Theory]
    [InlineData("01")]
    [InlineData("02")]
    [InlineData("03")]
    public void A_stable_stock_shortens_the_recovery_from_recoil_and_spread_as_the_game_data_says(string level)
    {
        IReadOnlyDictionary<WeaponStat, WeaponStatModifier> stock =
            TestGameData.Data.Items.WeaponMods.Single(mod => mod.ItemClass.EndsWith($"BP_Item_WeaponMod_Stock_Stable_{level}_C", StringComparison.Ordinal)).Modifiers.Stats;
        double recoilShare = stock[WeaponStat.RecoilRecoveryTime].AddMultiply;
        double spreadShare = stock[WeaponStat.DispersionRecoverySpeed].AddMultiply;
        Assert.InRange(recoilShare, 0.1, 0.9);
        Assert.InRange(spreadShare, 0.1, 0.9);

        (FirearmStats rifle, double plainRecoil, double plainSpread) = Recovery();
        Assert.Equal(rifle.Firearm.Recoil.RecoverySeconds, plainRecoil, 0.001);
        Assert.Equal(rifle.Firearm.Spread.RecoverySeconds, plainSpread, 0.02 * plainSpread);

        (_, double recoil, double spread) = Recovery($"DA_Item_WeaponMod_Stock_Stable_{level}");
        Assert.Equal(plainRecoil * recoilShare, recoil, 0.001);
        Assert.Equal(plainSpread * spreadShare, spread, 0.02 * plainSpread);
        return;

        // How long the recoil and the spread of a burst take to go away, in seconds, as the frames sent to the client show it.
        static (FirearmStats Rifle, double Recoil, double Spread) Recovery(params string[] mods)
        {
            (RaidInventory inventory, RaidWeapons weapons, ContainerItem gun) = Armed(Rifle, 60, 0, mods);
            FirearmStats stats = Stats(inventory, gun);
            Assert.True(stats.Firearm.Spread.LinearRecovery);
            FirearmHolder holder = new(weapons);
            holder.Run(Press, Press + 30, 0);
            holder.Step(Press + 31, Fire | Pressed);
            holder.Run(Press + 32, Press + 70, Fire);
            uint frame = Press + 71;
            holder.Step(frame, 0);
            while ((Stored(weapons, InventoryStateFields.FlagsField, frame) & WeaponHandlingFields.FirePendingFlag) != 0)
            {
                holder.Step(++frame, 0);
            }

            // Each tick takes away the share of the spread that the time since the burst is of the whole recovery.
            uint rested = Stamp(weapons, WeaponHandlingFields.FireTimestampField, frame);
            List<double> spreads = [];
            for (uint last = frame + 15; frame < last;)
            {
                double before = FireSpread(weapons, frame);
                holder.Step(++frame, 0);
                long stamps = (SnapHookUse.Time(frame) >> SpreadParameters.TimestampShift) + WeaponHandlingFields.TimestampBias - rested;
                double since = ((stamps << SpreadParameters.TimestampShift) * PawnBlackboard.TickSeconds / PawnBlackboard.TimePerTick) + PawnBlackboard.TickSeconds;
                spreads.Add(since / (1 - (FireSpread(weapons, frame) / before)));
            }

            // The recoil's clock stops at the end of its recovery.
            holder.Run(frame + 1, frame + 60, 0);
            Assert.Equal(0, Pitch(weapons, frame + 60), 2);
            return (stats, Value(weapons, WeaponHandlingFields.RecoilTimerField, frame + 60, 0, WeaponHandlingFields.MostRecoilTimer), spreads.TakeLast(8).Average());
        }
    }

    [Fact]
    public void An_older_frame_says_what_was_on_its_tick()
    {
        (_, RaidWeapons weapons, _) = Armed(Rifle, 60);
        FirearmHolder holder = new(weapons);
        holder.Run(Press, Press + 5, Aim);
        double then = Spread(weapons, Press + 5);
        holder.Run(Press + 6, Press + 20, Aim);

        Assert.Equal(then, Spread(weapons, Press + 5));
        Assert.True(Spread(weapons, Press + 20) < then);
    }

    [Theory]
    [InlineData(Aim, Aim)]
    [InlineData(0UL, Aim)]
    [InlineData(Aim, 0UL)]
    public void The_spread_and_the_recoil_go_on_as_before_over_frames_the_client_skipped(ulong before, ulong after)
    {
        (_, RaidWeapons skipping, _) = Armed(Rifle, 60);
        (_, RaidWeapons whole, _) = Armed(Rifle, 60);
        FirearmHolder one = new(skipping);
        FirearmHolder other = new(whole);
        foreach (FirearmHolder holder in (FirearmHolder[])[one, other])
        {
            holder.Step(Press, before | Fire | Pressed);
            holder.Run(Press + 1, Press + 6, before);
        }

        one.Step(Press + 10, after);
        other.Run(Press + 7, Press + 9, before);
        other.Step(Press + 10, after);

        Assert.True(Pitch(whole, Press + 10) > 0.02, "the kick is over before the skipped frames");
        Assert.Equal(Handling(whole, Press + 10), Handling(skipping, Press + 10));
    }

    [Fact]
    public void A_shot_on_the_tick_that_ends_the_aim_kicks_as_an_aimed_one()
    {
        double aimed = Kick(Aim, Aim);

        Assert.Equal(aimed, Kick(Aim, 0));
        Assert.True(Kick(0, 0) > aimed, "the gun kicks no less while aiming");
        return;

        static double Kick(ulong before, ulong shot)
        {
            (_, RaidWeapons weapons, _) = Armed(Rifle, 60);
            FirearmHolder holder = new(weapons);
            holder.Run(Press, Settled, before);
            holder.Step(Settled + 1, shot | Fire | Pressed);
            Assert.Equal(shot == Aim, holder.State.Zoom);
            return Pitch(weapons, Settled + 1);
        }
    }

    [Fact]
    public void Other_clients_get_the_flags_of_the_spread_and_the_recoil_but_not_their_values()
    {
        (_, RaidWeapons weapons, _) = Armed(Rifle, 60);
        FirearmHolder holder = new(weapons);
        holder.Run(Press, Settled, Aim);
        holder.Step(Settled + 1, Aim | Fire | Pressed);
        PendulumVariable own = weapons.Variables(Settled + 1).Single(item => item.Slot == WeaponProtocol.InventorySlot);
        PendulumVariable observed = weapons.ObservedVariables(Settled + 1, SnapHookUse.None).Single(item => item.Slot == WeaponProtocol.InventorySlot);
        PendulumVariable start = PawnBlackboard.InitialState.Single(item => item.Slot == WeaponProtocol.InventorySlot);
        IReadOnlyList<PendulumField> fields = PendulumRegistry.Descriptors[WeaponProtocol.InventoryDescriptor].Fields;

        // What they get is all there; the values they don't get stay as they were.
        Assert.NotEqual(0UL, Last(observed, InventoryStateFields.FlagsField) & WeaponHandlingFields.FirePendingFlag);
        Assert.Equal(Of(own, sent: true), Of(observed, sent: true));
        Assert.NotEqual(Of(own, sent: false), Of(observed, sent: false));
        Assert.All(HandlingFields(), field => Assert.Equal(start.Values.LastOrDefault(value => value.Field == field), observed.Values.LastOrDefault(value => value.Field == field)));
        return;

        PendulumIntegerValue[] Of(PendulumVariable node, bool sent) =>
            [.. node.Values.OfType<PendulumIntegerValue>().Where(value => fields[value.Field].Flags.HasFlag(PendulumFieldFlags.Others) == sent).OrderBy(value => value.Field)];
    }

    [Fact]
    public void The_inventory_state_names_the_gun_whose_spread_it_is()
    {
        (_, RaidWeapons weapons, ContainerItem gun) = Armed(Rifle, 60);
        Run(weapons, Press, Press + 1, 0);

        PendulumVariable node = weapons.Variables(Press + 1, new Dictionary<Guid, ulong> { [gun.Id] = 4242 }).Single(item => item.Slot == WeaponProtocol.InventorySlot);

        Assert.Equal(4242UL, Last(node, WeaponHandlingFields.WeaponField));
    }

    [Fact]
    public void The_simulation_leaves_the_other_flags_alone()
    {
        (_, RaidWeapons weapons, _) = Armed(Rifle, 60);
        FirearmHolder holder = new(weapons);
        holder.Run(Press, Press + 3, Aim);

        ulong flags = Stored(weapons, InventoryStateFields.FlagsField, Press + 3);

        Assert.NotEqual(0UL, flags & InventoryStateFields.BufferedSecondaryFireFlag);
        Assert.NotEqual(0UL, flags & WeaponHandlingFields.RecoveringFlag);
    }

    /// <summary>Every field of the inventory state that holds the spread or the recoil, but for their flags.</summary>
    private static IEnumerable<int> HandlingFields() => new WeaponSpread().Values(_ => 0).Concat(new WeaponRecoil().Values()).Select(value => value.Field);

    /// <summary>All that a frame says of the spread and the recoil, flags included.</summary>
    private static ulong[] Handling(RaidWeapons weapons, uint frame) =>
        [Stored(weapons, InventoryStateFields.FlagsField, frame) & WeaponHandlingFields.Flags, .. HandlingFields().Select(field => Stored(weapons, field, frame))];

    /// <summary>How far the holder aims, from 0 to 1.</summary>
    private static double Zoomed(RaidWeapons weapons, uint frame) => Value(weapons, WeaponHandlingFields.ZoomBlendField + 2, frame, 0, 1);

    private static double Spread(RaidWeapons weapons, uint frame) => Value(weapons, WeaponHandlingFields.SpreadField, frame, 0, WeaponHandlingFields.MostSpread);

    /// <summary>The part of the spread that shots added.</summary>
    private static double FireSpread(RaidWeapons weapons, uint frame) => Value(weapons, WeaponHandlingFields.FireSpreadField, frame, 0, WeaponHandlingFields.MostSpread);

    private static double Pitch(RaidWeapons weapons, uint frame) =>
        Value(weapons, WeaponHandlingFields.RecoilPitchField, frame, -WeaponHandlingFields.MostRecoil, WeaponHandlingFields.MostRecoil);

    private static double Value(RaidWeapons weapons, int field, uint frame, double least, double most) =>
        least + (Stored(weapons, field, frame) / (double)ushort.MaxValue * (most - least));

    private static uint Stamp(RaidWeapons weapons, int field, uint frame) => checked((uint)Stored(weapons, field, frame));

    private static ulong Stored(RaidWeapons weapons, int field, uint frame) => Last(weapons.Variables(frame).Single(item => item.Slot == WeaponProtocol.InventorySlot), field);

    private static ulong Last(PendulumVariable node, int field) => node.Values.OfType<PendulumIntegerValue>().Last(value => value.Field == field).Value;
}
