// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.Build.Framework;
using Microsoft.Build.Shared;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  Scans MSBuild condition expressions into tokens consumed by <see cref="Parser"/>.
/// </summary>
/// <remarks>
///  Call <see cref="Advance"/> before inspecting <see cref="CurrentToken"/> or <see cref="TokenPosition"/>.
///  Scanning continues until <see cref="TokenKind.EndOfInput"/> or an error is encountered.
///  This lexical grammar describes token shapes, subject to the recognition rules below; it does not
///  define the full property-function or item-expansion language. Brackets denote optional elements
///  and braces denote repetition.
///  <code>
///   token          = punctuation | operator | simpleString | number
///                  | quotedString | property | metadata | itemList ;
///   punctuation    = "," | "(" | ")" ;
///   operator       = "==" | "!=" | "&lt;" | "&gt;" | "&lt;=" | "&gt;=" | "!" ;
///
///   simpleString   = simpleStart, { simpleChar } ;
///   simpleStart    = "_" | letter ;
///   simpleChar     = simpleStart | digit ;
///
///   number         = hexNumber | decimalNumber ;
///   hexNumber      = "0", ( "x" | "X" ), { hexDigit } ;
///   decimalNumber  = [ sign ], digitOrDot, { digitOrDot } | sign ;
///   sign           = "+" | "-" ;
///   digitOrDot     = digit | "." ;
///
///   property       = "$", referenceBody ;
///   metadata       = "%", referenceBody ;
///   referenceBody  = "(", { referenceChar | referenceBody }, ")" ;
///
///   itemList       = "@", itemBody ;
///   itemBody       = "(", { itemChar | itemBody | itemQuotedText }, ")" ;
///   itemQuotedText = "'", { nonQuoteChar }, "'" ;
///   quotedString   = "'", { quotedChar | itemList }, "'" ;
///  </code>
///  <para>
///   <c>letter</c> and <c>digit</c> are characters accepted by <see cref="char.IsLetter(char)"/>
///   and <see cref="char.IsDigit(char)"/>. <c>hexDigit</c> is a digit or an ASCII letter
///   <c>A</c> through <c>F</c>, ignoring case. <c>referenceChar</c> excludes parentheses;
///   <c>itemChar</c> excludes parentheses and single quotes; <c>nonQuoteChar</c> excludes single
///   quotes. <c>quotedChar</c> excludes single quotes and the start of an <c>@(</c> sequence.
///  </para>
///  <para>
///   Whitespace is skipped between tokens using <see cref="char.IsWhiteSpace(char)"/>. Whitespace
///   is not required where other token boundaries suffice; <c>'a'=='a'and'b'=='b'</c> is accepted.
///   Simple strings consume all consecutive simple-string characters. Whole-token, ordinal
///   case-insensitive matches of <c>and</c> and <c>or</c> become operator tokens. Any other simple
///   string becomes a <see cref="TokenKind.FunctionName"/> token if the next non-whitespace
///   character is <c>(</c>; otherwise, it becomes a <see cref="TokenKind.String"/> token.
///   The opening parenthesis remains a separate token.
///  </para>
///  <para>
///   Hexadecimal scanning takes precedence when <c>0x</c> or <c>0X</c> is followed by at least one
///   source character, even if that character is not a hex digit. It consumes all following hex
///   digits, possibly none. Otherwise, decimal scanning consumes an optional sign and all following
///   digits and dots. A sign alone, a dot alone, and multiple dots are accepted as number tokens.
///  </para>
///  <para>
///   Quoted strings exclude their delimiters from the token text. Backslashes do not escape quotes.
///   Embedded item lists are scanned separately so their internal single quotes do not end the
///   outer string. Property and metadata references inside strings are not structurally scanned
///   like unquoted references. Percent escapes are preserved for evaluation.
///  </para>
///  <para>
///   Unquoted property and metadata references balance parentheses without treating quotes specially.
///   Whitespace in otherwise identifier-only bodies is rejected, but punctuation such as <c>.</c>
///   suppresses that check. Nested <c>$(...)</c> references are checked independently, even inside
///   metadata. Names and internal expansion syntax are not fully validated.
///  </para>
///  <para>
///   Item lists balance parentheses outside single-quoted regions. Their internal expansion syntax
///   is left to evaluation. <see cref="ParserOptions"/> restricts item lists and metadata, including
///   references encountered while scanning quoted strings. Property references are always allowed.
///  </para>
/// </remarks>
internal sealed class Scanner
{
    /// <summary>
    ///  Gets the lazily loaded, localized name used for end of input in diagnostics.
    /// </summary>
    private static string EndOfInput
        => field ??= ResourceUtilities.GetResourceString("EndOfInputTokenName");

