// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  The base class for nodes that compute a boolean from other nodes, such as <c>and</c>, <c>!</c>, comparisons, and
///  function calls.
/// </summary>
/// <remarks>
///  An operation always evaluates to a boolean, and never to a number, a version, or a string.
/// </remarks>
internal abstract class BooleanExpressionNode : ExpressionNode
{
    /// <summary>
    ///  Evaluates this operation.
    /// </summary>
    /// <param name="state">The state of the current condition evaluation.</param>
    /// <returns>
    ///  The boolean result of the operation.
    /// </returns>
    protected abstract bool BoolEvaluate(ConditionEvaluator.IConditionEvaluationState state);

    /// <inheritdoc/>
    /// <remarks>
    ///  An operation always evaluates to a boolean, so this always succeeds.
    /// </remarks>
    internal override bool TryBoolEvaluate(ConditionEvaluator.IConditionEvaluationState state, out bool result)
    {
        result = BoolEvaluate(state);
        return true;
    }

    /// <inheritdoc/>
    /// <remarks>
    ///  An operation never evaluates to a number, so this always fails.
    /// </remarks>
    internal override bool TryNumericEvaluate(ConditionEvaluator.IConditionEvaluationState state, out double result)
    {
        result = default;
        return false;
    }

    /// <inheritdoc/>
    /// <remarks>
    ///  An operation never evaluates to a version, so this always fails.
    /// </remarks>
    internal override bool TryVersionEvaluate(ConditionEvaluator.IConditionEvaluationState state, [NotNullWhen(true)] out Version? result)
    {
        result = null;
        return false;
    }

    /// <inheritdoc/>
    /// <returns>
    ///  <see langword="null"/>, since an operation has no string value.
    /// </returns>
    internal override string? GetExpandedValue(ConditionEvaluator.IConditionEvaluationState state)
        => null;

    /// <inheritdoc/>
    /// <returns>
    ///  <see langword="null"/>, since an operation has no string value.
    /// </returns>
    internal override string? GetUnexpandedValue(ConditionEvaluator.IConditionEvaluationState state)
        => null;

    /// <inheritdoc/>
    /// <remarks>
    ///  Operations without operands, such as function calls, have no unexpanded text.
    /// </remarks>
    internal override bool IsUnexpandedValueEmpty()
        => true;
}
