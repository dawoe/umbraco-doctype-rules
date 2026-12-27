// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Tests.Common.Builders;
using Umbraco.Community.DocTypeRules.Core.Creation;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Creation;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Creation;

/// <summary>
/// Tests that <see cref="IContentService"/>, which does not run the content type filter, refuses what the creation
/// restrictions forbid. The contact type is the restricted one unless a test says otherwise, and starts without a page,
/// on this tree:
/// <code>
/// site (site)
///   section (section)
///   otherSection (section)
/// </code>
/// </summary>
[TestFixture]
internal sealed class CreationHandlerTests : DocTypeRulesTestBase
{
    private IContentType contactType = null!;
    private IContentType sectionType = null!;
    private IContentType siteType = null!;
    private IContent site = null!;
    private IContent section = null!;
    private IContent otherSection = null!;

    private IContentService ContentService => this.GetRequiredService<IContentService>();

    private CountingQuery Query => (CountingQuery)this.GetRequiredService<ICreationCountQuery>();

    /// <summary>
    /// Creates the types and the tree.
    /// </summary>
    /// <returns>A task.</returns>
    [SetUp]
    public async Task CreateTreeAsync()
    {
        this.contactType = await this.CreateTypeAsync("contact");
        this.sectionType = await this.CreateTypeAsync("section");
        this.siteType = await this.CreateTypeAsync("site");
        this.site = this.CreatePage("Site", this.siteType, Constants.System.Root);
        this.section = this.CreatePage("Section", this.sectionType, this.site.Id);
        this.otherSection = this.CreatePage("Other section", this.sectionType, this.site.Id);
    }

    /// <summary>
    /// A second page anywhere is refused when the type may exist once in the CMS.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_of_a_second_page_in_the_cms_is_refused()
    {
        await this.RestrictAsync(this.contactType, CreationMode.OnceInCms);
        this.CreatePage("Contact", this.contactType, this.section.Id);

        this.AssertSaveRefused(CreationRefusal.OnceInCms, new Content("Second", Constants.System.Root, this.contactType));
    }

    /// <summary>
    /// A second page is refused under the same parent and allowed under another one.
    /// </summary>
    /// <param name="atRoot">Whether the shared parent is the root.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_of_a_second_page_under_the_parent_is_refused([Values] bool atRoot)
    {
        await this.RestrictAsync(this.contactType, CreationMode.OnceUnderParent);
        int parentId = atRoot ? Constants.System.Root : this.section.Id;
        this.CreatePage("Contact", this.contactType, parentId);

        this.AssertSaveRefused(CreationRefusal.OnceUnderParent, new Content("Second", parentId, this.contactType));
        this.CreatePage("Elsewhere", this.contactType, this.otherSection.Id);
    }

    /// <summary>
    /// A second page is refused below the same boundary page and allowed outside it.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_of_a_second_page_below_the_boundary_is_refused()
    {
        await this.RestrictAsync(this.contactType, CreationMode.OnceUnderAncestor, this.siteType);
        this.CreatePage("Contact", this.contactType, this.section.Id);

        this.AssertSaveRefused(CreationRefusal.OnceUnderAncestor, new Content("Second", this.otherSection.Id, this.contactType));
        this.CreatePage("Outside", this.contactType, Constants.System.Root);
    }

    /// <summary>
    /// Content that already exceeds the limit can still be edited, and that costs no query.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_of_an_existing_page_is_never_refused([Values] CreationMode mode)
    {
        IContent first = this.CreatePage("First", this.contactType, this.section.Id);
        IContent second = this.CreatePage("Second", this.contactType, this.section.Id);
        await this.RestrictAsync(mode);
        first.Name = "First changed";
        second.Name = "Second changed";

        OperationResult one = this.ContentService.Save(first);
        OperationResult batch = this.ContentService.Save([first, second]);

        Assert.Multiple(() =>
        {
            Assert.That(one.Success, Is.True);
            Assert.That(batch.Success, Is.True);
            Assert.That(this.ContentService.GetById(second.Id)!.Name, Is.EqualTo("Second changed"));
            Assert.That(this.Query.Calls, Is.Zero);
        });
    }

