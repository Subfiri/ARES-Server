using Ares.Structs.Core.Assets;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// The native classes and structs of the trees an ARC's behaviour is made of and of the queries it finds places with, as cooked
/// unversioned property blocks index them. A member that is null is not known; read those classes up to the first unknown one.
/// </summary>
public static class ArcBehaviorStructs
{
    private static readonly PropertyType s_float = Provided("AIDataProviderFloatValue", PropertyType.Float);

    private static readonly PropertyType s_int = Provided("AIDataProviderIntValue", PropertyType.Int32);

    private static readonly PropertyType s_bool = Provided("AIDataProviderBoolValue", PropertyType.Bool);

    private static readonly PropertyType s_curve = PropertyType.StructOf(EngineStructs.RuntimeFloatCurve);

    // What every test of a query has.
    private static readonly StructSchema s_test = new("EnvQueryTest",
    [
        new PropertyField("TestOrder", PropertyType.Int32),
        new PropertyField("TestPurpose", PropertyType.ByteEnum),
        new PropertyField("TestComment", PropertyType.String),
        new PropertyField("MultipleContextFilterOp", PropertyType.ByteEnum),
        new PropertyField("MultipleContextScoreOp", PropertyType.ByteEnum),
        new PropertyField("FilterType", PropertyType.ByteEnum),
        new PropertyField("BoolValue", s_bool),
        new PropertyField("FloatValueMin", s_float),
        new PropertyField("FloatValueMax", s_float),
        new PropertyField("ScoringEquation", PropertyType.ByteEnum),
        new PropertyField("ClampMinType", PropertyType.ByteEnum),
        new PropertyField("ClampMaxType", PropertyType.ByteEnum),
        new PropertyField("NormalizationType", PropertyType.ByteEnum),
        new PropertyField("ScoreClampMin", s_float),
        new PropertyField("ScoreClampMax", s_float),
        new PropertyField("ScoringFactor", s_float),
        new PropertyField("ReferenceValue", s_float),
        new PropertyField("bDefineReferenceValue", PropertyType.Bool),
        new PropertyField("bWorkOnFloatValues", PropertyType.Bool),
        new PropertyField("VerNum", PropertyType.Int32),
    ]);

    private static readonly StructSchema s_direction = new("EnvDirection",
    [
        new PropertyField("LineFrom", PropertyType.Object),
        new PropertyField("LineTo", PropertyType.Object),
        new PropertyField("Rotation", PropertyType.Object),
        new PropertyField("DirMode", PropertyType.ByteEnum),
    ]);

    // What every node of a tree has.
    private static readonly StructSchema s_node = new("BTNode",
    [
        new PropertyField("NodeName", PropertyType.String),
        new PropertyField("TreeAsset", PropertyType.Object),
        new PropertyField("ParentNode", PropertyType.Object),
    ]);

    private static readonly StructSchema s_child = new("BTCompositeChild",
    [
        new PropertyField("ChildComposite", PropertyType.Object),
        new PropertyField("ChildTask", PropertyType.Object),
        new PropertyField("Decorators", PropertyType.ArrayOf(PropertyType.Object)),
        new PropertyField("DecoratorOps", PropertyType.ArrayOf(PropertyType.StructOf(new StructSchema("BTDecoratorLogic",
        [
            new PropertyField("Operation", PropertyType.ByteEnum),
            new PropertyField("Number", PropertyType.UInt16),
        ])))),
    ]);

    /// <summary><c>UBTCompositeNode</c>: its children in order.</summary>
    public static StructSchema Composite { get; } = new("BTCompositeNode",
    [
        new PropertyField("Children", PropertyType.ArrayOf(PropertyType.StructOf(s_child))),
        new PropertyField("Services", PropertyType.ArrayOf(PropertyType.Object)),
        new PropertyField("bApplyDecoratorScope", PropertyType.Bool),
    ], s_node);

    /// <summary>A composite with a member of its own first, as <c>UBTComposite_Utility</c> and <c>UBTComposite_SimpleParallel</c>.</summary>
    public static StructSchema CompositeWithMode { get; } = new("BTComposite_Mode", [new PropertyField("Mode", PropertyType.ByteEnum)], Composite);

    /// <summary><c>UBTTask_BlueprintBase</c>, the native class of a task: what runs along with it.</summary>
    public static StructSchema Task { get; } = new("BTTask_BlueprintBase",
    [
        .. new PropertyField?[3],
        new PropertyField("bShowPropertyDetails", PropertyType.Bool),
        new PropertyField("Services", PropertyType.ArrayOf(PropertyType.Object)),
        new PropertyField("bIgnoreRestartSelf", PropertyType.Bool),
    ], s_node);

    /// <summary><c>UBTDecorator_UtilityCalculationBase</c>: the name of the scores a child is chosen by.</summary>
    public static StructSchema UtilityDecorator { get; } = new("BTDecorator_UtilityCalculationBase",
    [
        .. new PropertyField?[2],
        new PropertyField("UtilityData", PropertyType.Object),
        new PropertyField("UtilityName", PropertyType.Name),
    ]);

    /// <summary><c>UBTDecorator_UtilityConstant</c>: the score of a child that is always the same.</summary>
    public static StructSchema UtilityConstant { get; } = new("BTDecorator_UtilityConstant",
    [
        new PropertyField("UtilityValue", PropertyType.Float),
        .. new PropertyField?[2],
    ]);

