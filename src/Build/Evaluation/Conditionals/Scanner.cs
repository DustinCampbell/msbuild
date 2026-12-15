// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Diagnostics;
#if NETFRAMEWORK
using System.Globalization;
#endif
using Microsoft.Build.Framework;
using Microsoft.Build.Shared;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  Splits an MSBuild condition into tokens for <see cref="Parser"/>.
/// </summary>
/// <remarks>
///  <para>
///   Call <see cref="Advance"/> to read each token, then use <see cref="CurrentToken"/> or <see cref="IsNext(TokenKind)"/>
///   to inspect it. Whitespace between tokens is skipped. The scanner reads these tokens:
///  </para>
///  <code>
///   token          = "," | "(" | ")" | "!" | "!=" | "&lt;" | "&lt;=" | "&gt;" | "&gt;=" | "=="
///                  | property | item-metadata | item-list | quoted-string | number
///                  | "and" | "or" | function-name | simple-string
///
///   property       = "$(" ... ")"           ; nested "$(...)" is allowed
///   item-metadata  = "%(" ... ")"           ; "%(name)" or "%(item.name)"
///   item-list      = "@(" ... ")"           ; parentheses inside quotes don't count
///   quoted-string  = "'" ... "'"            ; may contain property, item list, and item metadata references,
///                                           ; and "%XX" escapes
///   number         = "0" ("x" | "X") hex-digit*
///                  | ["+" | "-"] (digit | ".")*
///   simple-string  = (letter | "_") (letter | digit | "_")*
///   function-name  = simple-string, followed by optional whitespace and "("
///  </code>
///  <para>
///   Keywords, the boolean keywords <c>true</c>, <c>false</c>, <c>on</c>, <c>off</c>, <c>yes</c>, and <c>no</c>, and the
///   <c>Exists</c> and <c>HasTrailingSlash</c> function names are matched without regard to case, and keywords don't
///   need surrounding whitespace. A quoted string that doesn't need expansion is also a boolean when its text is a
///   boolean keyword, optionally negated with a single leading <c>!</c>, as in <c>'!false'</c>. Numbers aren't
///   validated here, so malformed numbers such as <c>1.2.3</c> still become number tokens. The
///   <see cref="ParserOptions"/> passed to the constructor decide whether item lists and item metadata are allowed.
///  </para>
///  <para>
///   When the input is malformed, <see cref="Advance"/> returns <see langword="false"/>, and <see cref="ErrorResource"/>,
///   <see cref="ErrorPosition"/>, and <see cref="ErrorDetail"/> describe the error.
///  </para>
/// </remarks>
internal sealed class Scanner
{
    /// <summary>
    ///  Gets the localized "end of input" text used in scanner diagnostics when a condition ends unexpectedly.
    /// </summary>
    /// <remarks>
    ///  The text is loaded and cached on demand so successful scans don't need to look up the resource.
    /// </remarks>
    internal static string EndOfInputText => field ??= ResourceUtilities.GetResourceString(ResourceNames.EndOfInputTokenName);

    private readonly string _text;
    private readonly ParserOptions _options;

    private int _position;
    private int _tokenPosition = -1;
    private Token _currentToken;

    private string? _errorResource;
    private int _errorPosition = -1;
    private string? _errorDetail;

    /// <summary>
    ///  Initializes a new instance of the <see cref="Scanner"/> class.
    /// </summary>
    /// <param name="text">The condition to scan.</param>
    /// <param name="options">The options that decide which kinds of references are allowed in the condition.</param>
    internal Scanner(string text, ParserOptions options)
    {
        // We currently have no support (and no scenarios) for disallowing property references in conditions.
        Assumed.True((options & ParserOptions.AllowProperties) != 0, "Properties should always be allowed.");

        _text = text;
        _options = options;
    }

    /// <summary>
    ///  Determines whether <see cref="CurrentToken"/> is of the specified kind.
    /// </summary>
    /// <param name="kind">The token kind to check for.</param>
    /// <returns>
    ///  <see langword="true"/> if the current token is of kind <paramref name="kind"/>; otherwise, <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///  Only call this after <see cref="Advance"/> has been called.
    /// </remarks>
    internal bool IsNext(TokenKind kind)
        => _currentToken.IsKind(kind);

    /// <summary>
    ///  Gets the token read by the most recent call to <see cref="Advance"/>.
    /// </summary>
    /// <remarks>
    ///  There is no current token until <see cref="Advance"/> has been called, so only read this afterward. Until
    ///  then, its kind is <see cref="TokenKind.None"/>.
    /// </remarks>
    internal Token CurrentToken => _currentToken;

    /// <summary>
    ///  Gets the zero-based index in the expression where <see cref="CurrentToken"/> starts, or -1 if
    ///  <see cref="Advance"/> has not been called.
    /// </summary>
    /// <remarks>
    ///  The parser reports this position when it finds a token it doesn't expect.
    /// </remarks>
    internal int TokenPosition => _tokenPosition;

    /// <summary>
    ///  Gets the name of the resource string for the error that the scanner recorded, or <see langword="null"/>
    ///  if no error has been recorded.
    /// </summary>
    /// <remarks>
    ///  The scanner knows the most about what went wrong, such as an unexpected character or an ill-formed
    ///  operator, so the parser uses this resource to report the error.
    /// </remarks>
    internal string? ErrorResource => _errorResource;

