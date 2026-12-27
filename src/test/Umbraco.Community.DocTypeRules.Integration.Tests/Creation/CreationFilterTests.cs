// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.ContentEditing;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.OperationStatus;
using Umbraco.Cms.Tests.Common.Builders;
using Umbraco.Cms.Tests.Common.Builders.Extensions;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Creation;

/// <summary>
/// Tests the registered content type filter through the Umbraco services that run it. The contact type is the
/// restricted one. It is allowed at the root and under both other types, and starts without a page, on this tree:
/// <code>
/// site (site)
///   section (section)
///   otherSection (section)
/// </code>
/// </summary>
[TestFixture]
internal sealed class CreationFilterTests : DocTypeRulesTestBase
{
    private IContentType contactType = null!;
    private IContentType sectionType = null!;
    private IContentType siteType = null!;
    private IContent site = null!;
    private IContent section = null!;
    private IContent otherSection = null!;

    private IContentService ContentService => this.GetRequiredService<IContentService>();

    private IContentTypeService ContentTypeService => this.GetRequiredService<IContentTypeService>();

    private IContentEditingService EditingService => this.GetRequiredService<IContentEditingService>();

    /// <summary>
    /// Creates the types and the tree.
    /// </summary>
    /// <returns>A task.</returns>
    [SetUp]
    public async Task CreateTreeAsync()
    {
        this.contactType = await this.CreateTypeAsync("contact");
        this.sectionType = await this.CreateTypeAsync("section", this.contactType);
        this.siteType = await this.CreateTypeAsync("site", this.contactType, this.sectionType);
        this.site = this.CreatePage("Site", this.siteType, Constants.System.Root);
        this.section = this.CreatePage("Section", this.sectionType, this.site.Id);
        this.otherSection = this.CreatePage("Other section", this.sectionType, this.site.Id);
    }

    /// <summary>
    /// Once in CMS: a page anywhere takes the type away everywhere, until it is in the recycle bin.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Once_in_cms_is_offered_nowhere_while_a_page_exists()
    {
        await this.RestrictAsync(CreationMode.OnceInCms);
        Assert.That(await this.OfferedAsync(), Is.EqualTo((true, true, true)));

        IContent page = this.CreatePage("Contact", this.contactType, this.section.Id);
        Assert.That(await this.OfferedAsync(), Is.EqualTo((false, false, false)));
        Assert.That(await this.OfferedWithoutParentPageAsync(), Is.False);

        this.Trash(page);
        Assert.That(await this.OfferedAsync(), Is.EqualTo((true, true, true)));
    }

    /// <summary>
    /// Once under parent: a page takes the type away under its own parent only.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Once_under_parent_is_not_offered_beside_a_page()
    {
        await this.RestrictAsync(CreationMode.OnceUnderParent);
        Assert.That(await this.OfferedAsync(), Is.EqualTo((true, true, true)));

        IContent page = this.CreatePage("Contact", this.contactType, this.section.Id);
        Assert.That(await this.OfferedAsync(), Is.EqualTo((true, false, true)));
        Assert.That(await this.OfferedWithoutParentPageAsync(), Is.True);

        this.Trash(page);
        Assert.That(await this.OfferedAsync(), Is.EqualTo((true, true, true)));
    }

    /// <summary>
    /// Once under parent also counts at the root.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Once_under_parent_is_not_offered_at_the_root_beside_a_root_page()
    {
        await this.RestrictAsync(CreationMode.OnceUnderParent);

        IContent page = this.CreatePage("Contact", this.contactType, Constants.System.Root);
        Assert.That(await this.OfferedAsync(), Is.EqualTo((false, true, true)));
        Assert.That(await this.OfferedWithoutParentPageAsync(), Is.True);

        this.Trash(page);
        Assert.That(await this.OfferedAsync(), Is.EqualTo((true, true, true)));
    }

    /// <summary>
    /// Once under ancestor: a page takes the type away in the whole part of the site below the boundary page, not at the
    /// root.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Once_under_ancestor_is_not_offered_below_the_same_boundary()
    {
        await this.RestrictAsync(CreationMode.OnceUnderAncestor, this.siteType);
        Assert.That(await this.OfferedAsync(), Is.EqualTo((true, true, true)));

        IContent page = this.CreatePage("Contact", this.contactType, this.section.Id);
        Assert.That(await this.OfferedAsync(), Is.EqualTo((true, false, false)));
        Assert.That(await this.OfferedWithoutParentPageAsync(), Is.True);

        this.Trash(page);
        Assert.That(await this.OfferedAsync(), Is.EqualTo((true, true, true)));
    }

