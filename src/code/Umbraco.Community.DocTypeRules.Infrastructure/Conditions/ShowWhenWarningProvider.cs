// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Umbraco.Cms.Core.Models;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Conditions;

/// <summary>
/// Warns about "show only when" rules that <see cref="ShowWhenContributor"/> leaves out, one warning per property.
/// </summary>
internal sealed class ShowWhenWarningProvider : IRuleWarningProvider
{
    private const string Rule = "Show only when";

    /// <inheritdoc />
    public IEnumerable<RuleWarning> GetWarnings(DocTypeRuleSet rules, IContentType contentType)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(contentType);

        Dictionary<Guid, IPropertyType>? properties = null;
        foreach ((Guid key, PropertyRules section) in rules.Properties)
        {
            RuleCondition[] conditions = [.. section.ShowWhen?.OfType<RuleCondition>() ?? []];
            if (conditions.Length == 0)
            {
                continue;
            }

            properties ??= contentType.CompositionPropertyTypes.ToDictionary(p => p.Key);
            if (properties.TryGetValue(key, out IPropertyType? property)
                && Find(contentType, property, conditions, properties) is { } warning)
            {
                yield return warning;
            }
        }
    }

    private static RuleWarning? Find(
        IContentType contentType,
        IPropertyType property,
        RuleCondition[] conditions,
        Dictionary<Guid, IPropertyType> properties)
    {
        if (!HideEligibility.CanHide(property))
        {
            return Ignored(property, "mandatory", "the property is mandatory.");
        }

        foreach (RuleCondition condition in conditions)
        {
            IPropertyType? trigger = properties.GetValueOrDefault(condition.Trigger);
            ConditionProblem problem = ConditionCheck.Check(contentType, property, trigger, condition);
            switch (problem)
            {
                case ConditionProblem.None:
                    continue;
                case ConditionProblem.TriggerMissing:
                    return Ignored(property, "triggerMissing", "the property it depends on no longer exists.");
                case ConditionProblem.ComparisonNotAllowed:
                    string comparison = JsonNamingPolicy.CamelCase.ConvertName(condition.Comparison.ToString());
                    return Ignored(
                        property,
                        "comparison",
                        $"'{comparison}' can no longer be used with '{trigger!.Alias}'. Its property editor changed.");
                case ConditionProblem.PropertyVariesBySegment:
                    return Ignored(property, "variation", "this property varies by segment.");
                case ConditionProblem.TriggerVariesBySegment:
                case ConditionProblem.TriggerVariesByCulture:
                    return Ignored(
                        property,
                        "variation",
                        $"'{trigger!.Alias}' varies by language or segment in a way this property does not.");
                default:
                    return new RuleWarning(
                        "showWhen.invalid",
                        ConditionCheck.Message(problem, Rule, property, trigger, condition),
                        PropertyKey: property.Key);
            }
        }

        return null;
    }

    private static RuleWarning Ignored(IPropertyType property, string code, string reason) =>
        new($"showWhen.{code}", $"\"{Rule}\" is ignored: {reason}", PropertyKey: property.Key);
}
