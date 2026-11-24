// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Shared;
using Shouldly;
using Xunit;

namespace Microsoft.Build.UnitTests;

public class ScannerTest
{
    [Theory]
    [InlineData("1234=5678", 6)]
    [InlineData(" \"foo", 2)]
    [InlineData(" @(foo", 2)]
    [InlineData(" @(", 2)]
    [InlineData(" $", 2)]
    [InlineData(" $(foo", 2)]
    [InlineData(" $(", 2)]
    [InlineData("$( x )", 4)]
    [InlineData("$(A$( x ))", 7)]
    [InlineData("'%24%28x' == '%24(x''", 21)]
    public void ReportsErrorPosition(string expression, int expectedPosition)
        => AssertErrorPosition(expression, ParserOptions.AllowAll, expectedPosition);

    [Theory]
    [InlineData(" @(foo)", 2)]
    [InlineData(" '@(foo)'", 3)]
    public void ReportsPositionOfDisallowedItemLists(string expression, int expectedPosition)
        => AssertErrorPosition(expression, ParserOptions.AllowProperties, expectedPosition);

    [Theory]
    [InlineData("true false", new[] { 1, 6, 11 })]
    [InlineData("  true == false  ", new[] { 3, 8, 11, 18 })]
    public void ReportsTokenPositions(string expression, int[] expectedPositions)
    {
        Scanner scanner = new(expression, ParserOptions.AllowAll);
        foreach (int expectedPosition in expectedPositions)
        {
            scanner.Advance().ShouldBeTrue();
            scanner.GetErrorPosition().ShouldBe(expectedPosition);
        }

        scanner.IsNext(TokenKind.EndOfInput).ShouldBeTrue();
        scanner.Advance().ShouldBeTrue();
        scanner.GetErrorPosition().ShouldBe(expectedPositions[^1]);
    }

    [Fact]
    public void ScansNumericTokenWithMultipleDots()
    {
        Scanner scanner = new("1==1.1.", ParserOptions.AllowAll);
        AssertNextToken(scanner, TokenKind.Number);
        AssertNextToken(scanner, TokenKind.EqualTo);
        AssertNextToken(scanner, TokenKind.Number);
        scanner.IsNextString().ShouldBe("1.1.");
        AssertNextToken(scanner, TokenKind.EndOfInput);
    }

    [Fact]
    public void ReportsSingleEqualsError()
    {
        Scanner scanner = ScanToError("a=b", ParserOptions.AllowProperties);
        scanner.GetErrorResource().ShouldBe("IllFormedEqualsInCondition");
        scanner.UnexpectedlyFound.ShouldBe("b");
        scanner.GetErrorPosition().ShouldBe(3);
    }

    [Theory]
    [InlineData("$", "IllFormedPropertyCloseParenthesisInCondition")]
    [InlineData("$(", "IllFormedPropertyCloseParenthesisInCondition")]
    [InlineData("$x", "IllFormedPropertyOpenParenthesisInCondition")]
    [InlineData("$(x )", "IllFormedPropertySpaceInCondition")]
    [InlineData("$( x)", "IllFormedPropertySpaceInCondition")]
    [InlineData("$([MSBuild]::DoSomething($(space ))", "IllFormedPropertySpaceInCondition")]
    [InlineData("$([MSBuild]::DoSomething($(_space ))", "IllFormedPropertySpaceInCondition")]
    public void ReportsMalformedProperty(string expression, string expectedResource)
    {
        Scanner scanner = ScanToError(expression, ParserOptions.AllowProperties);
        scanner.GetErrorResource().ShouldBe(expectedResource);
    }

    [Theory]
    [InlineData("$(x.StartsWith( 'y' ))")]
    [InlineData("$(x.StartsWith ('y'))")]
    [InlineData("$( x.StartsWith( $(SpacelessProperty) ) )")]
    [InlineData("$( x.StartsWith( $(_SpacelessProperty) ) )")]
    [InlineData("$(x.StartsWith('Foo', StringComparison.InvariantCultureIgnoreCase))")]
    public void AllowsWhitespaceInPropertyFunctions(string expression)
    {
        Scanner scanner = new(expression, ParserOptions.AllowProperties);
        AssertNextToken(scanner, TokenKind.Property);
        AssertNextToken(scanner, TokenKind.EndOfInput);
    }

