using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Ares.Common.GameData;

namespace Ares.Raid.World.Enemies.Movement.Trained;

/// <summary>
/// The neural network of a way of walking: what an ARC feels and sees in, its actions out. The first layers look at each
/// point it sees alone; the largest values over all points go with what it feels into the other layers. Every layer but the
/// last gives 0 for what is below 0, and the actions are the hyperbolic tangent of what the last one gives. It never
/// changes, so every ARC of every raid shares it; what changes while it runs is in an <see cref="ArcWalkScratch"/>.
/// </summary>
public sealed class ArcWalkNetwork
{
    // What the last layer gives counts only between these.
    private const float MostAction = 5;

    private readonly Layer[] _pointLayers;
    private readonly Layer[] _layers;
    private readonly int _widestPointLayer;
    private readonly int _widestLayer;
    private readonly int _actions;

    /// <summary>Builds the network of a way of walking.</summary>
    /// <param name="walk">The way of walking.</param>
    /// <param name="weights">Its weights (<see cref="ArcTrainedWalks.ReadWeights"/>).</param>
    /// <exception cref="ArgumentException">The weights are not as many as the network has.</exception>
    public ArcWalkNetwork(ArcTrainedWalk walk, ReadOnlySpan<float> weights)
    {
        ArgumentNullException.ThrowIfNull(walk);
        if (weights.Length != walk.WeightCount())
        {
            throw new ArgumentException($"The network of {walk.Name} has {walk.WeightCount()} weights, not {weights.Length}", nameof(weights));
        }

        Points = walk.Sight.Points;
        Features = walk.Features;
        _actions = walk.Actions;
        List<Layer> layers = [];
        foreach ((int inputs, int outputs) in walk.Shape())
        {
            // The layers after the points are stored input by input, because most of what they read is 0 and can be left out.
            bool byInput = layers.Count >= walk.PointLayers.Length;
            layers.Add(new Layer(inputs, outputs, weights[..(inputs * outputs)], weights.Slice(inputs * outputs, outputs), byInput));
            weights = weights[((inputs + 1) * outputs)..];
        }

        _pointLayers = [.. layers.Take(walk.PointLayers.Length)];
        _layers = [.. layers.Skip(walk.PointLayers.Length)];
        _widestPointLayer = Math.Max(ArcTrainedWalk.PointValues, _pointLayers.Max(static layer => layer.Outputs));
        _widestLayer = _layers.Max(static layer => Padded(layer.Outputs));
    }

    /// <summary>How many points it reads, each with <see cref="ArcTrainedWalk.PointValues"/> values.</summary>
    public int Points { get; }

    /// <summary>How many values of what the ARC feels it reads.</summary>
    public int Features { get; }

    /// <summary>Asks the network.</summary>
    /// <param name="points">What the ARC sees, point after point.</param>
    /// <param name="features">What it feels.</param>
    /// <param name="actions">Gets the actions, between -1 and 1.</param>
    /// <param name="scratch">Room to work in.</param>
    public void Decide(ReadOnlySpan<float> points, ReadOnlySpan<float> features, Span<float> actions, ArcWalkScratch scratch)
    {
        ArgumentNullException.ThrowIfNull(scratch);
        ArgumentOutOfRangeException.ThrowIfNotEqual(points.Length, Points * ArcTrainedWalk.PointValues);
        ArgumentOutOfRangeException.ThrowIfNotEqual(features.Length, Features);
        ArgumentOutOfRangeException.ThrowIfNotEqual(actions.Length, _actions);
        int width = Padded(Points);
        int seen = _pointLayers[^1].Outputs;
        (float[] from, float[] to) = scratch.Room(_widestPointLayer * width, seen + Features, _widestLayer);

        // The same value of every point stands side by side, so that one instruction works on several points.
        for (int value = 0; value < ArcTrainedWalk.PointValues; value++)
        {
            Span<float> row = from.AsSpan(value * width, width);
            for (int point = 0; point < Points; point++)
            {
                row[point] = points[(point * ArcTrainedWalk.PointValues) + value];
            }

            row[Points..].Clear();
        }

        foreach (Layer layer in _pointLayers)
        {
            layer.RunPoints(from, to, width);
            (from, to) = (to, from);
        }

        Span<float> largest = scratch.Merged.AsSpan(0, seen);
        for (int value = 0; value < seen; value++)
        {
            largest[value] = Largest(from.AsSpan(value * width, Points));
        }

        features.CopyTo(scratch.Merged.AsSpan(seen));
        (float[] read, float[] given) = (scratch.Merged, scratch.Front);
        for (int layer = 0; layer < _layers.Length; layer++)
        {
            _layers[layer].Run(read.AsSpan(0, _layers[layer].Inputs), given, cut: layer < _layers.Length - 1);
            (read, given) = (given, read == scratch.Merged ? scratch.Back : read);
        }

        for (int action = 0; action < actions.Length; action++)
        {
            actions[action] = MathF.Tanh(Math.Clamp(read[action], -MostAction, MostAction));
        }
    }

    private static int Padded(int count) => (count + Vector<float>.Count - 1) / Vector<float>.Count * Vector<float>.Count;

