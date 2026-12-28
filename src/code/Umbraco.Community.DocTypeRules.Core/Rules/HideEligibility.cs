// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Models;

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// Decides what a rule can hide. A mandatory property stays visible: Umbraco does not publish a page while it is empty,
/// and the editor could not see which field that is. A validation pattern does not matter, as Umbraco skips it for an
/// empty value.
/// </summary>
internal static class HideEligibility
{
    /// <summary>
    /// Decides whether a property can be hidden.
    /// </summary>
    /// <param name="propertyType">The property.</param>
    /// <returns>Whether it can be hidden.</returns>
    public static bool CanHide(IPropertyType propertyType) => !propertyType.Mandatory;

    /// <summary>
    /// Decides whether a tab or group can be hidden: only when every property in it can be, those in the groups of a tab
    /// included.
    /// </summary>
    /// <param name="container">The tab or group.</param>
    /// <param name="owner">The type the container belongs to; only its own groups and properties count.</param>
    /// <returns>Whether it can be hidden.</returns>
    public static bool CanHide(PropertyGroup container, IContentTypeBase owner) =>
        owner.PropertyGroups
            .Where(group => group.Alias == container.Alias || group.GetParentAlias() == container.Alias)
            .SelectMany(group => group.PropertyTypes ?? Enumerable.Empty<IPropertyType>())
            .All(CanHide);
}
