// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Rules;

/// <summary>
/// Prunes the rules of saved document types: rules of properties and tabs or groups that are no longer on the type, and
/// document rules of element types. Umbraco publishes the notification after the save is committed, so a failure is
/// logged and does not fail the request; the next save prunes again.
/// </summary>
/// <param name="store">The stored rules.</param>
/// <param name="logger">The logger.</param>
internal sealed class ContentTypeSavedHandler(IDocTypeRulesStore store, ILogger<ContentTypeSavedHandler> logger)
    : INotificationAsyncHandler<ContentTypeSavedNotification>
{
    /// <inheritdoc />
    public async Task HandleAsync(ContentTypeSavedNotification notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        IContentType[] saved = [.. notification.SavedEntities];
        IReadOnlyDictionary<Guid, DocTypeRuleSet> stored;
        try
        {
            stored = await store.GetManyAsync([.. saved.Select(t => t.Key)], cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Doctype Rules: reading the rules of saved document types failed.");
            return;
        }

        foreach (IContentType contentType in saved)
        {
            try
            {
                if (stored.TryGetValue(contentType.Key, out DocTypeRuleSet? rules) && Prune(contentType, rules))
                {
                    await store.SaveAsync(contentType.Key, rules, cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Doctype Rules: removing outdated rules of document type {DocumentTypeKey} failed.", contentType.Key);
            }
        }
    }

    private static bool Prune(IContentType contentType, DocTypeRuleSet rules)
    {
        bool changed = RemoveMissing(rules.Properties, contentType.PropertyTypes.Select(p => p.Key));
        changed |= RemoveMissing(rules.Containers, contentType.PropertyGroups.Select(g => g.Key));

        if (contentType.IsElement && !rules.Document.IsEmpty)
        {
            rules.Document = new DocumentRules();
            changed = true;
        }

        return changed;
    }

    private static bool RemoveMissing<TSection>(Dictionary<Guid, TSection> sections, IEnumerable<Guid> existing)
    {
        Guid[] missing = [.. sections.Keys.Except(existing)];
        foreach (Guid key in missing)
        {
            sections.Remove(key);
        }

        return missing.Length > 0;
    }
}