    private static float Largest(ReadOnlySpan<float> values)
    {
        float largest = float.NegativeInfinity;
        foreach (float value in values)
        {
            largest = Math.Max(largest, value);
        }

        return largest;
    }

    /// <summary>One layer: each value it gives is the sum of what it reads, each times a weight, and a number of its own.</summary>
    private sealed class Layer
    {
        private readonly float[] _weights;
        private readonly float[] _added;
        private readonly int _stride;

        public Layer(int inputs, int outputs, ReadOnlySpan<float> weights, ReadOnlySpan<float> added, bool byInput)
        {
            Inputs = inputs;
            Outputs = outputs;
            _stride = byInput ? Padded(outputs) : inputs;
            _added = new float[Padded(outputs)];
            added.CopyTo(_added);
            _weights = new float[byInput ? inputs * _stride : weights.Length];
            if (!byInput)
            {
                weights.CopyTo(_weights);
                return;
            }

            for (int output = 0; output < outputs; output++)
            {
                for (int input = 0; input < inputs; input++)
                {
                    _weights[(input * _stride) + output] = weights[(output * inputs) + input];
                }
            }
        }

        public int Inputs { get; }

        public int Outputs { get; }

        /// <summary>Runs a layer that looks at each point alone, for all of them; what is below 0 becomes 0.</summary>
        public void RunPoints(float[] from, float[] to, int width)
        {
            int step = Vector<float>.Count;
            ref float read = ref MemoryMarshal.GetArrayDataReference(from);
            ref float given = ref MemoryMarshal.GetArrayDataReference(to);
            ref float weights = ref MemoryMarshal.GetArrayDataReference(_weights);
            for (int output = 0; output < Outputs; output += 4)
            {
                // A number of outputs that is not a multiple of 4 runs the last ones again.
                int first = Math.Max(Math.Min(output, Outputs - 4), 0);
                int second = Math.Min(first + 1, Outputs - 1);
                int third = Math.Min(first + 2, Outputs - 1);
                int fourth = Math.Min(first + 3, Outputs - 1);
                for (int point = 0; point < width; point += 2 * step)
                {
                    int next = point + step < width ? point + step : point;
                    Vector<float> a0 = new(_added[first]), b0 = new(_added[second]), c0 = new(_added[third]), d0 = new(_added[fourth]);
                    Vector<float> a1 = a0, b1 = b0, c1 = c0, d1 = d0;
                    for (int input = 0; input < Inputs; input++)
                    {
                        Vector<float> x0 = Vector.LoadUnsafe(ref read, (nuint)((input * width) + point));
                        Vector<float> x1 = Vector.LoadUnsafe(ref read, (nuint)((input * width) + next));
                        Vector<float> weight = new(Unsafe.Add(ref weights, (first * Inputs) + input));
                        a0 = Vector.MultiplyAddEstimate(x0, weight, a0);
                        a1 = Vector.MultiplyAddEstimate(x1, weight, a1);
                        weight = new Vector<float>(Unsafe.Add(ref weights, (second * Inputs) + input));
                        b0 = Vector.MultiplyAddEstimate(x0, weight, b0);
                        b1 = Vector.MultiplyAddEstimate(x1, weight, b1);
                        weight = new Vector<float>(Unsafe.Add(ref weights, (third * Inputs) + input));
                        c0 = Vector.MultiplyAddEstimate(x0, weight, c0);
                        c1 = Vector.MultiplyAddEstimate(x1, weight, c1);
                        weight = new Vector<float>(Unsafe.Add(ref weights, (fourth * Inputs) + input));
                        d0 = Vector.MultiplyAddEstimate(x0, weight, d0);
                        d1 = Vector.MultiplyAddEstimate(x1, weight, d1);
                    }

                    Store(ref given, (first * width) + point, a0);
                    Store(ref given, (first * width) + next, a1);
                    Store(ref given, (second * width) + point, b0);
                    Store(ref given, (second * width) + next, b1);
                    Store(ref given, (third * width) + point, c0);
                    Store(ref given, (third * width) + next, c1);
                    Store(ref given, (fourth * width) + point, d0);
                    Store(ref given, (fourth * width) + next, d1);
                }
            }

            return;

            static void Store(ref float to, int at, Vector<float> value) => Vector.Max(value, Vector<float>.Zero).StoreUnsafe(ref to, (nuint)at);
        }

