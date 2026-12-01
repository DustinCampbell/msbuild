// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Microsoft.Build.BackEnd.Components.Logging;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Exceptions;
using Microsoft.Build.Framework;
using Microsoft.Build.Shared;
using Microsoft.Build.UnitTests.BackEnd;
using Shouldly;
using Xunit;

namespace Microsoft.Build.UnitTests;

public class ParserTest
{
    [Theory]
    [InlineData("$(foo)")]
    [InlineData("$(foo)=='hello'")]
    [InlineData("$(foo)==''")]
    [InlineData("$(debug) and $(buildlab) and $(full)")]
    [InlineData("$(debug) or $(buildlab) or $(full)")]
    [InlineData("$(debug) and $(buildlab) or $(full)")]
    [InlineData("$(full) or $(debug) and $(buildlab)")]
    [InlineData("%(culture)")]
    [InlineData("%(culture)=='french'")]
    [InlineData("'foo_%(culture)'=='foo_french'")]
    [InlineData("true")]
    [InlineData("false")]
    [InlineData("0")]
    [InlineData("0.0 == 0")]
    public void ParsesSimpleConditions(string condition)
        => Parse(condition);

    [Theory]
    [InlineData("$(foo)")]
    [InlineData("($(foo) or $(bar)) and $(baz)")]
    [InlineData("$(foo) <= 5 and $(bar) >= 15")]
    [InlineData("(($(foo) <= 5 and $(bar) >= 15) and $(baz) == simplestring) and 'a more complex string' != $(quux)")]
    [InlineData("(($(foo) or $(bar) == false) and !($(baz) == simplestring))")]
    [InlineData(@"(($(foo) or Exists('c:\foo.txt')) and !(($(baz) == simplestring)))")]
    [InlineData("'CONTAINS%27QUOTE%27' == '$(TestQuote)'")]
    public void ParsesComplexConditions(string condition)
        => Parse(condition);

    [Fact]
    public void ParsesOperatorsWithGrammarPrecedence()
    {
        OrExpressionNode root = Parse("!a == b or c and d").Root.ShouldBeOfType<OrExpressionNode>();
        EqualExpressionNode comparison = root.LeftChild.ShouldBeOfType<EqualExpressionNode>();

        _ = comparison.LeftChild.ShouldBeOfType<NotExpressionNode>();
        _ = root.RightChild.ShouldBeOfType<AndExpressionNode>();
    }

    [Fact]
    public void ParsesBooleanChainsLeftAssociatively()
    {
        OrExpressionNode orNode = Parse("a or b or c").Root.ShouldBeOfType<OrExpressionNode>();
        _ = orNode.LeftChild.ShouldBeOfType<OrExpressionNode>();
        orNode.RightChild.ShouldBeOfType<StringExpressionNode>().GetUnexpandedValue(null).ShouldBe("c");

        AndExpressionNode andNode = Parse("a and b and c").Root.ShouldBeOfType<AndExpressionNode>();
        _ = andNode.LeftChild.ShouldBeOfType<AndExpressionNode>();
        andNode.RightChild.ShouldBeOfType<StringExpressionNode>().GetUnexpandedValue(null).ShouldBe("c");
    }

    [Theory]
    [InlineData("!true")]
    [InlineData("!(true)")]
    [InlineData("!($(foo) <= 5)")]
    [InlineData("!(%(foo) <= 5)")]
    [InlineData("!($(foo) <= 5 and $(bar) >= 15)")]
    public void ParsesNegatedConditions(string condition)
        => Parse(condition);

    [Theory]
    [InlineData("SimpleFunctionCall()")]
    [InlineData("SimpleFunctionCall( 1234 )")]
    [InlineData("SimpleFunctionCall( true )")]
    [InlineData("SimpleFunctionCall( $(property) )")]
    [InlineData("SimpleFunctionCall( $(property), 1234, abcd, 'abcd efgh' )")]
    [InlineData("SimpleFunctionCall(,)")]
    [InlineData("SimpleFunctionCall(a,)")]
    [InlineData("SimpleFunctionCall(,a)")]
    public void ParsesFunctionCalls(string condition)
        => Parse(condition);

    [Theory]
    [InlineData("@(foo) == 'a.cs;b.cs'")]
    [InlineData("'a.cs;b.cs' == @(foo)")]
    [InlineData("'@(foo)' == 'a.cs;b.cs'")]
    [InlineData("'otherstuff@(foo)' == 'a.cs;b.cs'")]
    [InlineData("'@(foo)otherstuff' == 'a.cs;b.cs'")]
    [InlineData("somefunction(@(foo), 'otherstuff')")]
    public void RejectsItemListsWhenDisallowed(string condition)
        => Should.Throw<InvalidProjectFileException>(()
                => Parse(condition, ParserOptions.AllowProperties))
            .ErrorCode.ShouldBe("MSB4099");