    [Theory]
    [InlineData("%x", 1, "x")]
    [InlineData("%(x )", 3, " ")]
    [InlineData("%(x", 1, null)]
    public void ReportsMalformedMetadata(string expression, int expectedPosition, string? expectedFormatArg)
    {
        Scanner scanner = new(expression, ParserOptions.AllowAll);
        scanner.Advance().ShouldBeFalse();
        scanner._errorState.ShouldBeTrue();
        scanner.GetErrorResource().ShouldBe("UnexpectedCharacterInCondition");
        scanner.GetErrorPosition().ShouldBe(expectedPosition);
        scanner.UnexpectedlyFound.ShouldBe(expectedFormatArg ?? ResourceUtilities.GetResourceString("EndOfInputTokenName"));
    }

    [Theory]
    [InlineData("@", "IllFormedItemListCloseParenthesisInCondition")]
    [InlineData("@(", "IllFormedItemListCloseParenthesisInCondition")]
    [InlineData("@x", "IllFormedItemListOpenParenthesisInCondition")]
    [InlineData("@(x", "IllFormedItemListCloseParenthesisInCondition")]
    [InlineData("@(x,'", "IllFormedItemListQuoteInCondition")]
    [InlineData("@(x->'%(y)", "IllFormedItemListQuoteInCondition")]
    [InlineData("@(x->'%(y)', 'x", "IllFormedItemListQuoteInCondition")]
    [InlineData("@(x->'%(y)', 'x'", "IllFormedItemListCloseParenthesisInCondition")]
    public void ReportsMalformedItemList(string expression, string expectedResource)
    {
        Scanner scanner = ScanToError(expression);
        scanner.GetErrorResource().ShouldBe(expectedResource);
        scanner.GetErrorPosition().ShouldBe(1);
        scanner.UnexpectedlyFound.ShouldBeNull();
    }

    [Theory]
    [InlineData("false or 'abc")]
    [InlineData("'")]
    [InlineData("'$(DEBUG) == true")]
    public void ReportsUnterminatedQuotedString(string expression)
    {
        Scanner scanner = ScanToError(expression);
        scanner.GetErrorResource().ShouldBe("IllFormedQuotedStringInCondition");
        scanner.UnexpectedlyFound.ShouldBeNull();
    }

    [Theory]
    [InlineData("'@(foo", 1)]
    [InlineData("'@(foo'", 1)]
    [InlineData("'@(x,'", 1)]
    [InlineData("true and 'prefix @(foo", 10)]
    [InlineData("true and 'prefix @(foo->'text", 10)]
    public void ReportsQuotedStringErrorForMalformedEmbeddedItemList(string expression, int expectedPosition)
    {
        Scanner scanner = ScanToError(expression);
        scanner.GetErrorResource().ShouldBe("IllFormedQuotedStringInCondition");
        scanner.GetErrorPosition().ShouldBe(expectedPosition);
        scanner.UnexpectedlyFound.ShouldBeNull();
    }

    [Theory]
    [InlineData("1234")]
    [InlineData("-1234")]
    [InlineData("+1234")]
    [InlineData("1234.1234")]
    [InlineData(".1234")]
    [InlineData("1234.")]
    [InlineData("0x1234")]
    [InlineData("0X1234abcd")]
    [InlineData("0x1234ABCD")]
    [InlineData("1..2")]
    [InlineData("..")]
    [InlineData("-..1")]
    [InlineData("+")]
    [InlineData("-")]
    [InlineData(".")]
    [InlineData("+.")]
    [InlineData("-.")]
    [InlineData("\u0661.\u0662")]
    public void ScansNumericTokens(string expression)
    {
        Scanner scanner = new(expression, ParserOptions.AllowAll);
        AssertNextToken(scanner, TokenKind.Number);
        scanner.IsNextString().ShouldBe(expression);
        AssertNextToken(scanner, TokenKind.EndOfInput);
    }

