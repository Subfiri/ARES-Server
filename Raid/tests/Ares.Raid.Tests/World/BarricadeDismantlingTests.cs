using Ares.Common.Game.Players;
using Ares.Common.Testing;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>How raiders dismantle the barricade of the game data: who may, what ends it before its time, and what every client is shown of it.</summary>
public sealed class BarricadeDismantlingTests
{
    private const long Self = 42;
    private const long Other = 43;

    [RealDataTheory]
    [InlineData(Self)]
    [InlineData(Other)]
    public void Whoever_put_it_up_a_raider_dismantles_it_and_its_kit_lies_there(long owner)
    {
        ScriptedRaiders raid = Pair(out ScriptedPlayer foe);
        ScriptedPlayer player = raid.First;
        RaidBarricade placed = Place(raid, owner);
        BarricadeFold fold = placed.Barricade.Fold!;
        BarricadeBunches bunches = player.Raid.BarricadeBunches;

        // Damage takes nothing away from the kit.
        Assert.True(player.Raid.Barricades.Hurt(placed.Index, 300, null, raid.World));
        raid.Press(player, BarricadeBunches.FoldInteraction(placed.Index));
        raid.Run(fold.Interaction.EndsAt(0) - 0.3);
        RaidBarricade held = Now(raid, placed);
        Assert.Equal((CurrentInteractionState.Ongoing, Self), (held.Interaction, held.Hold?.Player));
        Assert.Equal(LastInteractionEvent.Started, player.Member.Motion!.Interaction?.Event);
        Assert.Equal(1, Count(foe, bunches.InteractionBunch(held, 0)));

        raid.Run(0.6);
        RaidBarricade folding = Now(raid, placed);
        Assert.Equal((BarricadePhase.Standing, CurrentInteractionState.SuccessDisabled), (folding.Phase, folding.Interaction));
        Assert.Equal(LastInteractionEvent.Succeeded, player.Member.Motion!.Interaction?.Event);
        Assert.Empty(Left(player));

        raid.Run(fold.Duration + 0.2);
        RaidBarricade gone = Now(raid, placed);
        Assert.Equal(BarricadePhase.Dismantled, gone.Phase);
        WorldPickup left = Assert.Single(Left(player));
        Assert.Equal((TestGameData.Data.Items.ByTechnicalName[fold.Item].UsableIndex, fold.Amount, 1.0), (left.Item.AssetIndex, left.Item.Amount, left.Item.Durability));
        Assert.InRange(ArcRoutes.Distance(left.Location, placed.Location), 0, 5);

        // Both see it go without falling apart, and the kit in its place.
        Assert.All((ScriptedPlayer[])[player, foe], client =>
        {
            Assert.Equal((1, 1), (Count(client, bunches.InteractionBunch(folding, 0)), Count(client, bunches.EndBunch(gone, 0))));
            Assert.True(client.Channels.HasPickup(left.Index));
        });
    }

    [RealDataFact]
    public void It_can_be_dismantled_once_it_has_unfolded()
    {
        ScriptedRaiders raid = Pair(out _);
        ScriptedPlayer player = raid.First;
        RaidBarricade placed = Place(raid, Self, settle: false);
        raid.Run(placed.Barricade.Fold!.UsableAfter - 0.4);
        raid.Press(player, BarricadeBunches.FoldInteraction(placed.Index));
        raid.Run(0.2);
        Assert.Equal(CurrentInteractionState.Disabled, Now(raid, placed).Interaction);

        raid.Run(0.5);
        RaidBarricade usable = Now(raid, placed);
        Assert.Equal(CurrentInteractionState.Idle, usable.Interaction);
        Assert.Equal(1, Count(player, player.Raid.BarricadeBunches.InteractionBunch(usable, 0)));
    }

    [RealDataTheory]
    [InlineData("moves")]
    [InlineData("downed")]
    [InlineData("stunned")]
    [InlineData("pushed")]
    [InlineData("disconnects")]
    public void Who_stops_leaves_it_to_the_others(string what)
    {
        ScriptedRaiders raid = Pair(out ScriptedPlayer foe);
        ScriptedPlayer player = raid.First;
        RaidBarricade placed = Place(raid, Self);
        ulong interaction = BarricadeBunches.FoldInteraction(placed.Index);
        raid.Press(player, interaction);
        raid.Run(2);

        // Only one raider can be at it.
        raid.Press(foe, interaction);
        raid.Run(0.5);
        Assert.Equal(Self, Now(raid, placed).Hold?.Player);
        switch (what)
        {
            case "moves":
                raid.Move(player);
                break;
            case "disconnects":
                raid.Disconnect(player);
                break;
            default:
                player.Suffer(what);
                break;
        }

        raid.Run(0.3);
        Assert.Equal(CurrentInteractionState.Idle, Now(raid, placed).Interaction);
        raid.Run(placed.Barricade.Fold!.Interaction.EndsAt(0));
        Assert.Equal(CurrentInteractionState.Idle, Now(raid, placed).Interaction);
        Assert.Empty(Left(foe));

        raid.Press(foe, interaction);
        raid.Run(placed.Barricade.Fold.Interaction.EndsAt(0) + placed.Barricade.Fold.Duration + 0.4);
        Assert.Equal((BarricadePhase.Dismantled, Other), (Now(raid, placed).Phase, Now(raid, placed).Folding?.By));
        Assert.Single(Left(foe));
    }