    [Fact]
    public void ParsesItemFunctionAsString()
    {
        ParsedCondition condition = Parse("@(item->foo('ab'))", ParserOptions.AllowProperties | ParserOptions.AllowItemLists);

        condition.Root.ShouldBeOfType<StringExpressionNode>()
            .GetUnexpandedValue(null)
            .ShouldBe("@(item->foo('ab'))");
    }

    [Fact]
    public void ParsesNegatedItemFunction()
    {
        ParsedCondition condition = Parse("!@(item->foo())", ParserOptions.AllowProperties | ParserOptions.AllowItemLists);

        _ = condition.Root.ShouldBeOfType<NotExpressionNode>();
    }

    [Fact]
    public void ParsesItemFunctionsInAndExpression()
    {
        ParsedCondition condition = Parse(
            "(@(item->foo('ab')) and @(item->foo('bc')))",
            ParserOptions.AllowProperties | ParserOptions.AllowItemLists);

        _ = condition.Root.ShouldBeOfType<AndExpressionNode>();
    }

    [Theory]
    [InlineData("%(foo) == 'a.cs;b.cs'")]
    [InlineData("'a.cs;b.cs' == %(foo)")]
    [InlineData("'%(foo)' == 'a.cs;b.cs'")]
    [InlineData("'otherstuff%(foo)' == 'a.cs;b.cs'")]
    [InlineData("'%(foo)otherstuff' == 'a.cs;b.cs'")]
    [InlineData("somefunction(%(foo), 'otherstuff')")]
    public void RejectsMetadataWhenDisallowed(string condition)
        => Should.Throw<InvalidProjectFileException>(() =>
            Parse(condition, ParserOptions.AllowProperties | ParserOptions.AllowItemLists))
            .ErrorCode.ShouldBe("MSB4191");

    [Theory]
    [InlineData("'a more complex' == 'asdf")]
    [InlineData("(($(foo) <= 5 and $(bar) >= 15) and $(baz) == 'simple string) and 'a more complex string' != $(quux)")]
    [InlineData("($(foo) == 'simple string') $(bar)")]
    [InlineData("=='x'")]
    [InlineData("==")]
    [InlineData(">")]
    [InlineData("true!=false==")]
    [InlineData("true!=false==true")]
    [InlineData("1==(2")]
    [InlineData("f(a == b)")]
    [InlineData("f((a))")]
    [InlineData("f(g(a))")]
    public void RejectsMalformedConditions(string condition)
        => Should.Throw<InvalidProjectFileException>(() =>
            Parse(condition));

    [Theory]
    [InlineData(" @(foo", 2)]
    [InlineData("1234=5678", 6)]
    [InlineData("1==0xFG", 7)]
    [InlineData("1==-0xF", 6)]
    [InlineData(" ", 2)]
    [InlineData(" (", 3)]
    [InlineData(" false or  ", 12)]
    [InlineData("true false", 6)]
    [InlineData("(true", 6)]
    [InlineData("true == )", 9)]
    [InlineData("f(a", 4)]
    public void ReportsErrorPosition(string expression, int expectedPosition)
    {
        Parser parser = new();
        _ = Should.Throw<InvalidProjectFileException>(() => parser.Parse(expression, ParserOptions.AllowAll, MockElementLocation.Instance));
        parser.errorPosition.ShouldBe(expectedPosition);
    }

    [Theory]
    [InlineData("true false", "false", 6)]
    [InlineData("true == )", ")", 9)]
    [InlineData("f(a", "", 4)]
    [InlineData("!", "", 2)]
    [InlineData("()", ")", 2)]
    [InlineData("true or", "", 8)]
    [InlineData("f(a == b)", "==", 5)]
    public void ReportsUnexpectedTokenDiagnostics(string condition, string unexpectedToken, int expectedPosition)
        => AssertParseError(
            condition, "UnexpectedTokenInCondition", expectedPosition, [condition, unexpectedToken, expectedPosition]);

    [Theory]
    [InlineData("?", 1)]
    [InlineData("true ? or false and true", 6)]
    [InlineData("true == ?", 9)]
    [InlineData("!?", 2)]
    [InlineData("true or ?", 9)]
    [InlineData("(true) ?", 8)]
    [InlineData("f(a) ?", 6)]
    [InlineData("f(a,?", 5)]
    public void ReportsScannerDiagnosticsWithoutAddingParserErrors(string condition, int expectedPosition)
        => AssertParseError(
            condition, "UnexpectedCharacterInCondition", expectedPosition, [condition, expectedPosition, "?"]);

