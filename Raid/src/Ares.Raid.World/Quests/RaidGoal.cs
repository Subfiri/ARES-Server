using Ares.Common.Game.Quests;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Quests;

/// <summary>What a goal of a quest asks a raider to do.</summary>
public enum RaidGoalKind
{
    /// <summary>Something this raid does not count.</summary>
    None,

    /// <summary>To set foot in a place.</summary>
    Visit,

    /// <summary>To use an object.</summary>
    Use,

    /// <summary>To destroy ARCs.</summary>
    Kill,

    /// <summary>To own items. The player's account counts it; the raid shows their client what they have, and never reports it.</summary>
    Own,

    /// <summary>To damage ARCs, raiders of other squads, or both.</summary>
    Damage,

    /// <summary>To break parts off ARCs.</summary>
    BreakPart,

    /// <summary>To ping something, or something in a place.</summary>
    Ping,

    /// <summary>To heal other raiders.</summary>
    Heal,

    /// <summary>To take a photo of something.</summary>
    Photo,

    /// <summary>To get out of raids, from anywhere.</summary>
    Extract,

    /// <summary>To hit ARCs, raiders of other squads, or both with something thrown, whether it hurts or not.</summary>
    Hit,

    /// <summary>To do as much damage as possible with a single one of an item.</summary>
    DamageAtOnce,

    /// <summary>To destroy as many ARCs as possible with a single one of an item.</summary>
    KillAtOnce,

    /// <summary>To damage ARCs while standing on one.</summary>
    DamageRiding,

    /// <summary>To take damage from an ARC or from lightning.</summary>
    TakeDamage,
}

/// <summary>Which way the camera of a photo has to look (<c>CameraMode</c>).</summary>
public enum PhotoDirection
{
    /// <summary>Any way.</summary>
    Any = 0,

    /// <summary>Away from the raider.</summary>
    Ahead = 1,

    /// <summary>At the raider: a selfie.</summary>
    Selfie = 2,
}

/// <summary>A goal of a quest with its parameters read. The ids are those the game gives its assets and tags.</summary>
/// <param name="Id">The goal's id, which clients know it by.</param>
/// <param name="Kind">What to do.</param>
/// <param name="Amount">How often, or how much.</param>
public sealed record RaidGoal(int Id, RaidGoalKind Kind, int Amount)
{
    private const string TargetParameter = "Target";
    private const string PartParameter = "ConstructablePart";
    private const string SquadParameter = "SquadMatesCount";
    private const string NoSquadDamageParameter = "ExcludeSquadDamage";
    private const string NoSquadHealingParameter = "ExcludeSquadProgress";
    private const string SquadHealedParameter = "IncludeHealingSquadMembers";
    private const string FirstUseParameter = "MustBeFirstInteraction";
    private const string RepeatsParameter = "AllowRepeatInteractions";
    private const string ExtractionParameter = "ExtractionRequired";
    private const string DamagedParameter = "EnemyTargetType";
    private const string PhotoPlaceParameter = "POIVolumeFilter";
    private const string PhotoDirectionParameter = "CameraMode";
    private const string SquadPhotosParameter = "SquadMatePhotosCount";
    private const string MountParameter = "ARCtoStandOn";
    private const string SparesMountParameter = "ExcludeStandingOnTargetDamage";
    private const string AttackerParameter = "Instigator";
    private const string SurroundingsParameter = "EnvironmentalDamageSource";

    // The bits of that parameter (EEnemyTargetType: ARC, Player, Both).
    private const long DamagedArcs = 1;
    private const long DamagedRaiders = 2;

    /// <summary>What it is about: the place to visit, what using the object counts as, the ARC, the one that hurts the raider, or what to ping or take a photo of; 0 for anything.</summary>
    public long Target { get; private init; }

    /// <summary>The place it has to happen in; 0 for anywhere.</summary>
    public long Place { get; private init; }

    /// <summary>The item to own, or the one it has to be done with; 0 for any.</summary>
    public long Item { get; private init; }

    /// <summary>The part to break off.</summary>
    public long Part { get; private init; }

    /// <summary>Whether it counts for the player when a squadmate does it.</summary>
    public bool SquadCounts { get; private init; }

    /// <summary>Whether damage to ARCs counts.</summary>
    public bool ArcDamageCounts { get; private init; }

    /// <summary>Whether damage to raiders of other squads counts.</summary>
    public bool RaiderDamageCounts { get; private init; }

    /// <summary>Whether a use only counts when nobody used the object before.</summary>
    public bool FirstUseOnly { get; private init; }

    /// <summary>Whether using the same object again counts again.</summary>
    public bool RepeatsCount { get; private init; }

    /// <summary>Whether the player only keeps it when they get out of the raid.</summary>
    public bool NeedsExtraction { get; private init; }

    /// <summary>Whether healing the player's own squad counts.</summary>
    public bool SquadHealed { get; private init; }

    /// <summary>Which way the camera has to look for a photo to count.</summary>
    public PhotoDirection PhotoDirection { get; private init; }

    /// <summary>The ARC to stand on.</summary>
    public long Mount { get; private init; }

    /// <summary>Whether damage to the ARC the player stands on does not count.</summary>
    public bool SparesMount { get; private init; }

