// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Options;
using Moq;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Groups;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Groups;

/// <summary>
/// Tests for <see cref="GroupRulesWarningProvider"/>.
/// </summary>
[TestFixture]
internal sealed class GroupRulesWarningProviderTests
{
    private static readonly DefaultShortStringHelper ShortStringHelper = new(Options.Create(new RequestHandlerSettings()));

    private Mock<IUserGroupService> userGroupService = null!;

    /// <summary>
    /// The only user group that exists is <c>editor</c>.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        var group = new Mock<IUserGroup>();
        group.SetupGet(g => g.Alias).Returns("editor");
        this.userGroupService = new Mock<IUserGroupService>();
        this.userGroupService.Setup(s => s.GetAllAsync(0, int.MaxValue))
            .ReturnsAsync(new PagedModel<IUserGroup> { Items = [group.Object], Total = 1 });
    }

    /// <summary>
    /// An alias without a user group is named once per property, also when both lists have it.
    /// </summary>
    [Test]
    public void An_unknown_alias_on_a_property_is_named_once()
    {
        IContentType type = Type(mandatory: false);
        Guid key = type.PropertyTypes.Single().Key;

        IEnumerable<RuleWarning> warnings = this.Warnings(
            type,
            properties: new() { [key] = new() { HideForGroups = ["gone", "editor"], ReadOnlyForGroups = ["GONE", "other"] } });

        Assert.That(
            warnings,
            Is.EqualTo(new[]
            {
                new RuleWarning("unknownUserGroup", "The user group \"gone\" does not exist.", PropertyKey: key),
                new RuleWarning("unknownUserGroup", "The user group \"other\" does not exist.", PropertyKey: key),
            }));
    }

    /// <summary>
    /// An alias without a user group on a tab or group is named with the key of the container.
    /// </summary>
    [Test]
    public void An_unknown_alias_on_a_container_is_named()
    {
        IContentType type = Type(mandatory: false);
        Guid key = type.PropertyGroups.Single().Key;

        IEnumerable<RuleWarning> warnings = this.Warnings(type, containers: new() { [key] = new() { HideForGroups = ["gone"] } });

        Assert.That(
            warnings,
            Is.EqualTo(new[] { new RuleWarning("unknownUserGroup", "The user group \"gone\" does not exist.", ContainerKey: key) }));
    }

    /// <summary>
    /// Aliases are compared ignoring case.
    /// </summary>
    [Test]
    public void The_casing_of_an_alias_does_not_matter()
    {
        IContentType type = Type(mandatory: false);

        IEnumerable<RuleWarning> warnings = this.Warnings(
            type,
            properties: new() { [type.PropertyTypes.Single().Key] = new() { HideForGroups = ["EDITOR"] } },
            containers: new() { [type.PropertyGroups.Single().Key] = new() { HideForGroups = ["Editor"] } });

        Assert.That(warnings, Is.Empty);
    }

    /// <summary>
    /// A hide list on a mandatory property has no effect, and neither has one on the tab or group that holds it.
    /// </summary>
    [Test]
    public void A_hide_list_on_something_mandatory_is_ignored()
    {
        IContentType type = Type(mandatory: true);
        Guid property = type.PropertyTypes.Single().Key;
        Guid container = type.PropertyGroups.Single().Key;

        IEnumerable<RuleWarning> warnings = this.Warnings(
            type,
            properties: new() { [property] = new() { HideForGroups = ["editor"] } },
            containers: new() { [container] = new() { HideForGroups = ["editor"] } });

        Assert.That(
            warnings,
            Is.EqualTo(new[]
            {
                new RuleWarning("hideIgnoredMandatory", "This rule is ignored: the property is mandatory.", PropertyKey: property),
                new RuleWarning(
                    "hideIgnoredMandatory",
                    "This rule is ignored: the tab or group holds a mandatory property.",
                    ContainerKey: container),
            }));
    }

    /// <summary>
    /// A hide list on a property with a "mandatory when" rule has no effect, and neither has one on the tab or group that
    /// holds it. What Umbraco makes mandatory is warned about as such, once.
    /// </summary>
    /// <param name="mandatory">Whether the property is mandatory in Umbraco too.</param>
    /// <param name="code">The code of both warnings.</param>
    /// <param name="propertyMessage">The warning on the property.</param>
    /// <param name="containerMessage">The warning on the group.</param>
    [TestCase(
        false,
        "hideIgnoredMandatoryWhen",
        "This rule is ignored: the property has a \"mandatory when\" rule.",
        "This rule is ignored: the tab or group holds a property with a \"mandatory when\" rule.")]
    [TestCase(
        true,
        "hideIgnoredMandatory",
        "This rule is ignored: the property is mandatory.",
        "This rule is ignored: the tab or group holds a mandatory property.")]
    public void A_hide_list_with_a_mandatory_when_rule_is_ignored(
        bool mandatory,
        string code,
        string propertyMessage,
        string containerMessage)
    {
        IContentType type = Type(mandatory);
        Guid property = type.PropertyTypes.Single().Key;
        Guid container = type.PropertyGroups.Single().Key;

        IEnumerable<RuleWarning> warnings = this.Warnings(
            type,
            properties: new() { [property] = new() { HideForGroups = ["editor"], MandatoryWhen = [new() { Trigger = Guid.NewGuid() }] } },
            containers: new() { [container] = new() { HideForGroups = ["editor"] } });

        Assert.That(
            warnings,
            Is.EqualTo(new[]
            {
                new RuleWarning(code, propertyMessage, PropertyKey: property),
                new RuleWarning(code, containerMessage, ContainerKey: container),
            }));
    }

    /// <summary>
    /// A "mandatory when" rule without a hide list gives no warning; a read-only list goes with it.
    /// </summary>
    [Test]
    public void A_mandatory_when_rule_without_a_hide_list_gives_no_warning()
    {
        IContentType type = Type(mandatory: false);

        IEnumerable<RuleWarning> warnings = this.Warnings(
            type,
            properties: new()
            {
                [type.PropertyTypes.Single().Key] = new()
                {
                    ReadOnlyForGroups = ["editor"],
                    MandatoryWhen = [new() { Trigger = Guid.NewGuid() }],
                },
            });

        Assert.That(warnings, Is.Empty);
    }

    /// <summary>
    /// A mandatory property can be read-only.
    /// </summary>
    [Test]
    public void A_read_only_list_on_a_mandatory_property_gives_no_warning()
    {
        IContentType type = Type(mandatory: true);

        IEnumerable<RuleWarning> warnings = this.Warnings(
            type,
            properties: new() { [type.PropertyTypes.Single().Key] = new() { ReadOnlyForGroups = ["editor"] } });

        Assert.That(warnings, Is.Empty);
    }

    /// <summary>
    /// Sections of properties and containers that the document type does not have are left alone.
    /// </summary>
    [Test]
    public void A_key_that_is_not_on_the_type_is_ignored()
    {
        IEnumerable<RuleWarning> warnings = this.Warnings(
            Type(mandatory: true),
            properties: new() { [Guid.NewGuid()] = new() { HideForGroups = ["gone"] } },
            containers: new() { [Guid.NewGuid()] = new() { HideForGroups = ["gone"] } });

        Assert.That(warnings, Is.Empty);
    }

    /// <summary>
    /// The user groups are only asked for when a rule names one.
    /// </summary>
    [Test]
    public void Rules_without_lists_do_not_ask_for_the_user_groups()
    {
        IContentType type = Type(mandatory: true);

        IEnumerable<RuleWarning> warnings = this.Warnings(
            type,
            properties: new() { [type.PropertyTypes.Single().Key] = new() { HideForGroups = [] } },
            containers: new() { [type.PropertyGroups.Single().Key] = new() });

        Assert.That(warnings, Is.Empty);
        this.userGroupService.VerifyNoOtherCalls();
    }

    // A document type with one group that holds one property.
    private static ContentType Type(bool mandatory)
    {
        var type = new ContentType(ShortStringHelper, -1) { Alias = "page", Name = "Page" };
        type.AddPropertyGroup("group", "Group");
        type.AddPropertyType(
            new PropertyType(ShortStringHelper, "Umbraco.TextBox", ValueStorageType.Nvarchar)
            {
                Alias = "title",
                Name = "Title",
                Mandatory = mandatory,
            },
            "group");
        type.PropertyGroups.Single().Key = Guid.NewGuid();
        type.PropertyTypes.Single().Key = Guid.NewGuid();
        return type;
    }

    private RuleWarning[] Warnings(
        IContentType type,
        Dictionary<Guid, PropertyRules>? properties = null,
        Dictionary<Guid, ContainerRules>? containers = null) =>
    [
        .. new GroupRulesWarningProvider(this.userGroupService.Object).GetWarnings(
            new DocTypeRuleSet { Properties = properties ?? [], Containers = containers ?? [] },
            type),
    ];
}
