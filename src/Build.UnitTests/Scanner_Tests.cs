// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Exceptions;
using Microsoft.Build.Shared;
using Shouldly;
using Xunit;



#nullable disable

namespace Microsoft.Build.UnitTests
{
    public class ScannerTest
    {
        private MockElementLocation _elementLocation = MockElementLocation.Instance;
        /// <summary>
        /// Tests that we give a useful error position (not 0 for example)
        /// </summary>
        [Fact]
        public void ErrorPosition()
        {
            string[,] tests = {
                { "1==1.1.",                "7",    "AllowAll"},              // Position of second '.'
                { "1==0xFG",                "7",    "AllowAll"},              // Position of G
                { "1==-0xF",                "6",    "AllowAll"},              // Position of x
                { "1234=5678",              "6",    "AllowAll"},              // Position of '5'
                { " ",                      "2",    "AllowAll"},              // Position of End of Input
                { " (",                     "3",    "AllowAll"},              // Position of End of Input
                { " false or  ",            "12",   "AllowAll"},              // Position of End of Input
                { " \"foo",                 "2",    "AllowAll"},              // Position of open quote
                { " @(foo",                 "2",    "AllowAll"},              // Position of @
                { " @(",                    "2",    "AllowAll"},              // Position of @
                { " $",                     "2",    "AllowAll"},              // Position of $
                { " $(foo",                 "2",    "AllowAll"},              // Position of $
                { " $(",                    "2",    "AllowAll"},              // Position of $
                { " $",                     "2",    "AllowAll"},              // Position of $
                { " @(foo)",                "2",    "AllowProperties"},       // Position of @
                { " '@(foo)'",              "3",    "AllowProperties"},       // Position of @
                /* test escaped chars: message shows them escaped so count should include them */
                { "'%24%28x' == '%24(x''",   "21",  "AllowAll"}               // Position of extra quote
            };

            // Some errors are caught by the Parser, not merely by the Scanner. So we have to do a full Parse,
            // rather than just calling AdvanceToScannerError(). (The error location is still supplied by the Scanner.)
            for (int i = 0; i < tests.GetLength(0); i++)
            {
                Parser parser = null;
                try
                {
                    parser = new Parser();
                    ParserOptions options = (ParserOptions)Enum.Parse(typeof(ParserOptions), tests[i, 2], true /* case-insensitive */);
                    parser.Parse(tests[i, 0], options, _elementLocation);
                }
                catch (InvalidProjectFileException ex)
                {
                    Console.WriteLine(ex.Message);
                    Assert.Equal(Convert.ToInt32(tests[i, 1]), parser.ErrorPosition);
                }
            }
        }

        /// <summary>
        /// Advance to the point of the scanner error. If the error is only caught by the parser, this isn't useful.
        /// </summary>
        /// <param name="scanner"></param>
        private void AdvanceToScannerError(Scanner scanner)
        {
            while (scanner.Advance() && !scanner.IsNext(TokenKind.EndOfInput))
            {
                ;
            }
        }

        /// <summary>
        /// Tests the special error for "=".
        /// </summary>
        [Fact]
        public void SingleEquals()
        {
            Scanner scanner = new Scanner("a=b", ParserOptions.AllowProperties);
            AdvanceToScannerError(scanner);
            scanner.ErrorResource.ShouldBe(ResourceNames.IllFormedEqualsInCondition);
            Assert.Equal("b", scanner.ErrorDetail);
        }

        /// <summary>
        /// Tests the special errors for "$(" and "$x" and similar cases
        /// </summary>
        [Theory]
        [InlineData("$", ResourceNames.IllFormedPropertyOpenParenthesisInCondition, "MSB4110", 1, null)]
        [InlineData("$(", ResourceNames.IllFormedPropertyCloseParenthesisInCondition, "MSB4109", 1, null)]
        [InlineData(" $(Foo", ResourceNames.IllFormedPropertyCloseParenthesisInCondition, "MSB4109", 2, null)]
        [InlineData("$x", ResourceNames.IllFormedPropertyOpenParenthesisInCondition, "MSB4110", 1, "x")]
        [InlineData(" $x", ResourceNames.IllFormedPropertyOpenParenthesisInCondition, "MSB4110", 2, "x")]
        public void IllFormedProperty(string expression, string resourceName, string errorCode, int errorPosition, string errorDetail)
        {
            Scanner scanner = new(expression, ParserOptions.AllowProperties);
            AdvanceToScannerError(scanner);

            scanner.HasError.ShouldBeTrue();
            scanner.ErrorResource.ShouldBe(resourceName);
            scanner.ErrorPosition.ShouldBe(errorPosition);
            scanner.ErrorDetail.ShouldBe(errorDetail ?? Scanner.EndOfInputText);

            InvalidProjectFileException exception = Should.Throw<InvalidProjectFileException>(
                () => new Parser().Parse(expression, ParserOptions.AllowProperties, _elementLocation));
            exception.ErrorCode.ShouldBe(errorCode);
            exception.Message.ShouldContain(ResourceUtilities.FormatResourceStringStripCodeAndKeyword(
                resourceName, expression, errorPosition, scanner.ErrorDetail));
        }

