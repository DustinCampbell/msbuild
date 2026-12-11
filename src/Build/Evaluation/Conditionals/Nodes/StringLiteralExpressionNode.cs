// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Build.Shared;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  A string that needs no expansion: a quoted string such as <c>'Debug'</c>, or an unquoted simple string that isn't a
///  boolean keyword, such as <c>Debug</c>.
/// </summary>
/// <param name="value">The text of the string, without quotes.</param>
/// <remarks>
///  The string is converted to a boolean, number, or version as each comparison needs. A quoted string can still be a
///  boolean, such as <c>'true'</c>. It never reads or writes the evaluation state.
/// </remarks>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
internal sealed class StringLiteralExpressionNode(string value) : ExpressionNode
{
    private readonly string _value = value;

    /// <inheritdoc/>
    internal override bool TryBoolEvaluate(ConditionEvaluator.IConditionEvaluationState state, out bool result)
        => ConversionUtilities.TryConvertStringToBool(_value, out result);

    /// <inheritdoc/>
    internal override bool TryNumericEvaluate(ConditionEvaluator.IConditionEvaluationState state, out double result)
        => ConversionUtilities.TryConvertDecimalOrHexToDouble(_value, out result);

    /// <inheritdoc/>
    internal override bool TryVersionEvaluate(ConditionEvaluator.IConditionEvaluationState state, [NotNullWhen(true)] out Version? result)
        => Version.TryParse(_value, out result);

    /// <inheritdoc/>
    internal override bool EvaluatesToEmpty(ConditionEvaluator.IConditionEvaluationState state)
        => _value.Length == 0;

    /// <inheritdoc/>
    internal override bool IsUnexpandedValueEmpty()
        => _value.Length == 0;

    /// <inheritdoc/>
    /// <returns>
    ///  The text of the string.
    /// </returns>
    internal override string GetUnexpandedValue(ConditionEvaluator.IConditionEvaluationState state)
        => _value;

    /// <inheritdoc/>
    /// <returns>
    ///  The text of the string, which is the same before and after expansion.
    /// </returns>
    internal override string GetExpandedValue(ConditionEvaluator.IConditionEvaluationState state)
        => _value;

    internal override string DebuggerDisplay => $"\"{_value}\"";
}
