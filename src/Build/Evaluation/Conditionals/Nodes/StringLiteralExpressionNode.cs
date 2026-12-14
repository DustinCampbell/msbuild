// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Build.Shared;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  A string that needs no expansion and isn't a boolean: a quoted string such as <c>'Debug'</c>, or an unquoted simple
///  string such as <c>Debug</c>.
/// </summary>
/// <remarks>
///  The string is converted to a number or version as each comparison needs. It never reads or writes the evaluation
///  state.
/// </remarks>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
internal sealed class StringLiteralExpressionNode : ExpressionNode
{
    private readonly string _value;

    /// <summary>
    ///  Initializes a new instance of the <see cref="StringLiteralExpressionNode"/> class.
    /// </summary>
    /// <param name="value">The text of the string, without quotes. It must not be a boolean.</param>
    internal StringLiteralExpressionNode(string value)
    {
        // The scanner makes every boolean string a Truthy or Falsy token, so TryBoolEvaluate can always fail.
        Debug.Assert(!ConversionUtilities.TryConvertStringToBool(value, out _), "A boolean string should be a BooleanLiteralExpressionNode.");
        _value = value;
    }

    /// <inheritdoc/>
    /// <remarks>
    ///  The scanner classifies every string that converts to a boolean as a <see cref="TokenKind.Truthy"/> or
    ///  <see cref="TokenKind.Falsy"/> token, so a string literal is never a boolean, and this always fails.
    /// </remarks>
    internal override bool TryBoolEvaluate(ConditionEvaluator.IConditionEvaluationState state, out bool result)
    {
        result = default;
        return false;
    }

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