    /// <summary>
    ///  The condition text being scanned.
    /// </summary>
    private readonly string _text;

    /// <summary>
    ///  The reference forms permitted in the condition.
    /// </summary>
    private readonly ParserOptions _options;

    /// <summary>
    ///  The zero-based position of the next character to scan.
    /// </summary>
    private int _position;

    /// <summary>
    ///  The most recently assigned token, or <see langword="null"/> if none has been assigned.
    /// </summary>
    private Token? _current;

    /// <summary>
    ///  The one-based start of the current token scan, or <c>-1</c> before scanning begins.
    /// </summary>
    private int _tokenPosition;

    /// <summary>
    ///  The diagnostic resource name, or <see langword="null"/> when no error has been recorded.
    /// </summary>
    private string? _errorResource;

    /// <summary>
    ///  The recorded scanning error's position, or <c>-1</c> when no error has been recorded.
    /// </summary>
    private int _errorPosition;

    /// <summary>
    ///  An optional diagnostic argument, usually the unexpected character or metadata name.
    /// </summary>
    private string? _errorFormatArg;

    /// <summary>
    ///  Initializes a scanner for a condition expression.
    /// </summary>
    /// <param name="text">The condition text to scan.</param>
    /// <param name="options">The permitted reference forms. Must include <see cref="ParserOptions.AllowProperties"/>.</param>
    public Scanner(string text, ParserOptions options)
    {
        _options = options;

        // We currently have no support (and no scenarios) for disallowing property references in conditions.
        Assumed.True(AllowsProperties, "Properties should always be allowed.");

        _text = text;
        _position = 0;
        _tokenPosition = -1;
        _errorPosition = -1; // invalid
    }

    /// <summary>
    ///  Checks the current token's kind without advancing.
    /// </summary>
    /// <param name="kind">The token kind to compare against.</param>
    /// <returns>
    ///  <see langword="true"/> if the current token has the specified <paramref name="kind"/>;
    ///  otherwise, <see langword="false"/>, including when no token has been assigned.
    /// </returns>
    public bool IsKind(TokenKind kind)
        => _current?.IsKind(kind) is true;

    /// <summary>
    ///  Gets the current token's kind, or <see cref="TokenKind.None"/> if no token has been assigned.
    /// </summary>
    public TokenKind CurrentTokenKind => _current?.Kind ?? TokenKind.None;

    /// <summary>
    ///  Gets the current token's text without advancing.
    /// </summary>
    /// <value>
    ///  The token text, <see cref="string.Empty"/> at end of input, or <see langword="null"/>
    ///  if no token has been assigned.
    /// </value>
    public string? CurrentTokenText => _current?.Text;

    /// <summary>
    ///  Gets the current token, or <see langword="null"/> if none has been assigned.
    /// </summary>
    /// <remarks>
    ///  Inspect the token only after <see cref="Advance"/> returns <see langword="true"/>.
    /// </remarks>
    public Token? CurrentToken => _current;

    /// <summary>
    ///  Gets the one-based start position of the most recent token scan.
    /// </summary>
    /// <remarks>
    ///  At end of input, this is one past the text length. On failure, it is the start of the token
    ///  that could not be scanned, rather than the error's position. Do not read before the first
    ///  call to <see cref="Advance"/>.
    /// </remarks>
    public int TokenPosition
    {
        get
        {
            Assumed.PositiveOrZero(_tokenPosition, $"{nameof(TokenPosition)} called before token position was set.");
            return _tokenPosition;
        }
    }

