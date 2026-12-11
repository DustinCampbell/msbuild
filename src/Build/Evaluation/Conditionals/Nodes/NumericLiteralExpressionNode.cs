// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Build.Shared;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  A number, such as <c>1.5</c> or <c>0x1F</c>.
/// </summary>
/// <remarks>
///  The text isn't validated when it's parsed. A malformed number, such as <c>1.2.3</c>, only fails when it's
///  converted. A number with more than one period can still be evaluated as a version.
/// </remarks>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
internal sealed class NumericLiteralExpressionNode : ExpressionNode
{
    private readonly string _value;

    /// <summary>
    ///  Initializes a new instance of the <see cref="NumericLiteralExpressionNode"/> class.
    /// </summary>
    /// <param name="value">The text of the number.</param>
    internal NumericLiteralExpressionNode(string value)
    {
        Assumed.NotNullOrEmpty(value, "NumericLiteralExpressionNode cannot have empty value");
        _value = value;
    }

    /// <inheritdoc/>
    /// <remarks>
    ///  A number is never a boolean, so this always fails.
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
    /// <returns>
    ///  The text of the number.
    /// </returns>
    internal override string GetExpandedValue(ConditionEvaluator.IConditionEvaluationState state)
        => _value;

    /// <inheritdoc/>
    /// <returns>
    ///  The text of the number.
    /// </returns>
    internal override string GetUnexpandedValue(ConditionEvaluator.IConditionEvaluationState state)
        => _value;

    /// <inheritdoc/>
    /// <remarks>
    ///  A number is never empty.
    /// </remarks>
    internal override bool IsUnexpandedValueEmpty()
        => false;

    internal override string DebuggerDisplay => $"#\"{_value}\"";
}