    /// <summary>
    ///  Gets the one-based position in the expression to report with the scanner error, or -1 if no error has
    ///  been recorded.
    /// </summary>
    internal int ErrorPosition => _errorPosition;

    /// <summary>
    ///  Gets optional text to include with the scanner error, such as an unexpected character or metadata name, or
    ///  <see langword="null"/> if the error has no detail text.
    /// </summary>
    internal string? ErrorDetail => _errorDetail;

    /// <summary>
    ///  Gets a value indicating whether the scanner has recorded an error.
    /// </summary>
    internal bool HasError => _errorResource is not null;

    /// <summary>
    ///  Records a scanner error, optionally updating its detail text.
    /// </summary>
    /// <param name="resource">The name of the error message resource.</param>
    /// <param name="position">The zero-based index in the expression of the character to report.</param>
    /// <param name="detail">Optional detail text for the error, or <see langword="null"/> to leave the existing value unchanged.</param>
    /// <remarks>
    ///  The recorded <see cref="ErrorPosition"/> is one-based, so this method adds 1 to <paramref name="position"/>.
    /// </remarks>
    private void SetError(string resource, int position, string? detail = null)
    {
        // Error positions are reported to users as one-based.
        _errorPosition = position + 1;
        _errorResource = resource;

        if (detail is not null)
        {
            _errorDetail = detail;
        }
    }

    /// <summary>
    ///  Reads the next token, skipping any whitespace before it.
    /// </summary>
    /// <returns>
    ///  <see langword="true"/> if a token was read; <see langword="false"/> if the input is malformed. On failure,
    ///  <see cref="ErrorResource"/>, <see cref="ErrorPosition"/>, and <see cref="ErrorDetail"/> describe the error.
    /// </returns>
    /// <remarks>
    ///  The new token is available through <see cref="CurrentToken"/>, and its position through <see cref="TokenPosition"/>.
    ///  Errors are only reported when the malformed input is reached. Once an error is recorded, every later call returns
    ///  <see langword="false"/>. Once <see cref="TokenKind.EndOfInput"/> is reached, every later call returns
    ///  <see langword="true"/> and leaves it as the current token.
    /// </remarks>
    internal bool Advance()
    {
        if (HasError)
        {
            return false;
        }

        if (_currentToken.IsKind(TokenKind.EndOfInput))
        {
            return true;
        }

        SkipWhiteSpace();

        // Record where the next token starts, after skipping whitespace
        _tokenPosition = _position;

        if (_position >= _text.Length)
        {
            _currentToken = new(TokenKind.EndOfInput, _tokenPosition, 0);
            return true;
        }

        switch (_text[_position])
        {
            case ',':
                _position++;
                _currentToken = new(TokenKind.Comma, _tokenPosition, 1);
                return true;

            case '(':
                _position++;
                _currentToken = new(TokenKind.LeftParenthesis, _tokenPosition, 1);
                return true;

            case ')':
                _position++;
                _currentToken = new(TokenKind.RightParenthesis, _tokenPosition, 1);
                return true;

            case '$':
                return TryReadProperty();

            case '%':
                return TryReadItemMetadata();

            case '@':
                return TryReadItemList();

            case '!': // ! and !=
                if (IsNext('='))
                {
                    _position += 2;
                    _currentToken = new(TokenKind.NotEqualTo, _tokenPosition, 2);
                }
                else
                {
                    _position++;
                    _currentToken = new(TokenKind.Not, _tokenPosition, 1);
                }

                return true;

            case '>': // > and >=
                if (IsNext('='))
                {
                    _position += 2;
                    _currentToken = new(TokenKind.GreaterThanOrEqualTo, _tokenPosition, 2);
                }
                else
                {
                    _position++;
                    _currentToken = new(TokenKind.GreaterThan, _tokenPosition, 1);
                }

                return true;

            case '<': // < and <=
                if (IsNext('='))
                {
                    _position += 2;
                    _currentToken = new(TokenKind.LessThanOrEqualTo, _tokenPosition, 2);
                }
                else
                {
                    _position++;
                    _currentToken = new(TokenKind.LessThan, _tokenPosition, 1);
                }

                return true;

            case '=': // ==
                _position++;

                if (_position == _text.Length)
                {
                    SetError(ResourceNames.IllFormedEqualsInCondition, _position, EndOfInputText);
                    return false;
                }

                if (_text[_position] != '=')
                {
                    SetError(ResourceNames.IllFormedEqualsInCondition, _position, _text[_position].ToString());
                    return false;
                }

                _position++;
                _currentToken = new(TokenKind.EqualTo, _tokenPosition, 2);
                return true;

            case '\'':
                return TryReadQuotedString();

            case char ch when CharacterUtilities.IsNumberStart(ch):
                // Decimal or hex number
                _currentToken = ReadNumericToken();
                return true;

            case char ch when CharacterUtilities.IsSimpleStringStart(ch):
                // Simple string, function name, or 'and'/'or' keyword
                _currentToken = ReadSimpleStringOrFunctionToken();
                return true;

            case char ch:
                // Something that wasn't a number or a letter, like a newline (%0a)
                SetError(ResourceNames.UnexpectedCharacterInCondition, _position, ch.ToString());
                return false;
        }
    }

