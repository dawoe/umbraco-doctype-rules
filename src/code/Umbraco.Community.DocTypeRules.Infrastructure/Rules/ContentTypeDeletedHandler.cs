// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Rules;

/// <summary>
/// Removes the rules of deleted document types, their child types included, and takes their keys out of the boundary
/// types of other types' creation restrictions; a restriction left without boundary types is removed. Umbraco publishes
/// the notification after the delete is committed, so a failure is logged and does not fail the request.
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

        await this.RemoveFromBoundaryTypesAsync([.. notification.DeletedEntities.Select(t => t.Key)], cancellationToken);
    }

    private async Task RemoveFromBoundaryTypesAsync(HashSet<Guid> deleted, CancellationToken ct)
    {
        if (deleted.Count == 0)
        {
            return;
        }

        IReadOnlyDictionary<Guid, DocTypeRuleSet?> all;
        try
        {
            all = await store.GetAllAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Doctype Rules: the rules cannot be read, so deleted document types {DocumentTypeKeys} are not removed from boundary types.", string.Join(", ", deleted));
            return;
        }

        foreach ((Guid key, DocTypeRuleSet? rules) in all)
        {
            // The deleted types' own rules are handled above; rules that cannot be read are left as they are.
            if (deleted.Contains(key)
                || rules?.Document.Creation is not { BoundaryTypes: { } boundaryTypes }
                || boundaryTypes.RemoveAll(deleted.Contains) == 0)
            {
                continue;
            }

            bool restrictionRemoved = boundaryTypes.Count == 0;
            if (restrictionRemoved)
            {
                rules.Document.Creation = null;
            }

            try
            {
                await store.SaveAsync(key, rules, ct);
                if (restrictionRemoved)
                {
                    logger.LogWarning("Doctype Rules: all boundary document types of document type {DocumentTypeKey} are deleted, so its creation restriction is removed.", key);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                logger.LogError(ex, "Doctype Rules: removing deleted boundary document types from the rules of document type {DocumentTypeKey} failed.", key);
            }
        }
    }
}
