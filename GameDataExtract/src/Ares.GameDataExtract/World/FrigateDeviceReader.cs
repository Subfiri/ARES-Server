using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;
using M = Ares.Structs.Game.World.FrigateDeviceMembers;

namespace Ares.GameDataExtract.World;

/// <summary>Reads what aboard the Frigate has a state (<see cref="FrigateDevices"/>) from the ship's level.</summary>
/// <param name="sources">The packages and script layouts.</param>
/// <param name="level">The ship's level, with the ship at its origin.</param>
internal sealed class FrigateDeviceReader(MapRuleSources sources, CookedPackage level)
{
    private const int Digits = 4;
    private const string LevelPrefix = "PersistentLevel.";

    private readonly SceneResolver _scenes = new ComponentReader(sources.Packages).Scenes;
    private readonly PoweredActors _power = new(sources);

    /// <summary>
    /// The weak points aboard and the panels they open. A door names the weak points it waits for, a weak point the panel it
    /// powers; those neither of the two has are the fans'.
    /// </summary>
    /// <param name="doors">The doors aboard.</param>
    /// <exception cref="InvalidDataException">One does not decode as expected, or something waits for a weak point that is not there.</exception>
    public (IReadOnlyList<FrigateWeakPoint> WeakPoints, IReadOnlyList<FrigatePanel> Panels) ReadWeakPoints(IReadOnlyList<FrigateDoor> doors)
    {
        Dictionary<string, string> sealedBy = doors.SelectMany(door => door.WeakPoints.Select(point => (point, door.Door.Actor))).ToDictionary(StringComparer.Ordinal);
        FrigatePanel[] panels =
        [
            .. PlacedActors.Actors(level).Where(actor => PoweredActors.Is(level, actor.Class, M.PanelBlueprints)).OrderBy(actor => actor.Name, StringComparer.Ordinal)
                .Select(actor => new FrigatePanel(actor.Name, DecimalRounding.Round(DoorPartReader.MoveSeconds(sources, level, actor, M.PanelAnimation)
                    ?? throw new InvalidDataException($"{level.Name}: {actor.Name} does not move"), DoorReader.SecondsDigits))),
        ];
        FrigateWeakPoint[] points = [.. Of(M.WeakPointClass).Select(WeakPoint)];
        string[] missing = [.. sealedBy.Keys.Except(points.Select(point => point.Actor)), .. panels.Select(panel => panel.Actor).Except(points.Select(point => point.Opens ?? ""))];
        return missing.Length == 0
            ? (points, panels)
            : throw new InvalidDataException($"{level.Name} lacks the weak points for {string.Join(", ", missing)}");

        FrigateWeakPoint WeakPoint(ExportRef point)
        {
            string[] opened = [.. Powers(point, M.Power), .. sealedBy.TryGetValue(point.Export.Name, out string? door) ? [door] : (string[])[]];
            PropertyBag health = sources.Members(Component(point, M.WeakPointHealth), M.MaxHealth, M.TargetsComponent);
            return opened.Length > 1 || opened.Except(panels.Select(panel => panel.Actor)).Except(sealedBy.Values).Any() || health.Get(M.TargetsComponent, false)
                ? throw new InvalidDataException($"{point.Path} opens {string.Join(" and ", opened)}, or takes its damage at one of its components")
                : new FrigateWeakPoint(point.Export.Name, Place(point, M.Root), health.Get<double>(M.MaxHealth), opened.FirstOrDefault(),
                    sources.Flags(point, [M.HiddenUntilPowered]).GetValueOrDefault(M.HiddenUntilPowered));
        }
    }

    /// <summary>What has a state aboard the ship whose component <paramref name="attached"/> knows what is attached to it.</summary>
    /// <exception cref="InvalidDataException">The level or something in it does not decode as expected.</exception>
    public FrigateDevices Read(ExportRef attached)
    {
        ZenExport[] actors = InOrder(attached);
        ExportRef[] relays = [.. Of(M.RelayClass)];
        ExportRef[] rising = [.. Of(M.RisingCoreClass)];
        return relays.Length > 1 || rising.Length > 1
            ? throw new InvalidDataException($"{level.Name} holds {relays.Length} relays and {rising.Length} cores that rise")
            : new FrigateDevices(
                [.. actors.Where(actor => Is(actor, M.ReplicatedActor)).Select(actor => actor.Name)],
                [.. actors.Where(actor => Is(actor, M.Door)).Select(actor => new FrigateDoorStart(actor.Name, DoorReader.StartState(sources, new ExportRef(level, actor)).Pack()))],
                [.. Of(M.ShieldClass).Select(Shield)],
                [.. Of(M.CoreClass).Select(Core)],
                [.. Of(M.HatchClass).Select(Hatch)],
                relays.Select(Relay).FirstOrDefault())
            {
                RisingCore = rising.Select(RisingCore).FirstOrDefault(),
            };
    }

