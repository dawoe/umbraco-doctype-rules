// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using Moq;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Mandatory;

/// <summary>
/// Tests for <see cref="ConditionalMandatoryRules"/>.
/// </summary>
[TestFixture]
internal sealed class ConditionalMandatoryRulesTests
{
    private readonly Guid type = Guid.NewGuid();
    private Mock<IDocTypeRulesService> service = null!;
    private Mock<IDocTypeRulesStore> store = null!;
    private Dictionary<Guid, DocTypeRuleSet?> stored = null!;
    private DocTypeRulesCache cache = null!;
    private ContentTypeChanges contentTypes = null!;
    private FakeTimeProvider time = null!;
    private Mock<IRuntimeState> runtimeState = null!;
    private Mock<ILogger<ConditionalMandatoryRules>> logger = null!;
    private RulesStartupState startup = null!;
    private ConditionalMandatoryRules rules = null!;

    /// <summary>
    /// Creates the rules on a site that runs and has a "mandatory when" rule on some document type.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this.service = new Mock<IDocTypeRulesService>();
        this.stored = new() { [Guid.NewGuid()] = WithRule() };
        this.store = new Mock<IDocTypeRulesStore>();
        this.store
            .Setup(s => s.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new Dictionary<Guid, DocTypeRuleSet?>(this.stored));
        this.cache = new DocTypeRulesCache(
            new AppCaches(new ObjectCacheAppCache(), NoAppCache.Instance, new IsolatedCaches(_ => NoAppCache.Instance)));
        this.runtimeState = new Mock<IRuntimeState>();
        this.runtimeState.SetupGet(r => r.Level).Returns(RuntimeLevel.Run);
        this.runtimeState.SetupGet(r => r.Reason).Returns(RuntimeLevelReason.Run);
        this.logger = new Mock<ILogger<ConditionalMandatoryRules>>();
        this.startup = new RulesStartupState();
        this.contentTypes = new ContentTypeChanges();
        this.time = new FakeTimeProvider();
        this.rules = new ConditionalMandatoryRules(
            new Lazy<IDocTypeRulesService>(() => this.service.Object),
            this.store.Object,
            this.cache,
            this.contentTypes,
            this.runtimeState.Object,
            this.startup,
            this.time,
            this.logger.Object);
    }

    /// <summary>
    /// Only the properties that a rule can make mandatory are returned, with what decides about that and nothing else: the
    /// rest can depend on the user, and the answer is kept for everyone. No user groups are passed.
    /// </summary>
    [Test]
    public void Only_properties_with_the_rule_are_returned()
    {
        var property = Guid.NewGuid();
        var withRule = new EffectivePropertyRules
        {
            CanHide = false,
            Hidden = true,
            ReadOnly = true,
            Extra = new() { ["marker"] = default },
            MandatoryWhen = [new EffectiveCondition()],
            ShowWhen = [new EffectiveCondition()],
        };
        this.Returns(new EffectiveRules(
            this.type,
            new DocumentRules(),
            new Dictionary<Guid, EffectivePropertyRules>
            {
                [Guid.NewGuid()] = new() { CanHide = false },
                [property] = withRule,
                [Guid.NewGuid()] = new() { ShowWhen = [new EffectiveCondition()] },
            },
            []));

        IReadOnlyDictionary<Guid, EffectivePropertyRules> found = this.rules.Get(this.type);

        Assert.That(found.Keys, Is.EqualTo(new[] { property }));
        EffectivePropertyRules kept = found[property];
        Assert.Multiple(() =>
        {
            Assert.That(kept.MandatoryWhen, Is.EqualTo(withRule.MandatoryWhen));
            Assert.That(kept.ShowWhen, Is.EqualTo(withRule.ShowWhen));
            Assert.That(kept.Hidden, Is.False);
            Assert.That(kept.ReadOnly, Is.False);
            Assert.That(kept.CanHide, Is.Null);
            Assert.That(kept.Extra, Is.Null);
        });
        this.service.Verify(s => s.GetEffectiveAsync(new[] { this.type }, Array.Empty<string>(), CancellationToken.None), Times.Once);
    }

    /// <summary>
    /// The rules of a type are read once, also when it has none, and each type has its own.
    /// </summary>
    [Test]
    public void The_rules_of_a_type_are_kept()
    {
        var other = Guid.NewGuid();
        this.service
            .Setup(s => s.GetEffectiveAsync(new[] { this.type }, It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([this.Effective()]);
        this.service
            .Setup(s => s.GetEffectiveAsync(new[] { other }, It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        for (int i = 0; i < 3; i++)
        {
            Assert.That(this.rules.Get(this.type), Has.Count.EqualTo(1));
            Assert.That(this.rules.Get(other), Is.Empty);
        }

        this.VerifyReads(Times.Once());
        this.service.Verify(s => s.GetEffectiveAsync(new[] { other }, Array.Empty<string>(), CancellationToken.None), Times.Once);
    }

    /// <summary>
    /// A change of any rules or any document type drops what is kept: a type can have compositions.
    /// </summary>
    /// <param name="ofRules">Whether rules changed, or else a document type.</param>
    [Test]
    public void A_change_drops_the_kept_rules([Values] bool ofRules)
    {
        this.Returns(this.Effective());
        Assert.That(this.rules.Get(this.type), Has.Count.EqualTo(1));

        this.Returns();
        this.Change(ofRules);

        Assert.That(this.rules.Get(this.type), Is.Empty);
        this.VerifyReads(Times.Exactly(2));
    }

    /// <summary>
    /// What is kept is read again after a few minutes, so that a change nobody announced counts in the end.
    /// </summary>
    [Test]
    public void The_kept_rules_are_read_again_after_a_while()
    {
        this.Returns(this.Effective());
        this.rules.Get(this.type);
        this.Returns();

        this.time.Advance(TimeSpan.FromMinutes(4));
        Assert.That(this.rules.Get(this.type), Has.Count.EqualTo(1));

        this.time.Advance(TimeSpan.FromMinutes(1));
        Assert.That(this.rules.Get(this.type), Is.Empty);
    }

    /// <summary>
    /// A change while the rules of a type are read is not missed: the answer from before it is not kept.
    /// </summary>
    /// <param name="ofRules">Whether rules changed, or else a document type.</param>
    [Test]
    public void A_change_while_the_rules_of_a_type_are_read_is_read_again([Values] bool ofRules)
    {
        this.service
            .SetupSequence(s => s.GetEffectiveAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                this.Change(ofRules);
                return [this.Effective()];
            })
            .ReturnsAsync([]);

        this.rules.Get(this.type);

        Assert.That(this.rules.Get(this.type), Is.Empty);
    }

    /// <summary>
    /// A document type that does not exist has no rules.
    /// </summary>
    [Test]
    public void An_unknown_type_has_no_rules()
    {
        this.Returns();

        Assert.That(this.rules.Get(this.type), Is.Empty);
        this.VerifyErrors(Times.Never());
    }

    /// <summary>
    /// Package migrations publish content before the rules table exists. The rules are not read then.
    /// </summary>
    /// <param name="level">The runtime level.</param>
    /// <param name="reason">The reason for the level.</param>
    [TestCase(RuntimeLevel.Upgrade, RuntimeLevelReason.UpgradeMigrations)]
    [TestCase(RuntimeLevel.Run, RuntimeLevelReason.UpgradePackageMigrations)]
    public void While_Umbraco_starts_the_rules_are_not_read(RuntimeLevel level, RuntimeLevelReason reason)
    {
        this.runtimeState.SetupGet(r => r.Level).Returns(level);
        this.runtimeState.SetupGet(r => r.Reason).Returns(reason);

        Assert.That(this.rules.Get(this.type), Is.Empty);

        this.service.VerifyNoOtherCalls();
        this.store.VerifyNoOtherCalls();
        this.VerifyErrors(Times.Never());
    }

    /// <summary>
    /// After a failed package migration the reason stays, but the site runs and the rules count.
    /// </summary>
    [Test]
    public void On_a_site_that_runs_the_reason_does_not_matter()
    {
        this.runtimeState.SetupGet(r => r.Reason).Returns(RuntimeLevelReason.UpgradePackageMigrations);
        this.startup.MarkStarted();
        this.Returns();

        this.rules.Get(this.type);

        this.service.Verify(s => s.GetEffectiveAsync(new[] { this.type }, Array.Empty<string>(), CancellationToken.None), Times.Once);
    }

    /// <summary>
    /// Rules that cannot be read make nothing mandatory; the log names the document type. They are not read again, and not
    /// logged again, for half a minute or until something changes.
    /// </summary>
    [Test]
    public void Rules_that_cannot_be_read_are_logged()
    {
        this.service
            .Setup(s => s.GetEffectiveAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("no table"));

        for (int i = 0; i < 3; i++)
        {
            Assert.That(this.rules.TryGet(this.type, out IReadOnlyDictionary<Guid, EffectivePropertyRules> found), Is.False);
            Assert.That(found, Is.Empty);
            this.time.Advance(TimeSpan.FromSeconds(9));
        }

        this.VerifyReads(Times.Once());
        this.VerifyErrors(Times.Once());

        this.time.Advance(TimeSpan.FromSeconds(3));
        this.rules.Get(this.type);
        this.VerifyErrors(Times.Exactly(2));

        this.Returns(this.Effective());
        this.contentTypes.Count();
        Assert.That(this.rules.Get(this.type), Has.Count.EqualTo(1));
    }

    /// <summary>
    /// A site without the rule reads its stored rules once and never asks for effective rules.
    /// </summary>
    [Test]
    public void Without_a_stored_rule_the_effective_rules_are_not_read()
    {
        this.stored.Clear();
        this.stored[Guid.NewGuid()] = new DocTypeRuleSet { Document = new() { PreventDelete = true } };
        this.stored[Guid.NewGuid()] = new DocTypeRuleSet
        {
            Properties = new() { [Guid.NewGuid()] = new() { ShowWhen = [new RuleCondition()] }, [Guid.NewGuid()] = new() { MandatoryWhen = [] } },
        };

        Assert.That(this.rules.Get(this.type), Is.Empty);
        Assert.That(this.rules.Get(Guid.NewGuid()), Is.Empty);

        this.service.VerifyNoOtherCalls();
        this.store.Verify(s => s.GetAllAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// A change of rules on any server clears the rules cache, after which a new rule counts.
    /// </summary>
    [Test]
    public void A_rule_that_is_saved_counts_at_the_next_call()
    {
        this.stored.Clear();
        this.Returns();
        this.rules.Get(this.type);
        this.service.VerifyNoOtherCalls();

        this.stored[this.type] = WithRule();
        this.cache.Clear(this.type);
        this.rules.Get(this.type);

        this.service.Verify(s => s.GetEffectiveAsync(new[] { this.type }, Array.Empty<string>(), CancellationToken.None), Times.Once);
    }

    /// <summary>
    /// A change while the stored rules are read is not missed: the answer from before it is not kept.
    /// </summary>
    [Test]
    public void A_change_during_the_read_is_read_again()
    {
        this.stored.Clear();
        this.Returns();
        this.store
            .SetupSequence(s => s.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                this.cache.Clear(this.type);
                return new Dictionary<Guid, DocTypeRuleSet?>();
            })
            .ReturnsAsync(new Dictionary<Guid, DocTypeRuleSet?> { [this.type] = WithRule() });

        this.rules.Get(this.type);
        this.rules.Get(this.type);

        this.service.Verify(s => s.GetEffectiveAsync(new[] { this.type }, Array.Empty<string>(), CancellationToken.None), Times.Once);
    }

    /// <summary>
    /// Stored rules that cannot be read make nothing mandatory. The failure is logged once and kept for half a minute, or
    /// until rules change.
    /// </summary>
    /// <param name="byChange">Whether rules change, or else the time passes.</param>
    [Test]
    public void A_failure_to_read_the_stored_rules_is_kept_for_a_while([Values] bool byChange)
    {
        this.Returns(this.Effective());
        this.store
            .SetupSequence(s => s.GetAllAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("no table"))
            .ReturnsAsync(this.stored);

        for (int i = 0; i < 3; i++)
        {
            Assert.That(this.rules.IsAnyStored(), Is.False);
            Assert.That(this.rules.TryGet(this.type, out _), Is.False);
            this.time.Advance(TimeSpan.FromSeconds(9));
        }

        this.store.Verify(s => s.GetAllAsync(It.IsAny<CancellationToken>()), Times.Once);
        this.VerifyErrors(Times.Once(), string.Empty);
        this.service.VerifyNoOtherCalls();

        if (byChange)
        {
            this.Change(ofRules: true);
        }
        else
        {
            this.time.Advance(TimeSpan.FromSeconds(3));
        }

        Assert.That(this.rules.IsAnyStored(), Is.True);
        Assert.That(this.rules.Get(this.type), Has.Count.EqualTo(1));
    }

    /// <summary>
    /// A stored set that is not readable counts as empty, which is logged once with its document type.
    /// </summary>
    [Test]
    public void An_unreadable_set_is_logged_once()
    {
        this.stored.Clear();
        this.stored[this.type] = null;

        Assert.That(this.rules.Get(this.type), Is.Empty);
        Assert.That(this.rules.Get(this.type), Is.Empty);

        this.service.VerifyNoOtherCalls();
        this.VerifyErrors(Times.Once());
    }

    private static DocTypeRuleSet WithRule() =>
        new() { Properties = new() { [Guid.NewGuid()] = new() { MandatoryWhen = [new RuleCondition()] } } };

    private void Returns(params EffectiveRules[] effective) =>
        this.service
            .Setup(s => s.GetEffectiveAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(effective);

    private EffectiveRules Effective() => new(
        this.type,
        new DocumentRules(),
        new() { [Guid.NewGuid()] = new() { MandatoryWhen = [new EffectiveCondition()] } },
        []);

    private void Change(bool ofRules)
    {
        if (ofRules)
        {
            this.cache.Clear(Guid.NewGuid());
        }
        else
        {
            this.contentTypes.Count();
        }
    }

    private void VerifyReads(Times times) =>
        this.service.Verify(s => s.GetEffectiveAsync(new[] { this.type }, Array.Empty<string>(), CancellationToken.None), times);

    private void VerifyErrors(Times times) => this.VerifyErrors(times, this.type.ToString());

    private void VerifyErrors(Times times, string message) =>
        this.logger.Verify(
            l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, _) => state!.ToString()!.Contains(message)),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            times);
}
