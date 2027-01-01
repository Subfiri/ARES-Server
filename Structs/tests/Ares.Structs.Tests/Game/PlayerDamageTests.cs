using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Tests.Game;

public sealed class PlayerDamageTests
{
    private const ulong Wasp = 12010;
    private const ulong DroneBulletDefaults = 5631;

    // The vectors' network tags (GameplayCue.Damage.Bullet and GameplayCue.Damage.Poison) and the index bits of their list.
    private const int TagBits = 15;
    private static readonly NetGameplayTag s_bulletDamage = new(5043, TagBits);
    private static readonly NetGameplayTag s_poisonDamage = new(5049, TagBits);

    private static readonly NetFieldTable s_bulletProxy = new(GameReplication.Catalog, BulletProxyCall.ComponentClass);

    [Fact]
    public void Calls_and_handles_sit_where_the_schema_puts_them()
    {
        Assert.Equal((8, 9, 10), (HealthComponentCalls.TakeDamageField, HealthComponentCalls.ArmorBreakField, HealthComponentCalls.HitReactField));
        Assert.Equal(32, GameplayCueExecutedCall.Field);
        Assert.Equal(4, s_bulletProxy.Field(BulletExpensiveHitEffect.Function).Index);
        PropertyLayout item = new(GameReplication.Catalog, ClassPaths.ItemBase);
        Assert.Equal(12, ArmorItemProperties.DurabilityHandle);
        Assert.Equal(ArmorItemProperties.ArmorValueHandle - 1, item.Commands.Max(command => command.Handle));
    }

    [Fact]
    public void A_heal_over_time_heal_codes_as_negative_damage_the_character_dealt_itself()
    {
        NetObjectReference character = new(18382);
        const float Heal = (float)(-20.0 / 11);
        ActorFieldPayload react = new HitReactCall(default, character, Heal, false, s_poisonDamage, true).ToPayload();
        ActorFieldPayload damage = new DamageTakenCall(character, character, Heal, Heal, ArcDamageType.Blunt, 83.5f - Heal, 83.5f, default, default, default).ToPayload();

        Assert.Equal(("010000767e08040000002fbae8ff75ee24", 134L), (Convert.ToHexStringLower(react.Payload), react.PayloadBits));
        Assert.Equal(("effc10e8fc1078d145ff7dd145ff0548175515020038150a2208004000400040", 255L), (Convert.ToHexStringLower(damage.Payload), damage.PayloadBits));
    }

    [Fact]
    public void A_shielded_hit_codes_as_official_sends_it()
    {
        HitReactCall react = new((20, 125, 0), new NetObjectReference(DroneBulletDefaults), 1.5, false, s_bulletDamage, true);
        DamageTakenCall damage = new(new NetObjectReference(Wasp), new NetObjectReference(DroneBulletDefaults), 2.5f, 1.5f, ArcDamageType.Blunt, 98.5f, 100f,
            new Vector3D(438667, 541828, -40420), new Vector3D(438740, 542289, -40663), new Vector3D(Normal(10193), Normal(9018), 0));

        ActorContentBlock block = HealthComponentCalls.Block([react.ToPayload(), damage.ToPayload()]);

        Assert.Equal(
            ("ca9fa20fe0bf55000000000000fc1fcf4ee233c1ab75ffad000040800000807f0000008a8500009085aa8bb18690087188fd2a75ac89324229613ffa4467040010", 517L),
            Hex(block));
        IReadOnlyList<ActorFieldPayload> calls = HealthComponentCalls.ReadBlock(block);
        Assert.Equal(react, HitReactCall.Read(calls[0], TagBits));
        Assert.Equal(damage, DamageTakenCall.Read(calls[1]));
    }

    [Fact]
    public void Every_damage_record_round_trips_bit_for_bit()
    {
        foreach ((string hex, long bits) in PlayerDamageVectors.DamageTaken)
        {
            DamageTakenCall call = DamageTakenCall.Read(Payload(HealthComponentCalls.TakeDamageField, hex, bits));
            Assert.Equal((DamageTakenCall.DefaultUnknownFlags, Wasp, DroneBulletDefaults, 2.5f, ArcDamageType.Blunt),
                (call.UnknownFlags, call.DamageInstigatorActor.Guid, call.DamageCauserActor.Guid, call.TotalRawDamageDealt, call.DamageType));
            Assert.Equal(call.PreviousHealth - call.PhysicalDamageDealt, call.CurrentHealth);
            Assert.Equal((hex, bits), Hex(call.ToPayload()));
        }
    }

