using Ares.Common.Game;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Skills;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.Skills;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>A raider's skills in a raid with the game's skills: what the server does with them, and what the clients are shown.</summary>
public sealed class PlayerSkillTests
{
    // The skill that raises the carrying limit.
    internal static CharacterSkillDefinition CarryWeight =>
        TestGameData.Data.Skills.Registry.Levelable.Single(skill => skill.Effect.Modifiers.Any(modifier => modifier.Attribute == PropertyNames.MaxWeight));

    // The skills Raid acts on.
    private static AppliedSkills Applied => TestGameData.Raid.Skills;

    private static SkillRank[] EverySkill => [.. TestGameData.Data.Skills.All.Select(Highest)];

    [Fact]
    public void The_carry_weight_skill_raises_the_limit_the_client_is_shown()
    {
        ScriptedPlayer session = Ready(out _, out _, Highest(CarryWeight));
        float limit = (float)session.Member.Inventory.MaxWeight;
        float extra = (float)CarryWeight.LevelValues[^1];
        Dictionary<string, object?> attributes = InventoryTests.CharacterAttributes(session);
        Assert.Equal(limit, attributes[$"{PropertyNames.MaxWeight}.{PropertyNames.BaseValue}"]);
        Assert.Equal(limit + extra, attributes[$"{PropertyNames.MaxWeight}.{PropertyNames.CurrentValue}"]);
        Assert.Equal(1, EffectsShown(session, CarryWeight, extra));
    }

    [Fact]
    public void A_raider_slows_down_only_above_the_raised_limit()
    {
        ScriptedPlayer session = Ready(out uint frame, out double at, Highest(CarryWeight));
        ScriptedPlayer unskilled = Ready(out uint otherFrame, out double otherAt);
        double limit = session.Member.Inventory.MaxWeight;
        double extra = CarryWeight.LevelValues[^1];
        Load(session, limit + (extra / 2));
        Load(unskilled, limit + (extra / 2));
        Run(session, ref frame, ref at);
        Run(unskilled, ref otherFrame, ref otherAt);
        Assert.InRange(session.Member.Inventory.Weight, limit + 0.01, limit + extra);
        Assert.Equal(CarriedMovement.None, session.Channels.MovementLoad);
        Assert.Equal(CarriedLoad.OverEncumbered, unskilled.Channels.MovementLoad.Load);

        Load(session, limit + extra + 0.01);
        session.Sent.Clear();
        Run(session, ref frame, ref at);
        Assert.Equal(CarriedMovement.Of((float)session.Member.Inventory.Weight, (float)(limit + extra), RaidSettings.DefaultOverweightSlowdownPercent), session.Channels.MovementLoad);
        Assert.Equal(CarriedLoad.OverEncumbered, session.Channels.MovementLoad.Load);
    }

    [Fact]
    public void A_weight_change_keeps_the_limits_base_and_current_values()
    {
        ScriptedPlayer session = Ready(out uint frame, out double at, new SkillRank(CarryWeight.AssetId, 1));
        Assert.Contains(session.Sent, bunch => ChangesAbilities(session, bunch));
        session.Sent.Clear();
        Load(session, session.Member.Inventory.Weight + 1);
        Run(session, ref frame, ref at);
        float limit = (float)session.Member.Inventory.MaxWeight;
        Dictionary<string, object?> attributes = Assert.Single(InventoryTests.AttributeDeliveries(session),
            values => values.ContainsKey($"{PropertyNames.MaxWeight}.{PropertyNames.CurrentValue}"));
        Assert.Equal(limit, attributes[$"{PropertyNames.MaxWeight}.{PropertyNames.BaseValue}"]);
        Assert.Equal(limit + (float)CarryWeight.LevelValues[0], attributes[$"{PropertyNames.MaxWeight}.{PropertyNames.CurrentValue}"]);
        // The client has the skill's effect already: nothing about effects follows.
        Assert.DoesNotContain(session.Sent, bunch => ChangesAbilities(session, bunch));
    }

