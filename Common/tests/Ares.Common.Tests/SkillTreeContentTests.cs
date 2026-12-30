using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Game.Experience;
using Ares.Common.Game.Skills;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Tests;

/// <summary><c>skill-tree.json</c> in a content folder, checked against made-up skills and, for the shipped tree, against the game's.</summary>
public sealed class SkillTreeContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-skill-tree-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void A_tree_of_the_games_skills_is_read_with_its_points()
    {
        SkillTree tree = Read(2, SyntheticSkills.Tree, 3);

        Assert.Equal((2, 3), (tree.PointsPerLevel, tree.FirstRoundPoints));
        Assert.Equal(JsonSerializer.Serialize(SyntheticSkills.Tree), JsonSerializer.Serialize(tree.Table));
    }

    [Theory]
    [InlineData("points", "pointsPerLevel")]
    [InlineData("first round points", "firstRoundPoints")]
    [InlineData("node twice", "there twice")]
    [InlineData("skill twice", "two nodes have skill")]
    [InlineData("unknown skill", "game data does not have")]
    [InlineData("category", "Conditioning, Mobility, Survival")]
    [InlineData("rank", "maxLevel of 1 to 3")]
    [InlineData("one-way link", "name it back")]
    [InlineData("missing parent", "name it back")]
    [InlineData("root", "rootNodeIds")]
    [InlineData("unknown root", "rootNodeIds")]
    [InlineData("two roots", "rootNodeIds")]
    [InlineData("circle", "can never be unlocked")]
    [InlineData("all parents in a circle", "can never be unlocked")]
    [InlineData("group node", "in no other group")]
    [InlineData("shared group node", "in no other group")]
    [InlineData("group points", "minTotalInvestmentOverridePerUnlock")]
    [InlineData("group size", "maxSelectable")]
    public void A_tree_that_contradicts_itself_or_the_game_is_refused(string fault, string named)
    {
        SkillTreeTable tree = SyntheticSkills.Tree;
        SkillTreeNode strength = tree.Nodes[0];
        SkillTreeNodeGroup group = tree.Groups[0];
        SkillTreeTable broken = fault switch
        {
            "node twice" => tree with { Nodes = [.. tree.Nodes, tree.Nodes[1]] },
            "skill twice" => tree with { Nodes = [.. tree.Nodes, strength with { NodeId = 1 }] },
            "unknown skill" => tree with { Nodes = [strength with { CharacterSkillId = 1 }, .. tree.Nodes.Skip(1)] },
            "category" => tree with { Nodes = [strength with { Category = "Augment" }, .. tree.Nodes.Skip(1)] },
            "rank" => tree with { Nodes = [strength with { MaxLevel = 4 }, .. tree.Nodes.Skip(1)] },
            "one-way link" => tree with { Nodes = [strength with { ChildNodeIds = null }, .. tree.Nodes.Skip(1)] },
            "missing parent" => tree with { Nodes = [.. tree.Nodes.Skip(1)] },
            "root" => tree with { RootNodeIds = [] },
            "unknown root" => tree with { RootNodeIds = [1] },
            "two roots" => new SkillTreeTable([], [Alone(tree.Nodes[0]), Alone(tree.Nodes[1])], [tree.Nodes[0].NodeId, tree.Nodes[1].NodeId]),
            // Landing and Whistle only lead to each other; Strength is a root alone.
            "circle" => new SkillTreeTable([],
                [Alone(strength), Between(tree.Nodes[1], tree.Nodes[2].NodeId), Between(tree.Nodes[2], tree.Nodes[1].NodeId)], tree.RootNodeIds),
            // Landing follows Strength, but also needs Whistle, which follows Landing.
            "all parents in a circle" => new SkillTreeTable([],
                [
                    strength with { ChildNodeIds = [tree.Nodes[1].NodeId] },
                    tree.Nodes[1] with { ParentNodeIds = [strength.NodeId, tree.Nodes[2].NodeId], ChildNodeIds = [tree.Nodes[2].NodeId], RequireAllParents = true },
                    Between(tree.Nodes[2], tree.Nodes[1].NodeId),
                ], tree.RootNodeIds),
            "group node" => tree with { Groups = [group with { NodeIds = [SyntheticSkills.WhistleNode, 1] }] },
            "shared group node" => tree with { Groups = [group, group with { GroupId = 1 }] },
            "group points" => tree with { Groups = [group with { MinTotalInvestmentOverridePerUnlock = [3, 4] }] },
            "group size" => tree with { Groups = [group with { MaxSelectable = 3, MinTotalInvestmentOverridePerUnlock = [3, 4, 5] }] },
            _ => tree,
        };

        AresContentException error = Assert.Throws<AresContentException>(() => Read(fault == "points" ? -1 : 1, broken, fault == "first round points" ? -1 : 0));

        Assert.Contains(AresContent.SkillTreeFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(named, error.Message, StringComparison.Ordinal);
        return;

        static SkillTreeNode Alone(SkillTreeNode node) => node with { ParentNodeIds = null, ChildNodeIds = null };
        static SkillTreeNode Between(SkillTreeNode node, long other) => node with { ParentNodeIds = [other], ChildNodeIds = [other] };
    }

    [Fact]
    public void Null_documents_and_missing_tree_collections_are_refused()
    {
        CharacterSkillCatalog skills = new SyntheticGameData().Build().Skills;
        SkillTreeDocument valid = new(1, 0, SyntheticSkills.Tree);
        Func<string, AresContentException> invalid = message => new AresContentException(message);

        Assert.Throws<ArgumentNullException>(() => SkillTreeContent.Resolve(null!, skills, invalid));
        Assert.Throws<ArgumentNullException>(() => SkillTreeContent.Resolve(valid, null!, invalid));
        Assert.Throws<ArgumentNullException>(() => SkillTreeContent.Resolve(valid, skills, null!));
        Assert.Contains("tree must define", Assert.Throws<AresContentException>(() => SkillTreeContent.Resolve(valid with { Tree = null! }, skills, invalid)).Message);
        Assert.Contains("tree must define", Assert.Throws<AresContentException>(() => SkillTreeContent.Resolve(valid with { Tree = SyntheticSkills.Tree with { Nodes = null! } }, skills, invalid)).Message);
        Assert.Contains("tree must define", Assert.Throws<AresContentException>(() => SkillTreeContent.Resolve(valid with { Tree = SyntheticSkills.Tree with { Groups = null! } }, skills, invalid)).Message);
        Assert.Contains("tree must define", Assert.Throws<AresContentException>(() => SkillTreeContent.Resolve(valid with { Tree = SyntheticSkills.Tree with { RootNodeIds = null! } }, skills, invalid)).Message);
    }

    [RealDataFact]
    public void The_shipped_tree_is_the_games_48_skills_in_three_branches()
    {
        SkillTree tree = ShippedContent.Value.SkillTree(RealGameData.Data);

        // A player of the highest level has 76 points: one per level and the first round's.
        ExperienceLevels levels = ShippedContent.Value.Experience.Levels;
        long highest = levels.Totals[^1];
        Assert.Equal((76, 1, 0), (tree.PointsEarned(levels.At(highest), highest), tree.PointsEarned(levels.At(1), 1), tree.PointsEarned(levels.At(0), 0)));
        Assert.Equal((48, 6, 3), (tree.Table.Nodes.Count, tree.Table.Groups.Count, tree.Table.RootNodeIds.Count));
        Assert.All(tree.Table.Nodes.GroupBy(node => node.Category), branch => Assert.Equal(16, branch.Count()));
    }

    private SkillTree Read(int pointsPerLevel, SkillTreeTable tree, int firstRoundPoints)
    {
        ShippedContent.CopyTo(_directory);
        File.WriteAllText(Path.Combine(_directory, AresContent.SkillTreeFile), JsonSerializer.Serialize(new { pointsPerLevel, firstRoundPoints, tree }));
        return AresContent.Load(_directory).SkillTree(new SyntheticGameData().Build());
    }
}
