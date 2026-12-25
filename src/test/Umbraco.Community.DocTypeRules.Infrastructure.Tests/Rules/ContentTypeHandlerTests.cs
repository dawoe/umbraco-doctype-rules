// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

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
        var store = new Mock<IDocTypeRulesStore>();
        store.Setup(s => s.DeleteAsync(first, It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));
        var handler = new ContentTypeDeletedHandler(store.Object, NullLogger<ContentTypeDeletedHandler>.Instance);
        var notification = new ContentTypeDeletedNotification(
            [Mock.Of<IContentType>(t => t.Key == first), Mock.Of<IContentType>(t => t.Key == second)],
            new EventMessages());

        Assert.DoesNotThrowAsync(() => handler.HandleAsync(notification, CancellationToken.None));
        store.Verify(s => s.DeleteAsync(second, It.IsAny<CancellationToken>()), Times.Once);
    }

    // Rules of a property the type does not have, so pruning saves the set.
    private static DocTypeRuleSet Outdated() => new() { Properties = new() { [Guid.NewGuid()] = new PropertyRules() } };

    private static IContentType Type(Guid key) => Mock.Of<IContentType>(t =>
        t.Key == key && t.PropertyTypes == Array.Empty<IPropertyType>() && t.PropertyGroups == new PropertyGroupCollection());
}
