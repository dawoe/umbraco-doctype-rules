// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Umbraco.Cms.Core.Models;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Extensions;

namespace Umbraco.Community.DocTypeRules.Core.Conditions;

/// <summary>
/// Why a condition cannot be used.
/// </summary>
internal enum ConditionProblem
{
    /// <summary>
    /// The condition can be used.
    /// </summary>
    None,

    /// <summary>
    /// The trigger is not a property of the document type or its compositions.
    /// </summary>
    TriggerMissing,

    /// <summary>
    /// The trigger is the property itself.
    /// </summary>
    TriggerIsProperty,

    /// <summary>
    /// The kind of the trigger does not allow the comparison.
    /// </summary>
    ComparisonNotAllowed,

    /// <summary>
    /// The comparison needs a value and there is none.
    /// </summary>
    ValueMissing,

    /// <summary>
    /// The comparison takes no value and there is one.
    /// </summary>
    ValueNotExpected,

    /// <summary>
    /// The trigger is a number and the value is not.
    /// </summary>
    ValueNotANumber,

    /// <summary>
    /// The trigger is a toggle and the value is not true or false.
    /// </summary>
    ValueNotABoolean,

    /// <summary>
    /// The property varies by segment.
    /// </summary>
    PropertyVariesBySegment,

    /// <summary>
    /// The trigger varies by segment.
    /// </summary>
    TriggerVariesBySegment,

    /// <summary>
    /// The trigger varies by language and the property does not.
    /// </summary>
    TriggerVariesByCulture,
}

/// <summary>
/// Answers whether a condition can be used on a property of a document type, as the type is now.
/// </summary>
internal static class ConditionCheck
{
    /// <summary>
    /// Checks a condition.
    /// </summary>
    /// <param name="contentType">The type the check is for, which decides what varies.</param>
    /// <param name="property">The property the condition is on.</param>
    /// <param name="condition">The condition.</param>
    /// <returns>The first problem found, or <see cref="ConditionProblem.None"/>.</returns>
    public static ConditionProblem Check(IContentType contentType, IPropertyType property, RuleCondition condition) =>
        Check(contentType, property, FindTrigger(contentType, condition), condition);

    /// <summary>
    /// Checks a condition of which the trigger is already looked up, for a caller that checks several:
    /// <see cref="IContentTypeComposition.CompositionPropertyTypes"/> copies every property each time it is read.
    /// </summary>
    /// <param name="contentType">The type the check is for, which decides what varies.</param>
    /// <param name="property">The property the condition is on.</param>
    /// <param name="trigger">The trigger; null when the type and its compositions do not have it.</param>
    /// <param name="condition">The condition.</param>
    /// <returns>The first problem found, or <see cref="ConditionProblem.None"/>.</returns>
    public static ConditionProblem Check(
        IContentType contentType,
        IPropertyType property,
        IPropertyType? trigger,
        RuleCondition condition)
    {
        if (trigger is null)
        {
            return ConditionProblem.TriggerMissing;
        }

        if (trigger.Key == property.Key)
        {
            return ConditionProblem.TriggerIsProperty;
        }

        if (VariesBySegment(contentType, property))
        {
            return ConditionProblem.PropertyVariesBySegment;
        }

        if (VariesBySegment(contentType, trigger))
        {
            return ConditionProblem.TriggerVariesBySegment;
        }

        if (VariesByCulture(contentType, trigger) && !VariesByCulture(contentType, property))
        {
            return ConditionProblem.TriggerVariesByCulture;
        }

        return CheckComparison(TriggerKinds.Of(trigger.PropertyEditorAlias), condition);
    }

    /// <summary>
    /// Finds the trigger of a condition among the properties of the type and its compositions.
    /// </summary>
    /// <param name="contentType">The document type.</param>
    /// <param name="condition">The condition.</param>
    /// <returns>The trigger, or null when there is none.</returns>
    public static IPropertyType? FindTrigger(IContentType contentType, RuleCondition condition) =>
        contentType.CompositionPropertyTypes.FirstOrDefault(property => property.Key == condition.Trigger);

    /// <summary>
    /// Answers whether a property has a value per language on this type: both the type and the property have to vary.
    /// </summary>
    /// <param name="contentType">The document type.</param>
    /// <param name="property">The property.</param>
    /// <returns>Whether the property varies by language.</returns>
    public static bool VariesByCulture(IContentType contentType, IPropertyType property) =>
        contentType.VariesByCulture() && property.VariesByCulture();

    /// <summary>
    /// Gets the message for a condition that is refused.
    /// </summary>
    /// <param name="problem">The problem.</param>
    /// <param name="rule">The name of the rule the condition belongs to.</param>
    /// <param name="property">The property the condition is on.</param>
    /// <param name="trigger">The trigger; null only when it is missing.</param>
    /// <param name="condition">The condition.</param>
    /// <returns>The message.</returns>
    public static string Message(
        ConditionProblem problem,
        string rule,
        IPropertyType property,
        IPropertyType? trigger,
        RuleCondition condition)
    {
        string reason = problem switch
        {
            ConditionProblem.TriggerMissing => "the property it depends on does not exist on this document type or its compositions",
            ConditionProblem.TriggerIsProperty => "a property cannot depend on itself",
            ConditionProblem.PropertyVariesBySegment => "a property that varies by segment cannot have this rule",
            ConditionProblem.TriggerVariesBySegment => $"'{trigger?.Alias}' varies by segment and cannot be used",
            ConditionProblem.TriggerVariesByCulture =>
                $"'{trigger?.Alias}' varies by language and '{property.Alias}' does not, so there is no single value to look at",
            ConditionProblem.ComparisonNotAllowed =>
                $"'{JsonNamingPolicy.CamelCase.ConvertName(condition.Comparison.ToString())}' cannot be used with '{trigger?.Alias}'",
            ConditionProblem.ValueMissing => "the comparison needs a value",
            ConditionProblem.ValueNotExpected => "the comparison takes no value",
            ConditionProblem.ValueNotANumber => $"'{condition.Value}' is not a number",
            ConditionProblem.ValueNotABoolean => "the value must be true or false",
            _ => throw new ArgumentOutOfRangeException(nameof(problem), problem, null),
        };

        return $"{rule} on '{property.Alias}': {reason}.";
    }

    private static bool VariesBySegment(IContentType contentType, IPropertyType property) =>
        contentType.VariesBySegment() && property.VariesBySegment();

    private static ConditionProblem CheckComparison(TriggerKind kind, RuleCondition condition)
    {
        if (!TriggerKinds.Comparisons(kind).Contains(condition.Comparison))
        {
            return ConditionProblem.ComparisonNotAllowed;
        }

        if (!TriggerKinds.NeedsValue(condition.Comparison))
        {
            return condition.Value is null ? ConditionProblem.None : ConditionProblem.ValueNotExpected;
        }

        if (string.IsNullOrWhiteSpace(condition.Value))
        {
            return ConditionProblem.ValueMissing;
        }

        return kind switch
        {
            TriggerKind.Number when !ConditionEvaluator.TryParseNumber(condition.Value, out _) => ConditionProblem.ValueNotANumber,
            TriggerKind.Boolean when condition.Value is not ("true" or "false") => ConditionProblem.ValueNotABoolean,
            _ => ConditionProblem.None,
        };
    }
}
