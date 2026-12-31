using System.Globalization;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Codex;

/// <summary>Checks the Codex of <c>content/codex.json</c> and reads what unlocks its texts.</summary>
internal static class CodexContent
{
    private const string AreaParameter = "POIVolume";
    private const string TargetParameter = "Target";
    private const string ItemParameter = "Item";
    private const string ByParameter = "Instigator";
    private const string TargetKindParameter = "EnemyTargetType";
    private const string ByKindParameter = "InstigatorTargetType";
    private const string Arcs = "1";
    private const string Raiders = "2";

    // The parameters of each kind of goal that ARES knows: the one that names what the goal is about, one that names an item, and
    // one that says whether it is about ARCs or raiders.
    private static readonly Dictionary<string, (string? Target, string? Item, string? Kind)> s_goals = new(StringComparer.Ordinal)
    {
        [CodexObjectiveTypes.Damage] = (TargetParameter, ItemParameter, TargetKindParameter),
        [CodexObjectiveTypes.Extract] = (null, null, null),
        [CodexObjectiveTypes.Interact] = (TargetParameter, null, null),
        [CodexObjectiveTypes.KillEnemy] = (TargetParameter, ItemParameter, null),
        [CodexObjectiveTypes.Obtain] = (null, ItemParameter, null),
        [CodexObjectiveTypes.Ping] = (TargetParameter, null, null),
        [CodexObjectiveTypes.ReceiveDamage] = (ByParameter, ItemParameter, ByKindParameter),
        [CodexObjectiveTypes.Use] = (null, ItemParameter, null),
        [CodexObjectiveTypes.VisitPoi] = (AreaParameter, null, null),
    };

    /// <summary>The checked Codex, with the keys of its texts.</summary>
    /// <exception cref="AresContentException">The Codex contradicts itself or asks for something ARES does not know.</exception>
    internal static CodexDefinition Resolve(CodexTable file, Func<string, AresContentException> invalid)
    {
        if (NullIn(file) is { } list)
        {
            throw invalid($"has a null in the {list}");
        }

        CodexSubcategory[] subcategories = [.. file.Categories.SelectMany(category => category.SubCategories)];
        CodexEntry[] entries = [.. subcategories.SelectMany(subcategory => subcategory.Entries)];
        CodexBlock[] blocks = [.. entries.SelectMany(entry => entry.Blocks)];

        // Texts of every level go by the id alone, and accounts keep the texts' ids.
        IEnumerable<int> ids =
        [
            .. file.Categories.Select(category => category.Id), .. subcategories.Select(subcategory => subcategory.Id), .. entries.Select(entry => entry.Id),
            .. blocks.Select(block => block.Id), .. blocks.SelectMany(block => block.TextEntries).Select(text => text.Id),
        ];
        if (ids.GroupBy(id => id).FirstOrDefault(group => group.Key <= 0 || group.Count() > 1) is { } repeated)
        {
            throw invalid($"has id {repeated.Key} twice, or it is not above 0");
        }

        HashSet<int> known = [.. entries.Select(entry => entry.Id)];
        foreach (CodexEntry entry in entries)
        {
            if (entry.RelatedEntries.Where(related => !known.Contains(related)).Cast<int?>().FirstOrDefault() is { } unknown)
            {
                throw invalid($"entry {entry.Id} ({entry.HumanId}) points to entry {unknown}, which there is not");
            }
        }

        return new CodexDefinition(CodexTexts.WithKeys(file),
            [.. entries.SelectMany(entry => entry.Blocks.SelectMany(block => block.TextEntries), (entry, text) => Text(entry, text, invalid))]);
    }

    // The list with a null in it, or null when there is none.
    private static string? NullIn(CodexTable file)
    {
        return Holds(file.Categories) ? "categories"
            : file.Categories.Any(category => Holds(category.SubCategories)) ? "subCategories"
            : file.Categories.SelectMany(category => category.SubCategories).Any(subcategory => Holds(subcategory.Entries)) ? "entries"
            : Entries().Any(entry => Holds(entry.Blocks)) ? "blocks"
            : Entries().SelectMany(entry => entry.Blocks).Any(block => Holds(block.TextEntries)) ? "textEntries"
            : Entries().SelectMany(entry => entry.Blocks).SelectMany(block => block.TextEntries).Any(text => Holds(text.UnlockObjective.Parameters)) ? "parameters"
            : null;

        IEnumerable<CodexEntry> Entries() => file.Categories.SelectMany(category => category.SubCategories).SelectMany(subcategory => subcategory.Entries);

        static bool Holds(IEnumerable<object?> list) => list.Contains(null);
    }

    private static CodexTextDefinition Text(CodexEntry entry, CodexText text, Func<string, AresContentException> invalid)
    {
        CodexUnlockObjective objective = text.UnlockObjective;
        CodexUnlockQuest quest = text.UnlockQuest;
        if (quest.UnlockOn is not (CodexQuestSteps.Accept or CodexQuestSteps.Complete))
        {
            throw Wrong($"must have an unlockOn of {CodexQuestSteps.Accept} or {CodexQuestSteps.Complete}");
        }

        if (objective.Type.Length > 0 && quest.QuestId != 0)
        {
            throw Wrong("has both an unlockObjective and an unlockQuest, which is not supported yet");
        }

        return new CodexTextDefinition(text.Id, entry.HumanId, objective.Type.Length > 0 ? Goal(objective, Wrong) : null, quest.QuestId, quest.UnlockOn == CodexQuestSteps.Accept);

        AresContentException Wrong(string problem) => invalid($"text {text.Id} of {entry.HumanId} {problem}");
    }

    private static CodexGoal Goal(CodexUnlockObjective objective, Func<string, AresContentException> invalid)
    {
        if (!s_goals.TryGetValue(objective.Type, out (string? Target, string? Item, string? Kind) known))
        {
            throw invalid($"has the unknown unlockObjective {objective.Type} (known: {string.Join(", ", s_goals.Keys)})");
        }

        if (objective.Parameters.GroupBy(parameter => parameter.Name, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1) is { } twice)
        {
            throw invalid($"has the parameter {twice.Key} twice");
        }

        CodexGoal goal = new(objective.Type, 0, 0, Raiders: false);
        foreach ((string name, string value) in objective.Parameters)
        {
            // What a goal leaves open is empty, or false for a yes or no.
            if (value is "" or "false")
            {
                continue;
            }

            if (name == known.Target)
            {
                goal = goal with { Target = Number(name, value) };
            }
            else if (name == known.Item)
            {
                goal = goal with { Item = Number(name, value) };
            }
            else if (name == known.Kind && value is Arcs or Raiders)
            {
                goal = goal with { Raiders = value == Raiders };
            }
            else
            {
                throw invalid($"has the parameter {name} with the value {value}, which is not supported yet");
            }
        }

        // Raiders have no type to name, and anything would do for a goal that names nothing.
        bool names = objective.Type is CodexObjectiveTypes.Obtain or CodexObjectiveTypes.Use ? goal.Item != 0 : goal.Target != 0;
        return objective.Type == CodexObjectiveTypes.Extract || names != goal.Raiders ? goal
            : throw invalid($"must name what it is about in the parameter {known.Target ?? known.Item}, except raiders");

        long Number(string name, string value) => long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number) ? number
            : throw invalid($"has the parameter {name} with the value {value}, which is no whole number");
    }
}
