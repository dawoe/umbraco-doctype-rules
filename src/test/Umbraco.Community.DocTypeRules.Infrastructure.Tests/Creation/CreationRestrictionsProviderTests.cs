// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using Moq;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Creation;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Creation;

/// <summary>
/// Tests for <see cref="CreationRestrictionsProvider"/>.
/// </summary>
internal sealed class CreationRestrictionsProviderTests
{
    private DocTypeRulesCache cache = null!;
    private Mock<IDocTypeRulesStore> store = null!;
    private Dictionary<Guid, DocTypeRuleSet?> stored = null!;
    private Mock<IRuntimeState> runtimeState = null!;
    private RulesStartupState startup = null!;
    private Mock<ILogger<CreationRestrictionsProvider>> logger = null!;
    private CreationRestrictionsProvider provider = null!;

    /// <summary>
    /// Creates the provider over a store that returns <see cref="stored"/>.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this.cache = new DocTypeRulesCache(
            new AppCaches(new ObjectCacheAppCache(), NoAppCache.Instance, new IsolatedCaches(_ => NoAppCache.Instance)));
        this.stored = [];
        this.store = new Mock<IDocTypeRulesStore>(MockBehavior.Strict);
        this.store
            .Setup(s => s.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new Dictionary<Guid, DocTypeRuleSet?>(this.stored));
        this.runtimeState = new Mock<IRuntimeState>();
        this.SetRuntime(RuntimeLevel.Run, RuntimeLevelReason.Run);
        this.startup = new RulesStartupState();
        this.logger = new Mock<ILogger<CreationRestrictionsProvider>>();
        this.provider = new CreationRestrictionsProvider(this.store.Object, this.cache, this.runtimeState.Object, this.startup, this.logger.Object);
    }

    /// <summary>
    /// Only the document types with a restriction are in the answer, each with its own restriction.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Only_types_with_a_restriction_are_returned()
    {
        var once = Guid.NewGuid();
        var ancestor = Guid.NewGuid();
        this.stored[once] = Rules(CreationMode.OnceInCms);
        this.stored[ancestor] = Rules(CreationMode.OnceUnderAncestor, once);
        this.stored[Guid.NewGuid()] = new DocTypeRuleSet { Document = new() { PreventDelete = true } };

        IReadOnlyDictionary<Guid, CreationRestriction> restrictions = await this.provider.GetAsync(CancellationToken.None);

        Assert.That(restrictions.Keys, Is.EquivalentTo(new[] { once, ancestor }));
        Assert.Multiple(() =>
        {
            Assert.That(restrictions[once].Mode, Is.EqualTo(CreationMode.OnceInCms));
            Assert.That(restrictions[ancestor].Mode, Is.EqualTo(CreationMode.OnceUnderAncestor));
            Assert.That(restrictions[ancestor].BoundaryTypes, Is.EqualTo(new[] { once }));
        });
    }

    /// <summary>
    /// A document type whose stored rules cannot be read is not restricted, and the others keep their restriction. The
    /// log names the type, once per read.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_type_whose_rules_cannot_be_read_is_left_out()
    {
        var readable = Guid.NewGuid();
        var unreadable = Guid.NewGuid();
        this.stored[readable] = Rules(CreationMode.OnceInCms);
        this.stored[unreadable] = null;

        IReadOnlyDictionary<Guid, CreationRestriction> restrictions = await this.provider.GetAsync(CancellationToken.None);
        await this.provider.GetAsync(CancellationToken.None);

        Assert.That(restrictions.Keys, Is.EquivalentTo(new[] { readable }));
        this.VerifyLogged(LogLevel.Error, Times.Once(), unreadable.ToString());
        this.VerifyLogged(LogLevel.Error, Times.Once());
    }

    /// <summary>
    /// The answer is kept while no rules change.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task The_store_is_read_once_while_nothing_changes()
    {
        IReadOnlyDictionary<Guid, CreationRestriction> first = await this.provider.GetAsync(CancellationToken.None);
        IReadOnlyDictionary<Guid, CreationRestriction> second = await this.provider.GetAsync(CancellationToken.None);

        Assert.That(second, Is.SameAs(first));
        this.VerifyReads(1);
    }

    /// <summary>
    /// A clear of the rules cache, as after a change on any server, gives a new answer.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task The_store_is_read_again_after_the_cache_was_cleared()
    {
        var key = Guid.NewGuid();
        await this.provider.GetAsync(CancellationToken.None);

        this.stored[key] = Rules(CreationMode.OnceUnderParent);
        this.cache.Clear(key);

        Assert.That((await this.provider.GetAsync(CancellationToken.None)).Keys, Is.EquivalentTo(new[] { key }));
        this.VerifyReads(2);
    }

    /// <summary>
    /// An answer read while the rules changed may be old, so the next call reads again.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_change_during_the_read_is_read_on_the_next_call()
    {
        this.store
            .Setup(s => s.GetAllAsync(It.IsAny<CancellationToken>()))
            .Callback(() => this.cache.Clear(Guid.NewGuid()))
            .ReturnsAsync(() => new Dictionary<Guid, DocTypeRuleSet?>());

        await this.provider.GetAsync(CancellationToken.None);
        await this.provider.GetAsync(CancellationToken.None);

        this.VerifyReads(2);
    }

    /// <summary>
    /// On a running site a failed read restricts nothing and is logged as an error, whatever the reason of the runtime
    /// level. It is not kept: the next call reads again.
    /// </summary>
    /// <param name="reason">The reason of the runtime level.</param>
    /// <returns>A task.</returns>
    [TestCase(RuntimeLevelReason.Run)]
    [TestCase(RuntimeLevelReason.UpgradePackageMigrations)]
    public async Task Rules_that_cannot_be_read_restrict_nothing_and_are_read_again(RuntimeLevelReason reason)
    {
        var key = Guid.NewGuid();
        this.stored[key] = Rules(CreationMode.OnceInCms);
        this.SetRuntime(RuntimeLevel.Run, reason);
        this.startup.MarkStarted();
        this.FailNextRead(new InvalidOperationException("database is gone"));

        IReadOnlyDictionary<Guid, CreationRestriction> failed = await this.provider.GetAsync(CancellationToken.None);
        IReadOnlyDictionary<Guid, CreationRestriction> next = await this.provider.GetAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(failed, Is.Empty);
            Assert.That(next.Keys, Is.EquivalentTo(new[] { key }));
        });
        this.VerifyLogged(LogLevel.Error, Times.Once());
        this.VerifyLogged(LogLevel.Warning, Times.Never());
    }

    /// <summary>
    /// While Umbraco starts the rules table may not exist yet. That is expected, so it is a warning and not an error.
    /// </summary>
    /// <param name="level">The runtime level.</param>
    /// <param name="reason">The reason of the runtime level.</param>
    /// <returns>A task.</returns>
    [TestCase(RuntimeLevel.Install, RuntimeLevelReason.InstallEmptyDatabase)]
    [TestCase(RuntimeLevel.Upgrade, RuntimeLevelReason.UpgradePackageMigrations)]
    [TestCase(RuntimeLevel.Run, RuntimeLevelReason.UpgradePackageMigrations)]
    [TestCase(RuntimeLevel.Run, RuntimeLevelReason.UpgradeMigrations)]
    public async Task Rules_that_cannot_be_read_before_the_site_runs_restrict_nothing_with_a_warning(RuntimeLevel level, RuntimeLevelReason reason)
    {
        var key = Guid.NewGuid();
        this.stored[key] = Rules(CreationMode.OnceInCms);
        this.SetRuntime(level, reason);
        this.FailNextRead(new InvalidOperationException("no such table"));

        IReadOnlyDictionary<Guid, CreationRestriction> before = await this.provider.GetAsync(CancellationToken.None);
        IReadOnlyDictionary<Guid, CreationRestriction> after = await this.provider.GetAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.Empty);
            Assert.That(after.Keys, Is.EquivalentTo(new[] { key }));
        });
        this.VerifyLogged(LogLevel.Warning, Times.Once());
        this.VerifyLogged(LogLevel.Error, Times.Never());
    }

    /// <summary>
    /// A cancelled call is the one thing that throws, and it is not logged as a failure of the rules.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_cancelled_call_throws_and_is_not_logged()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        this.FailNextRead(new OperationCanceledException(source.Token));

        Assert.ThrowsAsync<OperationCanceledException>(() => this.provider.GetAsync(source.Token));

        this.VerifyLogged(LogLevel.Warning, Times.Never());
        this.VerifyLogged(LogLevel.Error, Times.Never());
    }

    /// <summary>
    /// A read that stops by itself, without the caller cancelling, is a failed read like any other.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_read_that_was_not_cancelled_by_the_caller_is_a_failure()
    {
        this.FailNextRead(new TaskCanceledException("timeout"));

        Assert.That(await this.provider.GetAsync(CancellationToken.None), Is.Empty);

        this.VerifyLogged(LogLevel.Error, Times.Once());
    }

    private static DocTypeRuleSet Rules(CreationMode mode, params Guid[] boundaryTypes) =>
        new()
        {
            Document = new()
            {
                Creation = new() { Mode = mode, BoundaryTypes = boundaryTypes.Length == 0 ? null : [.. boundaryTypes] },
            },
        };

    private void SetRuntime(RuntimeLevel level, RuntimeLevelReason reason)
    {
        this.runtimeState.SetupGet(state => state.Level).Returns(level);
        this.runtimeState.SetupGet(state => state.Reason).Returns(reason);
    }

    private void FailNextRead(Exception exception) =>
        this.store
            .SetupSequence(s => s.GetAllAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(exception)
            .ReturnsAsync(new Dictionary<Guid, DocTypeRuleSet?>(this.stored));

    private void VerifyLogged(LogLevel level, Times times, string text = "") =>
        this.logger.Verify(
            l => l.Log(
                level,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, _) => state!.ToString()!.Contains(text)),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            times);

    private void VerifyReads(int count) =>
        this.store.Verify(s => s.GetAllAsync(It.IsAny<CancellationToken>()), Times.Exactly(count));
}