    // What is attached to the ship, in the order in which the round's actor goes through it on the server and on each client.
    // That makes the indices of its states. What the level does not hold is not there in the game either.
    private ZenExport[] InOrder(ExportRef attached)
    {
        SoftObjectPath[] paths = [.. sources.Own(attached, [FrigateMembers.Attached]).Get<object[]>(FrigateMembers.Attached, []).Cast<SoftObjectPath>()];
        if (paths.Length == 0 || paths.Any(path => path.PackageName != level.Name || !path.SubPath.StartsWith(LevelPrefix, StringComparison.Ordinal)))
        {
            throw new InvalidDataException($"{attached.Path} does not name what is attached to the ship");
        }

        Dictionary<string, ZenExport> placed = PlacedActors.Actors(level).ToDictionary(actor => actor.Name, StringComparer.Ordinal);
        return [.. paths.Select(path => placed.GetValueOrDefault(path.SubPath[LevelPrefix.Length..])).OfType<ZenExport>()];
    }

    private IEnumerable<ExportRef> Of(string type) => PlacedActors.Actors(level)
        .Where(actor => actor.Class.Kind == PackageObjectKind.PackageImport && sources.NativeClassOf(level, actor.Class, level.Name) == type)
        .OrderBy(actor => actor.Name, StringComparer.Ordinal)
        .Select(actor => new ExportRef(level, actor));

    private bool Is(ZenExport actor, string ancestor) => sources.Layouts.NameOf(sources.NativeClassOf(level, actor.Class, level.Name), "A") is { } type && sources.Layouts.Derives(type, ancestor);

    private FrigateShield Shield(ExportRef shield)
    {
        ExportRef health = Component(shield, M.HealthComponent);
        PropertyBag values = sources.Members(health, M.MaxHealth, M.TargetsComponent, M.TargetComponent, M.MeleeReach);
        if (!values.Get(M.TargetsComponent, false) || values.Get<PropertyBag>(M.TargetComponent).Get(DoorAnimationMembers.PickedName, "") != M.Cylinder)
        {
            throw new InvalidDataException($"{health.Path} does not take its damage at {M.Cylinder}");
        }

        bool breachable = sources.Flags(shield, [M.Breachable]).GetValueOrDefault(M.Breachable, M.DefaultBreachable);
        return new FrigateShield(shield.Export.Name, Place(shield, M.Cylinder), values.Get<double>(M.MaxHealth), values.Get<double>(M.MeleeReach),
            breachable ? new FrigateBreach(BunkerInteractionReader.Read(sources, Component(shield, M.Breach)), Place(shield, M.Breach)) : null, Powers(shield, M.Power));
    }

    private FrigateCore Core(ExportRef core)
    {
        string[] shields = [.. sources.Members(core, M.Shields).Get<object[]>(M.Shields, []).Cast<SoftObjectPath>().Select(path => _power.Placed(path).Export.Name)];
        return shields.Length == 0
            ? throw new InvalidDataException($"{core.Path} has no shields")
            : new FrigateCore(core.Export.Name, Place(core, M.Root), shields, Powers(core, M.Power), Powers(core, M.PowerCut));
    }

    private FrigateRisingCore RisingCore(ExportRef core)
    {
        IReadOnlyDictionary<string, Vector3D> rises = new DoorPartReader(sources, _scenes).Rises(level);
        double seconds = DoorPartReader.MoveSeconds(sources, level, core.Export, M.RisingAnimation) ?? throw new InvalidDataException($"{core.Path} does not rise");
        ExportRef coordinator = Component(core, M.Coordinator);
        PropertyBag pickers = sources.Members(core, [.. M.ControlPickers]);
        return rises.Count == 0
            ? throw new InvalidDataException($"{core.Path} has no shields")
            : new FrigateRisingCore(core.Export.Name, [.. M.ControlPickers.Select(Control)], Seconds(M.CompletionTime), Seconds(M.CancellationTime), Seconds(M.CompletionBufferTime),
                rises.Values.First(), DecimalRounding.Round(seconds, DoorReader.SecondsDigits), [.. rises.Keys.Order(StringComparer.Ordinal)], Powers(core, M.Power));

        FrigateControl Control(string picker)
        {
            string name = pickers.Get<PropertyBag>(picker).Get(DoorAnimationMembers.PickedName, "");
            return new FrigateControl(name, BunkerInteractionReader.Read(sources, Component(core, name), StandardInteractionType.Continuous), Place(core, name));
        }

        double Seconds((string Member, double Default) time) =>
            DecimalRounding.Round(sources.Members(coordinator, time.Member).Get(time.Member, time.Default), DoorReader.SecondsDigits);
    }

    private FrigateHatch Hatch(ExportRef hatch) => new(hatch.Export.Name, sources.Members(hatch, M.HatchDelay).Get<double>(M.HatchDelay));

    private FrigateRelay Relay(ExportRef relay) => new(relay.Export.Name,
        sources.Members(Component(relay, M.RelayPower), M.ActivationsRequired).Get(M.ActivationsRequired, M.DefaultActivationsRequired), Powers(relay, M.RelayPower));

    private IReadOnlyList<string> Powers(ExportRef actor, string component) => [.. _power.Powers(Component(actor, component)).Select(powered => powered.Export.Name)];

    private Vector3D Place(ExportRef actor, string component)
    {
        ExportRef placed = Component(actor, component);
        return DecimalRounding.Round(_scenes.WorldTransform(placed.Package, placed.Export).Translation, Digits);
    }

    private static ExportRef Component(ExportRef actor, string name) => PoweredActors.Component(actor.Package, actor.Export, name);
}
