// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Microsoft.Build.Evaluation;
using Microsoft.Build.Framework;
using Shouldly;
using Xunit;

namespace Microsoft.Build.UnitTests;

public class Token_Tests
{
    [Theory]
    [InlineData(0, 0, "")]
    [InlineData(0, 6, "prefix")]
    [InlineData(7, 5, "value")]
    [InlineData(19, 0, "")]
    [InlineData(0, 19, "prefix:value:suffix")]
    public void TextUsesSourceRange(int stringIndex, int length, string expected)
    {
        Token token = Token.String("prefix:value:suffix", stringIndex, length);

        token.Text.ShouldBe(expected);
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(20, 0)]
    [InlineData(0, -1)]
    [InlineData(18, 2)]
    [InlineData(0, int.MaxValue)]
    public void RejectsInvalidSourceRanges(int stringIndex, int length)
    {
        Should.Throw<InternalErrorException>(() => Token.String("prefix:value:suffix", stringIndex, length));
    }
}
