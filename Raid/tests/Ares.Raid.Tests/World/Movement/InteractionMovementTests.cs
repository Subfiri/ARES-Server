using Ares.Common.Game.Loot;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World.Movement;

public sealed class InteractionMovementTests
{
    [Fact]
    public void Containers_and_tags_are_the_decoded_ones()
    {
        Assert.Equal(InteractionAlignment.LookAtAlignment, Container("DA_InteractionAnimation_PryFromAbove").Alignment);
        Assert.Equal(InteractionAlignment.LookAtAlignment, Container("DA_InteractionAnimation_PryFromBelow").Alignment);
        Assert.Equal(InteractionAlignment.LookAtMatrixComponentUp, TestGameData.Data.Names.DoorBreachAnimation.Alignment);
        Assert.Equal(InteractionAlignment.ComponentAlignment, Container("DA_InteractionAnimation_ExtractionElevatorBox").Alignment);
        Assert.Equal(75, Container("DA_InteractionAnimation_ScavengeHold").CrouchHeight);
        // The table may also hold the searches of container classes ARES does not serve; the server plays none.
        InteractionAnimationContainer[] unservedOnly = [.. Searches(false).Except(Searches(true))];
        // Of those it plays, only a kick against a fruit tree, leaving through a raider hatch and the pods of a MultiProbe capsule use the whole body.
        HashSet<InteractionAnimationContainer?> pods = [.. from model in TestGameData.Data.Maps.Select(map => map.MultiProbeModel).OfType<MultiProbeModel>()
                                                           from interaction in (MultiProbeInteraction[])[model.Enter, model.Abort, model.Reenter]
                                                           from path in new[] { interaction.AnimationContainer, interaction.DownedAnimationContainer }.OfType<string>()
                                                           select TestGameData.Data.Movement.FindInteractionAnimation(path)];
        Assert.All(pods, container => Assert.True(container?.FullBody));
        Assert.Equal([Container("DA_InteractionAnimation_ExtractionRaiderHatch"), Container("DA_InteractionAnimation_Kick")],
            TestGameData.Data.Movement.InteractionAnimationContainers.Except(unservedOnly).Where(container => container.FullBody && !pods.Contains(container))
                .OrderBy(container => container.Path, StringComparer.Ordinal));

        Assert.Equal(1UL << 62, TestGameData.Flags.InteractionTags);
        Assert.Equal(0x3fUL, TestGameData.Flags.InteractionUpperTags);
        Assert.Equal((1UL << 0) | (1UL << 1) | (1UL << 2) | (1UL << 4) | (1UL << 63), TestGameData.Flags.InteractionRootMotionNodeTags);

        return;

        IEnumerable<InteractionAnimationContainer> Searches(bool served) => TestGameData.Loot.ContainerClasses
            .Where(type => LootContainerSupport.IsSupported(type.Container.Class) == served).Select(type => type.SearchAnimation).OfType<string>()
            .Select(path => TestGameData.Data.Movement.FindInteractionAnimation(path)).OfType<InteractionAnimationContainer>();
    }

    // A container of the loaded table, by its data asset's name.
    private static InteractionAnimationContainer Container(string asset) =>
        Assert.Single(TestGameData.Data.Movement.InteractionAnimationContainers, container => container.Path.EndsWith("." + asset, StringComparison.Ordinal));
}
