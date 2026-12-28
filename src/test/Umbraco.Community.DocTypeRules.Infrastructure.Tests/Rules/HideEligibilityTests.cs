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

        Assert.That(
            HideEligibility.CanHide(owner.PropertyGroups[container], owner, new Dictionary<Guid, PropertyRules>()),
            Is.EqualTo(expected));
    }

    /// <summary>
    /// A property is hidden for user groups only when it is not mandatory in Umbraco and has no "mandatory when" rule.
    /// "Show only when" does not look at that rule.
    /// </summary>
    /// <param name="mandatory">Whether the property is mandatory in Umbraco.</param>
    /// <param name="hasRule">Whether the property has a "mandatory when" rule.</param>
    /// <param name="expected">Whether the property can be hidden for user groups.</param>
    [TestCase(false, false, true)]
    [TestCase(false, true, false)]
    [TestCase(true, false, false)]
    [TestCase(true, true, false)]
    public void A_property_can_be_hidden_for_groups_unless_it_can_be_mandatory(bool mandatory, bool hasRule, bool expected)
    {
        PropertyType property = Property("title", mandatory);
        PropertyRules rules = hasRule ? MandatoryWhen() : new PropertyRules { HideForGroups = ["editor"] };

        Assert.Multiple(() =>
        {
            Assert.That(HideEligibility.CanHideForGroups(property, rules), Is.EqualTo(expected));
            Assert.That(HideEligibility.CanHide(property), Is.EqualTo(!mandatory));
        });
    }

    /// <summary>
    /// A rule counts when it is stored, also when it cannot be used; no section, no list and only null entries are no rule.
    /// </summary>
    [Test]
    public void A_stored_mandatory_when_rule_counts()
    {
        Assert.Multiple(() =>
        {
            Assert.That(HideEligibility.HasMandatoryWhen(MandatoryWhen()), Is.True);
            Assert.That(HideEligibility.HasMandatoryWhen(null), Is.False);
            Assert.That(HideEligibility.HasMandatoryWhen(new PropertyRules()), Is.False);
            Assert.That(HideEligibility.HasMandatoryWhen(new PropertyRules { MandatoryWhen = [null!] }), Is.False);
            Assert.That(HideEligibility.CanHideForGroups(Property("title", mandatory: false), null), Is.True);
        });
    }

    /// <summary>
    /// A tab or group that holds a property with a "mandatory when" rule cannot be hidden, a tab also when a group in it does.
    /// </summary>
    /// <param name="container">The alias of the container that is hidden.</param>
    /// <param name="expected">Whether the container can be hidden.</param>
    [TestCase("tab", false)]
    [TestCase("tab/group", false)]
    [TestCase("group", true)]
    public void A_container_with_a_mandatory_when_rule_in_it_cannot_be_hidden(string container, bool expected)
    {
        var owner = new ContentType(ShortStringHelper, -1) { Alias = "page", Name = "page" };
        owner.PropertyGroups.Add(new PropertyGroup(false) { Alias = "tab", Name = "tab", Type = PropertyGroupType.Tab });
        owner.PropertyGroups.Add(new PropertyGroup(false) { Alias = "tab/group", Name = "group", Type = PropertyGroupType.Group });
        owner.PropertyGroups.Add(new PropertyGroup(false) { Alias = "group", Name = "group", Type = PropertyGroupType.Group });
        PropertyType conditional = Property("conditional", mandatory: false);
        conditional.Key = Guid.NewGuid();
        PropertyType plain = Property("plain", mandatory: false);
        plain.Key = Guid.NewGuid();
        Assert.That(owner.AddPropertyType(conditional, "tab/group"), Is.True);
        Assert.That(owner.AddPropertyType(plain, "group"), Is.True);
        var rules = new Dictionary<Guid, PropertyRules> { [conditional.Key] = MandatoryWhen(), [plain.Key] = new() };

        Assert.That(HideEligibility.CanHide(owner.PropertyGroups[container], owner, rules), Is.EqualTo(expected));
    }

    private static PropertyRules MandatoryWhen() => new() { MandatoryWhen = [new() { Trigger = Guid.NewGuid() }] };

    private static PropertyType Property(string alias, bool mandatory) =>
        new(ShortStringHelper, "Umbraco.TextBox", ValueStorageType.Nvarchar) { Alias = alias, Name = alias, Mandatory = mandatory };
}
