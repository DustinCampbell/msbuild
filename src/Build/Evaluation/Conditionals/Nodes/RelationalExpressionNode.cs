// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using Microsoft.Build.Internal;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  The base class for the relational comparisons: <c>&lt;</c>, <c>&gt;</c>, <c>&lt;=</c>, and <c>&gt;=</c>.
/// </summary>
/// <param name="left">The left operand.</param>
/// <param name="right">The right operand.</param>
/// <remarks>
///  <para>
///   Each operand must be a number or a version, such as <c>1.2.3</c>. A number can be compared with a version.
///   Unlike the equality comparisons, any other operand is an error.
///  </para>
///  <para>
///   This doesn't update the conditioned properties table.
///  </para>
/// </remarks>
internal abstract class RelationalExpressionNode(ExpressionNode left, ExpressionNode right) : BinaryExpressionNode(left, right)
{
    /// <summary>
    ///  Compares two numbers.
    /// </summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>
    ///  The result of the comparison.
    /// </returns>
    protected abstract bool Compare(double left, double right);

    /// <summary>
    ///  Compares two versions.
    /// </summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>
    ///  The result of the comparison.
    /// </returns>
    /// <remarks>
    ///  This is for versions like <c>A.B.C.D</c>, which can't be compared as numbers.
    /// </remarks>
    protected abstract bool Compare(Version left, Version right);

    /// <summary>
    ///  Compares a version with a number.
    /// </summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>
    ///  The result of the comparison.
    /// </returns>
    protected abstract bool Compare(Version left, double right);

    /// <summary>
    ///  Compares a number with a version.
    /// </summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>
    ///  The result of the comparison.
    /// </returns>
    protected abstract bool Compare(double left, Version right);

    /// <inheritdoc/>
    /// <exception cref="Exceptions.InvalidProjectFileException">An operand isn't a number or a version.</exception>
    protected override bool BoolEvaluate(ConditionEvaluator.IConditionEvaluationState state)
    {
        bool isLeftNum = Left.TryNumericEvaluate(state, out double leftNum);
        bool isLeftVersion = Left.TryVersionEvaluate(state, out Version? leftVersion);
        bool isRightNum = Right.TryNumericEvaluate(state, out double rightNum);
        bool isRightVersion = Right.TryVersionEvaluate(state, out Version? rightVersion);

        if ((!isLeftNum && !isLeftVersion) || (!isRightNum && !isRightVersion))
        {
            // Show the unexpanded and expanded values of an operand in the error message.
            ProjectErrorUtilities.ThrowInvalidProject(
                state.ElementLocation,
                ResourceNames.ComparisonOnNonNumericExpression,
                state.Condition,
                isLeftNum ? Right.GetUnexpandedValue(state) : Left.GetUnexpandedValue(state),
                isLeftNum ? Right.GetExpandedValue(state) : Left.GetExpandedValue(state));
        }

        // Each arm that uses a version only runs when that version was parsed, so it isn't null.
        return (isLeftNum, isLeftVersion, isRightNum, isRightVersion) switch
        {
            (true, _, true, _) => Compare(leftNum, rightNum),
            (_, true, _, true) => Compare(leftVersion!, rightVersion!),
            (true, _, _, true) => Compare(leftNum, rightVersion!),
            (_, true, true, _) => Compare(leftVersion!, rightNum),
            _ => false,
        };
    }
}