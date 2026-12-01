// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace Microsoft.Build.Evaluation;

/// <summary>
///  Represents a token in an MSBuild condition expression.
/// </summary>
internal sealed class Token
{
    /// <summary>
    ///  The shared <c>,</c> token.
    /// </summary>
    public static readonly Token Comma = new(TokenKind.Comma, ",");

    /// <summary>
    ///  The shared <c>(</c> token.
    /// </summary>
    public static readonly Token LeftParenthesis = new(TokenKind.LeftParenthesis, "(");

    /// <summary>
    ///  The shared <c>)</c> token.
    /// </summary>
    public static readonly Token RightParenthesis = new(TokenKind.RightParenthesis, ")");

    /// <summary>
    ///  The shared <c>&lt;</c> token.
    /// </summary>
    public static readonly Token LessThan = new(TokenKind.LessThan, "<");

    /// <summary>
    ///  The shared <c>&gt;</c> token.
    /// </summary>
    public static readonly Token GreaterThan = new(TokenKind.GreaterThan, ">");

    /// <summary>
    ///  The shared <c>&lt;=</c> token.
    /// </summary>
    public static readonly Token LessThanOrEqualTo = new(TokenKind.LessThanOrEqualTo, "<=");

    /// <summary>
    ///  The shared <c>&gt;=</c> token.
    /// </summary>
    public static readonly Token GreaterThanOrEqualTo = new(TokenKind.GreaterThanOrEqualTo, ">=");

    /// <summary>
    ///  The shared case-insensitive <c>and</c> token.
    /// </summary>
    public static readonly Token And = new(TokenKind.And, "and");

    /// <summary>
    ///  The shared case-insensitive <c>or</c> token.
    /// </summary>
    public static readonly Token Or = new(TokenKind.Or, "or");

    /// <summary>
    ///  The shared <c>==</c> token.
    /// </summary>
    public static readonly Token EqualTo = new(TokenKind.EqualTo, "==");

    /// <summary>
    ///  The shared <c>!=</c> token.
    /// </summary>
    public static readonly Token NotEqualTo = new(TokenKind.NotEqualTo, "!=");

    /// <summary>
    ///  The shared <c>!</c> token.
    /// </summary>
    public static readonly Token Not = new(TokenKind.Not, "!");

    /// <summary>
    ///  The shared token marking the end of the condition expression, with empty <see cref="Text"/>.
    /// </summary>
    public static readonly Token EndOfInput = new(TokenKind.EndOfInput, string.Empty);

    private readonly string _originalText;
    private readonly int _stringIndex;
    private readonly int _length;

    private string? _text;

    /// <summary>
    ///  Gets the token's kind.
    /// </summary>
    public TokenKind Kind { get; }

    /// <summary>
    ///  Gets the token text, or <see cref="string.Empty"/> for <see cref="TokenKind.EndOfInput"/>.
    /// </summary>
    /// <remarks>
    ///  Quoted strings exclude their delimiters. Punctuation and operators use fixed spellings,
    ///  including lowercase <c>and</c> and <c>or</c>, regardless of their spelling in the source.
    ///  The text is materialized lazily and cached without synchronization. Concurrent initial reads
    ///  may return different string instances with identical contents.
    /// </remarks>
    public string Text => _text ??= _originalText.Substring(_stringIndex, _length);

    /// <summary>
    ///  Gets whether the token is marked as potentially containing expandable content.
    /// </summary>
    /// <remarks>
    ///  <see cref="Scanner"/> sets this flag for quoted strings that may contain references or
    ///  escape sequences. <see cref="Parser"/> treats property, item-list, and metadata tokens as
    ///  expandable regardless of this flag.
    /// </remarks>
    public bool Expandable { get; }

    /// <summary>
    ///  Initializes a token with fixed text.
    /// </summary>
    /// <param name="kind">The kind of token to create.</param>
    /// <param name="text">The complete token text.</param>
    private Token(TokenKind kind, string text)
        : this(kind, text, 0, text.Length)
    {
        _text = text;
    }