    /// <summary>
    ///  Records a scanning error, replacing any diagnostic recorded while scanning the same token.
    /// </summary>
    /// <param name="resourceName">The diagnostic resource name.</param>
    /// <param name="position">The position expected by the diagnostic resource.</param>
    /// <param name="formatArg">An optional diagnostic argument, such as an unexpected character or metadata name.</param>
    private void SetError(string resourceName, int position, string? formatArg = null)
    {
        _errorResource = resourceName;
        _errorPosition = position;
        _errorFormatArg = formatArg;
    }

    /// <summary>
    ///  Gets whether a scanning error has been recorded.
    /// </summary>
    [MemberNotNullWhen(true, nameof(ErrorResource))]
    public bool HasError => _errorResource is not null;

    /// <summary>
    ///  Gets the resource name for the recorded scanning error.
    /// </summary>
    /// <remarks>
    ///  Read only when <see cref="HasError"/> is <see langword="true"/>. The parser formats the
    ///  resource with the condition text, <see cref="ErrorPosition"/>, and <see cref="ErrorFormatArg"/>.
    /// </remarks>
    public string ErrorResource
    {
        get
        {
            Assumed.NotNull(_errorResource, $"{nameof(ErrorResource)} called before error resource was set.");
            return _errorResource;
        }
    }

    /// <summary>
    ///  Gets the recorded scanning error's position.
    /// </summary>
    /// <remarks>
    ///  Read only when <see cref="HasError"/> is <see langword="true"/>. The position follows the
    ///  diagnostic's existing convention and may differ from <see cref="TokenPosition"/>.
    /// </remarks>
    public int ErrorPosition
    {
        get
        {
            Assumed.PositiveOrZero(_errorPosition, $"{nameof(ErrorPosition)} called before error position was set.");
            return _errorPosition;
        }
    }

    /// <summary>
    ///  Gets the optional argument for the recorded error, or <see langword="null"/> if none is needed.
    /// </summary>
    public string? ErrorFormatArg => _errorFormatArg;

    /// <summary>
    ///  Skips whitespace and scans the next token.
    /// </summary>
    /// <returns>
    ///  <see langword="true"/> if a token or end of input was reached, in which case
    ///  <see cref="CurrentToken"/> is not <see langword="null"/>; otherwise, <see langword="false"/>
    ///  with diagnostic details available through <see cref="ErrorResource"/>, <see cref="ErrorPosition"/>,
    ///  and <see cref="ErrorFormatArg"/>.
    /// </returns>
    /// <remarks>
    ///  Errors are reported only when encountered. Once an error is recorded, subsequent calls return
    ///  <see langword="false"/> without scanning. Once end of input is reached, subsequent calls return
    ///  <see langword="true"/> without changing the token.
    /// </remarks>
    public bool Advance()
    {
        if (HasError)
        {
            return false;
        }

        if (_current is { Kind: TokenKind.EndOfInput })
        {
            return true;
        }

        SkipWhiteSpace();

        // Capture the token start before scanning advances the cursor.
        _tokenPosition = _position + 1;

        if (IsAtEnd)
        {
            _current = Token.EndOfInput;
            return true;
        }

        switch (_text[_position])
        {
            case ',':
                _position++;
                _current = Token.Comma;
                return true;

            case '(':
                _position++;
                _current = Token.LeftParenthesis;
                return true;

            case ')':
                _position++;
                _current = Token.RightParenthesis;
                return true;

            case '$':
                if (!TryScanProperty(out Token? propertyToken))
                {
                    return false;
                }

                _current = propertyToken;
                return true;

            case '%':
                if (!TryScanItemMetadata(out Token? itemMetadataToken))
                {
                    return false;
                }

                _current = itemMetadataToken;
                return true;

            case '@':
                if (!TryScanItemList(out Token? itemListToken))
                {
                    return false;
                }

                _current = itemListToken;
                return true;

            case '!': // negation and not-equal
                _position++;

                if (At('='))
                {
                    _position++;
                    _current = Token.NotEqualTo;
                }
                else
                {
                    _current = Token.Not;
                }

                return true;

            case '>': // greater than and greater than or equal
                _position++;

                if (At('='))
                {
                    _position++;
                    _current = Token.GreaterThanOrEqualTo;
                }
                else
                {
                    _current = Token.GreaterThan;
                }

                return true;

            case '<': // less than and less than or equal
                _position++;

                if (At('='))
                {
                    _position++;
                    _current = Token.LessThanOrEqualTo;
                }
                else
                {
                    _current = Token.LessThan;
                }

                return true;

            case '=':
                _position++;

                if (!At('='))
                {
                    SetError(
                        "IllFormedEqualsInCondition",
                        position: _position + 1,
                        formatArg: !IsAtEnd ? _text[_position].ToString() : EndOfInput);

                    return false;
                }

                _position++;
                _current = Token.EqualTo;
                return true;

            case '\'':
                if (!TryScanQuotedString(out Token? quotedStringToken))
                {
                    return false;
                }

                _current = quotedStringToken;
                return true;

            case char ch:
                // Simple strings, function calls, decimal numbers, hex numbers
                if ((CharacterUtilities.IsNumberStart(ch) && TryScanNumber(out Token? token)) ||
                    (CharacterUtilities.IsSimpleStringStart(ch) && TryScanSimpleString(out token)))
                {
                    _current = token;
                    return true;
                }

                SetError("UnexpectedCharacterInCondition", position: _position + 1, formatArg: ch.ToString());
                return false;
        }
    }

