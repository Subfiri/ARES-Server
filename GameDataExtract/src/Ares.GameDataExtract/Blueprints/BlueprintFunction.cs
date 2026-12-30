using System.Collections.Immutable;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Core.Geometry;

namespace Ares.GameDataExtract.Blueprints;

/// <summary>
/// A cooked Blueprint function's compiled script. The script's place in the export is found from its end: after it come
/// the function's flags and event graph members only, and before it its size in memory and its size in the package. The
/// parsed expressions must fill both sizes exactly.
/// </summary>
internal sealed class BlueprintFunction
{
    /// <summary>Bytes a cooked function without replication stores after its script: its flags, event graph function and offset.</summary>
    private const int TrailerLength = 3 * sizeof(int);

    /// <summary>Bytes an object or field reference and a name take in the script in memory, which jump targets count in.</summary>
    private const int PointerLength = 8;
    private const int NameLength = 12;

    private readonly CookedPackage _package;
    private readonly string _path;
    private readonly int _end;
    private int _at;
    private int _offset;

    private BlueprintFunction(ExportRef function, int start, int end)
    {
        _package = function.Package;
        _path = function.Path;
        _at = start;
        _end = end;
    }

    /// <summary>The top-level expressions of <paramref name="function"/>, a cooked <c>UFunction</c>.</summary>
    /// <exception cref="InvalidDataException">The export holds no script, or one with an expression this does not read.</exception>
    public static ImmutableArray<ScriptExpression> Read(ExportRef function)
    {
        CookedPackage package = function.Package;
        InvalidDataException? failure = null;
        int start = CookedPackage.StartOf(function.Export), end = CookedPackage.EndOf(function.Export) - TrailerLength;
        for (int at = start; at + (2 * sizeof(int)) < end; at++)
        {
            int script = at + (2 * sizeof(int));
            if (package.ReadInt32(at + sizeof(int)) != end - script)
            {
                continue;
            }

            // The variables stored before the script can hold a number that looks like its size: only the script parses.
            try
            {
                return new BlueprintFunction(function, script, end).Statements(package.ReadInt32(at));
            }
            catch (InvalidDataException error)
            {
                failure = error;
            }
        }

        throw failure ?? new InvalidDataException($"{function.Path} holds no compiled script");
    }

    private ImmutableArray<ScriptExpression> Statements(int length)
    {
        ImmutableArray<ScriptExpression>.Builder statements = ImmutableArray.CreateBuilder<ScriptExpression>();
        while (_at < _end)
        {
            statements.Add(Next());
        }

        return _at == _end && _offset == length && statements[^1].Token == ScriptToken.EndOfScript ? statements.ToImmutable()
            : throw new InvalidDataException($"{_path}: the script ends at {_offset} of {length}");
    }

