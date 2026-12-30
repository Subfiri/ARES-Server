using System.Collections.Immutable;
using Ares.GameDataExtract.Blueprints;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Core.Geometry;

namespace Ares.GameDataExtract.Tests;

public sealed class BlueprintFunctionTests
{
    private const string PackagePath = "/Game/Weapons/BP_Grip";
    private const string FunctionName = "ModifyWeaponAttributes";

    // Name-map indices: the package path and the function's name come first.
    private const int Stats = 2;
    private const int ReturnValue = 3;
    private const int PhysicalDamage = 4;
    private const int FireRate = 5;
    private const int Noise = 6;
    private const int OverrideFiringMode = 7;

    private static readonly string[] s_names = ["Stats", "ReturnValue", "PhysicalDamage", "FireRate", "Noise", "OverrideFiringMode"];

    [Fact]
    public void A_function_decodes_into_its_statements_and_their_operands()
    {
        // Stats.PhysicalDamage = Call(Stats.PhysicalDamage, 0.5); ReturnValue = Stats; return;
        ImmutableArray<ScriptExpression> statements = Read(
        [
            FunctionBytes.Of(ScriptToken.Let, FunctionBytes.Field(PhysicalDamage), FunctionBytes.Member(Stats, PhysicalDamage),
                FunctionBytes.Call(-3, FunctionBytes.Member(Stats, PhysicalDamage), FunctionBytes.Float(0.5f))),
            FunctionBytes.Of(ScriptToken.Let, FunctionBytes.Field(ReturnValue), FunctionBytes.Of(ScriptToken.LocalOutVariable, FunctionBytes.Field(ReturnValue)),
                FunctionBytes.Local(Stats)),
            .. FunctionBytes.End,
        ]);

        (int Offset, ScriptToken Token, object? Value)[] expected =
        [
            (0, ScriptToken.Let, "PhysicalDamage"),
            (9, ScriptToken.StructMember, "PhysicalDamage"),
            (18, ScriptToken.LocalVariable, "Stats"),
            (27, ScriptToken.CallMath, new ScriptReference(-3)),
            (36, ScriptToken.StructMember, "PhysicalDamage"),
            (45, ScriptToken.LocalVariable, "Stats"),
            (54, ScriptToken.FloatConstant, 0.5),
            (60, ScriptToken.Let, "ReturnValue"),
            (69, ScriptToken.LocalOutVariable, "ReturnValue"),
            (78, ScriptToken.LocalVariable, "Stats"),
            (87, ScriptToken.Return, null),
            (88, ScriptToken.Nothing, null),
            (89, ScriptToken.EndOfScript, null),
        ];
        Assert.Equal(expected, statements.SelectMany(Flatten));
        Assert.Equal([2, 2, 1, 0], statements.Select(statement => statement.Operands.Length));
        Assert.Equal([ScriptToken.StructMember, ScriptToken.FloatConstant], statements[0].Operands[1].Operands.Select(argument => argument.Token));
    }

    [Fact]
    public void Struct_constants_calls_by_name_and_numbers_decode()
    {
        // Stats.FireRate = (0, 1, 1); OverrideFiringMode(Stats, 2); this.Noise = -12.5;
        ImmutableArray<ScriptExpression> statements = Read(
        [
            FunctionBytes.Of(ScriptToken.Let, FunctionBytes.Field(FireRate), FunctionBytes.Member(Stats, FireRate),
                FunctionBytes.Of(ScriptToken.StructConstant, FunctionBytes.Object(-2), FunctionBytes.Int32(12), FunctionBytes.Float(0), FunctionBytes.Float(1),
                    FunctionBytes.Float(1), FunctionBytes.Of(ScriptToken.EndStructConstant))),
            FunctionBytes.Of(ScriptToken.LocalVirtualFunction, FunctionBytes.Name(OverrideFiringMode), FunctionBytes.Local(Stats),
                FunctionBytes.Of(ScriptToken.IntConstant, FunctionBytes.Int32(2)), FunctionBytes.Of(ScriptToken.EndFunctionParameters)),
            FunctionBytes.Of(ScriptToken.Let, FunctionBytes.Field(Noise), FunctionBytes.Of(ScriptToken.InstanceVariable, FunctionBytes.Field(Noise)),
                FunctionBytes.Double(-12.5)),
            .. FunctionBytes.End,
        ]);

        (int Offset, ScriptToken Token, object? Value)[] expected =
        [
            (0, ScriptToken.Let, "FireRate"),
            (9, ScriptToken.StructMember, "FireRate"),
            (18, ScriptToken.LocalVariable, "Stats"),
            (27, ScriptToken.StructConstant, new ScriptReference(-2)),
            (40, ScriptToken.FloatConstant, 0.0),
            (45, ScriptToken.FloatConstant, 1.0),
            (50, ScriptToken.FloatConstant, 1.0),
            (56, ScriptToken.LocalVirtualFunction, "OverrideFiringMode"),
            (69, ScriptToken.LocalVariable, "Stats"),
            (78, ScriptToken.IntConstant, 2),
            (84, ScriptToken.Let, "Noise"),
            (93, ScriptToken.InstanceVariable, "Noise"),
            (102, ScriptToken.DoubleConstant, -12.5),
            (111, ScriptToken.Return, null),
            (112, ScriptToken.Nothing, null),
            (113, ScriptToken.EndOfScript, null),
        ];
        Assert.Equal(expected, statements.SelectMany(Flatten));
    }