    [Fact]
    public void ReportsQuotedStringDiagnosticWithoutFormatArgument()
    {
        const string condition = "true == '@(foo";
        AssertParseError(condition, "IllFormedQuotedStringInCondition", 9, [condition, 9]);
    }

    [Theory]
    [InlineData("%(Filename)", "BuiltInMetadataNotAllowedInThisConditional", 11, "Filename")]
    [InlineData("'%(Filename)'", "BuiltInMetadataNotAllowedInThisConditional", 1, "Filename")]
    [InlineData("%(Custom)", "CustomMetadataNotAllowedInThisConditional", 9, "Custom")]
    [InlineData("'%(Custom)'", "CustomMetadataNotAllowedInThisConditional", 1, "Custom")]
    [InlineData("%(Compile.Filename)", "BuiltInMetadataNotAllowedInThisConditional", 19, "Filename")]
    [InlineData("'%(Compile.Filename)'", "BuiltInMetadataNotAllowedInThisConditional", 1, "Filename")]
    [InlineData("%(Compile.Custom)", "CustomMetadataNotAllowedInThisConditional", 17, "Custom")]
    [InlineData("'%(Compile.Custom)'", "CustomMetadataNotAllowedInThisConditional", 1, "Custom")]
    [InlineData("%()", "CustomMetadataNotAllowedInThisConditional", 3, "%()")]
    [InlineData("'%()'", "CustomMetadataNotAllowedInThisConditional", 1, "")]
    [InlineData("%(.Filename)", "CustomMetadataNotAllowedInThisConditional", 12, ".Filename")]
    [InlineData("%(Compile.)", "CustomMetadataNotAllowedInThisConditional", 11, "Compile.")]
    [InlineData("%(Compile..Filename)", "CustomMetadataNotAllowedInThisConditional", 20, ".Filename")]
    [InlineData("'%(Compile..Filename)'", "CustomMetadataNotAllowedInThisConditional", 1, ".Filename")]
    [InlineData("'%(Filename", "BuiltInMetadataNotAllowedInThisConditional", 1, "Filename")]
    [InlineData("'%(Filename'", "CustomMetadataNotAllowedInThisConditional", 1, "Filename'")]
    public void PreservesMetadataDiagnosticPositions(
        string condition, string expectedResource, int expectedPosition, string metadataName)
        => AssertParseError(
            condition, expectedResource, expectedPosition, [condition, expectedPosition, metadataName], ParserOptions.AllowProperties);

    [Theory]
    [InlineData("%(Compile.Filename)", (int)ParserOptions.AllowBuiltInMetadata)]
    [InlineData("'%(Compile.Filename)'", (int)ParserOptions.AllowBuiltInMetadata)]
    [InlineData("%(Compile.Custom)", (int)ParserOptions.AllowCustomMetadata)]
    [InlineData("'%(Compile.Custom)'", (int)ParserOptions.AllowCustomMetadata)]
    [InlineData("%(Compile..Filename)", (int)ParserOptions.AllowCustomMetadata)]
    public void AllowsMetadataWhenItsKindIsPermitted(string condition, int allowedMetadata)
    {
        bool warningLogged = false;
        MockLoggingService loggingService = new(_ => warningLogged = true);
        EvaluationLoggingContext loggingContext = new(
            loggingService, BuildEventContext.Invalid, MockElementLocation.Instance.File);
        Parser parser = new();

        _ = parser.Parse(
            condition, ParserOptions.AllowProperties | (ParserOptions)allowedMetadata, MockElementLocation.Instance, loggingContext);
        parser.LogWarnings(condition, loggingContext);

        warningLogged.ShouldBeFalse();
    }

    [Fact]
    public void PreservesWhitespaceDiagnosticPosition()
    {
        const string condition = "$( x )";
        AssertParseError(condition, "IllFormedPropertySpaceInCondition", 4, [condition, 4, " "]);
    }