    /// <summary><c>FBlackboardKeySelector</c>: the name of what a node reads or writes.</summary>
    public static StructSchema KeySelector { get; } = new("BlackboardKeySelector",
    [
        new PropertyField("AllowedTypes", PropertyType.ArrayOf(PropertyType.Object)),
        new PropertyField("SelectedKeyName", PropertyType.Name),
        new PropertyField("SelectedKeyType", PropertyType.Object),
        new PropertyField("SelectedKeyID", PropertyType.Byte),
        new PropertyField("bNoneIsAllowedValue", PropertyType.Bool),
    ]);

    /// <summary><c>UEnvQuery</c>: a query, with its ways to find places.</summary>
    public static StructSchema Query { get; } = new("EnvQuery",
    [
        new PropertyField("QueryName", PropertyType.Name),
        new PropertyField("Options", PropertyType.ArrayOf(PropertyType.Object)),
    ]);

    /// <summary><c>UEnvQueryOption</c>: where the places are, and what makes one better than another.</summary>
    public static StructSchema QueryOption { get; } = new("EnvQueryOption",
    [
        new PropertyField("Generator", PropertyType.Object),
        new PropertyField("Tests", PropertyType.ArrayOf(PropertyType.Object)),
    ]);

    /// <summary><c>UEmbarkEnvQueryGenerator_DynamicShape</c>: rings whose size goes by how far the ARC is from their middle.</summary>
    public static StructSchema ShapeGenerator { get; } = new("EmbarkEnvQueryGenerator_DynamicShape",
    [
        new PropertyField("Center", PropertyType.Object),
        new PropertyField("Toward", PropertyType.Object),
        .. new PropertyField?[5],
        new PropertyField("MinDistance", PropertyType.Float),
        new PropertyField("MaxDistance", PropertyType.Float),
        .. new PropertyField?[6],
        new PropertyField("InnerRadius", s_curve),
        new PropertyField("OuterRadius", s_curve),
        new PropertyField("Spacing", s_curve),
        null,
        new PropertyField("ArcAngle", s_curve),
    ]);

    /// <summary><c>UEnvQueryGenerator_Composite</c>: the places of several others.</summary>
    public static StructSchema CompositeGenerator { get; } = new("EnvQueryGenerator_Composite", [new PropertyField("Generators", PropertyType.ArrayOf(PropertyType.Object))]);

    /// <summary><c>UEnvQueryGenerator_Donut</c>: rings of a fixed size.</summary>
    public static StructSchema DonutGenerator { get; } = new("EnvQueryGenerator_Donut",
    [
        new PropertyField("InnerRadius", s_float),
        new PropertyField("OuterRadius", s_float),
        new PropertyField("NumberOfRings", s_int),
        new PropertyField("PointsPerRing", s_int),
        new PropertyField("ArcDirection", PropertyType.StructOf(s_direction)),
        new PropertyField("ArcAngle", s_float),
        new PropertyField("bUseSpiralPattern", PropertyType.Bool),
        new PropertyField("Center", PropertyType.Object),
        new PropertyField("bDefineArc", PropertyType.Bool),
    ]);

    /// <summary><c>UEnvQueryTest_Distance</c>: how far a place is from something.</summary>
    public static StructSchema DistanceTest { get; } = new("EnvQueryTest_Distance",
    [
        new PropertyField("TestMode", PropertyType.ByteEnum),
        new PropertyField("DistanceTo", PropertyType.Object),
    ], s_test);

    /// <summary><c>UEnvQueryTest_Dot</c>: how much two directions agree.</summary>
    public static StructSchema DotTest { get; } = new("EnvQueryTest_Dot",
    [
        new PropertyField("LineA", PropertyType.StructOf(s_direction)),
        new PropertyField("LineB", PropertyType.StructOf(s_direction)),
        new PropertyField("TestMode", PropertyType.ByteEnum),
        new PropertyField("bAbsoluteValue", PropertyType.Bool),
    ], s_test);

    /// <summary><c>UEnvQueryTest_Trace</c>: whether something is in between.</summary>
    public static StructSchema TraceTest { get; } = new("EnvQueryTest_Trace",
    [
        new PropertyField("TraceData", PropertyType.StructOf(new StructSchema("EnvTraceData",
        [
            new PropertyField("VersionNum", PropertyType.Int32),
            new PropertyField("NavigationFilter", PropertyType.Object),
            new PropertyField("ProjectDown", PropertyType.Float),
            new PropertyField("ProjectUp", PropertyType.Float),
            new PropertyField("ExtentX", PropertyType.Float),
            new PropertyField("ExtentY", PropertyType.Float),
            new PropertyField("ExtentZ", PropertyType.Float),
            new PropertyField("PostProjectionVerticalOffset", PropertyType.Float),
            new PropertyField("TraceChannel", PropertyType.ByteEnum),
            new PropertyField("SerializedChannel", PropertyType.ByteEnum),
        ]))),
        new PropertyField("TraceFromContext", s_bool),
        new PropertyField("ItemHeightOffset", s_float),
        new PropertyField("ContextHeightOffset", s_float),
        new PropertyField("Context", PropertyType.Object),
    ], s_test);

    // A value a query may be given from outside; without that, it is the default one.
    private static PropertyType Provided(string name, PropertyType type) => PropertyType.StructOf(new StructSchema(name,
    [
        new PropertyField("DefaultValue", type),
        null,
        new PropertyField("DataBinding", PropertyType.Object),
        new PropertyField("DataField", PropertyType.Name),
    ]));
}
