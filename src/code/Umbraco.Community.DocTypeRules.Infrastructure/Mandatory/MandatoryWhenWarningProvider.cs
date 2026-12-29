// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Models;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;

/// <summary>
/// Warns about "mandatory when" rules that <see cref="MandatoryWhenContributor"/> leaves out, one warning per property.
/// </summary>
internal sealed class MandatoryWhenWarningProvider : IRuleWarningProvider
{
    private const string Rule = "Mandatory when";
    private const string Code = "mandatoryWhen";

    /// <inheritdoc />
    public IEnumerable<RuleWarning> GetWarnings(DocTypeRuleSet rules, IContentType contentType)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(contentType);

        Dictionary<Guid, IPropertyType>? properties = null;
        foreach ((Guid key, PropertyRules section) in rules.Properties)
        {
            RuleCondition[] conditions = [.. section.MandatoryWhen?.OfType<RuleCondition>() ?? []];
            if (conditions.Length == 0)
            {
                continue;
            }

            properties ??= contentType.CompositionPropertyTypes.ToDictionary(p => p.Key);
            if (!properties.TryGetValue(key, out IPropertyType? property))
            {
                continue;
            }

            RuleWarning? warning = property.Mandatory
                ? ConditionWarnings.Ignored(Rule, Code, property, "mandatory", "the property is mandatory in Umbraco.")
                : ConditionWarnings.Find(Rule, Code, contentType, property, conditions, properties);
            if (warning is not null)
            {
                yield return warning;
            }
        }
    }
}
