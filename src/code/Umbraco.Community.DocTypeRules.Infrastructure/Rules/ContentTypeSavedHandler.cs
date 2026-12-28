// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Rules;

/// <summary>
/// Prunes the rules of saved document types: rules of properties and tabs or groups that are no longer on the type, and
/// document rules of element types. Also removes, from those types and the types that use them as a composition, the
/// "show only when" rules whose trigger is gone. Umbraco publishes the notification after the save is committed, so a failure is
/// logged and does not fail the request; the next save prunes again.
/// </summary>
/// <param name="store">The stored rules.</param>
/// <param name="contentTypeService">Umbraco's document types.</param>
/// <param name="logger">The logger.</param>
internal sealed class ContentTypeSavedHandler(
    IDocTypeRulesStore store,
    IContentTypeService contentTypeService,
    ILogger<ContentTypeSavedHandler> logger)
    : INotificationAsyncHandler<ContentTypeSavedNotification>
{
    /// <inheritdoc />
    public async Task HandleAsync(ContentTypeSavedNotification notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        IContentType[] saved = [.. notification.SavedEntities];
        Dictionary<Guid, IContentType> affected = this.WithTypesThatUse(saved);
        IReadOnlyDictionary<Guid, DocTypeRuleSet> stored;
        try
        {
            stored = await store.GetManyAsync([.. affected.Keys], cancellationToken);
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

        HashSet<Guid> savedKeys = [.. saved.Select(t => t.Key)];
        foreach (IContentType contentType in affected.Values)
        {
            try
            {
                if (!stored.TryGetValue(contentType.Key, out DocTypeRuleSet? rules))
                {
                    continue;
                }

                // A type that only uses a saved one is not pruned: it did not change itself.
                bool changed = savedKeys.Contains(contentType.Key) && Prune(contentType, rules);
                Guid[] orphaned = RemoveOrphanedConditions(contentType, rules);
                if (changed || orphaned.Length > 0)
                {
                    await store.SaveAsync(contentType.Key, rules, cancellationToken);
                }

                foreach (Guid property in orphaned)
                {
                    logger.LogWarning(
                        "Doctype Rules: removed \"show only when\" from property {PropertyKey} of document type {DocumentTypeKey}: the property it depended on is gone.",
                        property,
                        contentType.Key);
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

    // The saved types, and the types that use one of them as a composition: their conditions can point at its properties.
    private Dictionary<Guid, IContentType> WithTypesThatUse(IContentType[] saved)
    {
        Dictionary<Guid, IContentType> affected = saved.ToDictionary(t => t.Key);
        try
        {
            foreach (IContentType contentType in contentTypeService.GetAll()
                .Where(t => t.CompositionKeys().Any(key => saved.Any(s => s.Key == key))))
            {
                affected.TryAdd(contentType.Key, contentType);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Doctype Rules: reading the document types that use the saved ones failed.");
        }

        return affected;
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

    // Returns the keys of the properties that lost their conditions.
    private static Guid[] RemoveOrphanedConditions(IContentType contentType, DocTypeRuleSet rules)
    {
        KeyValuePair<Guid, PropertyRules>[] conditional = [.. rules.Properties.Where(pair => pair.Value?.ShowWhen is not null)];
        if (conditional.Length == 0)
        {
            return [];
        }

        HashSet<Guid> existing = [.. contentType.CompositionPropertyTypes.Select(p => p.Key)];
        List<Guid> orphaned = [];
        foreach ((Guid key, PropertyRules section) in conditional)
        {
            if (section.ShowWhen!.OfType<RuleCondition>().Any(condition => !existing.Contains(condition.Trigger)))
            {
                section.ShowWhen = null;
                orphaned.Add(key);
            }
        }

        return [.. orphaned];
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