    [Fact]
    public void The_stamina_skills_change_the_characters_stamina()
    {
        ScriptedPlayer skilled = Ready(out _, out _, EverySkill);
        StaminaProfile stamina = skilled.Member.Stamina;
        Assert.Equal(125f, stamina.Maximum);
        Assert.Equal((float)Skill(GameNames.SkillTags.StaminaRegenWeightBuffer).LevelValues[^1], stamina.RechargeWeightBuffer);
        Assert.Equal(Skill(GameNames.SkillTags.CrouchedStaminaRegenMultiplier).LevelValues[^1], stamina.CrouchedRechargeMultiplier);
        Assert.Equal(Skill(GameNames.SkillTags.ExhaustedStateExitThreshold).LevelValues[^1], stamina.ExhaustedExitThreshold);
        Assert.Equal(Skill(GameNames.SkillTags.TraversalStaminaCost).LevelValues[^1], stamina.TraversalCostMultiplier);
        Assert.Equal(Skill(GameNames.SkillTags.DodgeRollStaminaCost).LevelValues[^1], stamina.DodgeRollCostMultiplier);
        Assert.Equal(Skill(GameNames.SkillTags.MeleeStaminaCost).LevelValues[^1], stamina.MeleeCostMultiplier);
        Assert.True(stamina is { FreeVaults: true, ExhaustedVaultsDisabled: true, RunsOnFumes: true });

        Assert.Equal(StaminaProfile.Default, Ready(out _, out _).Member.Stamina);
    }

    [Fact]
    public void The_search_breach_and_downed_skills_change_how_the_character_does_them()
    {
        RaidPlayer skilled = Ready(out _, out _, EverySkill).Member;
        Assert.Equal(
            new LootRevealModifiers(Skill(GameNames.SkillTags.LootRevealDuration).LevelValues[^1], Skill(GameNames.SkillTags.DoubleLootReveal).LevelValues[^1],
                Skill(GameNames.SkillTags.LootingNoise).LevelValues[^1]),
            skilled.LootReveal);
        Assert.Equal(10 * Skill(GameNames.SkillTags.BreachDuration).LevelValues[^1], SkilledCharacter.BreachSeconds(skilled.Skills, 10));
        DownedModifiers downed = SkilledCharacter.Downed(skilled.Skills);
        Assert.Equal(Skill(GameNames.SkillTags.DownedDamage).LevelValues[^1], downed.DamageMultiplier);
        Assert.Equal(Skill(GameNames.SkillTags.DownedBleedRate).LevelValues[^1], downed.BleedRate, 6);

        RaidPlayer unskilled = Ready(out _, out _).Member;
        Assert.Equal(new LootRevealModifiers(), unskilled.LootReveal);
        Assert.Equal(10, SkilledCharacter.BreachSeconds(unskilled.Skills, 10));
        Assert.Equal(new DownedModifiers(), SkilledCharacter.Downed(unskilled.Skills));
    }

    [Fact]
    public void The_weapon_weight_skill_halves_the_weapons_in_the_weapon_slots_only()
    {
        PlayerLoadout loadout = WeaponTests.WithWeapons();
        RaidInventory plain = new(TestGameData.Items, loadout);
        RaidInventory lighter = new(TestGameData.Items, loadout, lighterWeapons: true);
        ContainerItem weapon = lighter.Containers[lighter.Loadout].Items[InventoryBlackboard.Firearm1Slot]!;
        double heavy = plain.Weight;
        double round = weapon.AmmoInClip * TestGameData.Items.UnitWeights[(ushort)TestGameData.Items.HeavyAmmo.UsableIndex];
        double saved = (TestGameData.Items.UnitWeights[weapon.AssetIndex] + round) / 2;
        Assert.True(saved > 0);
        Assert.Equal(heavy - saved, lighter.Weight, 6);

        // In the backpack the weapon weighs all of itself again.
        int free = Enumerable.Range(0, lighter.Containers[lighter.Backpack].Items.Count).First(slot => lighter.Containers[lighter.Backpack].Items[slot] is null);
        Assert.True(lighter.Apply(ShieldTests.Swap(lighter.Loadout, InventoryBlackboard.Firearm1Slot, lighter.Backpack, free)));
        Assert.Equal(heavy, lighter.Weight, 6);

        // A raider with the skill gets the lighter weapons.
        ScriptedPlayer session = new(loadout: loadout with { Skills = [Highest(Skill(GameNames.SkillTags.ReducedWeaponEncumbrance))] });
        Assert.Equal(heavy - saved, session.Member.Inventory.Weight, 6);
        Assert.Equal(heavy, new ScriptedPlayer(loadout: loadout).Member.Inventory.Weight, 6);
    }

