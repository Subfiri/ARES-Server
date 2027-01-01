using Ares.Raid.World.Collision;

namespace Ares.Raid.World.Enemies.Movement.Trained;

/// <summary>A symmetric 3x3 matrix, such as how hard a body is to turn about each axis.</summary>
/// <param name="Xx">The value in the first row and column.</param>
/// <param name="Yy">The value in the second row and column.</param>
/// <param name="Zz">The value in the third row and column.</param>
/// <param name="Xy">The value between the first and the second axis.</param>
/// <param name="Xz">The value between the first and the third axis.</param>
/// <param name="Yz">The value between the second and the third axis.</param>
internal readonly record struct SymmetricMatrix(double Xx, double Yy, double Zz, double Xy, double Xz, double Yz)
{
    /// <summary>Adds two matrices.</summary>
    public static SymmetricMatrix operator +(SymmetricMatrix left, SymmetricMatrix right) =>
        new(left.Xx + right.Xx, left.Yy + right.Yy, left.Zz + right.Zz, left.Xy + right.Xy, left.Xz + right.Xz, left.Yz + right.Yz);

    /// <summary>Multiplies every value.</summary>
    public static SymmetricMatrix operator *(SymmetricMatrix matrix, double factor) =>
        new(matrix.Xx * factor, matrix.Yy * factor, matrix.Zz * factor, matrix.Xy * factor, matrix.Xz * factor, matrix.Yz * factor);

    /// <summary>Applies the matrix to a vector.</summary>
    public static Double3 operator *(SymmetricMatrix matrix, Double3 vector) => new(
        (matrix.Xx * vector.X) + (matrix.Xy * vector.Y) + (matrix.Xz * vector.Z),
        (matrix.Xy * vector.X) + (matrix.Yy * vector.Y) + (matrix.Yz * vector.Z),
        (matrix.Xz * vector.X) + (matrix.Yz * vector.Y) + (matrix.Zz * vector.Z));

    /// <summary>The matrix that undoes this one.</summary>
    /// <returns>The inverse.</returns>
    public SymmetricMatrix Inverse()
    {
        double xx = (Yy * Zz) - (Yz * Yz);
        double xy = (Xz * Yz) - (Xy * Zz);
        double xz = (Xy * Yz) - (Xz * Yy);
        double all = (Xx * xx) + (Xy * xy) + (Xz * xz);
        return new SymmetricMatrix(xx, (Xx * Zz) - (Xz * Xz), (Xx * Yy) - (Xy * Xy), xy, xz, (Xy * Xz) - (Xx * Yz)) * (1 / all);
    }

    /// <summary>What a mass adds to how hard a body is to turn when it lies this far from the axes.</summary>
    /// <param name="mass">The mass.</param>
    /// <param name="away">Where it lies.</param>
    /// <returns>The matrix.</returns>
    public static SymmetricMatrix Away(double mass, Double3 away) => new(
        mass * ((away.Y * away.Y) + (away.Z * away.Z)),
        mass * ((away.X * away.X) + (away.Z * away.Z)),
        mass * ((away.X * away.X) + (away.Y * away.Y)),
        -mass * away.X * away.Y,
        -mass * away.X * away.Z,
        -mass * away.Y * away.Z);

    /// <summary>The same matrix in turned axes.</summary>
    /// <param name="x">Where the first axis points now.</param>
    /// <param name="y">Where the second one points.</param>
    /// <param name="z">Where the third one points.</param>
    /// <returns>The matrix.</returns>
    public SymmetricMatrix Turned(Double3 x, Double3 y, Double3 z)
    {
        Double3 a = (x * Xx) + (y * Xy) + (z * Xz);
        Double3 b = (x * Xy) + (y * Yy) + (z * Yz);
        Double3 c = (x * Xz) + (y * Yz) + (z * Zz);
        return new SymmetricMatrix(
            (a.X * x.X) + (b.X * y.X) + (c.X * z.X),
            (a.Y * x.Y) + (b.Y * y.Y) + (c.Y * z.Y),
            (a.Z * x.Z) + (b.Z * y.Z) + (c.Z * z.Z),
            (a.X * x.Y) + (b.X * y.Y) + (c.X * z.Y),
            (a.X * x.Z) + (b.X * y.Z) + (c.X * z.Z),
            (a.Y * x.Z) + (b.Y * y.Z) + (c.Y * z.Z));
    }
}

