// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  A boolean keyword, unquoted or quoted: <c>true</c>, <c>on</c>, or <c>yes</c> for true, and <c>false</c>,
///  <c>off</c>, or <c>no</c> for false, in any case. A quoted keyword can be negated with a leading <c>!</c>, as in
///  <c>'!false'</c>.
/// </summary>
/// <param name="text">The keyword, as written in the condition, without quotes.</param>
/// <param name="value">The boolean value of the keyword.</param>
/// <remarks>
///  The scanner decides the value, so evaluation never parses the text. The text is kept as written, because a
///  comparison with a value that isn't a boolean falls back to comparing text, and the conditioned properties table
///  records the text.
/// </remarks>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
internal sealed class BooleanLiteralExpressionNode(string text, bool value) : ExpressionNode
{
    private readonly string _text = text;
    private readonly bool _value = value;

    /// <inheritdoc/>
    /// <remarks>
    ///  A boolean keyword always evaluates to its value, so this always succeeds.
    /// </remarks>
    internal override bool TryBoolEvaluate(ConditionEvaluator.IConditionEvaluationState state, out bool result)
    {
        result = _value;
        return true;
    }

    /// <inheritdoc/>
    /// <remarks>
    ///  A boolean keyword is never a number, so this always fails.
    /// </remarks>
    internal override bool TryNumericEvaluate(ConditionEvaluator.IConditionEvaluationState state, out double result)
    {
        result = default;
        return false;
    }

    /// <inheritdoc/>
    /// <remarks>
    ///  A boolean keyword is never a version, so this always fails.
    /// </remarks>
    internal override bool TryVersionEvaluate(ConditionEvaluator.IConditionEvaluationState state, [NotNullWhen(true)] out Version? result)
    {
        result = null;
        return false;
    }

    /// <inheritdoc/>
    /// <remarks>
    ///  A boolean keyword is never empty.
    /// </remarks>
    internal override bool IsUnexpandedValueEmpty()
        => false;

    /// <inheritdoc/>
    /// <returns>
    ///  The keyword, as written in the condition.
    /// </returns>
    internal override string GetUnexpandedValue(ConditionEvaluator.IConditionEvaluationState state)
        => _text;

    /// <inheritdoc/>
    /// <returns>
    ///  The keyword, as written in the condition, which is the same before and after expansion.
    /// </returns>
    internal override string GetExpandedValue(ConditionEvaluator.IConditionEvaluationState state)
        => _text;

    internal override string DebuggerDisplay => $"{_text} ({_value})";
}
