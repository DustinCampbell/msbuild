// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics;
using Microsoft.Build.Internal;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  The <c>!</c> operation, which negates a boolean operand.
/// </summary>
/// <param name="operand">The operand to negate.</param>
/// <remarks>
///  This doesn't update the conditioned properties table.
/// </remarks>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
internal sealed class NotExpressionNode(ExpressionNode operand) : BooleanExpressionNode
{
    /// <summary>
    ///  Gets the operand to negate.
    /// </summary>
    internal ExpressionNode Operand { get; } = operand;

    /// <inheritdoc/>
    /// <exception cref="Exceptions.InvalidProjectFileException">The operand doesn't evaluate to a boolean.</exception>
    protected override bool BoolEvaluate(ConditionEvaluator.IConditionEvaluationState state)
    {
        if (!Operand.TryBoolEvaluate(state, out bool boolValue))
        {
            ProjectErrorUtilities.ThrowInvalidProject(
                state.ElementLocation,
                ResourceNames.ExpressionDoesNotEvaluateToBoolean,
                Operand.GetUnexpandedValue(state),
                Operand.GetExpandedValue(state),
                state.Condition);
        }

        return !boolValue;
    }

    /// <summary>
    ///  Gets the operand's expanded value with <c>!</c> in front, for use in error messages.
    /// </summary>
    /// <param name="state">The state of the current condition evaluation.</param>
    /// <returns>
    ///  The operand's expanded value with <c>!</c> in front.
    /// </returns>
    internal override string GetExpandedValue(ConditionEvaluator.IConditionEvaluationState state)
        => $"!{Operand.GetExpandedValue(state)}";

    /// <summary>
    ///  Gets the operand's unexpanded value with <c>!</c> in front, for use in error messages.
    /// </summary>
    /// <param name="state">The state of the current condition evaluation.</param>
    /// <returns>
    ///  The operand's unexpanded value with <c>!</c> in front.
    /// </returns>
    internal override string GetUnexpandedValue(ConditionEvaluator.IConditionEvaluationState state)
        => $"!{Operand.GetUnexpandedValue(state)}";

    /// <inheritdoc/>
    /// <remarks>
    ///  This is never empty, since the value always starts with <c>!</c>.
    /// </remarks>
    internal override bool IsUnexpandedValueEmpty()
        => false;

    internal override string DebuggerDisplay => $"(not {Operand.DebuggerDisplay})";
}
