// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.Options;
using Moq;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Strings;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Groups;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Groups;

/// <summary>
/// Tests for <see cref="GroupRulesContributor"/>.
/// </summary>
[TestFixture]
internal sealed class GroupRulesContributorTests
{
    private static readonly DefaultShortStringHelper ShortStringHelper = new(Options.Create(new RequestHandlerSettings()));

    /// <summary>
    /// A user in a listed group does not see the property; another user does.
    /// </summary>
    /// <param name="userGroup">The group of the user.</param>
    /// <param name="hidden">Whether the property is hidden.</param>
    [TestCase("editor", true)]
    [TestCase("writer", false)]
    public void A_property_is_hidden_for_a_listed_group_only(string userGroup, bool hidden)
    {
        var key = Guid.NewGuid();
        EffectiveRules effective = Effective(properties: new() { [key] = new() });

        Apply(effective, [userGroup], properties: new() { [key] = new() { HideForGroups = ["editor"] } });

        Assert.Multiple(() =>
        {
            Assert.That(effective.Properties[key].Hidden, Is.EqualTo(hidden));
            Assert.That(effective.Properties[key].ReadOnly, Is.False);
        });
    }

    /// <summary>
    /// The groups of a user add up: a property can be both hidden and read-only.
    /// </summary>
    [Test]
    public void A_user_in_two_groups_gets_both_restrictions()
    {
        var key = Guid.NewGuid();
        EffectiveRules effective = Effective(properties: new() { [key] = new() });

        Apply(
            effective,
            ["editor", "writer"],
            properties: new() { [key] = new() { HideForGroups = ["editor"], ReadOnlyForGroups = ["writer"] } });

        Assert.Multiple(() =>
        {
            Assert.That(effective.Properties[key].Hidden, Is.True);
            Assert.That(effective.Properties[key].ReadOnly, Is.True);
        });
    }

    /// <summary>
    /// Aliases are compared ignoring case.
    /// </summary>
    [Test]
    public void The_casing_of_an_alias_does_not_matter()
    {
        var key = Guid.NewGuid();
        EffectiveRules effective = Effective(properties: new() { [key] = new() });

        Apply(effective, ["Editor"], properties: new() { [key] = new() { ReadOnlyForGroups = ["EDITOR"] } });

        Assert.That(effective.Properties[key].ReadOnly, Is.True);
    }

    /// <summary>
    /// A property that cannot be hidden stays visible, and can still be read-only.
    /// </summary>
    [Test]
    public void A_property_that_cannot_be_hidden_can_be_read_only()
    {
        var key = Guid.NewGuid();
        EffectiveRules effective = Effective(properties: new() { [key] = new() { CanHide = false } });

        Apply(
            effective,
            ["editor"],
            properties: new() { [key] = new() { HideForGroups = ["editor"], ReadOnlyForGroups = ["editor"] } });

        Assert.Multiple(() =>
        {
            Assert.That(effective.Properties[key].Hidden, Is.False);
            Assert.That(effective.Properties[key].ReadOnly, Is.True);
            Assert.That(effective.Properties[key].CanHide, Is.False);
        });
    }

    /// <summary>
    /// A tab or group is hidden unless it holds a mandatory property, a tab also in one of its groups.
    /// </summary>
    /// <param name="container">The alias of the container that is hidden.</param>
    /// <param name="mandatoryIn">The alias of the group with the mandatory property, or null for none.</param>
    /// <param name="hidden">Whether the container is hidden.</param>
    [TestCase("group", null, true)]
    [TestCase("group", "group", false)]
    [TestCase("tab", null, true)]
    [TestCase("tab", "tab/group", false)]
    public void A_container_with_a_mandatory_property_stays_visible(string container, string? mandatoryIn, bool hidden)
    {
        PropertyGroup tab = Group("tab", PropertyGroupType.Tab, mandatory: false);
        PropertyGroup child = Group("tab/group", PropertyGroupType.Group, mandatory: mandatoryIn == "tab/group");
        PropertyGroup group = Group("group", PropertyGroupType.Group, mandatory: mandatoryIn == "group");
        Guid key = (container == "tab" ? tab : group).Key;
        EffectiveRules effective = Effective();

        Apply(effective, ["editor"], containers: Hide(key), type: Type([tab, child, group]));

        Assert.That(effective.Containers.TryGetValue(key, out EffectiveContainerRules? section) && section.Hidden, Is.EqualTo(hidden));
    }

    /// <summary>
    /// A tab or group of a composition, also of a nested one, is judged by the properties of the type that has it.
    /// </summary>
    /// <param name="mandatory">Whether the group of the composition holds a mandatory property.</param>
    [TestCase(false)]
    [TestCase(true)]
    public void A_container_of_a_composition_is_judged_by_its_own_type(bool mandatory)
    {
        PropertyGroup composed = Group("shared", PropertyGroupType.Group, mandatory);
        PropertyGroup own = Group("shared", PropertyGroupType.Group, !mandatory);
        IContentType nested = Type([composed]);
        IContentType composition = Type([], nested);
        EffectiveRules effective = Effective();

        Apply(effective, ["editor"], containers: Hide(composed.Key), type: Type([own], composition));

        Assert.That(
            effective.Containers.TryGetValue(composed.Key, out EffectiveContainerRules? section) && section.Hidden,
            Is.EqualTo(!mandatory));
    }

    /// <summary>
    /// A container that neither the type nor a composition has is not hidden.
    /// </summary>
    [Test]
    public void A_container_without_an_owner_is_not_hidden()
    {
        var key = Guid.NewGuid();
        EffectiveRules effective = Effective(containers: new() { [key] = new() });

        Apply(effective, ["editor"], containers: Hide(key));

        Assert.That(effective.Containers[key].Hidden, Is.False);
    }

