using Ares.Common.GameData;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Enemies.Abilities;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.Registry;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.GameDataExtract.Tests;

/// <summary>The capabilities an ARC's definitions make, and the weapons read from them by kind of ability.</summary>
public sealed class ArcCapabilityReaderTests
{
    private const string ArcClass = "/Game/Enemies/C_Test.C_Test_C";
    private const string Gun = "Part.Decorator.ID.Weapon.Gun";
    private const string Frame = "Part.Decorator.ID.Frame";
    private const string Sensor = "Part.Decorator.ID.Sensor";

    private static readonly ArcDamagePart[] s_parts = [Part(0, Frame), Part(1, Gun), Part(2, "Part.Decorator.ID.Thruster"), Part(3, Gun)];
    private static readonly ArcDamageModel s_model = new(ArcClass, 0, s_parts, [], [], CanFly: false);

    [Fact]
    public void Capabilities_are_numbered_as_they_are_made()
    {
        PropertyBag body = Definition(Frame);
        PropertyBag unmatched = Definition("Part.Decorator.ID.Shield");
        PropertyBag unmatchedPerPart = Definition("Part.Decorator.ID.Shield", ("bCreatePerMatchingPart", true));
        PropertyBag untagged = Bag();
        PropertyBag perGun = Definition(Gun, ("bCreatePerMatchingPart", true));
        PropertyBag guns = Definition(Gun);

        List<(PropertyBag Definition, int[] PartIds, int MatchingParts)> made = ArcCapabilityReader.Made([body, unmatched, unmatchedPerPart, untagged, perGun, guns], s_parts, []);

        Assert.Equal([body, perGun, perGun, guns], made.Select(capability => capability.Definition));
        Assert.Equal([[0], [1], [3], [1, 3]], made.Select(capability => capability.PartIds));
        Assert.Equal([1, 2, 2, 2], made.Select(capability => capability.MatchingParts));
    }

    [Fact]
    public void Static_mesh_parts_make_capabilities_too()
    {
        PropertyBag scan = Definition(Sensor);
        PropertyBag perGun = Definition(Gun, ("bCreatePerMatchingPart", true));
        PropertyBag guns = Definition(Gun);

        List<(PropertyBag Definition, int[] PartIds, int MatchingParts)> made = ArcCapabilityReader.Made([scan, perGun, guns], s_parts, [[Sensor], [Gun]]);

        Assert.Equal([scan, perGun, perGun, perGun, guns], made.Select(capability => capability.Definition));
        Assert.Equal([[], [1], [3], [], [1, 3]], made.Select(capability => capability.PartIds));
        Assert.Equal([1, 3, 3, 3, 3], made.Select(capability => capability.MatchingParts));
    }

    [Fact]
    public void A_capability_of_static_mesh_parts_alone_works_as_long_as_the_parts_that_carry_them()
    {
        ArcCapability alone = Capability(0) with { PartIds = [], MatchingParts = 1 };
        Lazy<IReadOnlyList<SkeletalSocket>> sockets = new(() => [new SkeletalSocket("Eye_Socket", "Bone_2", default)]);

        ArcCapability onSocket = Mounted(alone, new StaticPart("Eye", [Sensor], "Eye_Socket"));
        ArcCapability onBone = Mounted(alone, new StaticPart("Eye", [Sensor], "Bone_3"));
        ArcCapability onBody = Mounted(alone, new StaticPart("Eye", [Sensor], null));
        ArcCapability nowhere = Mounted(alone, new StaticPart("Eye", [Sensor], "Tail"));
        ArcCapability both = Mounted(alone with { PartIds = [1] }, new StaticPart("Eye", [Sensor], "Bone_3"));

        Assert.Equal([[2], [3], [s_model.FramePartId], [], [1]], new[] { onSocket, onBone, onBody, nowhere, both }.Select(capability => capability.PartIds));
        Assert.Equal((true, false), (onBody.CountsOnlyItsParts, nowhere.CountsOnlyItsParts));
        Assert.Equal("Eye_Socket", Assert.Single(onSocket.Mounts).Socket);
        Assert.Equal([Sensor], Assert.Single(onSocket.Tags(s_model)));
        Assert.Equal([Gun], Assert.Single(both.Tags(s_model)));
        return;

        ArcCapability Mounted(ArcCapability capability, StaticPart part) => ArcCapabilityReader.Mounted(capability, Definition(Sensor), s_model, [part], sockets);
    }