    /// <summary>
    ///  Scans for a reference's matching closing parenthesis, checking whitespace along the way.
    /// </summary>
    /// <param name="startIndex">The zero-based index of the opening parenthesis.</param>
    /// <param name="resultIndex">
    ///  The matching closing parenthesis's index, or an index at or beyond the expression length
    ///  if no match was found. On failure, the zero-based index of the unexpected whitespace.
    /// </param>
    /// <returns>
    ///  <see langword="false"/> if disallowed whitespace was found; otherwise, <see langword="true"/>,
    ///  even if no matching closing parenthesis was found.
    /// </returns>
    /// <remarks>
    ///  Pins the condition text for the entire scan, including recursive calls.
    ///  Quotes do not protect parentheses. Nested <c>$(...)</c> references are scanned recursively
    ///  so their whitespace is checked independently, including when the outer reference is metadata.
    /// </remarks>
    private unsafe bool TryScanReferenceBody(int startIndex, out int resultIndex)
    {
        fixed (char* text = _text)
        {
            return TryScanReferenceBodyCore(text, _text.Length, startIndex, out resultIndex);
        }

        static bool TryScanReferenceBodyCore(char* text, int length, int index, out int resultIndex)
        {
            int nestLevel = 0;
            int whitespacePosition = -1;
            bool nonIdentifierCharacterFound = false;

            while (index < length)
            {
                char ch = text[index];
                if (ch == '(')
                {
                    nestLevel++;
                }
                else if (ch == ')')
                {
                    nestLevel--;

                    if (nestLevel == 0)
                    {
                        if (whitespacePosition >= 0 && !nonIdentifierCharacterFound)
                        {
                            resultIndex = whitespacePosition;
                            return false;
                        }

                        resultIndex = index;
                        return true;
                    }
                }
                else if (char.IsWhiteSpace(ch))
                {
                    // UNDONE: The diagnostic reports the last whitespace character's zero-based offset instead of
                    // the first whitespace character's one-based position. Preserve this quirk until a separate
                    // diagnostic fix is made.
                    whitespacePosition = index;
                }
                else if (!nonIdentifierCharacterFound && !XmlUtilities.IsValidSubsequentElementNameCharacter(ch))
                {
                    nonIdentifierCharacterFound = true;
                }

                // UNDONE: This also accepts property references nested inside metadata references, where they
                // are invalid. Rejecting them here would fail conditions whose invalid metadata is currently
                // skipped by boolean short-circuiting, so adding a scanner error would be a breaking change.
                if (ch == '$' && index < length - 1 && text[index + 1] == '(')
                {
                    if (!TryScanReferenceBodyCore(text, length, index + 1, out index))
                    {
                        resultIndex = index;
                        return false;
                    }
                }

                index++;
            }

            resultIndex = index;
            return true;
        }
    }