    /// <summary>
    ///  The result of <see cref="TryScanPropertyOrItemMetadata"/>.
    /// </summary>
    private enum PropertyOrItemMetadataScanResult
    {
        /// <summary>
        ///  The reference was scanned up to and including its closing parenthesis.
        /// </summary>
        Success,

        /// <summary>
        ///  The "$" or "%" isn't followed by "(".
        /// </summary>
        MissingOpenParenthesis,

        /// <summary>
        ///  A simple name, such as <c>$(Foo Bar)</c>, contains whitespace.
        /// </summary>
        InvalidWhitespace,

        /// <summary>
        ///  The text ended before the closing parenthesis.
        /// </summary>
        MissingCloseParenthesis,
    }

    /// <summary>
    ///  Scans past a property or item metadata reference, such as <c>$(Foo)</c> or <c>%(Bar)</c>.
    /// </summary>
    /// <returns>
    ///  The scan result. <see cref="_position"/> is set just past the closing parenthesis on success, to the
    ///  character where the open parenthesis was expected when it is missing, to the invalid whitespace position
    ///  when invalid whitespace is found, or to the end of input when the closing parenthesis is missing.
    /// </returns>
    /// <remarks>
    ///  Scanning starts at the "$" or "%" at <see cref="_position"/>.
    /// </remarks>
    private PropertyOrItemMetadataScanResult TryScanPropertyOrItemMetadata()
    {
        int length = _text.Length;
        int index = _position + 1;

        if (index >= length)
        {
            _position = length;
            return PropertyOrItemMetadataScanResult.MissingOpenParenthesis;
        }

        if (_text[index] != '(')
        {
            _position = index;
            return PropertyOrItemMetadataScanResult.MissingOpenParenthesis;
        }

        // Skip the open parenthesis, which has already been checked.
        index++;

        // Parenthesis depth at this level. Starts at 1 for the open parenthesis; returns to 0 at the matching ')'.
        int nestLevel = 1;

        // Index of the *last* whitespace seen at this level, or -1 if none. Whitespace inside a nested
        // $(...) is skipped by the recursive call and never recorded here.
        int whitespaceIndex = -1;

        // Set once a character that can't appear in a property or metadata name is found, such as '.',
        // ',', or '$'. Whitespace is only invalid in a simple name like "$(Foo Bar)"; it's allowed in
        // expressions such as "$(Foo.Bar(1, 2))". Once set, it stays set, so later checks are skipped.
        bool nonNameCharacterFound = false;

        unsafe
        {
            fixed (char* chars = _text)
            {
                while (index < length)
                {
                    char ch = chars[index];
                    if (ch == '(')
                    {
                        nestLevel++;
                    }
                    else if (ch == ')')
                    {
                        nestLevel--;

                        // The matching ')' ends this reference. Whitespace can only be judged here, once the whole
                        // reference has been seen. If it's a simple name containing whitespace, report the last
                        // whitespace position; otherwise, stop at this ')'.
                        if (nestLevel == 0)
                        {
                            if (whitespaceIndex >= 0 && !nonNameCharacterFound)
                            {
                                _position = whitespaceIndex;
                                return PropertyOrItemMetadataScanResult.InvalidWhitespace;
                            }

                            _position = index + 1;
                            return PropertyOrItemMetadataScanResult.Success;
                        }
                    }
                    else if (ch == '$' && index < length - 1 && chars[index + 1] == '(')
                    {
                        // Nested property reference. '$' isn't a name character, so mark it here since this
                        // branch bypasses the name check below.
                        nonNameCharacterFound = true;

                        // Scan the nested reference from its '$'. On success, _position is just past the nested ')',
                        // so skip the index++ below.
                        _position = index;
                        PropertyOrItemMetadataScanResult nestedResult = TryScanPropertyOrItemMetadata();
                        if (nestedResult != PropertyOrItemMetadataScanResult.Success)
                        {
                            return nestedResult;
                        }

                        index = _position;
                        continue;
                    }
                    else if (char.IsWhiteSpace(ch))
                    {
                        // Overwritten on each match, so this ends up holding the last whitespace position.
                        whitespaceIndex = index;
                    }
                    else if (!nonNameCharacterFound && !XmlUtilities.IsValidSubsequentElementNameCharacter(ch))
                    {
                        nonNameCharacterFound = true;
                    }

                    index++;
                }
            }
        }

        // Input ended before the matching ')'. The caller reports the error at the opening parenthesis of the
        // outermost reference.
        _position = index;
        return PropertyOrItemMetadataScanResult.MissingCloseParenthesis;
    }