    [Fact]
    public void A_style_gives_the_tags_of_its_own_and_inherited_static_mesh_parts()
    {
        const string Component = "/Script/Angelscript.StaticMeshStyleComponent";
        const string GeneratedClass = "/Script/Engine.BlueprintGeneratedClass";
        const string Actor = "/Script/Engine.Actor";
        PackageObjectIndex component = PackageObjectIndex.FromScriptPath(Component);
        PackageObjectIndex generatedClass = PackageObjectIndex.FromScriptPath(GeneratedClass);
        PackageObjectIndex firstImport = new((ulong)PackageObjectKind.PackageImport << 62);

        // Member 9 holds the part's tags, after the nine script members; the name after the exports' is the tag.
        CookedPackage parent = CookedPackage.Parse(SyntheticArchives.Package("/Game/Parent",
            [
                ("Parent_C", PackageObjectIndex.Null, generatedClass, 1, []),
                ("Eye", PackageObjectIndex.Null, component, 2, [.. PropertyBlocks.Header(9), .. BitConverter.GetBytes(1), .. PropertyBlocks.Name(3), 0, 0, 0, 0]),
            ],
            extraNames: [Sensor],
            supers: new Dictionary<int, PackageObjectIndex> { [0] = PackageObjectIndex.FromScriptPath(Actor) }));
        CookedPackage child = CookedPackage.Parse(SyntheticArchives.Package("/Game/Child",
            [
                ("Child_C", PackageObjectIndex.Null, generatedClass, 0, []),
                ("Eye", PackageObjectIndex.Null, component, 0, [.. PropertyBlocks.Header(3), .. BitConverter.GetBytes(5.0), 0, 0, 0, 0]),
                ("Barrel", PackageObjectIndex.Null, component, 0,
                    [.. PropertyBlocks.Header(3, 9, 10), .. BitConverter.GetBytes(5.0), .. BitConverter.GetBytes(1), .. PropertyBlocks.Name(4), 0xFF, 0, 0, 0, 0]),
                ("Plain", PackageObjectIndex.Null, component, 0, [.. PropertyBlocks.Header(), 0, 0, 0, 0]),
            ],
            importedPackages: ["/Game/Parent"],
            importedHashes: [1, 2],
            templates: new Dictionary<int, PackageObjectIndex> { [1] = new(firstImport.Value + 1) },
            supers: new Dictionary<int, PackageObjectIndex> { [0] = firstImport }));
        Dictionary<PackageObjectIndex, string> scripts = new[] { Component, GeneratedClass, Actor }.ToDictionary(PackageObjectIndex.FromScriptPath);
        PackageCache packages = new(path => path == "/Game/Parent" ? parent : null, scripts.GetValueOrDefault);
        ArcBlueprints blueprints = new(new ItemSources(packages, AssetRegistry.Parse(SyntheticLootScripts.EmptyRegistry()), ScriptLayouts.Current));

        Assert.Equal([[Sensor], ["Plain"], []], blueprints.StaticParts(new ExportRef(child, child.Exports[0])).Select(part => part.Tags));
    }

    [Fact]
    public void A_proxy_component_of_a_style_is_a_part_too()
    {
        const string Component = "/Script/EmbarkConstructable.ConstructableStyleProxyComponent";
        const string GeneratedClass = "/Script/Engine.BlueprintGeneratedClass";
        const string Actor = "/Script/Engine.Actor";

        // The tags are its first member; the name after the exports' is the tag.
        CookedPackage style = CookedPackage.Parse(SyntheticArchives.Package("/Game/Style",
            [
                ("Style_C", PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath(GeneratedClass), 0, []),
                ("EyeProxy", PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath(Component), 0,
                    [.. PropertyBlocks.Header(0), .. BitConverter.GetBytes(1), .. PropertyBlocks.Name(3), 0, 0, 0, 0]),
            ],
            extraNames: [Sensor],
            supers: new Dictionary<int, PackageObjectIndex> { [0] = PackageObjectIndex.FromScriptPath(Actor) }));
        Dictionary<PackageObjectIndex, string> scripts = new[] { Component, GeneratedClass, Actor }.ToDictionary(PackageObjectIndex.FromScriptPath);
        ArcBlueprints blueprints = new(new ItemSources(new PackageCache(_ => null, scripts.GetValueOrDefault), AssetRegistry.Parse(SyntheticLootScripts.EmptyRegistry()),
            ScriptLayouts.Current));

        StaticPart part = Assert.Single(blueprints.StaticParts(new ExportRef(style, style.Exports[0])));
        Assert.Equal("EyeProxy", part.Name);
        Assert.Equal([Sensor], part.Tags);
    }

    [Fact]
    public void Malformed_definitions_are_refused()
    {
        PropertyBag unendedQuery = Bag(("RequiredTags", Bag(("QueryTokenStream", new object[] { (byte)0, (byte)1, (byte)1 }))));

        Assert.Throws<InvalidDataException>(() => ArcCapabilityReader.Made([Bag(("RequiredTags", 1))], s_parts, []));
        Assert.Throws<InvalidDataException>(() => ArcCapabilityReader.Made([unendedQuery], s_parts, []));
        Assert.Throws<InvalidDataException>(() => ArcCapabilityReader.Made([Definition(Gun, ("bCreatePerMatchingPart", 1))], s_parts, []));
    }

