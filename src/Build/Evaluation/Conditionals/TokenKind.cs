// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace Microsoft.Build.Evaluation;

/// <summary>
///  The kinds of tokens in the condition grammar.
/// </summary>
internal enum TokenKind
{
    /// <summary>
    ///  No token. This is the default value.
    /// </summary>
    None = 0,

    /// <summary>
    ///  A comma, <c>,</c>, which separates function arguments.
    /// </summary>
    Comma,

    /// <summary>
    ///  A left parenthesis, <c>(</c>.
    /// </summary>
    LeftParenthesis,

    /// <summary>
    ///  A right parenthesis, <c>)</c>.
    /// </summary>
    RightParenthesis,

    // The kinds from LessThan through NotEqualTo are the comparison operators. Keep them together, since
    // TokenKindExtensions.IsComparisonOperator checks them as a range.

    /// <summary>
    ///  The less-than operator, <c>&lt;</c>.
    /// </summary>
    LessThan,

    /// <summary>
    ///  The greater-than operator, <c>&gt;</c>.
    /// </summary>
    GreaterThan,

    /// <summary>
    ///  The less-than-or-equal-to operator, <c>&lt;=</c>.
    /// </summary>
    LessThanOrEqualTo,

    /// <summary>
    ///  The greater-than-or-equal-to operator, <c>&gt;=</c>.
    /// </summary>
    GreaterThanOrEqualTo,

    /// <summary>
    ///  The equality operator, <c>==</c>.
    /// </summary>
    EqualTo,

    /// <summary>
    ///  The inequality operator, <c>!=</c>.
    /// </summary>
    NotEqualTo,

    /// <summary>
    ///  The <c>and</c> keyword, matched without regard to case.
    /// </summary>
    And,

    /// <summary>
    ///  The <c>or</c> keyword, matched without regard to case.
    /// </summary>
    Or,

    /// <summary>
    ///  The logical not operator, <c>!</c>.
    /// </summary>
    Not,

    // The kinds from Property through ItemMetadata are the tokens that can be a function argument. Keep them together,
    // since TokenKindExtensions.IsArgument checks them as a range.

    /// <summary>
    ///  A property reference, such as <c>$(Configuration)</c>.
    /// </summary>
    Property,

    /// <summary>
    ///  A string that doesn't need expansion and isn't a boolean: a quoted string, such as <c>'Debug'</c>, or an
    ///  unquoted simple string, such as <c>Debug</c>.
    /// </summary>
    String,

    /// <summary>
    ///  A quoted string that may need expansion, such as <c>'$(Configuration)|$(Platform)'</c>. It contains a property
    ///  reference (<c>$(</c>), an item list reference (<c>@(</c>), or a <c>%</c>, which may start an escape sequence
    ///  such as <c>%3B</c> or an item metadata reference.
    /// </summary>
    ExpandableString,

    /// <summary>
    ///  A decimal or hex number, such as <c>1.5</c> or <c>0x1F</c>.
    /// </summary>
    Numeric,

    /// <summary>
    ///  A boolean that means true: <c>true</c>, <c>on</c>, or <c>yes</c>, matched without regard to case. It can be
    ///  unquoted, or quoted without needing expansion, such as <c>'True'</c>. Quoted, it can also be a negated false
    ///  keyword, such as <c>'!false'</c>.
    /// </summary>
    Truthy,

    /// <summary>
    ///  A boolean that means false: <c>false</c>, <c>off</c>, or <c>no</c>, matched without regard to case. It can be
    ///  unquoted, or quoted without needing expansion, such as <c>'False'</c>. Quoted, it can also be a negated true
    ///  keyword, such as <c>'!true'</c>.
    /// </summary>
    Falsy,

    /// <summary>
    ///  An item list reference, such as <c>@(Compile)</c>.
    /// </summary>
    ItemList,

    /// <summary>
    ///  An item metadata reference, such as <c>%(Identity)</c> or <c>%(Compile.Identity)</c>.
    /// </summary>
    ItemMetadata,

    /// <summary>
    ///  The name of the <c>Exists</c> function followed by <c>(</c>, matched without regard to case.
    /// </summary>
    Exists,

    /// <summary>
    ///  The name of the <c>HasTrailingSlash</c> function followed by <c>(</c>, matched without regard to case.
    /// </summary>
    HasTrailingSlash,

    /// <summary>
    ///  The name of any other function followed by <c>(</c>, such as <c>Foo</c> in <c>Foo('a.txt')</c>.
    /// </summary>
    Function,

    /// <summary>
    ///  The end of the condition text.
    /// </summary>
    EndOfInput,
}
