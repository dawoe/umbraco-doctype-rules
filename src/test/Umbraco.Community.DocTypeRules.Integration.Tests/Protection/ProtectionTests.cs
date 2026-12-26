// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.OperationStatus;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Tests.Common.Builders;
using Umbraco.Cms.Tests.Common.Builders.Extensions;
using Umbraco.Community.DocTypeRules.Core.Protection;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Protection;

/// <summary>
/// Tests that Umbraco's content and document type services refuse what the protection rules forbid. The document type
/// "page" gets the rules under test; "folder" never has any.
/// </summary>
[TestFixture]
internal sealed class ProtectionTests : DocTypeRulesTestBase
{
    private const string English = "en-US";
    private const string Danish = "da-DK";

    private IContentType pageType = null!;
    private IContentType folderType = null!;

    private IContentService ContentService => this.GetRequiredService<IContentService>();

    private IContentTypeService ContentTypeService => this.GetRequiredService<IContentTypeService>();

    /// <summary>
    /// Creates the two document types.
    /// </summary>
    /// <returns>A task.</returns>
    [SetUp]
    public async Task CreateTypesAsync()
    {
        this.pageType = await this.CreateTypeAsync("page");
        this.folderType = await this.CreateTypeAsync("folder");
    }

    /// <summary>
    /// A page with Prevent unpublish stays published.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Unpublishing_a_protected_page_is_refused()
    {
        IContent page = this.CreatePublished("Home", this.pageType);
        await this.ProtectAsync(this.pageType, preventUnpublish: true);

        PublishResult result = this.ContentService.Unpublish(page);

        this.AssertRefused(result, ProtectionMessages.CannotUnpublish("Home", "page"));
        Assert.That(this.Reload(page).Published, Is.True);
    }

    /// <summary>
    /// A published protected page below would go offline with its parent.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Unpublishing_the_parent_of_a_published_protected_page_is_refused()
    {
        IContent parent = this.CreatePublished("Parent", this.folderType);
        this.CreatePublished("Child", this.pageType, parent.Id);
        await this.ProtectAsync(this.pageType, preventUnpublish: true);

        PublishResult result = this.ContentService.Unpublish(parent);

        this.AssertRefused(result, ProtectionMessages.PagesBelow("Parent", "unpublished", 1, "Prevent unpublish"));
        Assert.That(this.Reload(parent).Published, Is.True);
    }

    /// <summary>
    /// Unpublishing one language counts as unpublishing.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Unpublishing_one_language_is_refused()
    {
        (IContent page, IContentType type) = await this.CreateVariantPageAsync([English, Danish]);
        await this.ProtectAsync(type, preventUnpublish: true);

        PublishResult result = this.ContentService.Unpublish(page, Danish);

        this.AssertRefused(result, ProtectionMessages.CannotUnpublish("Home", "variant"));
        IContent stored = this.Reload(page);
        Assert.Multiple(() =>
        {
            Assert.That(stored.Published, Is.True);
            Assert.That(stored.PublishedCultures, Is.EquivalentTo(new[] { English, Danish }));
        });
    }