    [Fact]
    public void A_jump_names_the_offset_of_the_statement_it_goes_to()
    {
        // A field takes more bytes in the package than in memory, which jumps count in.
        FunctionBytes skipped = FunctionBytes.Of(ScriptToken.Let, FunctionBytes.Field(Stats), FunctionBytes.Local(Stats), FunctionBytes.Local(Stats));
        ImmutableArray<ScriptExpression> statements = Read(
            [FunctionBytes.Of(ScriptToken.JumpIfNot, FunctionBytes.Int32(41), FunctionBytes.Local(Noise)), skipped, .. FunctionBytes.End]);

        Assert.Equal(41, statements[0].Value);
        Assert.Equal([0, 14, 41, 43], statements.Select(statement => statement.Offset));
        Assert.Equal(ScriptToken.Return, Assert.Single(statements, statement => statement.Offset == (int)statements[0].Value!).Token);
    }

    [Fact]
    public void A_field_is_the_first_name_of_its_path_or_none()
    {
        ImmutableArray<ScriptExpression> statements = Read(
        [
            FunctionBytes.Of(ScriptToken.LocalVariable, FunctionBytes.Field(PhysicalDamage, Stats)), FunctionBytes.Of(ScriptToken.LocalVariable, FunctionBytes.Field()),
            .. FunctionBytes.End,
        ]);

        Assert.Equal([(0, "PhysicalDamage"), (9, CookedPackage.NoneName)], statements.Take(2).Select(statement => (statement.Offset, (string)statement.Value!)));
    }

    [Fact]
    public void A_number_before_the_script_that_looks_like_its_size_is_passed_over()
    {
        FunctionBytes[] script = [FunctionBytes.Local(Stats), .. FunctionBytes.End];
        int rest = (2 * sizeof(int)) + script.Sum(statement => statement.Stored.Length);

        ImmutableArray<ScriptExpression> statements = BlueprintFunction.Read(Function(
            FunctionBytes.Export([.. BitConverter.GetBytes(0), .. BitConverter.GetBytes(rest)], script)));

        Assert.Equal([ScriptToken.LocalVariable, ScriptToken.Return, ScriptToken.EndOfScript], statements.Select(statement => statement.Token));
    }

    [Fact]
    public void Bound_functions_and_vectors_decode()
    {
        // FireRate = this.Noise; Stats += FireRate; (1, 2, 3)
        ImmutableArray<ScriptExpression> statements = Read(
        [
            Bind(FireRate, Noise),
            FunctionBytes.Of(ScriptToken.AddMulticastDelegate, FunctionBytes.Of(ScriptToken.InstanceVariable, FunctionBytes.Field(Stats)), FunctionBytes.Local(FireRate)),
            FunctionBytes.Of(ScriptToken.VectorConstant, [.. ((double[])[1, 2, 3]).Select(value => new FunctionBytes(BitConverter.GetBytes(value), 8))]),
            .. FunctionBytes.End,
        ]);

        (int Offset, ScriptToken Token, object? Value)[] expected =
        [
            (0, ScriptToken.BindDelegate, "Noise"),
            (13, ScriptToken.LocalVariable, "FireRate"),
            (22, ScriptToken.Self, null),
            (23, ScriptToken.AddMulticastDelegate, null),
            (24, ScriptToken.InstanceVariable, "Stats"),
            (33, ScriptToken.LocalVariable, "FireRate"),
            (42, ScriptToken.VectorConstant, new Vector3D(1, 2, 3)),
            (67, ScriptToken.Return, null),
            (68, ScriptToken.Nothing, null),
            (69, ScriptToken.EndOfScript, null),
        ];
        Assert.Equal(expected, statements.SelectMany(Flatten));
    }

