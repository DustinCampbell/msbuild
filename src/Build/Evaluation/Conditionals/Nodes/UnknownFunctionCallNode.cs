// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Microsoft.Build.Internal;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  A call to a function that conditions don't support, such as <c>Foo</c> in <c>Foo('a')</c>.
/// </summary>
/// <param name="name">The function name, as written in the condition.</param>
/// <remarks>
///  Only the name is kept, since the error reported on evaluation doesn't mention the arguments.
/// </remarks>
internal sealed class UnknownFunctionCallNode(string name) : FunctionCallNode
{
    private readonly string _name = name;

    /// <inheritdoc/>
    /// <exception cref="Exceptions.InvalidProjectFileException">Always, since the function is unknown.</exception>
    protected override bool BoolEvaluate(ConditionEvaluator.IConditionEvaluationState state)
    {
        ProjectErrorUtilities.ThrowInvalidProject(
            state.ElementLocation,
            ResourceNames.UndefinedFunctionCall,
            state.Condition,
            _name);

        return Assumed.Unreachable<bool>();
    }
}
