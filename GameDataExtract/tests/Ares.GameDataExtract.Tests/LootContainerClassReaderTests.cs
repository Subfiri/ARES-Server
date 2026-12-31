using Ares.GameDataExtract.Loot;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Loot;
using B = Ares.Structs.Game.Loot.LootContainerBlueprintMembers;

namespace Ares.GameDataExtract.Tests;

/// <summary>The interactions a container class lists, what its breach needs and gives and where its contents fall, read from made-up container Blueprints.</summary>
public sealed class LootContainerClassReaderTests
{
    private const string Child = "/Game/Synthetic/BP_SalvageContainer_Child";
    private const string Parent = "/Game/Synthetic/BP_SalvageContainer_Parent";
    private const string Other = "/Game/Synthetic/BP_SalvageContainer_Other";
    private const string GeneratedClass = "/Script/Engine.BlueprintGeneratedClass";
    private const string SearchContainer = "DA_InteractQuest_SearchContainer";
    private const string LootCars = "DA_InteractQuest_LootCars";
    private const string SearchNature = "DA_InteractQuest_SearchNature";
    private const string Skill = "DA_CharacterSkill_Synthetic";
    private const string AnyBreachItems = "DA_BreachItemSelection_Synthetic";
    private const ulong ClassHash = 1;

    // Exports of a synthetic container Blueprint: the class, its class default, then the component templates.
    private const int ClassDefaultExport = 1;
    private const int MeshExport = 2;

    // Members of the synthetic interaction: how far its prompt reaches, and the first of the scene component's.
    private const int PromptPreset = 10;
    private const int PromptDistances = 11;
    private const int InteractionScenePart = 12;

    private static readonly string s_scriptActor = ScriptLayouts.ScriptPackage + B.ScriptActor[1..];

    [Fact]
    public void A_class_lists_the_interactions_its_quest_component_stores_in_order()
    {
        LootContainerClassReader reader = Reader(Blueprint(B.BaseBlueprint, null, [SearchContainer, LootCars]), Blueprint(Child, B.BaseBlueprint, [SearchNature]));

        Assert.Equal([SearchContainer, LootCars], reader.Read(ClassPath(B.BaseBlueprint)).Interactions);
        Assert.Equal([SearchNature], reader.Read(ClassPath(Child)).Interactions);
    }

    [Fact]
    public void A_class_that_stores_no_interactions_inherits_its_parent_Blueprints()
    {
        LootContainerClassReader reader = Reader(Blueprint(B.BaseBlueprint, null, [SearchContainer, LootCars]), Blueprint(Child, B.BaseBlueprint, null));

        Assert.Equal([SearchContainer, LootCars], reader.Read(ClassPath(Child)).Interactions);
    }

    [Fact]
    public void A_class_names_the_skill_it_needs_and_the_items_its_breach_draws_from()
    {
        LootContainerClassReader reader = Reader(
            Blueprint(B.BaseBlueprint, null, null, breachItems: AnyBreachItems),
            Blueprint(Child, B.BaseBlueprint, null, Skill),
            Asset(Skill),
            Asset(AnyBreachItems));

        Assert.Equal((null, AnyBreachItems), Breach(reader.Read(ClassPath(B.BaseBlueprint))));
        Assert.Equal((Skill, AnyBreachItems), Breach(reader.Read(ClassPath(Child))));
    }

    [Fact]
    public void A_class_takes_no_items_when_its_actor_says_so()
    {
        LootContainerClassReader reader = Reader(Blueprint(B.BaseBlueprint, null, null), Blueprint(Child, B.BaseBlueprint, null, takeOnly: true));

        Assert.False(reader.Read(ClassPath(B.BaseBlueprint)).TakeOnly);
        Assert.True(reader.Read(ClassPath(Child)).TakeOnly);
    }

    [Fact]
    public void A_class_disappears_once_collected_when_its_actor_says_so()
    {
        LootContainerClassReader reader =
            Reader(Blueprint(B.BaseBlueprint, null, null), Blueprint(Parent, B.BaseBlueprint, null, instantLoot: true), Blueprint(Child, Parent, null));

        Assert.False(reader.Read(ClassPath(B.BaseBlueprint)).HiddenOnceCollected);
        Assert.True(reader.Read(ClassPath(Parent)).HiddenOnceCollected);
        Assert.True(reader.Read(ClassPath(Child)).HiddenOnceCollected);
    }

