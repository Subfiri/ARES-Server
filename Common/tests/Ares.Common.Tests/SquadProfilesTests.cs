using Ares.Common.Game.Identity;
using Ares.Structs.Net.Replication;

namespace Ares.Common.Tests;

public sealed class SquadProfilesTests
{
    private static CompactPlayerProfile Profile(ulong id, string name = "Raider") =>
        new(new TenancyUserId(id), name, "1234", $"tp-{id}", name);

    [Fact]
    public void ForPlayers_returns_empty_when_profiles_are_omitted()
    {
        IReadOnlyList<CompactPlayerProfile> result = SquadProfiles.ForPlayers([2, 1], null);
        Assert.Empty(result);
    }

    [Fact]
    public void ForPlayers_returns_read_only_copy_ordered_by_tenancy_id()
    {
        List<CompactPlayerProfile?> input = [Profile(20, "Two"), Profile(10, "One")];

        IReadOnlyList<CompactPlayerProfile> result = SquadProfiles.ForPlayers([20, 10], input);

        Assert.Equal([10UL, 20UL], result.Select(profile => profile.TenancyUserId.Value));
        Assert.Equal(["One", "Two"], result.Select(profile => profile.DisplayName));
        input.Clear();
        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void ForPlayers_rejects_mismatched_null_or_invalid_profiles()
    {
        Assert.Throws<ArgumentNullException>(() => SquadProfiles.ForPlayers(null!, null));
        Assert.Throws<InvalidDataException>(() => SquadProfiles.ForPlayers([10], [null]));
        Assert.Throws<InvalidDataException>(() => SquadProfiles.ForPlayers([10, 20], [Profile(10)]));
        Assert.Throws<InvalidDataException>(() => SquadProfiles.ForPlayers([10], [Profile(20)]));
        Assert.Throws<InvalidDataException>(() => SquadProfiles.ForPlayers([0], [Profile(0)]));
        Assert.Throws<InvalidDataException>(() => SquadProfiles.ForPlayers([10], [new CompactPlayerProfile(new TenancyUserId(10), null!, "1", "tp", "n")]));
    }
}
