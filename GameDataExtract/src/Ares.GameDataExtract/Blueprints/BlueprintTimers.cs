using System.Collections.Immutable;

namespace Ares.GameDataExtract.Blueprints;

/// <summary>Finds the timers a compiled Blueprint function starts: it binds a function of its class to a variable, and starts a timer with that variable and a time.</summary>
internal static class BlueprintTimers
{
    /// <summary>The time after which <paramref name="script"/> has a function of its class called.</summary>
    /// <param name="script">The compiled function that starts the timer.</param>
    /// <param name="function">Name of the function the timer calls.</param>
    /// <returns>The time in seconds; null when the script starts no timer for it, more than one, or one whose time is not a constant.</returns>
    public static double? Delay(ImmutableArray<ScriptExpression> script, string function)
    {
        ScriptExpression[] expressions = [.. script.SelectMany(Flat)];
        ScriptExpression[] bound = [.. expressions.Where(expression => expression is { Token: ScriptToken.BindDelegate, Value: string name } && name == function)];
        if (bound is not [{ Operands: [{ Value: string variable } target, ..] }])
        {
            return null;
        }

        // The call that takes the variable first and a time second. Nothing else does both.
        double[] times =
        [
            .. expressions
                .Where(call => call.Operands is [{ Value: string first } argument, { Token: ScriptToken.FloatConstant or ScriptToken.DoubleConstant }, ..]
                    && argument.Token == target.Token && first == variable)
                .Select(call => (double)call.Operands[1].Value!),
        ];
        return times is [var time] ? time : null;
    }

    private static IEnumerable<ScriptExpression> Flat(ScriptExpression expression) => expression.Operands.SelectMany(Flat).Prepend(expression);
}
