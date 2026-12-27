using Ares.Raid.World.Actors;

namespace Ares.Raid.World;

/// <content>What gives the raid's doors and devices power, and what players pay for it.</content>
public sealed partial class RaidWorld
{
    /// <summary>The switches, relays and powered doors of the raid, such as the Locked Gate's, or null in a raid without any.</summary>
    public PowerCircuitStates? Circuits { get; }

    /// <summary>How clients get the switches and relays, or null on a map without any.</summary>
    public PowerCircuitCatalog? CircuitCatalog { get; }

    /// <summary>The generators of the raid, such as the launch towers', or null in a raid without any.</summary>
    public PowerGeneratorStates? Generators { get; }

    /// <summary>How clients get the generators, or null on a map without any.</summary>
    public PowerGeneratorCatalog? GeneratorCatalog { get; }

    /// <summary>The power stations of the raid, such as Stella Montis' fuel cell terminals, or null in a raid without any.</summary>
    public PowerStationStates? PowerStations { get; }

    /// <summary>How clients get the power stations, or null on a map without any.</summary>
    public PowerStationCatalog? PowerStationCatalog { get; }

    /// <summary>The signal drop zone circuits of the raid, such as Ancient Fort's fuse boxes and relay, or null in a raid without any.</summary>
    public SignalCircuitStates? SignalCircuits { get; }

    /// <summary>How clients get the signal drop zone circuits, or null on a map without any.</summary>
    public SignalCircuitCatalog? SignalCircuitCatalog { get; }

    /// <summary>
    /// The items the raid's switches ask for that nothing in it gives, so that a circuit stays without power unless a player
    /// brings them: the operator's loot settings can leave out the containers that hold them, or fill them with something else.
    /// </summary>
    /// <returns>Their technical names, in switch order; none in a raid without switches.</returns>
    public IReadOnlyList<string> MissingSwitchItems()
    {
        if (Circuits is null)
        {
            return [];
        }

        HashSet<int> given = [.. Loot.Containers.SelectMany(container => container.Contents.Stacks).Concat(LooseLoot.Placements.Select(placed => placed.Stack))
            .Select(stack => stack.Item.UsableIndex)];
        return
        [
            .. Enumerable.Range(0, CircuitCatalog!.Switches).SelectMany(CircuitCatalog.Keys)
                .Where(key => !key.AssetIndexes.Any(index => given.Contains(index)))
                .Select(key => GameData.Data.Items.All[key.AssetIndexes.Min()].TechnicalName)
                .Distinct(StringComparer.Ordinal),
        ];
    }

    /// <summary>Whether a player has an object in their hands that the drop box of a generator takes.</summary>
    /// <param name="player">User id of the player.</param>
    /// <param name="generator">Generator index.</param>
    /// <returns>True when they have.</returns>
    internal bool CarriesFor(long player, int generator) => Accepted(player, generator) is not null;

    // Takes the object out of the hands of the player who puts it into a generator, unless they hold none by now.
    private bool TakeForGenerator(long player, int generator) => Accepted(player, generator) is { } tag && Carryables.Take(player, tag) is not null;

    // The tag for which a generator takes the object a player holds, or null when it does not.
    private string? Accepted(long player, int generator) => Generators!.Design(generator).Box.Accepts.FirstOrDefault(tag => Carryables.HeldBy(player, tag) is not null);

    /// <summary>Whether a player has an object in their hands that a power station's drop box takes.</summary>
    internal bool CarriesForPowerStation(long player, int station) => AcceptedForPowerStation(player, station) is not null;

    private bool TakeForPowerStation(long player, int station) => AcceptedForPowerStation(player, station) is { } tag && Carryables.Take(player, tag) is not null;

    private string? AcceptedForPowerStation(long player, int station) => PowerStations!.Design(station).Box.Accepts.FirstOrDefault(tag => Carryables.HeldBy(player, tag) is not null);

    /// <summary>Whether a player has an object in their hands that a signal drop zone takes.</summary>
    internal bool CarriesForSignalDropzone(long player, int device) => AcceptedForSignalDropzone(player, device) is not null;

    private bool TakeForSignalDropzone(long player, int device) => AcceptedForSignalDropzone(player, device) is { } tag && Carryables.Take(player, tag) is not null;

    private string? AcceptedForSignalDropzone(long player, int device) => SignalCircuits!.Dropzone(device).Box.Accepts.FirstOrDefault(tag => Carryables.HeldBy(player, tag) is not null);

    // Takes the items a switch asks for from the player who used it, unless one is missing by now.
    private bool PayForSwitch(long player, int device)
    {
        if (Player(player)?.Inventory is not { } inventory || !UnlockKeys.Carried(inventory, CircuitCatalog!.Keys(device)))
        {
            return false;
        }

        UnlockKeys.Consume(inventory, CircuitCatalog.Keys(device));
        return true;
    }
}
