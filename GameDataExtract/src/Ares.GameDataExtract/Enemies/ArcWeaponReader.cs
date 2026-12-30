using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.GameDataExtract.Enemies.Abilities;
using Ares.GameDataExtract.Items;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Enemies;

/// <summary>The weapons of ARC classes (see <see cref="ArcWeaponReader"/>).</summary>
/// <param name="Sets">The weapons of each class that has any, ordered by class path (ordinal).</param>
/// <param name="Skipped">The capabilities that are no weapon the readers support, by class path (ordinal) and id.</param>
internal sealed record ArcWeaponData(ImmutableArray<ArcWeaponSet> Sets, ImmutableArray<SkippedArcCapability> Skipped);

/// <summary>
/// Reads the weapons of ARC classes: each capability goes to the reader of its kind of ability. A capability of another
/// kind, or one its reader does not support, is left out and listed with the reason.
/// </summary>
internal sealed class ArcWeaponReader
{
    private readonly ArcCapabilityReader _capabilities;
    private readonly IArcAbilityReader[] _kinds;

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    public ArcWeaponReader(ItemSources sources)
    {
        _capabilities = new ArcCapabilityReader(sources);
        TraceProjectileReader bullets = new(sources);
        _kinds = [bullets, new MissileReader(sources, bullets), new MortarReader(sources), new LobReader(sources), new HomingReader(sources), new BarrageReader(sources)];
    }

    /// <summary>The weapons of each of <paramref name="arcs"/>, with parts from the damage models <paramref name="models"/> (by class path).</summary>
    /// <exception cref="InvalidDataException">An ARC has no damage model or its data is malformed.</exception>
    public ArcWeaponData Read(IEnumerable<ArchetypeClass> arcs, IReadOnlyDictionary<string, ArcDamageModel> models)
    {
        List<SkippedArcCapability> skipped = [];
        ImmutableArray<ArcWeaponSet> sets =
        [
            .. arcs.OrderBy(arc => arc.Class, StringComparer.Ordinal)
                .Select(arc => Set(arc, models, skipped))
                .Where(set => set.Weapons.Count > 0),
        ];
        return new ArcWeaponData(sets, [.. skipped]);
    }

    private ArcWeaponSet Set(ArchetypeClass arc, IReadOnlyDictionary<string, ArcDamageModel> models, List<SkippedArcCapability> skipped)
    {
        ArcDamageModel model = models.GetValueOrDefault(arc.Class) ?? throw new InvalidDataException($"{arc.Class} has no damage model");
        return new ArcWeaponSet(arc.Class, Weapons(_capabilities.Read(model), model, _kinds, skipped));
    }

    /// <summary>
    /// The weapons among <paramref name="capabilities"/>, each read by the first of <paramref name="kinds"/> that reads its
    /// ability; the others are added to <paramref name="skipped"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">A capability's data is malformed.</exception>
    internal static List<ArcWeapon> Weapons(IEnumerable<ArcCapability> capabilities, ArcDamageModel model, IReadOnlyList<IArcAbilityReader> kinds, List<SkippedArcCapability> skipped)
    {
        List<ArcWeapon> weapons = [];
        foreach (ArcCapability capability in capabilities)
        {
            try
            {
                weapons.Add(Weapon(capability, model, kinds));
            }
            catch (UnsupportedCapabilityException unsupported)
            {
                skipped.Add(new SkippedArcCapability(capability.ArcClass, capability.Id, capability.Name, unsupported.Message));
            }
        }

        return weapons;
    }

    private static ArcWeapon Weapon(ArcCapability capability, ArcDamageModel model, IReadOnlyList<IArcAbilityReader> kinds)
    {
        if (capability.Ability is not { } ability)
        {
            throw new UnsupportedCapabilityException("it grants no Blueprint ability");
        }

        IArcAbilityReader kind = kinds.FirstOrDefault(kind => kind.Reads(capability))
            ?? throw new UnsupportedCapabilityException($"{ability.Path} is an ability of unsupported kind {capability.AbilityScript ?? "(no known script class)"}");
        return capability.CountsOnlyItsParts
            ? kind.Read(capability, model)
            : throw new UnsupportedCapabilityException("whether it works depends on parts other than its own");
    }
}