        /// <summary>Runs a layer that reads single values.</summary>
        /// <param name="from">What it reads.</param>
        /// <param name="to">Gets what it gives.</param>
        /// <param name="cut">Whether what is below 0 becomes 0.</param>
        public void Run(ReadOnlySpan<float> from, float[] to, bool cut)
        {
            _added.CopyTo(to, 0);
            ref float weights = ref MemoryMarshal.GetArrayDataReference(_weights);
            ref float given = ref MemoryMarshal.GetArrayDataReference(to);
            Span<int> chosen = stackalloc int[8];
            int count = 0;
            for (int input = 0; input < Inputs; input++)
            {
                if (from[input] == 0)
                {
                    continue;
                }

                chosen[count++] = input;
                if (count < chosen.Length)
                {
                    continue;
                }

                AddEight(from, chosen, ref weights, ref given);
                count = 0;
            }

            for (int left = 0; left < count; left++)
            {
                Vector<float> value = new(from[chosen[left]]);
                ref float column = ref Unsafe.Add(ref weights, chosen[left] * _stride);
                for (int output = 0; output < _stride; output += Vector<float>.Count)
                {
                    Vector.MultiplyAddEstimate(value, Vector.LoadUnsafe(ref column, (nuint)output), Vector.LoadUnsafe(ref given, (nuint)output)).StoreUnsafe(ref given, (nuint)output);
                }
            }

            if (!cut)
            {
                return;
            }

            for (int output = 0; output < _stride; output += Vector<float>.Count)
            {
                Vector.Max(Vector.LoadUnsafe(ref given, (nuint)output), Vector<float>.Zero).StoreUnsafe(ref given, (nuint)output);
            }
        }

        private void AddEight(ReadOnlySpan<float> from, ReadOnlySpan<int> inputs, ref float weights, ref float given)
        {
            ref float w0 = ref Unsafe.Add(ref weights, inputs[0] * _stride);
            ref float w1 = ref Unsafe.Add(ref weights, inputs[1] * _stride);
            ref float w2 = ref Unsafe.Add(ref weights, inputs[2] * _stride);
            ref float w3 = ref Unsafe.Add(ref weights, inputs[3] * _stride);
            ref float w4 = ref Unsafe.Add(ref weights, inputs[4] * _stride);
            ref float w5 = ref Unsafe.Add(ref weights, inputs[5] * _stride);
            ref float w6 = ref Unsafe.Add(ref weights, inputs[6] * _stride);
            ref float w7 = ref Unsafe.Add(ref weights, inputs[7] * _stride);
            Vector<float> x0 = new(from[inputs[0]]), x1 = new(from[inputs[1]]), x2 = new(from[inputs[2]]), x3 = new(from[inputs[3]]);
            Vector<float> x4 = new(from[inputs[4]]), x5 = new(from[inputs[5]]), x6 = new(from[inputs[6]]), x7 = new(from[inputs[7]]);
            for (int output = 0; output < _stride; output += Vector<float>.Count)
            {
                nuint at = (nuint)output;
                Vector<float> left = Vector.MultiplyAddEstimate(x0, Vector.LoadUnsafe(ref w0, at), Vector.LoadUnsafe(ref given, at));
                Vector<float> right = x1 * Vector.LoadUnsafe(ref w1, at);
                left = Vector.MultiplyAddEstimate(x2, Vector.LoadUnsafe(ref w2, at), left);
                right = Vector.MultiplyAddEstimate(x3, Vector.LoadUnsafe(ref w3, at), right);
                left = Vector.MultiplyAddEstimate(x4, Vector.LoadUnsafe(ref w4, at), left);
                right = Vector.MultiplyAddEstimate(x5, Vector.LoadUnsafe(ref w5, at), right);
                left = Vector.MultiplyAddEstimate(x6, Vector.LoadUnsafe(ref w6, at), left);
                right = Vector.MultiplyAddEstimate(x7, Vector.LoadUnsafe(ref w7, at), right);
                (left + right).StoreUnsafe(ref given, at);
            }
        }
    }
}

/// <summary>Room for a network to work in. One for all ARCs of a raid is enough, as they are asked one after the other.</summary>
public sealed class ArcWalkScratch
{
    private float[] _from = [];
    private float[] _to = [];
    private float[] _points = [];
    private float[] _features = [];

    /// <summary>Room for what a network reads.</summary>
    /// <param name="network">The network.</param>
    /// <returns>Room for what the ARC sees and for what it feels.</returns>
    internal (Memory<float> Points, Memory<float> Features) Input(ArcWalkNetwork network)
    {
        int points = network.Points * ArcTrainedWalk.PointValues;
        _points = Grown(_points, points);
        _features = Grown(_features, network.Features);
        return (_points.AsMemory(0, points), _features.AsMemory(0, network.Features));
    }

    /// <summary>What the layers after the points read first: the largest values of the points, then what the ARC feels.</summary>
    internal float[] Merged { get; private set; } = [];

    /// <summary>What one layer gives to the next.</summary>
    internal float[] Front { get; private set; } = [];

    /// <summary>What the next one gives.</summary>
    internal float[] Back { get; private set; } = [];

    /// <summary>Makes sure there is enough room.</summary>
    /// <param name="points">For the layers that look at points.</param>
    /// <param name="merged">For what the first of the other layers reads.</param>
    /// <param name="values">For what each of those gives.</param>
    /// <returns>The room for the layers that look at points.</returns>
    internal (float[] From, float[] To) Room(int points, int merged, int values)
    {
        (_from, _to) = (Grown(_from, points), Grown(_to, points));
        Merged = Grown(Merged, merged);
        (Front, Back) = (Grown(Front, values), Grown(Back, values));
        return (_from, _to);
    }

    private static float[] Grown(float[] room, int count) => room.Length < count ? new float[count] : room;
}
