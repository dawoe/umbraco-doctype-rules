// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using Moq;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Mandatory;

/// <summary>
/// Tests for <see cref="ConditionalMandatoryRules"/>.
/// </summary>
[TestFixture]
internal sealed class ConditionalMandatoryRulesTests
{
    private readonly Guid type = Guid.NewGuid();
    private Mock<IDocTypeRulesService> service = null!;
    private Mock<IRuntimeState> runtimeState = null!;
    private Mock<ILogger<ConditionalMandatoryRules>> logger = null!;
    private RulesStartupState startup = null!;
    private ConditionalMandatoryRules rules = null!;

    /// <summary>
    /// Creates the rules on a site that runs.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this.service = new Mock<IDocTypeRulesService>();
        this.runtimeState = new Mock<IRuntimeState>();
        this.runtimeState.SetupGet(r => r.Level).Returns(RuntimeLevel.Run);
        this.runtimeState.SetupGet(r => r.Reason).Returns(RuntimeLevelReason.Run);
        this.logger = new Mock<ILogger<ConditionalMandatoryRules>>();
        this.startup = new RulesStartupState();
        this.rules = new ConditionalMandatoryRules(
            new Lazy<IDocTypeRulesService>(() => this.service.Object),
            this.runtimeState.Object,
            this.startup,
            this.logger.Object);
    }

    /// <summary>
    /// Only the properties that a rule can make mandatory are returned. No user groups are passed.
    /// </summary>
    [Test]
    public void Only_properties_with_the_rule_are_returned()
    {
        var property = Guid.NewGuid();
        var withRule = new EffectivePropertyRules { MandatoryWhen = [new EffectiveCondition()] };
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
        Assert.That(found[property], Is.SameAs(withRule));
        this.service.Verify(s => s.GetEffectiveAsync(new[] { this.type }, Array.Empty<string>(), CancellationToken.None), Times.Once);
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
    /// Rules that cannot be read make nothing mandatory; the log names the document type.
    /// </summary>
    [Test]
    public void Rules_that_cannot_be_read_are_logged()
    {
        this.service
            .Setup(s => s.GetEffectiveAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("no table"));

        Assert.That(this.rules.Get(this.type), Is.Empty);
        this.VerifyErrors(Times.Once());
    }

    private void Returns(params EffectiveRules[] effective) =>
        this.service
            .Setup(s => s.GetEffectiveAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(effective);

    private void VerifyErrors(Times times) =>
        this.logger.Verify(
            l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, _) => state!.ToString()!.Contains(this.type.ToString())),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            times);
}
