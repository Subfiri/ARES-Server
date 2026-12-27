using System.Collections.Immutable;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Scripts;
using Ares.GameDataExtract.World;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;
using static Ares.GameDataExtract.Tests.PropertyBlocks;
using static Ares.GameDataExtract.Tests.SyntheticLevels;

namespace Ares.GameDataExtract.Tests;

/// <summary>Quest objects read from a made-up cell.</summary>
public sealed class QuestObjectReaderTests
{
    private const string CellPath = "/Game/Synthetic/Maps/Test/_Generated_/CELL";
    private const string QuestClass = "/Script/Angelscript.InteractQuestDataAsset";
    private const string Actor = "BP_Quest_Interactable_Radio_C_1";
    private const string Radio = "RadioInteraction";
    private const string Limited = "DA_InteractQuest_Limited";
    private const string AlsoLimited = "DA_InteractQuest_AlsoLimited";
    private const string Free = "DA_InteractQuest_Free";

    // Members of the quest component, its base class's last.
    private const int Targets = 1;
    private const int RelevancyListeners = 2;
    private const int Quests = 6;

    // Members of a quest asset and of a component selection.
    private const int Limits = 1;
    private const int SelectedComponent = 1;

    // The index of the scene part of an interaction, after its script classes' members.
    private static readonly int s_interactionScene = ScriptLayouts.Current.ReflectedChain("UStandardInteractionComponent", out _).Count + SceneComponentMembers.ScenePart;

    private static readonly string[] s_assets = [Limited, AlsoLimited, Free];

    // The names a component's block can store: after the package path and the exports' own.
    private static readonly string[] s_names = [Radio, InteractQuestMembers.DefaultInteraction, "Missing", "OnRelevancyChanged"];

    [Fact]
    public void An_object_whose_use_is_for_players_on_a_quest_is_read_with_what_the_use_counts_as()
    {
        QuestObject found = Assert.Single(Read(component => [.. Header(Targets, Quests), .. Target(component, Radio), .. Assets(Limited, Free)]));

        Assert.Equal((CellPath, Actor), (found.Cell, found.Actor));
        QuestInteraction interaction = Assert.Single(found.Interactions);
        Assert.Equal(Radio, interaction.Component);
        Assert.Equal([Free, Limited], interaction.Quests);
    }

    [Fact]
    public void Listeners_the_object_stores_are_stepped_over()
    {
        QuestObject found = Assert.Single(Read(component =>
        [
            .. Header(Targets, RelevancyListeners, Quests), .. Target(component, Radio), .. BitConverter.GetBytes(1), .. ExportReference(FirstExport),
            .. Name(component + Array.IndexOf(s_names, "OnRelevancyChanged")), .. Assets(Limited),
        ]));

        Assert.Equal([Limited], Assert.Single(found.Interactions).Quests);
    }

    [Fact]
    public void A_component_that_names_no_interaction_is_about_the_usual_one()
    {
        QuestObject found = Assert.Single(Read(_ => [.. Header(Quests), .. Assets(Limited)]));

        Assert.Equal(InteractQuestMembers.DefaultInteraction, Assert.Single(found.Interactions).Component);
    }

    [Fact]
    public void Components_about_the_same_interaction_make_one()
    {
        QuestObject found = Assert.Single(Read(
            component => [.. Header(Targets, Quests), .. Target(component, Radio), .. Assets(Limited)],
            component => [.. Header(Targets, Quests), .. Target(component, Radio), .. Assets(AlsoLimited)]));

        Assert.Equal([AlsoLimited, Limited], Assert.Single(found.Interactions).Quests);
    }

    [Fact]
    public void An_interaction_everyone_may_use_is_marked_so()
    {
        QuestObject found = Assert.Single(Read(
            component => [.. Header(Targets, Quests), .. Target(component, Radio), .. Assets(Free)],
            _ => [.. Header(Quests), .. Assets(Limited)]));

        Assert.Equal([(InteractQuestMembers.DefaultInteraction, true), (Radio, false)], found.Interactions.Select(interaction => (interaction.Component, interaction.Limited)));
        Assert.Equal([Free], found.Interactions[1].Quests);
        Assert.Null(found.Interactions[1].Location);
        Assert.Null(found.Interactions[1].Interaction);
    }

    [Fact]
    public void An_object_that_counts_for_nothing_is_none() => Assert.Empty(Read(_ => Header()));

