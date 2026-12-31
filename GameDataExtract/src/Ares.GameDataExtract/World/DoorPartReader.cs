using Ares.Common.Maps;
using Ares.GameDataExtract.Animations;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;
using M = Ares.Structs.Game.World.DoorAnimationMembers;

namespace Ares.GameDataExtract.World;

/// <summary>A placed component that comes, goes or moves with the state of a door, of a bridge, of a lift or of an ice wall.</summary>
/// <param name="Door">Name of the actor of the door, bridge, lift or wall.</param>
/// <param name="Kind">What it is of the door, bridge, lift or wall at its first place.</param>
/// <param name="Placed">Its first place in the world: where the level has a part of a door, a bridge flat, and a lift down.</param>
/// <param name="Moved">Where it is in the world once the door, bridge or lift has moved: a leaf open, or shut for one placed open, a bridge upright, and a lift up.</param>
internal readonly record struct PlacedDoorPart(string Door, DoorPartKind Kind, Transform Placed, Transform Moved)
{
    /// <summary>What it goes by once it has moved, and what it is then; null for what keeps its name and is the opposite there.</summary>
    public (string Door, DoorPartKind Kind)? MovedAs { get; init; }
}

/// <summary>
/// Tells the barricades (<see cref="DoorClasses.BarricadeTag"/>) and the leaves of doors from their fixed parts. A leaf is
/// what the door's opening animation (<see cref="M"/>) moves, with everything attached to it; an open door has it at the end
/// of the animation's curves. A door that can swing both ways is read the way it swings for
/// <see cref="DoorSwingDirection.Forward"/>. The barrier of a metro station is placed open instead, and its own animation
/// shuts it. A bridge that moves (<see cref="MovableBridgeClasses.Bridges"/>) lies flat where its animation starts and stands
/// upright where that ends; levels place bridges either way. A lift (<see cref="MovableLiftClasses.Lifts"/>) is down and up
/// there in the same way. Of an ice wall (<see cref="IceBlockerClasses.Blueprints"/>) other
/// boxes are in the way while it is whole than once it is damaged. Aboard the Frigate the lids of its hatches and the shells
/// of its shields are leaves, each pair of lids of its relay with a name of its own (<see cref="FrigateDeviceMembers.RelayPart"/>).
/// So are its panels, which start where their animation does. Its weak points can be destroyed; those a map places have no
/// known use and stay.
/// The core that raiders raise is a lift. The shields on it go up with it, and have a name of their own there
/// (<see cref="FrigateDeviceMembers.RaisedShield"/>).
/// The door new players are robbed at goes as a whole, and so does what blocks the way behind it
/// (<see cref="OnboardingClasses.BlockerBlueprint"/>).
/// </summary>
internal sealed class DoorPartReader
{
    private const int LocationDigits = 4;

    private static readonly PropertyBag s_noPicker = new(LootContainerBlueprintMembers.ComponentSelection, []);

    private readonly MapRuleSources _sources;
    private readonly SceneResolver _scenes;
    private readonly bool _aboard;
    private readonly Dictionary<(CookedPackage Package, int Actor, string Animation, bool AtEnd), IReadOnlyDictionary<int, RelativePlace>> _movedPlaces = [];
    private readonly Dictionary<CookedPackage, Dictionary<string, Vector3D>> _rises = [];

    /// <summary>
    /// A reader over <paramref name="sources"/> that finds places in the world with <paramref name="scenes"/>, and
    /// <paramref name="aboard"/> the Frigate the weak points too.
    /// </summary>
    public DoorPartReader(MapRuleSources sources, SceneResolver scenes, bool aboard = false)
    {
        _sources = sources;
        _scenes = scenes;
        _aboard = aboard;
    }