    [RealDataFact]
    public void Being_shot_does_not_stop_it_but_breaking_the_barricade_does()
    {
        ScriptedRaiders raid = Pair(out _);
        ScriptedPlayer player = raid.First;
        RaidBarricade placed = Place(raid, Self);
        raid.Press(player, BarricadeBunches.FoldInteraction(placed.Index));
        raid.Run(2);
        player.Member.Vitals.ApplyDamage(new PlayerHit(ArcDamageType.ArmorBypass, 5, ArmorZone.Body));
        Assert.True(player.Raid.Barricades.Hurt(placed.Index, placed.Health - 1, null, raid.World));
        raid.Run(0.5);
        Assert.Equal(Self, Now(raid, placed).Hold?.Player);

        Assert.True(player.Raid.Barricades.Hurt(placed.Index, 1, null, raid.World));
        raid.Run(0.5);
        Assert.Equal(BarricadePhase.Broken, Now(raid, placed).Phase);
        Assert.Equal(LastInteractionEvent.Failed, player.Member.Motion!.Interaction?.Event);
        raid.Run(placed.Barricade.Fold!.Interaction.EndsAt(0));
        Assert.Empty(Left(player));
    }

    [RealDataFact]
    public void Clients_see_since_when_the_next_one_is_at_it_even_when_nobody_was_for_no_time()
    {
        ScriptedRaiders raid = Pair(out ScriptedPlayer foe);
        RaidBarricade placed = Place(raid, Self);
        WorldBarricades barricades = foe.Raid.Barricades;
        Assert.True(barricades.Hold(placed.Index, Self, raid.World));
        raid.Run(1);
        barricades.Release(Self);
        Assert.True(barricades.Hold(placed.Index, Other, raid.World));
        raid.Run(0.3);
        Assert.Equal(1, Count(foe, foe.Raid.BarricadeBunches.InteractionBunch(Now(raid, placed), 0)));
    }

    [RealDataFact]
    public void A_press_out_of_reach_does_nothing()
    {
        ScriptedRaiders raid = Pair(out _);
        ScriptedPlayer player = raid.First;
        RaidBarricade placed = Place(raid, Self, ahead: 500);
        raid.Press(player, BarricadeBunches.FoldInteraction(placed.Index));
        raid.Run(0.5);
        Assert.StartsWith("OutOfReach", Assert.Single(player.Channels.RefusedInteractionRequests), StringComparison.Ordinal);
        Assert.Equal(CurrentInteractionState.Idle, Now(raid, placed).Interaction);
    }

