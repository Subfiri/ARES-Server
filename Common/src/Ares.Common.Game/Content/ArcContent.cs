using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json.Serialization;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Physics;

namespace Ares.Common.Game.Content;

/// <summary>One of the ARC spawners a map's <c>arc-spawners.json</c> lists (see <see cref="ArcSpawner"/>).</summary>
internal sealed record ArcSpawnerDocument(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("class")] string Class,
    [property: JsonPropertyName("location")] IReadOnlyList<double> Location,
    [property: JsonPropertyName("yaw")] double Yaw,
    [property: JsonPropertyName("enemyTable")] string EnemyTable,
    [property: JsonPropertyName("routes")] IReadOnlyList<string?> Routes,
    [property: JsonPropertyName("groupSearchRadius")] double GroupSearchRadius,
    [property: JsonPropertyName("spawnAreaRadius")] double SpawnAreaRadius,
    [property: JsonPropertyName("posts")] IReadOnlyList<ArcPostDocument>? Posts = null);

/// <summary>One place a spawner stands its ARCs at (see <see cref="ArcPost"/>).</summary>
internal sealed record ArcPostDocument(
    [property: JsonPropertyName("location")] IReadOnlyList<double> Location,
    [property: JsonPropertyName("rotation")] IReadOnlyList<double> Rotation,
    [property: JsonPropertyName("guardPoints")] IReadOnlyList<IReadOnlyList<double>> GuardPoints,
    [property: JsonPropertyName("loops")] bool Loops);

/// <summary>The <c>movement</c> of an ARC's file (see <see cref="ArcMovementProfile"/>).</summary>
internal sealed record ArcMovementDocument(
    [property: JsonPropertyName("cruiseSpeed")] double CruiseSpeed,
    [property: JsonPropertyName("acceleration")] double Acceleration,
    [property: JsonPropertyName("deceleration")] double Deceleration,
    [property: JsonPropertyName("velocityBlend")] double VelocityBlend,
    [property: JsonPropertyName("turnRate")] double TurnRate,
    [property: JsonPropertyName("pitchPerSpeed")] double PitchPerSpeed,
    [property: JsonPropertyName("bankPerTurnRate")] double BankPerTurnRate,
    [property: JsonPropertyName("maxBank")] double MaxBank,
    [property: JsonPropertyName("hoverHeight")] double HoverHeight,
    [property: JsonPropertyName("bodyRadius")] double BodyRadius,
    [property: JsonPropertyName("homePointSpacing")] double HomePointSpacing,
    [property: JsonPropertyName("minHomePointSpacing")] double MinHomePointSpacing,
    [property: JsonPropertyName("replanSeconds")] double ReplanSeconds,
    [property: JsonPropertyName("probeDistance")] double ProbeDistance,
    [property: JsonPropertyName("probeAngles")] IReadOnlyList<double> ProbeAngles,
    [property: JsonPropertyName("wanderShare")] double WanderShare,
    [property: JsonPropertyName("minDwellSeconds")] double MinDwellSeconds,
    [property: JsonPropertyName("maxDwellSeconds")] double MaxDwellSeconds,
    [property: JsonPropertyName("turnBackChance")] double TurnBackChance,
    [property: JsonPropertyName("arriveDistance")] double ArriveDistance,
    [property: JsonPropertyName("physics")] ArcPhysicsDocument Physics,
    [property: JsonPropertyName("pathing")] ArcPathingDocument Pathing,
    [property: JsonPropertyName("engagement")] ArcEngagementDocument Engagement,
    [property: JsonPropertyName("contact")] ArcContactDocument? Contact = null);

/// <summary>How one ARC meets other ARCs (see <see cref="ArcContactProfile"/>).</summary>
internal sealed record ArcContactDocument(
    [property: JsonPropertyName("radius")] double Radius,
    [property: JsonPropertyName("avoidRadius")] double AvoidRadius,
    [property: JsonPropertyName("avoidLookAhead")] double AvoidLookAhead,
    [property: JsonPropertyName("avoidSeconds")] double AvoidSeconds,
    [property: JsonPropertyName("upBias")] double UpBias,
    [property: JsonPropertyName("bounciness")] double Bounciness,
    [property: JsonPropertyName("knockSpeed")] double KnockSpeed);