    /// <summary>
    /// A property or container without an effective entry gets one when a rule applies.
    /// </summary>
    [Test]
    public void A_missing_entry_is_added()
    {
        var property = Guid.NewGuid();
        PropertyGroup group = Group("group", PropertyGroupType.Group, mandatory: false);
        EffectiveRules effective = Effective();

        Apply(
            effective,
            ["editor"],
            properties: new() { [property] = new() { HideForGroups = ["editor"] } },
            containers: Hide(group.Key),
            type: Type([group]));

        Assert.Multiple(() =>
        {
            Assert.That(effective.Properties[property].Hidden, Is.True);
            Assert.That(effective.Containers[group.Key].Hidden, Is.True);
        });
    }

    /// <summary>
    /// The stored sections are shared by the document types of one request, so they are only read.
    /// </summary>
    [Test]
    public void The_stored_sections_are_not_changed()
    {
        var property = Guid.NewGuid();
        PropertyGroup group = Group("group", PropertyGroupType.Group, mandatory: false);
        List<string> hide = ["editor"];
        List<string> readOnly = ["writer"];
        List<string> containerHide = ["editor"];
        Dictionary<Guid, PropertyRules> properties = new() { [property] = new() { HideForGroups = hide, ReadOnlyForGroups = readOnly } };
        Dictionary<Guid, ContainerRules> containers = new() { [group.Key] = new() { HideForGroups = containerHide } };
        string before = JsonSerializer.Serialize(new { properties, containers });

        Apply(Effective(), ["editor", "writer"], properties, containers, Type([group]));

        Assert.Multiple(() =>
        {
            Assert.That(properties[property].HideForGroups, Is.SameAs(hide));
            Assert.That(properties[property].ReadOnlyForGroups, Is.SameAs(readOnly));
            Assert.That(containers[group.Key].HideForGroups, Is.SameAs(containerHide));
            Assert.That(JsonSerializer.Serialize(new { properties, containers }), Is.EqualTo(before));
        });
    }

    /// <summary>
    /// A property with a "mandatory when" rule stays visible, and so does the tab or group that holds it: an editor could
    /// not fill it in. It can still be read-only.
    /// </summary>
    [Test]
    public void A_property_with_a_mandatory_when_rule_and_its_containers_stay_visible()
    {
        PropertyGroup tab = Group("tab", PropertyGroupType.Tab, mandatory: false);
        PropertyGroup child = Group("tab/group", PropertyGroupType.Group, mandatory: false);
        PropertyGroup other = Group("group", PropertyGroupType.Group, mandatory: false);
        Guid property = child.PropertyTypes!.Single().Key = Guid.NewGuid();
        other.PropertyTypes!.Single().Key = Guid.NewGuid();
        EffectiveRules effective = Effective(properties: new() { [property] = new() });

        Apply(
            effective,
            ["editor"],
            properties: new()
            {
                [property] = new()
                {
                    HideForGroups = ["editor"],
                    ReadOnlyForGroups = ["editor"],
                    MandatoryWhen = [new() { Trigger = Guid.NewGuid() }],
                },
            },
            containers: new()
            {
                [tab.Key] = new() { HideForGroups = ["editor"] },
                [child.Key] = new() { HideForGroups = ["editor"] },
                [other.Key] = new() { HideForGroups = ["editor"] },
            },
            type: Type([tab, child, other]));

        Assert.Multiple(() =>
        {
            Assert.That(effective.Properties[property].Hidden, Is.False);
            Assert.That(effective.Properties[property].ReadOnly, Is.True);
            Assert.That(effective.Properties[property].CanHide, Is.Null);
            Assert.That(effective.Containers.Where(pair => pair.Value.Hidden).Select(pair => pair.Key), Is.EqualTo(new[] { other.Key }));
        });
    }

    private static void Apply(
        EffectiveRules effective,
        string[] userGroups,
        Dictionary<Guid, PropertyRules>? properties = null,
        Dictionary<Guid, ContainerRules>? containers = null,
        IContentType? type = null) =>
        new GroupRulesContributor().Apply(
            effective,
            new EffectiveRulesContext(type ?? Type([]), userGroups, properties ?? [], containers ?? []));

    private static EffectiveRules Effective(
        Dictionary<Guid, EffectivePropertyRules>? properties = null,
        Dictionary<Guid, EffectiveContainerRules>? containers = null) =>
        new(Guid.NewGuid(), new DocumentRules(), properties ?? [], containers ?? []);

    private static Dictionary<Guid, ContainerRules> Hide(Guid key) => new() { [key] = new() { HideForGroups = ["editor"] } };

    private static IContentType Type(PropertyGroup[] groups, params IContentType[] compositions)
    {
        var own = new PropertyGroupCollection(groups.ToList());
        var type = new Mock<IContentType>();
        type.SetupGet(t => t.PropertyGroups).Returns(own);
        type.SetupGet(t => t.CompositionPropertyGroups)
            .Returns([.. groups, .. compositions.SelectMany(composition => composition.CompositionPropertyGroups)]);
        type.SetupGet(t => t.ContentTypeComposition).Returns(compositions);
        return type.Object;
    }

    private static PropertyGroup Group(string alias, PropertyGroupType groupType, bool mandatory)
    {
        var property = new PropertyType(ShortStringHelper, "Umbraco.TextBox", ValueStorageType.Nvarchar)
        {
            Alias = "in" + alias.Replace("/", string.Empty, StringComparison.Ordinal),
            Name = alias,
            Mandatory = mandatory,
        };
        return new PropertyGroup(new PropertyTypeCollection(false, [property]))
        {
            Key = Guid.NewGuid(),
            Alias = alias,
            Name = alias,
            Type = groupType,
        };
    }
}
