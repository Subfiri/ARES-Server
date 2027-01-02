using Ares.Common.Game.Content;
using Ares.Common.Game.Players;
using Ares.Common.Testing;

namespace Ares.Common.Tests;

/// <summary><c>augment-skills.json</c> in a content folder.</summary>
public sealed class AugmentSkillContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-augment-skills-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_shipped_file_holds_every_value()
    {
        Assert.Contains(AresContent.AugmentSkillsFile, AresContent.FileNames);
        Assert.Equal(new AugmentSkillRules(1, 25.5, 5, 15, 15, 3, 3.1, 15, 0.1, 150, 45), ShippedContent.Value.AugmentSkills);
    }

    [Theory]
    [InlineData("\"antiTickDetachDelaySeconds\": 1", "\"antiTickDetachDelaySeconds\": 0", "antiTickDetachDelaySeconds: must be a positive number")]
    [InlineData("\"emergencyAdrenalineStamina\": 25.5,", "", "")]
    [InlineData("\"emergencyAdrenalineSeconds\"", "\"emergencyAdrenalineTime\"", "")]
    [InlineData("\"emergencySmokeCooldownSeconds\": 15", "\"emergencySmokeCooldownSeconds\": 0", "emergencySmokeCooldownSeconds: must be a positive number")]
    [InlineData("\"revivalTopUpDurationSeconds\": 3", "\"revivalTopUpDurationSeconds\": -1", "revivalTopUpDurationSeconds: must be a positive number")]
    [InlineData("\"revivalTopUpMaxEffectDurationSeconds\": 3.1", "\"revivalTopUpMaxEffectDurationSeconds\": 0", "revivalTopUpMaxEffectDurationSeconds: must be a positive number")]
    [InlineData("\"revivalTopUpHealthPerSecond\": 15,", "", "")]
    [InlineData("\"revivalTopUpPeriodSeconds\"", "\"revivalTopUpPeriod\"", "")]
    [InlineData("\"revivalTopUpRadiusCm\": 150", "\"revivalTopUpRadiusCm\": 0", "revivalTopUpRadiusCm: must be a positive number")]
    [InlineData("\"revivalTopUpCooldownSeconds\": 45", "\"revivalTopUpCooldownSeconds\": 0", "revivalTopUpCooldownSeconds: must be a positive number")]
    public void A_missing_or_impossible_value_is_refused(string find, string replacement, string message)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.AugmentSkillsFile);
        string text = File.ReadAllText(path);
        Assert.Contains(find, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(find, replacement, StringComparison.Ordinal));

        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        Assert.Contains(AresContent.AugmentSkillsFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Null_document_or_invalid_callback_is_refused()
    {
        AugmentSkillDocument valid = new(1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1);
        Assert.Throws<ArgumentNullException>(() => AugmentSkillContent.Rules(null!, message => new AresContentException(message)));
        Assert.Throws<ArgumentNullException>(() => AugmentSkillContent.Rules(valid, null!));
    }
}