/// <summary>How one ARC paths through the air navigation (see <see cref="ArcPathingProfile"/>).</summary>
internal sealed record ArcPathingDocument(
    [property: JsonPropertyName("heuristicWeight")] double HeuristicWeight,
    [property: JsonPropertyName("clearanceCost")] double ClearanceCost,
    [property: JsonPropertyName("clearance")] double Clearance,
    [property: JsonPropertyName("maxExpansions")] int MaxExpansions,
    [property: JsonPropertyName("expansionsPerStep")] int ExpansionsPerStep,
    [property: JsonPropertyName("cornerSeconds")] double CornerSeconds,
    [property: JsonPropertyName("detourMargin")] double DetourMargin,
    [property: JsonPropertyName("lookAhead")] double LookAhead,
    [property: JsonPropertyName("avoidBlockers")] bool AvoidBlockers,
    [property: JsonPropertyName("blockerMargin")] double BlockerMargin,
    [property: JsonPropertyName("blockerCost")] double BlockerCost);

/// <summary>An ARC's body and hover controller (see <see cref="ArcPhysicsProfile"/>).</summary>
internal sealed record ArcPhysicsDocument(
    [property: JsonPropertyName("mass")] double Mass,
    [property: JsonPropertyName("centerOfMass")] IReadOnlyList<double> CenterOfMass,
    [property: JsonPropertyName("inertia")] IReadOnlyList<double> Inertia,
    [property: JsonPropertyName("linearDamping")] double LinearDamping,
    [property: JsonPropertyName("angularDamping")] double AngularDamping,
    [property: JsonPropertyName("thrusters")] IReadOnlyList<IReadOnlyList<double>> Thrusters,
    [property: JsonPropertyName("speeds")] ArcHoverSpeedsDocument Speeds,
    [property: JsonPropertyName("recoverySpeed")] string RecoverySpeed,
    [property: JsonPropertyName("recoveryPush")] bool RecoveryPush,
    [property: JsonPropertyName("hitMultipliers")] ForceClassesDocument HitMultipliers,
    [property: JsonPropertyName("hitsPerSecond")] ForceClassCountsDocument HitsPerSecond,
    [property: JsonPropertyName("calmSeconds")] double CalmSeconds,
    [property: JsonPropertyName("settledSpin")] double SettledSpin,
    [property: JsonPropertyName("settledTilt")] double SettledTilt,
    [property: JsonPropertyName("tiltResponse")] double TiltResponse,
    [property: JsonPropertyName("tiltRateResponse")] double TiltRateResponse,
    [property: JsonPropertyName("yawRateResponse")] double YawRateResponse,
    [property: JsonPropertyName("minLiftShare")] double MinLiftShare,
    [property: JsonPropertyName("thrusterResponse")] double ThrusterResponse,
    [property: JsonPropertyName("minLookAhead")] double MinLookAhead,
    [property: JsonPropertyName("thrusterBones")] IReadOnlyList<string>? ThrusterBones,
    [property: JsonPropertyName("maxThrusterForce")] double MaxThrusterForce,
    [property: JsonPropertyName("downforceFactorAllow")] double DownforceFactorAllow,
    [property: JsonPropertyName("destroyedThrusterUnstableFactor")] double DestroyedThrusterUnstableFactor,
    [property: JsonPropertyName("keptThrustShare")] double KeptThrustShare,
    [property: JsonPropertyName("omniDirectional")] bool OmniDirectional,
    [property: JsonPropertyName("brokenThrusterSpeedMultipliers")] IReadOnlyList<ArcHoverSpeedDocument>? BrokenThrusterSpeedMultipliers,
    [property: JsonPropertyName("corners")] IReadOnlyList<IReadOnlyList<double>>? Corners = null,
    [property: JsonPropertyName("wreckCorners")] IReadOnlyList<IReadOnlyList<double>>? WreckCorners = null);