        /// <summary>
        ///  Verifies that whitespace errors in property references report a 1-based position.
        /// </summary>
        [Theory]
        [InlineData("$(x )", 4)]
        [InlineData("$( x)", 3)]
        [InlineData("$([MSBuild]::DoSomething($(space ))", 33)]
        [InlineData("$([MSBuild]::DoSomething($(_space ))", 34)]
        public void SpaceProperty(string pattern, int errorPosition)
        {
            Scanner scanner = new Scanner(pattern, ParserOptions.AllowProperties);
            AdvanceToScannerError(scanner);
            scanner.ErrorResource.ShouldBe(ResourceNames.IllFormedPropertySpaceInCondition);
            scanner.ErrorPosition.ShouldBe(errorPosition);
        }

        [Theory]
        [InlineData("%", ResourceNames.IllFormedItemMetadataOpenParenthesisInCondition, "MSB4292", 1, null)]
        [InlineData("%(", ResourceNames.IllFormedItemMetadataCloseParenthesisInCondition, "MSB4291", 1, null)]
        [InlineData(" %(Identity", ResourceNames.IllFormedItemMetadataCloseParenthesisInCondition, "MSB4291", 2, null)]
        [InlineData(" %x", ResourceNames.IllFormedItemMetadataOpenParenthesisInCondition, "MSB4292", 2, "x")]
        [InlineData("%(x )", ResourceNames.IllFormedItemMetadataSpaceInCondition, "MSB4293", 4, " ")]
        [InlineData("%( x)", ResourceNames.IllFormedItemMetadataSpaceInCondition, "MSB4293", 3, " ")]
        [InlineData("%(x\t)", ResourceNames.IllFormedItemMetadataSpaceInCondition, "MSB4293", 4, "\t")]
        public void IllFormedItemMetadata(string expression, string resourceName, string errorCode, int errorPosition, string errorDetail)
        {
            Scanner scanner = new(expression, ParserOptions.AllowAll);
            AdvanceToScannerError(scanner);

            scanner.HasError.ShouldBeTrue();
            scanner.ErrorResource.ShouldBe(resourceName);
            scanner.ErrorPosition.ShouldBe(errorPosition);
            scanner.ErrorDetail.ShouldBe(errorDetail ?? Scanner.EndOfInputText);

            InvalidProjectFileException exception = Should.Throw<InvalidProjectFileException>(
                () => new Parser().Parse(expression, ParserOptions.AllowAll, _elementLocation));
            exception.ErrorCode.ShouldBe(errorCode);
            exception.Message.ShouldContain(ResourceUtilities.FormatResourceStringStripCodeAndKeyword(
                resourceName, expression, errorPosition, scanner.ErrorDetail));
        }

        /// <summary>
        ///  Verifies that an unquoted '$', '@', or '%' without a following '(' reports a missing opening
        ///  parenthesis, including when it's the last character in the condition.
        /// </summary>
        [Theory]
        [InlineData("$(x) == 50$", ResourceNames.IllFormedPropertyOpenParenthesisInCondition, "MSB4110", 11)]
        [InlineData("$(x) == 50@", ResourceNames.IllFormedItemListOpenParenthesisInCondition, "MSB4107", 11)]
        [InlineData("$(x) == 50%", ResourceNames.IllFormedItemMetadataOpenParenthesisInCondition, "MSB4292", 11)]
        [InlineData("$(x) == 50$x", ResourceNames.IllFormedPropertyOpenParenthesisInCondition, "MSB4110", 11)]
        [InlineData("$(x) == 50@x", ResourceNames.IllFormedItemListOpenParenthesisInCondition, "MSB4107", 11)]
        [InlineData("$(x) == 50%2", ResourceNames.IllFormedItemMetadataOpenParenthesisInCondition, "MSB4292", 11)]
        [InlineData("$(x) == %Name", ResourceNames.IllFormedItemMetadataOpenParenthesisInCondition, "MSB4292", 9)]
        public void UnquotedSigilWithoutOpenParenthesis(string expression, string resourceName, string errorCode, int errorPosition)
        {
            Scanner scanner = new(expression, ParserOptions.AllowAll);
            AdvanceToScannerError(scanner);

            scanner.HasError.ShouldBeTrue();
            scanner.ErrorResource.ShouldBe(resourceName);
            scanner.ErrorPosition.ShouldBe(errorPosition);

            InvalidProjectFileException exception = Should.Throw<InvalidProjectFileException>(
                () => new Parser().Parse(expression, ParserOptions.AllowAll, _elementLocation));
            exception.ErrorCode.ShouldBe(errorCode);
        }