    /// <summary>
    /// What the component <paramref name="export"/>, placed at <paramref name="world"/>, is of a door, a bridge, a lift or an ice wall,
    /// or <see langword="null"/> when it is of none or a part that never moves.
    /// </summary>
    /// <exception cref="InvalidDataException">The component's tags or the door's animation do not decode, or a track works in a way no known door uses.</exception>
    public PlacedDoorPart? Read(CookedPackage package, ZenExport export, Transform world)
    {
        if (export.Outer.Kind != PackageObjectKind.Export)
        {
            return null;
        }

        ZenExport actor = package.Exports[export.Outer.ExportIndex];
        if (PoweredActors.Is(package, actor.Class, MovableBridgeClasses.Bridges))
        {
            return Moving(MovableBridgeClasses.Animation, DoorPartKind.FlatBridge, Animated(package, actor, export, MovableBridgeClasses.Animation, atEnd: false) ?? world);
        }

        if (PoweredActors.Is(package, actor.Class, MovableLiftClasses.Lifts))
        {
            return Moving(MovableLiftClasses.Animation, DoorPartKind.LoweredLift, Animated(package, actor, export, MovableLiftClasses.Animation, atEnd: false) ?? world);
        }

        if (PoweredActors.Is(package, actor.Class, IceBlockerClasses.Blueprints))
        {
            return export.Name switch
            {
                IceBlockerClasses.WholeBox or IceBlockerClasses.PanelBox => new PlacedDoorPart(actor.Name, DoorPartKind.WholeIceWall, world, world),
                IceBlockerClasses.HalfBox => new PlacedDoorPart(actor.Name, DoorPartKind.HalfIceWall, world, world),
                _ => null,
            };
        }

        if (PoweredActors.Is(package, actor.Class, FrigateDeviceMembers.ShieldBlueprints))
        {
            return export.Name switch
            {
                FrigateDeviceMembers.Cylinder => Raised(new PlacedDoorPart(actor.Name, DoorPartKind.Breakable, world, world)),
                FrigateDeviceMembers.Shell => Breachable(new ExportRef(package, actor)) && Moving(FrigateDeviceMembers.ShellAnimation, DoorPartKind.ClosedLeaf, world) is { } shell
                    ? shell
                    : Raised(new PlacedDoorPart(actor.Name, DoorPartKind.ClosedLeaf, world, world)),
                _ => null,
            };
        }

        if (PoweredActors.Is(package, actor.Class, FrigateDeviceMembers.RisingCoreBlueprints))
        {
            return Moving(FrigateDeviceMembers.RisingAnimation, DoorPartKind.LoweredLift, world);
        }

        if (PoweredActors.Is(package, actor.Class, FrigateDeviceMembers.WeakPointBlueprints))
        {
            return _aboard && export.Name == FrigateDeviceMembers.WeakPointMesh ? new PlacedDoorPart(actor.Name, DoorPartKind.Breakable, world, world) : null;
        }

        if (PoweredActors.Is(package, actor.Class, FrigateDeviceMembers.PanelBlueprints))
        {
            return Moving(FrigateDeviceMembers.PanelAnimation, DoorPartKind.ClosedLeaf, Animated(package, actor, export, FrigateDeviceMembers.PanelAnimation, atEnd: false) ?? world);
        }

        if (PoweredActors.Is(package, actor.Class, FrigateDeviceMembers.HatchBlueprints))
        {
            return Moving(FrigateDeviceMembers.HatchAnimation, DoorPartKind.ClosedLeaf, world);
        }

        if (PoweredActors.Is(package, actor.Class, FrigateDeviceMembers.RelayBlueprints))
        {
            return Enumerable.Range(0, FrigateDeviceMembers.RelayPairs)
                .Select(pair => Moving(FrigateDeviceMembers.RelayPairAnimation(pair), DoorPartKind.ClosedLeaf, world) is { } lid
                    ? lid with { Door = FrigateDeviceMembers.RelayPart(actor.Name, pair) }
                    : (PlacedDoorPart?)null)
                .FirstOrDefault(lid => lid is not null);
        }

        if (PoweredActors.Is(package, actor.Class, [OnboardingClasses.BlockerBlueprint]))
        {
            return Whole();
        }

        if (DoorClasses.InteractionComponents.Any(button => package.Child(actor.Index, button) is null))
        {
            return null;
        }

        if (_scenes.Tags(package, export).Contains(DoorClasses.BarricadeTag))
        {
            return new PlacedDoorPart(actor.Name, DoorPartKind.Barricade, world, world);
        }

        if (PoweredActors.Is(package, actor.Class, [OnboardingClasses.AmbushDoor]))
        {
            return Moving(M.Component, DoorPartKind.ClosedLeaf, world) ?? Whole();
        }

        return package.Child(actor.Index, M.BarrierComponent) is null ? Moving(M.Component, DoorPartKind.ClosedLeaf, world) : Moving(M.BarrierComponent, DoorPartKind.OpenLeaf, world);

        // A part that stays where it is until the whole actor goes.
        PlacedDoorPart Whole() => new(actor.Name, DoorPartKind.Breakable, world, world);

        // The part at its first place, with where an animation of its actor moves it to; null when it stays.
        PlacedDoorPart? Moving(string animation, DoorPartKind kind, Transform placed)
        {
            Transform moved = Animated(package, actor, export, animation, atEnd: true) ?? world;
            return moved == placed ? null : new PlacedDoorPart(actor.Name, kind, placed, moved);
        }

        // A part of a shield, with where the core it is on raises it to.
        PlacedDoorPart Raised(PlacedDoorPart part) => Rises(package).TryGetValue(actor.Name, out Vector3D rise)
            ? part with { Moved = world with { Translation = Sum(world.Translation, rise) }, MovedAs = (FrigateDeviceMembers.RaisedShield(actor.Name), part.Kind) }
            : part;
    }