/// <summary>A hovering ARC's movement speeds, by name.</summary>
internal sealed record ArcHoverSpeedsDocument(
    [property: JsonPropertyName("verySlow")] ArcHoverSpeedDocument VerySlow,
    [property: JsonPropertyName("slow")] ArcHoverSpeedDocument Slow,
    [property: JsonPropertyName("normal")] ArcHoverSpeedDocument Normal,
    [property: JsonPropertyName("fast")] ArcHoverSpeedDocument Fast,
    [property: JsonPropertyName("veryFast")] ArcHoverSpeedDocument VeryFast);

/// <summary>One movement speed (see <see cref="ArcHoverSpeedProfile"/>).</summary>
internal sealed record ArcHoverSpeedDocument(
    [property: JsonPropertyName("maxLean")] double MaxLean,
    [property: JsonPropertyName("rotationSpeed")] double RotationSpeed,
    [property: JsonPropertyName("additionalForce")] double AdditionalForce);

/// <summary>A value for each force class that has a fixed force.</summary>
internal sealed record ForceClassesDocument(
    [property: JsonPropertyName("verySmall")] double VerySmall,
    [property: JsonPropertyName("small")] double Small,
    [property: JsonPropertyName("medium")] double Medium,
    [property: JsonPropertyName("heavy")] double Heavy,
    [property: JsonPropertyName("veryHeavy")] double VeryHeavy);

/// <summary>A count per force class.</summary>
internal sealed record ForceClassCountsDocument(
    [property: JsonPropertyName("verySmall")] int VerySmall,
    [property: JsonPropertyName("small")] int Small,
    [property: JsonPropertyName("medium")] int Medium,
    [property: JsonPropertyName("heavy")] int Heavy,
    [property: JsonPropertyName("veryHeavy")] int VeryHeavy);

/// <summary><c>bullet-impacts.json</c> (see <see cref="BulletImpacts"/>): force class names by firearm technical name.</summary>
internal sealed record BulletImpactsDocument(
    [property: JsonPropertyName("default")] string Default,
    [property: JsonPropertyName("firearms")] IReadOnlyDictionary<string, string?> Firearms);

/// <summary>
/// Turns a map's <c>arc-spawners.json</c>, the <c>movement</c> of an ARC's file and <c>bullet-impacts.json</c> into
/// spawners, movement profiles and bullet impacts, refusing routes and enemy tables the game data does not have.
/// </summary>
internal static class ArcContent
{
    /// <summary>The force class names a content file can give.</summary>
    public const string ForceClassNames = "verySmall, small, medium, heavy, veryHeavy or none";

    // The names of a hovering ARC's movement speeds, slowest first (the order of ArcPhysicsProfile.Speeds).
    private static readonly string[] s_speedNames = ["verySlow", "slow", "normal", "fast", "veryFast"];

    /// <summary>The names of a hovering ARC's movement speeds, slowest first, for messages.</summary>
    public static string SpeedNameList => string.Join(", ", s_speedNames);

    /// <summary>The index in <see cref="ArcPhysicsProfile.Speeds"/> of a movement speed's name, or −1 for none.</summary>
    /// <param name="name">The name.</param>
    public static int SpeedIndex(string? name) => Array.IndexOf(s_speedNames, name);