    [Theory]
    [InlineData(1, 1, 1.0, true)]
    [InlineData(2, 2, 0.5, true)]
    [InlineData(1, 4, 1.0, true)]
    [InlineData(1, 4, 0.8, false)]
    [InlineData(1, 2, 0.0, false)]
    [InlineData(0, 1, 1.0, false)]
    public void A_capability_can_withstand_losses_beyond_its_own_parts(int own, int matching, double share, bool onlyItsParts) =>
        Assert.Equal(onlyItsParts, (Capability(0) with { PartIds = [.. Enumerable.Range(0, own)], MatchingParts = matching, RequiredIntactness = share }).CountsOnlyItsParts);

    [Fact]
    public void Unsupported_capabilities_are_left_out_and_listed_with_the_reason()
    {
        ArcCapability[] capabilities =
        [
            Capability(0) with { Ability = null, AbilityScript = null },
            Capability(1) with { AbilityScript = "UOtherAbility" },
            Capability(2) with { MatchingParts = 4, RequiredIntactness = 0.5 },
            Capability(3) with { Name = "Odd" },
            Capability(4),
        ];
        List<SkippedArcCapability> skipped = [];

        List<ArcWeapon> weapons = ArcWeaponReader.Weapons(capabilities, s_model, [new GunReader()], skipped);

        Assert.Equal(4, Assert.Single(weapons).CapabilityId);
        Assert.Equal(
            [
                new SkippedArcCapability(ArcClass, 0, "Gun", "it grants no Blueprint ability"),
                new SkippedArcCapability(ArcClass, 1, "Gun", "/Game/Ability.Ability is an ability of unsupported kind UOtherAbility"),
                new SkippedArcCapability(ArcClass, 2, "Gun", "whether it works depends on parts other than its own"),
                new SkippedArcCapability(ArcClass, 3, "Odd", "it is odd"),
            ],
            skipped);
    }

    [Fact]
    public void Malformed_capabilities_are_refused()
    {
        List<SkippedArcCapability> skipped = [];

        Assert.Throws<InvalidDataException>(() => ArcWeaponReader.Weapons([Capability(0) with { Name = "Broken" }], s_model, [new GunReader()], skipped));
        Assert.Empty(skipped);
    }

    private static ArcDamagePart Part(int id, string tag) => new(id, $"Bone_{id}", [tag], ArcResistanceGroup.Normal, id - 1, 100, false, false, false, false);

    /// <summary>A capability of a gun on part 1, whose ability is an export of a made-up package.</summary>
    private static ArcCapability Capability(int id)
    {
        CookedPackage package = CookedPackage.Parse(SyntheticArchives.Package("/Game/Ability", [("Ability", PackageObjectIndex.Null, PackageObjectIndex.Null, 0, new byte[4])]));
        return new ArcCapability(ArcClass, id, "Gun", [1], 1, 1, false, null, new ExportRef(package, package.Exports[0]), GunReader.AbilityScript);
    }

    /// <summary>A capability definition whose required tags are <c>ANY(tag)</c>.</summary>
    private static PropertyBag Definition(string tag, params (string Name, object Value)[] members) => Bag(
    [
        ("RequiredTags", Bag(
            ("TagDictionary", new object[] { Bag(("TagName", tag)) }),
            ("QueryTokenStream", new object[] { (byte)0, (byte)1, (byte)1, (byte)1, (byte)0 }))),
        .. members,
    ]);

    private static PropertyBag Bag(params (string Name, object Value)[] members) =>
        new(new StructSchema("Test", []), members.ToDictionary(member => member.Name, member => member.Value, StringComparer.Ordinal));

    /// <summary>Reads one kind of ability; it does not support a capability named Odd and finds one named Broken malformed.</summary>
    private sealed class GunReader : IArcAbilityReader
    {
        public const string AbilityScript = "UGunAbility";

        public bool Reads(ArcCapability capability) => capability.AbilityScript == AbilityScript;

        public ArcWeapon Read(ArcCapability capability, ArcDamageModel model) => capability.Name switch
        {
            "Odd" => throw new UnsupportedCapabilityException("it is odd"),
            "Broken" => throw new InvalidDataException("it is broken"),
            _ => new ArcWeapon(capability.Id, capability.Name, capability.PartIds, capability.RequiredIntactness, capability.RequireTargetToStart, "/Game/Machine.Machine_C", 1, 1, true,
                new ArcActivationPattern(ArcActivationPatternKind.Single, 1, 0.1, 0, 2, false, ArcProceduralBurstType.Mixed),
                new ArcProjectileAbility("/Game/Ability.Ability_C", "/Game/Bullet.Bullet_C", [], 1000, 2, 1, false, 1, true, 5, 0, "Muzzle"),
                new ArcAttackDamage(ArcDamageType.Blunt, 1),
                [new ArcMuzzle(1, "Muzzle", new Transform(Quaternion.Identity, default, Vector3D.One))]),
        };
    }
}