    [Fact]
    public void A_damage_record_goes_to_the_health_component_of_other_actors_too()
    {
        (string hex, long bits) = PlayerDamageVectors.DamageTaken[0];
        DamageTakenCall hit = DamageTakenCall.Read(Payload(HealthComponentCalls.TakeDamageField, hex, bits));

        ActorContentBlock block = ActorHealthComponentCalls.Block(hit);

        Assert.Equal((3, 4), (ActorHealthComponentCalls.TakeDamageField, ActorHealthComponentCalls.FieldCount));
        Assert.Equal(hit, ActorHealthComponentCalls.Read(block));
        Assert.Throws<InvalidPacketException>(() => ActorHealthComponentCalls.Read(block with { HasRepLayout = true }));
    }

    [Fact]
    public void Every_hit_reaction_round_trips_bit_for_bit()
    {
        foreach ((string hex, long bits) in PlayerDamageVectors.HitReacts)
        {
            HitReactCall call = HitReactCall.Read(Payload(HealthComponentCalls.HitReactField, hex, bits), TagBits);
            Assert.Equal((DroneBulletDefaults, s_bulletDamage, true, false), (call.CausedBy.Guid, call.DamageTypeTag, call.SkipLocalCauser, call.IsHeadshot));
            Assert.Equal((hex, bits), Hex(call.ToPayload()));
        }
    }

    [Fact]
    public void A_hit_normal_is_the_horizontal_direction_of_the_hit()
    {
        Assert.Equal(((sbyte)20, (sbyte)125, (sbyte)0), HitReactCall.HitNormalOf(new Vector3D(438740 - 438667, 542289 - 541828, -40663 + 40420)));
        Assert.Equal(((sbyte)-127, (sbyte)0, (sbyte)0), HitReactCall.HitNormalOf(new Vector3D(-3, 0, 5)));
        Assert.Equal(default, HitReactCall.HitNormalOf(new Vector3D(0, 0, -1)));
    }

    [Fact]
    public void A_hit_cue_codes_as_official_sends_it()
    {
        GameplayCueExecutedCall cue = new(s_bulletDamage,
            new GameplayCueParameters(1.5f / 100, 0, new Vector3D(438739.8, 542289, -40663), default, new NetObjectReference(Wasp), [0]));

        Assert.Equal(("609dc0b3934c817e14aee3c11ac90ba9fc4a692ee757eb060000", 208L), Hex(cue.ToBlock()));
        foreach ((string hex, long bits) in PlayerDamageVectors.Cues)
        {
            GameplayCueExecutedCall read = GameplayCueExecutedCall.Read(Payload(GameplayCueExecutedCall.Field, hex, bits), TagBits);
            Assert.Equal((s_bulletDamage, Wasp, (short)0), (read.CueTag, read.Parameters.Instigator.Guid, Assert.Single(read.Parameters.AffectedPartIds)));
            Assert.Equal((hex, bits), Hex(read.ToPayload()));
        }
    }

    [Fact]
    public void Health_attribute_and_shield_health_deltas_code_as_official_sends_them()
    {
        PropertyCodec codec = new(new ValueCodec(GameReplication.Catalog, []));

        ActorContentBlock health = codec.Encode(new PropertyLayout(GameReplication.Catalog, ClassPaths.PioneerCharacterAttributeSet), new Dictionary<string, object?>
        {
            [$"{PropertyNames.Health}.{PropertyNames.BaseValue}"] = 98.5f,
            [$"{PropertyNames.Health}.{PropertyNames.CurrentValue}"] = 98.5f,
        });
        ActorContentBlock shield = codec.Encode(new PropertyLayout(GameReplication.Catalog, ClassPaths.HealthComponent), new Dictionary<string, object?>
        {
            [$"{PropertyNames.Armor}.{PropertyNames.Health}"] = 37.5,
        });

        Assert.Equal(("0400008a850800008a850000", 89L), Hex(health));
        Assert.Equal(("0c00000000008085800000", 81L), Hex(shield));
    }

