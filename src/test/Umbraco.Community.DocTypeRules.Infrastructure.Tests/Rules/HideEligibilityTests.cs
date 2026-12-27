// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Strings;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Rules;

/// <summary>
/// Tests for <see cref="HideEligibility"/>.
/// </summary>
[TestFixture]
internal sealed class HideEligibilityTests
{
    private static readonly DefaultShortStringHelper ShortStringHelper = new(Options.Create(new RequestHandlerSettings()));

    /// <summary>
    /// Only a mandatory property cannot be hidden: Umbraco skips the pattern of an empty value.
    /// </summary>
    /// <param name="mandatory">Whether the property is mandatory.</param>
    /// <param name="pattern">The validation pattern.</param>
    /// <param name="expected">Whether the property can be hidden.</param>
    [TestCase(false, null, true)]
    [TestCase(false, "^[a-z]+$", true)]
    [TestCase(true, null, false)]
    [TestCase(true, "^[a-z]+$", false)]
    public void A_property_can_be_hidden_unless_it_is_mandatory(bool mandatory, string? pattern, bool expected)
    {
        PropertyType property = Property("title", mandatory);
        property.ValidationRegExp = pattern;

        Assert.That(HideEligibility.CanHide(property), Is.EqualTo(expected));
    }

    /// <summary>
    /// A tab or group can be hidden unless it holds a mandatory property, directly or in a group of the tab.
    /// </summary>
    /// <param name="container">The alias of the container that is hidden.</param>
    /// <param name="mandatoryIn">The alias of the container with the mandatory property, or null for none.</param>
    /// <param name="expected">Whether the container can be hidden.</param>
    [TestCase("empty", "group", true)]
    [TestCase("group", null, true)]
    [TestCase("group", "group", false)]
    [TestCase("tab", "tab", false)]
    [TestCase("tab", "tab/group", false)]
    [TestCase("tab/group", "tab/group", false)]
    [TestCase("tab/group", "tab", true)]
    [TestCase("tab", "group", true)]
    [TestCase("tab", "tabTwo/group", true)]
    [TestCase("group", "tab/group", true)]
    public void A_container_can_be_hidden_unless_it_holds_a_mandatory_property(string container, string? mandatoryIn, bool expected)
    {
        var owner = new ContentType(ShortStringHelper, -1) { Alias = "page", Name = "page" };
        foreach (string alias in new[] { "empty", "group", "tab", "tab/group", "tabTwo", "tabTwo/group" })
        {
            owner.PropertyGroups.Add(new PropertyGroup(false)
            {
                Alias = alias,
                Name = alias,
                Type = alias.StartsWith("tab", StringComparison.Ordinal) && !alias.Contains('/', StringComparison.Ordinal)
                    ? PropertyGroupType.Tab
                    : PropertyGroupType.Group,
            });

            if (alias != "empty")
            {
                PropertyType property = Property("in" + alias.Replace("/", string.Empty, StringComparison.Ordinal), alias == mandatoryIn);
                Assert.That(owner.AddPropertyType(property, alias), Is.True);
            }
        }

        Assert.That(HideEligibility.CanHide(owner.PropertyGroups[container], owner), Is.EqualTo(expected));
    }

    private static PropertyType Property(string alias, bool mandatory) =>
        new(ShortStringHelper, "Umbraco.TextBox", ValueStorageType.Nvarchar) { Alias = alias, Name = alias, Mandatory = mandatory };
}
