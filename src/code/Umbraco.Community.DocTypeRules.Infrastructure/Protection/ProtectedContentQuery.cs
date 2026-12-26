// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Persistence;
using Umbraco.Cms.Core.Persistence.Querying;
using Umbraco.Cms.Core.Persistence.Repositories;
using Umbraco.Cms.Core.Scoping;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Protection;
using Umbraco.Extensions;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Protection;

/// <summary>
/// The default <see cref="IProtectedContentQuery"/>, on Umbraco's document repository. Every read has its own scope,
/// which nests in the scope of a running operation.
/// </summary>
/// <param name="scopeProvider">Creates the scopes and queries.</param>
/// <param name="documents">The document repository.</param>
/// <param name="idKeyMap">Turns document type keys into ids.</param>
internal sealed class ProtectedContentQuery(ICoreScopeProvider scopeProvider, IDocumentRepository documents, IIdKeyMap idKeyMap)
    : IProtectedContentQuery
{
    private const int PageSize = 500;

    /// <inheritdoc />
    public int CountBelow(string path, IReadOnlySet<Guid> documentTypeKeys, bool publishedOnly) =>
        this.Count(documentTypeKeys, path + ",", publishedOnly);

    /// <inheritdoc />
    public int CountInRecycleBin(IReadOnlySet<Guid> documentTypeKeys) =>
        this.Count(documentTypeKeys, Constants.System.RecycleBinContentPathPrefix, publishedOnly: false);

    /// <inheritdoc />
    public int CountOfTypes(IReadOnlySet<Guid> documentTypeKeys) =>
        this.Count(documentTypeKeys, pathPrefix: null, publishedOnly: false);

    /// <inheritdoc />
    public IEnumerable<PageInfo> PagesOfTypes(IReadOnlySet<Guid> documentTypeKeys)
    {
        List<int> ids = this.Ids(documentTypeKeys);
        if (ids.Count == 0)
        {
            yield break;
        }

        long total;
        long pageIndex = 0;
        do
        {
            foreach (PageInfo page in this.Read(ids, pageIndex, out total))
            {
                yield return page;
            }

            pageIndex++;
        }
        while (pageIndex * PageSize < total);
    }

    // Not an iterator: the scope is closed, and the page read completely, before the caller sees the first item.
    private List<PageInfo> Read(List<int> ids, long pageIndex, out long total)
    {
        using ICoreScope scope = this.CreateReadScope();
        IQuery<IContent> query = scopeProvider.CreateQuery<IContent>()
            .Where(x => ids.Contains(x.ContentTypeId))
            .Where(x => x.Trashed == false);

        return documents.GetPage(query, pageIndex, PageSize, out total, filter: null, Ordering.By("id"))
            .Select(content => new PageInfo(
                content.Name ?? string.Empty,
                content.ContentType.Key,
                content.ContentType.Name ?? string.Empty,
                content.Path,
                content.Published,
                content.Trashed))
            .ToList();
    }

    private int Count(IReadOnlySet<Guid> documentTypeKeys, string? pathPrefix, bool publishedOnly)
    {
        List<int> ids = this.Ids(documentTypeKeys);
        if (ids.Count == 0)
        {
            return 0;
        }

        using ICoreScope scope = this.CreateReadScope();
        IQuery<IContent> query = scopeProvider.CreateQuery<IContent>()
            .Where(x => ids.Contains(x.ContentTypeId));
        if (pathPrefix is not null)
        {
            query = query.Where(x => x.Path.SqlStartsWith(pathPrefix, TextColumnType.NVarchar));
        }

        if (publishedOnly)
        {
            query = query.Where(x => x.Published);
        }

        return documents.Count(query);
    }

    private ICoreScope CreateReadScope()
    {
        ICoreScope scope = scopeProvider.CreateCoreScope(autoComplete: true);
        scope.ReadLock(Constants.Locks.ContentTree);
        return scope;
    }

    // A list, because the query translator cannot use an array or a set in Contains.
    private List<int> Ids(IReadOnlySet<Guid> documentTypeKeys) =>
        documentTypeKeys
            .Select(key => idKeyMap.GetIdForKey(key, UmbracoObjectTypes.DocumentType))
            .Where(attempt => attempt.Success)
            .Select(attempt => attempt.Result)
            .ToList();
}
