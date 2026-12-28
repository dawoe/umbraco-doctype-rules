// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Models;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Conditions;

/// <summary>
/// Resolves the "show only when" rules for the content editor. A rule that cannot be used is left out, so the property
/// shows; <see cref="ShowWhenWarningProvider"/> says why.
/// </summary>
internal sealed class ShowWhenContributor : IEffectiveRulesContributor
{
    /// <inheritdoc />
    public void Apply(EffectiveRules effective, EffectiveRulesContext context)
    {
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(context);

        // Reading the composed properties copies every one of them, so it happens once and only when there is a rule.
        Dictionary<Guid, IPropertyType>? properties = null;
        foreach ((Guid key, PropertyRules section) in context.Properties)
        {
            RuleCondition[] conditions = [.. section.ShowWhen?.OfType<RuleCondition>() ?? []];
            if (conditions.Length == 0)
            {
                continue;
            }

            properties ??= context.ContentType.CompositionPropertyTypes.ToDictionary(p => p.Key);
            if (!properties.TryGetValue(key, out IPropertyType? property)
                || !HideEligibility.CanHide(property)
                || Resolve(context.ContentType, property, conditions, properties) is not { } resolved)
            {
                continue;
            }

            if (!effective.Properties.TryGetValue(key, out EffectivePropertyRules? rules))
            {
                rules = new EffectivePropertyRules();
                effective.Properties[key] = rules;
            }

            rules.ShowWhen = resolved;
        }
    }

    // All or nothing: without one of its conditions a property could be hidden when it should show.
    private static List<EffectiveCondition>? Resolve(
        IContentType contentType,
        IPropertyType property,
        RuleCondition[] conditions,
        Dictionary<Guid, IPropertyType> properties)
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
