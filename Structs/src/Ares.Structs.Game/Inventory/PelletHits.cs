using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Pendulum;

namespace Ares.Structs.Game.Inventory;

/// <summary>One thing the pellets of an energy shotgun's shot hit.</summary>
/// <param name="Actor">
/// Network id of the object that holds the component the pellets hit; that of the component itself when the client knows it
/// by one, 0 when it names nothing.
/// </param>
/// <param name="Part">The ARC's part or the character's bone they hit, by index; null when the client names none.</param>
/// <param name="Pellets">How many of the shot's pellets hit it.</param>
/// <param name="Distance">How far along its range the first of them went, 0 to 1.</param>
public sealed record PelletTarget(ulong Actor, int? Part, int Pellets, double Distance);

/// <summary>
/// What the shot of an energy shotgun hit, which its client reports with its input on the frame after the shot
/// (<c>UPioneerWeaponHitInputState</c>) and the shotgun's node then shows to everyone (<c>LastHit</c>).
/// </summary>
/// <param name="Spread">The spread of the shot, 0 for the narrowest to 1 for the widest.</param>
/// <param name="Targets">What the pellets hit that can take damage.</param>
/// <param name="NodeValues">The shot as the shotgun's node holds it.</param>
public sealed record PelletHits(double Spread, IReadOnlyList<PelletTarget> Targets, IReadOnlyList<PendulumValue> NodeValues)
{
    /// <summary>Descriptor of the input that carries the hits. It is only in the frame after a shot.</summary>
    public const int InputDescriptor = 106;

    /// <summary>Input field holding how many things the pellets hit.</summary>
    public const int TargetCountField = 1;

    /// <summary>Input field holding the distance of the nearest hit, over the shot's range; the farthest follows.</summary>
    public const int NearestField = 2;

    /// <summary>Input bit set, one bit for each pellet that hit something.</summary>
    public const int PelletsField = 29;

    /// <summary>Input field holding the shot's spread.</summary>
    public const int SpreadField = 30;

    /// <summary>Input field holding the client's shot counter.</summary>
    public const int ShotField = 31;

    /// <summary>Input array of what the pellets hit: the part or bone, and the component.</summary>
    public const int TargetsField = 32;

    /// <summary>Input array of the pellets: the distance between the nearest and the farthest hit, the thing hit (counted from 1), and the surface normal.</summary>
    public const int HitsField = 33;

    /// <summary>The part index that stands for the item a raider uses (<see cref="PoweredDescender.ItemBone"/>).</summary>
    public const int ItemPart = 254;

    /// <summary>The part index that names none.</summary>
    private const ulong NoPart = 255;

    /// <summary>The input fields, each with the shotgun node's field that holds the same.</summary>
    private static readonly (int Input, int Node)[] s_copied =
        [(TargetCountField, 16), (NearestField, 17), (3, 18), (4, 19), (5, 20), (6, 21), (7, 22), (8, 23), (PelletsField, 27), (SpreadField, 50)];

    /// <summary>The node field holding the shot counter, whose change makes clients show the shot.</summary>
    private const int NodeShotField = 51;

    private const int NodeTargetsField = 54;

    private const int NodeHitsField = 55;

    /// <summary>Flag of the shotgun node's weapon flags set from a shot until its hits are known (<c>bFired</c>).</summary>
    public const ulong AwaitedMask = 1UL << 9;

    /// <summary>Reads the hits out of an input slot.</summary>
    /// <param name="slot">The slot of <see cref="InputDescriptor"/>.</param>
    /// <returns>The hits.</returns>
    /// <exception cref="InvalidPacketException">The slot holds something else.</exception>
    public static PelletHits Read(PendulumSlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        (_, int size, IReadOnlyList<PendulumField> fields) = PendulumRegistry.Descriptors[InputDescriptor];
        if (slot.DescriptorId != InputDescriptor || slot.Value.Length != size)
        {
            throw new InvalidPacketException("Invalid pellet hits");
        }

        PendulumArrayField targetArray = (PendulumArrayField)fields[TargetsField];
        PendulumArrayField hitArray = (PendulumArrayField)fields[HitsField];
        IReadOnlyList<byte[]> targets = PendulumCodec.Elements(targetArray, slot.Value, (int)Value(TargetCountField));
        IReadOnlyList<byte[]> hits = PendulumCodec.Elements(hitArray, slot.Value, hitArray.Capacity);
        double nearest = Share(fields[NearestField], slot.Value);
        double farthest = Share(fields[NearestField + 1], slot.Value);
        ulong landed = Value(PelletsField);
        List<PelletTarget> named = [];
        for (int index = 0; index < targets.Count; index++)
        {
            ulong number = (ulong)index + 1;
            byte[][] own = [.. hits.Where((hit, pellet) => (landed >> pellet & 1) != 0 && PendulumCodec.Integer(hitArray.ElementFields[1], hit) == number)];
            if (own.Length == 0)
            {
                continue;
            }

            PendulumObjectField component = (PendulumObjectField)targetArray.ElementFields[1];
            ulong part = PendulumCodec.Integer(targetArray.ElementFields[0], targets[index]);
            ulong holder = PendulumCodec.Outer(component, targets[index]);
            named.Add(new PelletTarget(holder != 0 ? holder : PendulumCodec.Integer(component, targets[index]), part == NoPart ? null : (int)part, own.Length,
                double.Lerp(nearest, farthest, Share(hitArray.ElementFields[0], own[0]))));
        }

        return new PelletHits(Share(fields[SpreadField], slot.Value), named,
        [
            .. s_copied.Select(copied => new PendulumIntegerValue(copied.Node, Value(copied.Input))),
            new PendulumIntegerValue(NodeShotField, (Value(ShotField) + 1) & byte.MaxValue),
            // The components the client hit are known to it by path only, which a frame does not carry.
            new PendulumArrayValue(NodeTargetsField, [.. targets.Select((target, index) => new PendulumArrayElement(index,
                [new PendulumIntegerValue(0, PendulumCodec.Integer(targetArray.ElementFields[0], target))]))]),
            new PendulumArrayValue(NodeHitsField, [.. hits.Select((hit, index) => new PendulumArrayElement(index,
                [.. hitArray.ElementFields.Select((field, member) => new PendulumIntegerValue(member, PendulumCodec.Kept(field, hit)))]))]),
        ]);

        // The node takes the values over, so they must be ones it can hold.
        ulong Value(int field) => PendulumCodec.Kept(fields[field], slot.Value);
    }

    // A value from 0 to 1, over the steps of its field.
    private static double Share(PendulumField field, byte[] value) => PendulumCodec.Kept(field, value) / (((PendulumScalarField)field).Maximum - 1.0);
}
