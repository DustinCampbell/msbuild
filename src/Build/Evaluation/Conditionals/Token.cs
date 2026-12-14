// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace Microsoft.Build.Evaluation;

/// <summary>
///  A token read by <see cref="Scanner"/> from an MSBuild condition.
/// </summary>
/// <param name="kind">The kind of the token.</param>
/// <param name="start">The position of the token's text in the condition.</param>
/// <param name="length">The length of the token's text.</param>
/// <remarks>
///  <para>
///   A token doesn't hold its text. It holds the position and length of its text in the condition, and
///   <see cref="GetText(string)"/> returns that text, as written in the condition. For a quoted string, the text
///   doesn't include the quotes.
///  </para>
/// </remarks>
internal readonly struct Token(TokenKind kind, int start, int length)
{
    /// <summary>
    ///  Creates a <see cref="TokenKind.Truthy"/> or <see cref="TokenKind.Falsy"/> token, such as <c>true</c> or
    ///  <c>'Off'</c>.
    /// </summary>
    /// <param name="value">The boolean value of the token.</param>
    /// <param name="start">The position of the token's text in the condition, after any opening quote.</param>
    /// <param name="length">The length of the token's text, without any quotes.</param>
    /// <returns>
    ///  A <see cref="TokenKind.Truthy"/> token if <paramref name="value"/> is <see langword="true"/>; otherwise, a
    ///  <see cref="TokenKind.Falsy"/> token.
    /// </returns>
    public static Token Boolean(bool value, int start, int length)
        => new(value ? TokenKind.Truthy : TokenKind.Falsy, start, length);

    /// <summary>
    ///  Gets the kind of this token.
    /// </summary>
    public TokenKind Kind { get; } = kind;

    /// <summary>
    ///  Gets the position of this token's text in the condition.
    /// </summary>
    public int Start { get; } = start;

    /// <summary>
    ///  Gets the length of this token's text.
    /// </summary>
    public int Length { get; } = length;

    /// <summary>
    ///  Gets the text of this token.
    /// </summary>
    /// <param name="text">The condition this token was read from.</param>
    /// <returns>
    ///  The text of this token, as written in <paramref name="text"/>.
    /// </returns>
    public string GetText(string text)
        => text.Substring(Start, Length);

    /// <summary>
    ///  Determines whether this token is of the given kind.
    /// </summary>
    /// <param name="kind">The kind to check for.</param>
    /// <returns>
    ///  <see langword="true"/> if this token's <see cref="Kind"/> is <paramref name="kind"/>; otherwise,
    ///  <see langword="false"/>.
    /// </returns>
    public bool IsKind(TokenKind kind)
        => Kind == kind;
}