    [Theory]
    [InlineData("0x", "0", (int)TokenKind.String, "x")]
    [InlineData("0x ", "0x", (int)TokenKind.EndOfInput, "")]
    [InlineData("0xG", "0x", (int)TokenKind.String, "G")]
    [InlineData("0XG", "0X", (int)TokenKind.String, "G")]
    [InlineData("0x.", "0x", (int)TokenKind.Number, ".")]
    [InlineData("-0xF", "-0", (int)TokenKind.String, "xF")]
    [InlineData("+0xF", "+0", (int)TokenKind.String, "xF")]
    public void ScansMalformedNumericTokenBoundaries(string expression, string expectedNumber, int nextKind, string expectedNextText)
    {
        Scanner scanner = new(expression, ParserOptions.AllowAll);
        AssertNextToken(scanner, TokenKind.Number);
        scanner.IsNextString().ShouldBe(expectedNumber);
        AssertNextToken(scanner, (TokenKind)nextKind);
        scanner.IsNextString().ShouldBe(expectedNextText);
        AssertNextToken(scanner, TokenKind.EndOfInput);
    }

    [Theory]
    [InlineData("$(foo)", (int)TokenKind.Property)]
    [InlineData("@(foo)", (int)TokenKind.ItemList)]
    [InlineData("(", (int)TokenKind.LeftParenthesis)]
    [InlineData(")", (int)TokenKind.RightParenthesis)]
    [InlineData(",", (int)TokenKind.Comma)]
    [InlineData("==", (int)TokenKind.EqualTo)]
    [InlineData("!=", (int)TokenKind.NotEqualTo)]
    [InlineData("<", (int)TokenKind.LessThan)]
    [InlineData(">", (int)TokenKind.GreaterThan)]
    [InlineData("<=", (int)TokenKind.LessThanOrEqualTo)]
    [InlineData(">=", (int)TokenKind.GreaterThanOrEqualTo)]
    [InlineData("!", (int)TokenKind.Not)]
    [InlineData("'String with an embedded \\' in it'", (int)TokenKind.String)]
    public void ScansFirstToken(string expression, int expectedType)
        => AssertTokens(expression, (TokenKind)expectedType);

    [Theory]
    [InlineData("abcde", (int)TokenKind.String, "abcde")]
    [InlineData("'abc-efg'", (int)TokenKind.String, "abc-efg")]
    [InlineData("and", (int)TokenKind.And, "and")]
    [InlineData("or", (int)TokenKind.Or, "or")]
    [InlineData("AnD", (int)TokenKind.And, "and")]
    [InlineData("Or", (int)TokenKind.Or, "or")]
    [InlineData("AND", (int)TokenKind.And, "and")]
    [InlineData("ANd", (int)TokenKind.And, "and")]
    [InlineData("And", (int)TokenKind.And, "and")]
    [InlineData("aND", (int)TokenKind.And, "and")]
    [InlineData("aNd", (int)TokenKind.And, "and")]
    [InlineData("anD", (int)TokenKind.And, "and")]
    [InlineData("OR", (int)TokenKind.Or, "or")]
    [InlineData("oR", (int)TokenKind.Or, "or")]
    [InlineData("a", (int)TokenKind.String, "a")]
    [InlineData("o", (int)TokenKind.String, "o")]
    [InlineData("an", (int)TokenKind.String, "an")]
    [InlineData("any", (int)TokenKind.String, "any")]
    [InlineData("on", (int)TokenKind.String, "on")]
    [InlineData("android", (int)TokenKind.String, "android")]
    [InlineData("orange", (int)TokenKind.String, "orange")]
    [InlineData("and1", (int)TokenKind.String, "and1")]
    [InlineData("or2", (int)TokenKind.String, "or2")]
    [InlineData("'String with a $(Property) inside'", (int)TokenKind.String, "String with a $(Property) inside")]
    [InlineData("%(name)", (int)TokenKind.ItemMetadata, "%(name)")]
    [InlineData("@(list, ' ')", (int)TokenKind.ItemList, "@(list, ' ')")]
    [InlineData("@(files->'%(Filename)')", (int)TokenKind.ItemList, "@(files->'%(Filename)')")]
    [InlineData("@(files->'')", (int)TokenKind.ItemList, "@(files->'')")]
    [InlineData("@(files->'text)))(((')", (int)TokenKind.ItemList, "@(files->'text)))(((')")]
    [InlineData("@(files->'first''second')", (int)TokenKind.ItemList, "@(files->'first''second')")]
    public void ScansTokenValues(string expression, int expectedKind, string expectedValue)
    {
        Scanner scanner = new(expression, ParserOptions.AllowAll);
        AssertNextToken(scanner, (TokenKind)expectedKind);
        scanner.IsNextString().ShouldBe(expectedValue);
        AssertNextToken(scanner, TokenKind.EndOfInput);
    }

