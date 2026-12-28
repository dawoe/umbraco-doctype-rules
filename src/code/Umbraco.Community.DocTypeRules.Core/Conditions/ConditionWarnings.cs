// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Umbraco.Cms.Core.Models;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Core.Conditions;

/// <summary>
/// Says why the conditions of a property cannot be used, for the conditions that <see cref="ConditionResolver"/> does not
/// resolve.
/// </summary>
internal static class ConditionWarnings
{
    /// <summary>
    /// Finds the first problem of the conditions of a property.
    /// </summary>
    /// <param name="rule">The name of the rule in the message.</param>
    /// <param name="code">The name of the rule in the code of the warning.</param>
    /// <param name="contentType">The document type, which decides what varies.</param>
    /// <param name="property">The property the conditions are on.</param>
    /// <param name="conditions">The conditions.</param>
    /// <param name="properties">The properties of the type and its compositions, by key.</param>
    /// <returns>The warning, or null when every condition can be used.</returns>
    public static RuleWarning? Find(
        string rule,
        string code,
        IContentType contentType,
        IPropertyType property,
        IReadOnlyList<RuleCondition> conditions,
        IReadOnlyDictionary<Guid, IPropertyType> properties)
    {
        RuleWarning Ignored(string problemCode, string reason) => ConditionWarnings.Ignored(rule, code, property, problemCode, reason);

        foreach (RuleCondition condition in conditions)
        {
            IPropertyType? trigger = properties.GetValueOrDefault(condition.Trigger);
            ConditionProblem problem = ConditionCheck.Check(contentType, property, trigger, condition);
            switch (problem)
            {
                case ConditionProblem.None:
                    continue;
                case ConditionProblem.TriggerMissing:
                    return Ignored("triggerMissing", "the property it depends on no longer exists.");
                case ConditionProblem.ComparisonNotAllowed:
                    string comparison = JsonNamingPolicy.CamelCase.ConvertName(condition.Comparison.ToString());
                    return Ignored(
                        "comparison",
                        $"'{comparison}' can no longer be used with '{trigger!.Alias}'. Its property editor changed.");
                case ConditionProblem.PropertyVariesBySegment:
                    return Ignored("variation", "this property varies by segment.");
                case ConditionProblem.TriggerVariesBySegment:
                case ConditionProblem.TriggerVariesByCulture:
                    return Ignored(
                        "variation",
                        $"'{trigger!.Alias}' varies by language or segment in a way this property does not.");
                default:
                    return new RuleWarning(
                        $"{code}.invalid",
                        ConditionCheck.Message(problem, rule, property, trigger, condition),
                        PropertyKey: property.Key);
            }
        }

        return null;
    }

    /// <summary>
    /// Builds the warning that the rule of a property is ignored.
    /// </summary>
    /// <param name="rule">The name of the rule in the message.</param>
    /// <param name="code">The name of the rule in the code of the warning.</param>
    /// <param name="property">The property the rule is on.</param>
    /// <param name="problemCode">The name of the problem in the code of the warning.</param>
    /// <param name="reason">Why the rule is ignored, as the end of a sentence.</param>
    /// <returns>The warning.</returns>
    public static RuleWarning Ignored(string rule, string code, IPropertyType property, string problemCode, string reason) =>
        new($"{code}.{problemCode}", $"\"{rule}\" is ignored: {reason}", PropertyKey: property.Key);
}
