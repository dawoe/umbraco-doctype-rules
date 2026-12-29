// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Models;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;

/// <summary>
/// Resolves the "mandatory when" rules, for the check on the server and for the content editor. A rule that cannot be used
/// is left out, so the property is not mandatory; <see cref="MandatoryWhenWarningProvider"/> says why.
/// </summary>
internal sealed class MandatoryWhenContributor : IEffectiveRulesContributor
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
            RuleCondition[] conditions = [.. section.MandatoryWhen?.OfType<RuleCondition>() ?? []];
            if (conditions.Length == 0)
            {
                continue;
            }

            // Umbraco itself checks a property that is always mandatory.
            properties ??= context.ContentType.CompositionPropertyTypes.ToDictionary(p => p.Key);
            if (!properties.TryGetValue(key, out IPropertyType? property)
                || property.Mandatory
                || ConditionResolver.Resolve(context.ContentType, property, conditions, properties) is not { } resolved)
            {
                continue;
            }

            if (!effective.Properties.TryGetValue(key, out EffectivePropertyRules? rules))
            {
                rules = new EffectivePropertyRules();
                effective.Properties[key] = rules;
            }

            rules.MandatoryWhen = resolved;
        }
    }
}