    /// <summary>
    /// The other document types keep their order when a type is taken away.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Other_document_types_keep_their_order()
    {
        Guid[] rootBefore = await RootKeysAsync(this.ContentTypeService);
        Guid[] childrenBefore = await ChildKeysAsync(this.ContentTypeService, this.siteType.Key, this.site.Key);
        await this.RestrictAsync(CreationMode.OnceInCms);
        this.CreatePage("Contact", this.contactType, this.section.Id);

        Guid[] rootAfter = await RootKeysAsync(this.ContentTypeService);
        Guid[] childrenAfter = await ChildKeysAsync(this.ContentTypeService, this.siteType.Key, this.site.Key);

        Assert.Multiple(() =>
        {
            Assert.That(rootBefore, Has.Length.EqualTo(3));
            Assert.That(rootAfter, Is.EqualTo(rootBefore.Where(key => key != this.contactType.Key)));
            Assert.That(childrenBefore, Has.Length.EqualTo(2));
            Assert.That(childrenAfter, Is.EqualTo(childrenBefore.Where(key => key != this.contactType.Key)));
        });
    }

    /// <summary>
    /// The lists of media and member types are the same with and without restrictions.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Media_and_member_types_are_not_restricted()
    {
        IMediaTypeService mediaTypes = this.GetRequiredService<IMediaTypeService>();
        IMemberTypeService memberTypes = this.GetRequiredService<IMemberTypeService>();
        Guid folder = mediaTypes.Get(Constants.Conventions.MediaTypes.Folder)!.Key;
        Guid[] mediaRoot = await RootKeysAsync(mediaTypes);
        Guid[] mediaChildren = await ChildKeysAsync(mediaTypes, folder, null);
        Guid[] memberRoot = await RootKeysAsync(memberTypes);

        await this.RestrictAsync(CreationMode.OnceInCms);
        this.CreatePage("Contact", this.contactType, this.section.Id);

        Assert.That(mediaRoot, Is.Not.Empty);
        Assert.That(mediaChildren, Is.Not.Empty);
        Assert.That(await RootKeysAsync(mediaTypes), Is.EqualTo(mediaRoot));
        Assert.That(await ChildKeysAsync(mediaTypes, folder, null), Is.EqualTo(mediaChildren));
        Assert.That(await RootKeysAsync(memberTypes), Is.EqualTo(memberRoot));
    }