    [Fact]
    public void Only_a_dispenser_has_places_its_contents_fall_from()
    {
        Vector3D[] places = [new(75, -5, 105), new(0, -50, 110)];
        LootContainerClassReader reader = Reader(
            Blueprint(B.BaseBlueprint, null, null),
            Blueprint(Parent, B.BaseBlueprint, null, dispenses: places),
            Blueprint(Child, B.BaseBlueprint, null, dispenses: []));

        LootContainerClass box = reader.Read(ClassPath(B.BaseBlueprint));
        LootContainerClass tree = reader.Read(ClassPath(Parent));
        Assert.Equal((LootAcquisitionMethod.LootUi, null), (box.Acquisition, box.DispenserLocations));
        Assert.Equal(LootAcquisitionMethod.Dispenser, tree.Acquisition);
        Assert.Equal(places, tree.DispenserLocations);
        Assert.Throws<InvalidDataException>(() => reader.Read(ClassPath(Child)));
    }

    [Fact]
    public void A_class_with_its_own_prompt_distances_has_the_standard_one_unless_it_sets_another()
    {
        const byte Custom = 1;
        const byte Quests = 2;
        LootContainerClassReader reader = Reader(
            Blueprint(B.BaseBlueprint, null, null),
            Blueprint(Parent, B.BaseBlueprint, null, prompt: [(PromptPreset, [Custom]), (PromptDistances, [.. PropertyBlocks.Header(1), .. BitConverter.GetBytes(500d)])]),
            Blueprint(Child, Parent, null, prompt: [(PromptDistances, [.. PropertyBlocks.Header(0), .. BitConverter.GetBytes(220d)])]),
            Blueprint(Other, B.BaseBlueprint, null, prompt: [(PromptPreset, [Quests])]));

        Assert.Equal((135, 135), Prompt(reader.Read(ClassPath(Parent))));
        Assert.Equal((220, 220), Prompt(reader.Read(ClassPath(Child))));
        Assert.Contains("Quests", Assert.Throws<InvalidDataException>(() => reader.Read(ClassPath(Other))).Message, StringComparison.Ordinal);
    }

    private static (double Searching, double Opened) Prompt(LootContainerClass type) => (type.PromptDistance, type.OpenedPromptDistance);

    private static (string? Skill, string? Items) Breach(LootContainerClass type) => (type.RequiredSkill, type.BreachItems);

    private static LootContainerClassReader Reader(params CookedPackage[] packages)
    {
        ScriptLayouts layouts = SyntheticLootScripts.Layouts();
        Dictionary<PackageObjectIndex, string> scripts = new[]
        {
            s_scriptActor, GeneratedClass, B.InteractionClassPath, B.ItemContainerClassPath, B.QuestClassPath, StaticMeshComponentMembers.ClassPath,
        }.ToDictionary(PackageObjectIndex.FromScriptPath);
        return new LootContainerClassReader(
            new PackageCache(path => packages.SingleOrDefault(package => package.Name == path), scripts.GetValueOrDefault),
            layouts,
            layouts.Schemas(new Dictionary<string, StructSchema>(StringComparer.Ordinal)));
    }

    private static string ClassPath(string package) => $"{package}.{Leaf(package)}_C";

    private static string Leaf(string package) => package[(package.LastIndexOf('/') + 1)..];