    /// <summary>
    /// Publishing one language takes nothing offline, so the rules do not stop it.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Publishing_one_language_of_a_protected_page_is_allowed()
    {
        (IContent page, IContentType type) = await this.CreateVariantPageAsync([English]);
        await this.ProtectAsync(type, preventUnpublish: true, preventDelete: true);

        PublishResult result = this.ContentService.Publish(page, [Danish]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(this.Reload(page).PublishedCultures, Is.EquivalentTo(new[] { English, Danish }));
        });
    }

    /// <summary>
    /// Unpublishing the only published language would unpublish the page.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Unpublishing_the_last_language_is_refused_and_the_page_stays_published()
    {
        (IContent page, IContentType type) = await this.CreateVariantPageAsync([English]);
        await this.ProtectAsync(type, preventUnpublish: true);

        PublishResult result = this.ContentService.Unpublish(page, English);

        this.AssertRefused(result, ProtectionMessages.CannotUnpublish("Home", "variant"));
        IContent stored = this.Reload(page);
        Assert.Multiple(() =>
        {
            Assert.That(stored.Published, Is.True);
            Assert.That(stored.PublishedCultures, Is.EquivalentTo(new[] { English }));
        });
    }

    /// <summary>
    /// Prevent delete keeps a page out of the recycle bin.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Trashing_a_page_with_prevent_delete_is_refused()
    {
        IContent page = this.Create("Home", this.pageType);
        await this.ProtectAsync(this.pageType, preventDelete: true);

        OperationResult result = this.ContentService.MoveToRecycleBin(page);

        this.AssertRefused(result, ProtectionMessages.CannotDelete("Home", "page"));
        Assert.That(this.Reload(page).Trashed, Is.False);
    }

    /// <summary>
    /// Trashing a published page takes it offline, which Prevent unpublish forbids.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Trashing_a_published_page_with_prevent_unpublish_is_refused()
    {
        IContent page = this.CreatePublished("Home", this.pageType);
        await this.ProtectAsync(this.pageType, preventUnpublish: true);

        OperationResult result = this.ContentService.MoveToRecycleBin(page);

        this.AssertRefused(result, ProtectionMessages.CannotDeleteWhilePublished("Home", "page"));
        Assert.That(this.Reload(page).Trashed, Is.False);
    }

    /// <summary>
    /// A page that is not online can be trashed with only Prevent unpublish.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Trashing_an_unpublished_page_with_prevent_unpublish_is_allowed()
    {
        IContent page = this.Create("Home", this.pageType);
        await this.ProtectAsync(this.pageType, preventUnpublish: true);

        OperationResult result = this.ContentService.MoveToRecycleBin(page);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(this.Reload(page).Trashed, Is.True);
        });
    }

    /// <summary>
    /// A protected page protects the pages above it.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Trashing_the_parent_of_a_protected_page_is_refused()
    {
        IContent parent = this.Create("Parent", this.folderType);
        this.Create("Child", this.pageType, parent.Id);
        await this.ProtectAsync(this.pageType, preventDelete: true);

        OperationResult result = this.ContentService.MoveToRecycleBin(parent);

        this.AssertRefused(result, ProtectionMessages.PagesBelow("Parent", "deleted", 1, "Prevent delete"));
        Assert.That(this.Reload(parent).Trashed, Is.False);
    }

    /// <summary>
    /// A protected page cannot be deleted directly.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Deleting_a_protected_page_is_refused()
    {
        IContent page = this.Create("Home", this.pageType);
        await this.ProtectAsync(this.pageType, preventDelete: true);

        OperationResult result = this.ContentService.Delete(page);

        this.AssertRefused(result, ProtectionMessages.CannotDelete("Home", "page"));
        Assert.That(this.ContentService.GetById(page.Id), Is.Not.Null);
    }

    /// <summary>
    /// A rule that is switched on after a page was trashed keeps it in the bin, from where it can be restored.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Deleting_a_page_in_the_recycle_bin_whose_type_got_the_rule_later_is_refused_and_it_can_be_restored()
    {
        IContent page = this.Create("Home", this.pageType);
        this.Trash(page);
        await this.ProtectAsync(this.pageType, preventDelete: true);

        OperationResult result = this.ContentService.Delete(this.Reload(page));

        this.AssertRefused(result, ProtectionMessages.CannotDelete("Home", "page"));
        Assert.That(this.Reload(page).Trashed, Is.True);
        Assert.That(this.ContentService.Move(this.Reload(page), Constants.System.Root).Success, Is.True);
        Assert.That(this.Reload(page).Trashed, Is.False);
    }

    /// <summary>
    /// One protected page in the bin keeps the whole bin.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Emptying_the_recycle_bin_with_a_protected_page_deletes_nothing()
    {
        IContent free = this.Create("Free", this.folderType);
        IContent page = this.Create("Home", this.pageType);
        this.Trash(free);
        this.Trash(page);
        await this.ProtectAsync(this.pageType, preventDelete: true);

        OperationResult result = this.ContentService.EmptyRecycleBin();

        this.AssertRefused(result, ProtectionMessages.RecycleBin(1));
        Assert.Multiple(() =>
        {
            Assert.That(this.ContentService.GetById(free.Id), Is.Not.Null);
            Assert.That(this.ContentService.GetById(page.Id), Is.Not.Null);
        });
    }

    /// <summary>
    /// A bin without protected pages can be emptied while a type has a rule.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Emptying_the_recycle_bin_without_protected_pages_works()
    {
        IContent free = this.Create("Free", this.folderType);
        this.Trash(free);
        await this.ProtectAsync(this.pageType, preventUnpublish: true, preventDelete: true);

        OperationResult result = this.ContentService.EmptyRecycleBin();

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(this.ContentService.GetById(free.Id), Is.Null);
        });
    }

    /// <summary>
    /// The scheduled unpublish of a protected page is refused.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_scheduled_unpublish_of_a_protected_page_leaves_it_published()
    {
        IContent page = this.CreatePublished("Home", this.pageType);
        DateTime now = DateTime.UtcNow;
        this.ContentService.PersistContentSchedule(page, ContentScheduleCollection.CreateWithEntry(null, now.AddSeconds(5)));
        await this.ProtectAsync(this.pageType, preventUnpublish: true);

        List<PublishResult> results = this.ContentService.PerformScheduledPublish(now.AddMinutes(1)).ToList();

        Assert.That(results, Has.Count.EqualTo(1), "The schedule was not processed.");
        this.AssertRefused(results[0], ProtectionMessages.CannotUnpublish("Home", "page"));
        Assert.That(this.Reload(page).Published, Is.True);
    }

    /// <summary>
    /// Deleting a type would delete its protected pages.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Deleting_a_protected_document_type_with_pages_is_refused()
    {
        IContent page = this.Create("Home", this.pageType);
        await this.ProtectAsync(this.pageType, preventDelete: true);

        await this.AssertTypeDeletionRefusedAsync(this.pageType, ProtectionMessages.DocumentTypeOwnRule("page", "page", 1));
        Assert.That(this.ContentService.GetById(page.Id), Is.Not.Null);
    }

    /// <summary>
    /// A type with a rule and without pages can be deleted.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Deleting_a_protected_document_type_without_pages_works()
    {
        await this.ProtectAsync(this.pageType, preventUnpublish: true, preventDelete: true);

        ContentTypeOperationStatus status = await this.DeleteTypeAsync(this.pageType);

        Assert.Multiple(() =>
        {
            Assert.That(status, Is.EqualTo(ContentTypeOperationStatus.Success));
            Assert.That(this.ContentTypeService.Get(this.pageType.Key), Is.Null);
        });
    }

    /// <summary>
    /// Deleting a type deletes the types that inherit from it, with their pages.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Deleting_a_type_whose_inheriting_type_is_protected_is_refused()
    {
        IContentType child = await this.CreateTypeAsync("child", parent: this.pageType);
        IContent page = this.Create("Home", child);
        await this.ProtectAsync(child, preventDelete: true);

        await this.AssertTypeDeletionRefusedAsync(this.pageType, ProtectionMessages.DocumentTypeOwnRule("page", "child", 1));
        Assert.That(this.ContentService.GetById(page.Id), Is.Not.Null);
        Assert.That(this.ContentTypeService.Get(child.Key), Is.Not.Null);
    }

    /// <summary>
    /// Deleting a type deletes its pages, which would move a protected page below them to the recycle bin.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Deleting_a_type_with_a_protected_page_below_its_pages_is_refused()
    {
        IContent parent = this.Create("Parent", this.folderType);
        IContent child = this.Create("Child", this.pageType, parent.Id);
        await this.ProtectAsync(this.pageType, preventDelete: true);

        await this.AssertTypeDeletionRefusedAsync(this.folderType, ProtectionMessages.DocumentTypePagesBelow("folder", "Prevent delete"));
        Assert.Multiple(() =>
        {
            Assert.That(this.ContentService.GetById(parent.Id), Is.Not.Null);
            Assert.That(this.Reload(child).Trashed, Is.False);
        });
    }

    /// <summary>
    /// The pages of inheriting types are deleted too, so the pages below them count as well.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Deleting_a_type_is_refused_when_a_page_of_an_inheriting_type_has_a_protected_page_below()
    {
        IContentType inheriting = await this.CreateTypeAsync("inheriting", parent: this.folderType);
        IContent parent = this.Create("Parent", inheriting);
        IContent child = this.Create("Child", this.pageType, parent.Id);
        await this.ProtectAsync(this.pageType, preventDelete: true);

        await this.AssertTypeDeletionRefusedAsync(this.folderType, ProtectionMessages.DocumentTypePagesBelow("folder", "Prevent delete"));
        Assert.Multiple(() =>
        {
            Assert.That(this.ContentService.GetById(parent.Id), Is.Not.Null);
            Assert.That(this.Reload(child).Trashed, Is.False);
            Assert.That(this.ContentTypeService.Get(inheriting.Key), Is.Not.Null);
        });
    }

    /// <summary>
    /// The pages of a deleted type in the recycle bin are deleted too, and Umbraco gives up deleting all pages of the
    /// type when that would delete a protected page below one of them.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Deleting_a_type_with_a_protected_page_below_its_pages_in_the_recycle_bin_is_refused()
    {
        IContent parent = this.Create("Parent", this.folderType);
        IContent child = this.Create("Child", this.pageType, parent.Id);
        this.Trash(parent);
        await this.ProtectAsync(this.pageType, preventDelete: true);

        await this.AssertTypeDeletionRefusedAsync(this.folderType, ProtectionMessages.DocumentTypePagesBelow("folder", "Prevent delete"));
        Assert.Multiple(() =>
        {
            Assert.That(this.ContentService.GetById(parent.Id), Is.Not.Null);
            Assert.That(this.ContentService.GetById(child.Id), Is.Not.Null);
        });
    }

    /// <summary>
    /// The document rules of a composition do not apply to the types that use it.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_rule_on_a_composition_does_not_protect_the_types_that_use_it()
    {
        IContentType composed = await this.CreateTypeAsync("composed", composition: this.pageType);
        IContent page = this.CreatePublished("Home", composed);
        await this.ProtectAsync(this.pageType, preventUnpublish: true, preventDelete: true);

        Assert.That(this.ContentService.Unpublish(page).Success, Is.True);
        Assert.That(this.ContentService.MoveToRecycleBin(this.Reload(page)).Success, Is.True);
        Assert.That(this.ContentService.EmptyRecycleBin().Success, Is.True);
        Assert.That(this.ContentService.GetById(page.Id), Is.Null);
    }

    /// <summary>
    /// The server follows a rule that is switched off.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Switching_the_rule_off_allows_the_action_again()
    {
        IContent page = this.CreatePublished("Home", this.pageType);
        await this.ProtectAsync(this.pageType, preventUnpublish: true);
        Assert.That(this.ContentService.Unpublish(page).Success, Is.False);

        await this.ProtectAsync(this.pageType);
        PublishResult result = this.ContentService.Unpublish(this.Reload(page));

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(this.Reload(page).Published, Is.False);
        });
    }

    /// <summary>
    /// The rules stop unpublishing and deleting only.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Moving_copying_and_saving_a_protected_page_work()
    {
        IContent parent = this.CreatePublished("Parent", this.folderType);
        IContent page = this.CreatePublished("Home", this.pageType);
        await this.ProtectAsync(this.pageType, preventUnpublish: true, preventDelete: true);

        Assert.That(this.ContentService.Move(page, parent.Id).Success, Is.True);
        Assert.That(this.ContentService.Copy(this.Reload(page), Constants.System.Root, false), Is.Not.Null);
        IContent stored = this.Reload(page);
        stored.Name = "Renamed";
        Assert.That(this.ContentService.Save(stored).Success, Is.True);
        Assert.That(this.ContentService.Publish(stored, ["*"]).Success, Is.True);
        Assert.That(this.Reload(page).Published, Is.True);
    }

    /// <inheritdoc />
    protected override void CustomTestSetup(IUmbracoBuilder builder)
    {
        base.CustomTestSetup(builder);

        // Deleting a document type answers with a status only; the messages are read from the notification itself.
        builder.Services.AddSingleton<TypeDeletingRecorder>();
        builder.AddNotificationHandler<ContentTypeDeletingNotification, TypeDeletingHandler>();
    }

    private async Task<IContentType> CreateTypeAsync(
        string alias,
        IContentType? parent = null,
        IContentType? composition = null,
        ContentVariation variations = ContentVariation.Nothing)
    {
        var type = new ContentType(this.GetRequiredService<IShortStringHelper>(), -1)
        {
            Alias = alias,
            Name = alias,
            Icon = "icon-document",
            AllowedAsRoot = true,
            Variations = variations,
        };

        if (parent is not null)
        {
            type.SetParent(parent);
            Assert.That(type.AddContentType(parent), Is.True);
        }

        if (composition is not null)
        {
            Assert.That(type.AddContentType(composition), Is.True);
        }

        var result = await this.ContentTypeService.CreateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(result.Success, Is.True, result.Result.ToString());
        return this.ContentTypeService.Get(type.Key)!;
    }

    private async Task<(IContent Page, IContentType Type)> CreateVariantPageAsync(string[] published)
    {
        var languageResult = await this.GetRequiredService<ILanguageService>()
            .CreateAsync(new LanguageBuilder().WithCultureInfo(Danish).Build(), Constants.Security.SuperUserKey);
        Assert.That(languageResult.Success, Is.True, languageResult.Status.ToString());

        IContentType type = await this.CreateTypeAsync("variant", variations: ContentVariation.Culture);
        var page = new Content("Home", Constants.System.Root, type);
        page.SetCultureName("Home", English);
        page.SetCultureName("Hjem", Danish);
        Assert.That(this.ContentService.Save(page).Success, Is.True);
        Assert.That(this.ContentService.Publish(page, published).Success, Is.True);
        return (this.Reload(page), type);
    }

    private IContent Create(string name, IContentType type, int parentId = Constants.System.Root)
    {
        var page = new Content(name, parentId, type);
        Assert.That(this.ContentService.Save(page).Success, Is.True);
        return page;
    }

    private IContent CreatePublished(string name, IContentType type, int parentId = Constants.System.Root)
    {
        IContent page = this.Create(name, type, parentId);
        Assert.That(this.ContentService.Publish(page, ["*"]).Success, Is.True);
        return this.Reload(page);
    }

    private IContent Reload(IContent page) => this.ContentService.GetById(page.Id)!;

    private void Trash(IContent page) => Assert.That(this.ContentService.MoveToRecycleBin(page).Success, Is.True);

    private async Task ProtectAsync(IContentType type, bool preventUnpublish = false, bool preventDelete = false)
    {
        var rules = new DocTypeRuleSet
        {
            Document = new() { PreventUnpublish = preventUnpublish, PreventDelete = preventDelete },
        };

        SaveRulesResult result = await this.GetRequiredService<IDocTypeRulesService>()
            .SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', result.Errors));
    }

    private void AssertRefused(PublishResult result, string message)
    {
        Assert.That(result.Success, Is.False, "The operation went through.");
        AssertMessage(result.EventMessages, message);
    }

    private void AssertRefused(OperationResult? result, string message)
    {
        Assert.That(result!.Success, Is.False, "The operation went through.");
        AssertMessage(result.EventMessages, message);
    }

    private static void AssertMessage(EventMessages? messages, string message)
    {
        EventMessage sent = messages!.GetAll().Single();
        Assert.Multiple(() =>
        {
            Assert.That(sent.Message, Is.EqualTo(message));
            Assert.That(sent.Category, Is.EqualTo(ProtectionMessages.Category));
            Assert.That(sent.MessageType, Is.EqualTo(EventMessageType.Error));
        });
    }

    private Task<ContentTypeOperationStatus> DeleteTypeAsync(IContentType type) =>
        this.ContentTypeService.DeleteAsync(type.Key, Constants.Security.SuperUserKey);

    private async Task AssertTypeDeletionRefusedAsync(IContentType type, string message)
    {
        // The status is not asserted: Umbraco 17.0.0 answers Success for a cancelled deletion too, later versions
        // answer CancelledByNotification.
        await this.DeleteTypeAsync(type);

        Assert.Multiple(() =>
        {
            Assert.That(this.ContentTypeService.Get(type.Key), Is.Not.Null, "The document type was deleted.");
            AssertMessage(this.GetRequiredService<TypeDeletingRecorder>().Messages, message);
        });
    }

    private sealed class TypeDeletingRecorder
    {
        public EventMessages? Messages { get; set; }
    }

    private sealed class TypeDeletingHandler(TypeDeletingRecorder recorder)
        : INotificationHandler<ContentTypeDeletingNotification>
    {
        public void Handle(ContentTypeDeletingNotification notification) => recorder.Messages = notification.Messages;
    }
}
