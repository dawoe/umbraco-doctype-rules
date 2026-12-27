// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Entities;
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
/// <remarks>
/// Keys are not looked up with <see cref="IIdKeyMap"/>: its scope does not complete when a read
/// fails, and then a running move that goes on after the failure is rolled back while Umbraco reports success. The
/// scopes here always complete.
/// </remarks>
/// <param name="scopeProvider">Creates the scopes and queries.</param>
/// <param name="documents">The document repository.</param>
/// <param name="entities">Gives the id, path and type of pages without loading their property data.</param>
internal sealed class CreationCountQuery(
    ICoreScopeProvider scopeProvider,
    IDocumentRepository documents,
    IEntityRepository entities) : ICreationCountQuery
{
    /// <inheritdoc />
    public int? FindPage(Guid pageKey)
    {
        using ICoreScope scope = this.CreateReadScope();
        return entities.Get(pageKey, Constants.ObjectTypes.Document)?.Id;
    }

    /// <inheritdoc />
    public int CountInTree(Guid documentTypeKey, int? exceptPageId)
    {
        using ICoreScope scope = this.CreateReadScope();
        return this.Count(this.PagesOfType(documentTypeKey), exceptPageId);
    }

    /// <inheritdoc />
    public int CountChildren(int parentId, Guid documentTypeKey, int? exceptPageId)
    {
        using ICoreScope scope = this.CreateReadScope();
        return this.Count(this.PagesOfType(documentTypeKey)?.Where(x => x.ParentId == parentId), exceptPageId);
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
            this.PagesOfType(documentTypeKey)?.Where(x => x.Path.SqlStartsWith(below, TextColumnType.NVarchar)),
            exceptPageId);
    }

    /// <inheritdoc />
    public int? NearestOfTypes(int pageId, IReadOnlyCollection<Guid> documentTypeKeys)
    {
        using ICoreScope scope = this.CreateReadScope();
        if (documentTypeKeys.Count == 0 || this.PathOf(pageId) is not { } path)
        {
            return null;
        }

        // The path has the ids of the ancestors and of the page itself. They are read as light entities: the document
        // repository would load the property data of each page.
        int[] ids = path.Split(',').Select(id => int.Parse(id, CultureInfo.InvariantCulture)).ToArray();
        return entities.GetAll(Constants.ObjectTypes.Document, ids)
            .OfType<IContentEntitySlim>()
            .Where(page => !page.Trashed && documentTypeKeys.Contains(page.ContentTypeKey))
            .MaxBy(page => page.Level)?
            .Id;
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

    // The pages of the type outside the recycle bin; null when the type does not exist.
    private IQuery<IContent>? PagesOfType(Guid documentTypeKey)
    {
        if (entities.Get(documentTypeKey, Constants.ObjectTypes.DocumentType)?.Id is not { } id)
        {
            return null;
        }

        return scopeProvider.CreateQuery<IContent>().Where(x => x.ContentTypeId == id).Where(x => !x.Trashed);
    }

    // Null for the root and for a page that does not exist.
    private string? PathOf(int pageId) =>
        entities.GetAllPaths(Constants.ObjectTypes.Document, pageId).FirstOrDefault()?.Path;

    private ICoreScope CreateReadScope()
    {
        ICoreScope scope = scopeProvider.CreateCoreScope(autoComplete: true);
        try
        {
            // On SQL Server this can time out behind a long write.
            scope.ReadLock(Constants.Locks.ContentTree);
            return scope;
        }
        catch
        {
            // The caller has no scope to dispose yet. One left behind breaks the scopes around it.
            scope.Dispose();
            throw;
        }
    }
}
