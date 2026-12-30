using System.Text.Json.Serialization;
using Ares.Common.Game.Skills;
using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Skills;

namespace Ares.Common.Game.Content;

/// <summary><c>skill-tree.json</c> (see <see cref="SkillTree"/>).</summary>
/// <param name="PointsPerLevel">Skill points each player level gives.</param>
/// <param name="FirstRoundPoints">Skill points a player's first round gives.</param>
/// <param name="Tree">The tree, in the backend's wire format.</param>
internal sealed record SkillTreeDocument(
    [property: JsonPropertyName("pointsPerLevel")] int PointsPerLevel,
    [property: JsonPropertyName("firstRoundPoints")] int FirstRoundPoints,
    [property: JsonPropertyName("tree")] SkillTreeTable Tree);

/// <summary>Checks <c>skill-tree.json</c>.</summary>
internal static class SkillTreeContent
{
    /// <summary>The most points a level or the first round can give, far above what the tree takes.</summary>
    private const int MaximumPoints = 1000;

    /// <summary>The branches the client draws, by the name a node's category has.</summary>
    private static readonly string[] s_categories =
        [nameof(CharacterSkillCategory.Conditioning), nameof(CharacterSkillCategory.Mobility), nameof(CharacterSkillCategory.Survival)];

    /// <summary>The skill tree of the file, checked against itself and the game's skills.</summary>
    /// <param name="document">The file.</param>
    /// <param name="skills">The game's skills.</param>
    /// <param name="invalid">Creates the error for a problem.</param>
    /// <exception cref="AresContentException">The tree contradicts itself or names a skill the game data does not have.</exception>
    public static SkillTree Resolve(SkillTreeDocument document, CharacterSkillCatalog skills, Func<string, AresContentException> invalid)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(skills);
        ArgumentNullException.ThrowIfNull(invalid);
        if (document.PointsPerLevel is < 0 or > MaximumPoints || document.FirstRoundPoints is < 0 or > MaximumPoints)
        {
            throw invalid($"pointsPerLevel and firstRoundPoints must be 0 to {MaximumPoints}");
        }

        if (document.Tree is not { } tree || tree.Nodes is null || tree.RootNodeIds is null || tree.Groups is null
            || tree.Nodes.Any(node => node is null) || tree.Groups.Any(group => group is null))
        {
            throw invalid("tree must define non-null nodes, rootNodeIds, and groups without null entries");
        }

        if (tree.Nodes.GroupBy(node => node.NodeId).FirstOrDefault(nodes => nodes.Count() > 1) is { } twice)
        {
            throw invalid($"node {twice.Key} is there twice");
        }

        if (tree.Nodes.GroupBy(node => node.CharacterSkillId).FirstOrDefault(nodes => nodes.Count() > 1) is { } shared)
        {
            throw invalid($"two nodes have skill {shared.Key}");
        }

        Dictionary<long, SkillTreeNode> nodes = tree.Nodes.ToDictionary(node => node.NodeId);
        foreach (SkillTreeNode node in tree.Nodes)
        {
            CheckNode(node, nodes, skills, invalid);
        }

        // The client walks each branch down from its root; a node without parents that is no root would never show.
        if (!tree.RootNodeIds.Order().SequenceEqual(tree.Nodes.Where(node => node.ParentNodeIds is null or []).Select(node => node.NodeId).Order())
            || tree.RootNodeIds.DistinctBy(root => nodes[root].Category).Count() != tree.RootNodeIds.Count)
        {
            throw invalid("rootNodeIds must name the one node of each branch that has no parents");
        }

        if (OutOfReach(tree) is { } cut)
        {
            throw invalid($"node {cut.NodeId} can never be unlocked: no way of parents leads to it from the root of its branch");
        }

        HashSet<long> grouped = [];
        foreach (SkillTreeNodeGroup group in tree.Groups)
        {
            CheckGroup(group, nodes, grouped, invalid);
        }

        return new SkillTree(tree, document.PointsPerLevel, document.FirstRoundPoints);
    }

    // A node no order of unlocking leads to, as nodes that are only each other's parents; null when there is none.
    private static SkillTreeNode? OutOfReach(SkillTreeTable tree)
    {
        HashSet<long> reached = [.. tree.RootNodeIds];
        List<SkillTreeNode> left = [.. tree.Nodes.Where(node => !reached.Contains(node.NodeId))];
        while (left.RemoveAll(node => (node.RequireAllParents ? node.ParentNodeIds!.All(reached.Contains) : node.ParentNodeIds!.Any(reached.Contains)) && reached.Add(node.NodeId)) > 0)
        {
        }

        return left.FirstOrDefault();
    }

    private static void CheckNode(SkillTreeNode node, Dictionary<long, SkillTreeNode> nodes, CharacterSkillCatalog skills, Func<string, AresContentException> invalid)
    {
        if (!s_categories.Contains(node.Category, StringComparer.Ordinal))
        {
            throw invalid($"node {node.NodeId} has category {node.Category}; the categories are {string.Join(", ", s_categories)}");
        }

        if (skills.Find(node.CharacterSkillId) is not { } skill)
        {
            throw invalid($"node {node.NodeId} has skill {node.CharacterSkillId}, which the game data does not have");
        }

        if (node.MaxLevel < 1 || node.MaxLevel > skill.MaxLevel || node.MinTotalInvestment < 0)
        {
            throw invalid($"node {node.NodeId} ({skill.DisplayName}) needs a maxLevel of 1 to {skill.MaxLevel} and a minTotalInvestment of zero or more");
        }

        if (!Linked(node.ParentNodeIds, parent => parent.ChildNodeIds) || !Linked(node.ChildNodeIds, child => child.ParentNodeIds))
        {
            throw invalid($"node {node.NodeId} ({skill.DisplayName}) needs parents and children that are nodes of its branch and name it back");
        }

        return;

        bool Linked(IReadOnlyList<long>? ids, Func<SkillTreeNode, IReadOnlyList<long>?> back) => ids is null || ids.Distinct().Count() == ids.Count
            && ids.All(id => nodes.TryGetValue(id, out SkillTreeNode? other) && other.Category == node.Category && back(other)?.Contains(node.NodeId) == true);
    }

    private static void CheckGroup(SkillTreeNodeGroup group, Dictionary<long, SkillTreeNode> nodes, HashSet<long> grouped, Func<string, AresContentException> invalid)
    {
        if (group.NodeIds.Any(id => !nodes.ContainsKey(id) || !grouped.Add(id)) || group.NodeIds.Select(id => nodes[id].Category).Distinct().Count() != 1)
        {
            throw invalid($"group {group.GroupId} must hold nodes of one branch that are in no other group");
        }

        // The client reads the branch points of the next node to take by how many are taken.
        if (group.MaxSelectable < 1 || group.MaxSelectable > group.NodeIds.Count || group.MinTotalInvestmentOverridePerUnlock.Count != group.MaxSelectable
            || group.MinTotalInvestmentOverridePerUnlock.Any(points => points < 0))
        {
            throw invalid($"group {group.GroupId} needs a maxSelectable of 1 to {group.NodeIds.Count} and as many minTotalInvestmentOverridePerUnlock values of zero or more");
        }
    }
}