    /// <summary>Checks a map's spawners against its spline paths, the enemy tables and the known spawner classes.</summary>
    /// <param name="rows">The map's file.</param>
    /// <param name="map">The map.</param>
    /// <param name="tables">The enemy tables, by name.</param>
    /// <param name="profiles">The spawner profiles, by class.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The spawners, in the file's order.</returns>
    public static IReadOnlyList<ArcSpawner> Spawners(IReadOnlyList<ArcSpawnerDocument?> rows, MapData map, IReadOnlyDictionary<string, EnemyTable> tables,
        IReadOnlyDictionary<string, ArcSpawnerProfile?> profiles, Func<string, AresContentException> invalid)
    {
        HashSet<string> routes = [.. map.SplinePaths.Select(path => path.Name)];
        HashSet<string> ids = new(StringComparer.Ordinal);
        List<ArcSpawner> spawners = [];
        foreach ((ArcSpawnerDocument? entry, int position) in rows.Select((row, index) => (row, index + 1)))
        {
            // The reader keeps null list entries, so each list is checked for them.
            ArcSpawnerDocument row = entry ?? throw invalid(string.Create(CultureInfo.InvariantCulture, $"spawner #{position} is null"));
            string where = $"spawner {row.Id}";
            if (string.IsNullOrWhiteSpace(row.Id) || !ids.Add(row.Id))
            {
                throw invalid(string.Create(CultureInfo.InvariantCulture, $"spawner #{position} needs an id of its own"));
            }

            if (row.Location is not [var x, var y, var z] || !double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z) || !double.IsFinite(row.Yaw))
            {
                throw invalid($"{where} needs a location of three finite numbers and a finite yaw");
            }

            if (!profiles.ContainsKey(row.Class))
            {
                throw invalid($"{where} is a {row.Class}, a class without an entry in the profiles of {AresContent.ArcPopulationFile}");
            }

            if (!tables.TryGetValue(row.EnemyTable, out EnemyTable? table))
            {
                throw invalid($"{where} spawns from the enemy table {row.EnemyTable}, which the game data does not have");
            }

            string[] named = [.. row.Routes.OfType<string>()];
            if (named.Length != row.Routes.Count)
            {
                throw invalid($"{where} has a null route");
            }

            if (named.FirstOrDefault(route => !routes.Contains(route)) is { } missing)
            {
                throw invalid($"{where} keeps to route {missing}, which {map.WorldName} does not have");
            }

            if (row.GroupSearchRadius <= 0 || !double.IsFinite(row.GroupSearchRadius) || row.SpawnAreaRadius < 0 || !double.IsFinite(row.SpawnAreaRadius))
            {
                throw invalid($"{where} needs a positive groupSearchRadius and a spawnAreaRadius of zero or more");
            }

            string[] types = [.. table.Groups.SelectMany(group => group.Kinds).Select(kind => kind.EnemyType).Distinct(StringComparer.Ordinal)];
            spawners.Add(new ArcSpawner(row.Id, row.Label, row.Class, new Vector3D(x, y, z), row.Yaw, row.EnemyTable, types, named,
                row.GroupSearchRadius, row.SpawnAreaRadius)
            {
                Posts = [.. (row.Posts ?? []).Select(post => Post(post) ?? throw invalid($"{where} needs each of its posts to have a location, a rotation and guardPoints of three finite numbers each"))],
            });
        }