    [Fact]
    public void A_limited_interaction_is_read_with_its_place_and_how_it_is_used()
    {
        QuestObject found = Assert.Single(Read(component => [.. Header(Targets, Quests), .. Target(component, Radio), .. Assets(Limited)]));

        QuestInteraction interaction = Assert.Single(found.Interactions);
        Assert.Equal(new Vector3D(100, 200, 350), interaction.Location);
        Assert.Equal(new Vector3D(100, 200, 300), found.Location);
        Assert.Equal(
            new BunkerInteraction(StandardInteractionDefaults.InteractionType, StandardInteractionDefaults.HoldSeconds, InteractionMovementParameters.DefaultAlignmentSeconds, null),
            interaction.Interaction);
        Assert.Null(interaction.Item);
        Assert.Null(found.State);
    }

    [Fact]
    public void An_interaction_the_object_does_not_have_is_rejected() =>
        Assert.Throws<InvalidDataException>(() => Read(component => [.. Header(Targets, Quests), .. Target(component, "Missing"), .. Assets(Limited)]));

    /// <summary>
    /// The quest objects of a cell that places one actor with two interactions, 50 units above its root, and the given quest components,
    /// each made from the index of the first of <see cref="s_names"/>.
    /// </summary>
    private static ImmutableArray<QuestObject> Read(params Func<int, byte[]>[] components)
    {
        PackageObjectIndex actor = PackageObjectIndex.FromExport(FirstExport);
        int names = 1 + WorldAndLevel.Length + 4 + components.Length;
        byte[] interaction =
        [
            .. Header(s_interactionScene + SceneComponentMembers.AttachParent, s_interactionScene + SceneComponentMembers.RelativeLocation),
            .. ExportReference(FirstExport + 3), .. Vector(0, 0, 50), .. new byte[ComponentNativeData.HeadSize],
        ];
        CookedPackage cell = CookedPackage.Parse(SyntheticArchives.Package(CellPath,
            [
                .. WorldAndLevel,
                (Actor, PersistentLevel, Script("/Script/Engine.StaticMeshActor"), 0, []),
                (Radio, actor, Script(DoorClasses.InteractionClass), 0, interaction),
                (InteractQuestMembers.DefaultInteraction, actor, Script(DoorClasses.InteractionClass), 0, interaction),
                ("Root", actor, Script(SceneComponentMembers.ClassPath), 0, SceneBlock(SceneComponentMembers.ScenePart, Vector(100, 200, 300), Vector(0, 0, 0))),
                .. components.Select((component, index) => ($"InteractQuestComponent{index}", actor, Script(InteractQuestMembers.ClassPath), 0UL, component(names))),
            ],
            importedPackages: [.. s_assets.Select(AssetPath)],
            importedHashes: [1],
            imports: [.. s_assets.Select((_, index) => Import(index))],
            extraNames: s_names));
        CookedPackage[] packages = [cell, Asset(Limited, limited: true), Asset(AlsoLimited, limited: true), Asset(Free, limited: false)];
        Dictionary<PackageObjectIndex, string> scripts = new[] { InteractQuestMembers.ClassPath, QuestClass, DoorClasses.InteractionClass }.ToDictionary(PackageObjectIndex.FromScriptPath);
        PackageCache cache = new(path => packages.SingleOrDefault(package => package.Name == path), scripts.GetValueOrDefault);
        QuestObjectReader reader = new(new MapRuleSources(cache, ScriptLayouts.Current), new SceneResolver(cache, (_, _) => null));
        reader.ReadLevel(CellPath, cell);
        return reader.Build();
    }

    private static CookedPackage Asset(string name, bool limited) => CookedPackage.Parse(SyntheticArchives.Package(AssetPath(name),
        [(name, PackageObjectIndex.Null, Script(QuestClass), 1, limited ? [.. Header(Limits), 1] : Header())]));

    // One target interaction: a struct holding a component selection, which names the component.
    private static byte[] Target(int names, string component) =>
        [.. BitConverter.GetBytes(1), .. Header(0), .. Header(SelectedComponent), .. Name(names + Array.IndexOf(s_names, component))];

    private static byte[] Assets(params string[] assets) =>
        [.. BitConverter.GetBytes(assets.Length), .. assets.SelectMany(asset => ImportReference(Array.IndexOf(s_assets, asset)))];

    private static string AssetPath(string name) => $"/Game/Synthetic/{name}";

    private static PackageObjectIndex Script(string path) => PackageObjectIndex.FromScriptPath(path);
}
