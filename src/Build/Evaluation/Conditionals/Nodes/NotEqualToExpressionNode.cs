// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Diagnostics;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  The <c>!=</c> comparison.
/// </summary>
/// <param name="left">The left operand.</param>
/// <param name="right">The right operand.</param>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
internal sealed class NotEqualToExpressionNode(ExpressionNode left, ExpressionNode right) : EqualityExpressionNode(left, right)
{
    /// <inheritdoc/>
    /// <returns>
    ///  <see langword="true"/> if the numbers are not equal; otherwise, <see langword="false"/>.
    /// </returns>
    protected override bool Compare(double left, double right)
        => left != right;

    /// <inheritdoc/>
    /// <returns>
    ///  <see langword="true"/> if the booleans are not equal; otherwise, <see langword="false"/>.
    /// </returns>
    protected override bool Compare(bool left, bool right)
        => left != right;

    /// <inheritdoc/>
    /// <returns>
    ///  <see langword="true"/> if the strings are not equal, ignoring case; otherwise, <see langword="false"/>.
    /// </returns>
    protected override bool Compare(string left, string right)
        => !string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    internal override string DebuggerDisplay => $"(!= {Left.DebuggerDisplay} {Right.DebuggerDisplay})";
}