    [RealDataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Who_comes_later_sees_that_somebody_dismantles_it(bool folding)
    {
        ScriptedRaiders raid = new(new ScriptedPlayer(loadout: InventoryTests.StandardLoadout()));

        // Long enough for another raider to come meanwhile.
        BarricadeDefinition kit = Kit();
        BarricadeFold fold = kit.Fold!;
        RaidBarricade placed = Place(raid, Self, kit: kit with { Fold = folding ? fold with { Duration = 60 } : fold with { Interaction = fold.Interaction with { HoldSeconds = 60 } } });
        raid.Press(raid.First, BarricadeBunches.FoldInteraction(placed.Index));
        raid.Run(fold.Interaction.EndsAt(0) + 0.3);

        ScriptedPlayer late = raid.Join(Other, InventoryTests.StandardLoadout() with { UserId = Other });
        raid.StandAt(late, raid.First.Member.Spawn.Location);
        RaidBarricade now = Now(raid, placed);
        Assert.Equal(folding ? CurrentInteractionState.SuccessDisabled : CurrentInteractionState.Ongoing, now.Interaction);
        BarricadeBunches bunches = late.Raid.BarricadeBunches;
        Assert.Equal((1, 1), (Count(late, BarricadeBunches.ComponentExportBunch(placed.Index)), Count(late, bunches.InteractionBunch(now, 0))));
    }

    [Fact]
    public void Synthetic_barricade_fold_timing_and_interaction_guid_round_trip()
    {
        BarricadeDefinition definition = WorldBarricadesTests.Definition;
        Assert.NotNull(definition.Fold);
        BarricadeFold fold = definition.Fold!;

        Assert.Equal(5.5, fold.Interaction.EndsAt(0), 1e-6);
        Assert.Equal(1, fold.UsableAfter, 1e-6);
        Assert.Equal(1, fold.Duration, 1e-6);
        Assert.Equal(1, fold.Amount);

        ulong foldGuid = BarricadeBunches.FoldInteraction(7);
        Assert.Equal(7, BarricadeBunches.IndexOfInteraction(foldGuid));
        Assert.Null(BarricadeBunches.IndexOf(foldGuid));
    }

    [Fact]
    public void Synthetic_barricade_hold_and_break_lifecycle()
    {
        BarricadeDefinition definition = WorldBarricadesTests.Definition;
        WorldBarricades barricades = new(collision: null, most: 8, friends: (a, b) => a == b);
        RaidBarricade placed = barricades.Place(new RoundShooter(Self, 100, 0, default, false), definition, new DeployPlacement(default, default), world: 10);

        Assert.Equal(BarricadePhase.Standing, placed.Phase);
        barricades.Advance(world: 12);
        Assert.Equal(CurrentInteractionState.Idle, barricades.All[placed.Index].Interaction);
        Assert.True(barricades.Hold(placed.Index, Self, world: 12));
        barricades.Advance(world: 12.2);
        Assert.Equal((CurrentInteractionState.Ongoing, Self), (barricades.All[placed.Index].Interaction, barricades.All[placed.Index].Hold?.Player));
        Assert.False(barricades.Hold(placed.Index, Other, world: 12.5));

        barricades.Release(Self);
        barricades.Advance(world: 12.6);
        Assert.Equal(CurrentInteractionState.Idle, barricades.All[placed.Index].Interaction);
        Assert.Null(barricades.All[placed.Index].Hold);
        Assert.True(barricades.Hold(placed.Index, Other, world: 13));

        Assert.True(barricades.Hurt(placed.Index, definition.Health, null, world: 14));
        barricades.Advance(world: 14 + definition.BreakDelay + 0.1);
        RaidBarricade broken = barricades.All[placed.Index];
        Assert.Equal(BarricadePhase.Broken, broken.Phase);
        Assert.Null(broken.Hold);
        Assert.False(barricades.Hold(placed.Index, Self, world: 15));
    }

    // The kit of the game data. Data extracted before it held how it is dismantled gets made-up values.
    private static BarricadeDefinition Kit()
    {
        Assert.SkipWhen(TestGameData.Data.Items.Barricades.IsEmpty, "The game data was extracted before it held the barricades.");
        BarricadeDefinition kit = TestGameData.Data.Items.Barricades.Single();
        return kit.Fold is null ? kit with { Fold = WorldBarricadesTests.Definition.Fold! with { Item = kit.TechnicalName } } : kit;
    }

    // Two raiders at one place who are in no squad.
    private static ScriptedRaiders Pair(out ScriptedPlayer foe)
    {
        _ = Kit();
        ScriptedRaiders raid = new(new ScriptedPlayer(loadout: InventoryTests.StandardLoadout()));
        foe = raid.Join(Other, InventoryTests.StandardLoadout() with { UserId = Other });
        raid.StandAt(foe, raid.First.Member.Spawn.Location);
        return raid;
    }

    // A barricade where the raiders are, or this far from them, once it has unfolded and they have it.
    private static RaidBarricade Place(ScriptedRaiders raid, long owner, double ahead = 0, bool settle = true, BarricadeDefinition? kit = null)
    {
        ScriptedPlayer player = raid.First;
        Vector3D spawn = player.Member.Spawn.Location;
        Vector3D place = spawn with { X = spawn.X + ahead };
        uint pawn = checked((uint)(player.Raid.State.FindPlayer(owner)?.Pawn ?? 0));
        RaidBarricade placed = player.Raid.Barricades.Place(new RoundShooter(owner, pawn, 0, place, false), kit ?? Kit(), new DeployPlacement(place, default), raid.World);
        if (settle)
        {
            raid.Run(placed.Barricade.Fold!.UsableAfter + 1);
        }

        return placed;
    }

    private static RaidBarricade Now(ScriptedRaiders raid, RaidBarricade placed) => raid.First.Raid.Barricades.All[placed.Index];

    private static List<WorldPickup> Left(ScriptedPlayer session) => [.. session.Raid.Pickups.All.Where(pickup => pickup.Left)];

    // Bunches the client got with this content, on whatever channel.
    private static int Count(ScriptedPlayer session, ChannelBunch expected) => session.Sent.Count(bunch => bunch.PayloadBits == expected.PayloadBits
        && bunch.Payload.AsSpan(0, expected.Payload.Length).SequenceEqual(expected.Payload));
}
