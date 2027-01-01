using System.Formats.Tar;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;

namespace Ares.GameDataExtract.Tests;

/// <summary>A small made-up trained network in the format the game stores them in: two point layers, two others and five actions.</summary>
internal static class SyntheticTrainedModel
{
    public const int Features = 3;
    private const string Pawn = "/Game/Arcs/Walker/Learns/C_Walker_Learns.C_Walker_Learns_C";

    public static int[] PointLayers { get; } = [4, 8];

    public static int[] Layers { get; } = [6, 7, 5];

    /// <summary>The settings stored with it, without those of its senses.</summary>
    /// <param name="more">More settings, after the others.</param>
    public static JsonObject Settings(params (string Kind, string Json)[] more) => Settings(more, []);

    /// <summary>The settings stored with it.</summary>
    /// <param name="more">More settings, after the others.</param>
    /// <param name="first">More settings, before the others.</param>
    public static JsonObject Settings((string Kind, string Json)[] more, (string Kind, string Json)[] first) => new()
    {
        ["GameConfiguration"] = new JsonObject
        {
            ["ActorBounds"] = new JsonObject { ["X"] = 300, ["Y"] = 350, ["Z"] = 170 },
            ["ForceMultiplier"] = 10000,
            ["DecisionFrequency"] = 15,
            ["AgentPawnClass"] = Pawn,
        },
        ["BehaviorConfigurations"] = new JsonArray(new JsonObject
        {
            ["ModuleConfigurations"] = new JsonArray(
            [
                .. first.Concat([s_ahead, s_sight, s_drives]).Concat(more).Select(module => new JsonObject { ["/Script/Angelscript." + module.Kind] = JsonNode.Parse(module.Json) }),
            ]),
        }),
    };

    private static readonly (string Kind, string Json) s_ahead = ("MLMovementSettingsOverrideConfig", """
        { "MinLookAheadDistance": 600, "MaxLookAheadDistance": 800, "bOverrideAcceptanceRadius": true, "AcceptanceRadiusOverride": 250 }
        """);

    private static readonly (string Kind, string Json) s_sight = ("MLPointCloudSensorConfig", """
        {
          "bObservePointPositions": true, "bObservePointNormals": true, "bObserveNoHit": false, "NumberOfPoints": 120, "MaxDistanceInBodyLengths": 4,
          "MaxRaysPerFrame": 10, "MaxTraceLength": 2000, "VelocityLookaheadFactor": 0.5,
          "Groups": [{
            "ObserverNameQuery": "Body", "SamplingWeight": 1, "bAgentControlsRotation": false,
            "Data": {
              "bUseRootRotation": false, "bEvenSamplesOnPlane": false, "AngularOffset_LocalSpace": { "X": 1, "Y": 2, "Z": 3 }, "LinearOffset_LocalSpace": { "X": 4, "Y": 5, "Z": 6 },
              "PhiRange": { "Min": -180, "Max": 180 }, "ThetaRange": { "Min": 90, "Max": 170 }
            }
          }]
        }
        """);

    private static readonly (string Kind, string Json) s_drives = ("PositionDriveConfig", """
        {
          "bMultiplyActionByConstraintLimits": true, "bUseActionToScaleSpring": false, "bConvertDriveToTSS": false, "bUseMirroring": true, "Spring": 12, "Damper": 3.5, "MaxForce": 700,
          "DampingSchedule": { "bEnabled": true }, "ConstraintLimitOverrideGroups": [], "ActionMultiplier": 1.3, "ActionDeltaDeadZone": 0, "TargetFilter": "MinJerk", "TargetFilterTimeHorizon": 0.13
        }
        """);

