// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace Microsoft.Build.Evaluation;

/// <summary>
///  Provides classification helpers for <see cref="TokenKind"/> values.
/// </summary>
internal static class TokenKindExtensions
{
    /// <summary>
    ///  Determines whether <paramref name="kind"/> represents a relational operator.
    /// </summary>
    /// <param name="kind">The token kind to check.</param>
    /// <returns>
    ///  <see langword="true"/> if <paramref name="kind"/> is a relational operator; otherwise, <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///  Relational operator kinds occupy a contiguous range in <see cref="TokenKind"/>.
    /// </remarks>
    public static bool IsRelationalOperator(this TokenKind kind)
        => (int)kind is >= (int)TokenKind.LessThan and <= (int)TokenKind.GreaterThanOrEqualTo;

    /// <summary>
    ///  Determines whether <paramref name="kind"/> represents a function name token.
    /// </summary>
    /// <param name="kind">The token kind to check.</param>
    /// <returns>
    ///  <see langword="true"/> if <paramref name="kind"/> is a built-in or unrecognized function token; otherwise,
    ///  <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///  Function token kinds occupy a contiguous range in <see cref="TokenKind"/>.
    /// </remarks>
    public static bool IsFunction(this TokenKind kind)
        => (int)kind is >= (int)TokenKind.Exists and <= (int)TokenKind.Function;
}