    /// <summary>
    ///  Reads a property reference starting at the current position.
    /// </summary>
    /// <returns>
    ///  <see langword="true"/> if the property reference was read successfully; otherwise,
    ///  <see langword="false"/>.
    /// </returns>
    private bool TryReadProperty()
    {
        Debug.Assert(_text[_position] == '$', "Expected '$' at the start of a property reference.");

        int start = _position;

        switch (TryScanPropertyOrItemMetadata())
        {
            case PropertyOrItemMetadataScanResult.Success:
                break;

            case PropertyOrItemMetadataScanResult.MissingOpenParenthesis:
                string detail = _position < _text.Length ? _text[_position].ToString() : EndOfInputText;
                SetError(ResourceNames.IllFormedPropertyOpenParenthesisInCondition, start, detail);
                return false;

            case PropertyOrItemMetadataScanResult.InvalidWhitespace:
                SetError(ResourceNames.IllFormedPropertySpaceInCondition, _position, _text[_position].ToString());
                return false;

            case PropertyOrItemMetadataScanResult.MissingCloseParenthesis:
                SetError(ResourceNames.IllFormedPropertyCloseParenthesisInCondition, start, EndOfInputText);
                return false;

            default:
                return Assumed.Unreachable<bool>($"Unexpected property or item metadata scan result.");
        }

        _currentToken = new(TokenKind.Property, start, _position - start);
        return true;
    }

    /// <summary>
    ///  Reads an item metadata reference starting at the current position.
    /// </summary>
    /// <returns>
    ///  <see langword="true"/> if the item metadata reference was read successfully; otherwise,
    ///  <see langword="false"/>.
    /// </returns>
    private bool TryReadItemMetadata()
    {
        Debug.Assert(_text[_position] == '%', "Expected '%' at the start of an item metadata reference.");

        int start = _position;

        switch (TryScanPropertyOrItemMetadata())
        {
            case PropertyOrItemMetadataScanResult.Success:
                break;

            case PropertyOrItemMetadataScanResult.MissingOpenParenthesis:
                // Match EscapingUtilities, which only decodes ASCII hex digits.
                // CharacterUtilities.IsHexDigit also accepts non-ASCII decimal digits for numeric tokens.
                if (start + 2 < _text.Length
                    && char.IsAsciiHexDigit(_text[start + 1])
                    && char.IsAsciiHexDigit(_text[start + 2]))
                {
                    SetError(ResourceNames.UnquotedEscapeSequenceInCondition, start);
                    return false;
                }

                string detail = _position < _text.Length ? _text[_position].ToString() : EndOfInputText;
                SetError(ResourceNames.IllFormedItemMetadataOpenParenthesisInCondition, start, detail);
                return false;

            case PropertyOrItemMetadataScanResult.InvalidWhitespace:
                SetError(ResourceNames.IllFormedItemMetadataSpaceInCondition, _position, _text[_position].ToString());
                return false;

            case PropertyOrItemMetadataScanResult.MissingCloseParenthesis:
                SetError(ResourceNames.IllFormedItemMetadataCloseParenthesisInCondition, start, EndOfInputText);
                return false;

            default:
                return Assumed.Unreachable<bool>($"Unexpected property or item metadata scan result.");
        }

        if (!CheckForUnexpectedMetadata(start, _position - start))
        {
            return false;
        }

        _currentToken = new(TokenKind.ItemMetadata, start, _position - start);
        return true;
    }

    /// <summary>
    ///  Checks whether an item metadata reference is allowed by the current <see cref="ParserOptions"/>.
    /// </summary>
    /// <param name="startIndex">The index in <see cref="_text"/> where the reference starts.</param>
    /// <param name="length">The length of the reference.</param>
    /// <returns>
    ///  <see langword="true"/> if the reference is allowed; otherwise, <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///  The reference may be a full <c>%(name)</c> reference or just the name. For <c>%(item.name)</c>, only
    ///  <c>name</c> is checked. Built-in names require <see cref="ParserOptions.AllowBuiltInMetadata"/>, and
    ///  custom names require <see cref="ParserOptions.AllowCustomMetadata"/>. When the reference isn't
    ///  allowed, an error is set.
    /// </remarks>
    private bool CheckForUnexpectedMetadata(int startIndex, int length)
    {
        if ((_options & ParserOptions.AllowItemMetadata) == ParserOptions.AllowItemMetadata)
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
            length -= period + 1 - startIndex;
            startIndex = period + 1;
        }

        string name = _text.Substring(startIndex, length);