    /// <summary>The bytes of the asset, and the weights in the order ARES stores them.</summary>
    /// <param name="settings">The settings stored with it.</param>
    /// <param name="change">What to change in the text of its graph.</param>
    public static (byte[] Data, float[] Weights) Asset(JsonObject settings, Func<string, string>? change = null)
    {
        (byte[] archive, float[] weights) = Archive(change ?? (static graph => graph));
        string configuration = new JsonObject { ["game_config"] = settings.ToJsonString() }.ToJsonString();
        MemoryStream stream = new();
        using BinaryWriter writer = new(stream);
        writer.Write(0);
        writer.Write(archive.Length);
        writer.Write(0L);
        writer.Write(archive);
        Write("made by");
        Write("1");
        writer.Write(7L);
        Write("nobody");
        Write("a made-up network");
        writer.Write(0);
        writer.Write(1);
        Write("configuration");
        Write(configuration);
        return (stream.ToArray(), weights);

        void Write(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text + "\0");
            writer.Write(bytes.Length);
            writer.Write(bytes);
        }
    }

    private static (byte[] Archive, float[] Weights) Archive(Func<string, string> change)
    {
        StringBuilder graph = new("version 1.0;\n\ngraph network(epsilon, point_cloud, features) -> (actions) {\n");
        List<float> weights = [];
        Random random = new(5);
        MemoryStream stream = new();
        using (TarWriter tar = new(stream, TarEntryFormat.Ustar, leaveOpen: true))
        {
            Say("epsilon = tract_core_external(shape = [N, 5], datum_type = \"F32\")");
            Say("point_cloud = tract_core_external(shape = [N, 120, 6], datum_type = \"F32\")");
            Say(Invariant($"features = tract_core_external(shape = [N, {Features}], datum_type = \"F32\")"));
            int inputs = 6;
            for (int layer = 0; layer < PointLayers.Length; layer++)
            {
                string name = Invariant($"policy/shared_enc/mlp_model/mlp_model.{layer / 2}/layers/layers.{layer % 2}/layers.{layer % 2}.0/Conv");
                int outputs = PointLayers[layer];
                Say("a = transpose(x, axes = [1, 0, 2])");
                weights.AddRange(Variable($"{name}.einsum.fix_b", 1, outputs, inputs));
                Say("c = matmul(a, b)");
                Say("d = transpose(c, axes = [1, 2, 0])");
                weights.AddRange(Variable($"{name}.bias.reshape.1", 1, outputs, 1));
                Say("e = add(c, d)");
                Say("zero = [[[0.0]]]");
                Say("f = max(e, zero)");
                inputs = outputs;
            }

            Say("g = max_pool(f, size = [1, 1, 120])");
            Say("h = transpose(g, axes = [2, 0, 1])");
            float[] points = Variable(Invariant($"policy/trunk/trunk.0/trunk.0.0/Gemm.ab.concat-einsum-k.0..{inputs}.fix_b"), 1, Layers[0], inputs);
            Say("i = matmul(h, g)");
            Say("j = squeeze(i, axes = [0])");
            float[] features = Variable(Invariant($"policy/trunk/trunk.0/trunk.0.0/Gemm.ab.concat-einsum-slice-k.1.{inputs}..{inputs + Features}"), Layers[0], Features);
            for (int row = 0; row < Layers[0]; row++)
            {
                weights.AddRange(points.AsSpan(row * inputs, inputs));
                weights.AddRange(features.AsSpan(row * Features, Features));
            }

            Say("k = matmul(features, g)");
            Say("l = add(j, k)");
            weights.AddRange(Variable("policy/trunk/trunk.0/trunk.0.0/Gemm.beta_c", 1, Layers[0]));
            Say("m = add(l, k)");
            Say("n = max(m, zero)");
            Full("policy.trunk.1.0.weight.0", "policy/trunk/trunk.1/trunk.1.0/Gemm.beta_c", Layers[0], Layers[1]);
            Say("o = max(n, zero)");
            Full("policy.gaussian_head.mean.weight.0", "policy/gaussian_head/mean/Gemm.beta_c", Layers[1], Layers[2]);
            Say("p = max(o, low)");
            Say("q = min(p, high)");

            // How far the actions strayed while it learned; not kept.
            int kept = weights.Count;
            Full("policy.gaussian_head.log_std.weight.0", "policy/gaussian_head/log_std/Gemm.beta_c", Layers[1], Layers[2]);
            weights.RemoveRange(kept, weights.Count - kept);
            foreach (string operation in (string[])["max", "min", "exp", "mul", "add", "tanh"])
            {
                Say($"r = {operation}(q)");
            }

            Say("actions = r");
            graph.Append("}\n");
            Add("graph.nnef", Encoding.UTF8.GetBytes(change(graph.ToString())));

            void Full(string matrix, string added, int from, int to)
            {
                weights.AddRange(Variable(matrix, to, from));
                Say("s = matmul(n, t)");
                weights.AddRange(Variable(added, 1, to));
                Say("u = add(s, v)");
            }

            float[] Variable(string name, params int[] shape)
            {
                string label = name.StartsWith("policy/", StringComparison.Ordinal) ? "/" + name : name;
                Say($"w = variable<scalar>(label = \"{label}\", shape = [{string.Join(", ", shape)}])");
                float[] values = [.. Enumerable.Range(0, shape.Aggregate((all, size) => all * size)).Select(_ => random.NextSingle())];
                Add(name + ".dat", Tensor(shape, values));
                return values;
            }

            void Add(string name, byte[] content) => tar.WriteEntry(new UstarTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(content) });
        }

        return (stream.ToArray(), [.. weights]);

        void Say(string line) => graph.Append("  ").Append(line).Append(";\n");
    }

    private static byte[] Tensor(int[] shape, float[] values)
    {
        byte[] data = new byte[128 + (values.Length * sizeof(float))];
        using BinaryWriter writer = new(new MemoryStream(data));
        writer.Write((ushort)0xEF4E);
        writer.Write((ushort)1);
        writer.Write(values.Length * sizeof(float));
        writer.Write(shape.Length);
        for (int dimension = 0; dimension < 8; dimension++)
        {
            writer.Write(dimension < shape.Length ? shape[dimension] : 0);
        }

        writer.Write(8 * sizeof(float));
        writer.Write(0);
        MemoryMarshal.AsBytes(values).CopyTo(data.AsSpan(128));
        return data;
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
