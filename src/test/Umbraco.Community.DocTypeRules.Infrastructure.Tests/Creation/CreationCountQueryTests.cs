// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Data;
using Moq;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.DistributedLocking.Exceptions;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Persistence.Repositories;
using Umbraco.Cms.Core.Scoping;
using Umbraco.Community.DocTypeRules.Infrastructure.Creation;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Creation;

/// <summary>
/// Tests what <see cref="CreationCountQuery"/> does when the database fails. What it counts is tested against a
/// database in the integration tests.
/// </summary>
internal sealed class CreationCountQueryTests
{
    /// <summary>
    /// When the read lock is not given in time, the scope is disposed. A scope left behind breaks the operation around
    /// it, also when the exception is caught.
    /// </summary>
    [Test]
    public void The_scope_is_disposed_when_the_read_lock_times_out()
    {
        var scope = new Mock<ICoreScope>();
        scope.Setup(s => s.ReadLock(It.IsAny<int[]>())).Throws(new DistributedReadLockTimeoutException(Constants.Locks.ContentTree));
        var scopeProvider = new Mock<ICoreScopeProvider>();
        scopeProvider
            .Setup(p => p.CreateCoreScope(
                It.IsAny<IsolationLevel>(),
                It.IsAny<RepositoryCacheMode>(),
                It.IsAny<IEventDispatcher?>(),
                It.IsAny<IScopedNotificationPublisher?>(),
                It.IsAny<bool?>(),
                It.IsAny<bool>(),
                true))
            .Returns(scope.Object);
        var query = new CreationCountQuery(
            scopeProvider.Object,
            Mock.Of<IDocumentRepository>(MockBehavior.Strict),
            Mock.Of<IEntityRepository>(MockBehavior.Strict));

        Assert.That(() => query.CountInTree(Guid.NewGuid(), exceptPageId: null), Throws.InstanceOf<DistributedReadLockTimeoutException>());
        scope.Verify(s => s.Dispose(), Times.Once);
    }
}
