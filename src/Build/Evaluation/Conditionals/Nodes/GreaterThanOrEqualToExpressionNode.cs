// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Diagnostics;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  The <c>&gt;=</c> comparison.
/// </summary>
/// <param name="left">The left operand.</param>
/// <param name="right">The right operand.</param>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
internal sealed class GreaterThanOrEqualToExpressionNode(ExpressionNode left, ExpressionNode right) : RelationalExpressionNode(left, right)
{
    /// <inheritdoc/>
    /// <returns>
    ///  <see langword="true"/> if <paramref name="left"/> is greater than or equal to <paramref name="right"/>; otherwise,
    ///  <see langword="false"/>.
    /// </returns>
    protected override bool Compare(double left, double right)
        => left >= right;

    /// <inheritdoc/>
    /// <returns>
    ///  <see langword="true"/> if <paramref name="left"/> is greater than or equal to <paramref name="right"/>; otherwise,
    ///  <see langword="false"/>.
    /// </returns>
    protected override bool Compare(Version left, Version right)
        => left >= right;

    /// <inheritdoc/>
    /// <returns>
    ///  <see langword="true"/> if <paramref name="left"/> is greater than or equal to <paramref name="right"/>; otherwise,
    ///  <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///  Only the version's major number is compared with the number. When they match, the version is treated as larger,
    ///  the same way <see cref="Version"/> treats a version with more parts as larger. For example, <c>6.0</c> is
    ///  greater than <c>6</c>.
    /// </remarks>
    protected override bool Compare(Version left, double right)
        => left.Major >= right;

    /// <inheritdoc/>
    /// <returns>
    ///  <see langword="true"/> if <paramref name="left"/> is greater than or equal to <paramref name="right"/>; otherwise,
    ///  <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///  Only the version's major number is compared with the number. When they match, the version is treated as larger,
    ///  the same way <see cref="Version"/> treats a version with more parts as larger. For example, <c>6</c> is less
    ///  than <c>6.0</c>.
    /// </remarks>
    protected override bool Compare(double left, Version right)
        => left > right.Major;

    internal override string DebuggerDisplay => $"(>= {Left.DebuggerDisplay} {Right.DebuggerDisplay})";
}
