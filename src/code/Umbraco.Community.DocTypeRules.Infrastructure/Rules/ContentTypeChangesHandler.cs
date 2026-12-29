// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Notifications;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Rules;

/// <summary>
/// Counts a change when Umbraco has cleared its own cache of the content types, which it does on every server. A data type
/// counts too, because it decides the property editor of the properties that use it.
/// </summary>
/// <param name="changes">Counts the changes.</param>
internal sealed class ContentTypeChangesHandler(ContentTypeChanges changes)
    : INotificationHandler<ContentTypeCacheRefresherNotification>, INotificationHandler<DataTypeCacheRefresherNotification>
{
    /// <inheritdoc />
    public void Handle(ContentTypeCacheRefresherNotification notification) => changes.Count();

    /// <inheritdoc />
    public void Handle(DataTypeCacheRefresherNotification notification) => changes.Count();
}
