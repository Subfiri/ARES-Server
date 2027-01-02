using Ares.Common.GameData;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The projectile classes the weapons of the ARCs or of the players fire and their class default objects, exported by name
/// so that bullet and impact effects can name the classes and hits on players the default objects (what dealt the damage).
/// A class the world already exports keeps its id.
/// </summary>
public sealed class ProjectileClasses
{
    // Static ids of the projectile classes, their default objects and their packages: clear of the other static ranges.
    private const ulong FirstArcGuid = 0x3D0001;
    private const ulong FirstFirearmGuid = 0x3D4001;

    // Name prefix of a class's default object, in the class's package.
    private const string DefaultObjectPrefix = "Default__";

    private readonly Dictionary<string, ulong> _classes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ulong> _defaults = new(StringComparer.Ordinal);

    /// <summary>Exports the projectile classes of the ARC weapons.</summary>
    /// <param name="weapons">The ARC weapons.</param>
    /// <param name="imports">The world's static exports.</param>
    /// <param name="shrapnel">The ARCs' shrapnel blasts, whose fragments are projectiles too.</param>
    /// <param name="hazards">The mines, pods and seekers of the ARCs that land.</param>
    public ProjectileClasses(ArcWeapons weapons, WorldImports imports, ArcShrapnelSets? shrapnel = null, ArcHazardSets? hazards = null)
        : this((weapons ?? throw new ArgumentNullException(nameof(weapons))).All.SelectMany(set => set.Weapons)
            .Concat(shrapnel?.All.SelectMany(set => set.Blasts).Select(blast => blast.Weapon) ?? []).SelectMany(weapon => weapon.ProjectileClasses)
            .Concat(hazards?.All.SelectMany(set => set.ActorClasses().Concat(set.Mines is { } mines ? [mines.ProjectileClass] : [])) ?? []), imports, FirstArcGuid)
    {
    }

    /// <summary>Exports the projectile classes of the players' firearms.</summary>
    /// <param name="projectiles">The firearms' projectiles.</param>
    /// <param name="imports">The world's static exports.</param>
    public ProjectileClasses(IEnumerable<FirearmProjectile> projectiles, WorldImports imports)
        : this(projectiles.SelectMany(projectile => (string?[])[projectile.ProjectileClass, projectile.Launched?.DudClass]).OfType<string>(), imports, FirstFirearmGuid)
    {
    }

    private ProjectileClasses(IEnumerable<string> paths, WorldImports imports, ulong next)
    {
        ArgumentNullException.ThrowIfNull(imports);
        Dictionary<ulong, ObjectExport> records = [];
        foreach (string path in paths.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            int dot = path.LastIndexOf('.');
            if (imports.Classes.TryGetValue(path, out ulong exported))
            {
                ObjectExport record = imports.Exports.Records[exported];
                records[record.Guid] = record;
                records[record.Outer] = imports.Exports.Records[record.Outer];
                _classes[path] = exported;
                StaticObjectExport known = new(next, record.Outer, DefaultObjectPrefix + path[(dot + 1)..], 0, false);
                next += 2;
                records[known.Guid] = known;
                _defaults[path] = known.Guid;
                continue;
            }

            StaticObjectExport package = new(next, 0, path[..dot], 0, false);
            StaticObjectExport projectile = new(next + 2, package.Guid, path[(dot + 1)..], 0, false);
            StaticObjectExport defaults = new(next + 4, package.Guid, DefaultObjectPrefix + path[(dot + 1)..], 0, false);
            next += 6;
            records[package.Guid] = package;
            records[projectile.Guid] = projectile;
            records[defaults.Guid] = defaults;
            _classes[path] = projectile.Guid;
            _defaults[path] = defaults.Guid;
        }

        Exports = new ObjectExports(records.Values);
    }

    /// <summary>The export records of the classes, their default objects and their packages.</summary>
    public ObjectExports Exports { get; }

    /// <summary>The ids of the classes, to export with <see cref="Exports"/>.</summary>
    public IReadOnlyList<ulong> Classes => [.. _classes.Values.Order()];

    /// <summary>The ids of the classes' default objects, to export with <see cref="Exports"/>.</summary>
    public IReadOnlyList<ulong> Defaults => [.. _defaults.Values.Order()];

    /// <summary>The id of a projectile class.</summary>
    /// <param name="path">The class path (<see cref="ArcProjectileAbility.ProjectileClass"/>).</param>
    /// <returns>Its id.</returns>
    public ulong Class(string path) => _classes[path];

    /// <summary>The id of a projectile class's default object.</summary>
    /// <param name="path">The class path (<see cref="ArcProjectileAbility.ProjectileClass"/>).</param>
    /// <returns>Its id.</returns>
    public ulong Default(string path) => _defaults[path];
}
