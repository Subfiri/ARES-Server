using System.Collections.Immutable;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Items;

/// <summary>
/// Reads every kind of fire on the ground (<see cref="GroundFireDefinition"/>): the Blueprint classes below
/// <c>APhysicsSpreadEffectWorldItem</c> that grenades, amplified launchers and ARCs leave, with the members of their class default
/// objects, or what the script class sets where the chain stores none.
/// </summary>
/// <param name="sources">The game's assets.</param>
internal sealed class GroundFireReader(ItemSources sources)
{
    private const string FireScriptClass = "/Script/Angelscript.PhysicsSpreadEffectWorldItem";
    private const string FireScript = "APhysicsSpreadEffectWorldItem";
    private const string EffectMember = "GameplayEffect";
    private const string BlueprintClass = "/Script/Engine.BlueprintGeneratedClass";

    // All of them are named after what they do; no other class needs to be opened to tell.
    private const string NameSign = "Incendiary";

    // What the script classes set.
    private const double DefaultBurnInterval = 0.2;
    private const double DefaultFlameRadius = 100;
    private const int DefaultFlames = 12;
    private const double DefaultMinSpeed = 100;
    private const double DefaultMaxSpeed = 600;
    private const double DefaultSeconds = 10;

    // Set by the script class of the balls, where no asset can change it (UPhysicsSpreadComponent.MinSpeed).
    private const double MinRollSpeed = 300;

    private readonly ArcBlueprints _blueprints = new(sources);

    /// <summary>Every kind of fire, ordered by class path (ordinal).</summary>
    /// <returns>The fires.</returns>
    /// <exception cref="InvalidDataException">A fire does not decode as expected, or the game has none.</exception>
    public ImmutableArray<GroundFireDefinition> Read()
    {
        ImmutableArray<GroundFireDefinition> fires =
        [
            .. sources.AssetsOf(BlueprintClass)
                .Where(asset => asset.AssetName.Contains(NameSign, StringComparison.Ordinal))
                .Select(asset => _blueprints.Export($"{asset.PackageName}.{asset.AssetName}"))
                .Where(type => _blueprints.ScriptClass(type) == FireScriptClass)
                .OrderBy(type => type.Path, StringComparer.Ordinal)
                .Select(Definition),
        ];
        return fires.IsEmpty ? throw new InvalidDataException("The game has no fire on the ground") : fires;
    }

    private GroundFireDefinition Definition(ExportRef type)
    {
        ExportRef defaults = ArcBlueprints.ClassDefault(type);
        PropertyBag values = _blueprints.ScriptMembers(defaults);
        PropertyBag? speeds = values.Get<PropertyBag?>("SpreadSpawnSpeed", null);
        return new GroundFireDefinition(
            type.Path,
            sources.Integer(values, FireScript, "MaxParticles", DefaultFlames),
            Number("Lifetime", DefaultSeconds),
            Number("InstanceRadius", DefaultFlameRadius),
            Number("ApplyGameplayEffectTickRate", DefaultBurnInterval),
            Speed("Min", DefaultMinSpeed),
            Speed("Max", DefaultMaxSpeed),
            MinRollSpeed,
            Class(defaults, EffectMember)?.Path);

        double Number(string member, double fallback) => sources.Number(values, FireScript, member, fallback);

        // An interval stores only the end that differs.
        double Speed(string end, double fallback) => speeds is not null ? ArcDamageModelReader.Number(speeds, end, fallback) : fallback;
    }

    private ExportRef? Class(ExportRef target, string member) =>
        _blueprints.ScriptHolder(target, member) is ({ } own, { } package) && own.Get<ObjectReference>(member) is { Value: not 0 } reference
            ? sources.Packages.Reference(package, reference.Value)
            : null;
}
