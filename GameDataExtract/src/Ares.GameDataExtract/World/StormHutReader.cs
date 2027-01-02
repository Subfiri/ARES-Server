using Ares.GameDataExtract.Packages;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads what belongs to the locked doors of a map's Storm Huts (<see cref="StormHut"/>). Show it every door with
/// <see cref="ReadDoor"/>, then add it to the doors with <see cref="AddTo"/>.
/// </summary>
/// <param name="sources">The packages and script layouts.</param>
internal sealed class StormHutReader(MapRuleSources sources)
{
    /// <summary>Centimetres two doors at the same place are apart at most.</summary>
    private const double SamePlace = 1;

    private readonly PoweredActors _power = new(sources);
    private readonly Dictionary<(string Cell, string Actor), FlashFreezeLamp> _lamps = [];
    private readonly HashSet<(string Cell, string Actor)> _shelters = [];

    /// <summary>Remembers a door when it is that of a Storm Hut, with the lamp it powers, or a shelter's own one.</summary>
    /// <exception cref="InvalidDataException">A Storm Hut's door does not power one lamp.</exception>
    public void ReadDoor(CookedPackage package, ZenExport actor)
    {
        if (PoweredActors.Is(package, actor.Class, FlashFreezeClasses.ShelterDoors))
        {
            _shelters.Add((package.Name, actor.Name));
        }
        else if (PoweredActors.Is(package, actor.Class, StormHutClasses.Doors))
        {
            _lamps.Add((package.Name, actor.Name),
                _power.Powers(PoweredActors.Component(package, actor, StormHutClasses.PowerComponent)) is [var lamp] && PoweredActors.Is(lamp.Package, lamp.Export.Class, StormHutClasses.Lamps)
                    ? new FlashFreezeLamp(lamp.Package.Name, lamp.Export.Name)
                    : throw new InvalidDataException("The door of a Storm Hut does not power one lamp"));
        }
    }

    /// <summary>The <paramref name="doors"/>, those of Storm Huts with what belongs to them.</summary>
    /// <exception cref="InvalidDataException">A Storm Hut's door does not stand where one shelter's door does.</exception>
    public IEnumerable<DoorPlacement> AddTo(IReadOnlyList<DoorPlacement> doors)
    {
        DoorPlacement[] shelters = [.. doors.Where(door => _shelters.Contains((door.Cell, door.Actor)))];
        return doors.Select(door => _lamps.TryGetValue((door.Cell, door.Actor), out FlashFreezeLamp? lamp) ? door with { Hut = Hut(door, lamp) } : door);

        StormHut Hut(DoorPlacement door, FlashFreezeLamp lamp) =>
            shelters.Where(shelter => CompensatedFloat.Distance(shelter.ButtonPlaces!.Exterior, door.ButtonPlaces!.Exterior) <= SamePlace).ToArray() is [var own]
                ? new StormHut(own.Cell, own.Actor, lamp)
                : throw new InvalidDataException($"{door.Cell}: the Storm Hut's door {door.Actor} does not stand where one shelter's door does");
    }
}