    /// <summary>
    ///  Scans an unquoted <c>$(...)</c> property-reference token.
    /// </summary>
    /// <param name="token">The scanned token, or <see langword="null"/> if scanning fails.</param>
    /// <returns>
    ///  <see langword="true"/> if the token was scanned; otherwise, <see langword="false"/> with
    ///  the scanning position unchanged and a syntax error recorded.
    /// </returns>
    private bool TryScanProperty([NotNullWhen(true)] out Token? token)
    {
        Debug.Assert(At('$'), "Expected '$' character");

        int start = _position;
        _position++;

        if (!IsAtEnd && !At('('))
        {
            SetError("IllFormedPropertyOpenParenthesisInCondition", position: start + 1, formatArg: _text[_position].ToString());
            return NoResult(start, out token);
        }

        if (!TryScanReferenceBody(_position, out int resultIndex))
        {
            SetError("IllFormedPropertySpaceInCondition", position: resultIndex, formatArg: _text[resultIndex].ToString());
            return NoResult(start, out token);
        }

        _position = resultIndex;

        if (IsAtEnd)
        {
            SetError("IllFormedPropertyCloseParenthesisInCondition", position: start + 1, formatArg: EndOfInput);
            return NoResult(start, out token);
        }

        // Leave additional property-name validation to evaluation. Rejecting more
        // characters here would break existing conditions, including short-circuited expressions.
        _position++;
        token = Token.Property(_text, start, _position - start);
        return true;
    }

    /// <summary>
    ///  Scans an unquoted <c>%(...)</c> metadata token and checks whether it is permitted.
    /// </summary>
    /// <param name="token">The scanned token, or <see langword="null"/> if scanning fails.</param>
    /// <returns>
    ///  <see langword="true"/> if the token was scanned and permitted; otherwise, <see langword="false"/>
    ///  with the scanning position unchanged and an error recorded.
    /// </returns>
    /// <remarks>
    ///  Malformed references use the generic unexpected-character diagnostic for compatibility.
    /// </remarks>
    private bool TryScanItemMetadata([NotNullWhen(true)] out Token? token)
    {
        Debug.Assert(At('%'), "Expected '%' character");

        int start = _position;
        _position++;

        // UNDONE: Malformed item metadata should have dedicated error messages. Continue using
        // UnexpectedCharacterInCondition because introducing metadata-specific errors would
        // break compatibility.
        if (!IsAtEnd && !At('('))
        {
            SetError("UnexpectedCharacterInCondition", position: start + 1, formatArg: _text[_position].ToString());
            return NoResult(start, out token);
        }

        if (!TryScanReferenceBody(_position, out int resultIndex))
        {
            SetError("UnexpectedCharacterInCondition", position: resultIndex, formatArg: _text[resultIndex].ToString());
            return NoResult(start, out token);
        }

        _position = resultIndex;

        if (IsAtEnd)
        {
            SetError("UnexpectedCharacterInCondition", position: start + 1, formatArg: EndOfInput);
            return NoResult(start, out token);
        }

        // Leave additional metadata-name validation to evaluation. Rejecting more
        // characters here would break existing conditions, including short-circuited expressions.
        _position++;

        int length = _position - start;
        if (!CheckForUnexpectedMetadata(start, length))
        {
            return NoResult(start, out token);
        }

        token = Token.ItemMetadata(_text, start, length);
        return true;
    }

