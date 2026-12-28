// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Models;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Core.Conditions;

/// <summary>
/// Turns the stored conditions of a property into what is needed to evaluate them.
/// </summary>
internal static class ConditionResolver
{
    /// <summary>
    /// Resolves the conditions of a property. All or nothing: a rule without one of its conditions could apply when it
    /// should not.
    /// </summary>
    /// <param name="contentType">The document type, which decides what varies.</param>
    /// <param name="property">The property the conditions are on.</param>
    /// <param name="conditions">The conditions.</param>
    /// <param name="properties">The properties of the type and its compositions, by key.</param>
    /// <returns>The resolved conditions, or null when one of them cannot be used.</returns>
    public static List<EffectiveCondition>? Resolve(
        IContentType contentType,
        IPropertyType property,
        IReadOnlyList<RuleCondition> conditions,
        IReadOnlyDictionary<Guid, IPropertyType> properties)
    {
        List<EffectiveCondition> resolved = [];
        foreach (RuleCondition condition in conditions)
        {
            IPropertyType? trigger = properties.GetValueOrDefault(condition.Trigger);
            if (ConditionCheck.Check(contentType, property, trigger, condition) != ConditionProblem.None)
            {
                return null;
            }

            resolved.Add(new EffectiveCondition
            {
                TriggerAlias = trigger!.Alias,
                Kind = TriggerKinds.Of(trigger.PropertyEditorAlias),
                Comparison = condition.Comparison,
                Value = condition.Value,
                VariesByCulture = ConditionCheck.VariesByCulture(contentType, property),
                TriggerVariesByCulture = ConditionCheck.VariesByCulture(contentType, trigger),
            });
        }

        return resolved;
    }
}
