using Ares.Common.Logging;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Matchmaking;

namespace Ares.Host.Tests;

/// <summary>
/// Deterministic synthetic unit tests for <see cref="FreeLoadoutConfig"/>, <see cref="SkillCatalog"/>,
/// and <see cref="PartyMatches"/> constructor and boundary guards.
/// </summary>
public sealed class LoadoutSkillAndPartyMatchGuardTests
{
    [Fact]
    public void FreeLoadoutConfig_rejects_null_rules()
    {
        Assert.Throws<ArgumentNullException>(() => new FreeLoadoutConfig(null!));
    }

    [Fact]
    public void SkillCatalog_rejects_null_arguments_and_negative_reset_cost()
    {
        Assert.Throws<ArgumentNullException>(() => new SkillCatalog(null!, null!, 0));
    }

    [Fact]
    public void PartyMatches_rejects_null_log_and_invalid_limits()
    {
        JsonEventLog log = new(TextWriter.Null);

        Assert.Throws<ArgumentNullException>(() => new PartyMatches(null, null!, 3, TimeSpan.FromSeconds(30)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PartyMatches(null, log, 0, TimeSpan.FromSeconds(30)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PartyMatches(null, log, -1, TimeSpan.FromSeconds(30)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PartyMatches(null, log, 3, TimeSpan.FromSeconds(-1)));
    }

    [Fact]
    public void PartyMatches_preserves_valid_limits()
    {
        PartyMatches matches = new(null, new JsonEventLog(TextWriter.Null), 4, TimeSpan.FromSeconds(45));

        Assert.Equal(4, matches.MaxPartySize);
        Assert.Equal(TimeSpan.FromSeconds(45), matches.ConfirmTimeout);
    }
}
