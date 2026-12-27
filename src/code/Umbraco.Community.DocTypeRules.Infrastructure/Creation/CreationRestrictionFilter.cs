// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.Filters;
using Umbraco.Community.DocTypeRules.Core.Creation;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Creation;

/// <summary>
/// Takes away the document types that are at the limit of their creation restriction. Umbraco runs it for the create
/// dialog, and when it validates the target of a create, copy, move or restore. Media and member types come here too;
/// they never have a restriction.
/// </summary>
/// <remarks>
/// Umbraco creates the filter once, so it and everything it uses must be safe as a singleton.
/// </remarks>
/// <param name="restrictionsProvider">Knows the restricted document types.</param>
/// <param name="decision">Decides whether a type may get a new page.</param>
/// <param name="idKeyMap">Turns page keys into ids.</param>
/// <param name="movingPage">Knows the page being moved, which must not count itself.</param>
internal sealed class CreationRestrictionFilter(
    ICreationRestrictionsProvider restrictionsProvider,
    CreationDecision decision,
    IIdKeyMap idKeyMap,
    IMovingPageAccessor movingPage) : IContentTypeFilter
{
    /// <inheritdoc />
    public Task<IEnumerable<TItem>> FilterAllowedAtRootAsync<TItem>(IEnumerable<TItem> contentTypes)
        where TItem : IContentTypeComposition =>
        this.FilterAsync(contentTypes, type => type.Key, () => Constants.System.Root);

    /// <inheritdoc />
    public Task<IEnumerable<ContentTypeSort>> FilterAllowedChildrenAsync(
        IEnumerable<ContentTypeSort> contentTypes,
        Guid parentContentTypeKey,
        Guid? parentContentKey) =>
        this.FilterAsync(contentTypes, type => type.Key, () => this.IdOf(parentContentKey));

    // The parent is looked up only when there is a restricted type to decide about.
    private async Task<IEnumerable<T>> FilterAsync<T>(IEnumerable<T> types, Func<T, Guid> keyOf, Func<int?> findParentId)
    {
        IReadOnlyDictionary<Guid, CreationRestriction> restrictions = await restrictionsProvider.GetAsync(CancellationToken.None);
        if (restrictions.Count == 0)
        {
            return types;
        }

        T[] all = types.ToArray();
        if (!all.Any(type => restrictions.ContainsKey(keyOf(type))))
        {
            return all;
        }

        int? parentId = findParentId();
        int? movingPageId = this.IdOf(movingPage.MovingPageKey);
        return all
            .Where(type => !restrictions.TryGetValue(keyOf(type), out CreationRestriction? restriction)
                || this.IsAllowed(restriction, keyOf(type), parentId, movingPageId))
            .ToArray();
    }

    // Without a known parent only "once in CMS" can be decided, which does not look at the parent.
    private bool IsAllowed(CreationRestriction restriction, Guid typeKey, int? parentId, int? movingPageId) =>
        (parentId is null && restriction.Mode != CreationMode.OnceInCms)
        || decision.Decide(restriction, typeKey, parentId ?? Constants.System.Root, movingPageId) == CreationRefusal.None;

    // Null without a key, and for a page that does not exist.
    private int? IdOf(Guid? pageKey) =>
        pageKey is { } key && idKeyMap.GetIdForKey(key, UmbracoObjectTypes.Document) is { Success: true } id
            ? id.Result
            : null;
}
