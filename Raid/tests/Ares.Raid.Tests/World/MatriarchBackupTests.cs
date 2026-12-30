using System.Reflection;
using System.Text.Json;
using Ares.Common.Game.Enemies;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>Verifies Matriarch backup/phase call thresholds, minion spawn caps, and once-per-window transitions.</summary>
public sealed class MatriarchBackupTests
{
    private static readonly ArcClass s_boss = MatriarchArc.Class;

    [Fact]
    public void Matriarch_declares_all_three_call_capabilities_on_frame_part()
    {
        Assert.NotNull(s_boss.Backup);
        (IReadOnlyList<(string Name, ArcAbility Ability)> calls, int partId) = s_boss.Backup!.Value;
        Assert.Equal(MatriarchArc.FramePartId, partId);
        Assert.Equal(["mobility", "closeRange", "intimidating"], calls.Select(c => c.Name));
        Assert.Equal(
            [MatriarchArc.MobilityCallCapabilityId, MatriarchArc.CloseRangeCallCapabilityId, MatriarchArc.IntimidatingCallCapabilityId],
            calls.Select(c => c.Ability.CapabilityId));
    }

    [Fact]
    public void Shipped_matriarch_backup_matches_expected_thresholds_and_caps()
    {
        string path = Path.Combine(RepoRoot(), "content", "arcs", "matriarch.json");
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
        JsonElement backup = doc.RootElement.GetProperty("backup");

        Assert.Equal(2, backup.GetProperty("windUpSeconds").GetDouble());
        Assert.Equal(30, backup.GetProperty("windDownSeconds").GetDouble());
        Assert.Equal(75, backup.GetProperty("mostThreat").GetInt32());
        Assert.Equal(15000, backup.GetProperty("farDistance").GetDouble());

        JsonElement calls = backup.GetProperty("calls");
        Assert.Equal(0, calls.GetProperty("mobility").GetProperty("firstSeconds").GetDouble());
        Assert.Equal(90, calls.GetProperty("mobility").GetProperty("pauseSeconds").GetDouble());
        Assert.Equal(48, calls.GetProperty("mobility").GetProperty("mostOwnThreat").GetInt32());

        Assert.Equal(10, calls.GetProperty("closeRange").GetProperty("firstSeconds").GetDouble());
        Assert.Equal(90, calls.GetProperty("closeRange").GetProperty("pauseSeconds").GetDouble());
        Assert.Equal(48, calls.GetProperty("closeRange").GetProperty("mostOwnThreat").GetInt32());

        Assert.Equal(30, calls.GetProperty("intimidating").GetProperty("firstSeconds").GetDouble());
        Assert.Equal(300, calls.GetProperty("intimidating").GetProperty("pauseSeconds").GetDouble());
        Assert.Equal(48, calls.GetProperty("intimidating").GetProperty("mostOwnThreat").GetInt32());
    }

    [Fact]
    public void Calls_trigger_once_each_in_order_and_respect_threat_caps_and_cooldowns()
    {
        ArcBackupProfile profile = new(
            WindUpSeconds: 2,
            WindDownSeconds: 30,
            RoamRadius: 5000,
            MostThreat: 75,
            FarDistance: 15000,
            Arrival: new ArcArrivalProfile(4, 6, 1200, 300, 206, []) { TowardTarget = 5000 },
            Calls:
            [
                new ArcBackupCall("mobility", 0, 90, 20, 300, 48, [], []),
                new ArcBackupCall("closeRange", 10, 90, 20, 300, 48, [], []),
                new ArcBackupCall("intimidating", 30, 300, 40, 360, 48, [], []),
            ]);

        SurroundingsProxy proxy = DispatchProxy.Create<IArcSurroundings, SurroundingsProxy>() is SurroundingsProxy p
            ? p
            : throw new InvalidOperationException();
        IArcSurroundings world = (IArcSurroundings)(object)proxy;
        ArcCapabilitySequence sequence = new();
        ArcFireLog log = new();
        (IReadOnlyList<(string Name, ArcAbility Ability)> abilities, int partId) = s_boss.Backup!.Value;
        ArcBackup backup = new(abilities, partId, profile, sequence, log);
        WorldArc arc = new(0, s_boss, 1, new Vector3D(0, 0, 0), default);
        ArcSituation fighting = new(false, [100000], true, new Vector3D(0, 0, 0));

        // First call ("mobility") fires once after 2 s wind-up, then pauses for 90 s.
        void Step(double from, double to)
        {
            for (double t = from; t <= to + 1e-6; t += 0.5)
            {
                backup.Update(t, arc, fighting, world);
            }
        }

        Step(0, 2.0);
        Assert.Equal(0, proxy.Calls);
        Step(2.5, 4.0);
        Assert.Equal(1, proxy.Calls);

        // Companions above MostThreat (75) block any subsequent call even past PauseSeconds.
        foreach ((ArcClass kind, int index) in new[] { (Arcs.Bastion, 10), (Arcs.Bombardier, 11), (Arcs.Rocketeer, 12), (Arcs.Leaper, 13) })
        {
            ArcCompanion companion = backup.Expect(kind);
            companion.Index = index;
            proxy.Alive.Add(index);
        }

        Step(4.5, 125.0);
        Assert.Equal(1, proxy.Calls);

        // Once companions are cleared, "closeRange" fires after 20 s AgainSeconds + wind-up/state transitions.
        proxy.Alive.Clear();
        Step(125.5, 145.0);
        Assert.Equal(1, proxy.Calls);
        Step(145.5, 150.0);
        Assert.Equal(2, proxy.Calls);

        // Clearing immediately during PauseSeconds (90 s) still blocks "intimidating" until PauseEnds + wind-up/state transitions.
        Step(150.5, 237.0);
        Assert.Equal(2, proxy.Calls);
        Step(237.5, 245.0);
        Assert.Equal(3, proxy.Calls);
    }

    private static string RepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "content", "arcs", "matriarch.json")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate repository root.");
    }

    private class SurroundingsProxy : DispatchProxy
    {
        public int Calls { get; private set; }

        public HashSet<int> Alive { get; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            nameof(IArcSurroundings.Gone) => !Alive.Contains((int)args![0]!),
            nameof(IArcSurroundings.Perception) => new ArcPerception(ArcAiState.Combat, 1, new Vector3D(9000, 0, 0), true, new Vector3D(9000, 0, 0), 0, null, false),
            nameof(IArcSurroundings.Pose) => new ArcPose(new Vector3D(0, 0, 0), default, 0, 0, false, 0, default, null),
            nameof(IArcSurroundings.CallIn) => RecordCall(),
            _ => targetMethod?.ReturnType.IsValueType == true ? Activator.CreateInstance(targetMethod.ReturnType) : null,
        };

        private object? RecordCall()
        {
            Calls++;
            return null;
        }
    }
}
