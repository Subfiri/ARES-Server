using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>What has clients show and sound the take-off and the landing of an ARC that walks (<see cref="ArcJumpEffects"/>).</summary>
internal static class ArcJumpCalls
{
    /// <summary>The name of the component the take-off attaches to, inside its ARC.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The export record.</returns>
    public static StableSubobjectExport Export(WorldArc arc) => new(arc.BodyComponent, arc.Guid, ArcJumpEffects.BodyComponentName, ArcJumpEffects.BodyExportChecksum);

    /// <summary>The call on the ARC's ability system that plays one of them.</summary>
    /// <param name="build">What the ARC is built from.</param>
    /// <param name="arc">The ARC.</param>
    /// <param name="message">Which one, and where.</param>
    /// <returns>The component's content.</returns>
    public static StableSubobjectContent Content(ArcBuild build, WorldArc arc, ArcJumpEffectMessage message)
    {
        (NetGameplayTag takeoff, NetGameplayTag impact) = build.JumpCues ?? throw new ArgumentException($"{arc.Class.Name} does not jump", nameof(build));
        GameplayCueExecutedCall cue = message.Lands
            ? ArcJumpEffects.Impact(impact, message.Place, (float)message.Radius)
            : ArcJumpEffects.Takeoff(takeoff, arc.BodyComponent, (float)message.Radius);
        return new StableSubobjectContent(arc.AbilitySystem, cue.ToBlock());
    }
}