    [Fact]
    public void A_timer_is_found_by_the_function_it_calls()
    {
        ImmutableArray<ScriptExpression> statements = Read(
        [
            Bind(FireRate, Noise), Timer(FireRate, FunctionBytes.Float(1.5f)), Bind(PhysicalDamage, OverrideFiringMode), Timer(PhysicalDamage, FunctionBytes.Double(2)),
            Bind(Stats, ReturnValue), Timer(Stats, FunctionBytes.Local(Noise)), .. FunctionBytes.End,
        ]);

        // The last one's time is not a constant, and nothing starts a timer for the name after it.
        Assert.Equal([1.5, 2.0, null, null], ((string[])["Noise", "OverrideFiringMode", "ReturnValue", "Stats"]).Select(function => BlueprintTimers.Delay(statements, function)));
    }

    [Fact]
    public void A_function_with_two_timers_has_no_single_time()
    {
        ImmutableArray<ScriptExpression> statements =
            Read([Bind(FireRate, Noise), Timer(FireRate, FunctionBytes.Double(1)), Timer(FireRate, FunctionBytes.Double(2)), .. FunctionBytes.End]);

        Assert.Null(BlueprintTimers.Delay(statements, "Noise"));
    }

    [Fact]
    public void An_unknown_expression_is_refused() =>
        Assert.Contains("an expression 0x60 at 9", Refused(FunctionBytes.Export([], [FunctionBytes.Local(Stats), FunctionBytes.Of((ScriptToken)0x60), .. FunctionBytes.End])),
            StringComparison.Ordinal);

    [Fact]
    public void A_truncated_script_is_refused()
    {
        FunctionBytes cut = FunctionBytes.Of(ScriptToken.DoubleConstant) with { InMemory = 9 };

        Assert.Contains("runs past the script's end", Refused(FunctionBytes.Export([], FunctionBytes.Local(Stats), cut)), StringComparison.Ordinal);
        Assert.Contains("runs past the script's end", Refused(FunctionBytes.Export([], FunctionBytes.Of(ScriptToken.Return))), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, 0, "ends at 11 of 12")]
    [InlineData(-1, 0, "ends at 11 of 10")]
    [InlineData(0, 1, "holds no compiled script")]
    [InlineData(0, -1, "holds no compiled script")]
    public void A_script_of_another_size_than_its_export_gives_is_refused(int inMemory, int stored, string message)
    {
        FunctionBytes[] script = [FunctionBytes.Local(Stats), FunctionBytes.Of(ScriptToken.Nothing), FunctionBytes.Of(ScriptToken.EndOfScript)];

        Assert.Contains(message, Refused(FunctionBytes.Export([], script, 11 + inMemory, script.Sum(statement => statement.Stored.Length) + stored)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_script_without_its_end_is_refused() =>
        Assert.Contains("the script ends at 9 of 9", Refused(FunctionBytes.Export([], FunctionBytes.Local(Stats))), StringComparison.Ordinal);

    // Binds a function of the object itself to a local variable, both by name-map index.
    private static FunctionBytes Bind(int variable, int function) =>
        FunctionBytes.Of(ScriptToken.BindDelegate, FunctionBytes.Name(function), FunctionBytes.Local(variable), FunctionBytes.Of(ScriptToken.Self));

    // ReturnValue = StartTimer(variable, time, false)
    private static FunctionBytes Timer(int variable, FunctionBytes time) => FunctionBytes.Of(ScriptToken.Let, FunctionBytes.Field(ReturnValue), FunctionBytes.Local(ReturnValue),
        FunctionBytes.Call(-3, FunctionBytes.Local(variable), time, FunctionBytes.Of(ScriptToken.False)));

    private static ImmutableArray<ScriptExpression> Read(FunctionBytes[] statements) => BlueprintFunction.Read(Function(FunctionBytes.Export([], statements)));

    private static string Refused(byte[] export) => Assert.Throws<InvalidDataException>(() => BlueprintFunction.Read(Function(export))).Message;

    /// <summary>The function export of a package whose name map holds <see cref="s_names"/>.</summary>
    private static ExportRef Function(byte[] export)
    {
        CookedPackage package = CookedPackage.Parse(SyntheticArchives.Package(PackagePath,
            [(FunctionName, PackageObjectIndex.Null, PackageObjectIndex.Null, 1, export)], extraNames: s_names));
        return new ExportRef(package, package.Exports[0]);
    }

    /// <summary>An expression, then those it holds, in script order.</summary>
    private static IEnumerable<(int Offset, ScriptToken Token, object? Value)> Flatten(ScriptExpression expression) =>
        [(expression.Offset, expression.Token, expression.Value), .. expression.Operands.SelectMany(Flatten)];
}
