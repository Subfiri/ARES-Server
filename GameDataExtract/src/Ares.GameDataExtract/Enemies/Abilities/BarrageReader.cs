using Ares.Common.GameData;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Game.Enemies;

namespace Ares.GameDataExtract.Enemies.Abilities;

/// <summary>
/// Reads the weapons whose ability derives from the script of a projectile ability with several targets, of which the one
/// that covers the ground around most players with shells is supported (<see cref="ArcBarrage"/>). The timing of its state
/// machine and the damage are read as those of a mortar (see <see cref="MortarReader"/>). It fires from the parts a query of
/// the ability names; the component of the ARC that finds the players says which count.
/// </summary>
/// <param name="sources">The game's assets.</param>
internal sealed class BarrageReader(ItemSources sources) : IArcAbilityReader
{
    private const string BarrageAbility = "UMultiTargetProjectileAbility";
    private const string ShellClass = "WorldItemClass";
    private const string Tracker = "/Script/Angelscript.PlayerDensityTrackerService";

    // What the grid settings must choose: EMultiTargetingType.GridWorldPositions, EGridAnchorMode.DensestPlayerCluster,
    // EGridFireOrder.RowByRow and EMultiTargetAimMode.LeadNextShot. The script's own choice is another each time.
    private const byte Grid = 1;
    private const byte DensestPlayers = 2;
    private const byte RowByRow = 1;
    private const byte LeadsNextShot = 3;

    // The tests of the service that finds the players, which the script has on.
    private static readonly string[] s_tests = ["bRejectPerceptionCoveredPlayers", "bRejectIndoorPlayers", "bRequireHeightMapLineOfSight", "bRejectPlayersBehindCover"];

    private readonly ArcBlueprints _blueprints = new(sources);
    private readonly ArcBalancing _balancing = new(sources);
    private readonly ShellReader _shells = new(sources);
    private readonly TurretStateMachineReader _stateMachines = new(sources);
    private readonly TraceProjectileReader _weapons = new(sources);

    /// <inheritdoc/>
    public bool Reads(ArcCapability capability) => capability.AbilityScript is { } script && sources.Derives(script, BarrageAbility);

    /// <inheritdoc/>
    public ArcWeapon Read(ArcCapability capability, ArcDamageModel model)
    {
        ExportRef abilityClass = capability.Ability ?? throw new ArgumentException("The capability grants no ability", nameof(capability));
        ExportRef machineClass = capability.StateMachine ?? throw new UnsupportedCapabilityException("it has no Blueprint state machine");
        ExportRef defaults = ArcBlueprints.ClassDefault(abilityClass);
        PropertyBag values = _blueprints.ScriptMembers(defaults);
        PropertyBag grid = values.Get<PropertyBag?>("TargetAcquisition", null) ?? throw new UnsupportedCapabilityException($"{abilityClass.Path} chooses its targets one by one");
        Check(abilityClass.Path, values, grid);
        if (_blueprints.ScriptHolder(defaults, ShellClass) is not ({ } holder, { } package))
        {
            throw new UnsupportedCapabilityException($"{abilityClass.Path} names no shell");
        }

        ExportRef shell = _shells.Resolve(package, holder.Get<ObjectReference>(ShellClass), ShellClass);
        ShellBlast blast = _shells.Blast(shell);
        ExportRef effect = blast.Effect ?? (_blueprints.ScriptHolder(defaults, "ImpactEffects") is ({ } impacts, { } from)
            ? _shells.Provided(abilityClass, impacts, from)
            : throw new UnsupportedCapabilityException($"{abilityClass.Path} gives its shells no effect to apply"));
        PropertyBag machine = _stateMachines.ReadStart(machineClass).Values;
        string socket = values.Get("MuzzleSocketName", ArcWeaponDefaults.MuzzleSocketName);
        int[] cells = grid.Get("GridCells", new[] { ArcBarrageDefaults.Cells, ArcBarrageDefaults.Cells });
        return new ArcWeapon(
            capability.Id,
            capability.Name,
            capability.PartIds,
            capability.RequiredIntactness,
            capability.RequireTargetToStart,
            machineClass.Path,
            Number(machine, TurretStateMachineReader.WindUpTime, 0) + Number(machine, TurretStateMachineReader.ReadyTime, 0),
            Number(machine, TurretStateMachineReader.WindDownTime, 0),
            false,
            TraceProjectileReader.Pattern(machine.Get<PropertyBag?>(TurretStateMachineReader.ActivationPatternData, null)),
            new ArcProjectileAbility(
                abilityClass.Path,
                shell.Path,
                [effect.Path],
                Number(values, "MuzzleSpeed", ArcWeaponDefaults.MuzzleSpeed),
                ArcWeaponDefaults.MissileLifetime,
                Number(values, "ProjectileGravityScale", ArcWeaponDefaults.GravityScale),
                values.Get("bPredictTargetMovement", ArcWeaponDefaults.PredictTargetMovement),
                Number(values, "PredictionWeight", ArcWeaponDefaults.PredictionWeight),
                values.Get("bOnlyPredictMovementWithSight", ArcWeaponDefaults.OnlyPredictMovementWithSight),
                Number(values, "MaxMuzzleDeviationAngleDeg", ArcWeaponDefaults.MaxMuzzleDeviationDegrees),
                Number(values, "SpawnLocationOutOffset", ArcWeaponDefaults.SpawnLocationOutOffset),
                socket),
            _shells.Damage(shell, effect, _balancing.Damage(capability, model), blast.Carried),
            Muzzles(abilityClass, values, model, socket))
        {
            Barrage = new ArcBarrage(
                blast.Area,
                blast.HurtsOwner,
                Math.Max(cells[0], 1),
                Math.Max(cells[1], 1),
                Number(grid, "GridCellSize", ArcBarrageDefaults.CellSize),
                Number(grid, "PositionRandomAlpha", ArcBarrageDefaults.Jitter),
                Number(grid, "DensityClusterRadius", ArcBarrageDefaults.ClusterRadius),
                Number(grid, "DensityCentreRandomOffset", ArcBarrageDefaults.CentreOffset),
                Number(values, "TimeBetweenWindups", ArcBarrageDefaults.WarningInterval),
                Number(values, "TimeBetweenLastWindupAndFirstActivation", ArcBarrageDefaults.WarningSeconds),
                Number(values, "TimeBetweenShots", ArcBarrageDefaults.ShotInterval),
                Number(values, "TimeBetweenRows", ArcBarrageDefaults.RowInterval),
                Players(capability.ArcClass)),
        };
    }

