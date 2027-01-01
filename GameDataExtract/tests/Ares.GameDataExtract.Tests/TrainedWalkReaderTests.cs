using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Ares.Common.GameData;
using Ares.GameDataExtract.Enemies;
using Ares.Structs.Core.Geometry;

namespace Ares.GameDataExtract.Tests;

/// <summary>Reading the ways of walking ARCs learned, from made-up networks.</summary>
public sealed class TrainedWalkReaderTests
{
    private const string Arc = "/Game/Arcs/Walker/C_Walker.C_Walker_C";

    private static readonly ArcWalker[] s_walkers = [new("/Game/Arcs/Other/C_Other.C_Other_C", []), new(Arc, [])];

    private static readonly (string, string) s_pace = ("LogTargetVelocityRewardConfig", """
        { "MaxSpeed": 500, "bObserveTargetVelocityDirection": true, "bObserveFocusDirection": false }
        """);

    private static readonly (string, string) s_twist = ("MagicForceConfig", """
        { "bUseAngular": true, "bUseLinear": false, "bUseDeltaCorrection": false, "AngularForce": 8000, "ModuleVersion": 1 }
        """);

    [Fact]
    public void A_walk_has_its_settings_and_its_weights_in_the_order_its_layers_read_them()
    {
        (byte[] data, float[] weights) = SyntheticTrainedModel.Asset(SyntheticTrainedModel.Settings(s_pace, ("LastActionConfig", "{}"), ("ResetOnFallOverConfig", "{}"), s_twist));

        (ArcTrainedWalk walk, byte[] stored) = TrainedWalkReader.Read("INF_W_PatrolWalk_001", data, s_walkers);

        Assert.Equal((Arc, ArcTrainedGait.Walk, false), (walk.ArcClass, walk.Gait, walk.Maimed));
        Assert.Equal(SyntheticTrainedModel.PointLayers, walk.PointLayers);
        Assert.Equal(SyntheticTrainedModel.Layers, walk.Layers);
        Assert.Equal(SyntheticTrainedModel.Features, walk.Features);
        Assert.Equal((700, 15, new ArcWalkAhead(600, 800, 250)), (walk.BodyLength, walk.DecisionsPerSecond, walk.Ahead));
        Assert.Equal([new ArcDriveSense(), new ArcPaceSense(500, true, false), new ArcActionSense()], walk.Senses);
        Assert.Equal(new ArcWalkCone(new Vector3D(4, 5, 6), new Rotator(2, 3, 1), -180, 180, 90, 170), Assert.Single(walk.Sight.Cones));
        Assert.Equal((120, 10, 2000, 4, 0.5), (walk.Sight.Points, walk.Sight.RaysPerStep, walk.Sight.Reach, walk.Sight.Lengths, walk.Sight.Lead));
        Assert.Equal(new ArcWalkDrives(120000, 35000, 7e6, 1.3, true, 0.13, 8000), walk.Drives);
        Assert.Equal(walk.WeightCount(), weights.Length);
        Assert.Equal(weights, MemoryMarshal.Cast<byte, float>(stored).ToArray());
    }

    [Theory]
    [InlineData("INF_W_Sprint_004", ArcTrainedGait.Sprint, false)]
    [InlineData("INF_W_Gallop_001", ArcTrainedGait.Sprint, false)]
    [InlineData("INF_W_RotateStop_004", ArcTrainedGait.Stand, false)]
    [InlineData("INF_W_DismemPatrol_001", ArcTrainedGait.Walk, true)]
    [InlineData("INF_W_DismemRotateStop_003", ArcTrainedGait.Stand, true)]
    public void Its_name_tells_when_an_ARC_walks_this_way(string name, ArcTrainedGait gait, bool maimed)
    {
        (byte[] data, _) = SyntheticTrainedModel.Asset(SyntheticTrainedModel.Settings());

        ArcTrainedWalk walk = TrainedWalkReader.Read(name, data, s_walkers).Walk;

        Assert.Equal((gait, maimed, 0), (walk.Gait, walk.Maimed, walk.Drives.Twist));
    }

