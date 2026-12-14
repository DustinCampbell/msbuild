// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics;
using Microsoft.Build.Internal;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  The <c>and</c> operation, which is <see langword="true"/> when both operands are <see langword="true"/>.
/// </summary>
/// <param name="left">The left operand.</param>
/// <param name="right">The right operand.</param>
/// <remarks>
///  This doesn't update the conditioned properties table.
/// </remarks>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
internal sealed class AndExpressionNode(ExpressionNode left, ExpressionNode right) : BinaryExpressionNode(left, right)
{
    /// <inheritdoc/>
    /// <remarks>
    ///  The right operand is only evaluated when the left operand is <see langword="true"/>.
    /// </remarks>
    /// <exception cref="Exceptions.InvalidProjectFileException">An evaluated operand doesn't evaluate to a boolean.</exception>
    protected override bool BoolEvaluate(ConditionEvaluator.IConditionEvaluationState state)
    {
        if (!Left.TryBoolEvaluate(state, out bool leftBool))
        {
            ProjectErrorUtilities.ThrowInvalidProject(
                state.ElementLocation,
                ResourceNames.ExpressionDoesNotEvaluateToBoolean,
                Left.GetUnexpandedValue(state),
                Left.GetExpandedValue(state),
                state.Condition);
        }

        // Short-circuit: the right operand can't change the result.
        if (!leftBool)
        {
            return false;
        }

        if (!Right.TryBoolEvaluate(state, out bool rightBool))
        {
            ProjectErrorUtilities.ThrowInvalidProject(
                state.ElementLocation,
                ResourceNames.ExpressionDoesNotEvaluateToBoolean,
                Right.GetUnexpandedValue(state),
                Right.GetExpandedValue(state),
                state.Condition);
        }

        return rightBool;
    }

    internal override string DebuggerDisplay => $"(and {Left.DebuggerDisplay} {Right.DebuggerDisplay})";
}