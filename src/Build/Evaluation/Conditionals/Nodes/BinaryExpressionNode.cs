// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace Microsoft.Build.Evaluation;

/// <summary>
///  The base class for operations with two operands: <c>and</c>, <c>or</c>, and comparisons.
/// </summary>
/// <param name="left">The left operand.</param>
/// <param name="right">The right operand.</param>
internal abstract class BinaryExpressionNode(ExpressionNode left, ExpressionNode right) : BooleanExpressionNode
{
    /// <summary>
    ///  Gets the left operand.
    /// </summary>
    internal ExpressionNode Left { get; } = left;

    /// <summary>
    ///  Gets the right operand.
    /// </summary>
    internal ExpressionNode Right { get; } = right;

    /// <inheritdoc cref="ExpressionNode"/>
    internal override bool IsUnexpandedValueEmpty()
        => Left.IsUnexpandedValueEmpty() && Right.IsUnexpandedValueEmpty();
}
