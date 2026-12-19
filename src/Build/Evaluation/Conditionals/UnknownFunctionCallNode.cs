// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics;
using Microsoft.Build.Internal;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  Represents a call to an unrecognized condition function, deferring the error until evaluation so
///  short-circuiting conditions do not fail during parsing.
/// </summary>
/// <param name="functionName">The unrecognized function name as written in the condition.</param>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
internal sealed class UnknownFunctionCallNode(string functionName) : FunctionCallExpressionNode
{
    private readonly string _functionName = functionName;

    /// <summary>
    ///  Throws an invalid project error reporting the undefined condition function.
    /// </summary>
    /// <param name="state">The condition evaluation state.</param>
    /// <returns>
    ///  This method does not return; it always throws.
    /// </returns>
    internal override bool BoolEvaluate(ConditionEvaluator.IConditionEvaluationState state)
    {
        ProjectErrorUtilities.ThrowInvalidProject(
            state.ElementLocation,
            ResourceNames.UndefinedFunctionCall,
            state.Condition,
            _functionName);

        return false;
    }

    internal override string DebuggerDisplay => $"{_functionName}(...)";
}