    [Theory]
    [InlineData("@(Foo, ' ')", (int)TokenKind.ItemList)]
    [InlineData("'@(Foo, ' ')'", (int)TokenKind.String)]
    [InlineData("'@(files->'text)))(((')'", (int)TokenKind.String)]
    [InlineData("'%40(( '", (int)TokenKind.String)]
    public void ScansStringEdgeCases(string expression, int expectedKind)
        => AssertTokens(expression, (TokenKind)expectedKind, TokenKind.EndOfInput);

    [Fact]
    public void ScansQuotedItemListInComparison()
        => AssertTokens(
            "'@(Complex_ItemType-123, ';')' == ''",
            TokenKind.String,
            TokenKind.EqualTo,
            TokenKind.String,
            TokenKind.EndOfInput);

    [Theory]
    [InlineData("Foo()", new int[0])]
    [InlineData("Foo( 1 )", new[] { (int)TokenKind.Number })]
    [InlineData("Foo( $(Property) )", new[] { (int)TokenKind.Property })]
    [InlineData("Foo( @(ItemList) )", new[] { (int)TokenKind.ItemList })]
    [InlineData("Foo( simplestring )", new[] { (int)TokenKind.String })]
    [InlineData("Foo( 'Not a Simple String' )", new[] { (int)TokenKind.String })]
    [InlineData(
        "Foo( 'Not a Simple String', 1234 )",
        new[] { (int)TokenKind.String, (int)TokenKind.Comma, (int)TokenKind.Number })]
    [InlineData(
        "Foo( $(Property), 'Not a Simple String', 1234 )",
        new[] { (int)TokenKind.Property, (int)TokenKind.Comma, (int)TokenKind.String, (int)TokenKind.Comma, (int)TokenKind.Number })]
    [InlineData(
        "Foo( @(ItemList), $(Property), simplestring, 'Not a Simple String', 1234 )",
        new[]
        {
            (int)TokenKind.ItemList, (int)TokenKind.Comma, (int)TokenKind.Property, (int)TokenKind.Comma,
            (int)TokenKind.String, (int)TokenKind.Comma, (int)TokenKind.String, (int)TokenKind.Comma, (int)TokenKind.Number,
        })]
    public void ScansFunctionTokens(string expression, int[] argumentKinds)
    {
        Scanner scanner = new(expression, ParserOptions.AllowAll);
        AssertNextToken(scanner, TokenKind.FunctionName);
        scanner.IsNextString().ShouldBe("Foo");
        AssertNextToken(scanner, TokenKind.LeftParenthesis);

        foreach (int argumentType in argumentKinds)
        {
            AssertNextToken(scanner, (TokenKind)argumentType);
        }

        AssertNextToken(scanner, TokenKind.RightParenthesis);
    }

    [Theory]
    [InlineData("'abc-efg'==$(foo)", (int)TokenKind.String, (int)TokenKind.EqualTo, (int)TokenKind.Property)]
    [InlineData("$(debug)!=true", (int)TokenKind.Property, (int)TokenKind.NotEqualTo, (int)TokenKind.String)]
    [InlineData("$(VERSION)<5", (int)TokenKind.Property, (int)TokenKind.LessThan, (int)TokenKind.Number)]
    public void ScansComparisonTokens(string expression, int leftType, int comparisonType, int rightType)
        => AssertTokens(expression, (TokenKind)leftType, (TokenKind)comparisonType, (TokenKind)rightType, TokenKind.EndOfInput);

    [Fact]
    public void ScansWhitespaceSeparatedTokens()
        => AssertTokens("$(DEBUG) and $(FOO)", TokenKind.Property, TokenKind.And, TokenKind.Property);

