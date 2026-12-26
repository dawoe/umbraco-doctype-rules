// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Protection;
using Umbraco.Extensions;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Protection;

/// <summary>
/// Refuses unpublishing and deleting what the protection rules forbid, for every user. A notification with several items
/// is refused as a whole, with the message of the first refusal. Exceptions are not caught: the operation then fails,
/// which is better than leaving a page unprotected.
/// </summary>
/// <param name="types">Answers which document types have a rule.</param>
/// <param name="decision">Decides whether an operation is allowed.</param>
/// <param name="contentTypes">Finds the document types that are deleted together with a document type.</param>
/// <param name="logger">The logger.</param>
internal sealed class ProtectionNotificationHandler(
    IProtectedTypesProvider types,
    ProtectionDecision decision,
    IContentTypeService contentTypes,
    ILogger<ProtectionNotificationHandler> logger)
    : INotificationAsyncHandler<ContentUnpublishingNotification>,
        INotificationAsyncHandler<ContentPublishingNotification>,
        INotificationAsyncHandler<ContentMovingToRecycleBinNotification>,
        INotificationAsyncHandler<ContentDeletingNotification>,
        INotificationAsyncHandler<ContentEmptyingRecycleBinNotification>,
        INotificationAsyncHandler<ContentTypeDeletingNotification>
{
    /// <inheritdoc />
    public async Task HandleAsync(ContentUnpublishingNotification notification, CancellationToken cancellationToken)
    {
        ProtectedTypes protectedTypes = await types.GetAsync(cancellationToken);
        if (protectedTypes.IsEmpty)
        {
            return;
        }

        if (this.FirstPageRefusal("unpublish", notification.UnpublishedEntities, page => decision.Unpublish(page, protectedTypes)) is { } message)
        {
            notification.CancelOperation(Refusal(message));
        }
    }

    /// <inheritdoc />
    public async Task HandleAsync(ContentPublishingNotification notification, CancellationToken cancellationToken)
    {
        // Unpublishing one language is a publish of the page. It has to be refused here: cancelling the unpublishing
        // notification of the last language comes too late.
        IContent[] unpublishing = notification.PublishedEntities
            .Where(content => content.GetCulturesUnpublishing() is { Count: > 0 })
            .ToArray();

        // Before the rules are read: a plain publish must also work when they cannot be.
        if (unpublishing.Length == 0)
        {
            return;
        }

        ProtectedTypes protectedTypes = await types.GetAsync(cancellationToken);
        if (protectedTypes.IsEmpty)
        {
            return;
        }

        if (this.FirstPageRefusal("unpublish language", unpublishing, page => decision.Unpublish(page, protectedTypes)) is { } message)
        {
            notification.CancelOperation(Refusal(message));
        }
    }

    /// <inheritdoc />
    public async Task HandleAsync(ContentMovingToRecycleBinNotification notification, CancellationToken cancellationToken)
    {
        ProtectedTypes protectedTypes = await types.GetAsync(cancellationToken);
        if (protectedTypes.IsEmpty)
        {
            return;
        }

        IEnumerable<IContent> moving = notification.MoveInfoCollection.Select(info => info.Entity);

        if (this.FirstPageRefusal("move to recycle bin", moving, page => decision.Trash(page, protectedTypes)) is { } message)
        {
            notification.CancelOperation(Refusal(message));
        }
    }

    /// <inheritdoc />
    public async Task HandleAsync(ContentDeletingNotification notification, CancellationToken cancellationToken)
    {
        ProtectedTypes protectedTypes = await types.GetAsync(cancellationToken);
        if (protectedTypes.IsEmpty)
        {
            return;
        }

        if (this.FirstPageRefusal("delete", notification.DeletedEntities, page => decision.Delete(page, protectedTypes)) is { } message)
        {
            notification.CancelOperation(Refusal(message));
        }
    }

    /// <inheritdoc />
    public async Task HandleAsync(ContentEmptyingRecycleBinNotification notification, CancellationToken cancellationToken)
    {
        ProtectedTypes protectedTypes = await types.GetAsync(cancellationToken);
        if (protectedTypes.IsEmpty)
        {
            return;
        }

        if (decision.EmptyRecycleBin(protectedTypes) is { } message)
        {
            this.Log("empty recycle bin", Constants.System.RecycleBinContentKey, message);

            // This notification has no CancelOperation.
            notification.Cancel = true;
            notification.Messages.Add(Refusal(message));
        }
    }

    /// <inheritdoc />
    public async Task HandleAsync(ContentTypeDeletingNotification notification, CancellationToken cancellationToken)
    {
        ProtectedTypes protectedTypes = await types.GetAsync(cancellationToken);
        if (protectedTypes.IsEmpty)
        {
            return;
        }

        foreach (IContentType type in notification.DeletedEntities)
        {
            // The notification names the type only; Umbraco also deletes the types that inherit from it.
            (Guid Key, string Name)[] deleted = contentTypes.GetDescendants(type.Id, andSelf: false)
                .Prepend(type)
                .Select(item => (item.Key, item.Name ?? item.Alias))
                .ToArray();

            if (decision.DeleteDocumentType(type.Name ?? type.Alias, deleted, protectedTypes) is { } message)
            {
                this.Log("delete document type", type.Key, message);
                notification.CancelOperation(Refusal(message));
                return;
            }
        }
    }

    private static EventMessage Refusal(string message) =>
        new(ProtectionMessages.Category, message, EventMessageType.Error);

    private static PageInfo Page(IContent content) =>
        new(
            content.Name ?? string.Empty,
            content.ContentType.Key,
            content.ContentType.Name ?? content.ContentType.Alias,
            content.Path,
            content.Published,
            content.Trashed);

    private string? FirstPageRefusal(string operation, IEnumerable<IContent> pages, Func<PageInfo, string?> decide)
    {
        foreach (IContent content in pages)
        {
            if (decide(Page(content)) is { } message)
            {
                this.Log(operation, content.Key, message);
                return message;
            }
        }

        return null;
    }

    private void Log(string operation, Guid? key, string message) =>
        logger.LogInformation("Doctype Rules refused to {Operation} (key {Key}): {Message}", operation, key, message);
}