    // The muzzles of the parts it fires from, in part order.
    private ArcMuzzle[] Muzzles(ExportRef abilityClass, PropertyBag values, ArcDamageModel model, string socket)
    {
        GameplayTagQuery query = GameplayTagQuery.Of(values.Get<PropertyBag?>("MuzzlePartQuery", null) ?? throw new UnsupportedCapabilityException($"{abilityClass.Path} names no parts to fire from"));
        (ExportRef Mesh, IReadOnlyList<SkeletalSocket> Sockets) style = _weapons.Style(_blueprints.Export(model.ArcClass));
        ArcMuzzle[] muzzles = [.. model.Parts.Where(part => query.Matches(part.Tags)).Select(part => TraceProjectileReader.Muzzle(model, part.PartId, socket, style))];
        return muzzles.Length > 0 ? muzzles : throw new UnsupportedCapabilityException($"{model.ArcClass} has none of the parts {abilityClass.Path} fires from");
    }

    // Which players the ARC's service counts.
    private ArcBarragePlayers Players(string arcClass)
    {
        ExportRef tracker = _blueprints.Template(_blueprints.Export(arcClass), Tracker) ?? throw new UnsupportedCapabilityException($"{arcClass} has no {Tracker}");
        PropertyBag values = _blueprints.ScriptMembers(tracker);
        if (s_tests.FirstOrDefault(test => !values.Get(test, true)) is { } off)
        {
            throw new UnsupportedCapabilityException($"{arcClass} finds its players without {off}");
        }

        ArcBarragePlayers script = ArcBarrageDefaults.Players;
        return new ArcBarragePlayers(
            Number(values, "TrackRadius", script.Radius),
            Number(values, "MinDownwardAngleDegrees", script.MinDownDegrees),
            Number(values, "MaxDownwardAngleDegrees", script.MaxDownDegrees),
            Number(values, "LineOfSightTargetLift", script.Lift),
            Number(values, "CoverTraceDistance", script.CoverDistance),
            Number(values, "EvaluationInterval", script.Interval),
            Number(values, "RevalidationDelay", script.AgainSeconds));
    }

    /// <summary>Checks that an ability works the way <see cref="ArcBarrage"/> says.</summary>
    /// <param name="ability">Class path of the ability.</param>
    /// <param name="values">Its members.</param>
    /// <param name="grid">Its members that say how it finds its targets.</param>
    /// <exception cref="UnsupportedCapabilityException">It works in another way.</exception>
    internal static void Check(string ability, PropertyBag values, PropertyBag grid)
    {
        if (grid.Get("TargetingType", (byte)0) != Grid || grid.Get("GridAnchorMode", (byte)0) != DensestPlayers || grid.Get("GridFireOrder", (byte)0) != RowByRow
            || values.Get("AimMode", (byte)0) != LeadsNextShot || values.Get("bRecentreAfterLastShot", true))
        {
            throw new UnsupportedCapabilityException($"{ability} does not cover the ground around most players row by row, its gun ahead of its shots");
        }

        if (values.Get("bRandomizeMuzzleSpeed", false) || values.Get("bStartWithNoCollision", false) || values.Get("bSimulatePhysicsForVelocity", false))
        {
            throw new UnsupportedCapabilityException($"{ability} fires its shells in a way this reader does not read");
        }
    }

    private static double Number(PropertyBag values, string member, double otherwise) => ArcDamageModelReader.Number(values, member, otherwise);
}
