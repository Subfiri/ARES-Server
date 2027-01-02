using System.Globalization;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.Registry;
using Ares.Structs.Game.World;
using Members = Ares.Structs.Game.World.LightningStormMembers;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads the lightning of the rounds that have it (<see cref="LightningStorm"/>): the settings of the actor that brings it,
/// and what its strikes do.
/// </summary>
/// <param name="rules">The packages and script layouts.</param>
/// <param name="sources">The same with the item registry, for the strikes' effects.</param>
internal sealed class LightningStormReader(MapRuleSources rules, ItemSources sources)
{
    private const string MetaDataAssetClass = "/Script/EmbarkUI.UIMetaDataAsset";
    private const string MapConditionMetaDataItemClass = "/Script/Angelscript.UIMapConditionMetaDataItem";
    private const string PersistenceMember = "PersistenceDataAsset";
    private const string LoadoutRequirementMember = "LoadoutRequirement";

    private readonly DamageEffectReader _effects = new(sources);
    private readonly ArcExplosionReader _explosions = new(sources);
    private readonly Lazy<HashSet<long>> _noFreeLoadout = new(() => NoFreeLoadoutAssetIds(sources));

    /// <summary>The round configuration of asset package <paramref name="package"/> with its lightning and loadout restriction, if it has any.</summary>
    /// <exception cref="InvalidDataException">The settings do not decode as expected.</exception>
    public RoundConfiguration Read(string package)
    {
        RoundConfiguration round = RoundReader.Read(rules, package);
        if (_noFreeLoadout.Value.Contains(round.AssetId))
        {
            round = round with { NoFreeLoadout = true };
        }

        RoundActor[] storms = [.. (round.Actors ?? []).Where(actor => actor.ScriptClass == Members.ActorClass)];
        return storms.Length switch
        {
            0 => round,
            1 => round with { Lightning = Storm(storms[0]) },
            _ => throw new InvalidDataException($"{package}: more than one actor of {Members.ActorClass}"),
        };
    }

    /// <summary>Asset ids of map conditions whose <c>UUIMapConditionMetaDataItem</c> sets <c>NoFreeLoadoutAllowed</c>.</summary>
    private static HashSet<long> NoFreeLoadoutAssetIds(ItemSources sources)
    {
        HashSet<long> restricted = [];
        foreach (RegistryAsset asset in sources.AssetsOf(MetaDataAssetClass))
        {
            if (sources.Packages.Load(asset.PackageName) is not { } package)
            {
                continue;
            }

            foreach (ZenExport export in package.Exports.Where(export => export.Class.Kind == PackageObjectKind.ScriptImport
                && sources.Packages.ScriptPath(export.Class) == MapConditionMetaDataItemClass))
            {
                PropertyBag values = PropertyReader.ReadPrefix(package, CookedPackage.StartOf(export), sources.ChainOf(new ExportRef(package, export)), out _);
                if (values.Get(PersistenceMember, new ObjectReference(0)) is not { IsNull: false } persistence
                    || sources.PersistenceIdOf(ItemSources.ImportedPackage(package, persistence)) is not { } assetId
                    || !values.Contains(LoadoutRequirementMember))
                {
                    continue;
                }

                object raw = values.Get<object>(LoadoutRequirementMember);
                bool noFreeLoadout = raw is string text
                    ? text.EndsWith("NoFreeLoadoutAllowed", StringComparison.Ordinal)
                    : Convert.ToInt64(raw, System.Globalization.CultureInfo.InvariantCulture) == 1;
                if (noFreeLoadout)
                {
                    restricted.Add(assetId);
                }
            }
        }

        return restricted;
    }