    [Theory]
    [InlineData("$(a) == 1 and $(b) == 2 or $(c) == 3", true)]
    [InlineData("$(a) == 1 or $(b) == 2 and $(c) == 3", true)]
    [InlineData("($(a) == 1 or $(b) == 2 and $(c) == 3) or $(d) == 4", true)]
    [InlineData("$(a) == 1 and $(b) == 2 and $(c) == 3", false)]
    [InlineData("$(a) == 1 or $(b) == 2 or $(c) == 3", false)]
    [InlineData("($(a) == 1 and $(b) == 2) or $(c) == 3", false)]
    [InlineData("($(a) == 1 or $(b) == 2) and $(c) == 3", false)]
    public void ReportsCompatibilityWarningForMixedAndOr(string condition, bool expectedWarning)
    {
        int warningCount = 0;
        MockLoggingService loggingService = new(message =>
        {
            if (message == "ConditionMaybeEvaluatedIncorrectly")
            {
                warningCount++;
            }
        });

        EvaluationLoggingContext loggingContext = new(
            loggingService, BuildEventContext.Invalid, MockElementLocation.Instance.File);

        Parser parser = new();

        _ = parser.Parse(condition, ParserOptions.AllowAll, MockElementLocation.Instance, loggingContext);
        parser.LogWarnings(condition, loggingContext);

        warningCount.ShouldBe(expectedWarning ? 1 : 0);
    }

    [Theory]
    [InlineData("(true Or false) And (false Or true)", 0)]
    [InlineData("((true And false) Or true) And false", 0)]
    [InlineData("!(true Or false) And true", 0)]
    [InlineData("true Or (false And true) And true", 1)]
    [InlineData("(true Or false And true) And (false Or true And false)", 1)]
    [InlineData("((true Or false And true))", 1)]
    public void OperatorWarningsRespectParentheses(string expression, int expectedWarningCount)
    {
        int warningCount = 0;
        MockLoggingService loggingService = new(message =>
        {
            if (message == "ConditionMaybeEvaluatedIncorrectly")
            {
                warningCount++;
            }
        });

        EvaluationLoggingContext loggingContext = new(
            loggingService, BuildEventContext.Invalid, MockElementLocation.Instance.File);

        Parser parser = new();

        _ = parser.Parse(expression, ParserOptions.AllowAll, MockElementLocation.Instance, loggingContext);

        warningCount.ShouldBe(0);
        parser.LogWarnings(expression, loggingContext);
        warningCount.ShouldBe(expectedWarningCount);

        _ = parser.Parse("true", ParserOptions.AllowAll, MockElementLocation.Instance, loggingContext);
        parser.LogWarnings("true", loggingContext);
        warningCount.ShouldBe(expectedWarningCount);
    }

    [Theory]
    [InlineData("true or false and true false", 1, "UnexpectedTokenInCondition")]
    [InlineData("true or false and", 0, "UnexpectedTokenInCondition")]
    [InlineData("true and false or true and false or ?", 0, "UnexpectedCharacterInCondition")]
    [InlineData("true or false and true and ?", 0, "UnexpectedCharacterInCondition")]
    [InlineData("(true or false and true) ?", 1, "UnexpectedCharacterInCondition")]
    public void RetainsRecordedWarningsWhenParsingFails(
        string expression, int expectedWarningCount, string expectedErrorResource)
    {
        int warningCount = 0;
        MockLoggingService loggingService = new(message =>
        {
            if (message == "ConditionMaybeEvaluatedIncorrectly")
            {
                warningCount++;
            }
        });
        EvaluationLoggingContext loggingContext = new(
            loggingService, BuildEventContext.Invalid, MockElementLocation.Instance.File);
        Parser parser = new();

        InvalidProjectFileException exception = Should.Throw<InvalidProjectFileException>(() =>
            parser.Parse(expression, ParserOptions.AllowAll, MockElementLocation.Instance, loggingContext));

        warningCount.ShouldBe(expectedWarningCount);
        _ = ResourceUtilities.FormatResourceStringStripCodeAndKeyword(out string? expectedCode, out _, expectedErrorResource);
        exception.ErrorCode.ShouldBe(expectedCode);
    }

    private static void AssertParseError(
        string condition, string expectedResource, int expectedPosition, object?[] expectedArguments, ParserOptions options = ParserOptions.AllowAll)
    {
        Parser parser = new();
        InvalidProjectFileException exception = Should.Throw<InvalidProjectFileException>(() =>
            parser.Parse(condition, options, MockElementLocation.Instance));
        string expectedMessage = ResourceUtilities.FormatResourceStringStripCodeAndKeyword(
            out string? expectedCode, out _, expectedResource, expectedArguments);

        parser.errorPosition.ShouldBe(expectedPosition);
        exception.ErrorCode.ShouldBe(expectedCode);
        exception.BaseMessage.ShouldBe(expectedMessage);
    }

    private static ParsedCondition Parse(string condition, ParserOptions options = ParserOptions.AllowAll) =>
        new Parser().Parse(condition, options, MockElementLocation.Instance);
}
