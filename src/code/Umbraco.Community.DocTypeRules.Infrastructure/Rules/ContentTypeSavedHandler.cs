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
/// "show only when" and "mandatory when" rules whose trigger is gone. Umbraco publishes the notification after the save is
/// committed, so a failure is logged and does not fail the request; the next save prunes again.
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
                List<(Guid Property, string Rule)> removed = RemoveOrphanedConditions(contentType, rules);
                if (changed || removed.Count > 0)
                {
                    await store.SaveAsync(contentType.Key, rules, cancellationToken);
                }

                foreach ((Guid property, string rule) in removed)
                {
                    logger.LogWarning(
                        "Doctype Rules: removed \"{Rule}\" from property {PropertyKey} of document type {DocumentTypeKey}: the property it depended on is gone.",
                        rule,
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

    // Returns which rule was removed from which property.
    private static List<(Guid Property, string Rule)> RemoveOrphanedConditions(IContentType contentType, DocTypeRuleSet rules)
    {
        KeyValuePair<Guid, PropertyRules>[] conditional =
            [.. rules.Properties.Where(pair => pair.Value?.ShowWhen is not null || pair.Value?.MandatoryWhen is not null)];
        if (conditional.Length == 0)
        {
            return [];
        }

        HashSet<Guid> existing = [.. contentType.CompositionPropertyTypes.Select(p => p.Key)];
        bool IsOrphaned(List<RuleCondition>? conditions) =>
            conditions?.OfType<RuleCondition>().Any(condition => !existing.Contains(condition.Trigger)) == true;

        List<(Guid Property, string Rule)> removed = [];
        foreach ((Guid key, PropertyRules section) in conditional)
        {
            if (IsOrphaned(section.ShowWhen))
            {
                section.ShowWhen = null;
                removed.Add((key, "show only when"));
            }

            if (IsOrphaned(section.MandatoryWhen))
            {
                section.MandatoryWhen = null;
                removed.Add((key, "mandatory when"));
            }
        }

        return removed;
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
