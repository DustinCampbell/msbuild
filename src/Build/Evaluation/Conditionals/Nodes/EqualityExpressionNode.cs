// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Microsoft.Build.Internal;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  The base class for the equality comparisons, <c>==</c> and <c>!=</c>.
/// </summary>
/// <remarks>
///  <para>
///   The operands are compared as the first of these that applies:
///  </para>
///  <list type="number">
///   <item>If either operand is empty, by whether each one is empty.</item>
///   <item>If both operands are numbers, numerically.</item>
///   <item>If both operands are booleans, as booleans.</item>
///   <item>Otherwise, as strings.</item>
///  </list>
///  <para>
///   Unlike the relational comparisons, this never fails because of the operands' types. This also updates the
///   conditioned properties table.
///  </para>
/// </remarks>
internal abstract class EqualityExpressionNode : BinaryExpressionNode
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
    ///  Compares two booleans.
    /// </summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>
    ///  The result of the comparison.
    /// </returns>
    protected abstract bool Compare(bool left, bool right);

    /// <summary>
    ///  Compares two strings.
    /// </summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>
    ///  The result of the comparison.
    /// </returns>
    protected abstract bool Compare(string left, string right);

    /// <inheritdoc/>
    /// <exception cref="Exceptions.InvalidProjectFileException">The condition is ill-formed.</exception>
    protected override bool BoolEvaluate(ConditionEvaluator.IConditionEvaluationState state)
    {
        ProjectErrorUtilities.VerifyThrowInvalidProject(
            Left is not null && Right is not null,
            state.ElementLocation,
            ResourceNames.IllFormedCondition,
            state.Condition);

        // When at least one side is empty, as in '$(a)' == '', reading an undefined property is reasonable, so tell
        // PropertiesUseTracker not to report it. The other side might not be a property at all, in which case the
        // tracker isn't called.
        if (Left.IsUnexpandedValueEmpty() || Right.IsUnexpandedValueEmpty())
        {
            state.PropertiesUseTracker.PropertyReadContext = PropertyReadContext.ConditionEvaluationWithOneSideEmpty;
        }

        // If either side evaluates to empty, that's enough to decide the result, and it can avoid fully expanding the
        // other side. For example, '@(X)' == '' doesn't need to expand a huge item list.
        bool leftEmpty = Left.EvaluatesToEmpty(state);
        bool rightEmpty = Right.EvaluatesToEmpty(state);

        if (leftEmpty || rightEmpty)
        {
            UpdateConditionedProperties(state);

            return Compare(leftEmpty, rightEmpty);
        }

        // If only one side is a number, the sides can still be equal as strings. For example, $(MSBuildToolsVersion)
        // is usually the string "Current", but it's treated as the current Visual Studio version, such as 17.0, when
        // compared as a number. So it's "equal" to both '17.0' and 'Current'.
        if (Left.TryNumericEvaluate(state, out double leftNumericValue) &&
            Right.TryNumericEvaluate(state, out double rightNumericValue))
        {
            return Compare(leftNumericValue, rightNumericValue);
        }

        if (Left.TryBoolEvaluate(state, out bool leftBoolValue) &&
            Right.TryBoolEvaluate(state, out bool rightBoolValue))
        {
            return Compare(leftBoolValue, rightBoolValue);
        }

        string? leftExpandedValue = Left.GetExpandedValue(state);
        string? rightExpandedValue = Right.GetExpandedValue(state);

        ProjectErrorUtilities.VerifyThrowInvalidProject(
            leftExpandedValue is not null && rightExpandedValue is not null,
            state.ElementLocation,
            ResourceNames.IllFormedCondition,
            state.Condition);

        UpdateConditionedProperties(state);

        // Reset the property read context, since neither side is empty.
        state.PropertiesUseTracker.PropertyReadContext = PropertyReadContext.ConditionEvaluation;

        return Compare(leftExpandedValue, rightExpandedValue);
    }

    /// <summary>
    ///  Records the value that each side is compared against in the conditioned properties table, if there is one.
    /// </summary>
    /// <param name="state">The state of the current condition evaluation.</param>
    private void UpdateConditionedProperties(ConditionEvaluator.IConditionEvaluationState state)
    {
        if (state.ConditionedPropertiesInProject is null)
        {
            return;
        }

        string? leftUnexpandedValue = Left.GetUnexpandedValue(state);
        string? rightUnexpandedValue = Right.GetUnexpandedValue(state);

        // An operation, such as a function call, has no string value, so there's nothing to record against it.
        if (leftUnexpandedValue is not null && Right.GetExpandedValue(state) is string rightExpandedValue)
        {
            ConditionEvaluator.UpdateConditionedPropertiesTable(
                state.ConditionedPropertiesInProject,
                leftUnexpandedValue,
                rightExpandedValue);
        }

        if (rightUnexpandedValue is not null && Left.GetExpandedValue(state) is string leftExpandedValue)
        {
            ConditionEvaluator.UpdateConditionedPropertiesTable(
                state.ConditionedPropertiesInProject,
                rightUnexpandedValue,
                leftExpandedValue);
        }
    }
}
