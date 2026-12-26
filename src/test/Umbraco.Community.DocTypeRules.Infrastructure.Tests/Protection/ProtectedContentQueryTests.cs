// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Data;
using System.Linq.Expressions;
using Moq;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Persistence.Querying;
using Umbraco.Cms.Core.Persistence.Repositories;
using Umbraco.Cms.Core.Scoping;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Infrastructure.Protection;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Protection;

/// <summary>
/// Tests for <see cref="ProtectedContentQuery"/> that need no database.
/// </summary>
internal sealed class ProtectedContentQueryTests
{
    /// <summary>
    /// Without document types every count is zero and nothing is asked of Umbraco: the strict mocks have no setup.
    /// </summary>
    [Test]
    public void Counting_with_no_types_is_zero_without_a_query()
    {
        var query = new ProtectedContentQuery(
            new Mock<ICoreScopeProvider>(MockBehavior.Strict).Object,
            new Mock<IDocumentRepository>(MockBehavior.Strict).Object,
            new Mock<IIdKeyMap>(MockBehavior.Strict).Object);
        var none = new HashSet<Guid>();

        Assert.Multiple(() =>
        {
            Assert.That(query.CountBelow("-1,1", none, publishedOnly: false), Is.Zero);
            Assert.That(query.CountInRecycleBin(none), Is.Zero);
            Assert.That(query.CountOfTypes(none), Is.Zero);
            Assert.That(query.PagesOfTypes(none), Is.Empty);
        });
    }

    /// <summary>
    /// The pages are read 500 at a time, and the scope of a read is closed before its pages are handed out, so the
    /// caller can query while it enumerates.
    /// </summary>
    [Test]
    public void Pages_of_types_reads_500_at_a_time_and_closes_the_scope_before_handing_out_pages()
    {
        var key = Guid.NewGuid();
        int openScopes = 0;
        var scopeProvider = new Mock<ICoreScopeProvider>();
        var contentQuery = new Mock<IQuery<IContent>>();
        contentQuery.Setup(q => q.Where(It.IsAny<Expression<Func<IContent, bool>>>())).Returns(contentQuery.Object);
        scopeProvider.Setup(p => p.CreateQuery<IContent>()).Returns(contentQuery.Object);
        scopeProvider
            .Setup(p => p.CreateCoreScope(
                It.IsAny<IsolationLevel>(),
                It.IsAny<RepositoryCacheMode>(),
                It.IsAny<IEventDispatcher?>(),
                It.IsAny<IScopedNotificationPublisher?>(),
                It.IsAny<bool?>(),
                It.IsAny<bool>(),
                It.IsAny<bool>()))
            .Returns(() =>
            {
                openScopes++;
                var scope = new Mock<ICoreScope>();
                scope.Setup(s => s.Dispose()).Callback(() => openScopes--);
                return scope.Object;
            });

        var idKeyMap = new Mock<IIdKeyMap>();
        idKeyMap.Setup(m => m.GetIdForKey(key, UmbracoObjectTypes.DocumentType)).Returns(Attempt.Succeed(7));

        var page = Mock.Of<IContent>(c =>
            c.Name == "Page" && c.Path == "-1,9" && c.ContentType == Mock.Of<ISimpleContentType>(t => t.Key == key && t.Name == "Type"));
        var documents = new Mock<IDocumentRepository>();
        var requested = new List<(long Index, int Size)>();
        long total = 0;
        documents
            .Setup(d => d.GetPage(It.IsAny<IQuery<IContent>>(), It.IsAny<long>(), It.IsAny<int>(), out total, It.IsAny<IQuery<IContent>?>(), It.IsAny<Ordering?>()))
            .Returns((IQuery<IContent> _, long index, int size, out long totalRecords, IQuery<IContent>? _, Ordering? _) =>
            {
                requested.Add((index, size));
                totalRecords = 501;
                return Enumerable.Repeat(page, index == 0 ? 500 : 1);
            });

        var query = new ProtectedContentQuery(scopeProvider.Object, documents.Object, idKeyMap.Object);

        var openWhileEnumerating = query.PagesOfTypes(new HashSet<Guid> { key }).Select(_ => openScopes).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(openWhileEnumerating, Has.Count.EqualTo(501).And.All.Zero);
            Assert.That(requested, Is.EqualTo(new[] { (0L, 500), (1L, 500) }));
        });
    }
}