    /// <summary>
    /// A container Blueprint below <paramref name="parent"/> (the script actor when <see langword="null"/>), whose quest
    /// component stores <paramref name="interactions"/> and whose interaction stores the asset <paramref name="skill"/> it needs
    /// and the list <paramref name="breachItems"/> (nothing for each that is <see langword="null"/>). Its actor stores that
    /// players cannot put items in when <paramref name="takeOnly"/> is set, and that it disappears once collected when
    /// <paramref name="instantLoot"/> is. Its interaction dispenses the contents at the places <paramref name="dispenses"/> when set,
    /// and stores the prompt members <paramref name="prompt"/>.
    /// </summary>
    private static CookedPackage Blueprint(string path, string? parent, string[]? interactions, string? skill = null, string? breachItems = null, bool takeOnly = false, bool instantLoot = false,
        Vector3D[]? dispenses = null, (int Member, byte[] Value)[]? prompt = null)
    {
        // The first switch is member 4 of the actor, after those of the two classes below the one that declares it, and the other
        // member 0. A false has only its zero bit.
        byte[] actor = takeOnly ? [.. PropertyBlocks.Fragment(4, 1, zeroes: true, last: true), 1]
            : instantLoot ? [.. PropertyBlocks.Header(0), 1]
            : PropertyBlocks.Header();
        string[] quests = [.. (interactions ?? []).Select(AssetPath)];
        string[] assets = [.. quests, .. new[] { skill, breachItems }.OfType<string>().Select(AssetPath)];
        PackageObjectIndex super = parent is null ? PackageObjectIndex.FromScriptPath(s_scriptActor) : Import(assets.Length);
        PackageObjectIndex classDefault = PackageObjectIndex.FromExport(ClassDefaultExport);

        // The interaction is attached to the root. Its members 1 and 2 are how it gives the contents and where they fall from, 6 and 7 the
        // skill and the list.
        List<(int Member, byte[] Value)> members = [];
        if (dispenses is not null)
        {
            members.Add((1, [(byte)LootAcquisitionMethod.Dispenser]));
            members.Add((2, [.. BitConverter.GetBytes(dispenses.Length), .. dispenses.SelectMany(place => PropertyBlocks.Vector(place.X, place.Y, place.Z))]));
        }

        if (skill is not null)
        {
            members.Add((6, BitConverter.GetBytes(-(quests.Length + 2))));
        }

        if (breachItems is not null)
        {
            members.Add((7, BitConverter.GetBytes(-(assets.Length + 1))));
        }

        members.AddRange(prompt ?? []);
        if (parent is null)
        {
            members.Add((InteractionScenePart + SceneComponentMembers.AttachParent, BitConverter.GetBytes(MeshExport + 1)));
        }

        byte[] interaction =
        [
            .. PropertyBlocks.Header([.. members.Select(member => member.Member)]), .. members.SelectMany(member => member.Value),
            .. new byte[B.ScriptComponentTrailer],
        ];
        byte[] quest = interactions is null
            ? Empty()
            :
            [
                .. PropertyBlocks.Header(1), .. BitConverter.GetBytes(quests.Length), .. Enumerable.Range(0, quests.Length).SelectMany(i => BitConverter.GetBytes(-(i + 2))),
                .. new byte[B.ScriptComponentTrailer],
            ];
        byte[] blueprintClass = [.. PropertyBlocks.Header(), 0, 0, 0, 0, .. BitConverter.GetBytes(-1), .. new byte[16]];
        return CookedPackage.Parse(SyntheticArchives.Package(path,
            [
                ($"{Leaf(path)}_C", PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath(GeneratedClass), ClassHash, blueprintClass),
                ($"Default__{Leaf(path)}_C", PackageObjectIndex.Null, PackageObjectIndex.FromExport(0), 0, [.. actor, 0, 0, 0, 0]),
                (B.RootComponent, classDefault, PackageObjectIndex.FromScriptPath(StaticMeshComponentMembers.ClassPath), 0, []),
                (B.SocketMeshComponent, classDefault, PackageObjectIndex.FromScriptPath(StaticMeshComponentMembers.ClassPath), 0, []),
                (B.InteractionComponent, classDefault, PackageObjectIndex.FromScriptPath(B.InteractionClassPath), 0, interaction),
                (B.ItemContainerComponent, classDefault, PackageObjectIndex.FromScriptPath(B.ItemContainerClassPath), 0, Empty()),
                (B.QuestComponent, classDefault, PackageObjectIndex.FromScriptPath(B.QuestClassPath), 0, quest),
            ],
            importedPackages: [.. assets, .. parent is null ? Array.Empty<string>() : [parent]],
            importedHashes: [ClassHash],
            imports: [super, .. Enumerable.Range(0, assets.Length).Select(Import)],
            supers: new Dictionary<int, PackageObjectIndex> { [0] = super }));
    }

    private static string AssetPath(string name) => $"/Game/Synthetic/{name}";

    /// <summary>A package with one data asset.</summary>
    private static CookedPackage Asset(string name) =>
        CookedPackage.Parse(SyntheticArchives.Package(AssetPath(name), [(name, PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath(GeneratedClass), ClassHash, [])]));

    /// <summary>A component template that stores no member.</summary>
    private static byte[] Empty() => [.. PropertyBlocks.Header(), .. new byte[B.ScriptComponentTrailer]];

    /// <summary>The first public export hash of imported package <paramref name="package"/>.</summary>
    private static PackageObjectIndex Import(int package) => new(((ulong)PackageObjectKind.PackageImport << 62) | ((ulong)package << 32));
}
