using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Inventory;

/// <summary>A barricade raiders put up, as its item, its placement strategy and what then stands there say.</summary>
/// <param name="TechnicalName">Asset name of its item (<see cref="ItemDefinition.TechnicalName"/>).</param>
/// <param name="ItemClass">Class path of the item in a raider's hands.</param>
/// <param name="ActorClass">Class path of the barricade (<c>DeployableActorClass</c>).</param>
/// <param name="HoldDuration">Seconds the use button is held (<c>DeploymentTime</c>).</param>
/// <param name="Cooldown">Seconds between two (<c>CooldownAfterDeploy</c>).</param>
/// <param name="ConsumedOnUse">Whether one put up is taken from the stack (<c>bConsumedOnUse</c>).</param>
/// <param name="WalkOnPrimaryUse">Whether the raider can only walk during the hold (<c>bWalkOnPrimaryUse</c>).</param>
/// <param name="BlockSprintDuringPrimaryUse">Whether the raider cannot sprint during the hold (<c>bBlockSprintDuringPrimaryUse</c>).</param>
/// <param name="Placement">Where it can be put up.</param>
/// <param name="Fit">The room it needs, and how it lines up with others.</param>
/// <param name="Health">Damage that breaks it (<c>MaxHealth</c>).</param>
/// <param name="FriendlyFire">Whether its owner and their squad can break it (<c>bFriendlyFire</c>).</param>
/// <param name="BreakDelay">Seconds it still stands once it has no health left.</param>
public sealed record BarricadeDefinition(
    string TechnicalName,
    string ItemClass,
    string ActorClass,
    double HoldDuration,
    double Cooldown,
    bool ConsumedOnUse,
    bool WalkOnPrimaryUse,
    bool BlockSprintDuringPrimaryUse,
    DeployPlacementRules Placement,
    BarricadeFit Fit,
    double Health,
    bool FriendlyFire,
    double BreakDelay)
{
    /// <summary>How raiders dismantle it; null when they can't, or for data extracted before this was read.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BarricadeFold? Fold { get; init; }

    /// <summary>Package of the barricade, which its shapes go by.</summary>
    [JsonIgnore]
    public string ActorPackage => ActorClass[..ActorClass.LastIndexOf('.')];
}

/// <summary>How raiders dismantle a barricade: it folds up and leaves an item where it stood.</summary>
/// <param name="Interaction">What a raider does for it.</param>
/// <param name="Prompt">Where the prompt is, relative to where the barricade stands and faces, in centimetres.</param>
/// <param name="UsableAfter">Seconds a barricade takes to unfold once it is put up. It can be dismantled after that.</param>
/// <param name="Duration">Seconds it takes to fold up after the interaction, until the item lies there in its place.</param>
/// <param name="Item">Asset name of the item (<see cref="ItemDefinition.TechnicalName"/>).</param>
/// <param name="Amount">How many of it.</param>
public sealed record BarricadeFold(BunkerInteraction Interaction, Vector3D Prompt, double UsableAfter, double Duration, string Item, int Amount);

/// <summary>The room a barricade needs, and how it lines up with others. All of it is relative to where it stands and faces.</summary>
/// <param name="Height">How high it is, in centimetres: it needs that much room above its place.</param>
/// <param name="LedgeDistance">How far in front of and behind its middle there has to be ground, in centimetres (<c>MinimumAllowedDistanceFromLedge</c>).</param>
/// <param name="Room">The box that has to be free of ARCs.</param>
/// <param name="Reach">The box the room of another barricade has to touch to line up with this one.</param>
/// <param name="Sockets">Where another barricade lines up with it: the sockets of its mesh.</param>
public sealed record BarricadeFit(double Height, double LedgeDistance, LocalBox Room, LocalBox Reach, ImmutableArray<Vector3D> Sockets);

/// <summary>A box that turns with what it is on.</summary>
/// <param name="Middle">Its middle, relative to what it is on, in centimetres.</param>
/// <param name="HalfSize">Half its size, in centimetres.</param>
public readonly record struct LocalBox(Vector3D Middle, Vector3D HalfSize);

/// <summary>How the game replicates the barricades raiders put up, and what their placement script sets itself.</summary>
public static class Barricades
{
    /// <summary>Class whose replication layout a barricade uses.</summary>
    public const string ActorClass = ClassPaths.BpWItemDeployableBarricadeC;

    /// <summary>Class of the component that holds a barricade's attribute set.</summary>
    public const string AbilitySystemClass = ClassPaths.EmbarkAbilitySystemComponent;

    /// <summary>Class of the attribute set that holds a barricade's health.</summary>
    public const string AttributeSetClass = ClassPaths.PioneerDamageModelAttributeSet;

    /// <summary>Class of the interaction that dismantles a barricade.</summary>
    public const string InteractionClass = ClassPaths.StandardInteractionComponent;

    /// <summary>Name of that interaction among the barricade's components.</summary>
    public const string FoldInteraction = "FoldInteraction";

    /// <summary>Package of its Blueprint.</summary>
    public const string ActorPackage = "/Game/Pioneer/Items/Deployables/DeployableBarricade/BP_WItem_DeployableBarricade";

    /// <summary>Package of its skeletal mesh as long as it is not damaged. Its Blueprint names the damaged one as well, which has the same bodies.</summary>
    public const string MeshPackage = "/Game/Pioneer/Items/Deployables/DeployableBarricade/SK_Barricade_01_A";

    /// <summary>Collision profile of its mesh.</summary>
    public const string MeshProfile = "BlockAllDynamic";

    /// <summary>Steepest surface a barricade stands on, in degrees: the part of the surface's normal that points up is at least 0.7.</summary>
    public static double MostSlope { get; } = Math.Acos(0.7) * 180 / Math.PI;

    /// <summary>How far above a place found by lining up the floor is looked for, in centimetres.</summary>
    public const double FloorAbove = 400;

    /// <summary>How far below a place found by lining up the floor is looked for, in centimetres.</summary>
    public const double FloorBelow = 100;

    /// <summary>How far below its foot there has to be ground in front of and behind a barricade, in centimetres.</summary>
    public const double LedgeDepth = 6500;
}
