using Ares.Structs.Core.Assets;

namespace Ares.Structs.Game.World;

/// <summary>The sky a lighting brings (<c>Pioneer_Sky</c>) and its clouds, by member name.</summary>
public static class SkyMembers
{
    /// <summary>Package of the Blueprint of the sky.</summary>
    public const string Package = "/Game/Pioneer/Lighting/VolumeClouds/Blueprints/Pioneer_Sky";

    /// <summary>Class path of the sky.</summary>
    public const string Class = Package + ".Pioneer_Sky_C";

    /// <summary>Name of the sky's component with its clouds. Another one of the same class is its aurora.</summary>
    public const string Clouds = "VolumetricCloud";

    /// <summary>Class path of that component.</summary>
    public const string CloudsClass = "/Script/Engine.VolumetricCloudComponent";

    /// <summary><c>UVolumetricCloudComponent.LayerBottomAltitude</c>: how high the underside of the clouds is, in kilometres.</summary>
    public const string CloudBottom = "LayerBottomAltitude";

    /// <summary>World units in a kilometre.</summary>
    public const double UnitsPerKilometre = 100000;

    /// <summary>The component with the clouds, up to its first member.</summary>
    public static StructSchema CloudsSchema { get; } = new("VolumetricCloudComponent", [new PropertyField(CloudBottom, PropertyType.Float)]);
}