        if (ItemSpecModifiers.IsItemSpecModifier(name))
        {
            if ((_options & ParserOptions.AllowBuiltInMetadata) == 0)
            {
                SetError(ResourceNames.BuiltInMetadataNotAllowedInThisConditional, startIndex, name);
                return false;
            }
        }
        else
        {
            if ((_options & ParserOptions.AllowCustomMetadata) == 0)
            {
                SetError(ResourceNames.CustomMetadataNotAllowedInThisConditional, startIndex, name);
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///  The result of <see cref="TryScanItemList"/>.
    /// </summary>
    private enum ItemListScanResult
    {
        /// <summary>
        ///  The item list was scanned up to and including its closing parenthesis.
        /// </summary>
        Success,

        /// <summary>
        ///  The "@" isn't followed by "(".
        /// </summary>
        MissingOpenParenthesis,

        /// <summary>
        ///  The text ended before the closing parenthesis.
        /// </summary>
        MissingCloseParenthesis,

        /// <summary>
        ///  A quote inside the item list, as in <c>@(Foo, ';')</c>, has no closing quote.
        /// </summary>
        UnclosedQuote,
    }

    /// <summary>
    ///  Scans past an item list expression, such as <c>@(Foo)</c> or <c>@(Foo->'%(Bar)', ';')</c>.
    /// </summary>
    /// <returns>
    ///  The scan result. <see cref="_position"/> is set just past the closing parenthesis on success, to the
    ///  character where the open parenthesis was expected when it is missing, or to the end of the text otherwise.
    /// </returns>
    /// <remarks>
    ///  Scanning starts at the "@" at <see cref="_position"/>. This method doesn't record errors, so callers
    ///  decide how to report a failure.
    /// </remarks>
    private ItemListScanResult TryScanItemList()
    {
        int length = _text.Length;
        int index = _position + 1;

        // "@" at the end of the text has no opening parenthesis.
        if (index >= length)
        {
            _position = length;
            return ItemListScanResult.MissingOpenParenthesis;
        }

        if (_text[index] != '(')
        {
            _position = index;
            return ItemListScanResult.MissingOpenParenthesis;
        }

        // Skip the open parenthesis, which has already been checked.
        index++;

        // Maybe we need to generate an error for invalid characters in itemgroup name?
        // For now, just let item evaluation handle the error.

        // Parenthesis depth. Starts at 1 for the open parenthesis; returns to 0 at the matching ')'.
        int nestLevel = 1;

        while (index < length)
        {
            switch (_text[index])
            {
                case '(':
                    nestLevel++;
                    break;

                case ')':
                    nestLevel--;

                    // The matching ')' ends the item list.
                    if (nestLevel == 0)
                    {
                        _position = index + 1;
                        return ItemListScanResult.Success;
                    }

                    break;

                case '\'':
                    // Skip to the closing quote. Parentheses inside quotes don't count.
                    int closingQuote = _text.IndexOf('\'', index + 1);
                    if (closingQuote < 0)
                    {
                        _position = length;
                        return ItemListScanResult.UnclosedQuote;
                    }

                    index = closingQuote;
                    break;
            }

            index++;
        }

        // The loop ended without finding the matching ')'.
        _position = length;
        return ItemListScanResult.MissingCloseParenthesis;
    }

    /// <summary>
    ///  Reads an item list reference starting at the current position.
    /// </summary>
    /// <returns>
    ///  <see langword="true"/> if the item list reference was read successfully; otherwise,
    ///  <see langword="false"/>.
    /// </returns>
    private bool TryReadItemList()
    {
        Debug.Assert(_text[_position] == '@', "Expected '@' at the start of an item list reference.");

        int start = _position;

        // If the caller specified that he DOESN'T want to allow item lists ...
        if ((_options & ParserOptions.AllowItemLists) == 0 && _position + 1 < _text.Length && _text[_position + 1] == '(')
        {
            SetError(ResourceNames.ItemListNotAllowedInThisConditional, start);
            return false;
        }

        switch (TryScanItemList())
        {
            case ItemListScanResult.Success:
                break;

            case ItemListScanResult.MissingOpenParenthesis:
                SetError(ResourceNames.IllFormedItemListOpenParenthesisInCondition, start);
                return false;

            case ItemListScanResult.MissingCloseParenthesis:
                SetError(ResourceNames.IllFormedItemListCloseParenthesisInCondition, start);
                return false;

            case ItemListScanResult.UnclosedQuote:
                SetError(ResourceNames.IllFormedItemListQuoteInCondition, start);
                return false;

            default:
                return Assumed.Unreachable<bool>($"Unexpected item list scan result.");
        }

        _currentToken = new(TokenKind.ItemList, start, _position - start);
        return true;
    }

    /// <summary>
    ///  Reads a quoted string starting at the opening quote at the current position.
    /// </summary>
    /// <returns>
    ///  <see langword="true"/> if the quoted string was read successfully; otherwise, <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///  The string may contain property, item list, or item metadata references that need expansion during evaluation.
    ///  Item metadata and item lists are checked against the parser options. Quotes inside an item list don't end the string.
    /// </remarks>
    private bool TryReadQuotedString()
    {
        int start = _position;
        _position++;

        bool expandable = false;

        while (_position < _text.Length)
        {
            char ch = _text[_position];

            if (ch == '\'')
            {
                break;
            }

            switch (ch)
            {
                case '%':
                    // A '%' may start an escape sequence such as "%3B", so the string needs expanding.
                    expandable = true;

                    // "%(" starts an item metadata reference, which the parser options may not allow.
                    if (IsNext('('))
                    {
                        // Move past the "%(" to the start of the name.
                        _position += 2;

                        // Use the first ')' to choose the name to check. This is only a best guess: the ')' might
                        // be past the closing quote of this string, or there might not be one at all, in which
                        // case the name runs to the end of the text.
                        int closeParen = _text.IndexOf(')', _position);
                        if (closeParen < 0)
                        {
                            closeParen = _text.Length;
                        }

                        // CheckForUnexpectedMetadata only checks whether built-in or custom metadata is allowed.
                        // It doesn't check that the range is a well-formed reference.
                        if (!CheckForUnexpectedMetadata(_position, closeParen - _position))
                        {
                            return false;
                        }

                        // Since the reference hasn't been validated, don't jump to closeParen. Keep scanning from
                        // the start of the name so that the closing quote and any other references are still
                        // found. _position is already past the "%(", so skip the _position++ at the bottom of the
                        // loop.
                        continue;
                    }

                    break;

                case '@' when IsNext('('):
                    // "@(" starts an item list reference, which needs expanding.
                    expandable = true;

                    // The parser options may not allow item lists here.
                    if ((_options & ParserOptions.AllowItemLists) == 0)
                    {
                        SetError(ResourceNames.ItemListNotAllowedInThisConditional, _position);
                        return false;
                    }

                    // Unlike property and metadata references, an item list can contain quotes, as in
                    // @(Foo, ';') or @(Foo->'%(Bar)'). Those quotes must not end this string, so scan past
                    // the whole item list.
                    //
                    // The result is ignored on purpose. On success, _position is just past the ')'. On failure,
                    // _position is at the end of the text, so the loop ends and the unclosed quote error is
                    // reported. Either way, _position has already moved, so skip the _position++ at the bottom
                    // of the loop.
                    _ = TryScanItemList();
                    continue;

                case '$' when !expandable && IsNext('('):
                    expandable = true;

                    // Move past the "$(" and keep scanning.
                    _position += 2;
                    continue;
            }

            _position++;
        }

        if (_position >= _text.Length)
        {
            // Quoted string wasn't closed
            SetError(ResourceNames.IllFormedQuotedStringInCondition, start);
            return false;
        }

        // Create a token for the content of the string, without the surrounding quotes, then move past the closing quote.
        int textStart = start + 1;
        int textLength = _position - textStart;

        // A string that doesn't need expansion might be a boolean, such as 'true' or '!off'. Boolean spellings are
        // 2-6 characters long, so only those lengths are checked.
        _currentToken = expandable
            ? new Token(TokenKind.ExpandableString, textStart, textLength)
            : textLength is >= 2 and <= 6 && TryParseBoolean(_text, textStart, textLength, out bool value)
                ? Token.Boolean(value, textStart, textLength)
                : new Token(TokenKind.String, textStart, textLength);

        _position++;
        return true;
    }

    /// <summary>
    ///  Reads a simple string, function name, or <c>and</c>/<c>or</c> keyword starting at the current position.
    /// </summary>
    /// <returns>
    ///  An <see cref="TokenKind.And"/> or <see cref="TokenKind.Or"/> token for a keyword; the token from
    ///  <see cref="CreateFunctionToken"/> when the name is followed by <c>(</c>; otherwise, the token from
    ///  <see cref="CreateSimpleStringToken"/>.
    /// </returns>
    /// <remarks>
    ///  Keywords are matched without regard to case. Spaces aren't required around them, so
    ///  <c>%(a.Identity)!=''and%(a.m)=='1'</c> is read as an <c>and</c> expression. That's arguably a bug, but people
    ///  depend on it, so it must not change.
    /// </remarks>
    private Token ReadSimpleStringOrFunctionToken()
    {
        Debug.Assert(CharacterUtilities.IsSimpleStringStart(_text[_position]), "Expected the start of a simple string or function name.");

        int start = _position;

        // Skip letters, digits, and underscores.
        while (_position < _text.Length && CharacterUtilities.IsSimpleStringChar(_text[_position]))
        {
            _position++;
        }

        int length = _position - start;

        // Checking ASCII characters directly matches the same strings as an OrdinalIgnoreCase comparison, which never
        // matches a non-ASCII character to an ASCII letter. The whole simple string must be the keyword, so "andx" is a
        // simple string, not "and" followed by "x".
        if (length == 3
            && _text[start] is 'a' or 'A'
            && _text[start + 1] is 'n' or 'N'
            && _text[start + 2] is 'd' or 'D')
        {
            return new Token(TokenKind.And, start, length);
        }

        if (length == 2
            && _text[start] is 'o' or 'O'
            && _text[start + 1] is 'r' or 'R')
        {
            return new Token(TokenKind.Or, start, length);
        }

        // A name followed by '(' is a function call, even with whitespace in between, as in "Exists ('a')". The '(' is
        // left for the next token.
        SkipWhiteSpace();

        return _position < _text.Length && _text[_position] == '('
            ? CreateFunctionToken(start, length)
            : CreateSimpleStringToken(start, length);
    }

    /// <summary>
    ///  Creates the token for a simple string that isn't an <c>and</c>/<c>or</c> keyword or a function name.
    /// </summary>
    /// <param name="start">The position of the simple string in the condition.</param>
    /// <param name="length">The length of the simple string.</param>
    /// <returns>
    ///  A <see cref="TokenKind.Truthy"/> or <see cref="TokenKind.Falsy"/> token for a boolean keyword; otherwise, a
    ///  <see cref="TokenKind.String"/> token. The token's text is the simple string as written.
    /// </returns>
    private Token CreateSimpleStringToken(int start, int length)
        // A simple string never starts with '!', so only the plain keywords can match.
        => TryParseBoolean(_text, start, length, out bool value)
            ? Token.Boolean(value, start, length)
            : new Token(TokenKind.String, start, length);

    /// <summary>
    ///  Tries to convert a string to a boolean, using MSBuild's boolean spellings.
    /// </summary>
    /// <param name="text">The string to convert.</param>
    /// <param name="value">
    ///  When this method returns <see langword="true"/>, the value of <paramref name="text"/>; otherwise,
    ///  <see langword="false"/>.
    /// </param>
    /// <returns>
    ///  <see langword="true"/> if <paramref name="text"/> is a boolean; otherwise, <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///  <c>true</c>, <c>on</c>, and <c>yes</c> mean true, and <c>false</c>, <c>off</c>, and <c>no</c> mean false, matched
    ///  without regard to case. A single leading <c>!</c> flips the value, so <c>!false</c> means true, but <c>!!true</c>
    ///  isn't a boolean. Surrounding whitespace isn't allowed.
    /// </remarks>
    internal static bool TryParseBoolean(string text, out bool value)
        => TryParseBoolean(text, 0, text.Length, out value);

    /// <summary>
    ///  Tries to convert a range of a string to a boolean, using MSBuild's boolean spellings.
    /// </summary>
    /// <param name="text">The string that contains the range.</param>
    /// <param name="start">The position of the range in <paramref name="text"/>.</param>
    /// <param name="length">The length of the range.</param>
    /// <param name="value">
    ///  When this method returns <see langword="true"/>, the value of the range; otherwise, <see langword="false"/>.
    /// </param>
    /// <returns>
    ///  <see langword="true"/> if the range is a boolean; otherwise, <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///  The range is matched the same way as <see cref="TryParseBoolean(string, out bool)"/>.
    /// </remarks>
    private static bool TryParseBoolean(string text, int start, int length, out bool value)
    {
        if (length is < 2 or > 6)
        {
            value = false;
            return false;
        }

#if NET
        // On .NET, span comparisons with OrdinalIgnoreCase are fast, and they match exactly the same strings as
        // OrdinalIgnoreCase string comparisons. Checking the first character skips most comparisons for strings that
        // can't be booleans.
        ReadOnlySpan<char> span = text.AsSpan(start, length);

        switch (span.Length)
        {
            case 2 when span[0] is 'o' or 'O' or 'n' or 'N': // on, no
                if (span.Equals("on", StringComparison.OrdinalIgnoreCase))
                {
                    value = true;
                    return true;
                }

                if (span.Equals("no", StringComparison.OrdinalIgnoreCase))
                {
                    value = false;
                    return true;
                }

                break;

            case 3 when span[0] is 'y' or 'Y' or 'o' or 'O' or '!': // yes, off, !on, !no
                if (span.Equals("yes", StringComparison.OrdinalIgnoreCase) ||
                    span.Equals("!no", StringComparison.OrdinalIgnoreCase))
                {
                    value = true;
                    return true;
                }

                if (span.Equals("off", StringComparison.OrdinalIgnoreCase) ||
                    span.Equals("!on", StringComparison.OrdinalIgnoreCase))
                {
                    value = false;
                    return true;
                }

                break;

            case 4 when span[0] is 't' or 'T' or '!': // true, !yes, !off
                if (span.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                    span.Equals("!off", StringComparison.OrdinalIgnoreCase))
                {
                    value = true;
                    return true;
                }

                if (span.Equals("!yes", StringComparison.OrdinalIgnoreCase))
                {
                    value = false;
                    return true;
                }

                break;

            case 5 when span[0] is 'f' or 'F' or '!': // false, !true
                if (span.Equals("false", StringComparison.OrdinalIgnoreCase) ||
                    span.Equals("!true", StringComparison.OrdinalIgnoreCase))
                {
                    value = false;
                    return true;
                }

                break;

            case 6 when span[0] is '!': // !false
                if (span.Equals("!false", StringComparison.OrdinalIgnoreCase))
                {
                    value = true;
                    return true;
                }

                break;
        }

#else
        // On .NET Framework, spans come from System.Memory and can be slower, and string.Compare with
        // OrdinalIgnoreCase does more work than needed for these short keywords. So Matches compares the characters
        // directly instead.
        switch (length)
        {
            case 2 when text[start] is 'o' or 'O' or 'n' or 'N': // on, no
                if (Matches("on", text, start))
                {
                    value = true;
                    return true;
                }

                if (Matches("no", text, start))
                {
                    value = false;
                    return true;
                }

                break;

            case 3 when text[start] is 'y' or 'Y' or 'o' or 'O' or '!': // yes, off, !on, !no
                if (Matches("yes", text, start) ||
                    Matches("!no", text, start))
                {
                    value = true;
                    return true;
                }

                if (Matches("off", text, start) ||
                    Matches("!on", text, start))
                {
                    value = false;
                    return true;
                }

                break;

            case 4 when text[start] is 't' or 'T' or '!': // true, !yes, !off
                if (Matches("true", text, start) ||
                    Matches("!off", text, start))
                {
                    value = true;
                    return true;
                }

                if (Matches("!yes", text, start))
                {
                    value = false;
                    return true;
                }

                break;

            case 5 when text[start] is 'f' or 'F' or '!': // false, !true
                if (Matches("false", text, start) ||
                    Matches("!true", text, start))
                {
                    value = false;
                    return true;
                }

                break;

            case 6 when text[start] is '!': // !false
                if (Matches("!false", text, start))
                {
                    value = true;
                    return true;
                }

                break;
        }
#endif

        value = false;
        return false;
    }

#if NETFRAMEWORK
    private static readonly TextInfo s_invariantTextInfo = CultureInfo.InvariantCulture.TextInfo;

    /// <summary>
    ///  Determines whether a range of a string matches a keyword, without regard to case.
    /// </summary>
    /// <param name="expected">The keyword to match. The range has the same length.</param>
    /// <param name="text">The string that contains the range.</param>
    /// <param name="start">The position of the range in <paramref name="text"/>.</param>
    /// <returns>
    ///  <see langword="true"/> if the range matches <paramref name="expected"/>; otherwise, <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///  This matches the same strings as <see cref="StringComparison.OrdinalIgnoreCase"/> only because .NET
    ///  Framework's invariant <see cref="TextInfo.ToUpper(char)"/> never maps a non-ASCII character to an ASCII
    ///  letter. Don't use this on .NET, where it maps <c>ſ</c> (U+017F) to <c>S</c>, so <c>yeſ</c> would match
    ///  <c>yes</c>.
    /// </remarks>
    private static bool Matches(string expected, string text, int start)
    {
        TextInfo textInfo = s_invariantTextInfo;

        for (int i = 0; i < expected.Length; i++)
        {
            char c1 = text[start + i];
            char c2 = expected[i];
            if (c1 != c2 && textInfo.ToUpper(c1) != textInfo.ToUpper(c2))
            {
                return false;
            }
        }

        return true;
    }
#endif

    /// <summary>
    ///  Creates the token for a function name that's followed by <c>(</c>.
    /// </summary>
    /// <param name="start">The position of the function name in the condition.</param>
    /// <param name="length">The length of the function name.</param>
    /// <returns>
    ///  An <see cref="TokenKind.Exists"/> or <see cref="TokenKind.HasTrailingSlash"/> token for those function names,
    ///  matched without regard to case; otherwise, a <see cref="TokenKind.Function"/> token.
    /// </returns>
    private Token CreateFunctionToken(int start, int length)
    {
        Debug.Assert(_text[_position] == '(', "Expected '(' after the function name.");

        // These names are too long to check character by character, as "and" and "or" are, so compare them with
        // OrdinalIgnoreCase instead. Checking the first character avoids the call for most other names.
        if (length == 6
            && _text[start] is 'e' or 'E'
            && string.Compare(_text, start, "Exists", 0, 6, StringComparison.OrdinalIgnoreCase) == 0)
        {
            return new Token(TokenKind.Exists, start, length);
        }

        if (length == 16
            && _text[start] is 'h' or 'H'
            && string.Compare(_text, start, "HasTrailingSlash", 0, 16, StringComparison.OrdinalIgnoreCase) == 0)
        {
            return new Token(TokenKind.HasTrailingSlash, start, length);
        }

        return new Token(TokenKind.Function, start, length);
    }

    /// <summary>
    ///  Reads a hex or decimal number token starting at the current position.
    /// </summary>
    /// <returns>
    ///  A <see cref="TokenKind.Numeric"/> token for the number.
    /// </returns>
    /// <remarks>
    ///  The number isn't validated here. Malformed numbers such as <c>1.2.3</c>, <c>-</c>, or <c>.</c> still become
    ///  <see cref="TokenKind.Numeric"/> tokens, and fail later if the value is converted. Because <c>==</c> and
    ///  <c>!=</c> fall back to comparing text, where a token ends can change the result even for malformed numbers.
    /// </remarks>
    private Token ReadNumericToken()
    {
        Debug.Assert(CharacterUtilities.IsNumberStart(_text[_position]), "Expected the start of a number.");

        int start = _position;

        // A hex number needs at least one character after "0x". Otherwise, the "0" is read as a decimal number below.
        if ((_text.Length - _position) > 2 && _text[_position] == '0' && (_text[_position + 1] is 'x' or 'X'))
        {
            // Hex number. Skip the "0x", then the hex digits.
            _position += 2;

            // IsHexDigit accepts non-ASCII digits, such as '١', because it uses char.IsDigit. Keep it that way:
            // switching to char.IsAsciiHexDigit would split a token like "0x١" and change how it's compared.
            while (_position < _text.Length && CharacterUtilities.IsHexDigit(_text[_position]))
            {
                _position++;
            }

            return new Token(TokenKind.Numeric, start, _position - start);
        }

        // Decimal number. Skip an optional sign.
        if (_text[_position] is '+' or '-')
        {
            _position++;
        }

        // Skip digits and periods, including non-ASCII digits. Malformed numbers like "1.2.3" fail when the value is converted.
        while (_position < _text.Length && (char.IsDigit(_text[_position]) || _text[_position] == '.'))
        {
            _position++;
        }

        return new Token(TokenKind.Numeric, start, _position - start);
    }

    /// <summary>
    ///  Moves the current position past any whitespace.
    /// </summary>
    private void SkipWhiteSpace()
    {
        while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
        {
            _position++;
        }
    }

    /// <summary>
    ///  Determines whether the character after the current position is <paramref name="ch"/>.
    /// </summary>
    /// <param name="ch">The character to check for.</param>
    /// <returns>
    ///  <see langword="true"/> if there is a next character and it is <paramref name="ch"/>; otherwise,
    ///  <see langword="false"/>.
    /// </returns>
    private bool IsNext(char ch)
        => _position + 1 < _text.Length && _text[_position + 1] == ch;
}
