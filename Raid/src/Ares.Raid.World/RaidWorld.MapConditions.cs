using Ares.Common.Game.Enemies;
using Ares.Common.Game.Raids;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>What a raid's map condition brings to it.</content>
public sealed partial class RaidWorld
{
    // Keeps what the consoles draw apart from the antennas.
    private const int ConsoleSalt = 0x100;

    // Keeps where the Reclaimers come apart from the raid's other draws.
    private const int FerrySalt = 0x46657272;

    // Keeps what the extractors draw apart from the bunker's.
    private const int ExtractorSalt = 0x200;

    // How far above an extractor's foot the ground beside it is looked for, in centimetres: the ground may rise there.
    private const double ArrivalClearance = 500;

    /// <summary>The Frigate of the round's map condition, null without any. Advanced on the game loop only.</summary>
    public RoundFrigate? Frigate { get; }

    /// <summary>What clients are sent about the hole the Frigate leaves in the clouds, or null in a raid without one.</summary>
    internal CloudHoleBunches? CloudHoleBunches { get; }

    /// <summary>The cannon of the raid's Frigate, null until the ship has come down.</summary>
    public WorldArc? FrigateCannon { get; private set; }

    /// <summary>The Hidden Bunker's antennas and entrance, or null in a raid without it.</summary>
    public HiddenBunkerStates? Bunker { get; }

    /// <summary>How clients get the devices of the Hidden Bunker, or null on a map without them.</summary>
    public HiddenBunkerCatalog? BunkerCatalog { get; }

    /// <summary>The consoles in the Hidden Bunker, or null in a raid without it.</summary>
    public BunkerDownloadStates? Downloads { get; }

    /// <summary>How clients get the consoles of the Hidden Bunker, or null on a map without them.</summary>
    public BunkerDownloadCatalog? DownloadCatalog { get; }

    /// <summary>The extractors ARCs bring down, or null in a raid without any.</summary>
    public LandedExtractorStates? Extractors { get; }

    /// <summary>How clients get the extractors, or null on a map none lands on.</summary>
    public LandedExtractorCatalog? ExtractorCatalog { get; }

    // Moves the Frigate on. Its cannon is there once it has come down; game data from before ARES read the cannon has none.
    private void AdvanceFrigate(double now, double world)
    {
        Frigate?.Advance(world, Timer.Elapsed(now));
        if (Frigate is { Down: true })
        {
            FrigateDoors?.Advance(world);
        }

        HearCores(now, world);
        if (FrigateCannon is null && Frigate is { Cannon: { } mount } && Frigate.Landed(world) && GameData.ArcBuilds.ContainsKey(FrigateCannonArc.Class))
        {
            FrigateCannon = Arcs.SpawnMounted(FrigateCannonArc.Class, mount.Location, mount.Rotation);
        }

        // Reclaimers come to it from then on, whoever brings them: one the operator spawned docks there too.
        if (Frigate is not { Down: true, Docks: { } docks })
        {
            return;
        }

        Arcs.Docks = docks;
        Arcs.BringFerries(ReclaimerArc.Class, now, unchecked((Seed * 397) ^ FerrySalt));
    }

    // Whether the capsule of a player who is alive and still in the raid touches a sphere.
    private static bool Touches(RaidPlayer player, Double3 centre, double radius)
    {
        if (player is not { Left: false, Departed: false, Vitals.IsDead: false, Motion.Motion.Position: var feet })
        {
            return false;
        }

        PlayerStartCapsule body = PlayerStartCapsule.Group;
        Vector3D nearest = feet with { Z = Math.Clamp(centre.Z, feet.Z + body.Radius, feet.Z + (2 * body.HalfHeight) - body.Radius) };
        return (Double3.From(nearest) - centre).Length() <= radius + body.Radius;
    }

    // Whether someone is near enough to a console for its download to go on. Characters count, not connections: that of a
    // player who lost theirs still stands there and can be killed, and a short loss does not cost a squad its download.
    private bool Attended(BunkerDownloadPoint point) => Players.Any(player => Touches(player, Double3.From(point.Centre), point.Radius));

    // Moves the Hidden Bunker on, and sends ARCs to each antenna whose connection a player requested.
    private void AdvanceBunker(double now, double world)
    {
        if (Bunker is null)
        {
            return;
        }

        Bunker.Advance(world);
        while (Bunker.TryTakeCall(out BunkerCall call))
        {
            BunkerWaves waves = GameData.Map.HiddenBunker!.Waves;
            BunkerAntennaSpot spot = Bunker.Antennas[call.Device].Spot;
            SendArcs($"{spot.Direction} antenna", GameData.HiddenBunker.Waves, waves.EnemyTable, waves.Count, waves.DelaySeconds, spot.Place(waves.Location), call.Player, now,
                unchecked((Seed * 397) ^ call.Device));
        }
    }

