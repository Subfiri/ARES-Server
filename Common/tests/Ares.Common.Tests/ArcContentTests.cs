using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Enemies;
using Ares.Common.Testing;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Physics;

namespace Ares.Common.Tests;

/// <summary>
/// <c>bullet-impacts.json</c> and the ARC files' movement and awareness in a content folder.
/// </summary>
public sealed class ArcContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-arc-content-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Arc_file_paths_use_arcs_directory_and_json_extension()
    {
        Assert.All(Arcs.All, arc =>
        {
            string path = AresContent.ArcFile(arc);
            Assert.StartsWith("arcs/", path, StringComparison.Ordinal);
            Assert.EndsWith(".json", path, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Every_arc_the_servers_spawn_has_its_file_and_profiles()
    {
        AresContent content = ShippedContent.Value;
        Assert.All(Arcs.All, arc => Assert.Contains(AresContent.ArcFile(arc), AresContent.FileNames));
        Assert.Equal("arcs/wasp.json", AresContent.ArcFile(Arcs.Wasp));
        // Each either flies and shoots, burns or calls others in, rolls and rams, blows itself up or burns, stands and shoots
        // or shells the ground, or crawls and pounces, or hovers and throws shrapnel or shoots. The Vaporizer flies and has lasers only. The Turbine
        // floats, lands and lays mines; the Reclaimer floats, lands and docks at a ship. The Leaper walks, jumps and lets out shockwaves, and the Bastion, the Bombardier, the Bully, the Queen and
        // the Matriarch walk and shoot.
        Assert.Equal(Arcs.All, content.ArcProfiles.Keys);
        Assert.Equal([Arcs.Wasp, Arcs.Hornet, Arcs.Firefly, Arcs.Rocketeer, Arcs.Snitch, Arcs.Spotter, Arcs.Vaporizer], With(arc => arc.Flight));
        Assert.Equal([Arcs.Wasp, Arcs.Hornet, Arcs.Rocketeer, Arcs.Turret, Arcs.Sentinel, Arcs.Skulker, Arcs.Bastion, Arcs.Bombardier, Arcs.Queen, Arcs.Bully, Arcs.Matriarch, Arcs.Vaporizer],
            With(arc => arc.Shooting));
        Assert.Equal([Arcs.Firefly, Arcs.Fireball], With(arc => arc.Flame));
        Assert.Equal([Arcs.Snitch, Arcs.Spotter], With(arc => arc.Reinforcement));
        Assert.Equal([Arcs.Pop, Arcs.Turret, Arcs.Sentinel, Arcs.Fireball, Arcs.Tick, Arcs.Comet, Arcs.Surveyor, Arcs.Shredder, Arcs.Skulker, Arcs.Leaper, Arcs.Bastion,
                Arcs.Bombardier, Arcs.Queen, Arcs.Bully, Arcs.Matriarch, Arcs.FrigateCannon, Arcs.Turbine, Arcs.Reclaimer],
            With(arc => arc.Flight is null ? arc.Movement : null));
        Assert.Equal([Arcs.Turbine, Arcs.Reclaimer], With(arc => arc.Movement as ArcFloatingProfile));
        Assert.Equal([Arcs.Reclaimer], With(arc => (arc.Movement as ArcFloatingProfile)?.Ferry));
        Assert.Equal([Arcs.Turbine, Arcs.Reclaimer], With(arc => arc.Hazards));
        Assert.Equal([Arcs.Turbine], With(arc => arc.Hazards?.Strike));
        Assert.Equal([Arcs.FrigateCannon], With(arc => arc.Barrage));
        Assert.Equal([Arcs.Bombardier, Arcs.Matriarch], With(arc => arc.Backup));
        Assert.Equal([Arcs.Tick], With(arc => arc.Pounce));
        Assert.Equal([Arcs.Shredder], With(arc => arc.Shrapnel));
        Assert.Equal([Arcs.Bully], With(arc => arc.Shotgun));
        Assert.Equal([Arcs.Queen, Arcs.Matriarch], With(arc => arc.Stomp));
        Assert.Equal([Arcs.Skulker, Arcs.Bastion, Arcs.Bombardier, Arcs.Bully], With(arc => arc.ThrowOff));
        Assert.Equal([Arcs.Queen, Arcs.Vaporizer], With(arc => arc.Lasers));
        Assert.Equal([Arcs.Vaporizer], With(arc => arc.Lasers?.DeadEye));
        Assert.Equal([Arcs.Matriarch], With(arc => arc.Shield));
        Assert.Equal([Arcs.Vaporizer, Arcs.Reclaimer], With(arc => arc.ReactiveShield));

        Assert.Equal([Arcs.Bastion, Arcs.Bombardier, Arcs.Queen, Arcs.Bully, Arcs.Matriarch], With(arc => arc.Staggers.Count > 0 ? arc : null));

        // The Queen and the Matriarch hurt players with their feet instead.
        Assert.Equal(With(arc => arc.Movement as ArcWalkingProfile).Except([Arcs.Queen, Arcs.Matriarch]), With(arc => arc.BodyHits));
        Assert.Equal([Arcs.Comet, Arcs.Surveyor, Arcs.Bully], With(arc => arc.Ram));
        Assert.Equal([Arcs.Pop, Arcs.Comet], With(arc => arc.SelfDestruct));
        return;

        IEnumerable<ArcClass> With(Func<ArcProfile, object?> part) => content.ArcProfiles.Where(pair => part(pair.Value) is not null).Select(pair => pair.Key);
    }

    [Theory]
    [InlineData("\"triggerDistance\": 200", "\"triggerDistance\": -1", "triggerDistance")]
    [InlineData("\"bodyRadius\": 28.5", "\"bodyRadius\": 0", "pop rolling")]
    [InlineData("\"rolling\": {", "\"tumbling\": {", "tumbling")]
    [InlineData("\"flipAngle\": 100", "\"flipAngle\": 30", "flipAngle")]
    [InlineData("\"tipSeconds\": 0.12", "\"tipSeconds\": 0", "pop rolling")]
    [InlineData("\"swaySeconds\": 0.9", "\"swaySeconds\": 0.1", "swaySeconds")]
    [InlineData("\"looseLean\": 12", "\"looseLean\": 60", "looseLean")]
    [InlineData("\"stopDamping\": 7.6", "\"stopDamping\": 0", "stopDamping")]
    [InlineData("\"friction\": 0.9", "\"friction\": -1", "friction")]
    [InlineData("\"spotTurnAngle\": 45", "\"spotTurnAngle\": 150", "spotTurnAngle")]
    [InlineData("\"upSpeed\": 350", "\"upSpeed\": 0", "upSpeed")]
    public void A_rolling_arc_out_of_range_or_misspelled_is_refused(string shipped, string replacement, string named)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Pop));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Contains(named, Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{ \"radius\": 10, \"bounciness\": 0.3, \"friction\": 0.4 }", null)]
    [InlineData("{ \"radius\": 0, \"bounciness\": 0.3, \"friction\": 0.4 }", "radius")]
    [InlineData("{ \"radius\": 10, \"bounciness\": 1.3, \"friction\": 0.4 }", "bounciness")]
    [InlineData("{ \"radius\": 10, \"bounciness\": 0.3, \"friction\": -1 }", "friction")]
    public void Shooting_may_tell_how_grenades_bounce(string grenades, string? refused)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Wasp));
        string text = File.ReadAllText(path);
        const string Shooting = "\"shooting\": {";
        Assert.Contains(Shooting, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(Shooting, $"{Shooting} \"grenades\": {grenades},", StringComparison.Ordinal));
        if (refused is null)
        {
            Assert.Equal(new ArcGrenadeProfile(10, 0.3, 0.4), AresContent.Load(_directory).ArcProfiles[Arcs.Wasp].Shooting!.Grenades);
            return;
        }

        string message = Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message;
        Assert.Contains("shooting.grenades", message, StringComparison.Ordinal);
        Assert.Contains(refused, message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"ballRadius\": 25", "\"ballRadius\": 0", "ballRadius")]
    [InlineData("\"max\": 60 }", "\"max\": 95 }", "pitchDegrees")]
    [InlineData("\"bounciness\": 0.2", "\"bounciness\": 1.2", "bounciness")]
    public void A_ground_fire_out_of_range_is_refused(string shipped, string replacement, string named)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Fireball));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        string message = Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message;
        Assert.Contains("fireball: flame.groundFire", message, StringComparison.Ordinal);
        Assert.Contains(named, message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"maxDistance\": 1800", "\"maxDistance\": 400", "comet ram")]
    [InlineData("\"speed\": 1400", "\"speed\": 0", "comet ram")]
    [InlineData("\"ram\": {", "\"charge\": {", "charge")]
    public void An_arc_that_charges_out_of_range_or_misspelled_is_refused(string shipped, string replacement, string named)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Comet));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Contains(named, Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"openSeconds\": 10", "\"openSeconds\": 14", "surveyor roam")]
    [InlineData("\"openSeconds\": 10", "\"openSeconds\": -1", "surveyor roam")]
    [InlineData("\"awayDistance\": 2000", "\"awayDistance\": 3600", "surveyor ram")]
    [InlineData("\"watchesFirst\": true", "\"watches\": true", "watches")]
    public void An_arc_that_opens_and_keeps_away_out_of_range_or_misspelled_is_refused(string shipped, string replacement, string named)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Surveyor));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Contains(named, Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"gunHeight\": 78", "\"gunHeight\": -1", "turret standing")]
    [InlineData("\"idle\": 10,", "\"idle\": 0,", "turret standing")]
    [InlineData("\"angle\": 5", "\"angle\": 0", "turret standing")]
    [InlineData("\"turnRates\": {", "\"turnRate\": {", "turnRate")]
    public void A_standing_arc_out_of_range_or_misspelled_is_refused(string shipped, string replacement, string named)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Turret));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Contains(named, Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [RealDataFact]
    public void Every_shipped_spawner_of_a_standing_arc_has_posts_with_guard_points()
    {
        IReadOnlyDictionary<string, IReadOnlyList<ArcSpawner>> maps = ShippedContent.Value.ArcSpawners(RealGameData.Data);
        Assert.Equal(29, maps[GameNames.Maps.Dam].Count(spawner => spawner.Posts.Count > 0));
        Assert.All(maps.Values.SelectMany(spawners => spawners), spawner =>
        {
            // The Frigate's own spawners never spawn anything by themselves.
            bool stands = ShippedContent.Value.ArcPopulation.Profiles[spawner.Class] is not null
                && (spawner.EnemyTypes.Contains(Arcs.Turret.EnemyType) || spawner.EnemyTypes.Contains(Arcs.Sentinel.EnemyType));
            Assert.True(!stands || spawner.Posts.Count > 0, $"spawner {spawner.Id} has no posts");
            Assert.All(spawner.Posts, post => Assert.NotEmpty(post.GuardPoints));
        });
    }

    [RealDataTheory]
    [InlineData("\"location\": [451986.8, 556215.3, -38726.5]", "\"location\": [451986.8, 556215.3]")]
    [InlineData("\"rotation\": [-14.03, -159.09, -147.6]", "\"rotation\": []")]
    public void A_post_without_three_numbers_is_refused(string shipped, string replacement)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcSpawnersFile(GameNames.Maps.Dam));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory).ArcSpawners(RealGameData.Data));
        Assert.Contains("posts", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"height\": 145", "\"height\": 0", "leaper walking")]
    [InlineData("\"phase\": 0.05", "\"phase\": 1", "walking.stance")]
    [InlineData("LowerLeg_L_02", "LowerLeg_L_01", "walking.stance")]
    [InlineData("\"standing\": 0.5", "\"standing\": 1", "walking.strides")]
    [InlineData("\"speed\": 800, \"seconds\"", "\"speed\": 200, \"seconds\"", "walking.strides")]
    [InlineData("\"slope\": -35", "\"slope\": 5", "walking.climbs")]
    [InlineData("\"share\": 0.79", "\"share\": -0.79", "walking.climbs")]
    [InlineData("\"height\": 0.42", "\"height\": 0", "walking.limps")]
    [InlineData("\"height\": 145", "\"height\": 145, \"rise\": -1", "rise and lean")]
    [InlineData("\"lean\": 0.06", "\"lean\": 0.7", "rise and lean")]
    [InlineData("\"maxDistance\": 400", "\"maxDistance\": 0", "leaper shockwaves")]
    [InlineData("\"minDistance\": 600", "\"minDistance\": 3400", "leaper jump")]
    [InlineData("\"gapDetour\": 1.3", "\"gapDetour\": 0.9", "leaper jump")]
    [InlineData("\"windUpExtraSeconds\": 0.3", "\"windUpExtraSeconds\": -0.3", "leaper shockwaves")]
    [InlineData("\"windDownExtraSeconds\": 0.68", "\"windDownExtraSeconds\": -0.68", "leaper jump")]
    [InlineData("\"stuck\": {", "\"trapped\": {", "trapped")]
    [InlineData("\"walking\": {", "\"strolling\": {", "strolling")]
    public void A_walker_out_of_range_or_misspelled_is_refused(string shipped, string replacement, string named)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Leaper));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Contains(named, Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("bombardier", "\"mostThreat\": 1", "\"mostThreat\": -1")]
    [InlineData("bombardier", "\"windUpSeconds\": 2,", "\"windUpSeconds\": 0,")]
    [InlineData("bombardier", "\"arrival\": {", "\"arrivals\": {")]
    [InlineData("bombardier", "\"spotters\": {", "\"wasps\": {")]
    [InlineData("bombardier", "\"awareness\": 206\n", "\"awareness\": 206, \"groups\": []\n")]
    [InlineData("matriarch", "\"farDistance\": 15000,", "")]
    [InlineData("matriarch", "\"towardTarget\": 5000", "\"towardTarget\": -5000")]
    [InlineData("matriarch", "\"closeRange\": {", "\"longRange\": {")]
    [InlineData("matriarch", "\"firstSeconds\": 10,", "\"firstSeconds\": -10,")]
    [InlineData("matriarch", "\"bastion\": 1, \"tick\": 6", "\"bastion\": 1, \"tock\": 6")]
    public void Calls_for_backup_out_of_range_or_misspelled_are_refused(string arc, string shipped, string replacement)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Find(arc)!));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
    }

    [Fact]
    public void A_call_for_backup_that_is_null_is_refused()
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Matriarch));
        string text = File.ReadAllText(path);
        int calls = text.IndexOf("\"calls\": {", StringComparison.Ordinal);
        int next = text.IndexOf("  \"awareness\": {", calls, StringComparison.Ordinal);
        File.WriteAllText(path, $"{text[..calls]}\"calls\": {{ \"mobility\": null }} }},\n{text[next..]}");
        Assert.Contains("matriarch backup", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"bone\": \"Head_01\"", "\"bone\": \"\"")]
    [InlineData("\"turnRate\": 130,", "\"turnRate\": 0,")]
    [InlineData("\"gunTilt\": 45,", "\"gunTilt\": 91,")]
    public void A_head_without_a_bone_or_that_never_turns_is_refused(string shipped, string replacement)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Bastion));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Contains("bastion walking.head", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"minDistance\": 900,", "\"minDistance\": 0,", "bully walking.maneuvers:")]
    [InlineData("\"maxDistance\": 2000,", "\"maxDistance\": 1500,", "bully walking.maneuvers:")]
    [InlineData("\"nearTarget\": 1 }", "\"nearTarget\": -1 }", "bully walking.maneuvers:")]
    [InlineData("\"targetHeights\": [90, 150]", "\"targetHeights\": []", "walking.maneuvers.targetHeights")]
    [InlineData("\"weights\": { \"inSight\": 5, \"aside\": 1.6, \"nearTarget\": 1 },", "", "weights")]
    [InlineData("\"within\": 4000, \"ahead\": 4000, \"minDistance\": 2000", "\"within\": 4000, \"ahead\": 4000, \"minDistance\": 3000", "walking.maneuvers.retreat")]
    [InlineData("\"within\": 10000, \"seconds\": 4", "\"within\": 10000, \"seconds\": 0", "walking.maneuvers.pause")]
    public void Maneuvers_out_of_range_are_refused(string shipped, string replacement, string named)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Bully));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Contains(named, Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"coneAngle\": 23", "\"coneAngle\": 90", "snitch scan")]
    [InlineData("\"repeatSeconds\": { \"min\": 5.9, \"max\": 6.9 }", "\"repeatSeconds\": { \"min\": 5.9, \"max\": 1 }", "snitch alert")]
    [InlineData("\"callsPerArc\": 1", "\"callsPerArc\": -1", "snitch call")]
    [InlineData("\"hornet\": 1", "\"toaster\": 1", "toaster")]
    [InlineData("\"wasp\": 2", "\"wasp\": 0", "snitch arrival")]
    [InlineData("\"height\": 25000", "\"height\": 0", "snitch leave")]
    [InlineData("\"hoverSpeed\": \"veryFast\"", "\"hoverSpeed\": \"warp\"", "snitch leave")]
    [InlineData("\"reinforcement\": {", "\"helpers\": {", "helpers")]
    public void A_caller_out_of_range_or_misspelled_is_refused(string shipped, string replacement, string named)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Snitch));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Contains(named, Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"speed\": 0.69", "\"speed\": 1.2")]
    [InlineData("\"turnRate\": 0.6", "\"turnRate\": -0.1")]
    [InlineData("\"hovers\": true", "\"hovers\": false")]
    public void Broken_thrusters_that_do_not_slow_a_hovering_arc_are_refused(string shipped, string replacement)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Skulker));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Contains("brokenThrusterMultipliers", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("shredder", "\"slowest\": 5", "\"slowest\": 46")]
    [InlineData("shredder", "\"fastest\": 12", "\"fastest\": -1")]
    [InlineData("shredder", "\"settleSeconds\": 0.8", "\"settleSeconds\": 0")]
    [InlineData("skulker", "\"tilt\": {", "\"lean\": { \"slowest\": 5, \"fastest\": 12, \"settleSeconds\": 0.8, \"rate\": 34.4 }, \"tilt\": {")]
    public void A_lean_out_of_range_or_with_a_tilt_is_refused(string arc, string shipped, string replacement)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Find(arc)!));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Contains("lean needs", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"leastScore\": 0.05", "\"leastScore\": 0")]
    [InlineData("\"combatSeconds\": 4", "\"combatSeconds\": -4")]
    [InlineData("\"aimDegrees\": 45", "\"aimDegrees\": 181")]
    [InlineData("\"spreadDegrees\": 1.5", "\"spreadDegrees\": 46")]
    [InlineData("\"maxUpAngle\": 32", "\"maxUpAngle\": 0")]
    [InlineData("\"capability\": 5", "\"capability\": 3")]
    [InlineData("\"capability\": 5", "\"capability\": 1")]
    [InlineData("{ \"distance\": 6000, \"score\": 1 }", "{ \"distance\": 6000, \"score\": 1.1 }")]
    [InlineData("{ \"distance\": 6000, \"score\": 1 }", "{ \"distance\": 24000, \"score\": 1 }")]
    public void Lasers_out_of_range_are_refused(string shipped, string replacement)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Queen));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Contains("queen lasers", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"seconds\": 20", "\"seconds\": 0")]
    [InlineData("\"radius\": 4000", "\"radius\": 0")]
    [InlineData("\"combatSeconds\": 8", "\"combatSeconds\": -1")]
    public void A_shield_out_of_range_is_refused(string shipped, string replacement)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Matriarch));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Contains("matriarch shield", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3000, 0.5)]
    [InlineData(6000, 1)]
    [InlineData(14500, 0.5)]
    [InlineData(30000, 0)]
    public void The_score_of_a_laser_goes_straight_from_one_distance_to_the_next(double distance, double score)
    {
        ArcLaserProfile lasers = ShippedContent.Value.ArcProfiles[Arcs.Queen].Lasers!;
        Assert.Equal(QueenLasers.All.Select(laser => (int)laser.CapabilityId), lasers.Choices.Select(choice => choice.CapabilityId));
        Assert.Equal(score, ArcAttackScore.At(lasers.Choices[0].Scores, distance), 9);
    }

    [Theory]
    [InlineData("\"right\": -4", "\"right\": 4")]
    [InlineData("\"ahead\": -41, \"right\": 41", "\"ahead\": 41, \"right\": 41")]
    [InlineData("\"settleSeconds\": 0.1", "\"settleSeconds\": 0")]
    [InlineData("[1.8, 20, 20]", "[1.8, 50]")]
    [InlineData("\"groundedHeight\": -3", "\"groundedHeight\": 21")]
    public void A_tilt_that_does_not_fit_the_arc_is_refused(string shipped, string replacement)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Skulker));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Contains("skulker tilt", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("bully", "\"onTopSeconds\": 120", "\"onTopSeconds\": 0")]
    [InlineData("bully", "\"onTopDamage\": 80", "\"onTopDamage\": -1")]
    [InlineData("bully", "\"windDownSeconds\": 2", "\"windDownSeconds\": -2")]
    [InlineData("bully", "\"push\": \"heavy\"", "\"push\": \"none\"")]
    [InlineData("bully", "\"push\": \"heavy\"", "\"push\": \"hard\"")]
    [InlineData("bully", "\"push\": \"heavy\"", "\"combatOnly\": false")]
    [InlineData("skulker", "\"push\": \"heavy\"", "\"shake\": { \"delaySeconds\": 0.5, \"seconds\": 2, \"degrees\": 25, \"throwSpeed\": 500, \"throwRise\": 500 }")]
    [InlineData("bastion", "\"reach\": 300", "\"reach\": 300, \"push\": \"heavy\"")]
    [InlineData("bastion", "\"degrees\": 25", "\"degrees\": 91")]
    [InlineData("bastion", "\"throwSpeed\": 500", "\"throwSpeed\": 0")]
    [InlineData("bastion", "\"throwSpeed\": 500", "\"throwSpeed\": 2499")]
    [InlineData("bastion", "\"head\": { \"bone\": \"Head_01\", \"turnRate\": 130, \"gunTilt\": 45, \"slumpDegrees\": 20 }", "\"head\": null")]
    public void Throwing_players_off_out_of_range_is_refused(string arc, string shipped, string replacement)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Find(arc)!));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Contains($"{arc} throwOff", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"bodyRadius\": 400", "\"bodyRadius\": 0", "floating")]
    [InlineData("\"stiffness\": 50", "\"stiffness\": -1", "floating")]
    [InlineData("\"waitSeconds\": 3", "\"waitSeconds\": -3", "floating")]
    [InlineData("\"upShare\": 0.85", "\"upShare\": 1.5", "floating")]
    [InlineData("\"maxHeight\": 3000", "\"maxHeight\": 1000", "floating")]
    [InlineData("{ \"seconds\": 1.6667, \"value\": -0.1609", "{ \"seconds\": 4, \"value\": -0.1609", "floating: landing.curve")]
    [InlineData("\"value\": 2.6343", "\"value\": 1e999", "floating: takeoff.curve")]
    [InlineData("\"avoidDistance\": 1400", "\"avoidDistance\": 0", "hazards")]
    [InlineData("\"awareness\": 53\n    },\n    \"bulletEffectRange\"", "\"awareness\": -1\n    },\n    \"bulletEffectRange\"", "hazards")]
    public void Floating_and_hazards_out_of_range_are_refused(string shipped, string replacement, string block) => Refused(Arcs.Turbine, shipped, replacement, block);

    [Theory]
    [InlineData("\"middleHeight\": 150", "\"middleHeight\": 1e999", "floating")]
    [InlineData("\"settleSeconds\": 0", "\"settleSeconds\": 2", "floating")]
    [InlineData("\"approachSeconds\": 1.5", "\"approachSeconds\": 0", "floating.ferry")]
    [InlineData("\"settledDistance\": 30", "\"settledDistance\": 0", "floating.ferry")]
    [InlineData("\"everySeconds\": 30", "\"everySeconds\": 0", "floating.ferry")]
    [InlineData("\"fromPlayers\": 7500", "\"fromPlayers\": -1", "floating.ferry")]
    [InlineData("\"shipFull\": 5", "\"shipFull\": 3", "floating.ferry: shipFull must be more than shipCrowd")]
    [InlineData("\"ferry\": {", "\"ferry\": null, \"comment\": {", "")]
    [InlineData("\"throw\": {", "\"thrown\": {", "")]
    public void What_a_ferry_cannot_have_is_refused(string shipped, string replacement, string block) => Refused(Arcs.Reclaimer, shipped, replacement, block);

    private void Refused(ArcClass arc, string shipped, string replacement, string block)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(arc));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Contains($"{arc.Name} {block}".TrimEnd(), Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"recoilSpeed\": 30", "\"recoilSpeed\": -1", "lasers")]
    [InlineData("\"startSeconds\": 1.9", "\"startSeconds\": -1", "lasers")]
    [InlineData("\"againSeconds\": 1,\n      \"scores\"", "\"againSeconds\": -1,\n      \"scores\"", "lasers")]
    [InlineData("\"distance\": 1000, \"score\": 0.5", "\"distance\": 1000, \"score\": 1.5", "lasers")]
    [InlineData("\"leastScore\": 0.4 }", "\"leastScore\": 0 }", "lasers")]
    [InlineData("\"leastScore\": 0.4\n", "\"leastScore\": 2\n", "lasers")]
    [InlineData("\"leastHits\": 10", "\"leastHits\": 21", "reactiveShield")]
    [InlineData("\"refillSeconds\": 2", "\"refillSeconds\": 0", "reactiveShield")]
    [InlineData("\"mostSeconds\": 10.5", "\"mostSeconds\": 6", "reactiveShield")]
    [InlineData("\"damageShare\": 0.08", "\"damageShare\": 1.1", "reactiveShield")]
    [InlineData("\"objectSpeed\": 100", "\"objectSpeed\": -1", "reactiveShield")]
    public void Lasers_and_a_shield_out_of_range_are_refused(string shipped, string replacement, string block)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Vaporizer));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Contains($"vaporizer {block}", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"partTags\": [\"Part.Decorator.ID.Joint\"], \"seconds\": 6", "\"partTags\": [], \"seconds\": 6", "staggers")]
    [InlineData("\"partTags\": [\"Part.Decorator.ID.Joint\"], \"seconds\": 6", "\"partTags\": [\" \"], \"seconds\": 6", "staggers")]
    [InlineData("\"partTags\": [\"Part.Decorator.ID.Joint\"], \"seconds\": 6", "\"partTags\": [\"Part.Decorator.ID.Joint\"], \"seconds\": 0", "staggers")]
    [InlineData("\"slumpDegrees\": 20", "\"slumpDegrees\": 91", "walking.head")]
    public void Staggering_out_of_range_is_refused(string shipped, string replacement, string block)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Bastion));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, replacement, StringComparison.Ordinal));
        Assert.Contains($"bastion {block}", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tick", null, "bully", "throwOff", "has throwOff, but it throws no one off")]
    [InlineData("pop", "selfDestruct", null, null, "needs shooting, flame, ram, selfDestruct, reinforcement, pounce, shrapnel, shockwaves, jump, stomp, trample or barrage")]
    [InlineData("pop", null, "frigatecannon", "barrage", "has barrage, which needs standing")]
    [InlineData("turret", null, "frigatecannon", "barrage", "goes with no shooting")]
    [InlineData("turret", "shooting", "frigatecannon", "barrage", "has barrage, but is no ARC with one")]
    [InlineData("pop", "rolling", null, null, "needs exactly one of movement, rolling, standing, crawling, walking and floating")]
    [InlineData("pop", null, "wasp", "movement", "needs exactly one of movement, rolling, standing, crawling, walking and floating")]
    [InlineData("pop", null, "turbine", "hazards", "has one of floating and hazards, which need each other")]
    [InlineData("turbine", "hazards", null, null, "has one of floating and hazards, which need each other")]
    [InlineData("turbine", null, "wasp", "shooting", "has floating, which goes with no weapon but hazards")]
    [InlineData("turbine", null, "tick", "pounce", "has pounce, which needs crawling")]
    [InlineData("turbine", null, "queen", "lasers", "needs shooting, flame, ram")]
    [InlineData("tick", "pounce", null, null, "needs shooting, flame, ram, selfDestruct, reinforcement, pounce, shrapnel, shockwaves, jump, stomp, trample or barrage")]
    [InlineData("pop", null, "tick", "pounce", "has pounce, which needs crawling")]
    [InlineData("pop", null, "shredder", "shrapnel", "has shrapnel, which needs crawling")]
    [InlineData("tick", null, "shredder", "shrapnel", "both pounce and shrapnel")]
    [InlineData("tick", null, "leaper", "jump", "has jump, which needs walking")]
    [InlineData("tick", null, "queen", "trample", "has trample, which needs walking")]
    [InlineData("leaper", null, "queen", "trample", "has walking with trained, which goes with neither stomp nor trample")]
    [InlineData("tick", null, "queen", "staggers", "has staggers, which need walking")]
    [InlineData("tick", null, "matriarch", "stomp", "has stomp, which needs walking")]
    [InlineData("tick", null, "pop", "selfDestruct", "goes with no weapon but pounce")]
    [InlineData("tick", null, "queen", "lasers", "has lasers, which need shooting, and movement or walking with a head")]
    [InlineData("rocketeer", null, "vaporizer", "reactiveShield", "has reactiveShield, but is no ARC with one")]
    [InlineData("queen", null, "matriarch", "shield", "has shield, but is no ARC with one")]
    [InlineData("shredder", null, "skulker", "shooting", "needs a skirmish")]
    [InlineData("skulker", "shooting", "tick", "pounce", "a skirmish, which needs shooting")]
    [InlineData("skulker", null, "shredder", "shrapnel", "shooting and another weapon")]
    [InlineData("wasp", null, "firefly", "flame", "both shooting and flame")]
    [InlineData("wasp", null, "snitch", "reinforcement", "goes with no weapon")]
    [InlineData("spotter", null, "snitch", "reinforcement", "calls no other ARCs in")]
    [InlineData("snitch", null, "spotter", "reinforcement", "needs call and arrival")]
    [InlineData("wasp", null, "pop", "selfDestruct", "a leap, which needs rolling")]
    [InlineData("pop", null, "turret", "standing", "needs exactly one of movement, rolling, standing, crawling, walking and floating")]
    public void Sections_that_do_not_go_together_are_refused(string arc, string? without, string? from, string? section, string problem)
    {
        ShippedContent.CopyTo(_directory);
        JsonObject document = Read(arc);
        if (without is not null)
        {
            Assert.True(document.Remove(without));
        }

        if (from is not null && section is not null)
        {
            document[section] = Read(from)[section]!.DeepClone();
        }

        File.WriteAllText(Path.Combine(_directory, AresContent.ArcsFolder, $"{arc}.json"), document.ToJsonString());
        Assert.Contains($"{arc} ", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        Assert.Contains(problem, Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        return;

        JsonObject Read(string name) => JsonNode.Parse(File.ReadAllText(Path.Combine(_directory, AresContent.ArcsFolder, $"{name}.json")))!.AsObject();
    }

    [Fact]
    public void A_rolling_arc_can_carry_a_flamethrower()
    {
        ShippedContent.CopyTo(_directory);
        string pop = Path.Combine(_directory, AresContent.ArcFile(Arcs.Pop));
        JsonObject document = JsonNode.Parse(File.ReadAllText(pop))!.AsObject();
        document["flame"] = JsonNode.Parse(File.ReadAllText(Path.Combine(_directory, AresContent.ArcFile(Arcs.Firefly))))!["flame"]!.DeepClone();
        File.WriteAllText(pop, document.ToJsonString());
        Assert.NotNull(AresContent.Load(_directory).ArcProfiles[Arcs.Pop].Flame);
    }

    [Fact]
    public void A_file_for_an_unknown_arc_and_a_missing_one_are_refused()
    {
        ShippedContent.CopyTo(_directory);
        string wasp = Path.Combine(_directory, AresContent.ArcFile(Arcs.Wasp));
        string unknown = Path.Combine(_directory, AresContent.ArcsFolder, "toaster.json");
        File.Copy(wasp, unknown);
        Assert.Contains("toaster", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.Delete(unknown);
        Assert.Equal(Arcs.All, AresContent.Load(_directory).ArcProfiles.Keys);
        File.WriteAllText(wasp, "{}");
        Assert.Contains("wasp", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_shipped_hornet_loads_with_its_own_flight()
    {
        ArcMovementProfile hornet = ShippedContent.Value.ArcProfiles[Arcs.Hornet].Flight!;
        Assert.Equal((156.3, 15.0, 65.0), (hornet.Physics.Mass, hornet.MaxBank, hornet.BodyRadius));
        Assert.Equal((1200, 540, 1080), (hornet.Engagement.StandOffDistance, hornet.Engagement.MinDashSpeed, hornet.Engagement.MaxDashSpeed));
        Assert.Equal((true, 45.0), (hornet.Engagement.StopToShoot, hornet.Engagement.ShotMoveAngle));
        ArcShootingProfile gun = ShippedContent.Value.ArcProfiles[Arcs.Hornet].Shooting!;
        Assert.Equal((2000.0, 3.1, false), (gun.MaxDistance, gun.ReengageSeconds, gun.TrackInBurst));
    }

    [Fact]
    public void Only_an_arc_with_a_combat_sight_range_draws_another_cone_in_combat()
    {
        ArcAwarenessProfile rocketeer = ShippedContent.Value.ArcProfiles[Arcs.Rocketeer].Awareness;
        Assert.Equal((1818, 1818, 3030),
            (rocketeer.DrawnSightRange(ArcAiState.Idle), rocketeer.DrawnSightRange(ArcAiState.Alert), rocketeer.DrawnSightRange(ArcAiState.Combat)));
        ArcAwarenessProfile wasp = ShippedContent.Value.ArcProfiles[Arcs.Wasp].Awareness;
        Assert.Equal((1529, 1529), (wasp.DrawnSightRange(ArcAiState.Idle), wasp.DrawnSightRange(ArcAiState.Combat)));
    }

    [Fact]
    public void A_movement_profile_out_of_range_is_refused()
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Wasp));
        string text = File.ReadAllText(path);
        File.WriteAllText(path, text.Replace("\"turnBackChance\": 0.15", "\"turnBackChance\": 1.5", StringComparison.Ordinal));
        Assert.Contains("turnBackChance", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_shipped_wasp_physics_and_bullet_impacts_load()
    {
        ArcPhysicsProfile physics = ShippedContent.Value.ArcProfiles[Arcs.Wasp].Flight!.Physics;
        Assert.Equal((123.3, new Vector3D(190800, 222700, 357600), 1.0, 4.0), (physics.Mass, physics.Inertia, physics.LinearDamping, physics.AngularDamping));
        Assert.Equal(4, physics.Thrusters.Count);
        Assert.Equal(5, physics.Speeds.Count);
        Assert.Equal(new ArcHoverSpeedProfile(25, 3, 1000), physics.RecoverySpeed);
        Assert.Equal((true, 4.0, 200.0), (physics.RecoveryPush, physics.ThrusterResponse, physics.MinLookAhead));
        Assert.Equal(3.2, physics.HitMultipliers[ForceMagnitude.Medium]);
        // A medium hit: 160000 x 3.2 as an impulse.
        Assert.Equal(512000, physics.HitImpulse(ForceMagnitude.Medium), 1e-6);
        Assert.Equal(0, physics.HitImpulse(ForceMagnitude.None));
        Assert.Equal([4, 2, 2, 1, 1], ForceMagnitudes.Fixed.Select(magnitude => physics.HitsPerSecond[magnitude]));

        Assert.Contains(AresContent.BulletImpactsFile, AresContent.FileNames);
        BulletImpacts impacts = ShippedContent.Value.BulletImpacts;
        Assert.Equal(ForceMagnitude.Small, impacts.Of(GameNames.Items.FerroI));
        Assert.Equal((ForceMagnitude.VerySmall, ForceMagnitude.VerySmall), (impacts.Of("DA_Item_NoSuchGun"), impacts.Of(null)));
        // A variant pushes like the firearm it is made from.
        Assert.Equal((ForceMagnitude.Medium, ForceMagnitude.None), (impacts.Of("DA_Item_HandCannon_SingleAction_01_XRounds"), impacts.Of("DA_Item_Special_BeamRifle_01_RampingDamage_BiggerMag")));
    }

    [Fact]
    public void Physics_or_bullet_impacts_out_of_range_are_refused()
    {
        ShippedContent.CopyTo(_directory);
        string movement = Path.Combine(_directory, AresContent.ArcFile(Arcs.Wasp));
        string text = File.ReadAllText(movement);
        File.WriteAllText(movement, text.Replace("\"recoverySpeed\": \"normal\"", "\"recoverySpeed\": \"ludicrous\"", StringComparison.Ordinal));
        Assert.Contains("recoverySpeed", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(movement, text.Replace("\"mass\": 123.3", "\"mass\": -1", StringComparison.Ordinal));
        Assert.Contains("mass", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(movement, text.Replace("\"thrusters\": [", "\"thrusters\": [[1, 2],", StringComparison.Ordinal));
        Assert.Contains("thruster", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(movement, text.Replace("\"thrusterResponse\": 4", "\"thrusterResponse\": 0", StringComparison.Ordinal));
        Assert.Contains("responses", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(movement, text);

        string impacts = Path.Combine(_directory, AresContent.BulletImpactsFile);
        File.WriteAllText(impacts, File.ReadAllText(impacts).Replace("\"default\": \"verySmall\"", "\"default\": \"enormous\"", StringComparison.Ordinal));
        Assert.Contains("enormous", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_shipped_flying_arc_has_the_corners_it_lies_on()
    {
        IEnumerable<ArcMovementProfile> flights = ShippedContent.Value.ArcProfiles.Values.Select(profile => profile.Flight).OfType<ArcMovementProfile>();
        Assert.All(flights, flight => Assert.NotEmpty(flight.Physics.Corners));
    }

    [Theory]
    [InlineData("corners", "[[1, 2]]")]
    [InlineData("corners", "[[10, 10, 10], [-10, -10, 10]]")]
    [InlineData("wreckCorners", "[[1, 2]]")]
    [InlineData("wreckCorners", "[[10, 10, 10], [-10, -10, 10]]")]
    public void Corners_that_are_no_body_are_refused(string field, string corners)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Wasp));
        JsonNode document = JsonNode.Parse(File.ReadAllText(path))!;
        document["movement"]!["physics"]![field] = JsonNode.Parse(corners);
        File.WriteAllText(path, document.ToJsonString());

        Assert.Contains($"{field} must be points", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_shipped_wasp_contact_loads_and_one_left_out_takes_the_body_radius()
    {
        ArcMovementProfile wasp = ShippedContent.Value.ArcProfiles[Arcs.Wasp].Flight!;
        Assert.Equal(new ArcContactProfile(80, 100, 400, 1.5, 0.42, 0.2, 200), wasp.Contact);

        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Wasp));
        JsonNode document = JsonNode.Parse(File.ReadAllText(path))!;
        Assert.True(document["movement"]!.AsObject().Remove("contact"));
        File.WriteAllText(path, document.ToJsonString());
        // The values it then takes are the shipped ones but for its size.
        Assert.Equal(wasp.Contact with { Radius = wasp.BodyRadius }, AresContent.Load(_directory).ArcProfiles[Arcs.Wasp].Flight!.Contact);
    }

    [Theory]
    [InlineData("\"radius\": 80", "\"radius\": 0")]
    [InlineData("\"avoidRadius\": 100", "\"avoidRadius\": -1")]
    [InlineData("\"avoidLookAhead\": 400", "\"avoidLookAhead\": -1")]
    [InlineData("\"upBias\": 0.42", "\"upBias\": 1.1")]
    [InlineData("\"avoidSeconds\": 1.5", "\"avoidSeconds\": 11")]
    [InlineData("\"bounciness\": 0.2", "\"bounciness\": 1.1")]
    [InlineData("\"knockSpeed\": 200", "\"knockSpeed\": 0")]
    public void A_contact_out_of_range_is_refused(string shipped, string wrong)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Wasp));
        string text = File.ReadAllText(path);
        Assert.Contains(shipped, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(shipped, wrong, StringComparison.Ordinal));
        Assert.Contains("wasp contact", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_shipped_wasp_engagement_loads()
    {
        ArcMovementProfile wasp = ShippedContent.Value.ArcProfiles[Arcs.Wasp].Flight!;
        ArcEngagementProfile engagement = wasp.Engagement;
        Assert.Equal((1500, 150, 200, 1000), (engagement.StandOffDistance, engagement.StandOffSpread, engagement.MinHeight, engagement.MaxHeight));
        Assert.Equal([0, 15, -15], engagement.ProbeAngles);
        Assert.Equal((wasp.Physics.Speeds[2], wasp.Physics.Speeds[3]), (wasp.Physics.Speeds[engagement.HoverSpeed], wasp.Physics.Speeds[engagement.TransitHoverSpeed]));
        Assert.Equal((1270, 460, 12000), (engagement.MaxDashSpeed, engagement.MaxClimbSpeed, engagement.LeashDistance));
        Assert.Equal((1000, 50, 0.3), (engagement.TransitSpeed, engagement.Clearance, engagement.ReactionSeconds));
        Assert.Equal([400, 700, 1100, 1600, 2200], engagement.VantageRadii);
        Assert.Equal([150, 300, 550, 900], engagement.VantageHeights);
        Assert.Equal(1.5, engagement.PursuitLeadSeconds);
        // The values for profiles made in code are the shipped ones.
        Assert.Equal(ArcEngagementProfile.Default with
        {
            ProbeAngles = engagement.ProbeAngles,
            VantageRadii = engagement.VantageRadii,
            VantageHeights = engagement.VantageHeights,
        }, engagement);
    }

    [Fact]
    public void An_engagement_out_of_range_is_refused()
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Wasp));
        string text = File.ReadAllText(path);
        File.WriteAllText(path, text.Replace("\"shotMoveAngle\": 0", "\"shotMoveAngle\": 181", StringComparison.Ordinal));
        Assert.Contains("shotMoveAngle", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"maxHeight\": 1000", "\"maxHeight\": 100", StringComparison.Ordinal));
        Assert.Contains("engagement", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"hoverSpeed\": \"normal\"", "\"hoverSpeed\": \"ludicrous\"", StringComparison.Ordinal));
        Assert.Contains("hoverSpeed", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"probeAngles\": [0, 15, -15]", "\"probeAngles\": []", StringComparison.Ordinal));
        Assert.Contains("probe angle", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"transitSpeed\": 1000", "\"transitSpeed\": 100", StringComparison.Ordinal));
        Assert.Contains("transitSpeed", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"vantageRadii\": [400, 700, 1100, 1600, 2200]", "\"vantageRadii\": []", StringComparison.Ordinal));
        Assert.Contains("vantageRadii", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"pursuitLeadSeconds\": 1.5", "\"pursuitLeadSeconds\": -1", StringComparison.Ordinal));
        Assert.Contains("pursuitLeadSeconds", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_shipped_wasp_awareness_loads()
    {
        ArcAwarenessProfile wasp = ShippedContent.Value.ArcProfiles[Arcs.Wasp].Awareness;
        Assert.Equal((1529, 80, 88, 96), (wasp.SightRange, wasp.SightHalfAngle(ArcAiState.Idle), wasp.SightHalfAngle(ArcAiState.Alert), wasp.SightHalfAngle(ArcAiState.Combat)));

        // Sight bands: 50 a second within the drawn cone's length, 25 to 25 m, 8 to 35 m, nothing beyond (an alert or
        // fighting Wasp keeps seeing its target to 45 m).
        ArcSightProfile sight = wasp.Sight;
        Assert.Equal((50.0, 25.0, 8.0, 0.0, 3500.0, 4500.0), (sight.Gain(1529), sight.Gain(1530), sight.Gain(3500), sight.Gain(3501), sight.MaxRange, sight.TrackRange));
        // Visibility: 0.85 still, 3 at 5.5 m/s and beyond; crouched still 0.6 of it; downed still unseen; a quarter of the way into the spawn fade-in, a sixteenth.
        ArcVisibilityProfile visibility = sight.Visibility;
        Assert.Equal((0.85, 3.0, 3.0), (visibility.Of(0, false, false, null), visibility.Of(550, false, false, null), visibility.Of(900, false, false, null)));
        Assert.Equal(0.85 * 0.6, visibility.Of(20, true, false, null), 1e-12);
        Assert.Equal((0.0, 0.85 / 16), (visibility.Of(0, false, true, null), visibility.Of(0, false, false, 11.25)));
        ArcHearingProfile hearing = wasp.Hearing;
        Assert.Equal((800.0, 1500.0, 2200.0, 3000.0), (hearing.CrouchWalkRange, hearing.WalkRange, hearing.RunRange, hearing.SprintRange));
        Assert.Equal((20000.0, 6000.0, 128.0), (hearing.GunshotRange, hearing.GunshotTargetRange, hearing.MaxAwareness));
        Assert.Equal((53.0, 10.0, 1.42), (wasp.Alertness.AlertAwareness, wasp.Alertness.HoldSeconds, wasp.Alertness.TargetStickiness));
        Assert.Equal((8000.0, 5.0), (wasp.GroupShare.Range, wasp.GroupShare.MaxAge));
        Assert.Equal((5000.0, 53.0, 53.0), (wasp.Distress.Range, wasp.Distress.Awareness, hearing.ShotAwareness));
        Assert.Equal((10000.0, 10000.0, 4300.0), (hearing.WorldNoises.Of(ArcWorldNoise.ElevatorCall), hearing.WorldNoises.Of(ArcWorldNoise.ElevatorDeparture),
            hearing.WorldNoises.Of(ArcWorldNoise.DoorBreach)));
    }

    [Fact]
    public void An_awareness_profile_out_of_range_is_refused()
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Wasp));
        string text = File.ReadAllText(path);
        File.WriteAllText(path, text.Replace("\"combat\": 96", "\"combat\": 200", StringComparison.Ordinal));
        Assert.Contains("half angle", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"within\": 3500", "\"within\": 1500", StringComparison.Ordinal));
        Assert.Contains("sight.gains", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"maxAwareness\": 128", "\"maxAwareness\": 300", StringComparison.Ordinal));
        Assert.Contains("maxAwareness", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"targetStickiness\": 1.42", "\"targetStickiness\": 0.5", StringComparison.Ordinal));
        Assert.Contains("targetStickiness", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"targetStickiness\": 1.42", "\"targetStickiness\": 1.42, \"downed\": { \"holdSeconds\": 5, \"decayPerSecond\": 50, \"speedSeconds\": 1 }",
            StringComparison.Ordinal));
        Assert.Equal(new ArcDownedProfile(5, 50, 1), AresContent.Load(_directory).ArcProfiles[Arcs.Wasp].Awareness.Alertness.Downed);
        File.WriteAllText(path, text.Replace("\"targetStickiness\": 1.42", "\"targetStickiness\": 1.42, \"downed\": { \"holdSeconds\": 5, \"decayPerSecond\": 0, \"speedSeconds\": 1 }",
            StringComparison.Ordinal));
        Assert.Contains("alertness.downed", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"trackRange\": 4500", "\"trackRange\": -1", StringComparison.Ordinal));
        Assert.Contains("other sight numbers", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"gunshotTargetRange\": 6000", "\"gunshotTargetRange\": -1", StringComparison.Ordinal));
        Assert.Contains("other hearing numbers", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"shotAwareness\": 53", "\"shotAwareness\": 256", StringComparison.Ordinal));
        Assert.Contains("shotAwareness", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"doorBreach\": 4300", "\"doorBreach\": -1", StringComparison.Ordinal));
        Assert.Contains("worldNoises", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"awareness\": 53", "\"awareness\": 300", StringComparison.Ordinal));
        Assert.Contains("distress.awareness", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"interval\": 0.1", "\"interval\": 0", StringComparison.Ordinal));
        Assert.Contains("sight.interval", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"groupShare\": {", "\"groupShare\": { \"extra\": 1,", StringComparison.Ordinal));
        Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
    }
}
