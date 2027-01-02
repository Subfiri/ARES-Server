using Ares.Common.Game.Enemies;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>The wrecks of ARCs: those the map places, those its spawners bring, crashed Couriers and Probes among them, and the Probes that land.</content>
public sealed partial class RaidWorld
{
    // Keep what the probes draw for the ARCs they call apart from the extractors'.
    private const int CrashedProbeSalt = 0x1000;
    private const int LandedProbeSalt = 0x2000;

    /// <summary>The wrecks of ARCs raiders can search, or null in a raid without any. Used on the game loop only.</summary>
    public HuskStates? Husks { get; }

    /// <summary>How clients get the wrecks, or null on a map without any.</summary>
    public HuskCatalog? HuskCatalog { get; }

    /// <summary>The Couriers, Probes, Rocketeers and Wasps that spawners put on the map, or null in a raid without any. Used on the game loop only.</summary>
    public CrashedArcs? CrashedArcs { get; }

    /// <summary>How clients get those, or null in a raid without any.</summary>
    public CrashedArcCatalog? CrashedArcCatalog { get; }

    /// <summary>The ARC Probes that land during the raid, or null in a raid without any. Used on the game loop only.</summary>
    public LandedProbes? LandedProbes { get; }

    /// <summary>How clients get those, or null in a raid without any.</summary>
    public LandedProbeCatalog? LandedProbeCatalog { get; }

    // Moves the wrecks on that came down before the raid or come down during it. A probe someone breaches is loud, and may call ARCs.
    private void AdvanceFallenArcs(double now, double world)
    {
        if (CrashedArcs is not null)
        {
            CrashedArcs.Advance(world);
            Raise("crashed probe", CrashedArcs.Alarms, CrashedProbeSalt, now);
        }

        if (LandedProbes is null)
        {
            return;
        }

        LandedProbes.Advance(world, Timer.Elapsed(now));
        while (LandedProbes.TryTakeLanding(out int probe))
        {
            Vector3D place = LandedProbes.Landing(probe).Place.Location;
            Impact(0, "landed probe", place, LandedProbes.LandingImpact(probe));
        }

        Raise("landed probe", LandedProbes.Alarms, LandedProbeSalt, now);
    }

    private void Raise(string sender, ProbeAlarms alarms, int salt, double now)
    {
        while (alarms.TryTakeNoise(out Vector3D place))
        {
            if (GameData.ArcProbes.Noise)
            {
                Arcs.HearWorldNoise(ArcWorldNoise.DoorBreach, place, now);
            }
        }

        while (alarms.TryTakeCall(out ProbeCall call))
        {
            // They arrive beside the probe, not on it.
            int seed = unchecked((((Seed * 397) ^ (salt + call.Wreck)) * 397) ^ call.Number);
            Random random = new(seed);
            (double sin, double cos) = Math.SinCos(random.NextDouble() * 2 * Math.PI);
            double away = GameData.ArcProbes.MinWaveDistance + (random.NextDouble() * (GameData.ArcProbes.MaxWaveDistance - GameData.ArcProbes.MinWaveDistance));
            ProbeAlarm alarm = call.Alarm;
            SendArcs($"{sender} {call.Wreck}", GameData.ArcProbes.Waves, alarm.EnemyTable, alarm.Waves, alarm.WaveSeconds,
                new Vector3D(call.Location.X + (cos * away), call.Location.Y + (sin * away), call.Location.Z + ArrivalClearance), call.Player, now, seed);
        }
    }
}
