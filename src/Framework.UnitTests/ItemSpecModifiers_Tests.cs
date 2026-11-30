// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Shouldly;
using Xunit;

namespace Microsoft.Build.Framework.UnitTests;

public class ItemSpecModifiers_Tests
{
    [Theory]
    [InlineData("FullPath", (int)ItemSpecModifierKind.FullPath)]
    [InlineData("RootDir", (int)ItemSpecModifierKind.RootDir)]
    [InlineData("Filename", (int)ItemSpecModifierKind.Filename)]
    [InlineData("Extension", (int)ItemSpecModifierKind.Extension)]
    [InlineData("RelativeDir", (int)ItemSpecModifierKind.RelativeDir)]
    [InlineData("Directory", (int)ItemSpecModifierKind.Directory)]
    [InlineData("RecursiveDir", (int)ItemSpecModifierKind.RecursiveDir)]
    [InlineData("Identity", (int)ItemSpecModifierKind.Identity)]
    [InlineData("ModifiedTime", (int)ItemSpecModifierKind.ModifiedTime)]
    [InlineData("CreatedTime", (int)ItemSpecModifierKind.CreatedTime)]
    [InlineData("AccessedTime", (int)ItemSpecModifierKind.AccessedTime)]
    [InlineData("DefiningProjectFullPath", (int)ItemSpecModifierKind.DefiningProjectFullPath)]
    [InlineData("DefiningProjectDirectory", (int)ItemSpecModifierKind.DefiningProjectDirectory)]
    [InlineData("DefiningProjectName", (int)ItemSpecModifierKind.DefiningProjectName)]
    [InlineData("DefiningProjectExtension", (int)ItemSpecModifierKind.DefiningProjectExtension)]
    public void ItemSpecModifierRangesResolveKinds(string name, int expectedKind)
    {
        string expression = $"%({name.ToLowerInvariant()})";

        ItemSpecModifiers.TryGetModifierKind(expression, 2, name.Length, out ItemSpecModifierKind kind).ShouldBeTrue();
        kind.ShouldBe((ItemSpecModifierKind)expectedKind);
        ItemSpecModifiers.IsItemSpecModifier(expression, 2, name.Length).ShouldBeTrue();
    }

    [Theory]
    [InlineData(null, 0, 0, false)]
    [InlineData("", 0, 0, false)]
    [InlineData("Filename", 8, 0, false)]
    [InlineData("FilenameX", 0, 8, true)]
    [InlineData("XFilename", 1, 8, true)]
    [InlineData("Filename", 0, 7, false)]
    [InlineData("FilenameX", 0, 9, false)]
    [InlineData("Filenamx", 0, 8, false)]
    public void IsItemSpecModifierRangeHonorsBounds(string? name, int startIndex, int length, bool expected)
        => ItemSpecModifiers.IsItemSpecModifier(name, startIndex, length).ShouldBe(expected);

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(9, 0)]
    [InlineData(0, -1)]
    [InlineData(1, 8)]
    [InlineData(0, int.MaxValue)]
    public void ItemSpecModifierRangesRejectInvalidBounds(int startIndex, int length)
    {
        _ = Should.Throw<InternalErrorException>(() =>
            ItemSpecModifiers.TryGetModifierKind("Filename", startIndex, length, out _));
        _ = Should.Throw<InternalErrorException>(() =>
            ItemSpecModifiers.IsItemSpecModifier("Filename", startIndex, length));
    }
}
