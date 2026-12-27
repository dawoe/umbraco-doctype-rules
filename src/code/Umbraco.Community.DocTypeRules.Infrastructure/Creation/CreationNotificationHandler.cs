// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Community.DocTypeRules.Core.Creation;
using Umbraco.Community.DocTypeRules.Core.Protection;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Creation;

/// <summary>
/// Refuses pages over a creation restriction where Umbraco does not run <see cref="CreationRestrictionFilter"/>: when
/// code calls the content service itself, and for the pages below a copied page. Rules that cannot be read refuse
/// nothing.
/// </summary>
/// <param name="restrictionsProvider">Knows the restricted document types.</param>
/// <param name="decision">Decides whether a type may get a new page.</param>
/// <param name="logger">The logger.</param>
internal sealed class CreationNotificationHandler(
    ICreationRestrictionsProvider restrictionsProvider,
    CreationDecision decision,
    ILogger<CreationNotificationHandler> logger)
    : INotificationAsyncHandler<ContentSavingNotification>,
        INotificationAsyncHandler<ContentCopyingNotification>,
        INotificationAsyncHandler<ContentMovingNotification>
{
    /// <inheritdoc />
    public async Task HandleAsync(ContentSavingNotification notification, CancellationToken cancellationToken)
    {
        // The same object can be in the batch twice and is still one page. By reference, because all
        // unsaved pages have the same hash code, which would make a large batch slow.
        IContent[] newPages = notification.SavedEntities
            .Where(page => !page.HasIdentity)
            .Distinct<IContent>(ReferenceEqualityComparer.Instance)
            .ToArray();
        if (newPages.Length == 0)
        {
            return;
        }

        IReadOnlyDictionary<Guid, CreationRestriction> restrictions = await restrictionsProvider.GetAsync(cancellationToken);
        foreach (IGrouping<Guid, IContent> pages in newPages.GroupBy(page => page.ContentType.Key))
        {
            // Cancelling refuses the whole batch, so one refused page per type is enough.
            if (restrictions.TryGetValue(pages.Key, out CreationRestriction? restriction)
                && this.FirstRefusal(restriction, pages.ToArray()) is { } refused)
            {
                notification.CancelOperation(this.Refuse("save", refused.Page, refused.Refusal));
            }
        }
    }

    /// <inheritdoc />
    public async Task HandleAsync(ContentCopyingNotification notification, CancellationToken cancellationToken)
    {
        // For a page below the copied one, the parent key of the notification is still the target of the whole copy.
        // The parent id of the copy is its real parent.
        IContent copy = notification.Copy;
        CreationRefusal refusal = await this.DecideAsync(copy, copy.ParentId, exceptPageId: null, cancellationToken);
        if (refusal != CreationRefusal.None)
        {
            notification.CancelOperation(this.Refuse("copy", notification.Original, refusal));
        }
    }

    /// <inheritdoc />
    public async Task HandleAsync(ContentMovingNotification notification, CancellationToken cancellationToken)
    {
        // A restore from the recycle bin is a move too.
        foreach (MoveEventInfo<IContent> move in notification.MoveInfoCollection)
        {
            // The decision needs the id; Umbraco 17 still sets it.
#pragma warning disable CS0618 // Type or member is obsolete
            int newParentId = move.NewParentId;
#pragma warning restore CS0618 // Type or member is obsolete
            CreationRefusal refusal = await this.DecideAsync(move.Entity, newParentId, move.Entity.Id, cancellationToken);
            if (refusal != CreationRefusal.None)
            {
                notification.CancelOperation(this.Refuse("move", move.Entity, refusal));
                return;
            }
        }
    }

    // Null when the parent is saved in the same batch and has no id yet.
    private static int? ParentIdOf(IContent page)
    {
        try
        {
            return page.ParentId;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private async Task<CreationRefusal> DecideAsync(
        IContent page,
        int parentId,
        int? exceptPageId,
        CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<Guid, CreationRestriction> restrictions = await restrictionsProvider.GetAsync(cancellationToken);
        return restrictions.TryGetValue(page.ContentType.Key, out CreationRestriction? restriction)
            ? decision.Decide(restriction, page.ContentType.Key, parentId, exceptPageId)
            : CreationRefusal.None;
    }

    // The pages are the new pages of one type in a batch.
    private (IContent Page, CreationRefusal Refusal)? FirstRefusal(CreationRestriction restriction, IContent[] pages)
    {
        var usedScopes = new HashSet<int>();
        foreach (IContent page in pages)
        {
            int? knownParentId = ParentIdOf(page);

            // Without a parent id only "once in CMS" can be decided, which does not look at the parent.
            if (knownParentId is null && restriction.Mode != CreationMode.OnceInCms)
            {
                continue;
            }

            int parentId = knownParentId ?? Constants.System.Root;
            CreationRefusal refusal = decision.Decide(restriction, page.ContentType.Key, parentId);
            if (refusal != CreationRefusal.None)
            {
                return (page, refusal);
            }

            // The pages before this one are not in the database yet, so the decision did not count them.
            if (pages.Length > 1
                && decision.ScopeOf(restriction, parentId) is { } scope
                && !usedScopes.Add(scope))
            {
                return (page, CreationDecision.RefusalOf(restriction.Mode));
            }
        }

        return null;
    }

    private EventMessage Refuse(string operation, IContent page, CreationRefusal refusal)
    {
        string message = CreationMessages.For(refusal, page.ContentType.Name ?? page.ContentType.Alias);
        logger.LogInformation("Doctype Rules refused to {Operation} (key {Key}): {Message}", operation, page.Key, message);
        return new EventMessage(ProtectionMessages.Category, message, EventMessageType.Error);
    }
}