        return spawners;
    }

    // A post of a spawner, or null when one of its places or its rotation is not three finite numbers.
    private static ArcPost? Post(ArcPostDocument? post)
    {
        if (Triple(post?.Location) is not { } location || Triple(post!.Rotation) is not { } rotation)
        {
            return null;
        }

        List<Vector3D> guards = [];
        foreach (IReadOnlyList<double> point in post.GuardPoints)
        {
            if (Triple(point) is not { } guard)
            {
                return null;
            }

            guards.Add(guard);
        }

        return new ArcPost(location, new Rotator(rotation.X, rotation.Y, rotation.Z), guards, post.Loops);
    }

    private static Vector3D? Triple(IReadOnlyList<double>? values) =>
        values is [var x, var y, var z] && double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z) ? new Vector3D(x, y, z) : null;

    /// <summary>Checks an ARC's movement: every value in its range.</summary>
    /// <param name="name">The ARC's name.</param>
    /// <param name="row">Its movement block.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The profile.</returns>
    public static ArcMovementProfile Movement(string name, ArcMovementDocument row, Func<string, AresContentException> invalid)
    {
        double[] positive = [row.CruiseSpeed, row.Acceleration, row.Deceleration, row.TurnRate, row.BodyRadius, row.HomePointSpacing, row.MinHomePointSpacing, row.ReplanSeconds,
            row.ProbeDistance, row.ArriveDistance];
        double[] shares = [row.VelocityBlend, row.WanderShare, row.TurnBackChance];
        if (positive.Any(value => value <= 0 || !double.IsFinite(value)) || shares.Any(value => value is not (>= 0 and <= 1))
            || row.PitchPerSpeed < 0 || !double.IsFinite(row.PitchPerSpeed) || row.HoverHeight < 0 || !double.IsFinite(row.HoverHeight)
            || row.BankPerTurnRate < 0 || !double.IsFinite(row.BankPerTurnRate) || row.MaxBank is not (>= 0 and < 90)
            || row.MinDwellSeconds < 0 || !double.IsFinite(row.MinDwellSeconds) || row.MaxDwellSeconds < row.MinDwellSeconds || !double.IsFinite(row.MaxDwellSeconds))
        {
            throw invalid($"{name}: speeds, distances, radii and times must be positive (pitch, bank, hover height and dwell zero or more, maxBank below 90, "
                + "maxDwellSeconds at least minDwellSeconds), velocityBlend, wanderShare and turnBackChance from 0 to 1");
        }

        if (row.ProbeAngles.Count == 0 || row.ProbeAngles.Any(angle => !double.IsFinite(angle)))
        {
            throw invalid($"{name} needs at least one finite probe angle");
        }

        return new ArcMovementProfile(row.CruiseSpeed, row.Acceleration, row.Deceleration, row.VelocityBlend, row.TurnRate, row.PitchPerSpeed, row.BankPerTurnRate,
            row.MaxBank, row.HoverHeight,
            row.BodyRadius, row.HomePointSpacing, row.MinHomePointSpacing, row.ReplanSeconds, row.ProbeDistance, [.. row.ProbeAngles], row.WanderShare,
            row.MinDwellSeconds, row.MaxDwellSeconds, row.TurnBackChance, row.ArriveDistance,
            Physics(name, row.Physics, invalid))
        {
            Pathing = Pathing(name, row.Pathing, invalid),
            Engagement = ArcEngagementContent.Profile(name, row.Engagement, invalid),
            Contact = row.Contact is { } contact ? Contact(name, contact, invalid) : ArcContactProfile.For(row.BodyRadius),
        };
    }

    /// <summary>Checks the bullet impacts: known force class names, firearm names not empty.</summary>
    /// <param name="document">The file.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The impacts.</returns>
    public static BulletImpacts Impacts(BulletImpactsDocument document, Func<string, AresContentException> invalid)
    {
        Dictionary<string, ForceMagnitude> firearms = new(StringComparer.Ordinal);
        foreach ((string firearm, string? magnitude) in document.Firearms)
        {
            if (string.IsNullOrWhiteSpace(firearm))
            {
                throw invalid("names an empty firearm");
            }

            firearms[firearm] = ForceClass(magnitude) ?? throw invalid($"{firearm}: {magnitude} is not a force class ({ForceClassNames})");
        }

        return new BulletImpacts(ForceClass(document.Default) ?? throw invalid($"default: {document.Default} is not a force class ({ForceClassNames})"),
            firearms.ToFrozenDictionary(StringComparer.Ordinal));
    }

    /// <summary>The force class a content file names.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The class, or null for a name that is none of <see cref="ForceClassNames"/>.</returns>
    public static ForceMagnitude? ForceClass(string? name) => name switch
    {
        "verySmall" => ForceMagnitude.VerySmall,
        "small" => ForceMagnitude.Small,
        "medium" => ForceMagnitude.Medium,
        "heavy" => ForceMagnitude.Heavy,
        "veryHeavy" => ForceMagnitude.VeryHeavy,
        "none" => ForceMagnitude.None,
        _ => null,
    };

    private static ArcPhysicsProfile Physics(string name, ArcPhysicsDocument row, Func<string, AresContentException> invalid)
    {
        string where = $"{name} physics";
        if (Vector(row.CenterOfMass) is not { } centerOfMass || Vector(row.Inertia) is not { } inertia || inertia.X <= 0 || inertia.Y <= 0 || inertia.Z <= 0)
        {
            throw invalid($"{where} needs a centerOfMass and an inertia of three finite numbers, the inertia positive");
        }

        Vector3D?[] thrusters = [.. row.Thrusters.Select(Vector)];
        if (thrusters.Length == 0 || thrusters.Any(thruster => thruster is null))
        {
            throw invalid($"{where} needs at least one thruster, each three finite numbers");
        }

        Vector3D[] corners = Corners("corners", row.Corners);
        Vector3D[] wreckCorners = Corners("wreckCorners", row.WreckCorners);

        ArcHoverSpeedsDocument named = row.Speeds;
        ArcHoverSpeedDocument[] rows = [named.VerySlow, named.Slow, named.Normal, named.Fast, named.VeryFast];
        if (rows.Any(speed => speed.MaxLean is not (>= 0 and < 90) || speed.RotationSpeed <= 0 || !double.IsFinite(speed.RotationSpeed)
            || speed.AdditionalForce < 0 || !double.IsFinite(speed.AdditionalForce)))
        {
            throw invalid($"{where}: each speed needs a maxLean from 0 to below 90, a positive rotationSpeed and an additionalForce of zero or more");
        }

        ArcHoverSpeedProfile[] speeds = [.. rows.Select(speed => new ArcHoverSpeedProfile(speed.MaxLean, speed.RotationSpeed, speed.AdditionalForce))];
        int recovery = SpeedIndex(row.RecoverySpeed);
        if (recovery < 0)
        {
            throw invalid($"{where}: recoverySpeed must name one of the speeds ({SpeedNameList})");
        }

        ForceClassesDocument multipliers = row.HitMultipliers;
        double[] perClass = [multipliers.VerySmall, multipliers.Small, multipliers.Medium, multipliers.Heavy, multipliers.VeryHeavy];
        ForceClassCountsDocument limits = row.HitsPerSecond;
        int[] perSecond = [limits.VerySmall, limits.Small, limits.Medium, limits.Heavy, limits.VeryHeavy];
        double[] positive = [row.Mass, row.TiltResponse, row.TiltRateResponse, row.YawRateResponse, row.ThrusterResponse, row.SettledSpin, row.SettledTilt,
            row.MinLookAhead];
        double[] zeroOrMore = [row.LinearDamping, row.AngularDamping, row.CalmSeconds, .. perClass];
        if (positive.Any(value => value <= 0 || !double.IsFinite(value)) || zeroOrMore.Any(value => value < 0 || !double.IsFinite(value))
            || perSecond.Any(value => value < 0) || row.MinLiftShare is not (> 0 and <= 1) || row.SettledTilt >= 90)
        {
            throw invalid($"{where}: mass, settledSpin, settledTilt (below 90), minLookAhead and the responses must be positive, the dampings, calmSeconds, "
                + "hitMultipliers and hitsPerSecond zero or more, minLiftShare above 0 and at most 1");
        }

        ArcPhysicsProfile physics = new(row.Mass, centerOfMass, inertia, row.LinearDamping, row.AngularDamping, [.. thrusters.Select(thruster => thruster!.Value)], speeds,
            speeds[recovery], row.RecoveryPush, ForceMagnitudes.Fixed.Zip(perClass).ToFrozenDictionary(pair => pair.First, pair => pair.Second), row.CalmSeconds,
            row.SettledSpin, row.SettledTilt, row.TiltResponse, row.TiltRateResponse, row.YawRateResponse, row.MinLiftShare, row.ThrusterResponse, row.MinLookAhead)
        {
            HitsPerSecond = ForceMagnitudes.Fixed.Zip(perSecond).ToFrozenDictionary(pair => pair.First, pair => pair.Second),
            Corners = corners,
            WreckCorners = wreckCorners,
            ThrusterBones = row.ThrusterBones ?? [],
            MaxThrusterForce = row.MaxThrusterForce,
            DownforceFactorAllow = row.DownforceFactorAllow,
            DestroyedThrusterUnstableFactor = row.DestroyedThrusterUnstableFactor,
            KeptThrustShare = row.KeptThrustShare,
            OmniDirectional = row.OmniDirectional,
            BrokenThrusterSpeedMultipliers =
                [.. (row.BrokenThrusterSpeedMultipliers ?? []).Select(scale => new ArcHoverSpeedMultipliers(scale.MaxLean, scale.RotationSpeed, scale.AdditionalForce))],
        };
        return physics.ThrusterSettingsProblem() is { } problem ? throw invalid($"{where}: {problem}") : physics;

        // The points a body lies on; none when they are left out.
        Vector3D[] Corners(string field, IReadOnlyList<IReadOnlyList<double>>? points)
        {
            Vector3D[] read = [.. (points ?? []).Select(Vector).OfType<Vector3D>()];
            return read.Length == (points?.Count ?? 0) && (read.Length == 0 || Surrounds(read, centerOfMass))
                ? read
                : throw invalid($"{where}: {field} must be points of three finite numbers on all sides of the centerOfMass");
        }
    }

    // Whether some points reach past a middle both ways along each axis.
    private static bool Surrounds(Vector3D[] points, Vector3D middle) =>
        points.Any(point => point.X > middle.X) && points.Any(point => point.X < middle.X)
        && points.Any(point => point.Y > middle.Y) && points.Any(point => point.Y < middle.Y)
        && points.Any(point => point.Z > middle.Z) && points.Any(point => point.Z < middle.Z);

    private static ArcPathingProfile Pathing(string name, ArcPathingDocument row, Func<string, AresContentException> invalid)
    {
        double[] positive = [row.CornerSeconds, row.LookAhead];
        double[] zeroOrMore = [row.DetourMargin, row.Clearance, row.BlockerMargin];
        if (row.HeuristicWeight is not (>= 1 and <= 10) || row.ClearanceCost is not (>= 1 and <= 100) || row.MaxExpansions <= 0 || row.ExpansionsPerStep <= 0
            || row.BlockerCost is not (>= 1 and <= 100) || zeroOrMore.Any(value => value < 0 || !double.IsFinite(value))
            || positive.Any(value => value <= 0 || !double.IsFinite(value)))
        {
            throw invalid($"{name} pathing: heuristicWeight from 1 to 10, clearanceCost and blockerCost from 1 to 100, maxExpansions, expansionsPerStep, cornerSeconds and "
                + "lookAhead positive, detourMargin, clearance and blockerMargin zero or more");
        }

        return new ArcPathingProfile(row.HeuristicWeight, row.ClearanceCost, row.Clearance, row.MaxExpansions, row.ExpansionsPerStep, row.CornerSeconds, row.DetourMargin, row.LookAhead,
            row.AvoidBlockers, row.BlockerMargin, row.BlockerCost);
    }

    internal static ArcContactProfile Contact(string name, ArcContactDocument row, Func<string, AresContentException> invalid)
    {
        double[] positive = [row.Radius, row.KnockSpeed];
        double[] zeroOrMore = [row.AvoidRadius, row.AvoidLookAhead];
        if (positive.Any(value => value <= 0 || !double.IsFinite(value)) || zeroOrMore.Any(value => value < 0 || !double.IsFinite(value))
            || row.AvoidSeconds is not (>= 0 and <= 10) || row.UpBias is not (>= 0 and <= 1) || row.Bounciness is not (>= 0 and <= 1))
        {
            throw invalid($"{name} contact: radius and knockSpeed positive, avoidRadius and avoidLookAhead zero or more, avoidSeconds from 0 to 10, "
                + "upBias and bounciness from 0 to 1");
        }

        return new ArcContactProfile(row.Radius, row.AvoidRadius, row.AvoidLookAhead, row.AvoidSeconds, row.UpBias, row.Bounciness, row.KnockSpeed);
    }

    private static Vector3D? Vector(IReadOnlyList<double>? values) =>
        values is [var x, var y, var z] && double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z) ? new Vector3D(x, y, z) : null;
}
