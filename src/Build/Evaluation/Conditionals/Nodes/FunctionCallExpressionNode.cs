// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Build.Framework;
using Microsoft.Build.Internal;
using TaskItem = Microsoft.Build.Execution.ProjectItemInstance.TaskItem;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  A call to a condition function: <c>Exists</c> or <c>HasTrailingSlash</c>.
/// </summary>
/// <remarks>
///  An unknown function name or a wrong number of arguments is reported when the node is evaluated, not when it's
///  parsed. So a call that's never evaluated, such as <c>Foo()</c> in <c>false and Foo()</c>, isn't an error.
/// </remarks>
internal sealed class FunctionCallExpressionNode : BooleanExpressionNode
{
    private readonly string _functionName;
    private readonly List<ExpressionNode?> _arguments;

    /// <summary>
    ///  Initializes a new instance of the <see cref="FunctionCallExpressionNode"/> class.
    /// </summary>
    /// <param name="functionName">The function name, as written in the condition.</param>
    /// <param name="arguments">
    ///  The arguments. An empty argument, as in <c>Foo(a, )</c>, is <see langword="null"/>.
    /// </param>
    internal FunctionCallExpressionNode(string functionName, List<ExpressionNode?> arguments)
    {
        _functionName = functionName;
        _arguments = arguments;
    }

    /// <inheritdoc/>
    /// <exception cref="Exceptions.InvalidProjectFileException">
    ///  The function is unknown, has the wrong number of arguments, or is passed more than one item where it expects a
    ///  single value.
    /// </exception>
    protected override bool BoolEvaluate(ConditionEvaluator.IConditionEvaluationState state)
    {
        if (string.Equals(_functionName, "Exists", StringComparison.OrdinalIgnoreCase))
        {
            VerifyArgumentCount(1, state);

            try
            {
                // Every file or directory in the expanded argument must exist. A file counts as existing if it's
                // already loaded in the project cache.
                List<string>? paths = ExpandArgumentAsFileList(FirstArgument, state);
                if (paths is null)
                {
                    return false;
                }

                foreach (string path in paths)
                {
                    if (path is null)
                    {
                        return false;
                    }

                    if (state.LoadedProjectsCache?.TryGet(path) is null &&
                        !FileUtilities.FileOrDirectoryExistsNoThrow(path, state.FileSystem))
                    {
                        return false;
                    }
                }

                return true;
            }
            catch (Exception e) when (ExceptionHandling.IsIoRelatedException(e))
            {
                // Treat invalid characters and other path errors as "doesn't exist". For example, GetFullPath can
                // throw PathTooLongException, but File.Exists and Directory.Exists don't, so returning false keeps
                // the result consistent. (DevDiv Bugs: 46035)
                return false;
            }
        }

        if (string.Equals(_functionName, "HasTrailingSlash", StringComparison.OrdinalIgnoreCase))
        {
            VerifyArgumentCount(1, state);

            string expandedValue = ExpandArgumentForScalarParameter("HasTrailingSlash", FirstArgument, state);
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

        ProjectErrorUtilities.ThrowInvalidProject(
            state.ElementLocation,
            "UndefinedFunctionCall",
            state.Condition,
            _functionName);

        return false;
    }

    /// <summary>
    ///  Gets the first argument. Only call this after <see cref="VerifyArgumentCount"/> has confirmed there's one.
    /// </summary>
    /// <remarks>
    ///  A call with exactly one argument can't have an empty one, since the parser rejects <c>Foo(!)</c> and similar
    ///  calls, and treats <c>Foo()</c> as having no arguments.
    /// </remarks>
    private ExpressionNode FirstArgument
        => _arguments[0]!;

    /// <summary>
    ///  Expands an argument that must be a single value, such as a path.
    /// </summary>
    /// <param name="function">The function name, for error messages.</param>
    /// <param name="argumentNode">The argument to expand.</param>
    /// <param name="state">The state of the current condition evaluation.</param>
    /// <returns>
    ///  The expanded value, or <see cref="string.Empty"/> if the argument expands to nothing.
    /// </returns>
    /// <exception cref="Exceptions.InvalidProjectFileException">The argument expands to more than one item.</exception>
    private static string ExpandArgumentForScalarParameter(
        string function,
        ExpressionNode argumentNode,
        ConditionEvaluator.IConditionEvaluationState state)
    {
        // Arguments are always values, which have text.
        string argument = FileUtilities.FixFilePath(argumentNode.GetUnexpandedValue(state)!);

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
                    "CannotPassMultipleItemsIntoScalarFunction",
                    function,
                    argument,
                    state.ExpandIntoString(argument));

                return string.Empty;
        }
    }

    /// <summary>
    ///  Expands an argument into a list of full file paths.
    /// </summary>
    /// <param name="argumentNode">The argument to expand.</param>
    /// <param name="state">The state of the current condition evaluation.</param>
    /// <returns>
    ///  The expanded paths, made absolute relative to the evaluation directory; or <see langword="null"/> if the
    ///  argument expands to nothing.
    /// </returns>
    private static List<string>? ExpandArgumentAsFileList(ExpressionNode argumentNode, ConditionEvaluator.IConditionEvaluationState state)
    {
        // Arguments are always values, which have text.
        string argument = FileUtilities.FixFilePath(argumentNode.GetUnexpandedValue(state)!);

        IList<TaskItem> expanded = state.ExpandIntoTaskItems(argument);
        int expandedCount = expanded.Count;

        if (expandedCount == 0)
        {
            return null;
        }

        List<string> paths = [with(capacity: expandedCount)];

        for (int i = 0; i < expandedCount; i++)
        {
            string itemSpec = expanded[i].ItemSpec;

            paths.Add(state.EvaluationDirectory is not null && !Path.IsPathRooted(itemSpec)
                ? Path.GetFullPath(Path.Combine(state.EvaluationDirectory, itemSpec))
                : itemSpec);
        }

        return paths;
    }

    /// <summary>
    ///  Verifies that the function was called with the expected number of arguments.
    /// </summary>
    /// <param name="expected">The expected number of arguments.</param>
    /// <param name="state">The state of the current condition evaluation.</param>
    /// <exception cref="Exceptions.InvalidProjectFileException">The number of arguments is wrong.</exception>
    private void VerifyArgumentCount(int expected, ConditionEvaluator.IConditionEvaluationState state)
        => ProjectErrorUtilities.VerifyThrowInvalidProject(
            _arguments.Count == expected,
            state.ElementLocation,
            "IncorrectNumberOfFunctionArguments",
            state.Condition,
            _arguments.Count,
            expected);
}