        /// <summary>
        ///  Verifies that a complete escape sequence outside single quotes reports that escape sequences must be
        ///  quoted, rather than reporting a malformed item metadata reference.
        /// </summary>
        [Theory]
        [InlineData("$(x) == 50%25", 11)]
        [InlineData("$(x) == 50%24x", 11)]
        [InlineData("$(x) == 50%40x", 11)]
        [InlineData("$(x) == 50%3b", 11)]
        public void UnquotedEscapeSequence(string expression, int errorPosition)
        {
            Scanner scanner = new(expression, ParserOptions.AllowAll);
            AdvanceToScannerError(scanner);

            scanner.HasError.ShouldBeTrue();
            scanner.ErrorResource.ShouldBe(ResourceNames.UnquotedEscapeSequenceInCondition);
            scanner.ErrorPosition.ShouldBe(errorPosition);

            InvalidProjectFileException exception = Should.Throw<InvalidProjectFileException>(
                () => new Parser().Parse(expression, ParserOptions.AllowAll, _elementLocation));
            exception.ErrorCode.ShouldBe("MSB4294");
            exception.Message.ShouldContain(ResourceUtilities.FormatResourceStringStripCodeAndKeyword(
                ResourceNames.UnquotedEscapeSequenceInCondition, expression, errorPosition));
        }

        /// <summary>
        ///  Verifies that '$', '@', and '%' inside single quotes are literal text unless followed by '(', and that
        ///  escape sequences inside single quotes are accepted, whether or not they're complete.
        /// </summary>
        [Theory]
        [InlineData("$(x) == '50$'")]
        [InlineData("$(x) == '50@'")]
        [InlineData("$(x) == '50%'")]
        [InlineData("$(x) == '50$x'")]
        [InlineData("$(x) == '50@x'")]
        [InlineData("$(x) == '50%2'")]
        [InlineData("$(x) == '50%25'")]
        [InlineData("$(x) == '50%24x'")]
        [InlineData("$(x) == '50%40x'")]
        public void QuotedSigilsAndEscapeSequencesAreAllowed(string expression)
        {
            Scanner scanner = new(expression, ParserOptions.AllowAll);
            AdvanceToScannerError(scanner);

            scanner.HasError.ShouldBeFalse();
        }

        /// <summary>
        ///  Verifies that disallowed item metadata references report the 1-based position of the metadata name.
        /// </summary>
        [Theory]
        [InlineData("%(Foo) == ''", ResourceNames.CustomMetadataNotAllowedInThisConditional, "MSB4191", 3, "Foo")]
        [InlineData("'%(Foo)' == ''", ResourceNames.CustomMetadataNotAllowedInThisConditional, "MSB4191", 4, "Foo")]
        [InlineData("%(a.b) == ''", ResourceNames.CustomMetadataNotAllowedInThisConditional, "MSB4191", 5, "b")]
        [InlineData("%(Filename) == ''", ResourceNames.BuiltInMetadataNotAllowedInThisConditional, "MSB4190", 3, "Filename")]
        [InlineData("'%(a.Filename)' == ''", ResourceNames.BuiltInMetadataNotAllowedInThisConditional, "MSB4190", 6, "Filename")]
        [InlineData("'%(x", ResourceNames.CustomMetadataNotAllowedInThisConditional, "MSB4191", 4, "x")]
        public void ItemMetadataNotAllowed(string expression, string resourceName, string errorCode, int errorPosition, string metadataName)
        {
            Scanner scanner = new(expression, ParserOptions.AllowProperties);
            AdvanceToScannerError(scanner);

            scanner.HasError.ShouldBeTrue();
            scanner.ErrorResource.ShouldBe(resourceName);
            scanner.ErrorPosition.ShouldBe(errorPosition);
            scanner.ErrorDetail.ShouldBe(metadataName);

            InvalidProjectFileException exception = Should.Throw<InvalidProjectFileException>(
                () => new Parser().Parse(expression, ParserOptions.AllowProperties, _elementLocation));
            exception.ErrorCode.ShouldBe(errorCode);
            exception.Message.ShouldContain(ResourceUtilities.FormatResourceStringStripCodeAndKeyword(
                resourceName, expression, errorPosition, metadataName));
        }

