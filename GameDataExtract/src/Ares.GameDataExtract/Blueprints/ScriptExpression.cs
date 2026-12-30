using System.Collections.Immutable;

namespace Ares.GameDataExtract.Blueprints;

/// <summary>
/// One expression of a compiled Blueprint function.
/// </summary>
/// <param name="Token">What the expression does.</param>
/// <param name="Offset">Its place in the function's script, as jumps name it.</param>
/// <param name="Value">
/// Its own value, by <see cref="Token"/>: a constant, a jump target (<see langword="int"/>), a variable's or called
/// function's name, an object (<see cref="ScriptReference"/>); null when it has none.
/// </param>
/// <param name="Operands">The expressions it holds: arguments, assigned values, elements.</param>
internal sealed record ScriptExpression(ScriptToken Token, int Offset, object? Value, ImmutableArray<ScriptExpression> Operands);

/// <summary>An object a compiled function names: a function it calls, a struct, a constant.</summary>
/// <param name="Value">The object as the function's package refers to it; 0 for none.</param>
internal readonly record struct ScriptReference(int Value);

/// <summary>The expression tokens (<c>EExprToken</c>) <see cref="BlueprintFunction"/> reads.</summary>
internal enum ScriptToken : byte
{
    LocalVariable = 0x00,
    InstanceVariable = 0x01,
    DefaultVariable = 0x02,
    Return = 0x04,
    Jump = 0x06,
    JumpIfNot = 0x07,
    Nothing = 0x0B,
    Let = 0x0F,
    LetBool = 0x14,
    EndFunctionParameters = 0x16,
    Self = 0x17,
    Context = 0x19,
    ContextFailSilent = 0x1A,
    VirtualFunction = 0x1B,
    FinalFunction = 0x1C,
    IntConstant = 0x1D,
    FloatConstant = 0x1E,
    ObjectConstant = 0x20,
    NameConstant = 0x21,
    RotationConstant = 0x22,
    VectorConstant = 0x23,
    ByteConstant = 0x24,
    IntZero = 0x25,
    IntOne = 0x26,
    True = 0x27,
    False = 0x28,
    NoObject = 0x2A,
    IntConstantByte = 0x2C,
    StructConstant = 0x2F,
    EndStructConstant = 0x30,
    SetArray = 0x31,
    EndArray = 0x32,
    Int64Constant = 0x35,
    DoubleConstant = 0x37,
    Cast = 0x38,
    StructMember = 0x42,
    LocalVirtualFunction = 0x45,
    LocalFinalFunction = 0x46,
    LocalOutVariable = 0x48,
    PushExecutionFlow = 0x4C,
    PopExecutionFlow = 0x4D,
    ComputedJump = 0x4E,
    PopExecutionFlowIfNot = 0x4F,
    EndOfScript = 0x53,
    WireTracepoint = 0x5A,
    SkipOffsetConstant = 0x5B,
    AddMulticastDelegate = 0x5C,
    Tracepoint = 0x5E,
    LetObject = 0x5F,
    BindDelegate = 0x61,
    CallMulticastDelegate = 0x63,
    LetValueOnPersistentFrame = 0x64,
    ArrayConstant = 0x65,
    EndArrayConstant = 0x66,
    CallMath = 0x68,
    SwitchValue = 0x69,
    ArrayElement = 0x6B,
}
