// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Build.Framework;
using Microsoft.Build.Shared.FileSystem;
using TaskItem = Microsoft.Build.Execution.ProjectItemInstance.TaskItem;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  Evaluates the built-in <c>Exists</c> condition function, such as <c>Exists('foo')</c>.
/// </summary>
/// <param name="argument">The path or item-list argument passed to <c>Exists</c>.</param>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
internal sealed class ExistsFunctionCallNode(GenericExpressionNode argument) : FunctionCallExpressionNode
{
    private readonly GenericExpressionNode _argument = argument;

    /// <summary>
    ///  Evaluates whether every file or directory expanded from the argument exists.
    /// </summary>
    /// <param name="state">The condition evaluation state.</param>
    /// <returns>
    ///  <see langword="true"/> if the argument expands to at least one path and every path exists or is in the
    ///  loaded projects cache; otherwise, <see langword="false"/>.
    /// </returns>
    internal override bool BoolEvaluate(ConditionEvaluator.IConditionEvaluationState state)
    {
        ImmutableArray<string> list = ExpandArgumentAsFileList(_argument, state);
        if (list.IsEmpty)
        {
            return false;
        }

        IFileSystem fileSystem = state.FileSystem;

        if (state.LoadedProjectsCache is { } loadedProjectsCache)
        {
            foreach (string item in list)
            {
                if (loadedProjectsCache.TryGet(item) is null &&
                    !FileUtilities.FileOrDirectoryExistsNoThrow(item, fileSystem))
                {
                    return false;
                }
            }
        }
        else
        {
            foreach (string item in list)
            {
                if (!FileUtilities.FileOrDirectoryExistsNoThrow(item, fileSystem))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static ImmutableArray<string> ExpandArgumentAsFileList(
        GenericExpressionNode argumentNode,
        ConditionEvaluator.IConditionEvaluationState state)
    {
        try
        {
            // Fix path before expansion
            string argument = FileUtilities.FixFilePath(argumentNode.GetUnexpandedValue(state));

            IList<TaskItem> expanded = state.ExpandIntoTaskItems(argument);

            int count = expanded.Count;
            if (count == 0)
            {
                return [];
            }

            string evaluationDirectory = state.EvaluationDirectory;
            string[] result = new string[count];

            for (int i = 0; i < count; i++)
            {
                string itemSpec = expanded[i].ItemSpec;
                result[i] = Path.IsPathRooted(itemSpec)
                    ? itemSpec
                    : Path.GetFullPath(Path.Combine(evaluationDirectory, itemSpec));
            }

            return ImmutableCollectionsMarshal.AsImmutableArray(result);
        }
        catch (Exception ex) when (ExceptionHandling.IsIoRelatedException(ex))
        {
            // Ignore invalid characters or path related exceptions.
            //
            // We will ignore the PathTooLong exception caused by GetFullPath because in single proc this code
            // is not executed and the condition is just evaluated to false as File.Exists and Directory.Exists
            // does not throw in this situation. To be consistent with that we will return false in this case also.
            // DevDiv Bugs: 46035
            return [];
        }
    }

    internal override string DebuggerDisplay => $"Exists({_argument.DebuggerDisplay})";
}