    /// <summary>How far the shields of a level that are on a core go up with it, by the names of their actors.</summary>
    /// <param name="package">The level.</param>
    /// <exception cref="InvalidDataException">A core does not decode, or its animation works in a way no known door uses.</exception>
    public IReadOnlyDictionary<string, Vector3D> Rises(CookedPackage package)
    {
        if (_rises.TryGetValue(package, out Dictionary<string, Vector3D>? known))
        {
            return known;
        }

        Dictionary<string, Vector3D> rises = new(StringComparer.Ordinal);
        PoweredActors placed = new(_sources);
        foreach (ZenExport actor in PlacedActors.Actors(package).Where(actor => PoweredActors.Is(package, actor.Class, FrigateDeviceMembers.RisingCoreBlueprints)))
        {
            ExportRef core = new(package, actor);
            (Vector3D start, Vector3D end) = Places(PoweredActors.Component(package, actor, FrigateDeviceMembers.RisingPart), FrigateDeviceMembers.RisingAnimation);
            Vector3D rise = DecimalRounding.Round(new Vector3D(end.X - start.X, end.Y - start.Y, end.Z - start.Z), LocationDigits);
            foreach (SoftObjectPath shield in _sources.Members(core, FrigateDeviceMembers.ShieldsOnRisingCore).Get<object[]>(FrigateDeviceMembers.ShieldsOnRisingCore, []).Cast<SoftObjectPath>())
            {
                rises.Add(placed.Placed(shield).Export.Name, rise);
            }
        }

        _rises.Add(package, rises);
        return rises;
    }

    private static Vector3D Sum(Vector3D one, Vector3D other) => new(one.X + other.X, one.Y + other.Y, one.Z + other.Z);

    private bool Breachable(ExportRef shield) =>
        _sources.Flags(shield, [FrigateDeviceMembers.Breachable]).GetValueOrDefault(FrigateDeviceMembers.Breachable, FrigateDeviceMembers.DefaultBreachable);

    /// <summary>Where a component of a placed actor is in the world while an animation of that actor is at its start and at its end, rounded.</summary>
    /// <param name="component">The component.</param>
    /// <param name="animation">Name of the component that moves the actor's parts.</param>
    /// <exception cref="InvalidDataException">The animation does not decode, or a track works in a way no known door uses.</exception>
    public (Vector3D Start, Vector3D End) Places(ExportRef component, string animation)
    {
        ZenExport actor = component.Package.Exports[component.Export.Outer.ExportIndex];
        return (Place(atEnd: false), Place(atEnd: true));

        Vector3D Place(bool atEnd) => DecimalRounding.Round(
            (Animated(component.Package, actor, component.Export, animation, atEnd) ?? _scenes.WorldTransform(component.Package, component.Export)).Translation, LocationDigits);
    }

    // Where an animation of the actor has a component at its start or its end; null when it moves nothing.
    private Transform? Animated(CookedPackage package, ZenExport actor, ZenExport component, string animation, bool atEnd)
    {
        (CookedPackage, int, string, bool) key = (package, actor.Index, animation, atEnd);
        IReadOnlyDictionary<int, RelativePlace> places = _movedPlaces.TryGetValue(key, out IReadOnlyDictionary<int, RelativePlace>? known)
            ? known
            : (_movedPlaces[key] = MovedPlaces(package, actor, package.Child(actor.Index, animation), atEnd));
        return places.Count == 0 ? null : _scenes.WorldTransform(package, component, places);
    }

    /// <summary>
    /// The seconds a door takes to open or to close, or a bridge or a lift to move: the latest key of the curves of its animation, over
    /// that animation's play speed.
    /// </summary>
    /// <param name="sources">What the level refers to.</param>
    /// <param name="package">The level.</param>
    /// <param name="actor">The door or bridge.</param>
    /// <param name="animation">Name of the component that moves it.</param>
    /// <returns>The seconds, or <see langword="null"/> when the animation moves nothing.</returns>
    /// <exception cref="InvalidDataException">The animation does not decode.</exception>
    public static double? MoveSeconds(MapRuleSources sources, CookedPackage package, ZenExport actor, string animation = M.Component)
    {
        if (package.Child(actor.Index, animation) is not { } export || sources.Nearest(new ExportRef(package, export), M.Tracks) is not { } stored)
        {
            return null;
        }

        double latest = stored.Values.Get<object[]>(M.Tracks).Cast<PropertyBag>()
            .SelectMany(track => (ObjectReference[])[track.Get(M.Curve, default(ObjectReference)), track.Get(M.ScaleCurve, default(ObjectReference))])
            .Where(reference => !reference.IsNull)
            .Select(reference => sources.Packages.Reference(stored.Package, reference.Value) ?? throw new InvalidDataException("A track of a door's animation names a curve that is not there"))
            .Select(curve => (double)CurveKeyReader.LatestKeyTime(curve.Package, curve.Export, AnimationFormats.TranslateRotateCurveTrailer))
            .DefaultIfEmpty().Max();
        double speed = sources.Nearest(new ExportRef(package, export), M.PlaySpeed)?.Values.Get<double>(M.PlaySpeed) ?? ExtractionDefaults.AnimationPlaySpeed;
        return latest > 0 && speed > 0 ? latest / speed : null;
    }