    /// <summary>Whether it is about the damage of lightning.</summary>
    public bool Lightning { get; private init; }

    /// <summary>Whether it counts as done once its turn comes, because raids can't count it yet. The player's account does the same; the raid never reports it.</summary>
    public bool NotCounted { get; private init; }

    /// <summary>Reads a goal's parameters.</summary>
    /// <param name="goal">The goal, no group.</param>
    /// <param name="map">Asset id of the raid's map (<see cref="RaidMap.LocationAssetId"/>); null when the game has none for it.</param>
    /// <param name="condition">Asset id of the map condition the raid is under; null for none.</param>
    /// <returns>The goal. A raid on a map or under a map condition it is not for counts nothing for it, except what the player owns.</returns>
    public static RaidGoal Of(QuestGoal goal, long? map = null, long? condition = null)
    {
        RaidGoal read = Read(goal);
        bool counts = read.Kind == RaidGoalKind.Own
            || ((map is not { } here || goal.Action!.MapIds is not { Count: > 0 } maps || maps.Contains(here)) && (goal.MapCondition is null || goal.MapCondition == condition));
        return counts ? read : read with { Kind = RaidGoalKind.None };
    }

    private static RaidGoal Read(QuestGoal goal)
    {
        ArgumentNullException.ThrowIfNull(goal);
        QuestAction action = goal.Action ?? throw new ArgumentException("A group of goals asks for nothing itself", nameof(goal));
        RaidGoal read = new(goal.Id, RaidGoalKind.None, action.Amount)
        {
            Target = action.Number(TargetParameter),
            Place = action.Number(QuestParameters.Area),
            Item = action.Number(QuestParameters.Item),
            SquadCounts = action.Flag(SquadParameter),
            NotCounted = goal.NotCounted,
        };
        return action.Type switch
        {
            QuestActionTypes.VisitPoi => read with
            {
                Kind = RaidGoalKind.Visit,
                Target = read.Place,
                Place = 0,
                SquadCounts = action.Flag(SquadParameter, missing: true),
                NeedsExtraction = action.Flag(ExtractionParameter),
            },
            QuestActionTypes.Interact => read with { Kind = RaidGoalKind.Use, FirstUseOnly = action.Flag(FirstUseParameter), RepeatsCount = action.Flag(RepeatsParameter) },
            QuestActionTypes.KillEnemy => read with { Kind = RaidGoalKind.Kill, SquadCounts = true },
            QuestActionTypes.Obtain or QuestActionTypes.Deliver => read with { Kind = RaidGoalKind.Own },
            QuestActionTypes.Damage => Harms(RaidGoalKind.Damage),
            QuestActionTypes.DamageInstance => Harms(RaidGoalKind.Hit),
            QuestActionTypes.MaxDamage => Harms(RaidGoalKind.DamageAtOnce),
            QuestActionTypes.MultiKill => read with { Kind = RaidGoalKind.KillAtOnce, SquadCounts = true },
            QuestActionTypes.DamageWhileStandingOnArc => Harms(RaidGoalKind.DamageRiding) with
            {
                Mount = action.Number(MountParameter),
                SparesMount = action.Flag(SparesMountParameter),
            },
            // Of the surroundings, the game only asks for lightning.
            QuestActionTypes.ReceiveDamage when action.Number(AttackerParameter) is not 0 and var attacker => read with { Kind = RaidGoalKind.TakeDamage, Target = attacker },
            QuestActionTypes.ReceiveDamage when action.Number(SurroundingsParameter) != 0 => read with { Kind = RaidGoalKind.TakeDamage, Lightning = true },
            QuestActionTypes.DestroyConstructablePart => read with { Kind = RaidGoalKind.BreakPart, Part = action.Number(PartParameter) },
            QuestActionTypes.Ping => read with { Kind = RaidGoalKind.Ping, SquadCounts = false },
            QuestActionTypes.HealInstance => read with
            {
                Kind = RaidGoalKind.Heal,
                SquadCounts = !action.Flag(NoSquadHealingParameter),
                SquadHealed = action.Flag(SquadHealedParameter),
            },
            // Which exit it has to be is not read: none asks for a place.
            QuestActionTypes.Extract when read.Place == 0 => read with { Kind = RaidGoalKind.Extract, SquadCounts = false },
            QuestActionTypes.Photo => read with
            {
                Kind = RaidGoalKind.Photo,
                Place = action.Number(PhotoPlaceParameter),
                SquadCounts = action.Flag(SquadPhotosParameter),
                PhotoDirection = (PhotoDirection)action.Number(PhotoDirectionParameter),
            },
            _ => read,
        };

        // Done to ARCs, raiders of other squads or both; one that says neither counts nothing.
        RaidGoal Harms(RaidGoalKind kind)
        {
            long damaged = action.Number(DamagedParameter);
            return (damaged & (DamagedArcs | DamagedRaiders)) == 0 ? read : read with
            {
                Kind = kind,
                SquadCounts = !action.Flag(NoSquadDamageParameter),
                ArcDamageCounts = (damaged & DamagedArcs) != 0,
                RaiderDamageCounts = (damaged & DamagedRaiders) != 0,
            };
        }
    }
}