    [Theory]
    [InlineData("1234$(DEBUG)0xabcd@(foo)asdf<>'foo'<=false>=true==1234!=")]
    [InlineData("   1234    $(DEBUG)    0xabcd  \n@(foo)    \nasdf  \n<     \n>     \n'foo'  \n<=    \nfalse     \n>=    \ntrue  \n== \n 1234    \n!=     ")]
    public void ScansTokensWithAndWithoutWhitespace(string expression)
        => AssertTokens(
            expression,
            TokenKind.Number,
            TokenKind.Property,
            TokenKind.Number,
            TokenKind.ItemList,
            TokenKind.String,
            TokenKind.LessThan,
            TokenKind.GreaterThan,
            TokenKind.String,
            TokenKind.LessThanOrEqualTo,
            TokenKind.String,
            TokenKind.GreaterThanOrEqualTo,
            TokenKind.String,
            TokenKind.EqualTo,
            TokenKind.Number,
            TokenKind.NotEqualTo,
            TokenKind.EndOfInput);

    [Theory]
    [InlineData("@(foo)", 1)]
    [InlineData("'1234 @(foo)'", 2)]
    [InlineData("'prefix @(foo", 2)]
    [InlineData("'prefix @(foo->'text", 2)]
    public void RejectsItemListsWhenDisallowed(string expression, int expectedPosition)
    {
        Scanner scanner = new(expression, ParserOptions.AllowProperties);
        scanner.Advance().ShouldBeFalse();
        scanner.GetErrorResource().ShouldBe("ItemListNotAllowedInThisConditional");
        scanner.GetErrorPosition().ShouldBe(expectedPosition);
        scanner.UnexpectedlyFound.ShouldBeNull();
    }

    [Theory]
    [InlineData("1 %(Filename)", "BuiltInMetadataNotAllowedInThisConditional", 13, "Filename")]
    [InlineData("1 %(Custom)", "CustomMetadataNotAllowedInThisConditional", 11, "Custom")]
    [InlineData("1 'prefix %(Filename)'", "BuiltInMetadataNotAllowedInThisConditional", 10, "Filename")]
    [InlineData("1 'prefix %(Custom)'", "CustomMetadataNotAllowedInThisConditional", 10, "Custom")]
    public void PreservesMetadataRestrictionDiagnostics(
        string expression, string expectedResource, int expectedPosition, string expectedName)
    {
        Scanner scanner = ScanToError(expression, ParserOptions.AllowProperties);
        scanner.GetErrorResource().ShouldBe(expectedResource);
        scanner.GetErrorPosition().ShouldBe(expectedPosition);
        scanner.UnexpectedlyFound.ShouldBe(expectedName);
    }

    [Fact]
    public void RejectsItemListAfterAnotherTokenWhenDisallowed()
    {
        Scanner scanner = new("1234 '@(foo)'", ParserOptions.AllowProperties);
        scanner.Advance().ShouldBeTrue();
        scanner.Advance().ShouldBeFalse();
        scanner.GetErrorResource().ShouldBe("ItemListNotAllowedInThisConditional");
    }

    private static void AssertErrorPosition(string expression, ParserOptions options, int expectedPosition)
    {
        Scanner scanner = ScanToError(expression, options);
        scanner.GetErrorPosition().ShouldBe(expectedPosition);
    }

    private static Scanner ScanToError(string expression, ParserOptions options = ParserOptions.AllowAll)
    {
        Scanner scanner = new(expression, options);
        while (scanner.Advance() && !scanner.IsNext(TokenKind.EndOfInput))
        {
        }

        scanner._errorState.ShouldBeTrue();
        return scanner;
    }

    private static void AssertTokens(string expression, params ReadOnlySpan<TokenKind> expectedKinds)
    {
        Scanner scanner = new(expression, ParserOptions.AllowAll);
        foreach (TokenKind expectedKind in expectedKinds)
        {
            AssertNextToken(scanner, expectedKind);
        }
    }

    private static void AssertNextToken(Scanner scanner, TokenKind expectedKind)
    {
        scanner.Advance().ShouldBeTrue();
        scanner.IsNext(expectedKind).ShouldBeTrue();
    }
}