    /// <summary>
    /// The first page can be created and the second is refused, under a page and at the root.
    /// </summary>
    /// <param name="atRoot">Whether the pages are created at the root.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task Create_over_the_limit_is_refused([Values] bool atRoot)
    {
        await this.RestrictAsync(CreationMode.OnceUnderParent);
        Guid? parent = atRoot ? null : this.section.Key;

        ContentEditingOperationStatus first = await this.CreateAsync("First", parent);
        ContentEditingOperationStatus second = await this.CreateAsync("Second", parent);
        ContentEditingOperationStatus elsewhere = await this.CreateAsync("Elsewhere", this.otherSection.Key);

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(ContentEditingOperationStatus.Success));
            Assert.That(second, Is.EqualTo(ContentEditingOperationStatus.NotAllowed));
            Assert.That(elsewhere, Is.EqualTo(ContentEditingOperationStatus.Success));
        });
    }

    /// <summary>
    /// A copy counts as a new page under its target.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Copy_over_the_limit_is_refused()
    {
        await this.RestrictAsync(CreationMode.OnceUnderParent);
        IContent page = this.CreatePage("Contact", this.contactType, this.section.Id);

        var beside = await this.EditingService.CopyAsync(page.Key, this.section.Key, false, false, Constants.Security.SuperUserKey);
        var elsewhere = await this.EditingService.CopyAsync(page.Key, this.otherSection.Key, false, false, Constants.Security.SuperUserKey);

        Assert.Multiple(() =>
        {
            Assert.That(beside.Status, Is.EqualTo(ContentEditingOperationStatus.NotAllowed));
            Assert.That(elsewhere.Status, Is.EqualTo(ContentEditingOperationStatus.Success));
        });
    }

    /// <summary>
    /// A page can be restored while no other page took its place.
    /// </summary>
    /// <param name="replaced">Whether another page took its place.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task Restore_over_the_limit_is_refused([Values] bool replaced)
    {
        await this.RestrictAsync(CreationMode.OnceInCms);
        IContent page = this.CreatePage("Contact", this.contactType, this.section.Id);
        this.Trash(page);
        if (replaced)
        {
            this.CreatePage("Replacement", this.contactType, this.otherSection.Id);
        }

        var result = await this.EditingService.RestoreAsync(page.Key, this.section.Key, Constants.Security.SuperUserKey);

        Assert.Multiple(() =>
        {
            Assert.That(
                result.Status,
                Is.EqualTo(replaced ? ContentEditingOperationStatus.NotAllowed : ContentEditingOperationStatus.Success));
            Assert.That(this.ContentService.GetById(page.Key)!.Trashed, Is.EqualTo(replaced));
        });
    }

    private static async Task<Guid[]> RootKeysAsync<T>(IContentTypeBaseService<T> service)
        where T : IContentTypeComposition =>
        (await service.GetAllAllowedAsRootAsync(0, 100)).Items.Select(type => type.Key).ToArray();

    private static async Task<Guid[]> ChildKeysAsync<T>(IContentTypeBaseService<T> service, Guid typeKey, Guid? pageKey)
        where T : IContentTypeComposition
    {
        var result = await service.GetAllowedChildrenAsync(typeKey, pageKey, 0, 100);
        Assert.That(result.Success, Is.True, result.Status.ToString());
        return result.Result!.Items.Select(type => type.Key).ToArray();
    }

    // Whether the create dialog offers the contact type at the root, under the section and under the other section.
    private async Task<(bool Root, bool Section, bool OtherSection)> OfferedAsync() =>
        ((await RootKeysAsync(this.ContentTypeService)).Contains(this.contactType.Key),
            (await ChildKeysAsync(this.ContentTypeService, this.sectionType.Key, this.section.Key)).Contains(this.contactType.Key),
            (await ChildKeysAsync(this.ContentTypeService, this.sectionType.Key, this.otherSection.Key)).Contains(this.contactType.Key));

    // Whether the type is offered to a caller that names the type of the parent and not the parent page.
    private async Task<bool> OfferedWithoutParentPageAsync() =>
        (await ChildKeysAsync(this.ContentTypeService, this.sectionType.Key, null)).Contains(this.contactType.Key);

    private async Task<ContentEditingOperationStatus> CreateAsync(string name, Guid? parentKey)
    {
        var model = new ContentCreateModel
        {
            ContentTypeKey = this.contactType.Key,
            ParentKey = parentKey,
            Variants = [new VariantModel { Name = name }],
        };
        return (await this.EditingService.CreateAsync(model, Constants.Security.SuperUserKey)).Status;
    }

    private async Task<IContentType> CreateTypeAsync(string alias, params IContentType[] allowedChildren)
    {
        ContentType type = ContentTypeBuilder.CreateBasicContentType(alias, alias);
        type.AllowedAsRoot = true;
        type.AllowedContentTypes = allowedChildren.Select((child, index) => new ContentTypeSort(child.Key, index, child.Alias)).ToArray();
        var result = await this.ContentTypeService.CreateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(result.Success, Is.True, result.Result.ToString());
        return type;
    }

    private async Task RestrictAsync(CreationMode mode, params IContentType[] boundaryTypes)
    {
        var rules = new DocTypeRuleSet
        {
            Document = new()
            {
                Creation = new CreationRestriction
                {
                    Mode = mode,
                    BoundaryTypes = boundaryTypes.Length == 0 ? null : boundaryTypes.Select(type => type.Key).ToList(),
                },
            },
        };
        SaveRulesResult result = await this.GetRequiredService<IDocTypeRulesService>()
            .SaveAsync(this.contactType.Key, rules, CancellationToken.None);
        Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', result.Errors));
    }

    private IContent CreatePage(string name, IContentType type, int parentId)
    {
        Content page = new ContentBuilder().WithContentType(type).WithName(name).WithParentId(parentId).Build();
        Assert.That(this.ContentService.Save(page).Success, Is.True);
        return page;
    }

    private void Trash(IContent page) => Assert.That(this.ContentService.MoveToRecycleBin(page).Success, Is.True);
}
