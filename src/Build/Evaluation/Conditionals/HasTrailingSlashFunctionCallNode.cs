// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Microsoft.Build.Framework;
using Microsoft.Build.Internal;
using TaskItem = Microsoft.Build.Execution.ProjectItemInstance.TaskItem;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  Evaluates the built-in <c>HasTrailingSlash</c> condition function, such as <c>HasTrailingSlash('foo\')</c>.
/// </summary>
/// <param name="argument">The scalar path argument passed to <c>HasTrailingSlash</c>.</param>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
internal sealed class HasTrailingSlashFunctionCallNode(GenericExpressionNode argument) : FunctionCallExpressionNode
{
    private readonly GenericExpressionNode _argument = argument;

    /// <summary>
    ///  Evaluates whether the expanded scalar argument ends with a directory separator character.
    /// </summary>
    /// <param name="state">The condition evaluation state.</param>
    /// <returns>
    ///  <see langword="true"/> if the expanded argument ends with a slash or backslash; otherwise,
    ///  <see langword="false"/>.
    /// </returns>
    internal override bool BoolEvaluate(ConditionEvaluator.IConditionEvaluationState state)
    {
        // Expand properties and items, and verify the result is an appropriate scalar
        string expandedValue = ExpandArgumentForScalarParameter(_argument, state);

        // Either back or forward slashes satisfy the function: this is useful for URLs
        return expandedValue.Length > 0 && FileUtilities.IsAnySlash(expandedValue[^1]);
    }

    private static string ExpandArgumentForScalarParameter(
        GenericExpressionNode argumentNode,
        ConditionEvaluator.IConditionEvaluationState state)
    {
        // Fix path before expansion
        string argument = FileUtilities.FixFilePath(argumentNode.GetUnexpandedValue(state));

        IList<TaskItem> items = state.ExpandIntoTaskItems(argument);

        return items.Count switch
        {
            0 => string.Empty,
            1 => items[0].ItemSpec,
            _ => CannotPassMultipleItemsIntoScalarFunction(state, argument),
        };
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string CannotPassMultipleItemsIntoScalarFunction(
        ConditionEvaluator.IConditionEvaluationState state,
        string argument)
    {
        ProjectErrorUtilities.ThrowInvalidProject(
            state.ElementLocation,
            ResourceNames.CannotPassMultipleItemsIntoScalarFunction,
            "HasTrailingSlash",
            argument,
            state.ExpandIntoString(argument));

        return Assumed.Unreachable<string>();
    }

    internal override string DebuggerDisplay => $"HasTrailingSlash({_argument.DebuggerDisplay})";
}
