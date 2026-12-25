// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Rules;

/// <summary>
/// Removes the rules of deleted document types, their child types included. Umbraco publishes the notification after
/// the delete is committed, so a failure is logged and does not fail the request.
/// </summary>
/// <param name="store">The stored rules.</param>
/// <param name="logger">The logger.</param>
internal sealed class ContentTypeDeletedHandler(IDocTypeRulesStore store, ILogger<ContentTypeDeletedHandler> logger)
    : INotificationAsyncHandler<ContentTypeDeletedNotification>
{
    /// <inheritdoc />
    public async Task HandleAsync(ContentTypeDeletedNotification notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        foreach (IContentType contentType in notification.DeletedEntities)
        {
            try
            {
                await store.DeleteAsync(contentType.Key, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Doctype Rules: removing the rules of deleted document type {DocumentTypeKey} failed.", contentType.Key);
            }
        }
    }
}
