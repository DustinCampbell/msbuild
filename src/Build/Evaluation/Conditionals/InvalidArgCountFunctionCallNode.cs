// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics;
using Microsoft.Build.Internal;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  Represents a built-in condition function call with an invalid number of arguments, deferring the error until
///  evaluation so short-circuiting conditions do not fail during parsing.
/// </summary>
/// <param name="argumentCount">The number of arguments found in the condition.</param>
/// <param name="expectedArgumentCount">The number of arguments expected by the function.</param>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
internal sealed class InvalidArgCountFunctionCallNode(int argumentCount, int expectedArgumentCount) : FunctionCallExpressionNode
{
    private readonly int _argumentCount = argumentCount;
    private readonly int _expectedArgumentCount = expectedArgumentCount;

    /// <summary>
    ///  Throws an invalid project error reporting the argument count mismatch.
    /// </summary>
    /// <param name="state">The condition evaluation state.</param>
    /// <returns>
    ///  This method does not return; it always throws.
    /// </returns>
    internal override bool BoolEvaluate(ConditionEvaluator.IConditionEvaluationState state)
    {
        ProjectErrorUtilities.ThrowInvalidProject(
            state.ElementLocation,
            ResourceNames.IncorrectNumberOfFunctionArguments,
            state.Condition,
            _argumentCount,
            _expectedArgumentCount);

        return false;
    }

    internal override string DebuggerDisplay => $"<invalid function call: {_argumentCount} args, expected {_expectedArgumentCount}>";
}
