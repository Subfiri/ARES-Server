using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// What clients show and sound of the jump of an ARC that walks (<see cref="ArcClass.Jumps"/>): two gameplay cues on its
/// ability system, one as it takes off and one where it lands. They know of neither by themselves.
/// </summary>
public static class ArcJumpEffects
{
    /// <summary>Name of the component of the ARC's body, which the take-off attaches to.</summary>
    public const string BodyComponentName = "SkeletalMeshStyleComponent_GEN_VARIABLE";

    /// <summary>Export checksum of that component. Its own is not known for this build; 0 makes the client skip the check.</summary>
    public const uint BodyExportChecksum = 0;

    /// <summary>The ARC takes off.</summary>
    /// <param name="cue">The cue's tag (<see cref="GameNames.ArcJumpCues.Takeoff"/>).</param>
    /// <param name="body">Network id of the component of its body.</param>
    /// <param name="radius">How far around it the jump reaches where it lands, in centimetres.</param>
    /// <returns>The call.</returns>
    public static GameplayCueExecutedCall Takeoff(NetGameplayTag cue, ulong body, float radius) =>
        new(cue, GameplayCueParameters.None with { RawMagnitude = radius, AttachedTo = new NetObjectReference(body) });

    /// <summary>The ARC lands.</summary>
    /// <param name="cue">The cue's tag (<see cref="GameNames.ArcJumpCues.Impact"/>).</param>
    /// <param name="place">Where its body is, in world centimetres.</param>
    /// <param name="radius">How far around it the jump reaches, in centimetres.</param>
    /// <returns>The call.</returns>
    public static GameplayCueExecutedCall Impact(NetGameplayTag cue, Vector3D place, float radius) =>
        new(cue, GameplayCueParameters.None with { RawMagnitude = radius, Location = place });
}
