// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace Microsoft.Build.Evaluation;

/// <summary>
///  Base class for nodes representing condition function calls, such as <c>Exists('foo')</c>.
/// </summary>
internal abstract class FunctionCallExpressionNode : GenericExpressionNode
{
    /// <summary>
    ///  Evaluates the function call as a boolean.
    /// </summary>
    /// <param name="state">The condition evaluation state.</param>
    /// <returns>
    ///  The boolean result of the function call.
    /// </returns>
    internal abstract bool BoolEvaluate(ConditionEvaluator.IConditionEvaluationState state);

    internal override bool TryBoolEvaluate(ConditionEvaluator.IConditionEvaluationState state, out bool result)
    {
        result = BoolEvaluate(state);
        return true;
    }

    internal override bool TryNumericEvaluate(ConditionEvaluator.IConditionEvaluationState state, out double result)
    {
        result = default;
        return false;
    }

    internal override bool TryVersionEvaluate(ConditionEvaluator.IConditionEvaluationState state, out ConditionVersion result)
    {
        result = default;
        return false;
    }

    internal override string? GetExpandedValue(ConditionEvaluator.IConditionEvaluationState state)
        => null;

    internal override string? GetUnexpandedValue(ConditionEvaluator.IConditionEvaluationState state)
        => null;

    internal override bool IsUnexpandedValueEmpty()
        => false;
}
