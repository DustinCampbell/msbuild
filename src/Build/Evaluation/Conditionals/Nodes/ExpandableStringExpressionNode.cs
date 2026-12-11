// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Build.Shared;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  A string that's expanded when it's evaluated: a property, item list, or item metadata reference, or a quoted
///  string that contains one, such as <c>'$(Configuration)|$(Platform)'</c>.
/// </summary>
/// <param name="value">The text of the string, without quotes.</param>
/// <param name="stateSlot">The evaluation-state slot that caches the expanded value.</param>
/// <remarks>
///  <para>
///   Parsed conditions are shared, so the expanded value is cached in the evaluation state, in the slot given by
///   <paramref name="stateSlot"/>.
///  </para>
///  <para>
///   The expanded string is converted to a boolean, number, or version as each comparison needs.
///  </para>
/// </remarks>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
internal sealed class ExpandableStringExpressionNode(string value, int stateSlot) : ExpressionNode
{
    private readonly string _value = value;

    // Whether the string is exactly "$(MSBuildToolsVersion)", which numeric and version comparisons treat specially.
    private readonly bool _isMSBuildToolsVersionExpansion = string.Equals(value, "$(MSBuildToolsVersion)", StringComparison.OrdinalIgnoreCase);

    // The evaluation-state slot that caches the expanded value.
    private readonly int _stateSlot = stateSlot;

    /// <inheritdoc/>
    internal override bool TryBoolEvaluate(ConditionEvaluator.IConditionEvaluationState state, out bool result)
        => ConversionUtilities.TryConvertStringToBool(GetExpandedValue(state), out result);

    /// <inheritdoc/>
    internal override bool TryNumericEvaluate(ConditionEvaluator.IConditionEvaluationState state, out double result)
    {
        if (ShouldBeTreatedAsVisualStudioVersion(state))
        {
            result = ConversionUtilities.ConvertDecimalOrHexToDouble(MSBuildConstants.CurrentVisualStudioVersion);
            return true;
        }

        return ConversionUtilities.TryConvertDecimalOrHexToDouble(GetExpandedValue(state), out result);
    }

    /// <inheritdoc/>
    internal override bool TryVersionEvaluate(ConditionEvaluator.IConditionEvaluationState state, [NotNullWhen(true)] out Version? result)
    {
        if (ShouldBeTreatedAsVisualStudioVersion(state))
        {
            result = Version.Parse(MSBuildConstants.CurrentVisualStudioVersion);
            return true;
        }

        return Version.TryParse(GetExpandedValue(state), out result);
    }

    /// <inheritdoc/>
    /// <remarks>
    ///  For a reference such as <c>@(X)</c>, this can stop expanding as soon as the result is known to be non-empty, which
    ///  avoids expanding a large item list. The result is cached when the expansion finishes.
    /// </remarks>
    internal override bool EvaluatesToEmpty(ConditionEvaluator.IConditionEvaluationState state)
    {
        string? cachedExpandedValue = state.GetCachedExpandedValue(_stateSlot);

        if (cachedExpandedValue is null)
        {
            switch (_value.Length)
            {
                case 0:
                    state.SetCachedExpandedValue(_stateSlot, string.Empty);
                    return true;

                // A string of 1 or 2 characters can't be a property, item list, or item metadata reference, and it isn't
                // empty.
                case 1:
                case 2:
                    state.SetCachedExpandedValue(_stateSlot, _value);
                    return false;

                default:
                    if (_value is not ['$' or '%' or '@', '(', .., ')'])
                    {
                        // This isn't just a single reference, and it isn't empty.
                        return false;
                    }

                    break;
            }

            // ExpandIntoStringBreakEarly returns null if it stopped early because the result isn't empty. In that case,
            // the partial result can't be cached.
            string expandBreakEarly = state.ExpandIntoStringBreakEarly(_value);

            if (expandBreakEarly is null)
            {
                return false;
            }

            // The expansion finished, so the result is accurate. Cache it so the work isn't done again.
            cachedExpandedValue = expandBreakEarly;
            state.SetCachedExpandedValue(_stateSlot, cachedExpandedValue);
        }

        return cachedExpandedValue.Length == 0;
    }

    /// <inheritdoc/>
    internal override bool IsUnexpandedValueEmpty()
        => _value.Length == 0;

    /// <inheritdoc/>
    /// <returns>
    ///  The text of the string, as written in the condition.
    /// </returns>
    internal override string GetUnexpandedValue(ConditionEvaluator.IConditionEvaluationState state)
        => _value;

    /// <inheritdoc/>
    /// <returns>
    ///  The expanded text.
    /// </returns>
    internal override string GetExpandedValue(ConditionEvaluator.IConditionEvaluationState state)
    {
        string? cachedExpandedValue = state.GetCachedExpandedValue(_stateSlot);

        if (cachedExpandedValue is null)
        {
            cachedExpandedValue = state.ExpandIntoString(_value);
            state.SetCachedExpandedValue(_stateSlot, cachedExpandedValue);
        }

        return cachedExpandedValue;
    }

    /// <summary>
    ///  Determines whether this string should be treated as the current Visual Studio version, rather than its literal
    ///  value, in numeric and version comparisons.
    /// </summary>
    /// <param name="state">The state of the current condition evaluation.</param>
    /// <returns>
    ///  <see langword="true"/> if this string is <c>$(MSBuildToolsVersion)</c> and it expands to <c>Current</c>;
    ///  otherwise, <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///  This keeps numeric and version comparisons on <c>$(MSBuildToolsVersion)</c> working. They worked when it was a
    ///  number, but now that the tools version is <c>Current</c>, they would throw an
    ///  <see cref="Exceptions.InvalidProjectFileException"/>. See https://github.com/dotnet/msbuild/issues/4150.
    /// </remarks>
    private bool ShouldBeTreatedAsVisualStudioVersion(ConditionEvaluator.IConditionEvaluationState state)
        => _isMSBuildToolsVersionExpansion &&
            string.Equals(GetExpandedValue(state), MSBuildConstants.CurrentToolsVersion, StringComparison.Ordinal);

    internal override string DebuggerDisplay => $"\"{_value}\"";
}
