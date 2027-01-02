namespace Ares.Raid.World.Players;

/// <summary>The families of world actors on a player's connection. A new one gets its line here.</summary>
internal sealed class PlayerFamilies
{
    private readonly IPlayerFamily[] _all;

    /// <summary>Creates the families of a connection that has sent nothing yet.</summary>
    /// <param name="raid">The raid.</param>
    public PlayerFamilies(RaidWorld raid)
        : this([
            new PlayerDoors(raid.Channels.Doors),
            new PlayerExploitAreas(raid.Channels.ExploitAreas),
            new PlayerLadders(raid.Channels.Ladders),
            new PlayerZiplines(raid.Channels.Ziplines),

            // Before the others that can be looted: it has to see every request, also one that closes their looting menu.
            new PlayerLoot(raid.Channels.Loot),
            new PlayerDigs(),
            new PlayerBuriedMines(raid.Channels.BuriedMines),
            new PlayerPickups(raid.Channels.Pickups),
            new PlayerCarryables(raid.Channels.Carryables),
            new PlayerMines(raid.Channels.Mines),
            new PlayerBarricades(raid.Channels.Barricades),
            new PlayerTraps(raid.Channels.Traps),
            new PlayerDoorBlockers(raid.Channels.DoorBlockers),
            new PlayerGrenades(raid.Channels.Grenades),
            new PlayerTethers(),
            new PlayerThrownMissiles(raid.Channels.ThrownMissiles),
            new PlayerArcHazards(raid.Channels.ArcHazards),
            new PlayerArcs(raid.Channels.Arcs),
            new PlayerArcBreaches(),
            new PlayerExtractionPoints(raid.Channels.ExtractionPoints, raid.Extraction),
            new PlayerHatches(raid.Channels.Hatches),
            new PlayerMultiProbes(raid.Channels.ProbeConsoles, raid.Channels.ProbeCapsules),
            new PlayerHiddenBunker(raid.Channels.BunkerDevices),
            new PlayerBunkerDownloads(raid.Channels.BunkerConsoles),
            new PlayerPowerCircuits(raid.Channels.PowerDevices),
            new PlayerPowerGenerators(raid.Channels.Generators),
            new PlayerPowerStations(raid.Channels.PowerStations),
            new PlayerSignalCircuits(raid.Channels.SignalDevices, raid.SignalCircuits?.PlacedCount ?? 0),
            new PlayerZiplineLaunchers(raid.Channels.ZiplineLaunchers, raid.Channels.LaunchedZiplines),
            new PlayerPlacedZiplines(raid.Channels.PlacedZiplines),
            new PlayerBridges(raid.Channels.Bridges, raid.Channels.BridgeLevers),
            new PlayerLifts(raid.Channels.Lifts, raid.Lifts, raid.LiftCatalog),
            new PlayerHarvesterLockers(raid.Channels.Lockers),
            new PlayerHarvesterBoxes(raid.Channels.HarvesterBoxes),
            new PlayerHarvesterCore(raid.Channels.HarvesterCore, raid.Channels.HarvesterWeakPoints),
            new PlayerLandedExtractors(raid.Channels.Extractors),
            new PlayerBeaconPanels(raid.Channels.BeaconPanels),
            new PlayerLaunchTowerBoxes(raid.Channels.TowerBoxes),
            new PlayerHusks(raid.Channels.Husks),
            new PlayerCrashedArcs(raid.Channels.CrashedArcs),
            new PlayerFrigateContainers(raid.Channels.FrigateContainers),
            new PlayerLandedProbes(raid.Channels.LandedProbes, raid.Channels.LandedProbeMotions),
            new PlayerSupplyDepots(raid.Channels.SupplyDepots),
            new PlayerBirdFlocks(raid.Channels.BirdFlocks),
            new PlayerBeacons(raid.Channels.Beacons),
            new PlayerBeaconDrops(raid.Channels.BeaconDrops, raid.Channels.BeaconDescents),
            new PlayerDebris(raid.Channels.BeaconDebris),
            new PlayerObserved(),
            new PlayerBodyLoot(),
            new PlayerKnockouts(),
            new PlayerGrabRemovals(),
            new PlayerSquad(),

            // After the squadmates and what a ping can be on, which its client has to have first.
            new PlayerPings(),

            // After the other players, whose characters their launchers attach to.
            new PlayerFlares(raid.Channels.Flares),
            new PlayerMissiles(raid.Channels.Missiles),
            new PlayerShots(),
            new PlayerArrivals(raid.Channels.Arrivals),
            new PlayerFirePatches(raid.Channels.FirePatches),
            new PlayerGasClouds(raid.Channels.GasClouds),
            new PlayerLandings(),
            new PlayerAreaLootValues(),
            new PlayerFlashFreezes(raid.Channels.FlashFreezes, raid.Channels.FlashFreezeLamps),
            new PlayerStormHuts(raid.Channels.StormHutLamps),
            new PlayerIceBlockers(raid.Channels.IceBlockers),
            new PlayerLightning(),
            new PlayerFrigate(),
            new PlayerFrigateCores(raid.Channels.FrigateDevices),
            new PlayerFrigateWeakPoints(raid.Channels.FrigateWeakPoints),
            new PlayerCloudHole(raid.Channels.CloudHole),
            new PlayerRoofRaider(raid.Channels.RoofRaider),
            new PlayerQuestObjects(raid.Channels.QuestObjects),
            new PlayerQuestLog(),
            new PlayerTrialLog(),
            new PlayerCodexLog(),
        ])
    {
    }

    private PlayerFamilies(IPlayerFamily[] all) => _all = all;

    /// <summary>All of them, in the order they are serviced.</summary>
    public IReadOnlyList<IPlayerFamily> All => _all;

    // The lists below are asked for many times a second, so each is made once; only when it is first asked for, since every
    // packet copies the families.

    /// <summary>The families with interactions, in the order they take the requests on them: the doors last, which take whatever the others left.</summary>
    public IReadOnlyList<IUsableFamily> Usable => field ??= [.. _all.OfType<IUsableFamily>().OrderBy(static family => family is PlayerDoors)];

    /// <summary>The families whose use takes time.</summary>
    public IReadOnlyList<ITimedFamily> Timed => field ??= [.. _all.OfType<ITimedFamily>()];

    /// <summary>The families that open the looting menu.</summary>
    public IReadOnlyList<ILootingFamily> Looting => field ??= [.. _all.OfType<ILootingFamily>()];

    /// <summary>A family by its type, for what only it has.</summary>
    /// <typeparam name="T">The family's type.</typeparam>
    /// <returns>The family.</returns>
    public T Of<T>()
        where T : class, IPlayerFamily
    {
        foreach (IPlayerFamily family in _all)
        {
            if (family is T found)
            {
                return found;
            }
        }

        throw new InvalidOperationException($"The connection has no {typeof(T).Name}");
    }

    /// <summary>A copy for speculative packet processing.</summary>
    /// <returns>The copy.</returns>
    public PlayerFamilies Copy() => new(Array.ConvertAll(_all, static family => family.Copy()));
}
