// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;
using Umbraco.Community.DocTypeRules.Persistence.Sqlite;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests;

/// <summary>
/// Tests for <see cref="RulesMigrationHandler"/>.
/// </summary>
internal sealed class RulesMigrationHandlerTests
{
    private Mock<ILogger<RulesMigrationHandler>> logger = null!;
    private RulesStartupState startup = null!;
    private int migrations;

    /// <summary>
    /// Creates the logger and resets the migration count.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this.logger = new Mock<ILogger<RulesMigrationHandler>>();
        this.startup = new RulesStartupState();
        this.migrations = 0;
    }

    /// <summary>
    /// Migrates at run level.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Migrates_at_run_level()
    {
        RulesMigrationHandler handler = this.CreateHandler("Microsoft.Data.Sqlite");

        await HandleAsync(handler, RuntimeLevel.Run);

        Assert.That(this.migrations, Is.EqualTo(1));
        Assert.That(this.startup.IsStarted, Is.True);
        this.VerifyErrorsLogged(Times.Never());
    }

    /// <summary>
    /// Does nothing below run level.
    /// </summary>
    /// <param name="level">The level.</param>
    /// <returns>A task.</returns>
    [TestCase(RuntimeLevel.BootFailed)]
    [TestCase(RuntimeLevel.Unknown)]
    [TestCase(RuntimeLevel.Boot)]
    [TestCase(RuntimeLevel.Install)]
    [TestCase(RuntimeLevel.Upgrade)]
    public async Task Does_nothing_below_run_level(RuntimeLevel level)
    {
        RulesMigrationHandler handler = this.CreateHandler("Microsoft.Data.Sqlite");

        await HandleAsync(handler, level);

        Assert.That(this.migrations, Is.Zero);
        Assert.That(this.startup.IsStarted, Is.False);
        this.VerifyErrorsLogged(Times.Never());
    }

    /// <summary>
    /// Logs and does not throw when no provider matches.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Logs_and_does_not_throw_when_no_provider_matches()
    {
        RulesMigrationHandler handler = this.CreateHandler("Unknown");

        await HandleAsync(handler, RuntimeLevel.Run);

        Assert.That(this.migrations, Is.Zero);
        Assert.That(this.startup.IsStarted, Is.True);
        this.VerifyErrorsLogged(Times.Once());
    }

    /// <summary>
    /// Logs and does not throw when the migration throws.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Logs_and_does_not_throw_when_the_migration_throws()
    {
        RulesMigrationHandler handler = this.CreateHandler("Microsoft.Data.Sqlite");
        handler.MigrateAsync = (_, _) => throw new InvalidOperationException("boom");

        await HandleAsync(handler, RuntimeLevel.Run);

        Assert.That(this.startup.IsStarted, Is.True);
        this.VerifyErrorsLogged(Times.Once());
    }

    private static Task HandleAsync(RulesMigrationHandler handler, RuntimeLevel level) =>
        handler.HandleAsync(new UmbracoApplicationStartingNotification(level, false), CancellationToken.None);

    private RulesMigrationHandler CreateHandler(string providerName)
    {
        var connectionStrings = new Mock<IOptionsMonitor<ConnectionStrings>>();
        connectionStrings.SetupGet(o => o.CurrentValue).Returns(new ConnectionStrings { ProviderName = providerName });

        var factory = new Mock<IDbContextFactory<DocTypeRulesDbContext>>();
        factory.Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new DocTypeRulesDbContext(new DbContextOptions<DocTypeRulesDbContext>()));

        var serviceProvider = new Mock<IServiceProvider>();
        serviceProvider.Setup(p => p.GetService(typeof(IDbContextFactory<DocTypeRulesDbContext>))).Returns(factory.Object);

        return new RulesMigrationHandler(
            new RulesDatabaseProviderSelector([new SqliteRulesDatabaseProvider()]),
            connectionStrings.Object,
            serviceProvider.Object,
            this.startup,
            this.logger.Object)
        {
            MigrateAsync = (_, _) =>
            {
                this.migrations++;
                return Task.CompletedTask;
            },
        };
    }

    private void VerifyErrorsLogged(Times times) =>
        this.logger.Verify(
            l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            times);
}
