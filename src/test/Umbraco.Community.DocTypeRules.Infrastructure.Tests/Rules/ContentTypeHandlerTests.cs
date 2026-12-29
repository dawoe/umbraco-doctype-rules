// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;
using static Umbraco.Community.DocTypeRules.Infrastructure.Tests.Conditions.ConditionTestTypes;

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
        var handler = new ContentTypeSavedHandler(store.Object, Mock.Of<IContentTypeService>(), NullLogger<ContentTypeSavedHandler>.Instance);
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
        var handler = new ContentTypeSavedHandler(store.Object, Mock.Of<IContentTypeService>(), NullLogger<ContentTypeSavedHandler>.Instance);
        var notification = new ContentTypeSavedNotification([Bare(first), Bare(second)], new EventMessages());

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

    /// <summary>
    /// A condition on a property that is no longer on the type is removed, and that is logged.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_condition_on_a_removed_trigger_is_removed_and_logged()
    {
        ContentType type = Type("page");
        PropertyType property = Add(type, "b");
        var store = StoreOf(new() { [type.Key] = Conditional(property.Key, Guid.NewGuid()) });
        var logger = new Mock<ILogger<ContentTypeSavedHandler>>();

        await Saved(store, logger.Object, [type], type);

        store.Verify(
            s => s.SaveAsync(type.Key, It.Is<DocTypeRuleSet>(r => r.Properties[property.Key].ShowWhen == null), It.IsAny<CancellationToken>()),
            Times.Once);
        logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, _) => state!.ToString() ==
                    $"Doctype Rules: removed \"show only when\" from property {property.Key} of document type {type.Key}: the property it depended on is gone."),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    /// <summary>
    /// Each rule of a property goes with its own trigger only, and the log names every rule that is removed.
    /// </summary>
    /// <param name="showWhenOrphaned">Whether the trigger of "show only when" is gone too.</param>
    /// <returns>A task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task A_mandatory_condition_on_a_removed_trigger_is_removed_and_logged(bool showWhenOrphaned)
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a");
        PropertyType property = Add(type, "b");
        DocTypeRuleSet rules = Conditional(property.Key, showWhenOrphaned ? Guid.NewGuid() : trigger.Key);
        rules.Properties[property.Key].MandatoryWhen = [new() { Trigger = Guid.NewGuid(), Comparison = ConditionComparison.IsEmpty }];
        var store = StoreOf(new() { [type.Key] = rules });
        var logger = new Mock<ILogger<ContentTypeSavedHandler>>();

        await Saved(store, logger.Object, [type], type);

        store.Verify(s => s.SaveAsync(type.Key, rules, It.IsAny<CancellationToken>()), Times.Once);
        PropertyRules section = rules.Properties[property.Key];
        string[] logged = [.. logger.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log)).Select(i => i.Arguments[2]!.ToString()!)];
        string Removed(string rule) =>
            $"Doctype Rules: removed \"{rule}\" from property {property.Key} of document type {type.Key}: the property it depended on is gone.";
        Assert.Multiple(() =>
        {
            Assert.That(section.MandatoryWhen, Is.Null);
            Assert.That(section.ShowWhen, showWhenOrphaned ? Is.Null : Has.Count.EqualTo(1));
            Assert.That(
                logged,
                Is.EquivalentTo(showWhenOrphaned ? [Removed("show only when"), Removed("mandatory when")] : new[] { Removed("mandatory when") }));
        });
    }

    /// <summary>
    /// A rule that makes a property mandatory stays while its trigger is there.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_mandatory_condition_whose_trigger_exists_is_kept()
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a");
        PropertyType property = Add(type, "b");
        var rules = new DocTypeRuleSet
        {
            Properties = new()
            {
                [property.Key] = new() { MandatoryWhen = [null!, new() { Trigger = trigger.Key, Comparison = ConditionComparison.IsEmpty }] },
            },
        };
        var store = StoreOf(new() { [type.Key] = rules });

        await Saved(store, NullLogger<ContentTypeSavedHandler>.Instance, [type], type);

        store.Verify(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<DocTypeRuleSet>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A trigger that is removed from a composition takes the conditions on the types that use it with it.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_trigger_removed_from_a_composition_is_removed_from_the_types_that_use_it()
    {
        ContentType composition = Type("seo");
        ContentType type = Type("page");
        PropertyType property = Add(type, "b");
        Assert.That(type.AddContentType(composition), Is.True);
        var store = StoreOf(new() { [type.Key] = Conditional(property.Key, Guid.NewGuid()) });

        await Saved(store, NullLogger<ContentTypeSavedHandler>.Instance, [composition, type, Type("other")], composition);

        store.Verify(
            s => s.SaveAsync(type.Key, It.Is<DocTypeRuleSet>(r => r.Properties[property.Key].ShowWhen == null), It.IsAny<CancellationToken>()),
            Times.Once);
        store.Verify(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<DocTypeRuleSet>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// A condition whose trigger is still there, on the type or on a composition, stays, and nothing is written. The
    /// rules of the properties of a type that only uses the saved one are not pruned.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_condition_whose_trigger_exists_is_kept()
    {
        ContentType composition = Type("seo");
        PropertyType trigger = Add(composition, "a");
        ContentType type = Type("page");
        PropertyType property = Add(type, "b");
        Assert.That(type.AddContentType(composition), Is.True);
        DocTypeRuleSet rules = Conditional(property.Key, trigger.Key);
        rules.Properties[property.Key].ShowWhen!.Add(null!);
        rules.Properties[Guid.NewGuid()] = new PropertyRules();
        var store = StoreOf(new() { [type.Key] = rules });

        await Saved(store, NullLogger<ContentTypeSavedHandler>.Instance, [composition, type], composition);

        store.Verify(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<DocTypeRuleSet>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// When the other document types cannot be read, the saved ones are still pruned.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_failing_read_of_the_document_types_does_not_stop_the_prune()
    {
        ContentType type = Type("page");
        PropertyType property = Add(type, "b");
        DocTypeRuleSet rules = Conditional(property.Key, Guid.NewGuid());
        var gone = Guid.NewGuid();
        rules.Properties[gone] = new PropertyRules();
        var store = StoreOf(new() { [type.Key] = rules });
        var contentTypes = new Mock<IContentTypeService>();
        contentTypes.Setup(s => s.GetAll()).Throws(new InvalidOperationException("boom"));
        var logger = new Mock<ILogger<ContentTypeSavedHandler>>();
        var handler = new ContentTypeSavedHandler(store.Object, contentTypes.Object, logger.Object);

        await handler.HandleAsync(new ContentTypeSavedNotification(type, new EventMessages()), CancellationToken.None);

        store.Verify(
            s => s.SaveAsync(
                type.Key,
                It.Is<DocTypeRuleSet>(r => !r.Properties.ContainsKey(gone) && r.Properties[property.Key].ShowWhen == null),
                It.IsAny<CancellationToken>()),
            Times.Once);
        logger.Verify(
            l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    private static Mock<IDocTypeRulesStore> StoreOf(Dictionary<Guid, DocTypeRuleSet> rules)
    {
        var store = new Mock<IDocTypeRulesStore>();
        store
            .Setup(s => s.GetManyAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> keys, CancellationToken _) =>
                rules.Where(pair => keys.Contains(pair.Key)).ToDictionary());
        return store;
    }

    private static DocTypeRuleSet Conditional(Guid property, Guid trigger) => new()
    {
        Properties = new()
        {
            [property] = new() { ShowWhen = [new() { Trigger = trigger, Comparison = ConditionComparison.IsEmpty }] },
        },
    };

    private static Task Saved(
        Mock<IDocTypeRulesStore> store,
        ILogger<ContentTypeSavedHandler> logger,
        IContentType[] all,
        IContentType saved)
    {
        var contentTypes = new Mock<IContentTypeService>();
        contentTypes.Setup(s => s.GetAll()).Returns(all);
        return new ContentTypeSavedHandler(store.Object, contentTypes.Object, logger)
            .HandleAsync(new ContentTypeSavedNotification(saved, new EventMessages()), CancellationToken.None);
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

    private static IContentType Bare(Guid key) => Mock.Of<IContentType>(t =>
        t.Key == key && t.PropertyTypes == Array.Empty<IPropertyType>() && t.PropertyGroups == new PropertyGroupCollection());
}
