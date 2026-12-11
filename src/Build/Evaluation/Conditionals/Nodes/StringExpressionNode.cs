// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Build.Shared;

namespace Microsoft.Build.Evaluation;

/// <summary>
///  A string value: a quoted string, an unquoted simple string, or a property, item list, or item metadata reference.
/// </summary>
/// <remarks>
///  <para>
///   An expandable string, such as <c>'$(Configuration)'</c> or <c>@(Compile)</c>, is expanded when it's evaluated.
///   Parsed conditions are shared, so the expanded value is cached in the evaluation state, in the slot given by
///   <see cref="StateSlot"/>. A literal string needs no expansion and has no slot.
///  </para>
///  <para>
///   The string is converted to a boolean, number, or version as each comparison needs.
///  </para>
/// </remarks>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
internal sealed class StringExpressionNode : ExpressionNode
{
    private readonly string _value;

    // Whether the string may contain content that needs expansion, such as a property reference or an escaped
    // character.
    private readonly bool _expandable;

    // Whether the string is exactly "$(MSBuildToolsVersion)", which numeric and version comparisons treat specially.
    private readonly bool _isMSBuildToolsVersionExpansion;

    /// <summary>
    ///  Initializes a new instance of the <see cref="StringExpressionNode"/> class.
    /// </summary>
    /// <param name="value">The text of the string, without quotes.</param>
    /// <param name="expandable">
    ///  <see langword="true"/> if <paramref name="value"/> may need expansion during evaluation; otherwise,
    ///  <see langword="false"/>.
    /// </param>
    /// <param name="stateSlot">
    ///  The evaluation-state slot that caches the expanded value, or <c>-1</c> if the string isn't expandable.
    /// </param>
    internal StringExpressionNode(string value, bool expandable, int stateSlot)
    {
        _value = value;
        _expandable = expandable;
        _isMSBuildToolsVersionExpansion = expandable &&
            string.Equals(value, "$(MSBuildToolsVersion)", StringComparison.OrdinalIgnoreCase);
        StateSlot = stateSlot;
    }

    /// <summary>
    ///  Gets the evaluation-state slot that caches the expanded value, or <c>-1</c> if the string isn't expandable.
    /// </summary>
    internal int StateSlot { get; }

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
        if (!_expandable)
        {
            return _value.Length == 0;
        }

        string? cachedExpandedValue = state.GetCachedExpandedValue(StateSlot);

        if (cachedExpandedValue is null)
        {
            switch (_value.Length)
            {
                case 0:
                    state.SetCachedExpandedValue(StateSlot, string.Empty);
                    return true;

                // A string of 1 or 2 characters can't be a property, item list, or item metadata reference, and it isn't
                // empty.
                case 1:
                case 2:
                    state.SetCachedExpandedValue(StateSlot, _value);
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
            state.SetCachedExpandedValue(StateSlot, cachedExpandedValue);
        }

        return cachedExpandedValue.Length == 0;
    }

    /// <inheritdoc/>
    internal override bool IsUnexpandedValueEmpty()
        => string.IsNullOrEmpty(_value);

    /// <inheritdoc/>
    /// <returns>
    ///  The text of the string, as written in the condition.
    /// </returns>
    internal override string GetUnexpandedValue(ConditionEvaluator.IConditionEvaluationState state)
        => _value;

    /// <inheritdoc/>
    /// <returns>
    ///  The expanded text. A string that isn't expandable is returned as is.
    /// </returns>
    internal override string GetExpandedValue(ConditionEvaluator.IConditionEvaluationState state)
    {
        if (!_expandable)
        {
            return _value;
        }

        string? cachedExpandedValue = state.GetCachedExpandedValue(StateSlot);

        if (cachedExpandedValue is null)
        {
            cachedExpandedValue = state.ExpandIntoString(_value);
            state.SetCachedExpandedValue(StateSlot, cachedExpandedValue);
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
