using Ares.Common.Game.Content;
using Ares.Common.Game.Enemies;
using Ares.Common.Testing;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.Tests;

/// <summary>The ARC files' shooting in a content folder.</summary>
public sealed class ArcShootingContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-arc-shooting-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_shipped_wasp_shooting_loads()
    {
        ArcShootingProfile wasp = ShippedContent.Value.ArcProfiles[Arcs.Wasp].Shooting!;
        Assert.Equal((1.5, 2.2, 1.87, true, 45.0), (wasp.FirstDelayMinSeconds, wasp.FirstDelayMaxSeconds, wasp.ReengageSeconds, wasp.SightRequired, wasp.MaxTiltDegrees));
        Assert.Equal((0.4, 0.37), (wasp.WindUpExtraSeconds, wasp.WindDownExtraSeconds));
        Assert.Equal((false, false, 0.5), (wasp.InterruptOnSightLossInWindUp, wasp.InterruptOnSightLossInBurst, wasp.SightLossGraceSeconds));
        Assert.Equal((100.0, 1.0, true, 30.0), (wasp.AimHeight, wasp.SpreadDegrees, wasp.TrackInBurst, wasp.AimStampPerSecond));
        Assert.Equal((35.0, 90.0, 13000.0, 5000.0), (wasp.TargetRadius, wasp.TargetHalfHeight, wasp.BulletEffectRange, wasp.ImpactEffectRange));
        Assert.Equal(45.0, wasp.MaxFacingDegrees);
        Assert.Equal(ArcShootingProfile.AnyFacingDegrees, ShippedContent.Value.ArcProfiles[Arcs.Turret].Shooting!.MaxFacingDegrees);
    }

    // At any other rate an aim's time runs away from the raid's, by more the longer the raid lasts.
    [Fact]
    public void Every_shipped_aim_is_stamped_in_steps_of_the_raids_time()
    {
        ArcProfile[] profiles = [.. ShippedContent.Value.ArcProfiles.Values];
        Assert.All(profiles.Select(profile => profile.Shooting).OfType<ArcShootingProfile>(), shooting => Assert.Equal(ArcPartFacing.StampsPerSecond, shooting.AimStampPerSecond));
        Assert.All(profiles.Select(profile => profile.Flame).OfType<ArcFlameProfile>(), flame => Assert.Equal(ArcPartFacing.StampsPerSecond, flame.AimStampPerSecond));
        Assert.All(profiles.Select(profile => profile.Reinforcement).OfType<ArcReinforcementProfile>(), caller => Assert.Equal(ArcPartFacing.StampsPerSecond, caller.Scan.StampPerSecond));
    }

    [Theory]
    [InlineData("\"speed\": 0")]
    [InlineData("\"speed\": 40000")]
    [InlineData("\"speed\": 1e999")]
    public void Missiles_that_leave_at_no_speed_or_too_fast_are_refused(string speed)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Matriarch));
        string text = File.ReadAllText(path);
        Assert.Contains("\"speed\": 2000 }", text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"speed\": 2000 }", speed + " }", StringComparison.Ordinal));
        Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
    }

    [Fact]
    public void A_shooting_profile_out_of_range_or_incomplete_is_refused()
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcFile(Arcs.Wasp));
        string text = File.ReadAllText(path);
        File.WriteAllText(path, text.Replace("\"min\": 1.5", "\"min\": 3", StringComparison.Ordinal));
        Assert.Contains("firstDelaySeconds", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"reengageSeconds\": 1.87", "\"reengageSeconds\": -1", StringComparison.Ordinal));
        Assert.Contains("zero or more", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"bulletEffectRange\": 13000", "\"bulletEffectRange\": 1e999", StringComparison.Ordinal));
        Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        File.WriteAllText(path, text.Replace("\"spreadDegrees\": 1", "\"spreadDegrees\": 200", StringComparison.Ordinal));
        Assert.Contains("spreadDegrees", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"maxFacingDegrees\": 45", "\"maxFacingDegrees\": 181", StringComparison.Ordinal));
        Assert.Contains("maxFacingDegrees", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"maxFacingDegrees\": 45", "\"minPitchDegrees\": 10, \"maxPitchDegrees\": 10", StringComparison.Ordinal));
        Assert.Contains("minPitchDegrees", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"aim\": {", "\"aim\": { \"extra\": 1,", StringComparison.Ordinal));
        Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        File.WriteAllText(path, text.Replace("\"maxDistance\": 80000,", "\"maxDistance\": 80000, \"minDistance\": 80001,", StringComparison.Ordinal));
        Assert.Contains("minDistance", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace("\"maxDistance\": 80000,", "", StringComparison.Ordinal));
        Assert.Contains("maxDistance", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }
}
