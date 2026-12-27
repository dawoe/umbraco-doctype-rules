// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Rules;

/// <summary>
/// Tests that cleaning up rules never fails the change of a document type, which is already committed by then.
/// </summary>
internal sealed class ContentTypeHandlerTests
{
    /// <summary>
    /// A failure to prune is not passed on.
    /// </summary>
    [Test]
    public void A_failing_prune_does_not_fail_the_save()
    {
        var store = new Mock<IDocTypeRulesStore>(MockBehavior.Strict);
        store
            .Setup(s => s.GetManyAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));
        var handler = new ContentTypeSavedHandler(store.Object, NullLogger<ContentTypeSavedHandler>.Instance);
        var notification = new ContentTypeSavedNotification(Mock.Of<IContentType>(t => t.Key == Guid.NewGuid()), new EventMessages());

        Assert.DoesNotThrowAsync(() => handler.HandleAsync(notification, CancellationToken.None));
        store.VerifyAll();
    }

    /// <summary>
    /// A failure to prune one document type does not keep the others from being pruned.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_failing_prune_of_one_type_does_not_stop_the_others()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var store = new Mock<IDocTypeRulesStore>();
        store
            .Setup(s => s.GetManyAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, DocTypeRuleSet> { [first] = Outdated(), [second] = Outdated() });
        store
            .Setup(s => s.SaveAsync(first, It.IsAny<DocTypeRuleSet>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));
        var handler = new ContentTypeSavedHandler(store.Object, NullLogger<ContentTypeSavedHandler>.Instance);
        var notification = new ContentTypeSavedNotification([Type(first), Type(second)], new EventMessages());

        await handler.HandleAsync(notification, CancellationToken.None);

        store.Verify(s => s.SaveAsync(second, It.IsAny<DocTypeRuleSet>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// A failure to remove the rules of one document type is not passed on, and the others are still removed.
    /// </summary>
    [Test]
    public void A_failing_removal_does_not_fail_the_delete()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var store = Store([]);
        store.Setup(s => s.DeleteAsync(first, It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));
        var handler = new ContentTypeDeletedHandler(store.Object, NullLogger<ContentTypeDeletedHandler>.Instance);
        var notification = new ContentTypeDeletedNotification(
            [Mock.Of<IContentType>(t => t.Key == first), Mock.Of<IContentType>(t => t.Key == second)],
            new EventMessages());

        Assert.DoesNotThrowAsync(() => handler.HandleAsync(notification, CancellationToken.None));
        store.Verify(s => s.DeleteAsync(second, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// The rules are read once for all deleted types, and only restrictions that name one of them are written. Rules
    /// that cannot be read, and the rules of the deleted types themselves, are left alone.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_delete_rewrites_only_the_restrictions_that_name_a_deleted_type()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var kept = Guid.NewGuid();
        var changed = Guid.NewGuid();
        var store = Store(new()
        {
            [changed] = Restricted(first, kept, second),
            [Guid.NewGuid()] = Restricted(kept),
            [Guid.NewGuid()] = null,
            [first] = Restricted(second),
        });
        var handler = new ContentTypeDeletedHandler(store.Object, NullLogger<ContentTypeDeletedHandler>.Instance);

        await handler.HandleAsync(Deleted(first, second), CancellationToken.None);

        store.Verify(s => s.GetAllAsync(It.IsAny<CancellationToken>()), Times.Once);
        store.Verify(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<DocTypeRuleSet>(), It.IsAny<CancellationToken>()), Times.Once);
        store.Verify(
            s => s.SaveAsync(
                changed,
                It.Is<DocTypeRuleSet>(r => r.Document.Creation!.BoundaryTypes!.SequenceEqual(new[] { kept })),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    /// <summary>
    /// Removing a restriction because its last boundary type is gone is logged with the key of the restricted type.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Removing_a_restriction_is_logged_as_a_warning()
    {
        var boundary = Guid.NewGuid();
        var restricted = Guid.NewGuid();
        var store = Store(new() { [restricted] = Restricted(boundary) });
        var logger = new Mock<ILogger<ContentTypeDeletedHandler>>();
        var handler = new ContentTypeDeletedHandler(store.Object, logger.Object);

        await handler.HandleAsync(Deleted(boundary), CancellationToken.None);

        store.Verify(
            s => s.SaveAsync(restricted, It.Is<DocTypeRuleSet>(r => r.Document.Creation == null), It.IsAny<CancellationToken>()),
            Times.Once);
        VerifyLogged(logger, LogLevel.Warning, restricted);
    }

    /// <summary>
    /// A failure to clean the restriction of one type is logged, and the others are still cleaned.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_failing_clean_up_of_one_type_does_not_stop_the_others()
    {
        var boundary = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var store = Store(new() { [first] = Restricted(boundary), [second] = Restricted(boundary) });
        store
            .Setup(s => s.SaveAsync(first, It.IsAny<DocTypeRuleSet>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));
        var logger = new Mock<ILogger<ContentTypeDeletedHandler>>();
        var handler = new ContentTypeDeletedHandler(store.Object, logger.Object);

        await handler.HandleAsync(Deleted(boundary), CancellationToken.None);

        store.Verify(s => s.SaveAsync(second, It.IsAny<DocTypeRuleSet>(), It.IsAny<CancellationToken>()), Times.Once);
        VerifyLogged(logger, LogLevel.Error, first);
    }

    /// <summary>
    /// A failure to read the rules is logged and not passed on.
    /// </summary>
    [Test]
    public void A_failing_read_does_not_fail_the_delete()
    {
        var boundary = Guid.NewGuid();
        var store = new Mock<IDocTypeRulesStore>();
        store.Setup(s => s.GetAllAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));
        var logger = new Mock<ILogger<ContentTypeDeletedHandler>>();
        var handler = new ContentTypeDeletedHandler(store.Object, logger.Object);

        Assert.DoesNotThrowAsync(() => handler.HandleAsync(Deleted(boundary), CancellationToken.None));
        VerifyLogged(logger, LogLevel.Error, boundary);
    }

    private static Mock<IDocTypeRulesStore> Store(Dictionary<Guid, DocTypeRuleSet?> rules)
    {
        var store = new Mock<IDocTypeRulesStore>();
        store.Setup(s => s.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(rules);
        return store;
    }

    private static DocTypeRuleSet Restricted(params Guid[] boundaryTypes) => new()
    {
        Document = new() { Creation = new() { Mode = CreationMode.OnceUnderAncestor, BoundaryTypes = [.. boundaryTypes] } },
    };

    private static ContentTypeDeletedNotification Deleted(params Guid[] keys) =>
        new(keys.Select(key => Mock.Of<IContentType>(t => t.Key == key)), new EventMessages());

    private static void VerifyLogged(Mock<ILogger<ContentTypeDeletedHandler>> logger, LogLevel level, Guid key) =>
        logger.Verify(
            l => l.Log(
                level,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, _) => state!.ToString()!.Contains(key.ToString())),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);

    // Rules of a property the type does not have, so pruning saves the set.
    private static DocTypeRuleSet Outdated() => new() { Properties = new() { [Guid.NewGuid()] = new PropertyRules() } };

    private static IContentType Type(Guid key) => Mock.Of<IContentType>(t =>
        t.Key == key && t.PropertyTypes == Array.Empty<IPropertyType>() && t.PropertyGroups == new PropertyGroupCollection());
}
