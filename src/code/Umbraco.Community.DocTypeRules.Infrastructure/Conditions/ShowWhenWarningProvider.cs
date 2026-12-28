// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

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
    private const string Code = "showWhen";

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
            if (!properties.TryGetValue(key, out IPropertyType? property))
            {
                continue;
            }

            RuleWarning? warning = HideEligibility.CanHide(property)
                ? ConditionWarnings.Find(Rule, Code, contentType, property, conditions, properties)
                : ConditionWarnings.Ignored(Rule, Code, property, "mandatory", "the property is mandatory.");
            if (warning is not null)
            {
                yield return warning;
            }
        }
    }
}
