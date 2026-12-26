// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Protection;
using Umbraco.Community.DocTypeRules.Infrastructure.Protection;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Protection;

/// <summary>
/// Tests for <see cref="ProtectionNotificationHandler"/>.
/// </summary>
internal sealed class ProtectionNotificationHandlerTests
{
    /// <summary>
    /// A site without protected types pays one cached lookup and nothing else.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Without_protected_types_nothing_is_asked()
    {
        var types = new Mock<IProtectedTypesProvider>();
        types.Setup(provider => provider.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(ProtectedTypes.None);
        var query = new Mock<IProtectedContentQuery>(MockBehavior.Strict);
        var contentTypes = new Mock<IContentTypeService>(MockBehavior.Strict);
        var content = new Mock<IContent>(MockBehavior.Strict);
        content.SetupGet(item => item.Published).Returns(false);
        var handler = new ProtectionNotificationHandler(
            types.Object,
            new ProtectionDecision(query.Object),
            contentTypes.Object,
            NullLogger<ProtectionNotificationHandler>.Instance);
        var messages = new EventMessages();
        var unpublishing = new ContentUnpublishingNotification(content.Object, messages);
        var publishing = new ContentPublishingNotification(content.Object, messages);
        var trashing = new ContentMovingToRecycleBinNotification(
            new MoveToRecycleBinEventInfo<IContent>(content.Object, "-1,1100"),
            messages);
        var deleting = new ContentDeletingNotification(content.Object, messages);
        var emptying = new ContentEmptyingRecycleBinNotification([content.Object], messages);
        var deletingType = new ContentTypeDeletingNotification(Mock.Of<IContentType>(), messages);

        await handler.HandleAsync(unpublishing, CancellationToken.None);
        await handler.HandleAsync(publishing, CancellationToken.None);
        await handler.HandleAsync(trashing, CancellationToken.None);
        await handler.HandleAsync(deleting, CancellationToken.None);
        await handler.HandleAsync(emptying, CancellationToken.None);
        await handler.HandleAsync(deletingType, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(
                new[] { unpublishing.Cancel, publishing.Cancel, trashing.Cancel, deleting.Cancel, emptying.Cancel, deletingType.Cancel },
                Is.All.False);
            Assert.That(messages.GetAll(), Is.Empty);
        });
    }

    /// <summary>
    /// A publish that takes no language offline is allowed without reading the rules: Umbraco publishes before the
    /// rules table exists, when a package migration does.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_plain_publish_does_not_read_the_rules()
    {
        var type = Guid.NewGuid();
        var types = new Mock<IProtectedTypesProvider>();
        types
            .Setup(provider => provider.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProtectedTypes(new HashSet<Guid> { type }, new HashSet<Guid> { type }));
        var contentType = Mock.Of<ISimpleContentType>(item => item.Key == type && item.Variations == ContentVariation.Culture);
        var content = new Mock<IContent>();
        content.SetupGet(item => item.Published).Returns(true);
        content.SetupGet(item => item.ContentType).Returns(contentType);
        var handler = new ProtectionNotificationHandler(
            types.Object,
            new ProtectionDecision(Mock.Of<IProtectedContentQuery>()),
            Mock.Of<IContentTypeService>(),
            NullLogger<ProtectionNotificationHandler>.Instance);
        var publishing = new ContentPublishingNotification(content.Object, new EventMessages());

        await handler.HandleAsync(publishing, CancellationToken.None);

        Assert.That(publishing.Cancel, Is.False);
        types.Verify(provider => provider.GetAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