    [Fact]
    public void The_movement_and_fall_skills_change_how_the_character_moves_and_lands()
    {
        CharacterSkills skills = Ready(out _, out _, EverySkill).Member.Skills;
        Assert.Equal(
            new MovementSkills
            {
                CrouchSpeedMultiplier = HighestValue(GameNames.SkillTags.CrouchMovementSpeed),
                EncumberedSprinting = true,
                EncumberedMoveSpeedMultiplier = HighestValue(GameNames.SkillTags.EncumberedMoveSpeed),
                SprintBurstSeconds = HighestValue(GameNames.SkillTags.SprintBoostDuration),
                ScrambleSeconds = HighestValue(GameNames.SkillTags.ScrambleDuration),
                SlideFrictionMultiplier = HighestValue(GameNames.SkillTags.SlideFriction),
                ClimbSpeedMultiplier = HighestValue(GameNames.SkillTags.ClimbSpeed),
                CrawlSpeedMultiplier = HighestValue(GameNames.SkillTags.DownedMovementSpeed),
                QuickRoll = true,
                RecoveryRollHeightAddend = HighestValue(GameNames.SkillTags.RecoveryRollHeight),
                FastLandingRecovery = true,
                KeepsFlow = true,
                VaultSpring = true,
                WallRun = true,
                BullRush = TestGameData.Data.Movement.Ram is not null,
                WallLeapSpeedMultiplier = HighestValue(GameNames.SkillTags.WallLeapSpeed),
            },
            SkilledCharacter.Movement(skills));
        Assert.Equal(FallDamageModifiers.None with { DamageMultiplier = HighestValue(GameNames.SkillTags.FallDamage) }, SkilledCharacter.Falls(skills));

        CharacterSkills none = Ready(out _, out _).Member.Skills;
        Assert.Equal(MovementSkills.None, SkilledCharacter.Movement(none));
        Assert.Equal(FallDamageModifiers.None, SkilledCharacter.Falls(none));
        return;

        static double HighestValue(string tag) => Skill(tag).LevelValues[^1];
    }

    [Fact]
    public void The_simulated_character_moves_with_its_players_skills()
    {
        double plain = Crouched([]);
        double skilled = Crouched([Highest(Skill(GameNames.SkillTags.CrouchMovementSpeed))]);
        Assert.Equal(plain * Skill(GameNames.SkillTags.CrouchMovementSpeed).LevelValues[^1], skilled, 1.0);
        return;

        static double Crouched(SkillRank[] skills)
        {
            ScriptedPlayer session = Ready(out uint frame, out double at, skills);
            double fastest = 0;
            for (int step = 0; step < 40; step++)
            {
                session.Input(frame, frame + 1, buttons: MovementButtons.Crouch, forward: 126);
                frame++;
                session.Service(at += PawnBlackboard.TickSeconds);
                Vector3D velocity = session.Channels.SimulatedCharacter!.Value.Velocity;
                fastest = Math.Max(fastest, Math.Sqrt((velocity.X * velocity.X) + (velocity.Y * velocity.Y)));
            }

            return fastest;
        }
    }

