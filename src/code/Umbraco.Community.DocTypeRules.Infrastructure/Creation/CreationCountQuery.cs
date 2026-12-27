// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Persistence;
using Umbraco.Cms.Core.Persistence.Querying;
using Umbraco.Cms.Core.Persistence.Repositories;
using Umbraco.Cms.Core.Scoping;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Creation;
using Umbraco.Extensions;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Creation;

/// <summary>
/// The default <see cref="ICreationCountQuery"/>, on Umbraco's repositories. Every read has its own scope, which nests
/// in the scope of a running operation.
/// </summary>
/// <param name="scopeProvider">Creates the scopes and queries.</param>
/// <param name="documents">The document repository.</param>
/// <param name="entities">Gives the path of a page without loading the page.</param>
/// <param name="idKeyMap">Turns document type keys into ids.</param>
internal sealed class CreationCountQuery(
    ICoreScopeProvider scopeProvider,
    IDocumentRepository documents,
    IEntityRepository entities,
    IIdKeyMap idKeyMap) : ICreationCountQuery
{
    /// <inheritdoc />
    public int CountInTree(Guid documentTypeKey, int? exceptPageId)
    {
        using ICoreScope scope = this.CreateReadScope();
        return this.Count(this.PagesOfTypes([documentTypeKey]), exceptPageId);
    }

    /// <inheritdoc />
    public int CountChildren(int parentId, Guid documentTypeKey, int? exceptPageId)
    {
        using ICoreScope scope = this.CreateReadScope();
        return this.Count(this.PagesOfTypes([documentTypeKey])?.Where(x => x.ParentId == parentId), exceptPageId);
    }

    /// <inheritdoc />
    public int CountBelow(int pageId, Guid documentTypeKey, int? exceptPageId)
    {
        using ICoreScope scope = this.CreateReadScope();
        if (this.PathOf(pageId) is not { } path)
        {
            return 0;
        }

        string below = path + ",";
        return this.Count(
            this.PagesOfTypes([documentTypeKey])?.Where(x => x.Path.SqlStartsWith(below, TextColumnType.NVarchar)),
            exceptPageId);
    }

    /// <inheritdoc />
    public int? NearestOfTypes(int pageId, IReadOnlyCollection<Guid> documentTypeKeys)
    {
        using ICoreScope scope = this.CreateReadScope();
        if (this.PathOf(pageId) is not { } path || this.PagesOfTypes(documentTypeKeys) is not { } query)
        {
            return null;
        }

        // The path has the ids of the ancestors and of the page itself.
        List<int> ids = path.Split(',').Select(id => int.Parse(id, CultureInfo.InvariantCulture)).ToList();
        return documents.Get(query.Where(x => ids.Contains(x.Id))).MaxBy(page => page.Level)?.Id;
    }

    private int Count(IQuery<IContent>? query, int? exceptPageId)
    {
        if (query is null)
        {
            return 0;
        }

        if (exceptPageId is { } exceptId && this.PathOf(exceptId) is { } exceptPath)
        {
            string belowExcept = exceptPath + ",";
            query = query
                .Where(x => x.Id != exceptId)
                .Where(x => !x.Path.SqlStartsWith(belowExcept, TextColumnType.NVarchar));
        }

        return documents.Count(query);
    }

    // The pages of the types outside the recycle bin; null when none of the types exists. The ids are in a list, because
    // the query translator cannot use an array or a set in Contains.
    private IQuery<IContent>? PagesOfTypes(IReadOnlyCollection<Guid> documentTypeKeys)
    {
        List<int> ids = documentTypeKeys
            .Select(key => idKeyMap.GetIdForKey(key, UmbracoObjectTypes.DocumentType))
            .Where(attempt => attempt.Success)
            .Select(attempt => attempt.Result)
            .ToList();
        return ids.Count == 0
            ? null
            : scopeProvider.CreateQuery<IContent>().Where(x => ids.Contains(x.ContentTypeId)).Where(x => !x.Trashed);
    }

    // Null for the root and for a page that does not exist.
    private string? PathOf(int pageId) =>
        entities.GetAllPaths(Constants.ObjectTypes.Document, pageId).FirstOrDefault()?.Path;

    private ICoreScope CreateReadScope()
    {
        ICoreScope scope = scopeProvider.CreateCoreScope(autoComplete: true);
        scope.ReadLock(Constants.Locks.ContentTree);
        return scope;
    }
}
