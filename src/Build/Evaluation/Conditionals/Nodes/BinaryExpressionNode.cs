// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace Microsoft.Build.Evaluation;

/// <summary>
///  The base class for operations with two operands: <c>and</c>, <c>or</c>, and comparisons.
/// </summary>
internal abstract class BinaryExpressionNode : BooleanExpressionNode
{
    /// <summary>
    ///  Gets or sets the left operand. The parser always sets it.
    /// </summary>
    internal ExpressionNode Left { get; set; } = null!;

    /// <summary>
    ///  Gets or sets the right operand. The parser always sets it.
    /// </summary>
    internal ExpressionNode Right { get; set; } = null!;

    /// <inheritdoc cref="ExpressionNode"/>
    internal override bool IsUnexpandedValueEmpty()
        => Left.IsUnexpandedValueEmpty() && Right.IsUnexpandedValueEmpty();
}
