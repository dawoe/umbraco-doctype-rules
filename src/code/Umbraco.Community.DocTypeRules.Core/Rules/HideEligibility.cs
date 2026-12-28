// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Models;

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// Decides what a rule can hide. A mandatory property stays visible: Umbraco does not publish a page while it is empty,
/// and the editor could not see which field that is. A validation pattern does not matter, as Umbraco skips it for an
/// empty value. A property with a "mandatory when" rule can be hidden by "show only when", as it is not mandatory while
/// that hides it, but not for a user group.
/// </summary>
internal static class HideEligibility
{
    /// <summary>
    /// Decides whether a property can be hidden, for the rules that look only at what Umbraco makes mandatory.
    /// </summary>
    /// <param name="propertyType">The property.</param>
    /// <returns>Whether it can be hidden.</returns>
    public static bool CanHide(IPropertyType propertyType) => !propertyType.Mandatory;

    /// <summary>
    /// Answers whether a property has a "mandatory when" rule, also one that cannot be used now.
    /// </summary>
    /// <param name="rules">The stored rules of the property; null when it has none.</param>
    /// <returns>Whether there is such a rule.</returns>
    public static bool HasMandatoryWhen(PropertyRules? rules) =>
        rules?.MandatoryWhen?.Exists(condition => condition is not null) == true;

    /// <summary>
    /// Decides whether a property can be hidden for a user group.
    /// </summary>
    /// <param name="propertyType">The property.</param>
    /// <param name="rules">The stored rules of the property; null when it has none.</param>
    /// <returns>Whether it can be hidden.</returns>
    public static bool CanHideForGroups(IPropertyType propertyType, PropertyRules? rules) =>
        CanHide(propertyType) && !HasMandatoryWhen(rules);

    /// <summary>
    /// Decides whether a tab or group can be hidden for a user group: only when every property in it can be, those in the
    /// groups of a tab included.
    /// </summary>
    /// <param name="container">The tab or group.</param>
    /// <param name="owner">The type the container belongs to; only its own groups and properties count.</param>
    /// <param name="rules">The stored rules of the properties, by key.</param>
    /// <returns>Whether it can be hidden.</returns>
    public static bool CanHide(PropertyGroup container, IContentTypeBase owner, IReadOnlyDictionary<Guid, PropertyRules> rules) =>
        owner.PropertyGroups
            .Where(group => group.Alias == container.Alias || group.GetParentAlias() == container.Alias)
            .SelectMany(group => group.PropertyTypes ?? Enumerable.Empty<IPropertyType>())
            .All(property => CanHideForGroups(property, rules.GetValueOrDefault(property.Key)));
}
