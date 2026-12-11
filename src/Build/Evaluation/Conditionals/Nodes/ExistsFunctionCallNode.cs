// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Build.Framework;
using TaskItem = Microsoft.Build.Execution.ProjectItemInstance.TaskItem;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  A call to the <c>Exists</c> condition function, which checks whether files or directories exist.
/// </summary>
/// <param name="argument">The text of the argument.</param>
internal sealed class ExistsFunctionCallNode(string argument) : FunctionCallNode
{
    private readonly string _argument = argument;

    /// <inheritdoc/>
    /// <returns>
    ///  <see langword="true"/> if the argument expands to at least one path, and every path is an existing file or
    ///  directory; otherwise, <see langword="false"/>.
    /// </returns>
    protected override bool BoolEvaluate(ConditionEvaluator.IConditionEvaluationState state)
    {
        try
        {
            // Every file or directory in the expanded argument must exist. A file counts as existing if it's already
            // loaded in the project cache.
            ImmutableArray<string> paths = ExpandArgumentAsFileList(_argument, state);
            if (paths.IsEmpty)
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
            // Treat invalid characters and other path errors as "doesn't exist". For example, GetFullPath can throw
            // PathTooLongException, but File.Exists and Directory.Exists don't, so returning false keeps the result
            // consistent. (DevDiv Bugs: 46035)
            return false;
        }
    }

    /// <summary>
    ///  Expands an argument into full file paths.
    /// </summary>
    /// <param name="argument">The text of the argument to expand.</param>
    /// <param name="state">The state of the current condition evaluation.</param>
    /// <returns>
    ///  The expanded paths, made absolute relative to the evaluation directory; or an empty array if the argument
    ///  expands to nothing.
    /// </returns>
    private static ImmutableArray<string> ExpandArgumentAsFileList(string argument, ConditionEvaluator.IConditionEvaluationState state)
    {
        IList<TaskItem> expanded = state.ExpandIntoTaskItems(FileUtilities.FixFilePath(argument));
        int expandedCount = expanded.Count;

        if (expandedCount == 0)
        {
            return [];
        }

        string[] paths = new string[expandedCount];

        for (int i = 0; i < expandedCount; i++)
        {
            string itemSpec = expanded[i].ItemSpec;

            paths[i] = state.EvaluationDirectory is not null && !Path.IsPathRooted(itemSpec)
                ? Path.GetFullPath(Path.Combine(state.EvaluationDirectory, itemSpec))
                : itemSpec;
        }

        return ImmutableCollectionsMarshal.AsImmutableArray(paths);
    }
}
