// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Groups;

/// <summary>
/// Warns about user group rules that do less than they seem to: an alias without a user group, and a hide list on a
/// mandatory property or on a tab or group that holds one. The rules tidy the screen; they are not access control.
/// </summary>
/// <param name="userGroupService">Umbraco's user groups.</param>
internal sealed class GroupRulesWarningProvider(IUserGroupService userGroupService) : IRuleWarningProvider
{
    private const string UnknownUserGroup = "unknownUserGroup";
    private const string HideIgnoredMandatory = "hideIgnoredMandatory";

    /// <inheritdoc />
    public IEnumerable<RuleWarning> GetWarnings(DocTypeRuleSet rules, IContentType contentType)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(contentType);

        List<RuleWarning> warnings = [];
        HashSet<string>? existing = null;

        void AddUnknown(IEnumerable<string> aliases, Guid? propertyKey, Guid? containerKey)
        {
            foreach (string alias in aliases.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                existing ??= this.ReadUserGroupAliases();
                if (!existing.Contains(alias))
                {
                    warnings.Add(new RuleWarning(UnknownUserGroup, $"The user group \"{alias}\" does not exist.", propertyKey, containerKey));
                }
            }
        }

        foreach ((Guid key, PropertyRules section) in rules.Properties)
        {
            if (contentType.PropertyTypes.FirstOrDefault(p => p.Key == key) is not { } property)
            {
                continue;
            }

            AddUnknown([.. section.HideForGroups ?? [], .. section.ReadOnlyForGroups ?? []], key, null);
            if (section.HideForGroups is { Count: > 0 } && !HideEligibility.CanHide(property))
            {
                warnings.Add(new RuleWarning(HideIgnoredMandatory, "This rule is ignored: the property is mandatory.", PropertyKey: key));
            }
        }

        foreach ((Guid key, ContainerRules section) in rules.Containers)
        {
            if (contentType.PropertyGroups.FirstOrDefault(g => g.Key == key) is not { } container)
            {
                continue;
            }

            AddUnknown(section.HideForGroups ?? [], null, key);
            if (section.HideForGroups is { Count: > 0 } && !HideEligibility.CanHide(container, contentType))
            {
                warnings.Add(new RuleWarning(
                    HideIgnoredMandatory,
                    "This rule is ignored: the tab or group holds a mandatory property.",
                    ContainerKey: key));
            }
        }

        return warnings;
    }

    // The interface is synchronous, so this blocks; Umbraco's implementation completes synchronously.
    private HashSet<string> ReadUserGroupAliases() =>
        userGroupService.GetAllAsync(0, int.MaxValue).GetAwaiter().GetResult()
            .Items.Select(group => group.Alias)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
