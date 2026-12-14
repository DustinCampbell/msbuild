// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Collections.Generic;
using System.IO;
using Microsoft.Build.Framework;
using Microsoft.Build.Internal;
using TaskItem = Microsoft.Build.Execution.ProjectItemInstance.TaskItem;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  A call to the <c>HasTrailingSlash</c> condition function, which checks whether a value ends with a slash.
/// </summary>
/// <param name="argument">The text of the argument.</param>
internal sealed class HasTrailingSlashFunctionCallNode(string argument) : FunctionCallNode
{
    private readonly string _argument = argument;

    /// <inheritdoc/>
    /// <returns>
    ///  <see langword="true"/> if the expanded argument ends with a forward slash or a backslash; otherwise,
    ///  <see langword="false"/>.
    /// </returns>
    /// <exception cref="Exceptions.InvalidProjectFileException">The argument expands to more than one item.</exception>
    protected override bool BoolEvaluate(ConditionEvaluator.IConditionEvaluationState state)
    {
        string expandedValue = ExpandArgumentForScalarParameter(_argument, state);
        if (expandedValue.Length == 0)
        {
            return false;
        }

        // Either kind of slash counts, which is useful for URLs.
        char lastCharacter = expandedValue[expandedValue.Length - 1];
        return lastCharacter == Path.DirectorySeparatorChar ||
            lastCharacter == Path.AltDirectorySeparatorChar ||
            lastCharacter == '\\';
    }

    /// <summary>
    ///  Expands an argument that must be a single value.
    /// </summary>
    /// <param name="argument">The text of the argument to expand.</param>
    /// <param name="state">The state of the current condition evaluation.</param>
    /// <returns>
    ///  The expanded value, or <see cref="string.Empty"/> if the argument expands to nothing.
    /// </returns>
    /// <exception cref="Exceptions.InvalidProjectFileException">The argument expands to more than one item.</exception>
    private static string ExpandArgumentForScalarParameter(string argument, ConditionEvaluator.IConditionEvaluationState state)
    {
        argument = FileUtilities.FixFilePath(argument);

        IList<TaskItem> items = state.ExpandIntoTaskItems(argument);

        switch (items.Count)
        {
            case 0:
                return string.Empty;

            case 1:
                return items[0].ItemSpec;

            default:
                ProjectErrorUtilities.ThrowInvalidProject(
                    state.ElementLocation,
                    ResourceNames.CannotPassMultipleItemsIntoScalarFunction,
                    "HasTrailingSlash",
                    argument,
                    state.ExpandIntoString(argument));

                return Assumed.Unreachable<string>();
        }
    }
}