    [Fact]
    public void A_client_is_shown_the_stamina_attributes_its_skills_change()
    {
        CharacterSkillDefinition buffer = Skill(GameNames.SkillTags.StaminaRegenWeightBuffer);
        Dictionary<string, object?> skilled = InventoryTests.CharacterAttributes(Ready(out _, out _, new SkillRank(buffer.AssetId, 1), Highest(Skill(GameNames.SkillTags.IncreasedMaxStamina))));
        // The effect that raises the maximum has no modifier: the server sets the base value too.
        Assert.Equal((125f, 125f), (skilled[$"{PropertyNames.MaxStamina}.{PropertyNames.BaseValue}"], skilled[$"{PropertyNames.MaxStamina}.{PropertyNames.CurrentValue}"]));
        Assert.Equal(125f, skilled[$"{PropertyNames.Stamina}.{PropertyNames.CurrentValue}"]);
        Assert.Equal((float)buffer.LevelValues[0], skilled[$"{PropertyNames.StaminaRechargeWeightBuffer}.{PropertyNames.CurrentValue}"]);
        Assert.DoesNotContain($"{PropertyNames.StaminaRechargeWeightBuffer}.{PropertyNames.BaseValue}", skilled.Keys);

        Dictionary<string, object?> unskilled = InventoryTests.CharacterAttributes(Ready(out _, out _));
        Assert.DoesNotContain(unskilled.Keys, key => key.StartsWith(PropertyNames.MaxStamina, StringComparison.Ordinal)
            || key.StartsWith(PropertyNames.StaminaRechargeWeightBuffer, StringComparison.Ordinal));
    }

    [Fact]
    public void Every_client_reads_the_skills_from_the_characters_frames()
    {
        (Dictionary<int, PendulumSlot> own, Dictionary<int, PendulumSlot> observed) = FramesOf(EverySkill);
        AssertSkills(own);
        AssertSkills(observed);
    }

    [Fact]
    public void Nothing_but_the_skills_raid_acts_on_reaches_the_client_or_the_rules()
    {
        ScriptedPlayer session = Ready(out _, out _, EverySkill);
        CharacterSkillRegistry registry = TestGameData.Data.Skills.Registry;
        CharacterSkillDefinition[] others = [.. registry.Levelable.Concat(registry.Switched).Where(skill => !Applied.Contains(skill))];
        Assert.NotEmpty(others);
        Assert.Contains(EffectName(CarryWeight), ExportedPaths(session));
        Assert.All(others, skill => Assert.DoesNotContain(EffectName(skill), ExportedPaths(session)));
        Assert.All(others.SelectMany(skill => skill.LevelTag is { } tag ? [tag] : skill.Effect.GrantedTags), tag => Assert.False(session.Member.Skills.Has(tag)));
    }

    // The frames of a raider with these skills: what their own client and another player's know.
    private static (Dictionary<int, PendulumSlot> Own, Dictionary<int, PendulumSlot> Observed) FramesOf(SkillRank[] skills)
    {
        ScriptedPlayer watcher = new(loadout: InventoryTests.StandardLoadout());
        ScriptedPlayer raider = new(watcher, 43, InventoryTests.StandardLoadout() with { UserId = 43, Skills = skills });
        watcher.Possess();
        raider.Possess();
        watcher.Settle(30, 100);
        (uint frame, double at) = OwnFrames(raider, out Dictionary<int, PendulumSlot> own);

        Vector3D position = raider.Member.Spawn.Location;
        (int channel, _) = MultiplayerTests.Watch(watcher, raider, ref frame, ref at, position);

        // Once the client confirmed no frame for its whole history, a full frame follows, which holds everything it knows.
        uint confirmed = raider.Member.Motion!.Tick;
        while (raider.Member.Motion!.Tick - confirmed < PendulumFrames.History)
        {
            raider.Input(frame, frame + 3, position: position);
            frame += 3;
            watcher.LoseNextPacket = true;
            watcher.Service(at += 0.1);
        }

        raider.Input(frame, frame + 3, position: position);
        watcher.Sent.Clear();
        watcher.HoldAcknowledgements = true;
        watcher.Service(at + 0.1);
        return (own, watcher.PawnFrame([], channel, PendulumCodec.Others));
    }

    [Fact]
    public void A_raider_without_skills_has_none_in_their_frames()
    {
        ScriptedPlayer session = new(loadout: InventoryTests.StandardLoadout());
        session.Possess();
        OwnFrames(session, out Dictionary<int, PendulumSlot> own);
        PendulumSlot node = CharacterSkillsTests.Node(own);
        Assert.Equal(0UL, CharacterSkillsTests.Switched(node));
        Assert.All(Enumerable.Range(0, CharacterSkillRegistry.Capacity), index => Assert.Equal(0, CharacterSkillsTests.LevelAt(node, index)));
    }

