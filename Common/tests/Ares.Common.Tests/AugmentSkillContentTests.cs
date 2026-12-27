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
        Assert.Equal(new AugmentSkillRules(1, 25.5, 5, 15), ShippedContent.Value.AugmentSkills);
    }

    [Theory]
    [InlineData("\"antiTickDetachDelaySeconds\": 1", "\"antiTickDetachDelaySeconds\": 0", "antiTickDetachDelaySeconds: must be a positive number")]
    [InlineData("\"emergencyAdrenalineStamina\": 25.5,", "", "")]
    [InlineData("\"emergencyAdrenalineSeconds\"", "\"emergencyAdrenalineTime\"", "")]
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
}
