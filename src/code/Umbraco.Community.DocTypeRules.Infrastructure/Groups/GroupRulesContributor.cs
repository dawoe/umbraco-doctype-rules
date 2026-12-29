// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Models;
using Umbraco.Community.DocTypeRules.Core.Groups;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Groups;

/// <summary>
/// Turns the user group lists of property and container rules into what is hidden and read-only for the current user. A
/// rule applies when at least one of the user's groups is listed. This tidies the screen; it is not access control.
/// </summary>
internal sealed class GroupRulesContributor : IEffectiveRulesContributor
{
    /// <inheritdoc />
    public void Apply(EffectiveRules effective, EffectiveRulesContext context)
    {
        ArgumentNullException.ThrowIfNull(effective);
        ArgumentNullException.ThrowIfNull(context);

        foreach ((Guid key, PropertyRules rules) in context.Properties)
        {
            bool hide = GroupAliases.AppliesTo(rules.HideForGroups, context.UserGroupAliases);
            bool readOnly = GroupAliases.AppliesTo(rules.ReadOnlyForGroups, context.UserGroupAliases);
            if (!hide && !readOnly)
            {
                continue;
            }

            if (!effective.Properties.TryGetValue(key, out EffectivePropertyRules? section))
            {
                section = new EffectivePropertyRules();
                effective.Properties[key] = section;
            }

            // Only ever adds a restriction, so one that another contributor set stays.
            section.Hidden |= hide && section.CanHide != false && !HideEligibility.HasMandatoryWhen(rules);
            section.ReadOnly |= readOnly;
        }

        foreach ((Guid key, ContainerRules rules) in context.Containers)
        {
            if (!GroupAliases.AppliesTo(rules.HideForGroups, context.UserGroupAliases) || !CanHide(key, context.ContentType, context.Properties))
            {
                continue;
            }

            if (!effective.Containers.TryGetValue(key, out EffectiveContainerRules? section))
            {
                section = new EffectiveContainerRules();
                effective.Containers[key] = section;
            }

            section.Hidden = true;
        }
    }

    // A container is judged by the type that has it: the document type or one of its compositions, nested ones included.
    // Without such a type nothing is hidden.
    private static bool CanHide(
        Guid containerKey,
        IContentTypeComposition type,
        IReadOnlyDictionary<Guid, PropertyRules> properties)
    {
        if (type.PropertyGroups.FirstOrDefault(group => group.Key == containerKey) is { } container)
        {
            return HideEligibility.CanHide(container, type, properties);
        }

        return type.ContentTypeComposition.Any(composition => CanHide(containerKey, composition, properties));
    }
}
