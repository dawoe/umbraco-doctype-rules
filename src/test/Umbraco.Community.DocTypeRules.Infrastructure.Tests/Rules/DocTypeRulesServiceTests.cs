// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Rules;

/// <summary>
/// Tests <see cref="DocTypeRulesService"/> over real content type objects, a mocked content type service and a mocked
/// store.
/// </summary>
internal sealed class DocTypeRulesServiceTests
{
    private static readonly string?[] InvalidAliases = [null, string.Empty, new string('x', 256), " editor"];
    private readonly Dictionary<Guid, IContentType> contentTypes = [];
    private readonly Dictionary<Guid, DocTypeRuleSet> stored = [];
    private Mock<IContentTypeService> contentTypeService = null!;
    private Mock<IDocTypeRulesStore> store = null!;
    private Mock<ILogger<DocTypeRulesService>> logger = null!;
    private DocTypeRulesService service = null!;

    /// <summary>
    /// Builds the service.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this.contentTypes.Clear();
        this.stored.Clear();

        this.contentTypeService = new Mock<IContentTypeService>();
        this.contentTypeService
            .Setup(s => s.Get(It.IsAny<Guid>()))
            .Returns((Guid key) => this.contentTypes.GetValueOrDefault(key));
        this.contentTypeService
            .Setup(s => s.GetMany(It.IsAny<IEnumerable<Guid>?>()))
            .Returns((IEnumerable<Guid>? keys) => keys!.Where(this.contentTypes.ContainsKey).Select(key => this.contentTypes[key]).ToList());