    /// <summary>
    ///  Initializes a token over a range of its source string.
    /// </summary>
    /// <param name="kind">The kind of token to create.</param>
    /// <param name="text">The source string containing the token text.</param>
    /// <param name="stringIndex">The zero-based start of the token text.</param>
    /// <param name="length">The number of characters in the token text.</param>
    /// <param name="expandable">
    ///  <see langword="true"/> to mark the text as potentially requiring expansion; otherwise, <see langword="false"/>.
    /// </param>
    private Token(TokenKind kind, string text, int stringIndex, int length, bool expandable = false)
    {
        Assumed.NotNull(text);

        if ((uint)stringIndex > (uint)text.Length || (uint)length > (uint)(text.Length - stringIndex))
        {
            ValidateRange(text, stringIndex, length);
        }

        Kind = kind;
        _originalText = text;
        _stringIndex = stringIndex;
        _length = length;
        Expandable = expandable;

        static void ValidateRange(string text, int stringIndex, int length)
        {
            Assumed.PositiveOrZero(stringIndex);
            Assumed.LessThanOrEqual(stringIndex, text.Length);
            Assumed.PositiveOrZero(length);
            Assumed.LessThanOrEqual(length, text.Length - stringIndex);
        }
    }

    /// <summary>
    ///  Creates a condition-function name token.
    /// </summary>
    /// <param name="text">The source string containing the function name.</param>
    /// <param name="stringIndex">The zero-based start of the function name.</param>
    /// <param name="length">The name's length, excluding whitespace and the opening parenthesis.</param>
    /// <returns>
    ///  A token with kind <see cref="TokenKind.FunctionName"/> and the specified source range.
    /// </returns>
    public static Token FunctionName(string text, int stringIndex, int length)
        => new(TokenKind.FunctionName, text, stringIndex, length);

    /// <summary>
    ///  Creates an item-list token.
    /// </summary>
    /// <param name="text">The source string containing the item-list expression.</param>
    /// <param name="stringIndex">The zero-based start of the item-list expression.</param>
    /// <param name="length">The expression's length, including its <c>@(</c> and <c>)</c> delimiters.</param>
    /// <returns>
    ///  A token with kind <see cref="TokenKind.ItemList"/> and the specified source range.
    /// </returns>
    public static Token ItemList(string text, int stringIndex, int length)
        => new(TokenKind.ItemList, text, stringIndex, length);

    /// <summary>
    ///  Creates an item-metadata token.
    /// </summary>
    /// <param name="text">The source string containing the metadata reference.</param>
    /// <param name="stringIndex">The zero-based start of the metadata reference.</param>
    /// <param name="length">The reference's length, including its <c>%(</c> and <c>)</c> delimiters.</param>
    /// <returns>
    ///  A token with kind <see cref="TokenKind.ItemMetadata"/> and the specified source range.
    /// </returns>
    public static Token ItemMetadata(string text, int stringIndex, int length)
        => new(TokenKind.ItemMetadata, text, stringIndex, length);

    /// <summary>
    ///  Creates a number token.
    /// </summary>
    /// <param name="text">The source string containing the number.</param>
    /// <param name="stringIndex">The zero-based start of the number.</param>
    /// <param name="length">The number of characters in the scanned number.</param>
    /// <returns>
    ///  A token with kind <see cref="TokenKind.Number"/> and the specified source range.
    /// </returns>
    public static Token Number(string text, int stringIndex, int length)
        => new(TokenKind.Number, text, stringIndex, length);

    /// <summary>
    ///  Creates a property-reference token.
    /// </summary>
    /// <param name="text">The source string containing the property reference.</param>
    /// <param name="stringIndex">The zero-based start of the property reference.</param>
    /// <param name="length">The reference's length, including its <c>$(</c> and <c>)</c> delimiters.</param>
    /// <returns>
    ///  A token with kind <see cref="TokenKind.Property"/> and the specified source range.
    /// </returns>
    public static Token Property(string text, int stringIndex, int length)
        => new(TokenKind.Property, text, stringIndex, length);

    /// <summary>
    ///  Creates a string token with an optional expansion flag.
    /// </summary>
    /// <param name="text">The source string containing the token text.</param>
    /// <param name="stringIndex">The zero-based start of the token text, after any opening single quote.</param>
    /// <param name="length">The number of characters in the token text, excluding any surrounding single quotes.</param>
    /// <param name="expandable">
    ///  <see langword="true"/> to mark the text as potentially requiring expansion; otherwise, <see langword="false"/>.
    /// </param>
    /// <returns>
    ///  A token with kind <see cref="TokenKind.String"/> and the specified source range and expansion flag.
    /// </returns>
    public static Token String(string text, int stringIndex, int length, bool expandable = false)
        => new(TokenKind.String, text, stringIndex, length, expandable);

    /// <summary>
    ///  Determines whether this token has the specified kind.
    /// </summary>
    /// <param name="kind">The token kind to compare against.</param>
    /// <returns>
    ///  <see langword="true"/> if this token has the specified <paramref name="kind"/>;
    ///  otherwise, <see langword="false"/>.
    /// </returns>
    public bool IsKind(TokenKind kind)
        => Kind == kind;
}
