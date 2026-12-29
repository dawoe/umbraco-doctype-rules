// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Sync;
using Umbraco.Extensions;

namespace Umbraco.Community.DocTypeRules.Integration.Tests;

/// <summary>
/// The setup shared by the test bases, so the tests run with what a site has.
/// </summary>
internal static class DocTypeRulesTestSetup
{
    /// <summary>
    /// Replaces the test host's disabled cache and silent server messenger, and announces changed types as a site does.
    /// </summary>
    /// <param name="builder">The Umbraco builder of the test host.</param>
    public static void UseSiteCaching(IUmbracoBuilder builder)
    {
        // The test host disables caching; the cache tests need the runtime cache a site has.
        builder.Services.AddUnique(new AppCaches(new ObjectCacheAppCache(), NoAppCache.Instance, new IsolatedCaches(_ => NoAppCache.Instance)));

        // The test host's messenger delivers nothing; this one delivers to this server, as a site's messenger does.
        builder.Services.AddUnique<IServerMessenger, LocalServerMessenger>();

        // The test host does not register Umbraco's own handlers, which announce changed types to every server.
        builder.AddNotificationHandler<ContentTypeChangedNotification, ContentTypeChangedDistributedCacheNotificationHandler>();
        builder.AddNotificationHandler<DataTypeSavedNotification, DataTypeSavedDistributedCacheNotificationHandler>();
    }

    /// <summary>
    /// Adds the caches of Umbraco's repositories and of the request. Without them every read of a document type goes to the
    /// database, so a test does not see an answer that was kept too long, and measures reads a site does not do.
    /// </summary>
    /// <param name="builder">The Umbraco builder of the test host.</param>
    public static void UseRepositoryCaching(IUmbracoBuilder builder) =>
        builder.Services.AddUnique(new AppCaches(
            new DeepCloneAppCache(new ObjectCacheAppCache()),
            new DictionaryAppCache(),
            new IsolatedCaches(_ => new DeepCloneAppCache(new ObjectCacheAppCache()))));
}
