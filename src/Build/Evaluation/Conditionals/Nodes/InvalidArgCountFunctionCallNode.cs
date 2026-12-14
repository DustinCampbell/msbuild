// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Microsoft.Build.Internal;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  A call to a known condition function with the wrong number of arguments, such as <c>Exists()</c> or
///  <c>HasTrailingSlash('a', 'b')</c>.
/// </summary>
/// <param name="argumentCount">The number of arguments the function was called with.</param>
/// <param name="expectedCount">The number of arguments the function expects.</param>
internal sealed class InvalidArgCountFunctionCallNode(int argumentCount, int expectedCount) : FunctionCallNode
{
    private readonly int _argumentCount = argumentCount;
    private readonly int _expectedCount = expectedCount;

    /// <inheritdoc/>
    /// <exception cref="Exceptions.InvalidProjectFileException">Always, since the number of arguments is wrong.</exception>
    protected override bool BoolEvaluate(ConditionEvaluator.IConditionEvaluationState state)
    {
        ProjectErrorUtilities.ThrowInvalidProject(
            state.ElementLocation,
            ResourceNames.IncorrectNumberOfFunctionArguments,
            state.Condition,
            _argumentCount,
            _expectedCount);

        return Assumed.Unreachable<bool>();
    }
}