        /// <summary>
        /// Tests the space not next to end so no errors case
        /// </summary>
        [Theory]
        [InlineData("$(x.StartsWith( 'y' ))")]
        [InlineData("$(x.StartsWith ('y'))")]
        [InlineData("$( x.StartsWith( $(SpacelessProperty) ) )")]
        [InlineData("$( x.StartsWith( $(_SpacelessProperty) ) )")]
        [InlineData("$(x.StartsWith('Foo', StringComparison.InvariantCultureIgnoreCase))")]
        public void SpaceInMiddleOfProperty(string pattern)
        {
            Scanner scanner = new Scanner(pattern, ParserOptions.AllowProperties);
            AdvanceToScannerError(scanner);
            scanner.HasError.ShouldBeFalse();
        }

        /// <summary>
        /// Tests the special errors for "@(" and "@x" and similar cases.
        /// </summary>
        [Theory]
        [InlineData("@", ResourceNames.IllFormedItemListOpenParenthesisInCondition, "MSB4107", 1)]
        [InlineData("@(", ResourceNames.IllFormedItemListCloseParenthesisInCondition, "MSB4106", 1)]
        [InlineData("@x", ResourceNames.IllFormedItemListOpenParenthesisInCondition, "MSB4107", 1)]
        [InlineData(" @x", ResourceNames.IllFormedItemListOpenParenthesisInCondition, "MSB4107", 2)]
        [InlineData("@(x", ResourceNames.IllFormedItemListCloseParenthesisInCondition, "MSB4106", 1)]
        [InlineData(" @(x", ResourceNames.IllFormedItemListCloseParenthesisInCondition, "MSB4106", 2)]
        [InlineData("@(x->'%(y)", ResourceNames.IllFormedItemListQuoteInCondition, "MSB4108", 1)]
        [InlineData("@(x->'%(y)', 'x", ResourceNames.IllFormedItemListQuoteInCondition, "MSB4108", 1)]
        [InlineData("@(x->'%(y)', 'x'", ResourceNames.IllFormedItemListCloseParenthesisInCondition, "MSB4106", 1)]
        public void IllFormedItemList(string expression, string resourceName, string errorCode, int errorPosition)
        {
            Scanner scanner = new(expression, ParserOptions.AllowAll);
            AdvanceToScannerError(scanner);

            scanner.HasError.ShouldBeTrue();
            scanner.ErrorResource.ShouldBe(resourceName);
            scanner.ErrorPosition.ShouldBe(errorPosition);
            scanner.ErrorDetail.ShouldBeNull();

            InvalidProjectFileException exception = Should.Throw<InvalidProjectFileException>(
                () => new Parser().Parse(expression, ParserOptions.AllowAll, _elementLocation));
            exception.ErrorCode.ShouldBe(errorCode);
            exception.Message.ShouldContain(ResourceUtilities.FormatResourceStringStripCodeAndKeyword(
                resourceName, expression, errorPosition));
        }

        /// <summary>
        /// Tests the special error for unterminated quotes.
        /// Note, scanner only understands single quotes.
        /// </summary>
        [Fact]
        public void IllFormedQuotedString()
        {
            Scanner scanner = new Scanner("false or 'abc", ParserOptions.AllowAll);
            AdvanceToScannerError(scanner);
            scanner.ErrorResource.ShouldBe(ResourceNames.IllFormedQuotedStringInCondition);
            scanner.ErrorPosition.ShouldBe(10);
            Assert.Null(scanner.ErrorDetail);

            scanner = new Scanner("\'", ParserOptions.AllowAll);
            AdvanceToScannerError(scanner);
            scanner.ErrorResource.ShouldBe(ResourceNames.IllFormedQuotedStringInCondition);
            scanner.ErrorPosition.ShouldBe(1);
            Assert.Null(scanner.ErrorDetail);
        }

        /// <summary>
        /// </summary>
        [Fact]
        public void NumericSingleTokenTests()
        {
            string expression = "1234";
            Scanner scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.Numeric));
            Assert.Equal("1234", scanner.CurrentToken.GetText(expression));

