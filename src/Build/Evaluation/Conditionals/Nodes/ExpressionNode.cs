// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Build.Internal;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  The base class for all nodes in a parsed condition.
/// </summary>
internal abstract class ExpressionNode
{
    /// <summary>
    ///  Tries to evaluate this node as a boolean.
    /// </summary>
    /// <param name="state">The state of the current condition evaluation.</param>
    /// <param name="result">The boolean value, if this node evaluates to one.</param>
    /// <returns>
    ///  <see langword="true"/> if this node evaluates to a boolean; otherwise, <see langword="false"/>.
    /// </returns>
    internal abstract bool TryBoolEvaluate(ConditionEvaluator.IConditionEvaluationState state, out bool result);

    /// <summary>
    ///  Tries to evaluate this node as a number.
    /// </summary>
    /// <param name="state">The state of the current condition evaluation.</param>
    /// <param name="result">The numeric value, if this node evaluates to one.</param>
    /// <returns>
    ///  <see langword="true"/> if this node evaluates to a number; otherwise, <see langword="false"/>.
    /// </returns>
    internal abstract bool TryNumericEvaluate(ConditionEvaluator.IConditionEvaluationState state, out double result);

    /// <summary>
    ///  Tries to evaluate this node as a version, such as <c>1.2.3</c>.
    /// </summary>
    /// <param name="state">The state of the current condition evaluation.</param>
    /// <param name="result">The version, if this node evaluates to one.</param>
    /// <returns>
    ///  <see langword="true"/> if this node evaluates to a version; otherwise, <see langword="false"/>.
    /// </returns>
    internal abstract bool TryVersionEvaluate(ConditionEvaluator.IConditionEvaluationState state, [NotNullWhen(true)] out Version? result);

    /// <summary>
    ///  Determines whether this node evaluates to an empty string.
    /// </summary>
    /// <param name="state">The state of the current condition evaluation.</param>
    /// <returns>
    ///  <see langword="true"/> if this node evaluates to an empty string; otherwise, <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///  This can be cheaper than fully evaluating the node. Implementations should cache the result so that later calls
    ///  are free.
    /// </remarks>
    internal virtual bool EvaluatesToEmpty(ConditionEvaluator.IConditionEvaluationState state)
        => false;

    /// <summary>
    ///  Gets the value of this node after property, item, and item metadata references are expanded.
    /// </summary>
    /// <param name="state">The state of the current condition evaluation.</param>
    /// <returns>
    ///  The expanded value, or <see langword="null"/> if this node has no string value, such as an operator.
    /// </returns>
    internal abstract string? GetExpandedValue(ConditionEvaluator.IConditionEvaluationState state);

    /// <summary>
    ///  Gets the value of this node before property, item, and item metadata references are expanded.
    /// </summary>
    /// <param name="state">The state of the current condition evaluation.</param>
    /// <returns>
    ///  The unexpanded value, or <see langword="null"/> if this node has no string value, such as an operator.
    /// </returns>
    internal abstract string? GetUnexpandedValue(ConditionEvaluator.IConditionEvaluationState state);

    /// <summary>
    ///  Determines whether the value of this node is empty before references are expanded.
    /// </summary>
    /// <returns>
    ///  <see langword="true"/> if the unexpanded value is empty; otherwise, <see langword="false"/>.
    /// </returns>
    internal abstract bool IsUnexpandedValueEmpty();

    /// <summary>
    ///  Evaluates this node as the root of a condition.
    /// </summary>
    /// <param name="state">The state of the current condition evaluation.</param>
    /// <returns>
    ///  The boolean result of the condition.
    /// </returns>
    /// <exception cref="Exceptions.InvalidProjectFileException">The condition doesn't evaluate to a boolean.</exception>
    internal bool Evaluate(ConditionEvaluator.IConditionEvaluationState state)
    {
        if (!TryBoolEvaluate(state, out bool boolValue))
        {
            ProjectErrorUtilities.ThrowInvalidProject(
                state.ElementLocation,
                ResourceNames.ConditionNotBooleanDetail,
                state.Condition,
                GetExpandedValue(state));
        }

        return boolValue;
    }

    /// <summary>
    ///  Gets the text to show for this node in the debugger.
    /// </summary>
    internal virtual string? DebuggerDisplay { get; }
}
