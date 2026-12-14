// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace Microsoft.Build.Evaluation;

/// <summary>
///  Extension methods for <see cref="TokenKind"/>.
/// </summary>
internal static class TokenKindExtensions
{
    /// <summary>
    ///  Determines whether a token of this kind can be a function argument.
    /// </summary>
    /// <param name="kind">The token kind to check.</param>
    /// <returns>
    ///  <see langword="true"/> if <paramref name="kind"/> is a string, number, boolean keyword, property, item metadata,
    ///  or item list token; otherwise, <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///  The argument kinds are contiguous in <see cref="TokenKind"/>, from <see cref="TokenKind.Property"/> through
    ///  <see cref="TokenKind.ItemMetadata"/>, so this is a range check.
    /// </remarks>
    public static bool IsArgument(this TokenKind kind)
        => kind is >= TokenKind.Property and <= TokenKind.ItemMetadata;

    /// <summary>
    ///  Determines whether a token of this kind is a comparison operator.
    /// </summary>
    /// <param name="kind">The token kind to check.</param>
    /// <returns>
    ///  <see langword="true"/> if <paramref name="kind"/> is <c>&lt;</c>, <c>&gt;</c>, <c>&lt;=</c>, <c>&gt;=</c>,
    ///  <c>==</c>, or <c>!=</c>; otherwise, <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///  The comparison operator kinds are contiguous in <see cref="TokenKind"/>, from <see cref="TokenKind.LessThan"/>
    ///  through <see cref="TokenKind.NotEqualTo"/>, so this is a range check.
    /// </remarks>
    public static bool IsComparisonOperator(this TokenKind kind)
        => kind is >= TokenKind.LessThan and <= TokenKind.NotEqualTo;
}