    private ScriptExpression Next()
    {
        int offset = _offset;
        ScriptToken token = (ScriptToken)Byte();
        return token switch
        {
            ScriptToken.LocalVariable or ScriptToken.InstanceVariable or ScriptToken.DefaultVariable or ScriptToken.LocalOutVariable => Of(Field()),
            ScriptToken.Return or ScriptToken.ComputedJump or ScriptToken.PopExecutionFlowIfNot => Of(null, Next()),
            ScriptToken.Jump or ScriptToken.PushExecutionFlow or ScriptToken.IntConstant or ScriptToken.SkipOffsetConstant => Of(Int32()),
            ScriptToken.JumpIfNot => Of(Int32(), Next()),
            ScriptToken.Let => Of(Field(), Next(), Next()),
            ScriptToken.LetBool or ScriptToken.LetObject or ScriptToken.ArrayElement or ScriptToken.AddMulticastDelegate => Of(null, Next(), Next()),
            ScriptToken.BindDelegate => Of(Name(), Next(), Next()),
            ScriptToken.Context or ScriptToken.ContextFailSilent => Context(),
            ScriptToken.VirtualFunction or ScriptToken.LocalVirtualFunction => new ScriptExpression(token, offset, Name(), Until(ScriptToken.EndFunctionParameters)),
            ScriptToken.FinalFunction or ScriptToken.LocalFinalFunction or ScriptToken.CallMath or ScriptToken.CallMulticastDelegate =>
                new ScriptExpression(token, offset, Object(), Until(ScriptToken.EndFunctionParameters)),
            ScriptToken.FloatConstant => Of((double)BitConverter.Int32BitsToSingle(Int32())),
            ScriptToken.DoubleConstant => Of(Double()),
            ScriptToken.Int64Constant => Of(Int64()),
            ScriptToken.RotationConstant => Of(new Rotator(Double(), Double(), Double())),
            ScriptToken.VectorConstant => Of(new Vector3D(Double(), Double(), Double())),
            ScriptToken.ObjectConstant => Of(Object()),
            ScriptToken.NameConstant => Of(Name()),
            ScriptToken.ByteConstant or ScriptToken.IntConstantByte => Of((int)Byte()),
            ScriptToken.IntZero => Of(0),
            ScriptToken.IntOne => Of(1),
            ScriptToken.True => Of(true),
            ScriptToken.False => Of(false),
            ScriptToken.StructConstant => Struct(),
            ScriptToken.SetArray => new ScriptExpression(token, offset, null, [Next(), .. Until(ScriptToken.EndArray)]),
            ScriptToken.ArrayConstant => Array(),
            ScriptToken.Cast => Of((int)Byte(), Next()),
            ScriptToken.StructMember or ScriptToken.LetValueOnPersistentFrame => Of(Field(), Next()),
            ScriptToken.SwitchValue => Switch(),
            ScriptToken.Self or ScriptToken.Nothing or ScriptToken.NoObject or ScriptToken.PopExecutionFlow or ScriptToken.EndOfScript or ScriptToken.WireTracepoint
                or ScriptToken.Tracepoint or ScriptToken.EndFunctionParameters or ScriptToken.EndStructConstant or ScriptToken.EndArray
                or ScriptToken.EndArrayConstant => Of(null),
            _ => throw new InvalidDataException($"{_path} holds an expression 0x{(byte)token:x2} at {offset}"),
        };

        ScriptExpression Of(object? value, params ImmutableArray<ScriptExpression> operands) => new(token, offset, value, operands);

        // The object, how much of the script to skip without one, the member it gives and what is read of the object.
        ScriptExpression Context()
        {
            ScriptExpression target = Next();
            _ = Int32();
            string member = Field();
            return Of(member, target, Next());
        }

        ScriptExpression Struct()
        {
            ScriptReference type = Object();
            _ = Int32();
            return new ScriptExpression(token, offset, type, Until(ScriptToken.EndStructConstant));
        }

        ScriptExpression Array()
        {
            string element = Field();
            _ = Int32();
            return new ScriptExpression(token, offset, element, Until(ScriptToken.EndArrayConstant));
        }

        // The index, then each case's value and result, then the result of no case.
        ScriptExpression Switch()
        {
            int cases = UInt16();
            _ = Int32();
            ImmutableArray<ScriptExpression>.Builder operands = ImmutableArray.CreateBuilder<ScriptExpression>();
            operands.Add(Next());
            for (int i = 0; i < cases; i++)
            {
                operands.Add(Next());
                _ = Int32();
                operands.Add(Next());
            }

            operands.Add(Next());
            return new ScriptExpression(token, offset, null, operands.ToImmutable());
        }
    }

    private ImmutableArray<ScriptExpression> Until(ScriptToken end)
    {
        ImmutableArray<ScriptExpression>.Builder expressions = ImmutableArray.CreateBuilder<ScriptExpression>();
        while (true)
        {
            ScriptExpression expression = Next();
            if (expression.Token == end)
            {
                return expressions.ToImmutable();
            }

            expressions.Add(expression);
        }
    }

    private byte Byte()
    {
        Advance(sizeof(byte), sizeof(byte));
        return _package.ReadByte(_at - sizeof(byte));
    }

    private int UInt16() => Byte() | (Byte() << 8);

    private int Int32()
    {
        Advance(sizeof(int), sizeof(int));
        return _package.ReadInt32(_at - sizeof(int));
    }

    private long Int64() => (uint)Int32() | ((long)Int32() << 32);

    private double Double()
    {
        Advance(sizeof(double), sizeof(double));
        return _package.ReadDouble(_at - sizeof(double));
    }

    private ScriptReference Object()
    {
        Advance(sizeof(int), PointerLength);
        return new ScriptReference(_package.ReadInt32(_at - sizeof(int)));
    }

    private string Name()
    {
        Advance(2 * sizeof(int), NameLength);
        return _package.ReadName(_at - (2 * sizeof(int)));
    }

    /// <summary>A field's name: a cooked field is the names of its path, from the field up, and the object that holds it.</summary>
    private string Field()
    {
        int names = _package.ReadInt32(_at);
        if (names is < 0 or > 8)
        {
            throw new InvalidDataException($"{_path}: a field path of {names} names at {_offset}");
        }

        string name = names == 0 ? CookedPackage.NoneName : _package.ReadName(_at + sizeof(int));
        Advance((2 * sizeof(int)) + (names * 2 * sizeof(int)), PointerLength);
        return name;
    }

    private void Advance(int stored, int inMemory)
    {
        _at += stored;
        _offset += inMemory;
        if (_at > _end)
        {
            throw new InvalidDataException($"{_path}: an expression runs past the script's end");
        }
    }
}