    [Fact]
    public void A_walk_can_decide_the_friction_of_its_feet_and_swing_its_hips_another_way()
    {
        JsonObject settings = SyntheticTrainedModel.Settings([("TargetAngularVelocityRewardConfig", """{ "AcceptableTargetFacingDeviationDeg": 15 }""")], [Friction(shares: false)]);
        Swing(settings, "upperleg");

        ArcTrainedWalk walk = TrainedWalkReader.Read("INF_W_OmniWalk_001", SyntheticTrainedModel.Asset(settings).Data, s_walkers).Walk;

        Assert.Equal((new ArcWalkGrip(0.2, 2), 100), (walk.Drives.Grip, walk.Drives.Swing1));
        Assert.Equal([new ArcTurnPaceSense(360, 15)], walk.Senses[1..]);

        // Others that ARES does not know.
        Swing(settings, "lowerleg");
        Assert.Contains("PositionDriveConfig", Refused(settings), StringComparison.Ordinal);
        Assert.Contains("MLControlledFriction", Refused(SyntheticTrainedModel.Settings([], [Friction(shares: true)])), StringComparison.Ordinal);

        // The actions of the feet come before those of the joints.
        Assert.Contains("MLControlledFriction", Refused(SyntheticTrainedModel.Settings(Friction(shares: false))), StringComparison.Ordinal);
        return;

        static string Refused(JsonObject settings) =>
            Assert.Throws<InvalidDataException>(() => TrainedWalkReader.Read("INF_W_OmniWalk_001", SyntheticTrainedModel.Asset(settings).Data, s_walkers)).Message;

        static (string, string) Friction(bool shares) => ("MLControlledFrictionCoefficientConfig", $$"""
            {
              "Groups": [{
                "FrictionCombineMode": "Max", "RestitutionOverride": "UsePhysicsMat", "bShareCoefficient": {{(shares ? "true" : "false")}}, "FrictionCoefficientRange": { "Min": 0.2, "Max": 2 },
                "QueryPartTags": { "GameplayTags": [{ "TagName": "Part.Decorator.ID.Leg" }, { "TagName": "Part.Decorator.Group.Relative.Lower" }] }
              }]
            }
            """);

        static void Swing(JsonObject settings, string query)
        {
            JsonArray modules = settings["BehaviorConfigurations"]![0]!["ModuleConfigurations"]!.AsArray();
            JsonNode drives = modules.Select(static module => module!["/Script/Angelscript.PositionDriveConfig"]).First(static module => module is not null)!;
            drives["ConstraintLimitOverrideGroups"] = JsonNode.Parse($$"""[{ "ConstraintQuery": "{{query}}", "Swing1LimitDegrees": 100, "Swing2LimitDegrees": -1, "TwistLimitDegrees": -1 }]""");
        }
    }

    [Fact]
    public void A_walk_ARES_does_not_know_is_refused()
    {
        Assert.Contains("SomethingNewConfig", Refused(SyntheticTrainedModel.Asset(SyntheticTrainedModel.Settings(("SomethingNewConfig", "{}"))).Data), StringComparison.Ordinal);
        Assert.Contains("MagicForceConfig", Refused(SyntheticTrainedModel.Asset(SyntheticTrainedModel.Settings(("MagicForceConfig", """{ "bUseAngular": true, "bUseLinear": true }"""))).Data),
            StringComparison.Ordinal);

        byte[] data = SyntheticTrainedModel.Asset(SyntheticTrainedModel.Settings()).Data;
        Assert.Contains("none of the walking ARCs", Assert.Throws<InvalidDataException>(() => TrainedWalkReader.Read("INF_W_Sprint_004", data, [s_walkers[0]])).Message, StringComparison.Ordinal);
        Assert.Contains("name", Refused(data, "INF_W_Something"), StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => TrainedWalkReader.Read("INF_W_Sprint_004", data[..1000], s_walkers));

        // The same layers put together another way.
        byte[] other = SyntheticTrainedModel.Asset(SyntheticTrainedModel.Settings(), static graph => graph.Replace("n = max(m, zero)", "n = tanh(m)", StringComparison.Ordinal)).Data;
        Assert.Contains("another make", Refused(other), StringComparison.Ordinal);
        return;

        static string Refused(byte[] data, string name = "INF_W_Sprint_004") => Assert.Throws<InvalidDataException>(() => TrainedWalkReader.Read(name, data, s_walkers)).Message;
    }
}
