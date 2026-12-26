// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using Moq;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Protection;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;
using Umbraco.Community.DocTypeRules.Infrastructure.Protection;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Protection;

/// <summary>
/// Tests for <see cref="ProtectedTypesProvider"/>.
/// </summary>
internal sealed class ProtectedTypesProviderTests
{
    private DocTypeRulesCache cache = null!;
    private Mock<IDocTypeRulesStore> store = null!;
    private Dictionary<Guid, DocTypeRuleSet?> stored = null!;
    private Mock<IRuntimeState> runtimeState = null!;
    private RulesStartupState startup = null!;
    private Mock<ILogger<ProtectedTypesProvider>> logger = null!;
    private ProtectedTypesProvider provider = null!;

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
        this.logger = new Mock<ILogger<ProtectedTypesProvider>>();
        this.provider = new ProtectedTypesProvider(this.store.Object, this.cache, this.runtimeState.Object, this.startup, this.logger.Object);
    }

    /// <summary>
    /// Each rule has its own list of the document types that have it.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Types_with_a_rule_are_listed_per_rule()
    {
        var unpublish = Guid.NewGuid();
        var delete = Guid.NewGuid();
        var both = Guid.NewGuid();
        this.stored[unpublish] = Rules(preventUnpublish: true);
        this.stored[delete] = Rules(preventDelete: true);
        this.stored[both] = Rules(preventUnpublish: true, preventDelete: true);
        this.stored[Guid.NewGuid()] = new DocTypeRuleSet();

        ProtectedTypes types = await this.provider.GetAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(types.PreventUnpublish, Is.EquivalentTo(new[] { unpublish, both }));
            Assert.That(types.PreventDelete, Is.EquivalentTo(new[] { delete, both }));
            Assert.That(types.IsEmpty, Is.False);
        });
    }

    /// <summary>
    /// What a document type whose stored rules cannot be read protects is not known, so it gets both rules. The log
    /// names the type.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_type_whose_rules_cannot_be_read_is_protected_by_both_rules()
    {
        var readable = Guid.NewGuid();
        var free = Guid.NewGuid();
        var unreadable = Guid.NewGuid();
        this.stored[readable] = Rules(preventDelete: true);
        this.stored[free] = Rules();
        this.stored[unreadable] = null;

        ProtectedTypes types = await this.provider.GetAsync(CancellationToken.None);
        await this.provider.GetAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(types.PreventUnpublish, Is.EquivalentTo(new[] { unreadable }));
            Assert.That(types.PreventDelete, Is.EquivalentTo(new[] { readable, unreadable }));
        });
        this.VerifyLogged(LogLevel.Error, Times.Once(), unreadable.ToString());
    }

    /// <summary>
    /// The answer is kept while no rules change.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task The_store_is_read_once_while_nothing_changes()
    {
        ProtectedTypes first = await this.provider.GetAsync(CancellationToken.None);
        ProtectedTypes second = await this.provider.GetAsync(CancellationToken.None);

        Assert.That(second, Is.SameAs(first));
        this.VerifyReads(1);
    }

    /// <summary>
    /// A clear of the rules cache, as after a change on any server, gives a new answer.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Snapshot_is_rebuilt_after_the_cache_was_cleared()
    {
        var key = Guid.NewGuid();
        await this.provider.GetAsync(CancellationToken.None);

        this.stored[key] = Rules(preventDelete: true);
        this.cache.Clear(key);
        ProtectedTypes types = await this.provider.GetAsync(CancellationToken.None);

        Assert.That(types.PreventDelete, Is.EquivalentTo(new[] { key }));
        this.VerifyReads(2);
    }

    /// <summary>
    /// An answer read while the rules changed may be old, so the next call reads again.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_change_during_the_read_is_read_on_the_next_call()
    {
        var key = Guid.NewGuid();
        this.store
            .Setup(s => s.GetAllAsync(It.IsAny<CancellationToken>()))
            .Callback(() => this.cache.Clear(key))
            .ReturnsAsync(() => new Dictionary<Guid, DocTypeRuleSet?>());

        await this.provider.GetAsync(CancellationToken.None);
        await this.provider.GetAsync(CancellationToken.None);

        this.VerifyReads(2);
    }

    /// <summary>
    /// Without stored rules no document type is protected.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task No_stored_rules_gives_None()
    {
        ProtectedTypes types = await this.provider.GetAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(types.IsEmpty, Is.True);
            Assert.That(types.PreventUnpublish, Is.EquivalentTo(ProtectedTypes.None.PreventUnpublish));
            Assert.That(types.PreventDelete, Is.EquivalentTo(ProtectedTypes.None.PreventDelete));
        });
    }

    /// <summary>
    /// While Umbraco starts, package migrations change content before the rules table exists. No rule can be stored
    /// then, so nothing is protected. The answer is not kept: the rules count as soon as they can be read. Umbraco 17.0
    /// runs those migrations at level Run, later versions at a level below it.
    /// </summary>
    /// <param name="level">The runtime level.</param>
    /// <param name="reason">The reason of the runtime level.</param>
    /// <returns>A task.</returns>
    [TestCase(RuntimeLevel.Install, RuntimeLevelReason.InstallEmptyDatabase)]
    [TestCase(RuntimeLevel.Upgrade, RuntimeLevelReason.UpgradePackageMigrations)]
    [TestCase(RuntimeLevel.Run, RuntimeLevelReason.UpgradePackageMigrations)]
    [TestCase(RuntimeLevel.Run, RuntimeLevelReason.UpgradeMigrations)]
    public async Task Rules_that_cannot_be_read_before_the_site_runs_protect_nothing_and_are_read_again(RuntimeLevel level, RuntimeLevelReason reason)
    {
        var key = Guid.NewGuid();
        this.stored[key] = Rules(preventDelete: true);
        this.SetRuntime(level, reason);
        this.FailNextRead(new InvalidOperationException("no such table"));

        ProtectedTypes before = await this.provider.GetAsync(CancellationToken.None);
        ProtectedTypes after = await this.provider.GetAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(before.IsEmpty, Is.True);
            Assert.That(after.PreventDelete, Is.EquivalentTo(new[] { key }));
        });
        this.VerifyLogged(LogLevel.Warning, Times.Once());
        this.VerifyLogged(LogLevel.Error, Times.Never());
    }

    /// <summary>
    /// On a running site a failed read fails the operation, so that no page loses its protection, and is logged once.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Rules_that_cannot_be_read_on_a_running_site_fail_the_operation()
    {
        var key = Guid.NewGuid();
        this.stored[key] = Rules(preventDelete: true);
        this.FailNextRead(new InvalidOperationException("no such table"));

        Assert.ThrowsAsync<InvalidOperationException>(() => this.provider.GetAsync(CancellationToken.None));

        this.VerifyLogged(LogLevel.Error, Times.Once());
        Assert.That((await this.provider.GetAsync(CancellationToken.None)).PreventDelete, Is.EquivalentTo(new[] { key }));
    }

    /// <summary>
    /// On Umbraco 17.0 a failed package migration leaves a running site with an upgrade as the reason of its level. A
    /// failed read must fail the operation there too.
    /// </summary>
    /// <param name="reason">The reason of the runtime level.</param>
    [TestCase(RuntimeLevelReason.UpgradePackageMigrations)]
    [TestCase(RuntimeLevelReason.UpgradeMigrations)]
    public void Rules_that_cannot_be_read_after_start_up_fail_the_operation_whatever_the_reason_of_the_level(RuntimeLevelReason reason)
    {
        this.SetRuntime(RuntimeLevel.Run, reason);
        this.startup.MarkStarted();
        this.FailNextRead(new InvalidOperationException("no such table"));

        Assert.ThrowsAsync<InvalidOperationException>(() => this.provider.GetAsync(CancellationToken.None));

        this.VerifyLogged(LogLevel.Error, Times.Once());
    }

    /// <summary>
    /// A cancelled read is not a failure of the rules.
    /// </summary>
    [Test]
    public void A_cancelled_read_is_not_logged()
    {
        this.SetRuntime(RuntimeLevel.Upgrade, RuntimeLevelReason.UpgradePackageMigrations);
        this.FailNextRead(new OperationCanceledException());

        Assert.ThrowsAsync<OperationCanceledException>(() => this.provider.GetAsync(CancellationToken.None));

        this.VerifyLogged(LogLevel.Warning, Times.Never());
        this.VerifyLogged(LogLevel.Error, Times.Never());
    }

    private static DocTypeRuleSet Rules(bool preventUnpublish = false, bool preventDelete = false) =>
        new() { Document = new() { PreventUnpublish = preventUnpublish, PreventDelete = preventDelete } };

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