/// <summary>What a body weighs, where the middle of its mass is and how hard it is to turn about it.</summary>
/// <param name="Mass">The mass, in kilograms.</param>
/// <param name="Middle">The middle of the mass, in the body's space.</param>
/// <param name="Inertia">How hard it is to turn about axes through the middle, in the body's space (kg·cm²).</param>
internal readonly record struct ArcMass(double Mass, Double3 Middle, SymmetricMatrix Inertia)
{
    // Each corner is moved by up to this much, in centimetres, so that no four of them lie in one plane: many sides of the
    // shapes have more than three corners, which rounding has just beside the side's plane.
    private const double Scatter = 1e-3;

    // A shape this flat against its size has no volume.
    private const double Flat = 1e-7;

    /// <summary>A ball around the body's own place.</summary>
    /// <param name="mass">What it weighs, in kilograms.</param>
    /// <param name="radius">Its radius, in centimetres.</param>
    /// <returns>The body.</returns>
    public static ArcMass Ball(double mass, double radius)
    {
        double inertia = 0.4 * mass * radius * radius;
        return new ArcMass(mass, default, new SymmetricMatrix(inertia, inertia, inertia, 0, 0, 0));
    }

    /// <summary>A body made of convex shapes that are equally dense everywhere.</summary>
    /// <param name="mass">What the body weighs, in kilograms.</param>
    /// <param name="shapes">The corners of each shape, in the body's space.</param>
    /// <returns>The body, or null when the shapes have no volume.</returns>
    public static ArcMass? Of(double mass, IEnumerable<IReadOnlyList<Double3>> shapes)
    {
        ArcMass[] solids = [.. shapes.Select(Solid).Where(solid => solid.Mass > 0)];
        double volume = solids.Sum(solid => solid.Mass);
        if (volume <= 0)
        {
            return null;
        }

        Double3 middle = solids.Aggregate(default(Double3), (sum, solid) => sum + (solid.Middle * (solid.Mass / volume)));
        SymmetricMatrix inertia = solids.Aggregate(default(SymmetricMatrix), (sum, solid) => sum + solid.Inertia + SymmetricMatrix.Away(solid.Mass, solid.Middle - middle));
        return new ArcMass(mass, middle, inertia * (mass / volume));
    }

    // One convex shape that weighs as much as its volume.
    private static ArcMass Solid(IReadOnlyList<Double3> shape)
    {
        Random random = new(1);
        Double3[] corners = [.. shape.Select(corner => corner + new Double3(Off(), Off(), Off()))];
        List<(int A, int B, int C)> sides = Hull(corners);
        double volume = 0;
        Double3 moment = default;
        SymmetricMatrix second = default;

        // The shape is the sum of the pyramids from its first corner to each side.
        foreach ((int a, int b, int c) in sides)
        {
            Double3 first = corners[a] - corners[0];
            Double3 next = corners[b] - corners[0];
            Double3 last = corners[c] - corners[0];
            double part = Double3.Dot(first, Double3.Cross(next, last)) / 6;
            Double3 sum = first + next + last;
            volume += part;
            moment += sum * (part / 4);
            second += (Square(first) + Square(next) + Square(last) + Square(sum)) * (part / 20);
        }

        if (volume <= 0)
        {
            return default;
        }

        Double3 middle = moment * (1 / volume);
        SymmetricMatrix about = second + (Square(middle) * -volume);
        return new ArcMass(volume, corners[0] + middle,
            new SymmetricMatrix(about.Yy + about.Zz, about.Xx + about.Zz, about.Xx + about.Yy, -about.Xy, -about.Xz, -about.Yz));

        double Off() => (random.NextDouble() - 0.5) * 2 * Scatter;
    }

    private static SymmetricMatrix Square(Double3 value) =>
        new(value.X * value.X, value.Y * value.Y, value.Z * value.Z, value.X * value.Y, value.X * value.Z, value.Y * value.Z);

    /// <summary>The sides of the smallest convex shape around some corners, as triangles that turn to the left seen from outside.</summary>
    private static List<(int A, int B, int C)> Hull(Double3[] corners)
    {
        int second = Farthest(corners, corner => (corner - corners[0]).LengthSquared());
        Double3 along = corners[second] - corners[0];
        int third = Farthest(corners, corner => Double3.Cross(along, corner - corners[0]).LengthSquared());
        Double3 up = Double3.Cross(along, corners[third] - corners[0]);
        int fourth = Farthest(corners, corner => Math.Abs(Double3.Dot(up, corner - corners[0])));
        double size = along.Length();
        double height = Double3.Dot(up, corners[fourth] - corners[0]);
        if (size == 0 || Math.Abs(height) <= Flat * up.Length() * size)
        {
            return [];
        }

        // A pyramid of four corners far from each other, then every other corner outside what there is so far.
        List<(int A, int B, int C)> sides = height < 0
            ? [(0, second, third), (0, third, fourth), (third, second, fourth), (second, 0, fourth)]
            : [(0, third, second), (0, fourth, third), (third, fourth, second), (second, fourth, 0)];
        foreach (int corner in Enumerable.Range(0, corners.Length))
        {
            List<(int A, int B, int C)> seen = [.. sides.Where(side => IsOutside(side, corner))];
            if (seen.Count == 0)
            {
                continue;
            }

            // The sides the corner sees give way to sides from their outline to it.
            HashSet<(int From, int To)> edges = [.. seen.SelectMany(side => new[] { (side.A, side.B), (side.B, side.C), (side.C, side.A) })];
            sides.RemoveAll(seen.Contains);
            sides.AddRange(edges.Where(edge => !edges.Contains((edge.To, edge.From))).Select(edge => (edge.From, edge.To, corner)));
        }

        return sides;

        bool IsOutside((int A, int B, int C) side, int corner)
        {
            Double3 normal = Double3.Cross(corners[side.B] - corners[side.A], corners[side.C] - corners[side.A]);
            return Double3.Dot(normal, corners[corner] - corners[side.A]) > 0;
        }
    }

    private static int Farthest(Double3[] corners, Func<Double3, double> distance) => Enumerable.Range(0, corners.Length).MaxBy(index => distance(corners[index]));
}
