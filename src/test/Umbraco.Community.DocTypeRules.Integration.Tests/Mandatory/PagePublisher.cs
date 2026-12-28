// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.ContentPublishing;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.OperationStatus;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Mandatory;

/// <summary>
/// Publishes a saved page in each of the ways Umbraco has.
/// </summary>
/// <param name="contentService">The content service.</param>
/// <param name="publishingService">The publishing service.</param>
internal sealed class PagePublisher(IContentService contentService, IContentPublishingService publishingService)
{
    /// <summary>
    /// Publishes a page and asserts that Umbraco's answer and the stored state agree.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="path">The way to publish.</param>
    /// <param name="culture">The language, for a page that has them.</param>
    /// <returns>Whether the page was published, and what the answer says is invalid. A branch does not say.</returns>
    public async Task<(bool Published, string[] Invalid)> PublishAsync(IContent page, PublishPath path, string? culture = null)
    {
        // As stored: the caller's copy can hold more than what was saved.
        IContent stored = contentService.GetById(page.Id)!;
        (bool published, string status, string[] invalid) = path switch
        {
            PublishPath.Backoffice => await this.PublishFromBackofficeAsync(stored, culture),
            PublishPath.Code => FromResult(contentService.Publish(stored, [culture ?? "*"])),
            PublishPath.Branch => FromResult(
                contentService.PublishBranch(stored, PublishBranchFilter.IncludeUnpublished, [culture ?? "*"]).Single()),
            PublishPath.Schedule => FromResult(this.PublishOnSchedule(stored, culture)),
            _ => throw new ArgumentOutOfRangeException(nameof(path)),
        };

        // Another reason to refuse would make a test pass for nothing.
        Assert.That(published || status is "ContentInvalid" or "FailedPublishContentInvalid", Is.True, $"{path}: {status}");
        IContent after = contentService.GetById(page.Id)!;
        Assert.That(culture is null ? after.Published : after.IsCulturePublished(culture), Is.EqualTo(published), $"{path}: {status}");
        return (published, invalid);
    }

    private static (bool Published, string Status, string[] Invalid) FromResult(PublishResult result) =>
        (result.Success, result.Result.ToString(), [.. result.InvalidProperties?.Select(property => property.Alias) ?? []]);

    private async Task<(bool Published, string Status, string[] Invalid)> PublishFromBackofficeAsync(IContent page, string? culture)
    {
        Attempt<ContentPublishingResult, ContentPublishingOperationStatus> answer = await publishingService.PublishAsync(
            page.Key,
            [new CulturePublishScheduleModel { Culture = culture }],
            Constants.Security.SuperUserKey);
        return (answer.Success, answer.Status.ToString(), [.. answer.Result.InvalidPropertyAliases]);
    }

    private PublishResult PublishOnSchedule(IContent page, string? culture)
    {
        DateTime now = DateTime.UtcNow;
        contentService.PersistContentSchedule(
            page,
            ContentScheduleCollection.CreateWithEntry(culture ?? Constants.System.InvariantCulture, now.AddMinutes(-1), null));
        return contentService.PerformScheduledPublish(now).Single();
    }
}
