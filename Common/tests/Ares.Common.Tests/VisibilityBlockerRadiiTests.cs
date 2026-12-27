using System.Collections.Frozen;
using Ares.Common.Game.Enemies;
using Ares.Structs.Game;

namespace Ares.Common.Tests;

public sealed class VisibilityBlockerRadiiTests
{
    [Fact]
    public void KeyOf_strips_root_prefix_case_insensitively_or_keeps_tag()
    {
        const string Prefixed = GameNames.SocketTags.AiVisibilityBlocker + ".Sphere.Small";
        Assert.Equal("Sphere.Small", VisibilityBlockerRadii.KeyOf(Prefixed));
        Assert.Equal("SPHERE.SMALL", VisibilityBlockerRadii.KeyOf(Prefixed.ToUpperInvariant()));
        Assert.Equal("Other.Tag", VisibilityBlockerRadii.KeyOf("Other.Tag"));
        Assert.Throws<ArgumentNullException>(() => VisibilityBlockerRadii.KeyOf(null!));
    }

    [Fact]
    public void RadiusOf_matches_case_insensitively_and_falls_back_to_default()
    {
        FrozenDictionary<string, double> radii = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
        {
            ["Sphere.Small"] = 120,
            ["Sphere.Large"] = 450,
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        VisibilityBlockerRadii table = new(200, radii);

        Assert.Equal(120, table.RadiusOf(GameNames.SocketTags.AiVisibilityBlocker + ".sphere.small"));
        Assert.Equal(450, table.RadiusOf("Sphere.Large"));
        Assert.Equal(200, table.RadiusOf(GameNames.SocketTags.AiVisibilityBlocker + ".Sphere.Unknown"));
        Assert.Throws<ArgumentNullException>(() => table.RadiusOf(null!));
    }
}