    [Fact]
    public void The_breaking_hit_sends_the_armor_break_after_the_shield_health()
    {
        PropertyCodec codec = new(new ValueCodec(GameReplication.Catalog, []));
        ActorContentBlock shield = codec.Encode(new PropertyLayout(GameReplication.Catalog, ClassPaths.HealthComponent), new Dictionary<string, object?>
        {
            [$"{PropertyNames.Armor}.{PropertyNames.Health}"] = 0.0,
        });
        ArmorBreakCall armorBreak = new(new NetObjectReference(Wasp));
        ActorContentBlock calls = HealthComponentCalls.Block([armorBreak.ToPayload()]);

        BitWriter writer = new();
        writer.WriteBits(shield.Payload, shield.PayloadBits);
        writer.WriteBits(calls.Payload, calls.PayloadBits);

        Assert.Equal(("ab7501", 17L), Hex(armorBreak.ToPayload()));
        Assert.Equal(("0c0000000000000000005264b52e", 110L), (Convert.ToHexStringLower(writer.ToArray()), writer.Length));
        Assert.Equal(armorBreak, ArmorBreakCall.Read(Assert.Single(HealthComponentCalls.ReadBlock(calls))));
    }

    [Theory]
    [InlineData(0.8124999880790711, 37.5, "30343333f3ffffd37f3400000000008085800000")]
    [InlineData(0.6249999880790718, 0.0, "30403333f3ffffc77f3400000000000000000000")]
    public void Shield_item_updates_code_as_official_sends_them(double durability, double armor, string hex)
    {
        ArmorItemProperties properties = new(durability, armor);

        ActorContentBlock block = properties.ToBlock();

        Assert.Equal((hex, 153L), Hex(block));
        Assert.Equal(properties, ArmorItemProperties.Read(block));
    }

    [Fact]
    public void Every_expensive_hit_effect_round_trips_bit_for_bit()
    {
        int field = s_bulletProxy.Field(BulletExpensiveHitEffect.Function).Index;
        foreach ((string hex, long earlierBits) in PlayerDamageVectors.ExpensiveHitEffects)
        {
            // The vectors are from a build without the last flag, which is clear in the spare bits of their last byte.
            long bits = earlierBits + 1;
            BulletExpensiveHitEffect effect = BulletExpensiveHitEffect.Read(Payload(field, hex, bits));
            Assert.True(effect.Hit.BlockingHit);

            // The sender compares the unrounded points: an impact point that rounds to the location is still sent.
            HitResult hit = effect.Hit with { ImpactPoint = effect.Hit.ImpactPoint with { X = effect.Hit.ImpactPoint.X + 0.25 } };
            BitWriter writer = new();
            (effect with { Hit = hit }).WriteParameters(writer);
            Assert.Equal((hex, bits), (Convert.ToHexStringLower(writer.ToArray()), writer.Length));
        }
    }

    [Fact]
    public void Malformed_calls_are_refused()
    {
        DamageTakenCall damage = DamageTakenCall.Read(Payload(HealthComponentCalls.TakeDamageField, PlayerDamageVectors.DamageTaken[0].Hex, PlayerDamageVectors.DamageTaken[0].Bits));
        Assert.Throws<InvalidPacketException>(() => (damage with { UnknownFlags = 4 }).ToPayload());
        Assert.Throws<InvalidPacketException>(() => (damage with { CurrentHealth = float.NaN }).ToPayload());
        Assert.Throws<InvalidPacketException>(() => HitReactCall.Read(damage.ToPayload(), TagBits));
        Assert.Throws<InvalidPacketException>(() => new GameplayCueParameters(0, 0, default, default, NetObjectReference.None, new short[64]).Write(new BitWriter()));
        Assert.Throws<InvalidPacketException>(() => new ArmorItemProperties(double.PositiveInfinity, 0).ToBlock());
    }

    private static double Normal(int quantized) => (quantized - 32768) / 32767.0;

    private static ActorFieldPayload Payload(int field, string hex, long bits) => new(field, Convert.FromHexString(hex), bits);

    private static (string Hex, long Bits) Hex(ActorFieldPayload payload) => (Convert.ToHexStringLower(payload.Payload), payload.PayloadBits);

    private static (string Hex, long Bits) Hex(ActorContentBlock block) => (Convert.ToHexStringLower(block.Payload), block.PayloadBits);
}