    // The components a door's animation moves, by export index, with their places relative to what they are attached to at
    // its end or its start. Empty for a door without tracks.
    private Dictionary<int, RelativePlace> MovedPlaces(CookedPackage package, ZenExport actor, ZenExport? animation, bool atEnd)
    {
        Dictionary<int, RelativePlace> places = [];
        if (animation is null
            || _sources.Nearest(new ExportRef(package, animation), M.Tracks) is not { } stored)
        {
            return places;
        }

        foreach (PropertyBag track in stored.Values.Get<object[]>(M.Tracks).Cast<PropertyBag>())
        {
            byte identifiedBy = track.Get(M.IdentifiedBy, M.ByName);
            if (identifiedBy is not (M.ByName or M.ByPicker) || track.Get(M.ScalesTranslation, false) || track.Get(M.ScalesRotation, false))
            {
                throw new InvalidDataException("A track of a door's animation names its component neither by its name nor by a picker, or scales its curves");
            }

            string name = identifiedBy == M.ByName ? track.Get(M.NamedComponent, "") : track.Get(M.Picker, s_noPicker).Get(M.PickedName, "");
            ZenExport component = package.Child(actor.Index, name) ?? throw new InvalidDataException($"A door's animation moves {name}, which the door does not have");
            double[] values = CurveValues(track.Get(M.Curve, default(ObjectReference)), stored.Package, M.CurveAxes, atEnd);
            Vector3D way = Mirrored(new Vector3D(values[0], values[1], values[2]), track.Get(M.MirroredTranslation, (byte)0));
            Vector3D turn = Mirrored(new Vector3D(values[3], values[4], values[5]), track.Get(M.MirroredRotation, (byte)0));
            bool replaces = track.Get(M.Mode, M.Replaces) == M.Replaces;
            RelativePlace own = _scenes.RelativePlace(package, component);
            RelativePlace from = replaces ? default : own;
            Vector3D scale = own.Scale;
            if (track.Get(M.ScaleCurve, default(ObjectReference)) is { IsNull: false } scaleCurve)
            {
                double[] size = CurveValues(scaleCurve, stored.Package, M.ScaleCurveAxes, atEnd);
                scale = replaces ? new Vector3D(size[0], size[1], size[2]) : new Vector3D(own.Scale.X * size[0], own.Scale.Y * size[1], own.Scale.Z * size[2]);
            }

            places[component.Index] = new RelativePlace(
                new Vector3D(from.Location.X + way.X, from.Location.Y + way.Y, from.Location.Z + way.Z),
                new Rotator(from.Rotation.Pitch + turn.Y, from.Rotation.Yaw + turn.Z, from.Rotation.Roll + turn.X),
                scale);
        }

        return places;
    }

    // The last or the first value of each of a curve asset's curves; zero for one the asset does not store.
    private double[] CurveValues(ObjectReference reference, CookedPackage package, int axes, bool atEnd)
    {
        ExportRef curve = (reference.IsNull ? null : _sources.Packages.Reference(package, reference.Value)) ?? throw new InvalidDataException("A track of a door's animation has no curve");
        return
        [
            .. Enumerable.Range(AnimationFormats.TranslateRotateCurveTranslation, axes)
                .Select(axis => CurveKeyReader.ReadUnweighted(curve.Package, curve.Export, AnimationFormats.TranslateRotateCurveTrailer, axis))
                .Select(keys => keys.Count == 0 ? 0.0 : keys[atEnd ? ^1 : 0].Value),
        ];
    }

    private static Vector3D Mirrored(Vector3D value, byte axes) =>
        new((axes & 1) != 0 ? -value.X : value.X, (axes & 2) != 0 ? -value.Y : value.Y, (axes & 4) != 0 ? -value.Z : value.Z);
}
