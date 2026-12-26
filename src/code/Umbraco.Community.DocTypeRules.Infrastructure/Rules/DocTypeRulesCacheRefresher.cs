// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Serialization;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Rules;

/// <summary>
/// Runs on every server when rules change, and drops the cached rules of the changed document types.
/// </summary>
/// <param name="appCaches">The app caches.</param>
/// <param name="serializer">The JSON serializer that carries payloads between servers.</param>
/// <param name="eventAggregator">The event aggregator.</param>
/// <param name="factory">The notification factory.</param>
/// <param name="cache">The cache of the rules store.</param>
internal sealed class DocTypeRulesCacheRefresher(
    AppCaches appCaches,
    IJsonSerializer serializer,
    IEventAggregator eventAggregator,
    ICacheRefresherNotificationFactory factory,
    DocTypeRulesCache cache)
    : PayloadCacheRefresherBase<DocTypeRulesCacheRefresherNotification, DocTypeRulesCachePayload>(appCaches, serializer, eventAggregator, factory)
{
    /// <summary>
    /// The fixed, never changing id of this cache refresher.
    /// </summary>
    public static readonly Guid UniqueId = new("b7a3d5e2-4c19-4f0a-9e6b-2d8f1a7c3e54");

    /// <inheritdoc />
    public override Guid RefresherUniqueId => UniqueId;

    /// <inheritdoc />
    public override string Name => "Doctype Rules";

    /// <inheritdoc />
    public override void RefreshInternal(DocTypeRulesCachePayload[] payloads)
    {
        foreach (DocTypeRulesCachePayload payload in payloads)
        {
            cache.Clear(payload.DocumentTypeKey);
        }

        base.RefreshInternal(payloads);
    }
}