    /// <summary>
    ///  Checks whether the metadata is permitted by the scanner's options.
    /// </summary>
    /// <param name="startIndex">The zero-based start of a metadata name or full <c>%(...)</c> reference in the condition.</param>
    /// <param name="length">The number of characters in the name or reference, including any item-type qualifier.</param>
    /// <returns>
    ///  <see langword="true"/> if the metadata is permitted; otherwise, <see langword="false"/> after
    ///  recording the built-in or custom metadata restriction error.
    /// </returns>
    private bool CheckForUnexpectedMetadata(int startIndex, int length)
    {
        if (AllowsAllMetadata)
        {
            return true;
        }

        // Take off %( and )
        if (length > 3 && _text[startIndex] == '%' && _text[startIndex + 1] == '(' && _text[startIndex + length - 1] == ')')
        {
            startIndex += 2;
            length -= 3;
        }

        // If it's like %(a.b) find 'b'
        int period = _text.IndexOf('.', startIndex, length);
        if (period > startIndex && period < startIndex + length - 1)
        {
            length -= period - startIndex + 1;
            startIndex = period + 1;
        }

        // UNDONE: Both metadata restriction diagnostics use the zero-based '%' offset for quoted
        // references, but the one-based ')' position for unquoted references. Pass the reference's
        // one-based start position in a separate diagnostic fix.
        if (ItemSpecModifiers.IsItemSpecModifier(_text, startIndex, length))
        {
            if (!AllowsBuiltInMetadata)
            {
                SetError("BuiltInMetadataNotAllowedInThisConditional", _position, formatArg: _text.Substring(startIndex, length));
                return false;
            }
        }
        else
        {
            if (!AllowsCustomMetadata)
            {
                SetError("CustomMetadataNotAllowedInThisConditional", _position, formatArg: _text.Substring(startIndex, length));
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///  Scans an item list's delimiters, balancing parentheses outside single-quoted regions.
    /// </summary>
    /// <returns>
    ///  <see langword="true"/> if a matching closing parenthesis was found; otherwise, <see langword="false"/>
    ///  with the scanning position unchanged and a syntax error recorded.
    /// </returns>
    /// <remarks>
    ///  Does not assign <see cref="CurrentToken"/> or validate the internal expansion syntax.
    ///  Item-type and transform validation is left to evaluation.
    /// </remarks>
    private bool TryScanItemListText()
    {
        int start = _position;
        _position++;

        if (!IsAtEnd && !At('('))
        {
            SetError("IllFormedItemListOpenParenthesisInCondition", position: start + 1);
            _position = start;
            return false;
        }

        _position++;

        // Leave item-type name validation to evaluation. Rejecting additional characters here
        // would break existing conditions, including short-circuited expressions.
        int nestLevel = 0;

    Loop:
        while (!IsAtEnd)
        {
            switch (_text[_position])
            {
                case '\'':
                    int closingQuote = _text.IndexOf('\'', _position + 1);
                    if (closingQuote < 0)
                    {
                        SetError("IllFormedItemListQuoteInCondition", position: start + 1);
                        _position = start;
                        return false;
                    }

                    _position = closingQuote;
                    break;

                case '(':
                    nestLevel++;
                    break;

                case ')':
                    if (nestLevel == 0)
                    {
                        break Loop;
                    }

                    nestLevel--;
                    break;
            }

            _position++;
        }

        if (IsAtEnd)
        {
            // Reaching the end means the matching closing parenthesis wasn't found.
            SetError("IllFormedItemListCloseParenthesisInCondition", position: start + 1);
            _position = start;
            return false;
        }

        _position++;
        return true;
    }

    /// <summary>
    ///  Scans an unquoted <c>@(...)</c> item-list token and checks whether item lists are permitted.
    /// </summary>
    /// <param name="token">The scanned token, or <see langword="null"/> if scanning fails.</param>
    /// <returns>
    ///  <see langword="true"/> if the token was scanned; otherwise, <see langword="false"/> with
    ///  the scanning position unchanged and a syntax or item-list restriction error recorded.
    /// </returns>
    private bool TryScanItemList([NotNullWhen(true)] out Token? token)
    {
        Debug.Assert(At('@'), "Expected '@' character");

        int start = _position;

        if (!AllowsItemLists && Next('('))
        {
            SetError("ItemListNotAllowedInThisConditional", position: start + 1);
            return NoResult(start, out token);
        }

        if (!TryScanItemListText())
        {
            return NoResult(start, out token);
        }

        token = Token.ItemList(_text, start, _position - start);
        return true;
    }

    /// <summary>
    ///  Scans a single-quoted string, recording whether its contents may require expansion.
    /// </summary>
    /// <param name="token">The scanned token, or <see langword="null"/> if scanning fails.</param>
    /// <returns>
    ///  <see langword="true"/> if the token was scanned; otherwise, <see langword="false"/> with
    ///  the scanning position unchanged and a syntax or reference-restriction error recorded.
    /// </returns>
    /// <remarks>
    ///  Embedded item lists are scanned to skip their internal quotes. Property and metadata
    ///  references are not structurally validated here. For compatibility, a malformed embedded
    ///  item list's error is replaced by the unterminated outer-string diagnostic.
    /// </remarks>
    private bool TryScanQuotedString([NotNullWhen(true)] out Token? token)
    {
        int start = _position;
        _position++;
        int contentStart = _position;
        bool expandable = false;

    Loop:
        while (!IsAtEnd)
        {
            switch (_text[_position])
            {
                case '\'':
                    break Loop;

                case '%':
                    // Standalone percent-sign must be allowed within a condition because it's
                    // needed to escape special characters.  However, percent-sign followed
                    // by open-parenthesis is an indication of an item metadata reference, and
                    // that is only allowed in certain contexts.
                    expandable = true;

                    if (!AllowsAllMetadata && Next('('))
                    {
                        int nameStart = _position + 2;
                        int nameLength = 0;

                        int endOfName = _text.IndexOf(')', _position) - 1;
                        if (endOfName < 0)
                        {
                            endOfName = _text.Length - 1;
                        }

                        // If it's %(a.b) the name is just 'b'
                        if (_position + 3 < _text.Length)
                        {
                            nameLength = endOfName - nameStart + 1;
                        }

                        if (!CheckForUnexpectedMetadata(nameStart, nameLength))
                        {
                            return NoResult(start, out token);
                        }
                    }

                    break;

                case '@' when Next('('):
                    expandable = true;

                    if (!AllowsItemLists)
                    {
                        // UNDONE: Using the start of the string contents rather than the current '@' position
                        // is likely a bug. Preserve the existing diagnostic position for compatibility.
                        SetError("ItemListNotAllowedInThisConditional", position: contentStart + 1);
                        return NoResult(start, out token);
                    }

                    // Scan item lists to skip quoted transform and separator text without
                    // mistaking their quotes for the end of the enclosing string.
                    if (!TryScanItemListText())
                    {
                        // UNDONE: Overwriting the item-list error, unlike metadata errors, is likely a bug.
                        // Preserve the existing outer-string diagnostic for compatibility.
                        SetError("IllFormedQuotedStringInCondition", position: contentStart);
                        return NoResult(start, out token);
                    }

                    continue;

                case '$' when Next('('):
                    expandable = true;
                    break;
            }

            _position++;
        }

        if (IsAtEnd)
        {
            // The diagnostic expects the opening quote's one-based position.
            SetError("IllFormedQuotedStringInCondition", position: contentStart);
            return NoResult(start, out token);
        }

        token = Token.String(_text, contentStart, _position - contentStart, expandable);
        _position++;
        return true;
    }

    /// <summary>
    ///  Scans a simple string and classifies it as a string, logical operator, or function name.
    /// </summary>
    /// <param name="token">The scanned token.</param>
    /// <returns>
    ///  Always <see langword="true"/>.
    /// </returns>
    /// <remarks>
    ///  The current character must be accepted by <see cref="CharacterUtilities.IsSimpleStringStart(char)"/>.
    /// </remarks>
    private bool TryScanSimpleString([NotNullWhen(true)] out Token? token)
    {
        Debug.Assert(CharacterUtilities.IsSimpleStringStart(_text[_position]), "Expected legal character to start identifier.");

        int start = _position;

        ScanSimpleStringChars();
        int length = _position - start;

        // There is a bug here that spaces are not required around 'and' and 'or'. For example,
        // this works perfectly well:
        // Condition="%(a.Identity)!=''and%(a.m)=='1'"
        // Since people now depend on this behavior, we must not change it.
        if (length == 3 &&
            _text[start] is 'a' or 'A' &&
            _text[start + 1] is 'n' or 'N' &&
            _text[start + 2] is 'd' or 'D')
        {
            token = Token.And;
            return true;
        }

        if (length == 2 &&
            _text[start] is 'o' or 'O' &&
            _text[start + 1] is 'r' or 'R')
        {
            token = Token.Or;
            return true;
        }

        int end = _position;

        SkipWhiteSpace();

        token = At('(')
            ? Token.FunctionName(_text, start, end - start)
            : Token.String(_text, start, end - start);

        return true;
    }

    /// <summary>
    ///  Scans a number token.
    /// </summary>
    /// <param name="token">The scanned token.</param>
    /// <returns>
    ///  Always <see langword="true"/>.
    /// </returns>
    /// <remarks>
    ///  The current character must be accepted by <see cref="CharacterUtilities.IsNumberStart(char)"/>.
    /// </remarks>
    private bool TryScanNumber([NotNullWhen(true)] out Token? token)
    {
        Debug.Assert(CharacterUtilities.IsNumberStart(_text[_position]), "Expected legal character to start number.");

        int start = _position;

        if ((_text.Length - _position) > 2 && _text[_position] is '0' && _text[_position + 1] is 'x' or 'X')
        {
            // Hex number
            _position += 2;
            ScanHexDigits();
        }
        else
        {
            // Decimal number
            _position++;

            while (!IsAtEnd)
            {
                char ch = _text[_position];
                if (ch != '.' && !char.IsDigit(ch))
                {
                    break;
                }

                _position++;
            }
        }

        // Do we need to error on malformed input like 0.00.00)? or will the conversion handle it?
        // For now, let the conversion generate the error.
        token = Token.Number(_text, start, _position - start);
        return true;
    }

    /// <summary>
    ///  Restores the scanning position and returns a failed token-scanning result.
    /// </summary>
    /// <param name="position">The scanning position to restore.</param>
    /// <param name="token">Always <see langword="null"/>.</param>
    /// <returns>
    ///  Always <see langword="false"/>.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool NoResult(int position, [NotNullWhen(true)] out Token? token)
    {
        _position = position;
        token = null;
        return false;
    }

    /// <summary>
    ///  Skips consecutive characters accepted by <see cref="char.IsWhiteSpace(char)"/>.
    /// </summary>
    private void SkipWhiteSpace()
    {
        while (!IsAtEnd && char.IsWhiteSpace(_text[_position]))
        {
            _position++;
        }
    }

    /// <summary>
    ///  Scans consecutive characters accepted by <see cref="CharacterUtilities.IsHexDigit"/>.
    /// </summary>
    private void ScanHexDigits()
    {
        while (!IsAtEnd && CharacterUtilities.IsHexDigit(_text[_position]))
        {
            _position++;
        }
    }

    /// <summary>
    ///  Scans consecutive characters accepted by <see cref="CharacterUtilities.IsSimpleStringChar"/>.
    /// </summary>
    private void ScanSimpleStringChars()
    {
        while (!IsAtEnd && CharacterUtilities.IsSimpleStringChar(_text[_position]))
        {
            _position++;
        }
    }

    /// <summary>
    ///  Gets whether property references are permitted.
    /// </summary>
    private bool AllowsProperties => (_options & ParserOptions.AllowProperties) != 0;

    /// <summary>
    ///  Gets whether item-list expressions are permitted.
    /// </summary>
    private bool AllowsItemLists => (_options & ParserOptions.AllowItemLists) != 0;

    /// <summary>
    ///  Gets whether built-in item metadata references are permitted.
    /// </summary>
    private bool AllowsBuiltInMetadata => (_options & ParserOptions.AllowBuiltInMetadata) != 0;

    /// <summary>
    ///  Gets whether custom item metadata references are permitted.
    /// </summary>
    private bool AllowsCustomMetadata => (_options & ParserOptions.AllowCustomMetadata) != 0;

    /// <summary>
    ///  Gets whether both built-in and custom item metadata references are permitted.
    /// </summary>
    private bool AllowsAllMetadata => (_options & ParserOptions.AllowItemMetadata) == ParserOptions.AllowItemMetadata;

    /// <summary>
    ///  Gets whether the scanning position is at or beyond the end of the condition text.
    /// </summary>
    private bool IsAtEnd => _position >= _text.Length;

    /// <summary>
    ///  Checks the character at the current scanning position without advancing.
    /// </summary>
    /// <param name="expected">The character to compare against.</param>
    /// <returns>
    ///  <see langword="true"/> if the character exists and matches <paramref name="expected"/>;
    ///  otherwise, <see langword="false"/>, including at or beyond end of input.
    /// </returns>
    private bool At(char expected)
        => !IsAtEnd && _text[_position] == expected;

    /// <summary>
    ///  Checks the character immediately after the current scanning position without advancing.
    /// </summary>
    /// <param name="expected">The character to compare against.</param>
    /// <returns>
    ///  <see langword="true"/> if the following character exists and matches <paramref name="expected"/>;
    ///  otherwise, <see langword="false"/>.
    /// </returns>
    private bool Next(char expected)
    {
        int next = _position + 1;
        return next < _text.Length && _text[next] == expected;
    }
}
