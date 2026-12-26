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
}