    // Moves the consoles in the Hidden Bunker on: ARCs hear a download, and it brings some.
    private void AdvanceDownloads(double now, double world)
    {
        if (Downloads is null)
        {
            return;
        }

        Downloads.Advance(world);
        BunkerDownloads shared = GameData.Map.HiddenBunker!.Downloads;
        while (Downloads.TryTakeCall(out BunkerCall call))
        {
            SendArcs($"console {call.Device}", GameData.HiddenBunker.Waves, shared.EnemyTable, 1, 0, shared.Points[call.Device].EnemyLocation, call.Player, now,
                unchecked((Seed * 397) ^ (ConsoleSalt + call.Device)));
        }

        for (int console = 0; GameData.HiddenBunker.DownloadNoise && console < Downloads.Consoles.Count; console++)
        {
            if (Downloads.Loud(console, world))
            {
                Arcs.HearWorldNoise(ArcWorldNoise.DoorBreach, shared.Points[console].Location, now);
            }
        }
    }

    // Moves the extractors on. One a raider starts to breach tells the ARCs around it of them, and brings some.
    private void AdvanceExtractors(double now, double world)
    {
        if (Extractors is null)
        {
            return;
        }

        Extractors.Advance(world, Timer.Elapsed(now));
        while (Extractors.TryTakeLanding(out LandedExtractor? landed))
        {
            Impact(0, "landed extractor", landed.Location, Extractors.Design.Landing ?? ExtractorClasses.DefaultLandingImpact);
        }

        while (Extractors.TryTakeCall(out ExtractorCall call))
        {
            LandedExtractor extractor = Extractors.Get(call.Extractor);
            string sender = $"extractor {call.Extractor}";
            if (Player(call.Player) is { Vanished: false, Motion.Motion.Position: var from } && State.FindPlayer(call.Player) is { } caller)
            {
                Arcs.AlertAround(sender, extractor.Location, ExtractorClasses.AlertRadius,
                    new ArcGroupAlert(caller.AiTarget, from, ExtractorClasses.Alertness * ArcAiState.FullAwareness, now));
            }

            if (call.EnemyTable is not { } table)
            {
                continue;
            }

            // They arrive beside the extractor, not on it.
            int seed = unchecked((((Seed * 397) ^ (ExtractorSalt + call.Extractor)) * 397) ^ call.Group);
            (double sin, double cos) = Math.SinCos(new Random(seed).NextDouble() * 2 * Math.PI);
            double away = GameData.LandedExtractors.WaveDistance;
            Vector3D place = new(extractor.Location.X + (cos * away), extractor.Location.Y + (sin * away), extractor.Location.Z + ArrivalClearance);
            SendArcs(sender, GameData.LandedExtractors.Waves, table, 1, 0, place, call.Player, now, seed);
        }
    }

    // What is behind a hatch players breach, of an extractor or a locker: what the operator set for its tag, else what its pool gives.
    private IReadOnlyList<ContainerItem?> FillHatch(string lootType, string className, int slotCount, PointOfInterestLootValue value, Random random)
    {
        LootContents contents = GameData.LootRules.LootOf(null, lootType) is { Loot: { } list } rule
            ? GameData.LootRolls.Roll(rule.Name, list, slotCount, random)
            : GameData.LootRolls.Roll(lootType, className, slotCount, value, random);
        return LootSlots.Of(contents.Stacks, slotCount, GameData.Items);
    }

    // Sends the ARCs something of a map condition brings, alert to the player who used it. They roam around the place, or patrol a path.
    private void SendArcs(string sender, ArcWaveRules rules, string enemyTable, int count, double delaySeconds, Vector3D place, long player, double now, int seed,
        SplinePathPlacement? path = null)
    {
        if (!rules.Enabled || GameData.Data.EnemyTables.GetValueOrDefault(enemyTable) is not { } table)
        {
            return;
        }

        ArcArrivalProfile arrival = new(rules.MinDelaySeconds, rules.MaxDelaySeconds, rules.Spacing, rules.Height, rules.Awareness, []);
        ulong target = State.FindPlayer(player)?.AiTarget ?? 0;
        Vector3D targetPlace = Player(player)?.Motion?.Motion.Position ?? place;
        Arcs.Send(new ArcWaves(sender, table, count, delaySeconds, arrival, rules.RoamRadius, place, target, targetPlace) { Path = path }, now, seed);
    }
}
