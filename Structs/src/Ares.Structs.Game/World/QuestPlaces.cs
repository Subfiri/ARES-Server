using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Ares.Structs.Core.Geometry;

namespace Ares.Structs.Game.World;

/// <summary>What a quest's goal can name by asset id (the classes derived from <c>UQuestDataAssetBase</c>).</summary>
public enum QuestTargetKind
{
    /// <summary>What the use of an object counts as (<c>UInteractQuestDataAsset</c>, see <see cref="QuestInteraction.Quests"/>).</summary>
    Interaction,

    /// <summary>An area of a map (<c>UWorldQuestDataAsset</c>, see <see cref="QuestArea"/>).</summary>
    Area,

    /// <summary>What a photo has to show (<c>UPhotoQuestDataAsset</c>, see <see cref="QuestPhotoTarget"/>).</summary>
    Photo,
}

/// <summary>An asset a quest's goal can name: goals hold its id, the objects and areas of the maps refer to the asset.</summary>
/// <param name="AssetId">Its asset id, as a goal's parameter holds it.</param>
/// <param name="Name">Its asset name, as the map tables hold it.</param>
/// <param name="Kind">What it is about.</param>
public sealed record QuestTarget(long AssetId, string Name, QuestTargetKind Kind);

/// <summary>An area of a map that quests refer to: a volume with a <see cref="QuestPlaceMembers.AreaClassPath"/> component.</summary>
/// <param name="Cell">Package of the level the volume is in.</param>
/// <param name="Actor">Name of the volume's actor.</param>
/// <param name="Quests">Asset names of what the area counts as. Several volumes of a map may be the same area.</param>
/// <param name="Hulls">
/// The volume's convex parts in world space; a point inside any part is inside the area. Null for a named area of the map: the
/// parts are then those of the <see cref="PointOfInterest"/> with the same actor name, and walking into it is a visit.
/// </param>
public sealed record QuestArea(
    string Cell,
    string Actor,
    ImmutableArray<string> Quests,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<LootVolumeHull>? Hulls = null);

/// <summary>What a photo for a quest has to show (<c>AQuestPhotoObjectiveActor</c>): an unseen box around the subject.</summary>
/// <param name="Cell">Package of the level it is in.</param>
/// <param name="Actor">Name of its actor.</param>
/// <param name="Quests">Asset names of what a photo of it counts as.</param>
/// <param name="Location">World location of the actor, in centimetres.</param>
/// <param name="Center">World location of the box's centre.</param>
/// <param name="HalfExtent">Half the box's size along the world's axes.</param>
public sealed record QuestPhotoTarget(string Cell, string Actor, ImmutableArray<string> Quests, Vector3D Location, Vector3D Center, Vector3D HalfExtent);

/// <summary>Script paths and members of the places and targets quests refer to.</summary>
public static class QuestPlaceMembers
{
    /// <summary>Class of the component that makes a volume an area of quests (<c>UWorldQuestComponent</c>); its assets are <see cref="InteractQuestMembers.Quests"/>.</summary>
    public const string AreaClassPath = "/Script/Angelscript.WorldQuestComponent";

    /// <summary>Class of what photos have to show (<c>AQuestPhotoObjectiveActor</c>); its assets are <see cref="InteractQuestMembers.Quests"/>.</summary>
    public const string PhotoClassPath = "/Script/Angelscript.QuestPhotoObjectiveActor";

    /// <summary>The name and member of the mesh component whose bounds are the subject's box.</summary>
    public const string PhotoMesh = "StaticMeshComponent";

    /// <summary>Class of the volumes that are named areas of the map (<see cref="PointOfInterest"/>), the only ones that send visits.</summary>
    public const string PointOfInterestClassPath = "/Script/Angelscript.PioneerPointOfInterestVolume";

    /// <summary>Registry class of the assets of <see cref="QuestTargetKind.Interaction"/>.</summary>
    public const string InteractionTargetClassPath = "/Script/Angelscript.InteractQuestDataAsset";

    /// <summary>Registry class of the assets of <see cref="QuestTargetKind.Area"/>.</summary>
    public const string AreaTargetClassPath = "/Script/Angelscript.WorldQuestDataAsset";

    /// <summary>Registry class of the assets of <see cref="QuestTargetKind.Photo"/>.</summary>
    public const string PhotoTargetClassPath = "/Script/Angelscript.PhotoQuestDataAsset";
}