    [Fact]
    public void A_reconnected_client_is_shown_the_skills_again()
    {
        ScriptedPlayer session = Ready(out _, out _, Highest(CarryWeight));
        ScriptedPlayer again = new(session, session.Principal.UserId, reserved: true);
        again.Possess();
        (uint frame, double at) = again.Settle(30, 200);
        Run(again, ref frame, ref at);
        Assert.Same(session.Member, again.Member);
        Assert.Equal(1, EffectsShown(again, CarryWeight, (float)CarryWeight.LevelValues[^1]));
    }

    [Fact]
    public void The_model_can_carry_every_skill_of_the_game()
    {
        CharacterSkillRegistry registry = TestGameData.Data.Skills.Registry;
        string[] switches = [.. registry.Switched.SelectMany(skill => skill.Effect.GrantedTags)];
        AppliedSkills all = new(TestGameData.Data.Skills, [.. registry.Levelable.Select(skill => skill.LevelTag!), .. switches]);
        CharacterSkills skills = new(TestGameData.Data, all, EverySkill);
        Assert.All(registry.Levelable, skill => Assert.Equal(skill.LevelValues[skill.MaxLevel - 1], skills.Value(skill.LevelTag!)));
        Assert.All(switches, tag => Assert.True(skills.Has(tag)));
    }

    // Every skill Raid acts on and no other is in the frame: the level of one with levels in the skill node; the bit of one
    // that is on or off there, and its tag, where the graph tracks it, in the graph's tags and their mask.
    private static void AssertSkills(IReadOnlyDictionary<int, PendulumSlot> state)
    {
        CharacterSkillRegistry registry = TestGameData.Data.Skills.Registry;
        PendulumSlot node = CharacterSkillsTests.Node(state);
        CharacterSkillDefinition[] switched = [.. registry.Switched.Where(Applied.Contains)];
        Assert.NotEmpty(switched);
        Assert.Equal(switched.Aggregate(0UL, (bits, skill) => bits | (1UL << registry.IndexOf(skill)!.Value)), CharacterSkillsTests.Switched(node));
        Assert.All(Enumerable.Range(0, CharacterSkillRegistry.Capacity), index => Assert.Equal(
            index < registry.Levelable.Length && Applied.Contains(registry.Levelable[index]) ? registry.Levelable[index].MaxLevel : 0,
            CharacterSkillsTests.LevelAt(node, index)));
        ulong every = Bits(registry.Switched.SelectMany(skill => skill.Effect.GrantedTags));
        ulong shown = Bits(switched.SelectMany(skill => skill.Effect.GrantedTags));
        Assert.NotEqual(0UL, shown);
        Assert.Equal((shown, shown), (CharacterSkillsTests.GraphTags(state) & every, CharacterSkillsTests.GraphTagMask(state) & every));
        return;

        static ulong Bits(IEnumerable<string> tags) => tags.Aggregate(0UL, (bits, tag) => bits | (TestGameData.Data.Movement.FindGraphTag(tag)?.Mask ?? 0));
    }

    // Decodes the character's frames for its own client from the one it opens with to the last while its items are set up.
    private static (uint Frame, double At) OwnFrames(ScriptedPlayer session, out Dictionary<int, PendulumSlot> state)
    {
        state = session.SpawnState;
        (uint frame, double at) = (30, 100);
        for (int step = 0; step < 10 && session.Channels.BlackboardFrames < ScriptedPlayer.SettledFrames; step++)
        {
            int frames = session.Channels.BlackboardFrames;
            session.Sent.Clear();
            session.Input(frame, frame + 3, position: session.Member.Spawn.Location);
            session.Service(at += 0.1);
            frame += 3;
            if (session.Channels.BlackboardFrames > frames)
            {
                state = session.PawnFrame(state);
            }
        }

        return (frame, at);
    }