        this.store = new Mock<IDocTypeRulesStore>();
        this.store
            .Setup(s => s.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid key, CancellationToken _) => this.stored.GetValueOrDefault(key));
        this.store
            .Setup(s => s.GetManyAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> keys, CancellationToken _) =>
                keys.Where(this.stored.ContainsKey).ToDictionary(key => key, key => this.stored[key]));

        this.logger = new Mock<ILogger<DocTypeRulesService>>();
        this.service = this.CreateService();
    }

    /// <summary>
    /// A document type that does not exist has no rules to get.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Get_returns_null_for_an_unknown_document_type()
    {
        Assert.That(await this.service.GetAsync(Guid.NewGuid(), CancellationToken.None), Is.Null);
    }

    /// <summary>
    /// A document type without stored rules has an empty set.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Get_returns_an_empty_set_without_stored_rules()
    {
        TestType type = this.Add("page");

        var result = await this.service.GetAsync(type.Key, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result!.Value.Rules.IsEmpty, Is.True);
            Assert.That(result.Value.Warnings, Is.Empty);
        });
    }

    /// <summary>
    /// The stored rules are returned.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Get_returns_the_stored_set()
    {
        TestType type = this.Add("page");
        var rules = new DocTypeRuleSet();
        this.stored[type.Key] = rules;

        var result = await this.service.GetAsync(type.Key, CancellationToken.None);

        Assert.That(result!.Value.Rules, Is.SameAs(rules));
    }

    /// <summary>
    /// Rules of an unknown document type are not stored.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_rejects_an_unknown_document_type()
    {
        SaveRulesResult result = await this.service.SaveAsync(Guid.NewGuid(), new DocTypeRuleSet(), CancellationToken.None);

        Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.DocumentTypeNotFound));
        this.VerifyNothingStored();
    }

    /// <summary>
    /// A property that is not on the document type is rejected.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_rejects_an_unknown_property()
    {
        TestType type = this.Add("page");
        var unknown = Guid.NewGuid();
        var rules = new DocTypeRuleSet { Properties = { [unknown] = Property() } };

        await this.AssertInvalidAsync(type.Key, rules, unknown);
    }

    /// <summary>
    /// A property of a composition belongs to the composition, not to the types that use it.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_rejects_a_property_of_a_composition()
    {
        TestType composition = this.Add("seo");
        TestType type = this.Add("page", composition);
        var rules = new DocTypeRuleSet { Properties = { [composition.Property] = Property() } };

        await this.AssertInvalidAsync(type.Key, rules, composition.Property);
    }

    /// <summary>
    /// A container that is not a group of the document type itself is rejected.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_rejects_a_container_that_is_not_the_types_own()
    {
        TestType composition = this.Add("seo");
        TestType type = this.Add("page", composition);
        var rules = new DocTypeRuleSet { Containers = { [composition.Container] = Container() } };

        await this.AssertInvalidAsync(type.Key, rules, composition.Container);
    }

    /// <summary>
    /// An element type has no document rules.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_rejects_document_rules_on_an_element_type()
    {
        TestType type = this.Add("block");
        type.ContentType.IsElement = true;
        var rules = new DocTypeRuleSet { Document = Document() };

        SaveRulesResult result = await this.service.SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Invalid));
            Assert.That(result.Errors, Has.Count.EqualTo(1));
        });
        this.VerifyNothingStored();
    }

    /// <summary>
    /// Once under an ancestor without a boundary document type is rejected.
    /// </summary>
    /// <param name="emptyList">Whether an empty list is sent instead of none.</param>
    /// <returns>A task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task Save_rejects_once_under_an_ancestor_without_boundary_types(bool emptyList)
    {
        TestType type = this.Add("page");
        DocTypeRuleSet rules = Creation(CreationMode.OnceUnderAncestor, emptyList ? [] : null);

        await this.AssertInvalidAsync(type.Key, rules, "Once under an ancestor needs at least one boundary document type.");
    }

    /// <summary>
    /// Boundary document types belong to once under an ancestor only.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <returns>A task.</returns>
    [TestCase(0)]
    [TestCase(1)]
    public async Task Save_rejects_boundary_types_with_another_mode(int mode)
    {
        TestType type = this.Add("page");
        DocTypeRuleSet rules = Creation((CreationMode)mode, [type.Key]);

        await this.AssertInvalidAsync(type.Key, rules, "Boundary document types can only be set with once under an ancestor.");
    }

    /// <summary>
    /// A boundary document type has to exist.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_rejects_a_boundary_type_that_does_not_exist()
    {
        TestType type = this.Add("page");
        var unknown = Guid.NewGuid();
        DocTypeRuleSet rules = Creation(CreationMode.OnceUnderAncestor, [type.Key, unknown]);

        await this.AssertInvalidAsync(type.Key, rules, $"The boundary document type {unknown} does not exist.");
    }

    /// <summary>
    /// An element type has no pages, so it cannot be a boundary.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_rejects_an_element_type_as_boundary_type()
    {
        TestType type = this.Add("page");
        TestType block = this.Add("block");
        block.ContentType.IsElement = true;
        DocTypeRuleSet rules = Creation(CreationMode.OnceUnderAncestor, [block.Key]);

        await this.AssertInvalidAsync(type.Key, rules, $"The boundary document type {block.Key} is an element type.");
    }

    /// <summary>
    /// A boundary document type given twice is stored once, and the type itself can be one.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_stores_duplicate_boundary_types_once()
    {
        TestType site = this.Add("site");
        TestType type = this.Add("page");
        DocTypeRuleSet rules = Creation(CreationMode.OnceUnderAncestor, [site.Key, type.Key, site.Key]);

        SaveRulesResult result = await this.service.SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved));
            Assert.That(rules.Document.Creation!.BoundaryTypes, Is.EqualTo(new[] { site.Key, type.Key }));
        });
    }

    /// <summary>
    /// An empty list of boundary types says nothing, so it is not stored and no document types are read for it.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_drops_an_empty_list_of_boundary_types()
    {
        TestType type = this.Add("page");
        DocTypeRuleSet rules = Creation(CreationMode.OnceInCms, []);

        SaveRulesResult result = await this.service.SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved));
            Assert.That(rules.Document.Creation!.BoundaryTypes, Is.Null);
        });
        this.contentTypeService.Verify(s => s.GetMany(It.IsAny<IEnumerable<Guid>?>()), Times.Never);
    }

    /// <summary>
    /// Rules that fit the document type are stored with the current schema version.
    /// </summary>
    /// <param name="isElement">Whether the document type is an element type, which may have property rules.</param>
    /// <returns>A task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task Save_stores_a_valid_set(bool isElement)
    {
        TestType type = this.Add("page");
        type.ContentType.IsElement = isElement;
        var rules = new DocTypeRuleSet
        {
            SchemaVersion = 0,
            Document = isElement ? new DocumentRules() : Document(),
            Properties = { [type.Property] = Property() },
            Containers = { [type.Container] = Container() },
        };

        SaveRulesResult result = await this.service.SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved));
            Assert.That(result.Errors, Is.Empty);
            Assert.That(result.Warnings, Is.Empty);
        });
        this.store.Verify(
            s => s.SaveAsync(type.Key, It.Is<DocTypeRuleSet>(r => r == rules && r.SchemaVersion == 1), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    /// <summary>
    /// A document type without compositions has its own rules.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Effective_rules_without_compositions_are_the_own_sections()
    {
        TestType type = this.Add("page");
        this.Store(type);

        IReadOnlyList<EffectiveRules> result = await this.service.GetEffectiveAsync([type.Key], [], CancellationToken.None);

        EffectiveRules effective = result.Single();
        Assert.Multiple(() =>
        {
            Assert.That(effective.DocumentTypeKey, Is.EqualTo(type.Key));
            Assert.That(effective.Document, Is.SameAs(this.stored[type.Key].Document));
            Assert.That(effective.Properties.Keys, Is.EquivalentTo(new[] { type.Property }));
            Assert.That(effective.Containers.Keys, Is.EquivalentTo(new[] { type.Container }));
        });
    }

    /// <summary>
    /// Property and container rules come from the type and every composition, nested ones included; document rules do not.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Effective_rules_merge_the_property_and_container_rules_of_all_compositions()
    {
        TestType nested = this.Add("nested");
        TestType composition = this.Add("seo", nested);
        TestType other = this.Add("social");
        TestType type = this.Add("page", composition, other);
        foreach (TestType each in new[] { nested, composition, other, type })
        {
            this.Store(each);
        }

        EffectiveRules effective = (await this.service.GetEffectiveAsync([type.Key], [], CancellationToken.None)).Single();

        Assert.Multiple(() =>
        {
            Assert.That(effective.Document, Is.SameAs(this.stored[type.Key].Document));
            Assert.That(
                effective.Properties.Keys,
                Is.EquivalentTo(new[] { type.Property, composition.Property, other.Property, nested.Property }));
            Assert.That(
                effective.Containers.Keys,
                Is.EquivalentTo(new[] { type.Container, composition.Container, other.Container, nested.Container }));
        });
    }

    /// <summary>
    /// A type without stored rules of its own still gets those of its compositions.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Effective_rules_of_a_type_without_rules_include_those_of_its_compositions()
    {
        TestType composition = this.Add("seo");
        TestType type = this.Add("page", composition);
        this.Store(composition);

        EffectiveRules effective = (await this.service.GetEffectiveAsync([type.Key], [], CancellationToken.None)).Single();

        Assert.Multiple(() =>
        {
            Assert.That(effective.Document.IsEmpty, Is.True);
            Assert.That(effective.Properties.Keys, Is.EquivalentTo(new[] { composition.Property }));
            Assert.That(effective.Containers.Keys, Is.EquivalentTo(new[] { composition.Container }));
        });
    }

    /// <summary>
    /// When the type and a composition both hold rules for a key, those of the type are used.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Own_rules_win_over_those_of_a_composition_for_the_same_key()
    {
        TestType composition = this.Add("seo");
        TestType type = this.Add("page", composition);
        foreach ((TestType each, string source) in new[] { (type, "own"), (composition, "composition") })
        {
            this.stored[each.Key] = new DocTypeRuleSet
            {
                Properties = { [type.Property] = new() { Extra = Members(("source", source)) } },
                Containers = { [type.Container] = new() { Extra = Members(("source", source)) } },
            };
        }

        EffectiveRules effective = await EffectiveAsync(this.service, type);

        Assert.Multiple(() =>
        {
            Assert.That(effective.Properties[type.Property].Extra!["source"].GetString(), Is.EqualTo("own"));
            Assert.That(effective.Containers[type.Container].Extra!["source"].GetString(), Is.EqualTo("own"));
        });
    }

    /// <summary>
    /// A mandatory property cannot be hidden, whether it is the type's own or of a composition, with or without rules.
    /// </summary>
    /// <param name="ofComposition">Whether the property belongs to a composition.</param>
    /// <param name="hasRules">Whether rules are stored for the property.</param>
    /// <returns>A task.</returns>
    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task A_mandatory_property_has_CanHide_false(bool ofComposition, bool hasRules)
    {
        TestType composition = this.Add("seo");
        TestType type = this.Add("page", composition);
        TestType owner = ofComposition ? composition : type;
        owner.ContentType.PropertyTypes.Single().Mandatory = true;
        if (hasRules)
        {
            this.Store(owner);
        }

        EffectiveRules effective = await EffectiveAsync(this.service, type);

        Assert.Multiple(() =>
        {
            Assert.That(effective.Properties.Keys, Is.EquivalentTo(new[] { owner.Property }));
            Assert.That(effective.Properties[owner.Property].CanHide, Is.False);
            Assert.That(effective.Properties[owner.Property].Extra?.ContainsKey("marker") ?? false, Is.EqualTo(hasRules));
        });
    }

    /// <summary>
    /// Nothing is said about a property that can be hidden: without rules it has no entry.
    /// </summary>
    /// <param name="hasRules">Whether rules are stored for the property.</param>
    /// <returns>A task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task Another_property_has_no_CanHide(bool hasRules)
    {
        TestType type = this.Add("page");
        if (hasRules)
        {
            this.Store(type);
        }

        EffectiveRules effective = await EffectiveAsync(this.service, type);

        Assert.Multiple(() =>
        {
            Assert.That(effective.Properties.ContainsKey(type.Property), Is.EqualTo(hasRules));
            Assert.That(effective.Properties.Values.Select(section => section.CanHide), Is.All.Null);
        });
    }

    /// <summary>
    /// Members this version does not know are part of the effective rules.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Unknown_members_pass_through()
    {
        TestType type = this.Add("page");
        this.Store(type);

        EffectiveRules effective = await EffectiveAsync(this.service, type);

        Assert.Multiple(() =>
        {
            Assert.That(effective.Properties[type.Property].Extra!["marker"].GetBoolean(), Is.True);
            Assert.That(effective.Containers[type.Container].Extra!["marker"].GetBoolean(), Is.True);
        });
    }

    /// <summary>
    /// Stored members with the name of a member that exists only in the effective rules are ignored, in any case.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Effective_only_members_are_not_taken_from_stored_rules()
    {
        TestType type = this.Add("page");
        this.stored[type.Key] = WithEffectiveOnlyMembers(type);

        EffectiveRules effective = await EffectiveAsync(this.service, type);

        Assert.Multiple(() =>
        {
            Assert.That(effective.Properties[type.Property].CanHide, Is.Null);
            Assert.That(effective.Properties[type.Property].Extra!.Keys, Is.EqualTo(new[] { "marker" }));
            Assert.That(effective.Containers[type.Container].Extra!.Keys, Is.EqualTo(new[] { "marker" }));
        });
    }

    /// <summary>
    /// Members that exist only in the effective rules are not stored.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Effective_only_members_are_dropped_on_save()
    {
        TestType type = this.Add("page");
        DocTypeRuleSet rules = WithEffectiveOnlyMembers(type);

        SaveRulesResult result = await this.service.SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved));
            Assert.That(rules.Properties[type.Property].Extra!.Keys, Is.EqualTo(new[] { "marker" }));
            Assert.That(rules.Containers[type.Container].Extra!.Keys, Is.EqualTo(new[] { "marker" }));
        });
        this.store.Verify(s => s.SaveAsync(type.Key, rules, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// A user group given twice, in any case, is stored once in each list.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_stores_duplicate_user_group_aliases_once()
    {
        TestType type = this.Add("page");
        var rules = new DocTypeRuleSet
        {
            Properties = { [type.Property] = new() { HideForGroups = ["a", "A"], ReadOnlyForGroups = ["b", "B"] } },
            Containers = { [type.Container] = new() { HideForGroups = ["c", "C"] } },
        };

        SaveRulesResult result = await this.service.SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved));
            Assert.That(rules.Properties[type.Property].HideForGroups, Is.EqualTo(new[] { "a" }));
            Assert.That(rules.Properties[type.Property].ReadOnlyForGroups, Is.EqualTo(new[] { "b" }));
            Assert.That(rules.Containers[type.Container].HideForGroups, Is.EqualTo(new[] { "c" }));
        });
    }

    /// <summary>
    /// An empty list of user groups says nothing, so it is not stored and a set holding only that is empty.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_drops_empty_lists_of_user_groups()
    {
        TestType type = this.Add("page");
        var rules = new DocTypeRuleSet
        {
            Properties = { [type.Property] = new() { HideForGroups = [], ReadOnlyForGroups = [] } },
            Containers = { [type.Container] = new() { HideForGroups = [] } },
        };

        SaveRulesResult result = await this.service.SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved));
            Assert.That(rules.Properties[type.Property].HideForGroups, Is.Null);
            Assert.That(rules.Properties[type.Property].ReadOnlyForGroups, Is.Null);
            Assert.That(rules.Containers[type.Container].HideForGroups, Is.Null);
            Assert.That(rules.IsEmpty, Is.True);
        });
        this.store.Verify(
            s => s.SaveAsync(type.Key, It.Is<DocTypeRuleSet>(r => r.IsEmpty), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    /// <summary>
    /// A user group alias that is missing, empty, too long or not trimmed is rejected, in every list.
    /// </summary>
    /// <param name="list">The list that holds the alias.</param>
    /// <param name="alias">The alias.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_rejects_an_invalid_user_group_alias(
        [Values("hide", "readOnly", "container")] string list,
        [ValueSource(nameof(InvalidAliases))] string? alias)
    {
        TestType type = this.Add("page");
        List<string> aliases = ["editor", alias!];
        var rules = new DocTypeRuleSet();
        string subject;
        if (list == "container")
        {
            rules.Containers[type.Container] = new() { HideForGroups = aliases };
            subject = $"The tab or group {type.Container}";
        }
        else
        {
            rules.Properties[type.Property] = list == "hide"
                ? new() { HideForGroups = aliases }
                : new() { ReadOnlyForGroups = aliases };
            subject = $"The property {type.Property}";
        }

        await this.AssertInvalidAsync(
            type.Key,
            rules,
            $"{subject} names a user group alias that is empty, longer than 255 characters, or has white space at its start or end.");
    }

    /// <summary>
    /// A user group does not have to exist, and a mandatory property can have a hide list: the rules say what was chosen.
    /// </summary>
    /// <param name="mandatory">Whether the property is mandatory.</param>
    /// <returns>A task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task Save_stores_unknown_user_groups_also_for_a_mandatory_property(bool mandatory)
    {
        TestType type = this.Add("page");
        type.ContentType.PropertyTypes.Single().Mandatory = mandatory;
        var rules = new DocTypeRuleSet { Properties = { [type.Property] = new() { HideForGroups = ["noSuchGroup"] } } };

        SaveRulesResult result = await this.service.SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved));
            Assert.That(rules.Properties[type.Property].HideForGroups, Is.EqualTo(new[] { "noSuchGroup" }));
        });
        this.store.Verify(s => s.SaveAsync(type.Key, rules, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Contributors run in the order they are registered in, each on the result of the one before it.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Contributors_run_in_registration_order()
    {
        TestType type = this.Add("page");
        var seen = new List<int>();
        DocTypeRulesService withContributors = this.CreateService(
            new Contributor((effective, _) =>
            {
                seen.Add(effective.Properties.Count);
                effective.Properties[type.Property] = new() { Extra = Members(("by", "first")) };
            }),
            new Contributor((effective, _) =>
            {
                seen.Add(effective.Properties.Count);
                effective.Properties[type.Property].Extra = Members(("by", "second"));
            }));

        EffectiveRules result = await EffectiveAsync(withContributors, type);

        Assert.Multiple(() =>
        {
            Assert.That(seen, Is.EqualTo(new[] { 0, 1 }));
            Assert.That(result.Properties[type.Property].Extra!["by"].GetString(), Is.EqualTo("second"));
        });
    }

    /// <summary>
    /// A contributor knows the user's groups, the document type and what is stored on it and its compositions.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_contributor_gets_the_group_aliases_the_type_and_the_stored_sections()
    {
        TestType composition = this.Add("seo");
        TestType type = this.Add("page", composition);
        this.Store(composition);
        this.Store(type);
        EffectiveRulesContext? context = null;
        DocTypeRulesService withContributor = this.CreateService(new Contributor((_, given) => context = given));

        await withContributor.GetEffectiveAsync([type.Key], ["editor", "writer"], CancellationToken.None);

        Assert.That(context, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(context!.UserGroupAliases, Is.EqualTo(new[] { "editor", "writer" }));
            Assert.That(context.ContentType, Is.SameAs(type.ContentType));
            Assert.That(context.Properties, Has.Count.EqualTo(2));
            Assert.That(context.Properties[type.Property], Is.SameAs(this.stored[type.Key].Properties[type.Property]));
            Assert.That(
                context.Properties[composition.Property],
                Is.SameAs(this.stored[composition.Key].Properties[composition.Property]));
            Assert.That(context.Containers, Has.Count.EqualTo(2));
            Assert.That(context.Containers[type.Container], Is.SameAs(this.stored[type.Key].Containers[type.Container]));
            Assert.That(
                context.Containers[composition.Container],
                Is.SameAs(this.stored[composition.Key].Containers[composition.Container]));
        });
    }

    /// <summary>
    /// The stored rules are cached and shared, so a contributor works on a copy.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Changing_effective_rules_does_not_change_the_stored_rules()
    {
        TestType type = this.Add("page");
        this.Store(type);
        DocTypeRulesService withContributor = this.CreateService(new Contributor((effective, _) =>
        {
            foreach (Dictionary<string, JsonElement> extra in new[]
                {
                    effective.Properties[type.Property].Extra!,
                    effective.Containers[type.Container].Extra!,
                })
            {
                extra.Remove("marker");
                extra["added"] = JsonSerializer.SerializeToElement(true);
            }
        }));

        EffectiveRules changed = await EffectiveAsync(withContributor, type);
        EffectiveRules original = await EffectiveAsync(this.service, type);

        Assert.Multiple(() =>
        {
            Assert.That(changed.Properties[type.Property].Extra!.Keys, Is.EqualTo(new[] { "added" }));
            Assert.That(changed.Containers[type.Container].Extra!.Keys, Is.EqualTo(new[] { "added" }));
            Assert.That(original.Properties[type.Property].Extra!.Keys, Is.EqualTo(new[] { "marker" }));
            Assert.That(original.Containers[type.Container].Extra!.Keys, Is.EqualTo(new[] { "marker" }));
        });
    }

    /// <summary>
    /// Unknown document types are left out.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Effective_rules_skip_unknown_document_types()
    {
        TestType type = this.Add("page");

        IReadOnlyList<EffectiveRules> result =
            await this.service.GetEffectiveAsync([Guid.NewGuid(), type.Key], [], CancellationToken.None);

        Assert.That(result.Select(r => r.DocumentTypeKey), Is.EqualTo(new[] { type.Key }));
    }

    /// <summary>
    /// A key asked for twice gives one result.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Effective_rules_of_a_repeated_key_are_returned_once()
    {
        TestType type = this.Add("page");

        IReadOnlyList<EffectiveRules> result = await this.service.GetEffectiveAsync([type.Key, type.Key], [], CancellationToken.None);

        Assert.That(result.Select(r => r.DocumentTypeKey), Is.EqualTo(new[] { type.Key }));
    }

    /// <summary>
    /// No keys give no rules. Umbraco reads every document type when asked for an empty list of keys.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Effective_rules_of_no_keys_are_empty_without_reading()
    {
        Assert.That(await this.service.GetEffectiveAsync([], [], CancellationToken.None), Is.Empty);

        this.contentTypeService.VerifyNoOtherCalls();
        this.store.VerifyNoOtherCalls();
    }

    /// <summary>
    /// Any number of document types costs one read of the store.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Effective_rules_of_many_types_read_the_store_once()
    {
        TestType composition = this.Add("seo");
        Guid[] keys = [.. Enumerable.Range(0, 12).Select(i => this.Add($"page{i}", composition).Key)];

        IReadOnlyList<EffectiveRules> result = await this.service.GetEffectiveAsync(keys, [], CancellationToken.None);

        Assert.That(result.Select(r => r.DocumentTypeKey), Is.EqualTo(keys));
        this.store.Verify(s => s.GetManyAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Once);
        this.store.VerifyNoOtherCalls();
    }

    /// <summary>
    /// The warnings of every provider are returned with the stored rules, in the order the providers are registered in.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Get_returns_the_warnings_of_all_providers()
    {
        TestType type = this.Add("page");
        this.Store(type);
        var first = new RuleWarning("first", "First.", PropertyKey: type.Property);
        var second = new RuleWarning("second", "Second.", ContainerKey: type.Container);
        var third = new RuleWarning("third", "Third.");
        var asked = new List<(DocTypeRuleSet Rules, IContentType ContentType)>();
        DocTypeRulesService withProviders = this.CreateService(
            new WarningProvider((rules, contentType) =>
            {
                asked.Add((rules, contentType));
                return [first, second];
            }),
            new WarningProvider((_, _) => [third]));

        var result = await withProviders.GetAsync(type.Key, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result!.Value.Warnings, Is.EqualTo(new[] { first, second, third }));
            Assert.That(asked, Is.EqualTo(new[] { (this.stored[type.Key], (IContentType)type.ContentType) }));
        });
    }

    /// <summary>
    /// A save returns the warnings about the rules as they are stored.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_returns_the_warnings_for_the_saved_rules()
    {
        TestType type = this.Add("page");
        this.Store(type);
        DocTypeRulesService withProvider = this.CreateService(new WarningProvider((rules, contentType) =>
            rules.Properties.Select(pair => new RuleWarning(
                $"{contentType.Alias}: {string.Join(',', pair.Value.Extra!.Keys)}",
                "Message.",
                pair.Key))));
        var rules = new DocTypeRuleSet
        {
            Properties = { [type.Property] = new() { Extra = Members(("saved", "x"), ("hidden", "x")) } },
        };

        SaveRulesResult result = await withProvider.SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved));
            Assert.That(result.Warnings, Is.EqualTo(new[] { new RuleWarning("page: saved", "Message.", type.Property) }));
        });
    }

    /// <summary>
    /// Rules that are not stored get errors, not warnings.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_rejected_save_asks_no_provider()
    {
        TestType type = this.Add("page");
        int asked = 0;
        DocTypeRulesService withProvider = this.CreateService(new WarningProvider((_, _) =>
        {
            asked++;
            return [new RuleWarning("code", "Message.")];
        }));

        SaveRulesResult invalid = await withProvider.SaveAsync(
            type.Key,
            new DocTypeRuleSet { Properties = { [Guid.NewGuid()] = Property() } },
            CancellationToken.None);
        SaveRulesResult unknown = await withProvider.SaveAsync(Guid.NewGuid(), new DocTypeRuleSet(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(invalid.Status, Is.EqualTo(SaveRulesStatus.Invalid));
            Assert.That(invalid.Warnings, Is.Empty);
            Assert.That(unknown.Status, Is.EqualTo(SaveRulesStatus.DocumentTypeNotFound));
            Assert.That(unknown.Warnings, Is.Empty);
            Assert.That(asked, Is.Zero);
        });
    }

    /// <summary>
    /// The rules are stored already when a save asks for warnings, so a provider that fails does not fail the request.
    /// None of its warnings are returned.
    /// </summary>
    /// <param name="save">Whether the rules are saved instead of read.</param>
    /// <param name="whileEnumerating">Whether the provider fails after its first warning.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_failing_provider_is_logged_and_the_others_still_count([Values] bool save, [Values] bool whileEnumerating)
    {
        static IEnumerable<RuleWarning> FailAfterOne(Exception exception)
        {
            yield return new RuleWarning("partial", "Partial.");
            throw exception;
        }

        TestType type = this.Add("page");
        var failure = new InvalidOperationException("Broken provider.");
        var before = new RuleWarning("before", "Before.");
        var after = new RuleWarning("after", "After.");
        DocTypeRulesService withProviders = this.CreateService(
            new WarningProvider((_, _) => [before]),
            new WarningProvider((_, _) => whileEnumerating ? FailAfterOne(failure) : throw failure),
            new WarningProvider((_, _) => [after]));

        IReadOnlyList<RuleWarning> warnings = save
            ? (await withProviders.SaveAsync(type.Key, new DocTypeRuleSet(), CancellationToken.None)).Warnings
            : (await withProviders.GetAsync(type.Key, CancellationToken.None))!.Value.Warnings;

        Assert.That(warnings, Is.EqualTo(new[] { before, after }));
        this.logger.Verify(
            l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, _) =>
                    state!.ToString()!.Contains(nameof(WarningProvider)) && state.ToString()!.Contains(type.Key.ToString())),
                failure,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    /// <summary>
    /// A condition that does not fit is refused with its own message.
    /// </summary>
    /// <param name="comparison">The comparison.</param>
    /// <param name="value">The value.</param>
    /// <param name="message">The rest of the message.</param>
    /// <returns>A task.</returns>
    [TestCase(2, "x", "'contains' cannot be used with 'a'.")]
    [TestCase(0, null, "the comparison needs a value.")]
    [TestCase(4, "x", "the comparison takes no value.")]
    public async Task Save_rejects_a_condition_that_does_not_fit(int comparison, string? value, string message)
    {
        TestType type = this.Add("page");
        Guid a = AddProperty(type, "a");
        Guid b = AddProperty(type, "b");
        DocTypeRuleSet rules = ShowWhen(b, new RuleCondition { Trigger = a, Comparison = (ConditionComparison)comparison, Value = value });

        await this.AssertInvalidAsync(type.Key, rules, $"Show only when on 'b': {message}");
    }

    /// <summary>
    /// A number and a toggle are compared with a value of their own sort.
    /// </summary>
    /// <param name="editor">The property editor of the trigger.</param>
    /// <param name="message">The rest of the message.</param>
    /// <returns>A task.</returns>
    [TestCase("Umbraco.Integer", "'x' is not a number.")]
    [TestCase("Umbraco.TrueFalse", "the value must be true or false.")]
    public async Task Save_rejects_a_value_of_the_wrong_sort(string editor, string message)
    {
        TestType type = this.Add("page");
        Guid a = AddProperty(type, "a", editor);
        Guid b = AddProperty(type, "b");

        await this.AssertInvalidAsync(type.Key, ShowWhen(b, EqualsX(a)), $"Show only when on 'b': {message}");
    }

    /// <summary>
    /// The trigger has to be on the type, and be another property.
    /// </summary>
    /// <param name="self">Whether the property is its own trigger.</param>
    /// <param name="message">The rest of the message.</param>
    /// <returns>A task.</returns>
    [TestCase(false, "the property it depends on does not exist on this document type or its compositions.")]
    [TestCase(true, "a property cannot depend on itself.")]
    public async Task Save_rejects_a_trigger_that_cannot_be_used(bool self, string message)
    {
        TestType type = this.Add("page");
        Guid b = AddProperty(type, "b");

        await this.AssertInvalidAsync(type.Key, ShowWhen(b, EqualsX(self ? b : Guid.NewGuid())), $"Show only when on 'b': {message}");
    }

    /// <summary>
    /// The variations have to fit.
    /// </summary>
    /// <param name="property">The variation of the property.</param>
    /// <param name="trigger">The variation of the trigger.</param>
    /// <param name="message">The rest of the message.</param>
    /// <returns>A task.</returns>
    [TestCase(ContentVariation.Segment, ContentVariation.Nothing, "a property that varies by segment cannot have this rule.")]
    [TestCase(ContentVariation.Nothing, ContentVariation.Segment, "'a' varies by segment and cannot be used.")]
    [TestCase(ContentVariation.Nothing, ContentVariation.Culture, "'a' varies by language and 'b' does not, so there is no single value to look at.")]
    public async Task Save_rejects_variations_that_do_not_fit(ContentVariation property, ContentVariation trigger, string message)
    {
        TestType type = this.Add("page");
        type.ContentType.Variations = ContentVariation.CultureAndSegment;
        Guid a = AddProperty(type, "a", variations: trigger);
        Guid b = AddProperty(type, "b", variations: property);

        await this.AssertInvalidAsync(type.Key, ShowWhen(b, EqualsX(a)), $"Show only when on 'b': {message}");
    }

    /// <summary>
    /// One condition is supported for now.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_rejects_two_conditions()
    {
        TestType type = this.Add("page");
        Guid a = AddProperty(type, "a");
        Guid b = AddProperty(type, "b");

        await this.AssertInvalidAsync(
            type.Key,
            ShowWhen(b, EqualsX(a), EqualsX(a)),
            "Show only when on 'b': exactly one condition is supported.");
    }

    /// <summary>
    /// A condition that fits is stored, one with a trigger on a composition included.
    /// </summary>
    /// <param name="ofComposition">Whether the trigger belongs to a composition.</param>
    /// <returns>A task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task Save_stores_a_valid_condition(bool ofComposition)
    {
        TestType composition = this.Add("seo");
        TestType type = this.Add("page", composition);
        Guid b = AddProperty(type, "b");
        Guid trigger = ofComposition ? composition.Property : type.Property;
        DocTypeRuleSet rules = ShowWhen(b, EqualsX(trigger));

        SaveRulesResult result = await this.service.SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Errors, Is.Empty);
            Assert.That(rules.Properties[b].ShowWhen!.Single().Trigger, Is.EqualTo(trigger));
        });
        this.store.Verify(s => s.SaveAsync(type.Key, rules, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// A list without conditions says nothing, so it is not stored.
    /// </summary>
    /// <param name="holdsNull">Whether the list holds a null entry, as a hand-edited row can.</param>
    /// <returns>A task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task Save_drops_a_list_without_conditions(bool holdsNull)
    {
        TestType type = this.Add("page");
        DocTypeRuleSet rules = ShowWhen(type.Property, holdsNull ? [null!] : []);

        SaveRulesResult result = await this.service.SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved));
            Assert.That(rules.Properties[type.Property].ShowWhen, Is.Null);
        });
    }

    /// <summary>
    /// A null entry next to a condition is dropped.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_drops_null_entries()
    {
        TestType type = this.Add("page");
        Guid b = AddProperty(type, "b");
        DocTypeRuleSet rules = ShowWhen(b, null!, EqualsX(type.Property));

        SaveRulesResult result = await this.service.SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved));
            Assert.That(rules.Properties[b].ShowWhen, Has.Count.EqualTo(1));
        });
    }

    /// <summary>
    /// Properties that depend on each other would hide each other.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_rejects_a_cycle()
    {
        TestType type = this.Add("page");
        Guid a = AddProperty(type, "a");
        Guid b = AddProperty(type, "b");
        DocTypeRuleSet rules = ShowWhen(a, EqualsX(b));
        rules.Properties[b] = new() { ShowWhen = [EqualsX(a)] };

        await this.AssertInvalidAsync(
            type.Key,
            rules,
            "Show only when: 'a' depends on 'b', which depends on 'a'. These properties would hide each other.");
    }

    /// <summary>
    /// The message of a longer cycle names every step.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_names_every_step_of_a_longer_cycle()
    {
        TestType type = this.Add("page");
        Guid a = AddProperty(type, "a");
        Guid b = AddProperty(type, "b");
        Guid c = AddProperty(type, "c");
        DocTypeRuleSet rules = ShowWhen(a, EqualsX(b));
        rules.Properties[b] = new() { ShowWhen = [EqualsX(c)] };
        rules.Properties[c] = new() { ShowWhen = [EqualsX(a)] };

        await this.AssertInvalidAsync(
            type.Key,
            rules,
            "Show only when: 'a' depends on 'b', which depends on 'c', which depends on 'a'. These properties would hide each other.");
    }

    /// <summary>
    /// The stored rules of a composition are part of a cycle.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_rejects_a_cycle_through_a_rule_of_a_composition()
    {
        TestType composition = this.Add("seo");
        TestType type = this.Add("page", composition);
        this.stored[composition.Key] = ShowWhen(composition.Property, EqualsX(type.Property));

        await this.AssertInvalidAsync(
            type.Key,
            ShowWhen(type.Property, EqualsX(composition.Property)),
            "Show only when: 'pageTitle' depends on 'seoTitle', which depends on 'pageTitle'. These properties would hide each other.");
    }

    /// <summary>
    /// A composition can still have rules for a property that is now the type's own; the rules being saved count.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_ignores_the_rule_of_a_composition_for_an_own_property_in_a_cycle()
    {
        TestType composition = this.Add("seo");
        TestType type = this.Add("page", composition);
        Guid a = AddProperty(type, "a");
        Guid b = AddProperty(type, "b");
        this.stored[composition.Key] = ShowWhen(a, EqualsX(composition.Property));
        DocTypeRuleSet rules = ShowWhen(a, EqualsX(b));
        rules.Properties[b] = new() { ShowWhen = [EqualsX(a)] };

        await this.AssertInvalidAsync(
            type.Key,
            rules,
            "Show only when: 'a' depends on 'b', which depends on 'a'. These properties would hide each other.");
    }

    /// <summary>
    /// The stored rules are read for conditions only.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_without_conditions_reads_no_other_rules()
    {
        TestType composition = this.Add("seo");
        TestType type = this.Add("page", composition);

        await this.service.SaveAsync(type.Key, new DocTypeRuleSet { Properties = { [type.Property] = Property() } }, CancellationToken.None);

        this.store.Verify(s => s.GetManyAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A mandatory condition that does not fit its trigger is refused with its own message.
    /// </summary>
    /// <param name="editor">The property editor of the trigger.</param>
    /// <param name="comparison">The comparison.</param>
    /// <param name="value">The value.</param>
    /// <param name="message">The rest of the message.</param>
    /// <returns>A task.</returns>
    [TestCase("Umbraco.TextBox", 2, "x", "'contains' cannot be used with 'a'.")]
    [TestCase("Umbraco.TextBox", 0, null, "the comparison needs a value.")]
    [TestCase("Umbraco.TextBox", 4, "x", "the comparison takes no value.")]
    [TestCase("Umbraco.Integer", 0, "x", "'x' is not a number.")]
    [TestCase("Umbraco.TrueFalse", 0, "x", "the value must be true or false.")]
    public async Task Save_rejects_a_mandatory_condition_that_does_not_fit(string editor, int comparison, string? value, string message)
    {
        TestType type = this.Add("page");
        Guid a = AddProperty(type, "a", editor);
        Guid b = AddProperty(type, "b");
        DocTypeRuleSet rules = MandatoryWhen(b, new RuleCondition { Trigger = a, Comparison = (ConditionComparison)comparison, Value = value });

        await this.AssertInvalidAsync(type.Key, rules, $"Mandatory when on 'b': {message}");
    }

    /// <summary>
    /// The trigger of a mandatory condition has to be on the type, and be another property.
    /// </summary>
    /// <param name="self">Whether the property is its own trigger.</param>
    /// <param name="message">The rest of the message.</param>
    /// <returns>A task.</returns>
    [TestCase(false, "the property it depends on does not exist on this document type or its compositions.")]
    [TestCase(true, "a property cannot depend on itself.")]
    public async Task Save_rejects_a_mandatory_trigger_that_cannot_be_used(bool self, string message)
    {
        TestType type = this.Add("page");
        Guid b = AddProperty(type, "b");

        await this.AssertInvalidAsync(type.Key, MandatoryWhen(b, EqualsX(self ? b : Guid.NewGuid())), $"Mandatory when on 'b': {message}");
    }

    /// <summary>
    /// The variations of a mandatory condition have to fit.
    /// </summary>
    /// <param name="property">The variation of the property.</param>
    /// <param name="trigger">The variation of the trigger.</param>
    /// <param name="message">The rest of the message.</param>
    /// <returns>A task.</returns>
    [TestCase(ContentVariation.Segment, ContentVariation.Nothing, "a property that varies by segment cannot have this rule.")]
    [TestCase(ContentVariation.Nothing, ContentVariation.Segment, "'a' varies by segment and cannot be used.")]
    [TestCase(ContentVariation.Nothing, ContentVariation.Culture, "'a' varies by language and 'b' does not, so there is no single value to look at.")]
    public async Task Save_rejects_mandatory_variations_that_do_not_fit(ContentVariation property, ContentVariation trigger, string message)
    {
        TestType type = this.Add("page");
        type.ContentType.Variations = ContentVariation.CultureAndSegment;
        Guid a = AddProperty(type, "a", variations: trigger);
        Guid b = AddProperty(type, "b", variations: property);

        await this.AssertInvalidAsync(type.Key, MandatoryWhen(b, EqualsX(a)), $"Mandatory when on 'b': {message}");
    }

    /// <summary>
    /// One mandatory condition is supported for now.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_rejects_two_mandatory_conditions()
    {
        TestType type = this.Add("page");
        Guid b = AddProperty(type, "b");

        await this.AssertInvalidAsync(
            type.Key,
            MandatoryWhen(b, EqualsX(type.Property), EqualsX(type.Property)),
            "Mandatory when on 'b': exactly one condition is supported.");
    }

    /// <summary>
    /// Null entries are dropped, and a list without mandatory conditions is not stored.
    /// </summary>
    /// <param name="hasCondition">Whether the list holds a condition.</param>
    /// <param name="holdsNull">Whether the list holds a null entry.</param>
    /// <returns>A task.</returns>
    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public async Task Save_normalizes_mandatory_conditions(bool hasCondition, bool holdsNull)
    {
        TestType type = this.Add("page");
        Guid b = AddProperty(type, "b");
        RuleCondition condition = EqualsX(type.Property);
        List<RuleCondition> sent = [];
        if (holdsNull)
        {
            sent.Add(null!);
        }

        if (hasCondition)
        {
            sent.Add(condition);
        }

        DocTypeRuleSet rules = MandatoryWhen(b, [.. sent]);

        SaveRulesResult result = await this.service.SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved));
            Assert.That(rules.Properties[b].MandatoryWhen, Is.EqualTo(hasCondition ? new[] { condition } : null));
        });
    }

    /// <summary>
    /// Mandatory rules hide nothing, so properties can depend on each other. The stored rules of the compositions are not
    /// read for them.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_stores_mandatory_conditions_that_depend_on_each_other()
    {
        TestType type = this.Add("page", this.Add("seo"));
        Guid a = AddProperty(type, "a");
        Guid b = AddProperty(type, "b");
        DocTypeRuleSet rules = MandatoryWhen(a, EqualsX(b));
        rules.Properties[b] = new() { MandatoryWhen = [EqualsX(a)] };

        SaveRulesResult result = await this.service.SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.That(result.Errors, Is.Empty);
        this.store.Verify(s => s.SaveAsync(type.Key, rules, It.IsAny<CancellationToken>()), Times.Once);
        this.store.Verify(s => s.GetManyAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A mandatory rule is not a step of a "show only when" cycle.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_does_not_count_a_mandatory_condition_in_a_cycle()
    {
        TestType type = this.Add("page");
        Guid a = AddProperty(type, "a");
        Guid b = AddProperty(type, "b");
        DocTypeRuleSet rules = ShowWhen(a, EqualsX(b));
        rules.Properties[b] = new() { MandatoryWhen = [EqualsX(a)] };

        SaveRulesResult result = await this.service.SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved));
    }

    /// <summary>
    /// A rule on a property that is mandatory in Umbraco is ignored later, not refused.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_stores_a_mandatory_condition_on_a_mandatory_property()
    {
        TestType type = this.Add("page");
        Guid b = AddProperty(type, "b");
        type.ContentType.PropertyTypes.Single(p => p.Key == b).Mandatory = true;

        SaveRulesResult result = await this.service.SaveAsync(type.Key, MandatoryWhen(b, EqualsX(type.Property)), CancellationToken.None);

        Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved));
    }

    /// <summary>
    /// A property can have both rules, and both are checked.
    /// </summary>
    /// <param name="valid">Whether the conditions fit.</param>
    /// <returns>A task.</returns>
    [TestCase(true)]
    [TestCase(false)]
    public async Task Save_checks_both_rules_of_one_property(bool valid)
    {
        TestType type = this.Add("page");
        Guid b = AddProperty(type, "b");
        Guid trigger = valid ? type.Property : b;
        DocTypeRuleSet rules = ShowWhen(b, EqualsX(trigger));
        rules.Properties[b].MandatoryWhen = [EqualsX(trigger)];

        SaveRulesResult result = await this.service.SaveAsync(type.Key, rules, CancellationToken.None);

        string[] errors = valid
            ? []
            : ["Show only when on 'b': a property cannot depend on itself.", "Mandatory when on 'b': a property cannot depend on itself."];
        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(valid ? SaveRulesStatus.Saved : SaveRulesStatus.Invalid));
            Assert.That(result.Errors, Is.EqualTo(errors));
        });
    }

    private static Guid AddProperty(
        TestType type,
        string alias,
        string editor = "Umbraco.TextBox",
        ContentVariation variations = ContentVariation.Nothing)
    {
        var shortStringHelper = new DefaultShortStringHelper(Options.Create(new RequestHandlerSettings()));
        var property = new PropertyType(shortStringHelper, editor, ValueStorageType.Nvarchar)
        {
            Alias = alias,
            Name = alias,
            Key = Guid.NewGuid(),
            Variations = variations,
        };
        Assert.That(type.ContentType.AddPropertyType(property, type.ContentType.PropertyGroups[0].Alias), Is.True);
        return property.Key;
    }

    private static RuleCondition EqualsX(Guid trigger) =>
        new() { Trigger = trigger, Comparison = ConditionComparison.Equals, Value = "x" };

    private static DocTypeRuleSet ShowWhen(Guid property, params RuleCondition[] conditions) =>
        new() { Properties = { [property] = new() { ShowWhen = [.. conditions] } } };

    private static DocTypeRuleSet MandatoryWhen(Guid property, params RuleCondition[] conditions) =>
        new() { Properties = { [property] = new() { MandatoryWhen = [.. conditions] } } };

    private static Dictionary<string, JsonElement> Marker() => new() { ["marker"] = JsonSerializer.SerializeToElement(true) };

    private static DocumentRules Document() => new() { Extra = Marker() };

    private static PropertyRules Property() => new() { Extra = Marker() };

    private static ContainerRules Container() => new() { Extra = Marker() };

    private static Dictionary<string, JsonElement> Members(params (string Name, string Value)[] members) =>
        members.ToDictionary(member => member.Name, member => JsonSerializer.SerializeToElement(member.Value));

    private static DocTypeRuleSet WithEffectiveOnlyMembers(TestType type)
    {
        static Dictionary<string, JsonElement> Extra() =>
            Members(("canHide", "x"), ("Hidden", "x"), ("marker", "x"), ("READONLY", "x"));

        return new DocTypeRuleSet
        {
            Properties = { [type.Property] = new() { Extra = Extra() } },
            Containers = { [type.Container] = new() { Extra = Extra() } },
        };
    }

    private static DocTypeRuleSet Creation(CreationMode mode, List<Guid>? boundaryTypes) =>
        new() { Document = new DocumentRules { Creation = new CreationRestriction { Mode = mode, BoundaryTypes = boundaryTypes } } };

    private DocTypeRulesService CreateService(params IEffectiveRulesContributor[] contributors) =>
        new(this.contentTypeService.Object, this.store.Object, contributors, [], this.logger.Object);

    private DocTypeRulesService CreateService(params IRuleWarningProvider[] warningProviders) =>
        new(this.contentTypeService.Object, this.store.Object, [], warningProviders, this.logger.Object);

    private DocTypeRulesService CreateService() => this.CreateService(Array.Empty<IRuleWarningProvider>());

    private static async Task<EffectiveRules> EffectiveAsync(DocTypeRulesService from, TestType type) =>
        (await from.GetEffectiveAsync([type.Key], [], CancellationToken.None)).Single();

    private TestType Add(string alias, params TestType[] compositions)
    {
        var shortStringHelper = new DefaultShortStringHelper(Options.Create(new RequestHandlerSettings()));

        var contentType = new ContentType(shortStringHelper, -1) { Alias = alias, Name = alias, Key = Guid.NewGuid() };
        var group = new PropertyGroup(false) { Alias = alias + "Group", Name = alias, Key = Guid.NewGuid() };
        contentType.PropertyGroups.Add(group);
        var property = new PropertyType(shortStringHelper, "Umbraco.TextBox", ValueStorageType.Nvarchar)
        {
            Alias = alias + "Title",
            Name = alias,
            Key = Guid.NewGuid(),
        };
        Assert.That(contentType.AddPropertyType(property, group.Alias), Is.True);

        foreach (TestType composition in compositions)
        {
            Assert.That(contentType.AddContentType(composition.ContentType), Is.True);
        }

        this.contentTypes[contentType.Key] = contentType;
        return new TestType(contentType, property.Key, group.Key);
    }

    private void Store(TestType type) =>
        this.stored[type.Key] = new DocTypeRuleSet
        {
            Document = Document(),
            Properties = { [type.Property] = Property() },
            Containers = { [type.Container] = Container() },
        };

    private async Task AssertInvalidAsync(Guid documentTypeKey, DocTypeRuleSet rules, Guid offendingKey)
    {
        SaveRulesResult result = await this.service.SaveAsync(documentTypeKey, rules, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Invalid));
            Assert.That(result.Errors, Has.Count.EqualTo(1));
            Assert.That(result.Errors.FirstOrDefault(), Does.Contain(offendingKey.ToString()));
        });
        this.VerifyNothingStored();
    }

    private async Task AssertInvalidAsync(Guid documentTypeKey, DocTypeRuleSet rules, string error)
    {
        SaveRulesResult result = await this.service.SaveAsync(documentTypeKey, rules, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Invalid));
            Assert.That(result.Errors, Is.EqualTo(new[] { error }));
        });
        this.VerifyNothingStored();
    }

    private void VerifyNothingStored() =>
        this.store.Verify(
            s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<DocTypeRuleSet>(), It.IsAny<CancellationToken>()),
            Times.Never);

    private sealed class Contributor(Action<EffectiveRules, EffectiveRulesContext> apply) : IEffectiveRulesContributor
    {
        public void Apply(EffectiveRules effective, EffectiveRulesContext context) => apply(effective, context);
    }

    private sealed class WarningProvider(Func<DocTypeRuleSet, IContentType, IEnumerable<RuleWarning>> warnings) : IRuleWarningProvider
    {
        public IEnumerable<RuleWarning> GetWarnings(DocTypeRuleSet rules, IContentType contentType) => warnings(rules, contentType);
    }

    private sealed record TestType(ContentType ContentType, Guid Property, Guid Container)
    {
        public Guid Key => this.ContentType.Key;
    }
}