    /// <summary>
    /// Two new pages that share one limit refuse the whole batch, also when the limit is not reached yet.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <param name="refusal">The reason of the refusal.</param>
    /// <returns>A task.</returns>
    [TestCase(CreationMode.OnceInCms, CreationRefusal.OnceInCms)]
    [TestCase(CreationMode.OnceUnderParent, CreationRefusal.OnceUnderParent)]
    [TestCase(CreationMode.OnceUnderAncestor, CreationRefusal.OnceUnderAncestor)]
    public async Task Save_of_two_new_pages_that_share_a_limit_refuses_the_batch(CreationMode mode, object refusal)
    {
        await this.RestrictAsync(mode);
        int secondParent = mode == CreationMode.OnceUnderParent ? this.section.Id : this.otherSection.Id;

        this.AssertSaveRefused(
            (CreationRefusal)refusal,
            new Content("First", this.section.Id, this.contactType),
            new Content("Second", secondParent, this.contactType),
            new Content("Unrestricted", this.site.Id, this.sectionType));
    }

    /// <summary>
    /// Two new pages that each have their own limit are saved together.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_of_two_new_pages_with_separate_limits_succeeds(
        [Values(CreationMode.OnceUnderParent, CreationMode.OnceUnderAncestor)] CreationMode mode)
    {
        await this.RestrictAsync(this.contactType, mode, mode == CreationMode.OnceUnderAncestor ? [this.sectionType] : []);
        var first = new Content("First", this.section.Id, this.contactType);
        var second = new Content("Second", this.otherSection.Id, this.contactType);

        OperationResult result = this.ContentService.Save([first, second]);

        Assert.That(result.Success, Is.True);
        Assert.That(new[] { first.HasIdentity, second.HasIdentity }, Is.All.True);
    }

    /// <summary>
    /// Two pages without a boundary page above them have no limit to share.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_of_two_new_pages_outside_every_boundary_succeeds()
    {
        await this.RestrictAsync(this.contactType, CreationMode.OnceUnderAncestor, this.siteType);

        OperationResult result = this.ContentService.Save(
        [
            new Content("First", Constants.System.Root, this.contactType),
            new Content("Second", Constants.System.Root, this.contactType),
        ]);

        Assert.That(result.Success, Is.True);
    }

    /// <summary>
    /// The same new page given twice is one page.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_of_the_same_new_page_twice_succeeds()
    {
        await this.RestrictAsync(this.contactType, CreationMode.OnceInCms);
        var page = new Content("Contact", this.section.Id, this.contactType);

        Assert.That(this.ContentService.Save([page, page]).Success, Is.True);
    }

    /// <summary>
    /// A batch with one page over its limit is refused as a whole.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_of_a_batch_with_one_page_over_the_limit_saves_nothing()
    {
        await this.RestrictAsync(this.contactType, CreationMode.OnceUnderParent);
        this.CreatePage("Contact", this.contactType, this.section.Id);

        this.AssertSaveRefused(
            CreationRefusal.OnceUnderParent,
            new Content("Allowed", this.otherSection.Id, this.contactType),
            new Content("Refused", this.section.Id, this.contactType));
    }

    /// <summary>
    /// Every refused type in a batch has its own message.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_of_a_batch_gives_one_message_per_refused_type()
    {
        await this.RestrictAsync(this.contactType, CreationMode.OnceUnderParent);
        await this.RestrictAsync(this.siteType, CreationMode.OnceInCms);

        OperationResult result = this.ContentService.Save(
        [
            new Content("First", this.section.Id, this.contactType),
            new Content("Second", this.section.Id, this.contactType),
            new Content("Third", this.section.Id, this.contactType),
            new Content("Second site", Constants.System.Root, this.siteType),
        ]);

        Assert.That(result.Success, Is.False);
        Assert.That(
            result.EventMessages!.GetAll().Select(message => message.Message),
            Is.EquivalentTo(new[]
            {
                CreationMessages.For(CreationRefusal.OnceUnderParent, "contact"),
                CreationMessages.For(CreationRefusal.OnceInCms, "site"),
            }));
    }

    /// <summary>
    /// Umbraco can save a new page together with its new parent. The parent has no id yet then, so only "once in the
    /// CMS" can be decided; the save must not fail on the missing id.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <param name="exists">Whether a page of the type exists.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_of_a_page_with_its_new_parent_is_refused_only_by_once_in_cms(
        [Values] CreationMode mode,
        [Values] bool exists)
    {
        await this.RestrictAsync(mode);
        if (exists)
        {
            this.CreatePage("Contact", this.contactType, Constants.System.Root);
        }

        var parent = new Content("Parent", this.site.Id, this.sectionType);
        var child = new Content("Child", parent, this.contactType);

        if (exists && mode == CreationMode.OnceInCms)
        {
            this.AssertSaveRefused(CreationRefusal.OnceInCms, parent, child);
            return;
        }

        Assert.That(this.ContentService.Save([parent, child]).Success, Is.True);
        Assert.That(child.ParentId, Is.EqualTo(parent.Id));
    }

    /// <summary>
    /// A copy counts as a new page under its target.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Copy_over_the_limit_is_refused()
    {
        await this.RestrictAsync(this.contactType, CreationMode.OnceUnderParent);
        IContent page = this.CreatePage("Contact", this.contactType, this.section.Id);

        IContent? beside = this.ContentService.Copy(page, this.section.Id, relateToOriginal: false);
        IContent? elsewhere = this.ContentService.Copy(page, this.otherSection.Id, relateToOriginal: false);

        Assert.Multiple(() =>
        {
            Assert.That(beside, Is.Null);
            Assert.That(this.ChildNames(this.section), Is.EqualTo(new[] { "Contact" }));
            Assert.That(elsewhere, Is.Not.Null);
        });
    }

    /// <summary>
    /// A page below the copied one that is over its limit is left out with everything below it. The rest is copied.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Copy_of_a_branch_leaves_out_a_refused_descendant_and_what_is_below_it()
    {
        await this.RestrictAsync(this.contactType, CreationMode.OnceInCms);
        IContent contact = this.CreatePage("Contact", this.contactType, this.section.Id);
        this.CreatePage("Below", this.sectionType, contact.Id);
        this.CreatePage("Beside", this.sectionType, this.section.Id);

        IContent? copy = this.ContentService.Copy(this.section, this.otherSection.Id, relateToOriginal: false);

        Assert.That(copy, Is.Not.Null);
        string?[] copied = this.ContentService.GetPagedDescendants(copy.Id, 0, 100, out _).Select(page => page.Name).ToArray();
        Assert.That(copied, Is.EqualTo(new[] { "Beside" }));
    }

    /// <summary>
    /// A copied descendant is checked under its copied parent. The target of the copy has a page of the type here, which
    /// would refuse the descendant if it were checked there.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Copy_of_a_branch_checks_a_descendant_under_its_copied_parent()
    {
        await this.RestrictAsync(this.contactType, CreationMode.OnceUnderParent);
        this.CreatePage("Contact", this.contactType, this.section.Id);
        this.CreatePage("Contact of the target", this.contactType, this.otherSection.Id);

        IContent? copy = this.ContentService.Copy(this.section, this.otherSection.Id, relateToOriginal: false);

        Assert.That(copy, Is.Not.Null);
        Assert.That(this.ChildNames(copy), Is.EqualTo(new[] { "Contact" }));
    }

    /// <summary>
    /// The only page of a type does not count itself when it is moved.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task Move_of_the_only_page_succeeds([Values] CreationMode mode)
    {
        await this.RestrictAsync(mode);
        IContent page = this.CreatePage("Contact", this.contactType, this.section.Id);

        OperationResult result = this.ContentService.Move(page, this.otherSection.Id);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(this.ContentService.GetById(page.Id)!.ParentId, Is.EqualTo(this.otherSection.Id));
        });
    }

    /// <summary>
    /// A move to a parent that has a page of the type is refused.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Move_over_the_limit_is_refused()
    {
        await this.RestrictAsync(this.contactType, CreationMode.OnceUnderParent);
        IContent page = this.CreatePage("Contact", this.contactType, this.section.Id);
        this.CreatePage("Other contact", this.contactType, this.otherSection.Id);

        OperationResult result = this.ContentService.Move(page, this.otherSection.Id);

        AssertRefused(result, CreationRefusal.OnceUnderParent);
        Assert.That(this.ContentService.GetById(page.Id)!.ParentId, Is.EqualTo(this.section.Id));
    }

    /// <summary>
    /// A page can be restored while no other page took its place.
    /// </summary>
    /// <param name="replaced">Whether another page took its place.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task Restore_over_the_limit_is_refused([Values] bool replaced)
    {
        await this.RestrictAsync(this.contactType, CreationMode.OnceInCms);
        IContent page = this.CreatePage("Contact", this.contactType, this.section.Id);
        Assert.That(this.ContentService.MoveToRecycleBin(page).Success, Is.True);
        if (replaced)
        {
            this.CreatePage("Replacement", this.contactType, this.otherSection.Id);
        }

        OperationResult result = this.ContentService.Move(this.ContentService.GetById(page.Id)!, this.section.Id);

        Assert.That(this.ContentService.GetById(page.Id)!.Trashed, Is.EqualTo(replaced));
        if (replaced)
        {
            AssertRefused(result, CreationRefusal.OnceInCms);
        }
        else
        {
            Assert.That(result.Success, Is.True);
        }
    }

    /// <summary>
    /// Rules that cannot be read restrict nothing. The restriction counts again as soon as they can be read.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_over_the_limit_succeeds_while_the_rules_cannot_be_read()
    {
        this.CreatePage("Contact", this.contactType, this.section.Id);
        await this.RestrictAsync(this.contactType, CreationMode.OnceInCms);
        var store = (BreakableStore)this.GetRequiredService<IDocTypeRulesStore>();

        store.IsBroken = true;
        OperationResult result = this.ContentService.Save(new Content("Second", this.section.Id, this.contactType));
        store.IsBroken = false;

        Assert.That(result.Success, Is.True);
        Assert.That(store.FailedReads, Is.EqualTo(1));
        this.AssertSaveRefused(CreationRefusal.OnceInCms, new Content("Third", this.section.Id, this.contactType));
    }

    /// <summary>
    /// A page of a type without a restriction costs no query, whatever other types have.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_page_of_an_unrestricted_type_costs_no_query()
    {
        await this.RestrictAsync(this.contactType, CreationMode.OnceInCms);

        IContent page = this.CreatePage("Page", this.sectionType, this.section.Id);
        Assert.That(this.ContentService.Copy(page, this.section.Id, relateToOriginal: false), Is.Not.Null);
        Assert.That(this.ContentService.Move(page, this.otherSection.Id).Success, Is.True);
        Assert.That(this.Query.Calls, Is.Zero);

        // The counter does count.
        this.CreatePage("Contact", this.contactType, this.section.Id);
        Assert.That(this.Query.Calls, Is.EqualTo(1));
    }

    /// <inheritdoc />
    protected override void CustomTestSetup(IUmbracoBuilder builder)
    {
        base.CustomTestSetup(builder);
        builder.Services.Replace(ServiceDescriptor.Singleton<ICreationCountQuery>(
            services => new CountingQuery(ActivatorUtilities.CreateInstance<CreationCountQuery>(services))));
        builder.Services.Replace(ServiceDescriptor.Singleton<IDocTypeRulesStore>(
            services => new BreakableStore(ActivatorUtilities.CreateInstance<DocTypeRulesStore>(services))));
    }

    private static void AssertRefused(OperationResult result, CreationRefusal refusal)
    {
        Assert.That(result.Success, Is.False, "The operation went through.");
        EventMessage sent = result.EventMessages!.GetAll().Single();
        Assert.Multiple(() =>
        {
            Assert.That(sent.Message, Is.EqualTo(CreationMessages.For(refusal, "contact")));
            Assert.That(sent.Category, Is.EqualTo("Doctype Rules"));
            Assert.That(sent.MessageType, Is.EqualTo(EventMessageType.Error));
        });
    }

    private void AssertSaveRefused(CreationRefusal refusal, params IContent[] pages)
    {
        int before = this.ContentService.Count();

        OperationResult result = pages.Length == 1 ? this.ContentService.Save(pages[0]) : this.ContentService.Save(pages);

        AssertRefused(result, refusal);
        Assert.Multiple(() =>
        {
            Assert.That(pages.Select(page => page.HasIdentity), Is.All.False);
            Assert.That(this.ContentService.Count(), Is.EqualTo(before));
        });
    }

    private string?[] ChildNames(IContent parent) =>
        this.ContentService.GetPagedChildren(parent.Id, 0, 100, out _).Select(page => page.Name).ToArray();

    private async Task<IContentType> CreateTypeAsync(string alias)
    {
        ContentType type = ContentTypeBuilder.CreateBasicContentType(alias, alias);
        type.AllowedAsRoot = true;
        var result = await this.GetRequiredService<IContentTypeService>().CreateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(result.Success, Is.True, result.Result.ToString());
        return type;
    }

    // Restricts the contact type; the site is the boundary of "once under an ancestor".
    private Task RestrictAsync(CreationMode mode) =>
        this.RestrictAsync(this.contactType, mode, mode == CreationMode.OnceUnderAncestor ? [this.siteType] : []);

    private async Task RestrictAsync(IContentType type, CreationMode mode, params IContentType[] boundaryTypes)
    {
        var rules = new DocTypeRuleSet
        {
            Document = new()
            {
                Creation = new CreationRestriction
                {
                    Mode = mode,
                    BoundaryTypes = boundaryTypes.Length == 0 ? null : boundaryTypes.Select(boundary => boundary.Key).ToList(),
                },
            },
        };
        SaveRulesResult result = await this.GetRequiredService<IDocTypeRulesService>()
            .SaveAsync(type.Key, rules, CancellationToken.None);
        Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', result.Errors));
    }

    private IContent CreatePage(string name, IContentType type, int parentId)
    {
        var page = new Content(name, parentId, type);
        Assert.That(this.ContentService.Save(page).Success, Is.True);
        return page;
    }

    // The real query, which also counts how often it is asked.
    private sealed class CountingQuery(ICreationCountQuery inner) : ICreationCountQuery
    {
        public int Calls { get; private set; }

        public int? FindPage(Guid pageKey)
        {
            this.Calls++;
            return inner.FindPage(pageKey);
        }

        public int CountInTree(Guid documentTypeKey, int? exceptPageId)
        {
            this.Calls++;
            return inner.CountInTree(documentTypeKey, exceptPageId);
        }

        public int CountChildren(int parentId, Guid documentTypeKey, int? exceptPageId)
        {
            this.Calls++;
            return inner.CountChildren(parentId, documentTypeKey, exceptPageId);
        }

        public int CountBelow(int pageId, Guid documentTypeKey, int? exceptPageId)
        {
            this.Calls++;
            return inner.CountBelow(pageId, documentTypeKey, exceptPageId);
        }

        public int? NearestOfTypes(int pageId, IReadOnlyCollection<Guid> documentTypeKeys)
        {
            this.Calls++;
            return inner.NearestOfTypes(pageId, documentTypeKeys);
        }
    }

    // The real store, whose reads of all rules can be made to fail.
    private sealed class BreakableStore(IDocTypeRulesStore inner) : IDocTypeRulesStore
    {
        public bool IsBroken { get; set; }

        public int FailedReads { get; private set; }

        public Task<DocTypeRuleSet?> GetAsync(Guid documentTypeKey, CancellationToken ct) => inner.GetAsync(documentTypeKey, ct);

        public Task<IReadOnlyDictionary<Guid, DocTypeRuleSet>> GetManyAsync(IReadOnlyCollection<Guid> keys, CancellationToken ct) =>
            inner.GetManyAsync(keys, ct);

        public Task<IReadOnlyDictionary<Guid, DocTypeRuleSet?>> GetAllAsync(CancellationToken ct)
        {
            if (!this.IsBroken)
            {
                return inner.GetAllAsync(ct);
            }

            this.FailedReads++;
            throw new InvalidOperationException("The rules cannot be read.");
        }

        public Task SaveAsync(Guid documentTypeKey, DocTypeRuleSet rules, CancellationToken ct) =>
            inner.SaveAsync(documentTypeKey, rules, ct);

        public Task DeleteAsync(Guid documentTypeKey, CancellationToken ct) => inner.DeleteAsync(documentTypeKey, ct);
    }
}