            expression = "-1234";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.Numeric));
            Assert.Equal("-1234", scanner.CurrentToken.GetText(expression));

            expression = "+1234";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.Numeric));
            Assert.Equal("+1234", scanner.CurrentToken.GetText(expression));

            expression = "1234.1234";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.Numeric));
            Assert.Equal("1234.1234", scanner.CurrentToken.GetText(expression));

            expression = ".1234";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.Numeric));
            Assert.Equal(".1234", scanner.CurrentToken.GetText(expression));

            expression = "1234.";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.Numeric));
            Assert.Equal("1234.", scanner.CurrentToken.GetText(expression));
            expression = "0x1234";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.Numeric));
            Assert.Equal("0x1234", scanner.CurrentToken.GetText(expression));
            expression = "0X1234abcd";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.Numeric));
            Assert.Equal("0X1234abcd", scanner.CurrentToken.GetText(expression));
            expression = "0x1234ABCD";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.Numeric));
            Assert.Equal("0x1234ABCD", scanner.CurrentToken.GetText(expression));
        }

        /// <summary>
        ///  Verifies where a numeric token ends, including malformed numbers that are only rejected later, when the value is converted.
        /// </summary>
        [Theory]
        [InlineData("1.2.3", "1.2.3", (int)TokenKind.EndOfInput, null)]
        [InlineData("1..2", "1..2", (int)TokenKind.EndOfInput, null)]
        [InlineData("1..", "1..", (int)TokenKind.EndOfInput, null)]
        [InlineData("..5", "..5", (int)TokenKind.EndOfInput, null)]
        [InlineData(".", ".", (int)TokenKind.EndOfInput, null)]
        [InlineData("...", "...", (int)TokenKind.EndOfInput, null)]
        [InlineData("-1.2.3", "-1.2.3", (int)TokenKind.EndOfInput, null)]
        [InlineData("+.5", "+.5", (int)TokenKind.EndOfInput, null)]
        [InlineData("-", "-", (int)TokenKind.EndOfInput, null)]
        [InlineData("+-1", "+", (int)TokenKind.Numeric, "-1")]
        [InlineData("1.2-3", "1.2", (int)TokenKind.Numeric, "-3")]
        [InlineData("1.2a", "1.2", (int)TokenKind.String, "a")]
        [InlineData("1.2 == 3", "1.2", (int)TokenKind.EqualTo, null)]
        [InlineData("\u0661\u0662.\u0663", "\u0661\u0662.\u0663", (int)TokenKind.EndOfInput, null)]
        [InlineData("0x", "0", (int)TokenKind.String, "x")]
        [InlineData("0xG", "0x", (int)TokenKind.String, "G")]
        [InlineData("0x1.2", "0x1", (int)TokenKind.Numeric, ".2")]
        public void NumericTokenBoundaries(string expression, string expectedNumber, int expectedNextType, string expectedNextString)
        {
            Scanner scanner = new(expression, ParserOptions.AllowAll);

            scanner.Advance().ShouldBeTrue();
            scanner.IsNext(TokenKind.Numeric).ShouldBeTrue();
            scanner.CurrentToken.GetText(expression).ShouldBe(expectedNumber);

            scanner.Advance().ShouldBeTrue();
            scanner.IsNext((TokenKind)expectedNextType).ShouldBeTrue();

            if (expectedNextString is not null)
            {
                scanner.CurrentToken.GetText(expression).ShouldBe(expectedNextString);
            }
        }

        /// <summary>
        /// </summary>
        [Fact]
        public void PropsStringsAndBooleanSingleTokenTests()
        {
            Scanner scanner = new Scanner("$(foo)", ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.Property));
            scanner = new Scanner("@(foo)", ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.ItemList));
            string expression = "abcde";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.String));
            Assert.Equal("abcde", scanner.CurrentToken.GetText(expression));

            expression = "'abc-efg'";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.String));
            Assert.Equal("abc-efg", scanner.CurrentToken.GetText(expression));

            expression = "and";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.And));
            Assert.Equal("and", scanner.CurrentToken.GetText(expression));
            expression = "or";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.Or));
            Assert.Equal("or", scanner.CurrentToken.GetText(expression));
            expression = "AnD";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.And));
            Assert.Equal("AnD", scanner.CurrentToken.GetText(expression));
            expression = "Or";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.Or));
            Assert.Equal("Or", scanner.CurrentToken.GetText(expression));
        }

        /// <summary>
        /// </summary>
        [Fact]
        public void SimpleSingleTokenTests()
        {
            Scanner scanner = new Scanner("(", ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.LeftParenthesis));
            scanner = new Scanner(")", ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.RightParenthesis));
            scanner = new Scanner(",", ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.Comma));
            scanner = new Scanner("==", ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.EqualTo));
            scanner = new Scanner("!=", ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.NotEqualTo));
            scanner = new Scanner("<", ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.LessThan));
            scanner = new Scanner(">", ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.GreaterThan));
            scanner = new Scanner("<=", ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.LessThanOrEqualTo));
            scanner = new Scanner(">=", ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.GreaterThanOrEqualTo));
            scanner = new Scanner("!", ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.Not));
        }


        /// <summary>
        /// </summary>
        [Fact]
        public void StringEdgeTests()
        {
            Scanner scanner = new Scanner("@(Foo, ' ')", ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.ItemList));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.EndOfInput));

            scanner = new Scanner("'@(Foo, ' ')'", ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.ExpandableString));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.EndOfInput));

            scanner = new Scanner("'%40(( '", ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.ExpandableString));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.EndOfInput));

            scanner = new Scanner("'@(Complex_ItemType-123, ';')' == ''", ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.ExpandableString));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.EqualTo));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.String));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.EndOfInput));
        }

        /// <summary>
        /// </summary>
        [Fact]
        public void FunctionTests()
        {
            string expression = "Foo()";
            Scanner scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Function));
            Assert.Equal("Foo", scanner.CurrentToken.GetText(expression));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.LeftParenthesis));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.RightParenthesis));

            expression = "Foo( 1 )";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Function));
            Assert.Equal("Foo", scanner.CurrentToken.GetText(expression));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.LeftParenthesis));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Numeric));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.RightParenthesis));

            expression = "Foo( $(Property) )";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Function));
            Assert.Equal("Foo", scanner.CurrentToken.GetText(expression));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.LeftParenthesis));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Property));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.RightParenthesis));

            expression = "Foo( @(ItemList) )";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Function));
            Assert.Equal("Foo", scanner.CurrentToken.GetText(expression));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.LeftParenthesis));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.ItemList));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.RightParenthesis));

            expression = "Foo( simplestring )";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Function));
            Assert.Equal("Foo", scanner.CurrentToken.GetText(expression));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.LeftParenthesis));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.String));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.RightParenthesis));

            expression = "Foo( 'Not a Simple String' )";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Function));
            Assert.Equal("Foo", scanner.CurrentToken.GetText(expression));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.LeftParenthesis));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.String));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.RightParenthesis));

            expression = "Foo( 'Not a Simple String', 1234 )";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Function));
            Assert.Equal("Foo", scanner.CurrentToken.GetText(expression));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.LeftParenthesis));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.String));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Comma));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Numeric));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.RightParenthesis));

            expression = "Foo( $(Property), 'Not a Simple String', 1234 )";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Function));
            Assert.Equal("Foo", scanner.CurrentToken.GetText(expression));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.LeftParenthesis));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Property));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Comma));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.String));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Comma));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Numeric));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.RightParenthesis));

            expression = "Foo( @(ItemList), $(Property), simplestring, 'Not a Simple String', 1234 )";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Function));
            Assert.Equal("Foo", scanner.CurrentToken.GetText(expression));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.LeftParenthesis));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.ItemList));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Comma));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Property));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Comma));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.String));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Comma));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.String));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Comma));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Numeric));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.RightParenthesis));
        }

        [Fact]
        public void KnownFunctionNameTokens()
        {
            // Exists and HasTrailingSlash are matched without regard to case, and keep the name as written.
            AssertFirstToken("Exists('a')", TokenKind.Exists, "Exists");
            AssertFirstToken("EXISTS ('a')", TokenKind.Exists, "EXISTS");
            AssertFirstToken("HasTrailingSlash('a')", TokenKind.HasTrailingSlash, "HasTrailingSlash");
            AssertFirstToken("hastrailingslash ('a')", TokenKind.HasTrailingSlash, "hastrailingslash");

            // Other names followed by '(' are Function tokens with the name as written.
            AssertFirstToken("ExistsX('a')", TokenKind.Function, "ExistsX");

            // Without '(', a function name is just a simple string.
            Scanner scanner = new("Exists", ParserOptions.AllowAll);
            scanner.Advance().ShouldBeTrue();
            scanner.CurrentToken.Kind.ShouldBe(TokenKind.String);

            static void AssertFirstToken(string expression, TokenKind expectedKind, string expectedText)
            {
                Scanner scanner = new(expression, ParserOptions.AllowAll);
                scanner.Advance().ShouldBeTrue();
                scanner.CurrentToken.Kind.ShouldBe(expectedKind);
                scanner.CurrentToken.GetText(expression).ShouldBe(expectedText);
            }
        }

        [Theory]
        [InlineData("true", true)]
        [InlineData("True", true)]
        [InlineData("TRUE", true)]
        [InlineData("on", true)]
        [InlineData("On", true)]
        [InlineData("yes", true)]
        [InlineData("YES", true)]
        [InlineData("false", false)]
        [InlineData("False", false)]
        [InlineData("off", false)]
        [InlineData("OFF", false)]
        [InlineData("no", false)]
        [InlineData("No", false)]
        public void BooleanKeywordTokens(string expression, bool isTruthy)
        {
            Scanner scanner = new(expression, ParserOptions.AllowAll);
            scanner.Advance().ShouldBeTrue();

            // The token keeps the keyword as written.
            scanner.CurrentToken.Kind.ShouldBe(isTruthy ? TokenKind.Truthy : TokenKind.Falsy);
            scanner.CurrentToken.GetText(expression).ShouldBe(expression);
        }

        [Theory]
        [InlineData("truex")]
        [InlineData("tru")]
        [InlineData("o")]
        [InlineData("onn")]
        [InlineData("yess")]
        [InlineData("nope")]
        public void NonBooleanKeywordStringTokens(string expression)
        {
            Scanner scanner = new(expression, ParserOptions.AllowAll);
            scanner.Advance().ShouldBeTrue();

            scanner.CurrentToken.Kind.ShouldBe(TokenKind.String);
        }

        [Theory]
        [InlineData("'true'", "true", true)]
        [InlineData("'True'", "True", true)]
        [InlineData("'ON'", "ON", true)]
        [InlineData("'yes'", "yes", true)]
        [InlineData("'!false'", "!false", true)]
        [InlineData("'!Off'", "!Off", true)]
        [InlineData("'!no'", "!no", true)]
        [InlineData("'false'", "false", false)]
        [InlineData("'False'", "False", false)]
        [InlineData("'off'", "off", false)]
        [InlineData("'No'", "No", false)]
        [InlineData("'!true'", "!true", false)]
        [InlineData("'!ON'", "!ON", false)]
        [InlineData("'!yes'", "!yes", false)]
        public void QuotedBooleanTokens(string expression, string expectedText, bool isTruthy)
        {
            Scanner scanner = new(expression, ParserOptions.AllowAll);
            scanner.Advance().ShouldBeTrue();

            // The token keeps the text as written, without the quotes.
            scanner.CurrentToken.Kind.ShouldBe(isTruthy ? TokenKind.Truthy : TokenKind.Falsy);
            scanner.CurrentToken.GetText(expression).ShouldBe(expectedText);
        }

        [Theory]
        [InlineData("''")]
        [InlineData("'!'")]
        [InlineData("'!!true'")]
        [InlineData("' true'")]
        [InlineData("'true '")]
        [InlineData("'truex'")]
        [InlineData("'!nope'")]
        [InlineData("'true;false'")]
        public void QuotedNonBooleanStringTokens(string expression)
        {
            Scanner scanner = new(expression, ParserOptions.AllowAll);
            scanner.Advance().ShouldBeTrue();

            scanner.CurrentToken.Kind.ShouldBe(TokenKind.String);
        }

        [Fact]
        public void QuotedBooleanThatNeedsExpansionIsExpandableString()
        {
            // "%74" is an escaped 't', so this is "true" only after expansion. The scanner leaves it to evaluation.
            Scanner scanner = new("'%74rue'", ParserOptions.AllowAll);
            scanner.Advance().ShouldBeTrue();

            scanner.CurrentToken.Kind.ShouldBe(TokenKind.ExpandableString);
        }

        [Theory]
        [InlineData("true", true)]
        [InlineData("True", true)]
        [InlineData("TRUE", true)]
        [InlineData("on", true)]
        [InlineData("yes", true)]
        [InlineData("YeS", true)]
        [InlineData("!false", true)]
        [InlineData("!Off", true)]
        [InlineData("!no", true)]
        [InlineData("false", false)]
        [InlineData("False", false)]
        [InlineData("off", false)]
        [InlineData("OFF", false)]
        [InlineData("no", false)]
        [InlineData("!true", false)]
        [InlineData("!ON", false)]
        [InlineData("!yes", false)]
        public void TryParseBooleanAcceptsBooleanStrings(string text, bool expected)
        {
            Scanner.TryParseBoolean(text, out bool value).ShouldBeTrue();
            value.ShouldBe(expected);
        }

        [Theory]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData("!")]
        [InlineData("!!true")]
        [InlineData("! true")]
        [InlineData(" true")]
        [InlineData("true ")]
        [InlineData("tru")]
        [InlineData("truex")]
        [InlineData("onn")]
        [InlineData("!nope")]
        [InlineData("1")]
        [InlineData("0")]
        [InlineData("tru\u0435")]
        public void TryParseBooleanRejectsOtherStrings(string text)
        {
            Scanner.TryParseBoolean(text, out bool value).ShouldBeFalse();
            value.ShouldBeFalse();
        }

        [Fact]
        public void BooleanKeywordFollowedByParenthesisIsFunction()
        {
            string expression = "true('a')";
            Scanner scanner = new(expression, ParserOptions.AllowAll);
            scanner.Advance().ShouldBeTrue();

            scanner.CurrentToken.Kind.ShouldBe(TokenKind.Function);
            scanner.CurrentToken.GetText(expression).ShouldBe("true");
        }

        /// <summary>
        /// </summary>
        [Fact]
        public void ComplexTests1()
        {
            string expression = "'String with a $(Property) inside'";
            Scanner scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.ExpandableString));
            Assert.Equal("String with a $(Property) inside", scanner.CurrentToken.GetText(expression));

            scanner = new Scanner("'String with an embedded \\' in it'", ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.String));
            // Assert.AreEqual(String.Compare("String with an embedded ' in it", scanner.CurrentToken.Text), 0);

            expression = "'String with a $(Property) inside'";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.ExpandableString));
            Assert.Equal("String with a $(Property) inside", scanner.CurrentToken.GetText(expression));

            expression = "@(list, ' ')";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.ItemList));
            Assert.Equal("@(list, ' ')", scanner.CurrentToken.GetText(expression));

            expression = "@(files->'%(Filename)')";
            scanner = new Scanner(expression, ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.ItemList));
            Assert.Equal("@(files->'%(Filename)')", scanner.CurrentToken.GetText(expression));
        }

        /// <summary>
        /// </summary>
        [Fact]
        public void ComplexTests2()
        {
            Scanner scanner = new Scanner("1234", ParserOptions.AllowAll);
            Assert.True(scanner.Advance());

            scanner = new Scanner("'abc-efg'==$(foo)", ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.String));
            scanner.Advance();
            Assert.True(scanner.IsNext(TokenKind.EqualTo));
            scanner.Advance();
            Assert.True(scanner.IsNext(TokenKind.Property));
            scanner.Advance();
            Assert.True(scanner.IsNext(TokenKind.EndOfInput));

            scanner = new Scanner("$(debug)!=true", ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.Property));
            scanner.Advance();
            Assert.True(scanner.IsNext(TokenKind.NotEqualTo));
            scanner.Advance();
            Assert.True(scanner.IsNext(TokenKind.Truthy));
            scanner.Advance();
            Assert.True(scanner.IsNext(TokenKind.EndOfInput));

            scanner = new Scanner("$(VERSION)<5", ParserOptions.AllowAll);
            Assert.True(scanner.Advance());
            Assert.True(scanner.IsNext(TokenKind.Property));
            scanner.Advance();
            Assert.True(scanner.IsNext(TokenKind.LessThan));
            scanner.Advance();
            Assert.True(scanner.IsNext(TokenKind.Numeric));
            scanner.Advance();
            Assert.True(scanner.IsNext(TokenKind.EndOfInput));
        }

        /// <summary>
        /// Tests all tokens with no whitespace and whitespace.
        /// </summary>
        [Fact]
        public void WhitespaceTests()
        {
            Scanner scanner;
            Console.WriteLine("here");
            scanner = new Scanner("$(DEBUG) and $(FOO)", ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Property));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.And));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Property));

            scanner = new Scanner("1234$(DEBUG)0xabcd@(foo)asdf<>'foo'<=false>=true==1234!=", ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Numeric));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Property));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Numeric));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.ItemList));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.String));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.LessThan));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.GreaterThan));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.String));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.LessThanOrEqualTo));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Falsy));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.GreaterThanOrEqualTo));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Truthy));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.EqualTo));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Numeric));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.NotEqualTo));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.EndOfInput));

            scanner = new Scanner("   1234    $(DEBUG)    0xabcd  \n@(foo)    \nasdf  \n<     \n>     \n'foo'  \n<=    \nfalse     \n>=    \ntrue  \n== \n 1234    \n!=     ", ParserOptions.AllowAll);
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Numeric));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Property));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Numeric));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.ItemList));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.String));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.LessThan));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.GreaterThan));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.String));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.LessThanOrEqualTo));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Falsy));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.GreaterThanOrEqualTo));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Truthy));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.EqualTo));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.Numeric));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.NotEqualTo));
            Assert.True(scanner.Advance() && scanner.IsNext(TokenKind.EndOfInput));
        }

        /// <summary>
        /// Tests the parsing of item lists.
        /// </summary>
        [Fact]
        public void ItemListTests()
        {
            Scanner scanner = new Scanner("@(foo)", ParserOptions.AllowProperties);
            Assert.False(scanner.Advance());
            scanner.ErrorResource.ShouldBe(ResourceNames.ItemListNotAllowedInThisConditional);
            scanner.ErrorPosition.ShouldBe(1);

            scanner = new Scanner("1234 '@(foo)'", ParserOptions.AllowProperties);
            Assert.True(scanner.Advance());
            Assert.False(scanner.Advance());
            scanner.ErrorResource.ShouldBe(ResourceNames.ItemListNotAllowedInThisConditional);
            scanner.ErrorPosition.ShouldBe(7);

            scanner = new Scanner("'1234 @(foo)'", ParserOptions.AllowProperties);
            Assert.False(scanner.Advance());
            scanner.ErrorResource.ShouldBe(ResourceNames.ItemListNotAllowedInThisConditional);
            scanner.ErrorPosition.ShouldBe(7);
        }

        /// <summary>
        /// Tests that shouldn't work.
        /// </summary>
        [Fact]
        public void NegativeTests()
        {
            Scanner scanner = new Scanner("'$(DEBUG) == true", ParserOptions.AllowAll);
            Assert.False(scanner.Advance());
        }
    }
}