    /// <summary>The skill game code knows by <paramref name="tag"/>.</summary>
    internal static CharacterSkillDefinition Skill(string tag) => TestGameData.Data.Skills.Registry.Levelable.Concat(TestGameData.Data.Skills.Registry.Switched)
        .Single(skill => skill.LevelTag == tag || skill.Effect.GrantedTags.Contains(tag));

    internal static SkillRank Highest(CharacterSkillDefinition skill) => new(skill.AssetId, skill.MaxLevel);

    // Whether a bunch updates the character's ability system, which holds its active effects.
    private static bool ChangesAbilities(ScriptedPlayer session, ChannelBunch bunch)
    {
        if (bunch is not { Channel: ChannelLayout.Pawn, PackageExports: false, Opened: false })
        {
            return false;
        }

        try
        {
            return StableSubobjectContent.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Guid == session.Player.AbilitySystem;
        }
        catch (InvalidPacketException)
        {
            return false;
        }
    }

    private static string EffectName(CharacterSkillDefinition skill) => $"Default__{WorldState.EffectClass(skill.Effect.EffectClass).ClassName}";

    private static IEnumerable<string> ExportedPaths(ScriptedPlayer session) => Exported(session).Select(record => record.Path);

    // The game's objects the client was told an id of.
    private static IEnumerable<StaticObjectExport> Exported(ScriptedPlayer session) => session.Sent.Where(bunch => bunch.PackageExports)
        .SelectMany(bunch => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Exports.Records.Values.OfType<StaticObjectExport>());

    // How many times the client was sent this skill's effect among its character's active effects: at any service, as the
    // effect after the spawn-in one, which is still there or already removed.
    private static int EffectsShown(ScriptedPlayer session, CharacterSkillDefinition skill, float magnitude)
    {
        if (Exported(session).FirstOrDefault(record => record.Path == EffectName(skill)) is not { Guid: var definition })
        {
            return 0;
        }

        SelfEffect effect = new(definition, ActiveGameplayEffects.InfiniteDuration, 0) { ModifierMagnitudes = [magnitude] };
        ActiveEffectKeys spawning = ActiveEffectKeys.Initial.Next with { LastId = 1 };
        ChannelBunch[] expected =
        [
            .. session.ServiceTimes.SelectMany(at => new[] { spawning, spawning.Next }.Select(keys =>
                Bunches.Actor(ChannelLayout.Pawn, session.Raid.State.SelfEffectsAdded(session.Player, [effect], session.Raid.WorldSeconds(at), keys).Content.Write))),
        ];
        return session.Sent.Count(bunch => expected.Any(shown => bunch.Channel == shown.Channel && !bunch.PackageExports && bunch.PayloadBits == shown.PayloadBits
            && bunch.Payload.AsSpan(0, shown.Payload.Length).SequenceEqual(shown.Payload)));
    }

    private static void Load(ScriptedPlayer session, double weight)
    {
        ushort item = session.Member.Inventory.Items.UnitWeights.Where(entry => entry.Value <= CarryWeight.LevelValues[^1] / 2).MaxBy(entry => entry.Value).Key;
        while (session.Member.Inventory.Weight < weight)
        {
            Assert.Equal(1, session.Member.Inventory.PickUp(new ContainerItem(item, Guid.NewGuid(), 1, 1)));
        }
    }

    // A possessed raider with these skills, past the spawn-in effect, with its abilities granted.
    private static ScriptedPlayer Ready(out uint frame, out double at, params SkillRank[] skills)
    {
        ScriptedPlayer session = new(loadout: InventoryTests.StandardLoadout() with { Skills = skills });
        session.Possess();
        (frame, at) = session.Settle(30, 100);
        at += SpawnInEffect.Seconds;
        Run(session, ref frame, ref at);
        return session;
    }

    private static void Run(ScriptedPlayer session, ref uint frame, ref double at)
    {
        for (int step = 0; step < 8; step++)
        {
            session.Input(frame, frame + 3, position: session.Member.Spawn.Location);
            session.Input(frame + 3, frame + 4, position: session.Member.Spawn.Location);
            frame += 4;
            session.Service(at += 0.05);
        }
    }
}