    private LightningStorm Storm(RoundActor actor)
    {
        int dot = actor.Class.LastIndexOf('.');
        ExportRef defaults = rules.Export(actor.Class[..dot], $".Default__{actor.Class[(dot + 1)..]}");
        ExportRef settings = rules.Asset(defaults, Members.Config);
        ExportRef impact = rules.Asset(settings, Members.ImpactEffect);
        PropertyBag bag = rules.Members(settings, Members.Numbers);
        LightningStorm script = new(new LightningImpact(impact.Path, _effects.Read(impact), _explosions.Area(rules.Asset(settings, Members.ImpactArea))));
        return script with
        {
            WarningSeconds = Number(Members.Warning, script.WarningSeconds),
            StrikeSpreadSeconds = Number(Members.StrikeSpread, script.StrikeSpreadSeconds),
            SquareSize = (int)Positive(Members.SquareSize, script.SquareSize),
            MostStorms = (int)Number(Members.MostStorms, script.MostStorms),
            StormEverySeconds = Positive(Members.StormEvery, script.StormEverySeconds),
            StormSeconds = Range(Members.StormLeast, Members.StormMost, script.StormSeconds),
            BoltEverySeconds = Range(Members.BoltEveryLeast, Members.BoltEveryMost, script.BoltEverySeconds),
            StormOffset = Number(Members.StormOffset, script.StormOffset),
            FewestStrikes = (int)Positive(Members.FewestStrikes, script.FewestStrikes),
            MostStrikes = (int)Positive(Members.MostStrikes, script.MostStrikes),
            BoltRadius = Positive(Members.BoltRadius, script.BoltRadius),
            PlayerChance = Number(Members.PlayerChance, script.PlayerChance),
            ArcChance = Number(Members.ArcChance, script.ArcChance),
            MostPlayers = (int)Number(Members.MostPlayers, script.MostPlayers),
            MostArcs = (int)Number(Members.MostArcs, script.MostArcs),
            ArcReach = Number(Members.ArcReach, script.ArcReach),
            ArcCooldownSeconds = Number(Members.ArcCooldown, script.ArcCooldownSeconds),
            SafeSeconds = Number(Members.Safe, script.SafeSeconds),
            WideSeconds = Number(Members.Wide, script.WideSeconds),
            StandingMiss = Range(Members.StandingMissLeast, Members.StandingMissMost, script.StandingMiss),
            WideMiss = Range(Members.WideMissLeast, Members.WideMissMost, script.WideMiss),
            MostLead = Number(Members.MostLead, script.MostLead),
            LeadDegrees = Range(Members.LeadLeast, Members.LeadMost, script.LeadDegrees),
            LongRespiteSeconds = Number(Members.LongRespite, script.LongRespiteSeconds),
            RespiteSeconds = Number(Members.Respite, script.RespiteSeconds),
            ShortRespiteSeconds = Number(Members.ShortRespite, script.ShortRespiteSeconds),
            ShockRadius = Number(Members.ShockRadius, script.ShockRadius),
            ShockEffect = rules.Asset(settings, Members.ShockEffect).Path,
            Fossil = rules.Asset(settings, Members.Fossil).Path,
            FossilGlow = rules.Asset(settings, Members.FossilGlow).Path,
            FossilEverySeconds = Positive(Members.FossilEvery, script.FossilEverySeconds),
            FossilSeconds = Positive(Members.FossilLifetime, script.FossilSeconds),
        };

        // The settings hold whole numbers and fractions.
        double Number(string member, double scriptDefault) =>
            (bag.Contains(member) ? Convert.ToDouble(bag.Get<object>(member), CultureInfo.InvariantCulture) : scriptDefault) is >= 0 and < 1e7 and var value
                ? value
                : throw new InvalidDataException($"{settings.Path}: {member} is {bag.Get<object?>(member, null)}");

        double Positive(string member, double scriptDefault) =>
            Number(member, scriptDefault) is > 0 and var value ? value : throw new InvalidDataException($"{settings.Path}: {member} is 0");

        NumberRange Range(string least, string most, NumberRange scriptDefault)
        {
            NumberRange range = new(Number(least, scriptDefault.Least), Number(most, scriptDefault.Most));
            return range.Least <= range.Most ? range : throw new InvalidDataException($"{settings.Path}: {least} is above {most}");
        }
    }
}
